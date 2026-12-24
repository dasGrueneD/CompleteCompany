// Gameplay-Modul: Lebens-Regeneration
// Ersetzt LethalRegeneration 1.3.0 (Toskan4134). Gleiche Regel wie bei euch eingestellt:
// Im Schiff alle 2 Uhr-Ticks +5 HP, draußen keine Regeneration, kein Limit. Werte des HOSTS gelten für alle.
//
// Repariert gegenüber dem Original (eigene Korrekturen):
// 1. Max-HP wurde beim Hebelziehen aus der AKTUELLEN Gesundheit genommen: Wer verletzt abflog, konnte
//    die ganze Runde nicht mehr voll heilen. Jetzt: Vanilla-Maximum 100 (mit Dickem Fell das eigene Maximum).
// 2. Das Original rief als Client eine ClientRpc auf (macht nichts) bzw. ließ als Host den Spieler bei
//    jedem Heil-Tick bei allen anderen "zucken". Jetzt: lokal heilen wie die Vanilla-Regeneration.
// 3. "Kritisch verletzt" wird wie im Vanilla-Spiel ab 20 HP aufgehoben (Original: 10).
// 4. Das Limit pro Runde zählt nur die wirklich geheilten Punkte.
// Nicht übernommen: "Regeneration als Schiffs-Upgrade" (war bei euch aus). Kann bei Bedarf nachgerüstet werden.

using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Regeneration
    {
        private static int ticksInside, ticksOutside, healedThisRound;

        private static void Reg(string key, float def, float neutral, string desc)
        {
            var e = LethalFlowPlugin.Cfg.Bind("Regeneration", key, def, "[Host] " + desc);
            HostSync.Register("regen." + key, () => e.Value, neutral);
        }
        private static float V(string key)
        {
            // 0.69 Skill-Tree: Schiffsruhe (KOE-7). Ohne Skill keine Regeneration (Vanilla).
            // St.1 im Schiff +5 HP alle 3 Ticks, St.2 alle 2 Ticks, St.3 zusätzlich draußen +2 HP alle 4 Ticks, max 30 pro Runde.
            if (Skills.Skills.Active)
            {
                int lv = Skills.Skills.Level("KOE-7");
                switch (key)
                {
                    case "HP pro Heilung im Schiff": return lv >= 1 ? 5f : 0f;
                    case "Ticks pro Heilung im Schiff": return lv >= 2 ? 2f : 3f;
                    case "Draußen heilen": return lv >= 3 ? 1f : 0f;
                    case "HP pro Heilung draußen": return lv >= 3 ? 2f : 0f;
                    case "Ticks pro Heilung draußen": return 4f;
                    case "Limit pro Runde": return lv >= 3 ? 30f : -1f;
                }
            }
            return HostSync.Get("regen." + key);
        }

        internal static void Install()
        {
            // Standardwerte = eure bisherige LethalRegeneration-Config; neutral (ohne Host mit LethalFlow) = keine Regeneration
            Reg("HP pro Heilung im Schiff", 5f, 0f, "Wie viele HP im Schiff pro Heilung (1–100).");
            Reg("Ticks pro Heilung im Schiff", 2f, 2f, "Alle wie viele Uhr-Ticks im Schiff geheilt wird (1 Tick = Uhr springt weiter).");
            Reg("Draußen heilen", 0f, 0f, "1 = auch außerhalb des Schiffs heilen.");
            Reg("HP pro Heilung draußen", 5f, 0f, "HP pro Heilung außerhalb des Schiffs.");
            Reg("Ticks pro Heilung draußen", 2f, 2f, "Ticks pro Heilung außerhalb des Schiffs.");
            Reg("Limit pro Runde", -1f, -1f, "Maximal geheilte HP pro Runde und Spieler (-1 = kein Limit).");

            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "SetClock"), postfix: new HarmonyMethod(typeof(Regeneration), nameof(OnClockTick)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartMatchLever), "PlayLeverPullEffectsClientRpc"), postfix: new HarmonyMethod(typeof(Regeneration), nameof(OnNewRound)));
            LethalFlowPlugin.Log.LogInfo("Regeneration: aktiv.");
        }

        public static void OnNewRound() { healedThisRound = 0; }

        public static void OnClockTick()
        {
            var p = GameNetworkManager.Instance?.localPlayerController;
            if (p == null || !p.IsOwner || p.isPlayerDead || !p.isPlayerControlled || !HostSync.Synced) return;

            bool inShip = p.isInHangarShipRoom;
            if (!inShip && V("Draußen heilen") < 0.5f) return;

            int power = Mathf.Clamp(Mathf.RoundToInt(V(inShip ? "HP pro Heilung im Schiff" : "HP pro Heilung draußen")), 0, 100);
            int ticks = Mathf.Max(1, Mathf.RoundToInt(V(inShip ? "Ticks pro Heilung im Schiff" : "Ticks pro Heilung draußen")));
            if (power <= 0) return;

            ref int counter = ref (inShip ? ref ticksInside : ref ticksOutside);
            if (counter > 0) { counter--; return; }
            counter = ticks - 1;

            int limit = Mathf.RoundToInt(V("Limit pro Runde"));
            if (Skills.Skills.Active && inShip) limit = -1;   // Schiffsruhe St.3: das Limit gilt nur draußen
            if (limit >= 0) power = Mathf.Min(power, limit - healedThisRound);
            int max = Skills.ThickSkin.Max(p);
            if (power <= 0 || p.health >= max) return;

            int newHealth = Mathf.Min(max, p.health + power);
            healedThisRound += newHealth - p.health;
            p.health = newHealth;
            HUDManager.Instance.UpdateHealthUI(p.health, false);
            if (p.health >= 20 && p.criticallyInjured) p.MakeCriticallyInjured(false);
        }
    }
}

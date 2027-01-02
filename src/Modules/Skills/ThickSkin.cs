// Skill-Tree, Ast Körper: „Dickes Fell“ (KOE-15, Wunsch 10.12., Name 24.12.): mehr maximale Lebenspunkte.
// Stufe 1/2/3 = 150/200/300 (Vanilla und Klassik-Modus 100). Sofort-Tode laufen im Spiel über KillPlayer und bleiben tödlich,
// ebenso der Todessturz (der läuft über DamagePlayer mit 100, deshalb die Sonderregel in BodySkills.FallDamage).
//
// Jeder PC rechnet das Maximum für ALLE Spieler (der Skill-Stand kommt vom Host an alle), damit auch fremde Lebenswerte
// stimmen (Stimmen-Tonhöhe, UsualScrap heilt auf jedem PC). Ändert sich das Maximum (gekauft, zurückgesetzt, Stand vom Host da),
// bleibt der Anteil gleich: 50/100 → 150/300. So heilt Zurücksetzen und Neukaufen nicht.

using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Skills
{
    internal static class ThickSkin
    {
        internal const string Id = "KOE-15";
        private const int Vanilla = 100;
        private static int[] max = new int[0];
        private static StartOfRound round;
        private static float next;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            HarmonyMethod M(string n) => new HarmonyMethod(typeof(ThickSkin), n);
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer)), transpiler: M(nameof(DamageTranspiler)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), nameof(StartOfRound.ReviveDeadPlayers)), postfix: M(nameof(Revived)));
            h.Patch(AccessTools.Method(typeof(HUDManager), nameof(HUDManager.UpdateHealthUI)), postfix: M(nameof(RedEdge)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Update"), postfix: M(nameof(Tick)));
            // Vanilla rechnet hier mit „100 = gesund“: Anteil statt fester Zahl
            Try("Stimmen", () => h.Patch(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.SetPlayerVoiceFilters)), transpiler: M(nameof(PercentTranspiler))));
            Try("Ansteckung", () => h.Patch(AccessTools.Method(typeof(CadaverGrowthAI), "InfectPlayers"), transpiler: M(nameof(PercentTranspiler))));
            Try("Ansteckung", () => h.Patch(AccessTools.Method(typeof(CadaverGrowthAI), "ProgressPlayerInfections"), transpiler: M(nameof(PercentTranspiler))));
            Try("UsualScrap", UsualScrap);
            SkillLogic.MarkDone(Id);
        }

        private static void Try(string what, Action a)
        {
            try { a(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"Dickes Fell ({what}): {e.Message}"); }
        }

        // ================= Abfragen =================

        /// <summary>Maximale Lebenspunkte dieses Spielers (100 ohne Skill und im Klassik-Modus).</summary>
        internal static int Max(PlayerControllerB p)
        {
            if (p == null) return Vanilla;
            int i = (int)p.playerClientId;
            return i >= 0 && i < max.Length && round == StartOfRound.Instance ? max[i] : Vanilla;
        }

        /// <summary>Leben in Prozent des Maximums, aufgerundet (100 nur bei vollem Leben).</summary>
        internal static int Percent(PlayerControllerB p)
        {
            int m = Max(p);
            if (m == Vanilla) return p.health;
            return p.health >= m ? 100 : Mathf.Min(99, Mathf.CeilToInt(p.health * 100f / m));
        }

        private static int Want(PlayerControllerB p) =>
            Skills.Active && (p.isPlayerControlled || p.isPlayerDead) ? Mathf.RoundToInt(Skills.Value(Id, p, 100f, 150f, 200f, 300f)) : Vanilla;

        // ================= Maximum nachführen =================

        public static void Tick()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            Refresh();
        }

        private static void Refresh()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.allPlayerScripts == null) return;
            if (round != sor || max.Length != sor.allPlayerScripts.Length)   // neue Lobby = neue Spieler-Objekte mit 100 Leben
            {
                round = sor;
                max = new int[sor.allPlayerScripts.Length];
                for (int i = 0; i < max.Length; i++) max[i] = Vanilla;
            }
            for (int i = 0; i < max.Length; i++)
            {
                var p = sor.allPlayerScripts[i];
                if (p == null) continue;
                int old = max[i], now = Want(p);
                if (now == old) continue;
                max[i] = now;
                if (p.isPlayerDead || p.health <= 0) continue;
                p.health = Mathf.Clamp(Mathf.RoundToInt(p.health * (float)now / old), 1, now);
                if (p != GameNetworkManager.Instance?.localPlayerController) continue;
                HUDManager.Instance?.UpdateHealthUI(p.health, false);
                if (p.health >= 20 && p.criticallyInjured) p.MakeCriticallyInjured(false);
                LethalFlowPlugin.Log.LogInfo($"Dickes Fell: Maximum {old} → {now}, Leben {p.health}.");
            }
        }

        // Jeder neue Tag und jede Wiederbelebung: volles eigenes Maximum (Vanilla setzt dieselben Spieler auf 100)
        public static void Revived(StartOfRound __instance)
        {
            Refresh();
            foreach (var p in __instance.allPlayerScripts)
                if (p != null && p.isPlayerControlled && !p.isPlayerDead) p.health = Max(p);
            var me = GameNetworkManager.Instance?.localPlayerController;
            if (me != null) HUDManager.Instance?.UpdateHealthUI(me.health, false);
        }

        // ================= Schaden und Anzeige =================

        // DamagePlayer: Obergrenze 100 → eigenes Maximum, Visier-Risse nach Anteil
        public static IEnumerable<CodeInstruction> DamageTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            var clamp = AccessTools.Method(typeof(Mathf), nameof(Mathf.Clamp), new[] { typeof(int), typeof(int), typeof(int) });
            var cracks = AccessTools.Method(typeof(HUDManager), nameof(HUDManager.SetCracksOnVisor));
            int clamps = 0, visor = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0 && list[i].Calls(clamp) && list[i - 1].LoadsConstant(Vanilla))
                {
                    list[i - 1].opcode = OpCodes.Ldarg_0; list[i - 1].operand = null;
                    list.Insert(i, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ThickSkin), nameof(Max))));
                    clamps++; i++;
                }
                else if (i > 1 && list[i].Calls(cracks) && LoadsHealth(list[i - 2]))   // ldfld health, conv.r4, callvirt
                {
                    ToCall(list[i - 2], nameof(Percent)); visor++;
                }
            }
            if (clamps != 1 || visor != 1) LethalFlowPlugin.Log.LogWarning($"Dickes Fell: DamagePlayer sieht anders aus als erwartet (Obergrenze {clamps}, Visier {visor}).");
            return list;
        }

        // Roter Rand: Vanilla rechnet (100 - Leben) / 100
        public static void RedEdge(HUDManager __instance, int health)
        {
            int m = Max(GameNetworkManager.Instance?.localPlayerController);
            if (m > Vanilla && __instance.selfRedCanvasGroup != null) __instance.selfRedCanvasGroup.alpha = Mathf.Clamp01(1f - health / (float)m);
        }

        private static readonly System.Reflection.FieldInfo health = AccessTools.Field(typeof(PlayerControllerB), nameof(PlayerControllerB.health));
        private static bool LoadsHealth(CodeInstruction c) => c.LoadsField(health);
        private static void ToCall(CodeInstruction c, string method) { c.opcode = OpCodes.Call; c.operand = AccessTools.Method(typeof(ThickSkin), method); }

        public static IEnumerable<CodeInstruction> PercentTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var c in instructions)
            {
                if (LoadsHealth(c)) ToCall(c, nameof(Percent));
                yield return c;
            }
        }

        // ================= UsualScrap: Verband und Medkit heilen bis zum eigenen Maximum =================

        private static int scrapSites;
        private static void UsualScrap()
        {
            var band = AccessTools.TypeByName("UsualScrap.Behaviors.BandagesScript");
            var kit = AccessTools.TypeByName("UsualScrap.Behaviors.MedicalKitScript");
            if (band == null && kit == null) return;
            var tp = new HarmonyMethod(typeof(ThickSkin), nameof(ScrapTranspiler));
            foreach (var m in new[]
            {
                AccessTools.DeclaredMethod(band, "ItemActivate"), AccessTools.DeclaredMethod(band, "Heal"), AccessTools.DeclaredMethod(kit, "Heal"),
                AccessTools.DeclaredMethod(kit, "HealPlayer") is System.Reflection.MethodInfo run ? AccessTools.EnumeratorMoveNext(run) : null,
            })
                if (m != null) LethalFlowPlugin.H.Patch(m, transpiler: tp);
            LethalFlowPlugin.Log.LogInfo($"Dickes Fell: UsualScrap heilt bis zum eigenen Maximum ({scrapSites} Stellen).");
        }

        // Vergleiche „Leben < 100“ und „Leben < 70“ (Verband +30) rücken um (Maximum - 100) nach oben, „Leben = 100“ wird zu „Leben = Maximum“
        public static IEnumerable<CodeInstruction> ScrapTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            for (int i = 0; i + 1 < list.Count; i++)
            {
                if (LoadsHealth(list[i]) && (list[i + 1].LoadsConstant(Vanilla) || list[i + 1].LoadsConstant(70))) { ToCall(list[i], nameof(Shifted)); scrapSites++; }
                else if (list[i].LoadsConstant(Vanilla) && list[i + 1].StoresField(health)) { ToCall(list[i + 1], nameof(Fill)); scrapSites++; }
            }
            return list;
        }

        public static int Shifted(PlayerControllerB p) => p.health - (Max(p) - Vanilla);
        public static void Fill(PlayerControllerB p, int hundred) => p.health = Max(p);
    }
}

// Gameplay-Modul: Beute retten (0.27, Idee von SaveOurLoot 1.5.3 von MrHydralisk; eigener Code, Vergleich 22.11.: 0 % gleiche Zeilen).
// Vanilla: Stirbt die ganze Crew, ist ALLER Schrott im Schiff weg. Hier: mit 25 % Glück bleibt alles,
// sonst wird jedes Teil mit 50 % gerettet. Ausrüstung bleibt wie im Vanilla-Spiel (optional: kleiner Verlust).
// Danach steht im Chat, was verloren ging.
// Eigener Code für v81 (Original-Transpiler passt nicht mehr): Die verlorenen Teile werden markiert (deactivated)
// und während DespawnPropsAtEndOfRound gilt "alle tot" kurz als falsch, damit Vanilla nur die markierten löscht.
// Nicht übernommen: "Hoarding-Bug-Mafia" (klaut jede Nacht Beute) – war im Original aus.
// Läuft nur beim HOST (nur der Host löscht Gegenstände), seine Werte gelten.

using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.LateGame
{
    internal static class SaveOurLoot
    {
        private const string Sec = "Beute retten";
        private static BepInEx.Configuration.ConfigEntry<float> allChance, eachChance, valuePercent, equipChance;
        private static BepInEx.Configuration.ConfigEntry<int> lossMax, equipMax;
        private static BepInEx.Configuration.ConfigEntry<bool> valueMode, equipLoss, chat;

        private static bool restoreAllDead;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            allChance = c.Bind(Sec, "Chance alles bleibt", 0.25f, "[Host] Chance (0–1), dass bei Tod der ganzen Crew ALLE Beute im Schiff bleibt. Vanilla 0.");
            eachChance = c.Bind(Sec, "Chance pro Teil", 0.5f, "[Host] Sonst: Chance (0–1), dass ein einzelnes Teil bleibt. Vanilla 0.");
            lossMax = c.Bind(Sec, "Höchstens verloren", 0, "[Host] Höchstens so viele Teile gehen verloren (0 = kein Limit).");
            valueMode = c.Bind(Sec, "Nach Wert retten", false, "[Host] Statt Zufall pro Teil: die wertvollsten Teile gehen zuerst verloren, bis der Anteil unten übrig bleibt.");
            valuePercent = c.Bind(Sec, "Geretteter Wert-Anteil", 0.25f, "[Host] Bei 'Nach Wert retten': dieser Anteil (0–1) vom Gesamtwert bleibt.");
            equipLoss = c.Bind(Sec, "Ausrüstung kann verloren gehen", false, "[Host] Auch Ausrüstung (Lampen, Schaufeln …) kann verloren gehen. Vanilla aus.");
            equipChance = c.Bind(Sec, "Chance Ausrüstung weg", 0.1f, "[Host] Chance (0–1), dass ein Ausrüstungsteil verloren geht.");
            equipMax = c.Bind(Sec, "Höchstens Ausrüstung weg", 0, "[Host] Höchstens so viele Ausrüstungsteile gehen verloren (0 = kein Limit).");
            chat = c.Bind(Sec, "Verluste im Chat", true, "[Host] Nach dem Abflug steht im Chat, was gerettet wurde und was weg ist.");

            var m = AccessTools.Method(typeof(RoundManager), "DespawnPropsAtEndOfRound");
            LethalFlowPlugin.H.Patch(m, prefix: new HarmonyMethod(typeof(SaveOurLoot), nameof(Before)), finalizer: new HarmonyMethod(typeof(SaveOurLoot), nameof(After)));
            LethalFlowPlugin.Log.LogInfo("Beute retten: aktiv.");
        }

        public static void Before(RoundManager __instance, bool despawnAllItems)
        {
            restoreAllDead = false;
            try
            {
                var sor = StartOfRound.Instance;
                if (!__instance.IsServer || despawnAllItems || sor == null || !sor.allPlayersDead) return;

                var rnd = new System.Random(sor.randomMapSeed + 369);
                var bagged = BaggedInShip();
                var inShip = Object.FindObjectsOfType<GrabbableObject>()
                    .Where(g => g != null && g.itemProperties != null && !g.deactivated && (g.isInShipRoom || g.isHeld || bagged.Contains(g)))
                    .ToList();
                var scrap = inShip.Where(g => g.itemProperties.isScrap).ToList();
                var gear = inShip.Where(g => !g.itemProperties.isScrap && !(g is RagdollGrabbableObject)).ToList();
                var lost = new List<GrabbableObject>();

                // 0.69 Skill-Tree: Versicherung (WIR-9). Ohne Skill alles weg (Vanilla). St.1 jedes Teil 50 %, St.2 + 25 % Chance alles bleibt,
                // St.3 mindestens 50 % des Werts sicher. Hat der Skill nur eine Stufe (Baum ab 0.80: 3 TP), gilt sofort alles.
                float pAll = allChance.Value, pEach = eachChance.Value, pVal = valuePercent.Value; bool byValue = valueMode.Value;
                if (Skills.Skills.Active)
                {
                    var d = Skills.SkillTreeData.Get("WIR-9");
                    int lv = Skills.Skills.Level("WIR-9");
                    int st = d != null && d.Max == 1 ? (lv >= 1 ? 3 : 0) : lv;
                    if (st <= 0) { pAll = 0f; pEach = 0f; byValue = false; }
                    else { pEach = 0.5f; pAll = st >= 2 ? 0.25f : 0f; byValue = st >= 3; pVal = 0.5f; }
                }
                bool allSaved = rnd.NextDouble() < Mathf.Clamp01(pAll);
                if (!allSaved)
                {
                    int max = lossMax.Value <= 0 ? int.MaxValue : lossMax.Value;
                    if (byValue)
                    {
                        int total = scrap.Sum(g => g.scrapValue);
                        float mayLose = total * (1f - Mathf.Clamp01(pVal));
                        int gone = 0;
                        foreach (var g in scrap.OrderByDescending(g => g.scrapValue))
                        {
                            if (gone + g.scrapValue > mayLose || lost.Count >= max) continue;
                            gone += g.scrapValue; lost.Add(g);
                        }
                    }
                    else
                        foreach (var g in scrap)
                            if (rnd.NextDouble() >= Mathf.Clamp01(pEach) && lost.Count < max) lost.Add(g);

                    if (equipLoss.Value)
                    {
                        int emax = equipMax.Value <= 0 ? int.MaxValue : equipMax.Value, n = 0;
                        foreach (var g in gear)
                            if (rnd.NextDouble() < Mathf.Clamp01(equipChance.Value) && n < emax) { lost.Add(g); n++; }
                    }
                }

                foreach (var g in lost) g.deactivated = true;   // Vanilla löscht deactivated-Teile immer
                sor.allPlayersDead = false;                       // … und sonst nur Teile außerhalb des Schiffs
                restoreAllDead = true;

                int saved = scrap.Count - lost.Count(g => g.itemProperties.isScrap);
                int savedValue = scrap.Where(g => !lost.Contains(g)).Sum(g => g.scrapValue);
                LethalFlowPlugin.Log.LogInfo($"Beute retten: {saved}/{scrap.Count} Schrott-Teile bleiben ({savedValue} Wert), {lost.Count} Teile weg{(allSaved ? " (Glück: alles bleibt)" : "")}.");
                if (chat.Value && HUDManager.Instance != null && scrap.Count + lost.Count > 0)
                {
                    string msg;
                    if (lost.Count == 0) msg = L.T($"Glück gehabt! Die ganze Beute ist noch im Schiff ({saved} Teile, {savedValue} Wert).", $"Lucky! All the loot is still in the ship ({saved} items, {savedValue} value).");
                    else
                    {
                        var names = lost.GroupBy(g => g.itemProperties.itemName).Select(gr => gr.Count() > 1 ? $"{gr.Count()}x {gr.Key}" : gr.Key).ToList();
                        string list = string.Join(", ", names.Take(6)) + (names.Count > 6 ? " …" : "");
                        msg = L.T($"Gerettet: {saved} von {scrap.Count} Teilen ({savedValue} Wert). Verloren: {list}", $"Saved: {saved} of {scrap.Count} items ({savedValue} value). Lost: {list}");
                    }
                    if (msg.Length > 190) msg = msg.Substring(0, 188) + "…";
                    HUDManager.Instance.AddTextToChatOnServer("<color=#FF8000>" + msg + "</color>");
                }
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Beute retten: " + e); }
        }

        private static HashSet<GrabbableObject> BaggedInShip()
        {
            // Gürteltasche im Schiff: Vanilla markiert den Inhalt erst in der Methode selbst, hier vorab sammeln
            var set = new HashSet<GrabbableObject>();
            foreach (var bag in Object.FindObjectsByType<BeltBagItem>(FindObjectsSortMode.None))
                if (bag != null && (bag.isInShipRoom || bag.isHeld || (bag.insideAnotherBeltBag != null && (bag.insideAnotherBeltBag.isInShipRoom || bag.insideAnotherBeltBag.isHeld))) && bag.objectsInBag != null)
                    foreach (var g in bag.objectsInBag) if (g != null) set.Add(g);
            return set;
        }

        public static System.Exception After(System.Exception __exception)
        {
            if (restoreAllDead && StartOfRound.Instance != null) StartOfRound.Instance.allPlayersDead = true;
            restoreAllDead = false;
            return __exception;
        }
    }
}

// Gameplay-Modul: Käufe behalten (0.27, Idee von PersistentPurchases 1.1.1 von TheBeeTeam; eigener Code, Vergleich 22.11.: 2 % gleiche Zeilen).
// Wenn die Crew gefeuert wird (Quote verfehlt), bleiben gekaufte Anzüge und Möbel. Optional auch Schiffs-Upgrades
// (Teleporter, Lautsprecher-Horn, Signal-Übersetzer). Möbel stehen danach wieder an ihrem Standardplatz.
// Anders als das Original: kein Eingriff in ResetSavedGameValues (das hätte auch NICHT behaltene Sachen als
// "gekauft" stehen lassen) – stattdessen merkt sich der Host die Liste vorher und kauft sie nach dem Reset neu.
// Statt einer Einstellung pro Gegenstand drei Schalter. Läuft nur beim HOST.

using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LethalFlow.Modules.Gameplay.LateGame
{
    internal static class KeepPurchases
    {
        private const string Sec = "Käufe behalten";
        private static BepInEx.Configuration.ConfigEntry<bool> suits, furniture, upgrades;
        private static readonly List<int> remembered = new List<int>();

        private static readonly string[] Furniture =
        {
            "Cozy lights", "Television", "Cupboard", "File Cabinet", "Toilet", "Shower", "Light switch", "Record player", "Table",
            "Bunkbeds", "Terminal", "Romantic table", "JackOLantern", "Welcome mat", "Goldfish", "Plushie pajama man", "SmallRug",
            "LargeRug", "FatalitiesSign", "Disco Ball", "Microwave", "Sofa chair", "Fridge", "Electric chair", "Dog house", "Classic painting",
        };
        private static readonly string[] Upgrades = { "Teleporter", "Inverse Teleporter", "Loud horn", "Signal translator" };

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            suits = c.Bind(Sec, "Anzüge behalten", true, "[Host] Gekaufte Anzüge bleiben nach dem Rauswurf.");
            furniture = c.Bind(Sec, "Möbel behalten", true, "[Host] Gekaufte Möbel und Deko bleiben nach dem Rauswurf (stehen dann am Standardplatz).");
            upgrades = c.Bind(Sec, "Upgrades behalten", false, "[Host] Auch Teleporter, Inverser Teleporter, Horn und Signal-Übersetzer bleiben.");

            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GameNetworkManager), "ResetSavedGameValues"), prefix: new HarmonyMethod(typeof(KeepPurchases), nameof(Remember)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "ResetShip"), prefix: new HarmonyMethod(typeof(KeepPurchases), nameof(RememberIfEmpty)), postfix: new HarmonyMethod(typeof(KeepPurchases), nameof(Rebuy)));
            LethalFlowPlugin.Log.LogInfo("Käufe behalten: aktiv.");
        }

        private static bool Keep(UnlockableItem u)
        {
            if (u == null || string.IsNullOrEmpty(u.unlockableName)) return false;
            // 0.69 Skill-Tree: Firmentreue (WIR-10) St.1 Anzüge + Möbel, St.2 auch Upgrades. Ohne Skill: nichts bleibt (Vanilla).
            bool tree = Skills.Skills.Active;
            int lv = tree ? Skills.Skills.Level("WIR-10") : 0;
            bool keepUp = tree ? lv >= 2 : upgrades.Value, keepSuits = tree ? lv >= 1 : suits.Value, keepFurn = tree ? lv >= 1 : furniture.Value;
            if (Upgrades.Contains(u.unlockableName)) return keepUp;
            if (u.unlockableType == 0) return keepSuits;
            if (Furniture.Any(f => string.Equals(f, u.unlockableName, System.StringComparison.OrdinalIgnoreCase))) return keepFurn;
            // Möbel aus anderen Mods (Typ 1, kein Upgrade): wie Möbel behandeln
            return u.unlockableType == 1 && !u.alwaysInStock ? keepFurn : false;
        }

        // Wird beim Host vor ResetShip aufgerufen und setzt dort "gekauft" für alles zurück: vorher merken.
        public static void Remember()
        {
            try
            {
                remembered.Clear();
                var sor = StartOfRound.Instance;
                if (sor == null || !sor.IsServer) return;
                var list = sor.unlockablesList.unlockables;
                for (int i = 0; i < list.Count; i++)
                    if (list[i].hasBeenUnlockedByPlayer && !list[i].alreadyUnlocked && Keep(list[i])) remembered.Add(i);
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Käufe behalten: " + e); }
        }

        public static void RememberIfEmpty(StartOfRound __instance)
        {
            if (remembered.Count == 0 && __instance.IsServer) Remember();
        }

        public static void Rebuy(StartOfRound __instance)
        {
            try
            {
                if (!__instance.IsServer || remembered.Count == 0) return;
                int credits = TimeOfDay.Instance != null ? TimeOfDay.Instance.quotaVariables.startingCredits : 60;
                var names = new List<string>();
                foreach (int i in remembered)
                {
                    if (i < 0 || i >= __instance.unlockablesList.unlockables.Count) continue;
                    var u = __instance.unlockablesList.unlockables[i];
                    if (u.hasBeenUnlockedByPlayer) continue;
                    __instance.BuyShipUnlockableServerRpc(i, credits);
                    names.Add(u.unlockableName);
                }
                LethalFlowPlugin.Log.LogInfo($"Käufe behalten: {names.Count} Sachen zurückgekauft ({string.Join(", ", names)}).");
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Käufe behalten: " + e); }
            finally { remembered.Clear(); }
        }
    }
}

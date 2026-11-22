// 0.52: Jarvis bedient im Gebäude die Terminal-Codes, wie wenn jemand im Schiff den Code eintippt.
// "Tür auf/zu/öffnen/schließen" → nächste große Tür (TerminalAccessibleObject.isBigDoor) bis 15 m.
// "Geschütz aus", "Mine aus", "Falle aus" (Mehrzahl = alle in Reichweite) → für ein paar Sekunden abgeschaltet (Spiel-Cooldown).
// Nur mit eingeschaltetem Walkie-Talkie im Inventar (Host-Einstellung). Ist es aus: "Schalte dein Walkie-Talkie an …".
// Ausgelöst über CallFunctionFromTerminal – die Spielfunktion selbst überträgt alles an alle (wie unser Touchscreen).

using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Facility
    {
        internal static ConfigEntry<bool> CfgDoors, CfgHazards, CfgWalkie;
        internal static ConfigEntry<float> CfgRange;

        internal static readonly string[] DoorWords = { "tür", "türen", "tor", "tore" };
        internal static readonly string[] OpenWords = { "auf", "öffnen", "öffne", "aufmachen", "mach", "offen" };
        internal static readonly string[] CloseWords = { "zu", "schließen", "schließe", "schließ", "zumachen", "dicht" };
        private static readonly string[] TurretWords = { "geschütz", "geschütze", "turret", "turrets", "kanone", "maschinengewehr" };
        private static readonly string[] MineWords = { "mine", "minen", "landmine", "landminen" };
        private static readonly string[] SpikeWords = { "stachel", "stacheln", "stachelfalle", "stachelfallen", "presse", "decke" };
        private static readonly string[] TrapWords = { "falle", "fallen" };
        private static readonly string[] OffWords = { "aus", "ausschalten", "abschalten", "schalte", "schalt", "deaktivieren", "deaktiviere", "stoppen", "blockieren", "blockiere" };
        private static readonly string[] Plural = { "geschütze", "turrets", "minen", "landminen", "stachelfallen", "fallen", "alle" };

        internal static IEnumerable<string> Vocabulary() =>
            DoorWords.Concat(OpenWords).Concat(CloseWords).Concat(TurretWords).Concat(MineWords).Concat(SpikeWords).Concat(TrapWords).Concat(OffWords);

        internal static void Install(ConfigFile c)
        {
            CfgDoors = c.Bind(Jarvis.Section, "Gebäudetüren erlaubt", true, "HOST-Einstellung: Jarvis darf im Gebäude große Türen öffnen und schließen (wie ein Terminal-Code).");
            CfgHazards = c.Bind(Jarvis.Section, "Fallen abschalten erlaubt", true, "HOST-Einstellung: Jarvis darf Geschütze, Minen und Stachelfallen für ein paar Sekunden abschalten (wie ein Terminal-Code).");
            CfgWalkie = c.Bind(Jarvis.Section, "Türen und Fallen nur mit Walkie", true, "HOST-Einstellung: Türen und Fallen nur mit eingeschaltetem Walkie-Talkie im Inventar.");
            CfgRange = c.Bind(Jarvis.Section, "Reichweite Türen und Fallen (Meter)", 15f, new ConfigDescription("HOST-Einstellung: So weit darf die Tür oder Falle höchstens entfernt sein.", new AcceptableValueRange<float>(3f, 50f)));
            HostSync.Register("jarvis.doors", () => CfgDoors.Value ? 1f : 0f, 1f);
            HostSync.Register("jarvis.hazards", () => CfgHazards.Value ? 1f : 0f, 1f);
            HostSync.Register("jarvis.codewalkie", () => CfgWalkie.Value ? 1f : 0f, 1f);
            HostSync.Register("jarvis.coderange", () => CfgRange.Value, 15f);
        }

        private static float Range => Mathf.Clamp(HostSync.Get("jarvis.coderange"), 3f, 50f);

        internal static bool IsDoor(List<string> w) =>
            w.Any(DoorWords.Contains) && (w.Any(OpenWords.Contains) || w.Any(CloseWords.Contains));

        internal static bool IsHazard(List<string> w) =>
            (w.Any(TurretWords.Contains) || w.Any(MineWords.Contains) || w.Any(SpikeWords.Contains) || w.Any(TrapWords.Contains)) && w.Any(OffWords.Contains);

        /// <summary>null = Walkie in Ordnung, sonst der passende Hinweis.</summary>
        internal static string WalkieHint(PlayerControllerB me)
        {
            if (Link.Walkie(me)) return null;
            var wt = Link.Items(me).OfType<WalkieTalkie>().FirstOrDefault();
            if (wt == null) return L.J("Dafür brauche ich eine Verbindung zum Schiff. Nimm ein Walkie-Talkie mit!", "I need a connection to the ship for that. Take a walkie-talkie!");
            if (wt.insertedBattery != null && (wt.insertedBattery.empty || wt.insertedBattery.charge <= 0f)) return L.J("Dein Walkie-Talkie hat keinen Akku mehr.", "Your walkie-talkie's battery is dead.");
            return L.J("Schalte dein Walkie-Talkie an, um dich mit dem Schiff zu verbinden!", "Switch your walkie-talkie on to connect to the ship!");
        }

        private static string Gate(PlayerControllerB me, string key, string offText)
        {
            if (!HostSync.GetBool(key)) return offText;
            if (Commands.InOrbit) return L.J("Wir sind im All.", "We are in space.");
            if (HostSync.GetBool("jarvis.codewalkie")) return WalkieHint(me);
            return null;
        }

        // ---------- Türen ----------
        internal static string Door(List<string> w, PlayerControllerB me)
        {
            var g = Gate(me, "jarvis.doors", L.J("Der Host hat Türen für Jarvis abgeschaltet.", "The host has disabled doors for Jarvis."));
            if (g != null) return g;
            bool close = w.Any(CloseWords.Contains) && !w.Any(x => x == "auf" || x == "öffnen" || x == "öffne" || x == "aufmachen" || x == "offen");
            var pos = me.transform.position;
            var door = Object.FindObjectsOfType<TerminalAccessibleObject>()
                .Where(t => t != null && t.isBigDoor && Vector3.Distance(t.transform.position, pos) <= Range)
                .OrderBy(t => Vector3.Distance(t.transform.position, pos)).FirstOrDefault();
            if (door == null) return L.J("Hier in der Nähe ist keine Tür, die ich steuern kann.", "There's no door nearby that I can control.");
            if (!door.isPoweredOn) return L.J("Ohne Strom reagieren die Türen nicht.", "Without power the doors don't respond.");
            if (door.isDoorOpen != close) return close ? L.J($"Tür {Code(door)} ist schon zu.", $"Door {Code(door)} is already closed.") : L.J($"Tür {Code(door)} ist schon offen.", $"Door {Code(door)} is already open.");
            if (door.inCooldown) return L.J("Die Tür braucht noch einen Moment.", "The door needs a moment.");
            door.CallFunctionFromTerminal();
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Tür {door.objectCode} {(close ? "zu" : "auf")}.");
            return close ? L.J($"Tür {Code(door)} geht zu.", $"Door {Code(door)} is closing.") : L.J($"Tür {Code(door)} geht auf.", $"Door {Code(door)} is opening.");
        }

        /// <summary>0.52.2: Code wie auf der Radarkarte, gesprochen als "C 4".</summary>
        private static string Code(TerminalAccessibleObject t)
        {
            var c = (t.objectCode ?? "").Trim().ToUpperInvariant();
            return c.Length == 2 ? c[0] + " " + c[1] : c;
        }

        // ---------- Fallen ----------
        private enum Kind { Turret, Mine, Spike }

        private static Kind? KindOf(TerminalAccessibleObject t)
        {
            var root = t.GetComponentInParent<NetworkObject>();
            var go = root != null ? root.gameObject : t.gameObject;
            if (t.GetComponentInParent<Turret>() != null || go.GetComponentInChildren<Turret>() != null) return Kind.Turret;
            if (t.GetComponentInParent<Landmine>() != null || go.GetComponentInChildren<Landmine>() != null) return Kind.Mine;
            if (t.GetComponentInParent<SpikeRoofTrap>() != null || go.GetComponentInChildren<SpikeRoofTrap>() != null) return Kind.Spike;
            return null;
        }

        private static bool Live(TerminalAccessibleObject t, Kind k)
        {
            var root = t.GetComponentInParent<NetworkObject>();
            var go = root != null ? root.gameObject : t.gameObject;
            switch (k)
            {
                case Kind.Turret: { var x = go.GetComponentInChildren<Turret>(); return x == null || x.turretActive; }
                case Kind.Mine: { var x = go.GetComponentInChildren<Landmine>(); return x == null || !x.hasExploded; }
                default: return true;
            }
        }

        internal static string Hazard(List<string> w, PlayerControllerB me)
        {
            var g = Gate(me, "jarvis.hazards", L.J("Der Host hat das Abschalten von Fallen für Jarvis abgeschaltet.", "The host has disabled turning off traps for Jarvis."));
            if (g != null) return g;
            var want = new HashSet<Kind>();
            if (w.Any(TurretWords.Contains)) want.Add(Kind.Turret);
            if (w.Any(MineWords.Contains)) want.Add(Kind.Mine);
            if (w.Any(SpikeWords.Contains)) want.Add(Kind.Spike);
            if (want.Count == 0) { want.Add(Kind.Turret); want.Add(Kind.Mine); want.Add(Kind.Spike); } // nur "Falle(n)"
            bool all = w.Any(Plural.Contains);
            var pos = me.transform.position;
            var found = new List<(TerminalAccessibleObject t, Kind k, float d)>();
            foreach (var t in Object.FindObjectsOfType<TerminalAccessibleObject>())
            {
                if (t == null || t.isBigDoor) continue;
                float d = Vector3.Distance(t.transform.position, pos);
                if (d > Range) continue;
                var k = KindOf(t);
                if (k == null || !want.Contains(k.Value) || (!Live(t, k.Value) && !t.inCooldown)) continue; // 0.53.1: gerade abgeschaltete zählen als "schon aus"
                found.Add((t, k.Value, d));
            }
            if (found.Count == 0)
                return want.Count == 1 ? L.J($"Hier in der Nähe ist {(want.First() == Kind.Turret ? "kein Geschütz" : want.First() == Kind.Mine ? "keine Mine" : "keine Stachelfalle")}.", $"There is no {(want.First() == Kind.Turret ? "turret" : want.First() == Kind.Mine ? "mine" : "spike trap")} nearby.") : L.J("Hier in der Nähe ist keine Falle.", "There's no trap nearby.");
            var targets = all ? found.OrderBy(f => f.d).ToList() : found.OrderBy(f => f.d).Take(1).ToList();
            int done = 0, busyCount = 0; bool busy = false; Kind last = Kind.Turret; string lastCode = "";
            foreach (var f in targets)
            {
                if (f.t.inCooldown) { busy = true; busyCount++; continue; }
                f.t.CallFunctionFromTerminal();
                done++; last = f.k; lastCode = Code(f.t);
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] {f.k} {f.t.objectCode} abgeschaltet.");
            }
            if (done == 0) return busy ? (busyCount > 1 ? L.J("Die sind gerade schon abgeschaltet.", "They are already switched off.") : L.J("Die ist gerade schon abgeschaltet.", "It is already switched off.")) : L.J("Das hat nicht geklappt.", "That didn't work."); // 0.52.3: Mehrzahl
            if (done > 1) return L.J($"{done} Fallen sind für ein paar Sekunden aus.", $"{done} traps are off for a few seconds.");
            switch (last)
            {
                case Kind.Turret: return L.J($"Geschütz {lastCode} ist für ein paar Sekunden aus.", $"Turret {lastCode} is off for a few seconds.");
                case Kind.Mine: return L.J($"Mine {lastCode} ist für ein paar Sekunden aus.", $"Mine {lastCode} is off for a few seconds.");
                default: return L.J($"Stachelfalle {lastCode} ist für ein paar Sekunden aus.", $"Spike trap {lastCode} is off for a few seconds.");
            }
        }
    }
}

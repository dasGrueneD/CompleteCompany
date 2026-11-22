// Terminal: versteckte Vanilla-Monde unten in der MOONS-Liste zeigen (0.45: Embrion).
// Embrion (und Artifice) sind im Spiel, stehen aber nicht im Katalog. Anfliegen ging schon immer mit "route embrion".
// Läuft vor Mond-Besuche (Priority.High), damit die Besuchszahl auch hinter Embrion steht.

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Term
{
    internal static class HiddenMoons
    {
        private static BepInEx.Configuration.ConfigEntry<bool> embrion, artifice;

        internal static void Install()
        {
            embrion = LethalFlowPlugin.Cfg.Bind("Versteckte Monde", "Embrion zeigen", true, "Embrion steht unten in der MOONS-Liste.");
            artifice = LethalFlowPlugin.Cfg.Bind("Versteckte Monde", "Artifice zeigen", false, "Artifice steht unten in der MOONS-Liste.");
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(Terminal), "TextPostProcess"),
                prefix: new HarmonyMethod(typeof(HiddenMoons), nameof(Catalogue)) { priority = Priority.High });
            LethalFlowPlugin.Log.LogInfo("Versteckte Monde: aktiv.");
        }

        private static void Catalogue(ref string modifiedDisplayText)
        {
            try
            {
                if (modifiedDisplayText == null || !modifiedDisplayText.Contains("Welcome to the exomoons catalogue")) return;
                var sor = StartOfRound.Instance;
                if (sor == null || sor.levels == null) return;
                var add = new List<string>();
                if (embrion.Value) Add(sor, "Embrion", modifiedDisplayText, add);
                if (artifice.Value) Add(sor, "Artifice", modifiedDisplayText, add);
                if (add.Count == 0) return;

                // hinter der letzten Mond-Zeile ("* ...") einfügen
                var lines = new List<string>(modifiedDisplayText.Split('\n'));
                int last = -1;
                for (int i = 0; i < lines.Count; i++) if (lines[i].TrimStart().StartsWith("* ")) last = i;
                if (last < 0) return;
                bool cr = lines[last].EndsWith("\r");
                for (int k = add.Count - 1; k >= 0; k--) lines.Insert(last + 1, add[k] + (cr ? "\r" : ""));
                modifiedDisplayText = string.Join("\n", lines);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Versteckte Monde: " + e.Message); }
        }

        private static void Add(StartOfRound sor, string name, string text, List<string> add)
        {
            if (text.IndexOf("* " + name, StringComparison.OrdinalIgnoreCase) >= 0) return;
            SelectableLevel lvl = null;
            foreach (var l in sor.levels)
                if (l != null && l.PlanetName != null && l.PlanetName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) { lvl = l; break; }
            if (lvl == null) return;
            string w = lvl.currentWeather != LevelWeatherType.None && Ship.AntennaWeather.Known ? " (" + Ship.AntennaWeather.Tag(lvl.currentWeather) + ")" : "";
            add.Add("* " + name + w);
        }
    }
}

// Gameplay-Modul: Eigene Poster im Schiff
// Ersetzt LethalPosters 1.0.0 (femboytv). Gleiche Funktion: Bilder aus allen Ordnern "BepInEx/plugins/**/LethalPosters/posters"
// und ".../LethalPosters/tips" werden zufällig auf das Poster und den Tipp-Zettel im Schiff gelegt. Gleicher Zufall
// (Seed des Levels), daher sehen alle Spieler dasselbe Poster. Poster-Pakete für LethalPosters funktionieren weiter.
// Stand 05.11.: Bei euch sind keine Poster-Bilder installiert, das Modul tut dann einfach nichts.
//
// Repariert gegenüber dem Original (eigene Korrekturen):
// 1. Jedes Bild wird nur EINMAL geladen und danach wiederverwendet. Das Original dekodierte bei jeder Landung
//    (auf dem Host sogar doppelt) die PNGs neu auf dem Hauptthread und gab die alten Texturen nie frei.
// 2. Nicht übernommen: Die Config des Originals benannte Poster-Ordner auf der Festplatte um (".Disabled").
//    Stattdessen lässt sich das ganze Modul in der LethalFlow-Config abschalten.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Posters
    {
        private static readonly List<string> posters = new List<string>(), tips = new List<string>();
        private static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        private static int lastSeed = int.MinValue;

        internal static void Install()
        {
            foreach (var dir in Directory.GetDirectories(Paths.PluginPath, "LethalPosters", SearchOption.AllDirectories))
            {
                Collect(Path.Combine(dir, "posters"), posters);
                Collect(Path.Combine(dir, "tips"), tips);
            }
            if (posters.Count == 0 && tips.Count == 0) { LethalFlowPlugin.Log.LogInfo("Poster: keine Bilder gefunden (Ordner plugins/<Paket>/LethalPosters/posters bzw. tips) – nichts zu tun."); return; }

            var t = typeof(Posters);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "Start"), postfix: new HarmonyMethod(t, nameof(OnShipStart)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(RoundManager), "GenerateNewLevelClientRpc"), postfix: new HarmonyMethod(t, nameof(OnNewLevel)));
            LethalFlowPlugin.Log.LogInfo($"Poster: aktiv ({posters.Count} Poster, {tips.Count} Tipps).");
        }

        private static void Collect(string dir, List<string> list)
        {
            if (Directory.Exists(dir)) list.AddRange(Directory.GetFiles(dir).Where(f => Path.GetExtension(f) != ".old").OrderBy(f => f));
        }

        public static void OnShipStart() { lastSeed = int.MinValue; Apply(0); }
        public static void OnNewLevel(int randomSeed) { Apply(randomSeed); }

        private static void Apply(int seed)
        {
            if (seed == lastSeed) return;   // ClientRpc-Postfix läuft beim Host zweimal
            lastSeed = seed;
            var plane = GameObject.Find("HangarShip/Plane.001");
            var mats = plane != null ? plane.GetComponent<MeshRenderer>()?.materials : null;
            if (mats == null || mats.Length < 2) return;
            var rand = new System.Random(seed);   // gleiche Reihenfolge wie im Original: erst Poster, dann Tipp
            Set(posters, mats[0], rand);
            Set(tips, mats[1], rand);
        }

        private static void Set(List<string> files, Material mat, System.Random rand)
        {
            if (files.Count == 0) return;
            string file = files[rand.Next(files.Count)];
            if (!cache.TryGetValue(file, out var tex) || tex == null)
            {
                tex = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(file), true)) { LethalFlowPlugin.Log.LogWarning("Poster: Bild nicht lesbar: " + file); return; }
                tex.name = Path.GetFileName(file);
                Object.DontDestroyOnLoad(tex);
                cache[file] = tex;
            }
            mat.mainTexture = tex;
        }
    }
}

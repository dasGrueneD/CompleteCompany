// Gameplay-Modul: Alone's Emotes (Idee von Alones_TooManyEmotes von aloneluvsya; eigener Lade-Code, Vergleich 22.11.: 0 % gleiche Zeilen)
// Gleiche Funktion: lädt 64 zusätzliche Emotes + 65 Musikstücke aus dem Asset-Bundle "aloneemotes" des Original-Pakets
// (wird NICHT mit LethalFlow ausgeliefert; das Paket muss installiert sein, enthält keine Skripte – geprüft am 05.11. per UnityPy) in TooManyEmotes.
// Gleiche Reihenfolge wie bisher: erst Alone's Emotes, danach der Emote-Fix (Stufen/Seltenheit).
//
// Verbessert gegenüber dem Original (eigene Korrekturen):
// 1. Das Bundle wird nur einmal nach Animationen und einmal nach Audio durchsucht (Original: Animationen zweimal).
// 2. Fehlt das Bundle oder TooManyEmotes, bleibt nur dieses Modul aus (Original: Absturz der Mod beim Start).
// Rein lokal (wie im Original). Alle Spieler sollten es trotzdem haben, damit die Emote-Listen gleich sind.

using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.EmoteFix
{
    internal static class AloneEmotes
    {
        /// <summary>Animationsnamen der 64 Alone's Emotes (0.71).</summary>
        internal static readonly HashSet<string> Names = new HashSet<string>();
        internal static void Install()
        {
            if (AccessTools.TypeByName("TooManyEmotes.EmotesManager") == null) { LethalFlowPlugin.Log.LogInfo("TooManyEmotes nicht installiert – Alone's Emotes übersprungen."); return; }
            string path = FindBundle();
            if (path == null) { LethalFlowPlugin.Log.LogWarning("Alone's Emotes: Bundle \"aloneemotes\" nicht gefunden – Modul aus."); return; }
            LethalFlowPlugin.Log.LogInfo("Alone's Emotes: Bundle aus " + path);
            Load(path);
        }

        // 1.2.0 (Wunsch 23.11.): nur noch aus einem eingeschalteten Original-Paket (Datei "aloneemotes").
        // Ein abgeschaltetes Paket ("aloneemotes.old") und eine Kopie in LethalFlow/assets werden nicht mehr benutzt.
        private static string FindBundle()
        {
            foreach (var f in Directory.GetFiles(BepInEx.Paths.PluginPath, "aloneemotes", SearchOption.AllDirectories))
                if (Path.GetFileName(f) == "aloneemotes") return f;
            return null;
        }

        // Eigene Methode, damit TooManyEmotes-Typen nur geladen werden, wenn TooManyEmotes da ist
        private static void Load(string path)
        {
            var bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null) { LethalFlowPlugin.Log.LogWarning("Alone's Emotes: Bundle nicht ladbar – Modul aus."); return; }

            var anims = bundle.LoadAllAssets<AnimationClip>();
            foreach (var a in anims) if (a != null) Names.Add(a.name);
            TooManyEmotes.Plugin.complementaryAnimationClips.AddRange(anims);
            TooManyEmotes.Plugin.customAnimationClipsHash.UnionWith(anims);
            TooManyEmotes.Plugin.customAnimationClips.AddRange(anims);

            var audio = bundle.LoadAllAssets<AudioClip>();
            var dict = Traverse.CreateWithType("TooManyEmotes.Audio.AudioManager").Field("audioClipsDictDmca").GetValue() as Dictionary<string, AudioClip>;
            var loaded = Traverse.CreateWithType("TooManyEmotes.Audio.AudioManager").Field("loadedAudioClips").GetValue() as HashSet<AudioClip>;
            var loadedDmca = Traverse.CreateWithType("TooManyEmotes.Audio.AudioManager").Field("loadedAudioClipsDmca").GetValue() as HashSet<AudioClip>;
            if (dict != null && loaded != null && loadedDmca != null)
                foreach (var a in audio)
                {
                    if (!dict.ContainsKey(a.name)) dict[a.name] = a;
                    loaded.Add(a);
                    loadedDmca.Add(a);
                }
            else LethalFlowPlugin.Log.LogError("Alone's Emotes: Audio-Liste von TooManyEmotes nicht gefunden – Emotes ohne Musik.");

            TooManyEmotes.EmotesManager.BuildEmotesList();
            foreach (var a in anims) TooManyEmotes.AdditionalEmoteData.SetEmoteDoesNotUseBoombox(a.name);
            LethalFlowPlugin.Log.LogInfo($"Alone's Emotes: {anims.Length} Emotes, {audio.Length} Musikstücke geladen.");
        }
    }
}

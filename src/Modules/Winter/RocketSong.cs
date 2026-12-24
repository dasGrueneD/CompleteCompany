// Winterlook: Die Lieferrakete spielt ein Weihnachtslied statt ihrer Eiswagen-Musik (Bestellungen und Fahrzeug-Lieferung).
// Getauscht werden nur die Clips der vier Musikquellen. An- und Ausschalten, Schleife, Lautstärke und Reichweite macht weiter das Spiel.
using System.Collections.Generic;
using UnityEngine;
using LethalFlow.Modules.Gameplay.Feel;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class RocketSong
    {
        private static ItemDropship rocket;
        private static readonly List<(AudioSource src, AudioClip old, bool far)> music = new List<(AudioSource, AudioClip, bool)>();
        private static AudioClip near, far;
        private static bool active;

        internal static void OnStart(ItemDropship __instance)
        {
            rocket = __instance;
            music.Clear();
            active = false;
        }

        internal static void Refresh(bool run)
        {
            run &= WinterLook.song.Value;
            if (rocket == null || run == active) return;
            if (run)
            {
                if (near == null) near = Load("rakete.wav");
                if (far == null) far = Load("rakete_fern.wav");   // dumpfer, wie die Fern-Version des Spiels
                if (near == null || far == null) return;
                if (music.Count == 0)
                    foreach (var a in rocket.GetComponentsInChildren<AudioSource>(true))
                        if (a.clip != null && a.clip.name.StartsWith("IcecreamTruck")) music.Add((a, a.clip, a.clip.name.EndsWith("Far")));
                if (music.Count == 0) LethalFlowPlugin.Log.LogWarning("Winterlook: Musik der Lieferrakete nicht gefunden.");
            }
            active = run;
            foreach (var (src, old, isFar) in music)
            {
                if (src == null) continue;
                bool playing = src.isPlaying;
                src.clip = !run ? old : isFar ? far : near;
                src.loop = true;
                if (playing) src.Play();
            }
        }

        private static AudioClip Load(string file)
        {
            var c = Wav.Load(WinterAssets.File(file), "LF_" + file);
            if (c != null) Object.DontDestroyOnLoad(c);
            return c;
        }
    }
}

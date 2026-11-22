// Fix-Modul: Mehr gleichzeitige Sounds (0.28, Idee von LCMaxSoundsFix 1.2.0 von Hardy; eigener Code, Vergleich 22.11.: 0 % gleiche Zeilen).
// Unity spielt im Spiel nur 40 Sounds gleichzeitig hörbar ab, danach werden z. B. Schritte oder Monster verschluckt.
// Hier: 128 hörbare und 1024 verwaltete Stimmen (Werte einstellbar). Rein lokal.

using System;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class MaxSounds
    {
        private static readonly int[] Valid = { 32, 50, 64, 100, 128, 256, 512, 1024 };
        private static BepInEx.Configuration.ConfigEntry<int> real, virt;

        internal static void Install()
        {
            real = LethalFlowPlugin.Cfg.Bind("Sounds", "Hörbare Sounds gleichzeitig", 128, "Wie viele Sounds gleichzeitig hörbar sein dürfen (Spiel: 40). Erlaubt: 32, 50, 64, 100, 128, 256, 512, 1024.");
            virt = LethalFlowPlugin.Cfg.Bind("Sounds", "Verwaltete Sounds", 1024, "Wie viele Sounds das Spiel insgesamt verwaltet (Spiel: 512).");
            real.SettingChanged += (s, e) => Apply();
            virt.SettingChanged += (s, e) => Apply();
            Apply();
        }

        private static int Snap(int v)
        {
            int best = Valid[0];
            foreach (var x in Valid) if (Math.Abs(x - v) < Math.Abs(best - v)) best = x;
            return best;
        }

        private static void Apply()
        {
            try
            {
                var c = AudioSettings.GetConfiguration();
                int r = Snap(real.Value), v = Math.Max(Snap(virt.Value), r);
                if (c.numRealVoices == r && c.numVirtualVoices == v) return;
                c.numRealVoices = r;
                c.numVirtualVoices = v;
                AudioSettings.Reset(c);
                LethalFlowPlugin.Log.LogInfo($"Sounds: {r} hörbar, {v} verwaltet.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Sounds: " + e.Message); }
        }
    }
}

// Gameplay-Modul: Wetter-Bonus (0.42.8 09.11.)
// Gefährliches Wetter macht die Beute mehr wert: Regen x1, Nebel x1,5, Sturm x2, Flut x3, Finsternis x5 (einstellbar).
// Nur der Host rechnet: Er multipliziert die Werte, bevor das Spiel sie an alle schickt (RoundManager.waitForScrapToSpawnToSync).
// Dadurch sehen alle denselben Wert, und auch die Gesamtsumme der Runde stimmt. Betrifft den normal gespawnten Schrott
// (nicht Bienenstock, Apparat oder Belohnungen).

using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.LateGame
{
    internal static class WeatherBonus
    {
        private static BepInEx.Configuration.ConfigEntry<float> rainy, stormy, foggy, flooded, eclipsed;
        internal static bool Active { get; private set; }

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Wetter-Bonus";
            rainy = c.Bind(S, "Regen (Rainy)", 1f, "Faktor auf den Schrottwert bei Regen. Nur der Host zählt.");
            foggy = c.Bind(S, "Nebel (Foggy)", 1.5f, "Faktor bei Nebel.");
            stormy = c.Bind(S, "Sturm (Stormy)", 2f, "Faktor bei Gewitter.");
            flooded = c.Bind(S, "Flut (Flooded)", 3f, "Faktor bei Überflutung.");
            eclipsed = c.Bind(S, "Finsternis (Eclipsed)", 5f, "Faktor bei Sonnenfinsternis.");
            // Faktoren des Hosts an alle, damit Jarvis überall dieselbe Zahl ansagt
            Net.HostSync.Register("wb.rainy", () => rainy.Value, 1f);
            Net.HostSync.Register("wb.foggy", () => foggy.Value, 1f);
            Net.HostSync.Register("wb.stormy", () => stormy.Value, 1f);
            Net.HostSync.Register("wb.flooded", () => flooded.Value, 1f);
            Net.HostSync.Register("wb.eclipsed", () => eclipsed.Value, 1f);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(RoundManager), "waitForScrapToSpawnToSync"), prefix: new HarmonyMethod(typeof(WeatherBonus), nameof(Scale)));
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Wetter-Bonus: aktiv.");
        }

        internal static float Factor(LevelWeatherType w)
        {
            if (!Active) return 1f;
            switch (w)
            {
                case LevelWeatherType.Rainy: return Net.HostSync.Get("wb.rainy");
                case LevelWeatherType.Foggy: return Net.HostSync.Get("wb.foggy");
                case LevelWeatherType.Stormy: return Net.HostSync.Get("wb.stormy");
                case LevelWeatherType.Flooded: return Net.HostSync.Get("wb.flooded");
                case LevelWeatherType.Eclipsed: return Net.HostSync.Get("wb.eclipsed");
                default: return 1f;
            }
        }

        /// <summary>Für Jarvis: ", Beute mal zwei" oder leer, wenn kein Bonus (x1).</summary>
        internal static string Spoken(LevelWeatherType w)
        {
            float f = Factor(w);
            if (Mathf.Abs(f - 1f) < 0.01f) return "";
            if (L.JarvisEn) return ", loot times " + (Mathf.Abs(f - 1.5f) < 0.01f ? "one and a half" : f.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));   // 0.75
            string[] words = { "null", "eins", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn" };
            string n;
            if (Mathf.Abs(f - 1.5f) < 0.01f) n = "eineinhalb";
            else if (Mathf.Abs(f - Mathf.Round(f)) < 0.01f && f <= 10f) n = words[Mathf.RoundToInt(f)];
            else n = f.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));
            return ", Beute mal " + n;
        }

        public static void Scale(int[] scrapValues)
        {
            var lvl = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevel : null;
            if (scrapValues == null || lvl == null) return;
            float f = Mathf.Clamp(Factor(lvl.currentWeather), 0.1f, 20f);
            if (Mathf.Approximately(f, 1f)) return;
            long before = 0, after = 0;
            for (int i = 0; i < scrapValues.Length; i++)
            {
                before += scrapValues[i];
                scrapValues[i] = Mathf.Max(1, Mathf.RoundToInt(scrapValues[i] * f));
                after += scrapValues[i];
            }
            LethalFlowPlugin.Log.LogInfo($"Wetter-Bonus: {lvl.currentWeather} x{f:0.##}, {scrapValues.Length} Teile, Wert {before} -> {after}.");
        }
    }
}

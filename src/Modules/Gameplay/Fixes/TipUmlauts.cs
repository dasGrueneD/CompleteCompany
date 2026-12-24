using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    /// <summary>
    /// Der Schrift der gelben Hinweise fehlen ä, ö, ü und ß. Das Spiel zeichnet sie zur Laufzeit als grobes Raster nach,
    /// darum wirken sie viel fetter als der Rest. Hier kommen sie stattdessen aus der glatten Fassung derselben Schrift.
    /// </summary>
    internal static class TipUmlauts
    {
        private const string Umlauts = "äöüÄÖÜß";

        internal static void Install() =>
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Start"), postfix: new HarmonyMethod(typeof(TipUmlauts), nameof(HudStart)));

        public static void HudStart(HUDManager __instance)
        {
            try
            {
                foreach (var font in new[] { __instance.tipsPanelBody, __instance.tipsPanelHeader }.Where(t => t != null && t.font != null).Select(t => t.font).Distinct())
                    Fix(font);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Umlaute] " + e.Message); }
        }

        private static void Fix(TMP_FontAsset font)
        {
            if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic || !font.atlasRenderMode.ToString().StartsWith("RASTER")) return;
            var smooth = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f != font
                && f.name.StartsWith("3270", StringComparison.OrdinalIgnoreCase)
                && f.atlasRenderMode.ToString().StartsWith("SDF")
                && Umlauts.All(c => f.HasCharacter(c)));
            if (smooth == null) { LethalFlowPlugin.Log.LogWarning($"[Umlaute] Keine glatte Schrift für {font.name} gefunden."); return; }

            // Static: sonst rastert TextMeshPro fehlende Zeichen selbst, bevor es in der Ersatzschrift sucht
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            foreach (var c in Umlauts) font.characterLookupTable.Remove(c);   // schon gerasterte verwerfen
            if (font.fallbackFontAssetTable == null) font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            if (!font.fallbackFontAssetTable.Contains(smooth)) font.fallbackFontAssetTable.Insert(0, smooth);
            LethalFlowPlugin.Log.LogInfo($"[Umlaute] {font.name} nimmt Umlaute aus {smooth.name}.");
        }
    }
}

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

        /// <summary>Strichstärke der Umlaute, aus den Bildern von 1.11.0 und 1.11.1 berechnet (0 = zu dünn).</summary>
        internal static float Dilate = 0.25f;
        private static TMP_FontAsset raster, smooth;

        internal static void Install()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Start"), postfix: new HarmonyMethod(typeof(TipUmlauts), nameof(HudStart)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(TMP_MaterialManager), nameof(TMP_MaterialManager.GetFallbackMaterial), new[] { typeof(Material), typeof(Material) }),
                postfix: new HarmonyMethod(typeof(TipUmlauts), nameof(CleanMaterial)));
        }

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
            var mode = $"{font.name} ({font.atlasPopulationMode}, {font.atlasRenderMode})";
            if (!font.atlasRenderMode.ToString().StartsWith("RASTER")) { LethalFlowPlugin.Log.LogInfo($"[Umlaute] {mode} ist schon glatt, nichts zu tun."); return; }
            var found = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f != font
                && f.name.StartsWith("3270", StringComparison.OrdinalIgnoreCase)
                && f.atlasRenderMode.ToString().StartsWith("SDF")
                && Umlauts.All(c => f.HasCharacter(c)));
            if (found == null) { LethalFlowPlugin.Log.LogWarning($"[Umlaute] Keine glatte Schrift für {mode} gefunden."); return; }

            // Static: sonst rastert TextMeshPro fehlende Zeichen selbst, bevor es in der Ersatzschrift sucht
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            foreach (var c in Umlauts) font.characterLookupTable.Remove(c);   // schon gerasterte verwerfen
            if (font.fallbackFontAssetTable == null) font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            font.fallbackFontAssetTable.Remove(found);
            font.fallbackFontAssetTable.Insert(0, found);   // vor den allgemeinen Ersatzschriften des Spiels
            raster = font;
            smooth = found;
            LethalFlowPlugin.Log.LogInfo($"[Umlaute] {mode} nimmt Umlaute aus {found.name}.");
        }

        /// <summary>
        /// TextMeshPro überträgt Strichstärke und Umriss der Rasterschrift auf die Ersatzschrift. Beim Raster sieht man davon nichts,
        /// eine glatte Schrift wird dadurch fett. Darum behalten die Umlaute ihr eigenes Material, etwas kräftiger, und übernehmen nur die Farbe.
        /// </summary>
        public static void CleanMaterial(Material sourceMaterial, Material targetMaterial, Material __result)
        {
            if (raster == null || smooth == null || targetMaterial != smooth.material || __result == targetMaterial) return;
            if (sourceMaterial.GetTexture(ShaderUtilities.ID_MainTex) != raster.atlasTexture) return;
            __result.shader = targetMaterial.shader;
            __result.CopyPropertiesFromMaterial(targetMaterial);
            __result.SetFloat(ShaderUtilities.ID_FaceDilate, Dilate);
            __result.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
            __result.SetFloat(ShaderUtilities.ID_WeightBold, 0f);
            if (sourceMaterial.HasProperty(ShaderUtilities.ID_FaceColor))
                __result.SetColor(ShaderUtilities.ID_FaceColor, sourceMaterial.GetColor(ShaderUtilities.ID_FaceColor));
        }
    }
}

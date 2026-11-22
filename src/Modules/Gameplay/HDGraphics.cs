// Gameplay-Modul: HD-Grafik (ersetzt HDLCPatch 1.4.1 von MintyMods)
// Gleiche Wirkung wie das Original: höhere Render-Auflösung (Standard 2,233 × 860x520 ≈ 1920x1080), LOD-Distanz,
// Nebel-Qualität, Post-Processing, Vegetation, Kantenglättung, Textur-Qualität, scharfe Steam-Profilbilder,
// Terminal-Text in passender Auflösung und korrekt platzierte Scan-Markierungen. Gleiche Formeln, gleiche Werte,
// gleiche Zeitpunkte (Spieler-Start und jede Level-Generierung) → der Look bleibt identisch.
// Eure Config-Werte (alles Standard) sind übernommen, Abschnitt [HD-Grafik].
//
// Nicht übernommen: Die Schatten-Einstellung braucht die Mod "HDLethalCompany", die bei euch nicht installiert ist.
// Im Original war sie deshalb ohnehin abgeschaltet (DisableShadowConfig = true).
//
// Verbessert gegenüber dem Original (eigene Korrekturen, entsprechen dem bisherigen Modul "HDLCPatch Einmal-Anwendung"):
// 1. Kameras und Nebel-Volumes werden pro Durchgang EINMAL eingestellt statt einmal pro Spieler-Slot
//    (mit 12 Slots vorher 12× dieselbe Arbeit, gemessen ~2,5 s beim Laden und ~190–290 ms pro Landung).
// 2. Render-Texturen werden nur neu angelegt, wenn sich die Größe wirklich ändert.
// 3. Textur-Qualität (Mipmap-Limit) wird nur gesetzt, wenn sie sich ändert (sonst lädt Unity ggf. Texturen neu).
// 4. Keine 3 Log-Zeilen pro Spieler-Slot mehr.
// 5. Die Patches auf RoundManager.GenerateNewFloor erwarteten im Original fälschlich einen Spieler als __instance;
//    hier ohne Parameter.
// 6. Änderungen in LethalConfig wirken sofort (im Original nur, wenn LethalConfig beim Start erkannt wurde).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay
{
    internal static class HDGraphics
    {
        public enum QualitySetting { VeryLow, Low, Medium, High }
        public enum FogQualitySetting { Minimal, VeryLow, Low, Medium, High, VeryHigh, Extreme }
        public enum FogSettingMethod { Sliders, Presets }
        public enum ResolutionSettingMethod { ScaleSlider, Presets, Custom }
        public enum Quality { Leistung, Ausgewogen, Scharf, EigenerWert } // 0.57
        public enum ResolutionPreset { R640x480, R1280x720, R1920x1080, R2560x1440, R3840x2160 }
        public enum AntiAliasingSetting { FAA, TAA, SMAA }
        public enum WideSetting { Automatisch, An, Aus }

        private const string S = "HD-Grafik";
        private static BepInEx.Configuration.ConfigEntry<float> resScale, fogBudget, fogDepthRatio;
        private static BepInEx.Configuration.ConfigEntry<Quality> quality;
        private static BepInEx.Configuration.ConfigEntry<int> resWidth, resHeight;
        private static BepInEx.Configuration.ConfigEntry<bool> enableFog, enablePost, enableFoliage, enableResOverride, enableAA, steamFix,
            noLOD, noResolution, noCatwalkRemoval, noPost, noFoliage, noTerminalFix, noTexture, noFog;
        private static BepInEx.Configuration.ConfigEntry<QualitySetting> lodQuality, textureQuality;
        private static BepInEx.Configuration.ConfigEntry<FogQualitySetting> fogQuality;
        private static BepInEx.Configuration.ConfigEntry<FogSettingMethod> fogMethod;
        private static BepInEx.Configuration.ConfigEntry<ResolutionSettingMethod> resMethod;
        private static BepInEx.Configuration.ConfigEntry<ResolutionPreset> resPreset;
        private static BepInEx.Configuration.ConfigEntry<AntiAliasingSetting> aaMode;
        private static BepInEx.Configuration.ConfigEntry<WideSetting> wide;
        private static bool wideOn;

        private static bool canChangeFog, startCalled, origScaleSet;
        private static int renderW = 1, renderH = 1, passCount;
        private static readonly AccessTools.FieldRef<HUDManager, Dictionary<RectTransform, ScanNodeProperties>> scanNodes =
            AccessTools.FieldRefAccess<HUDManager, Dictionary<RectTransform, ScanNodeProperties>>("scanNodes");

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            // 0.57: Qualität als Auswahl (wirkt sofort), Faktor als Schieber für "Eigener Wert"
            quality = c.Bind(S, "Qualität", Quality.EigenerWert, "Leistung = Faktor 1.6 (98 FPS), Ausgewogen = 1.9 (77 FPS), Scharf = 2.233 (≈1920x1080, 62 FPS), Eigener Wert = „Auflösung Faktor“ unten. Gemessen mit GTX 1070 draußen am Schiff. Wirkt sofort.");
            resScale = c.Bind(S, "Auflösung Faktor", 2.233f, new BepInEx.Configuration.ConfigDescription("Nur bei Qualität „Eigener Wert“. 1.0 = 860x520 | 1.6 = 98 FPS | 1.9 = 77 FPS | 2.233 ≈ 1920x1080 = 62 FPS (GTX 1070, draußen am Schiff) | 2.977 = 2560x1440 | 4.465 = 3840x2160. Wirkt sofort.", new BepInEx.Configuration.AcceptableValueRange<float>(1f, 4.5f)));
            enableResOverride = c.Bind(S, "Auflösung überschreiben", true, "EnableResolutionOverride: aus = Vanilla 860x520.");
            resMethod = c.Bind(S, "Auflösung Methode", ResolutionSettingMethod.ScaleSlider, "ResolutionMethod: ScaleSlider (Faktor), Presets oder Custom.");
            resPreset = c.Bind(S, "Auflösung Preset", ResolutionPreset.R1920x1080, "ResolutionPreset (nur bei Methode Presets).");
            resWidth = c.Bind(S, "Auflösung Breite", 1920, "ResolutionWidth (nur bei Methode Custom).");
            resHeight = c.Bind(S, "Auflösung Höhe", 1080, "ResolutionHeight (nur bei Methode Custom).");
            enableFog = c.Bind(S, "Nebel", true, "EnableFog: Nebel an/aus.");
            fogMethod = c.Bind(S, "Nebel Methode", FogSettingMethod.Presets, "FogQualitySettingMethod: Presets oder Sliders.");
            fogQuality = c.Bind(S, "Nebel Qualität", FogQualitySetting.Low, "FogQuality (nur bei Presets). Niedriger = weniger GPU-Last.");
            fogDepthRatio = c.Bind(S, "Nebel ResolutionDepthRatio", 0.3f, "FogResolutionDepthRatio (nur bei Sliders).");
            fogBudget = c.Bind(S, "Nebel VolumetricFogBudget", 0.3f, "VolumetricFogBudget (nur bei Sliders).");
            lodQuality = c.Bind(S, "LOD Qualität", QualitySetting.High, "LODQuality: Detail-Distanz. Niedriger = weniger GPU-Last.");
            noCatwalkRemoval = c.Bind(S, "Catwalk-LOD nicht entfernen", false, "DisableCatwalkLODRemoval (nur relevant bei LOD VeryLow).");
            textureQuality = c.Bind(S, "Textur Qualität", QualitySetting.High, "TextureQuality: Textur-Auflösung.");
            steamFix = c.Bind(S, "Steam-Profilbilder scharf", true, "SteamProfileImageFix.");
            enablePost = c.Bind(S, "Post-Processing", true, "EnablePostProcessing: Farbkorrektur-Effekt.");
            enableFoliage = c.Bind(S, "Vegetation", true, "EnableFoliage.");
            enableAA = c.Bind(S, "Kantenglättung", false, "EnableAntiAliasing.");
            aaMode = c.Bind(S, "Kantenglättung Modus", AntiAliasingSetting.FAA, "AAMode: FAA, TAA oder SMAA.");
            noLOD = c.Bind(S, "Kompatibilität: LOD nicht anfassen", false, "DisableLODConfig.");
            noResolution = c.Bind(S, "Kompatibilität: Auflösung nicht anfassen", false, "DisableResolutionConfig (wenn eine andere Mod die Auflösung steuert).");
            noPost = c.Bind(S, "Kompatibilität: Post-Processing nicht anfassen", false, "DisablePostProcessConfig.");
            noFoliage = c.Bind(S, "Kompatibilität: Vegetation nicht anfassen", false, "DisableFoliageConfig.");
            noTerminalFix = c.Bind(S, "Kompatibilität: Terminal-Auflösung nicht anfassen", false, "DisableTerminalResolutionFix.");
            noTexture = c.Bind(S, "Kompatibilität: Texturen nicht anfassen", false, "DisableTextureConfig.");
            noFog = c.Bind(S, "Kompatibilität: Nebel nicht anfassen", false, "DisableFogConfig.");
            wide = c.Bind(S, "Ultrawide", WideSetting.Automatisch, "0.45 (ersetzt LethallyWide): Bild füllt breite Monitore (21:9, 32:9) ohne schwarze Ränder. Automatisch = an, wenn der Bildschirm breiter als 16:9 ist. Nur lokal.");

            // Änderungen (z. B. über LethalConfig im Spiel) sofort anwenden
            c.SettingChanged += (_, e) => { if (e.ChangedSetting.Definition.Section == S) Apply(); };

            var t = typeof(HDGraphics);
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "Start"), prefix: new HarmonyMethod(t, nameof(PlayerStart)));
            h.Patch(AccessTools.Method(typeof(MenuManager), "SetLoadingScreen"), prefix: new HarmonyMethod(t, nameof(LoadingScreen)));
            h.Patch(AccessTools.Method(typeof(RoundManager), "GenerateNewFloor"), prefix: new HarmonyMethod(t, nameof(FloorPrefix)), postfix: new HarmonyMethod(t, nameof(FloorPostfix)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "GetTextureFromImage"), postfix: new HarmonyMethod(t, nameof(AvatarTexture)));
            h.Patch(AccessTools.Method(typeof(Terminal), "TextPostProcess"), postfix: new HarmonyMethod(t, nameof(TerminalText)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "UpdateScanNodes"), postfix: new HarmonyMethod(t, nameof(ScanNodes)));
            FlowRunner.I.StartCoroutine(WatchScreen());
            LethalFlowPlugin.Log.LogInfo("HD-Grafik: aktiv.");
        }

        // 0.60: Bildschirmgröße beobachten (Fenster-/Vollbild-Wechsel, Auflösung im Spiel geändert, Alt+Enter).
        // Vorher wurde Ultrawide nur beim Spielerstart berechnet; bei späterem Wechsel blieb das Bild 16:9
        // mit schwarzen Rändern und HUD/Chat/Tipps blieben mittig statt an den Bildschirmrändern.
        private static int lastW, lastH;
        private static System.Collections.IEnumerator WatchScreen()
        {
            var wait = new WaitForSecondsRealtime(1f);
            while (true)
            {
                yield return wait;
                if (Screen.width == lastW && Screen.height == lastH) continue;
                bool first = lastW == 0;
                lastW = Screen.width; lastH = Screen.height;
                if (first || !startCalled) continue;   // erster Wert bzw. noch kein Spiel: PlayerStart rechnet ohnehin
                try { SetResolution(); LethalFlowPlugin.Log.LogInfo($"HD-Grafik: Bildschirm jetzt {lastW}x{lastH}, Bild neu angepasst (Ultrawide {(wideOn ? "an" : "aus")})."); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("HD-Grafik: Bildschirmwechsel: " + e.Message); }
            }
        }

        // ---------------- Zeitpunkte wie im Original ----------------
        public static void LoadingScreen() { startCalled = false; }

        public static void PlayerStart()
        {
            if (startCalled) return;
            canChangeFog = true; startCalled = true;
            Apply();
        }

        public static void FloorPrefix() { canChangeFog = false; }

        public static void FloorPostfix()
        {
            canChangeFog = true;
            Apply();
            if (lodQuality.Value == QualitySetting.VeryLow && !noCatwalkRemoval.Value)
                foreach (var o in Resources.FindObjectsOfTypeAll(typeof(LODGroup)))
                    if (o is LODGroup g && g.gameObject.name == "CatwalkStairs") g.enabled = false;
        }

        // ---------------- Anwenden (einmal pro Durchgang) ----------------
        private static void Apply()
        {
            var sw = Stopwatch.StartNew();
            try
            {
                bool any = false;
                foreach (var cam in Resources.FindObjectsOfTypeAll<HDAdditionalCameraData>())
                {
                    string n = cam.gameObject.name;
                    if (n == "MapCamera") continue;
                    any = true;
                    cam.customRenderingSettings = true;
                    if (!noFog.Value && canChangeFog)
                    {
                        cam.renderingPathCustomFrameSettingsOverrideMask.mask[28u] = true;
                        cam.renderingPathCustomFrameSettings.SetEnabled((FrameSettingsField)28, enableFog.Value);
                    }
                    if (!noPost.Value)
                    {
                        cam.renderingPathCustomFrameSettingsOverrideMask.mask[6u] = true;
                        cam.renderingPathCustomFrameSettings.SetEnabled((FrameSettingsField)6, enablePost.Value);
                    }
                    if (!noLOD.Value) SetLOD(cam);
                    if (!noFoliage.Value)
                    {
                        var c = cam.GetComponent<Camera>();
                        c.cullingMask = enableFoliage.Value ? (c.cullingMask | 0x400) : (c.cullingMask & -1025);
                    }
                    if (n != "SecurityCamera" && n != "ShipCamera") SetAA(cam);
                }
                if (any && !noFog.Value && canChangeFog) SetFogVolumes();
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("HD-Grafik: Kamera-Einstellungen fehlgeschlagen: " + e); }

            try { SetResolution(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("HD-Grafik: Auflösung fehlgeschlagen: " + e); }

            if (!noTexture.Value)
            {
                int limit = 3 - (int)textureQuality.Value;
                if (QualitySettings.globalTextureMipmapLimit != limit) QualitySettings.globalTextureMipmapLimit = limit;
            }
            passCount++;
            LethalFlowPlugin.Log.LogInfo($"HD-Grafik: Einstellungen #{passCount} angewendet in {sw.ElapsedMilliseconds} ms ({renderW}x{renderH}).");
        }

        private static void SetLOD(HDAdditionalCameraData cam)
        {
            cam.renderingPathCustomFrameSettingsOverrideMask.mask[60u] = true;
            cam.renderingPathCustomFrameSettingsOverrideMask.mask[61u] = true;
            cam.renderingPathCustomFrameSettings.SetEnabled((FrameSettingsField)60, true);
            cam.renderingPathCustomFrameSettings.SetEnabled((FrameSettingsField)61, true);
            cam.renderingPathCustomFrameSettings.lodBiasMode = (LODBiasMode)2;
            switch (lodQuality.Value)
            {
                case QualitySetting.VeryLow: cam.renderingPathCustomFrameSettings.lodBias = 0.6f; break;
                case QualitySetting.Low: cam.renderingPathCustomFrameSettings.lodBias = 0.9f; break;
                case QualitySetting.Medium: cam.renderingPathCustomFrameSettings.lodBias = 1.6f; break;
                case QualitySetting.High: cam.renderingPathCustomFrameSettings.lodBias = 2.3f; break;
            }
        }

        private static void SetAA(HDAdditionalCameraData cam)
        {
            if (!enableAA.Value) { cam.antialiasing = (HDAdditionalCameraData.AntialiasingMode)0; return; }
            switch (aaMode.Value)
            {
                case AntiAliasingSetting.FAA: cam.antialiasing = (HDAdditionalCameraData.AntialiasingMode)1; break;
                case AntiAliasingSetting.TAA: cam.antialiasing = (HDAdditionalCameraData.AntialiasingMode)2; break;
                default: cam.antialiasing = (HDAdditionalCameraData.AntialiasingMode)3; break;
            }
        }

        private static void SetFogVolumes()
        {
            var enabled = new BoolParameter(enableFog.Value, false);
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v.sharedProfile == null || !v.sharedProfile.TryGet<Fog>(out var fog)) continue;
                fog.enabled = enabled;
                fog.quality.Override(3);
                if (fogMethod.Value == FogSettingMethod.Presets)
                {
                    switch (fogQuality.Value)   // "VeryHigh" ändert wie im Original nichts
                    {
                        case FogQualitySetting.Minimal: fog.volumetricFogBudget = 0.01f; fog.resolutionDepthRatio = 0.1f; break;
                        case FogQualitySetting.VeryLow: fog.volumetricFogBudget = 0.025f; fog.resolutionDepthRatio = 0.2f; break;
                        case FogQualitySetting.Low: fog.volumetricFogBudget = 0.1f; fog.resolutionDepthRatio = 0.45f; break;
                        case FogQualitySetting.Medium: fog.volumetricFogBudget = 0.35f; fog.resolutionDepthRatio = 0.6f; break;
                        case FogQualitySetting.High: fog.volumetricFogBudget = 0.55f; fog.resolutionDepthRatio = 0.7f; break;
                        case FogQualitySetting.Extreme: fog.volumetricFogBudget = 0.75f; fog.resolutionDepthRatio = 0.8f; break;
                    }
                }
                else { fog.volumetricFogBudget = fogBudget.Value; fog.resolutionDepthRatio = fogDepthRatio.Value; }
            }
        }

        private static float Factor =>
            quality.Value == Quality.Leistung ? 1.6f : quality.Value == Quality.Ausgewogen ? 1.9f : quality.Value == Quality.Scharf ? 2.233f : Mathf.Clamp(resScale.Value, 1f, 4.5f);

        private static void SetResolution()
        {
            if (noResolution.Value) return;
            int w = 860, h = 520;
            if (resMethod.Value == ResolutionSettingMethod.ScaleSlider)
            {
                float f = Factor;
                w = (int)Math.Round(860f * f, 0);
                h = (int)Math.Round(520f * f, 0);
            }
            else if (resMethod.Value == ResolutionSettingMethod.Presets)
            {
                switch (resPreset.Value)
                {
                    case ResolutionPreset.R640x480: w = 640; h = 480; break;
                    case ResolutionPreset.R1280x720: w = 1280; h = 720; break;
                    case ResolutionPreset.R1920x1080: w = 1920; h = 1080; break;
                    case ResolutionPreset.R2560x1440: w = 2560; h = 1440; break;
                    case ResolutionPreset.R3840x2160: w = 3840; h = 2160; break;
                }
            }
            else { w = resWidth.Value; h = resHeight.Value; }
            if (!enableResOverride.Value) { w = 860; h = 520; }
            // 0.45 Ultrawide: Breite an das Seitenverhältnis des Bildschirms anpassen, Höhe bleibt
            float screenAspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            wideOn = wide.Value == WideSetting.An || (wide.Value == WideSetting.Automatisch && screenAspect > 1.85f);
            if (wideOn) w = Mathf.RoundToInt(h * screenAspect);
            SetPanelAspect(wideOn ? (float)w / h : -1f);
            renderW = w; renderH = h;

            foreach (var p in Object.FindObjectsOfType<PlayerControllerB>())
            {
                var cam = p.gameplayCamera;
                if (cam == null) continue;
                cam.aspect = (float)w / h;
                var tex = cam.targetTexture;
                if (tex != null && (tex.width != w || tex.height != h)) { tex.Release(); tex.width = w; tex.height = h; tex.Create(); }
            }
        }

        // Panel = Spielbild, IngamePlayerHUD = HUD (Chat, Leisten, Tipps). Beide haben einen eigenen
        // AspectRatioFitter (1,76 bzw. 1,77). 0.60.1: auch das HUD wird verbreitert, sonst bleiben Chat und
        // Tipps auf Ultrawide im 16:9-Bereich in der Mitte. Abstände zum Rand bleiben wie bei 16:9.
        private static readonly Dictionary<string, float> aspectOrig = new Dictionary<string, float>();
        private static void SetPanelAspect(float aspect)
        {
            SetFitter("Systems/UI/Canvas/Panel", aspect);
            SetFitter("Systems/UI/Canvas/IngamePlayerHUD", aspect);
        }

        private static void SetFitter(string path, float aspect)
        {
            try
            {
                var go = GameObject.Find(path);
                var fit = go != null ? go.GetComponent<UnityEngine.UI.AspectRatioFitter>() : null;
                if (fit == null) return;
                if (!aspectOrig.TryGetValue(path, out var orig)) aspectOrig[path] = orig = fit.aspectRatio;
                float want = aspect > 0f ? aspect : orig;
                if (Mathf.Abs(fit.aspectRatio - want) > 0.001f)
                {
                    fit.aspectRatio = want;
                    LethalFlowPlugin.Log.LogInfo($"HD-Grafik: {go.name} Seitenverhältnis {want:0.###} (Ultrawide {(aspect > 0f ? "an" : "aus")}, Bildschirm {Screen.width}x{Screen.height}).");
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("HD-Grafik Ultrawide: " + e.Message); }
        }

        // ---------------- Kleine Patches wie im Original ----------------
        public static void AvatarTexture(Texture2D __result)
        {
            if (steamFix.Value && __result != null) __result.ignoreMipmapLimit = true;
        }

        public static void TerminalText(Terminal __instance)
        {
            if (noResolution.Value || noTerminalFix.Value) return;
            var tex = __instance.playerScreenTexHighRes;
            if (tex == null) return;
            if (!origScaleSet) { origScaleSet = true; LethalFlowPlugin.Log.LogInfo($"HD-Grafik: Terminal-Textur ursprünglich {tex.width}x{tex.height}."); }
            if (tex.width != renderW)
            {
                tex.Release(); tex.height = renderH; tex.width = renderW; tex.Create();
            }
        }

        public static void ScanNodes(PlayerControllerB playerScript, HUDManager __instance)
        {
            if (noResolution.Value || wideOn || playerScript == null || playerScript.gameplayCamera == null) return; // Ultrawide: Vanilla rechnet mit den echten Ecken
            var nodes = scanNodes(__instance);
            var elems = __instance.scanElements;
            for (int i = 0; i < elems.Length; i++)
            {
                if (!nodes.TryGetValue(elems[i], out var node) || node == null) continue;
                Vector3 v = playerScript.gameplayCamera.WorldToViewportPoint(node.transform.position);
                elems[i].anchoredPosition = new Vector2(-450.65f + 901.3f * v.x, -261.575f + 523.15f * v.y);
            }
        }
    }
}

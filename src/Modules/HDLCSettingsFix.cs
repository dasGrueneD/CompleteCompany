// Modul 3: HDLCPatch – Grafik-Einstellungen nur einmal anwenden
//
// Problem: HDLCGraphicsPatch.SettingsChanged() läuft beim Laden (PlayerControllerB.Start) und bei jeder
// Level-Generierung. Es geht JEDEN Spieler-Slot durch (mit MoreCompany 32!) und macht pro Slot:
//   - SetCameraData(): durchsucht ALLE Kameras im Speicher (Resources.FindObjectsOfTypeAll) und pro Kamera
//     alle Volumes (FindObjectsByType) – obwohl das Ergebnis vom Spieler gar nicht abhängt
//   - SetResolution(): gibt die Render-Textur frei und erzeugt sie neu – auch wenn sie schon passt
//   - 3 Log-Zeilen pro Slot
// Gemessen: ~2,5 s beim Laden + ~190 ms bei jeder Landung.
//
// Lösung: Gleiche Wirkung, aber Kameradaten nur EINMAL setzen und Texturen nur neu anlegen,
// wenn sich die Größe wirklich ändert. Bei einem Fehler läuft automatisch das Original.
//
// 0.2: Auch nach 0.1 blieben ~270–294 ms pro Landung. Ursache: SetCameraData() ruft für JEDE Kamera
// (Spieler-Slots, Bodycams, Schiffskamera, Prefabs …) SetFogQuality() auf, und das sucht jedes Mal ALLE
// Volumes der Szene (FindObjectsByType<Volume>) und schreibt dieselben Nebelwerte in dieselben Profile.
// Neu: Die Volume-Suche + Nebelwerte laufen einmal pro Durchgang, pro Kamera nur noch das billige
// Frame-Setting-Bit (identisch zum Original). Außerdem wird globalTextureMipmapLimit nur gesetzt,
// wenn es sich wirklich ändert (Unity lädt sonst ggf. Texturen neu), und jede Stufe wird gemessen.

using System;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules
{
    internal static class HDLCSettingsFix
    {
        private static Type hdlc, graphics, playerType;
        private static AccessTools.FieldRef<object, Camera> gameplayCamera;
        private static Action<object> setCameraData, setResolution;
        private static Action setTextureQuality;
        private static Func<bool> fogConfigDisabled, enableFog, canChangeFog, textureConfigDisabled;
        private static Func<int> textureQuality;
        private static bool inPass, fogDoneThisPass;
        private static int passCount;

        internal static void Install()
        {
            graphics = AccessTools.TypeByName("HDLethalCompanyPatch.patches.HDLCGraphicsPatch");
            if (graphics == null) { LethalFlowPlugin.Log.LogInfo("HDLCPatch nicht installiert – Modul übersprungen."); return; }
            if (!LethalFlowPlugin.Enabled("HDLCPatch Einmal-Anwendung", "Wendet HDLCPatch-Grafikeinstellungen einmal statt pro Spieler-Slot an (spart ~2,5 s Ladezeit).")) return;

            hdlc = AccessTools.TypeByName("HDLethalCompanyPatch.HDLCPatch");
            playerType = AccessTools.TypeByName("GameNetcodeStuff.PlayerControllerB");
            gameplayCamera = AccessTools.FieldRefAccess<Camera>(playerType, "gameplayCamera");

            var mCam = AccessTools.Method(graphics, "SetCameraData");
            var mRes = AccessTools.Method(graphics, "SetResolution");
            var mTex = AccessTools.Method(graphics, "SetTextureQuality");
            var target = AccessTools.Method(graphics, "SettingsChanged");
            if (mCam == null || mRes == null || mTex == null || target == null) { LethalFlowPlugin.Log.LogWarning("HDLCPatch: erwartete Methoden fehlen (andere Version?) – Modul aus."); return; }
            setCameraData = p => mCam.Invoke(null, new[] { p });
            setResolution = p => mRes.Invoke(null, new[] { p });
            setTextureQuality = () => mTex.Invoke(null, null);

            LethalFlowPlugin.H.Patch(target, prefix: new HarmonyMethod(typeof(HDLCSettingsFix), nameof(SettingsChangedPrefix)));

            // Nebel nur einmal pro Durchgang (0.2)
            var mFog = AccessTools.Method(graphics, "SetFogQuality");
            fogConfigDisabled = CfgBool("DisableFogConfig");
            enableFog = CfgBool("EnableFog");
            textureConfigDisabled = CfgBool("DisableTextureConfig");
            var fCan = AccessTools.Field(graphics, "CanChangeFog");
            if (fCan != null) canChangeFog = () => (bool)fCan.GetValue(null);
            var texEntry = AccessTools.Field(hdlc, "TextureQuality")?.GetValue(null);
            var texValue = texEntry?.GetType().GetProperty("Value");
            if (texValue != null) textureQuality = () => Convert.ToInt32(texValue.GetValue(texEntry));
            if (mFog != null && fogConfigDisabled != null && enableFog != null && canChangeFog != null)
            {
                LethalFlowPlugin.H.Patch(mFog, prefix: new HarmonyMethod(typeof(HDLCSettingsFix), nameof(SetFogQualityPrefix)));
                LethalFlowPlugin.Log.LogInfo("HDLCPatch: Nebel-Suche nur einmal pro Durchgang aktiv.");
            }
            LethalFlowPlugin.Log.LogInfo("HDLCPatch: optimierte Anwendung aktiv.");
        }

        private static Func<bool> CfgBool(string name)
        {
            var entry = AccessTools.Field(hdlc, name)?.GetValue(null);
            var prop = entry?.GetType().GetProperty("Value");
            if (prop == null) return null;
            return () => (bool)prop.GetValue(entry);
        }

        // Pro Kamera: erste Kamera im Durchgang → Original komplett (inkl. Volume-Suche),
        // alle weiteren → nur das Frame-Setting-Bit, genau wie im Original.
        public static bool SetFogQualityPrefix(HDAdditionalCameraData camera)
        {
            if (!inPass) return true;
            try
            {
                if (!fogDoneThisPass) { fogDoneThisPass = true; return true; }
                if (fogConfigDisabled() || !canChangeFog()) return false;
                camera.renderingPathCustomFrameSettingsOverrideMask.mask[28u] = true;
                camera.renderingPathCustomFrameSettings.SetEnabled((FrameSettingsField)28, enableFog());
                return false;
            }
            catch { return true; }
        }

        public static bool SettingsChangedPrefix()
        {
            var sw = Stopwatch.StartNew();
            long tCam = 0, tRes = 0;
            inPass = true; fogDoneThisPass = false;
            try
            {
                var players = Object.FindObjectsOfType(playerType);
                object first = null;
                foreach (var p in players) if (gameplayCamera(p) != null) { first = p; break; }

                if (first != null)
                {
                    setCameraData(first);   // wirkt global auf alle Kameras – einmal reicht
                    tCam = sw.ElapsedMilliseconds;
                    setResolution(first);   // berechnet Zielauflösung + passt die erste Textur an
                    tRes = sw.ElapsedMilliseconds - tCam;

                    bool resolutionDisabled = Traverse.Create(hdlc).Field("DisableResolutionConfig").Property("Value").GetValue<bool>();
                    if (!resolutionDisabled)
                    {
                        int w = Traverse.Create(graphics).Field("RenderResolutionWidth").GetValue<int>();
                        int h = Traverse.Create(graphics).Field("RenderResolutionHeight").GetValue<int>();
                        foreach (var p in players)
                        {
                            if (ReferenceEquals(p, first)) continue;
                            var cam = gameplayCamera(p);
                            if (cam == null) continue;
                            cam.aspect = (float)w / h;
                            var tex = cam.targetTexture;
                            if (tex != null && (tex.width != w || tex.height != h))
                            {
                                tex.Release(); tex.width = w; tex.height = h; tex.Create();
                            }
                        }
                    }
                }
                long tTexStart = sw.ElapsedMilliseconds;
                ApplyTextureQuality();
                passCount++;
                LethalFlowPlugin.Log.LogInfo($"HDLCPatch: Einstellungen #{passCount} angewendet in {sw.ElapsedMilliseconds} ms (Kameras {tCam} ms, Auflösung {tRes} ms, Texturen {sw.ElapsedMilliseconds - tTexStart} ms).");
                return false; // Original überspringen
            }
            catch (Exception e)
            {
                LethalFlowPlugin.Log.LogWarning("HDLCPatch: Optimierte Anwendung fehlgeschlagen, nutze Original: " + e);
                inPass = false;
                return true;
            }
            finally { inPass = false; }
        }

        // Wie HDLC SetTextureQuality(), aber nur schreiben, wenn sich der Wert ändert
        private static void ApplyTextureQuality()
        {
            if (textureConfigDisabled == null || textureQuality == null) { setTextureQuality(); return; }
            if (textureConfigDisabled()) return;
            int limit = 3 - textureQuality();
            if (QualitySettings.globalTextureMipmapLimit != limit) QualitySettings.globalTextureMipmapLimit = limit;
        }
    }
}

// Drohnenbild und Bodycam auf dem Mond: Wetter, Schnee und Himmel wie beim Spieler (1.16.5, eigener Code).
// Die Kamera übernimmt dafür die Einstellungen der Spielerkamera (DroneView.SetMoon). Hier liegt, was darüber hinausgeht:
//  - Settings: was für das kleine Bild zu teuer ist, bleibt aus. HD-Grafik stellt nach jeder Landung alle Kameras um, darum vor jedem Bild.
//  - Far: Aufgelegter Schnee (HDRP-Decal) braucht eine weite Sichtgrenze, Objekte werden trotzdem ab 600 m weggelassen.
//  - Weather: Der Regen des Spiels hängt am eigenen Spieler und ist im Schiff aus. Darum eine Kopie, die nur diese Kameras sehen.

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LethalFlow.Modules.Ship
{
    internal static class MoonCam
    {
        internal const int Layer = 31;   // im Spiel unbenutzt, keine andere Kamera zeichnet sie
        private const float CullDistance = 600f, SnowFar = 1500f;

        internal static void Far(Camera cam, bool on)
        {
            var d = new float[32];
            if (on)
            {
                for (int i = 0; i < d.Length; i++) d[i] = CullDistance;
                cam.farClipPlane = SnowFar;
            }
            cam.layerCullDistances = d;
            cam.layerCullSpherical = on;
        }

        internal static void Settings(HDAdditionalCameraData d, StartOfRound sor, bool indoors)
        {
            DroneRunner.Lean(d);
            void Set(FrameSettingsField f, bool v)
            {
                d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                d.renderingPathCustomFrameSettings.SetEnabled(f, v);
            }
            Set(FrameSettingsField.TransparentObjects, true);      // Wasser der Flut, Regen
            Set(FrameSettingsField.AtmosphericScattering, true);   // Nebel
            Set(FrameSettingsField.Decals, true);                  // Schnee
            Set(FrameSettingsField.DecalLayers, true);
            Set(FrameSettingsField.VolumetricClouds, false);
            // Das Wetter „Neblig“ ist ein Nebelkörper, den nur der teure Volumen-Nebel zeichnet
            bool fog = !indoors && sor.currentLevel != null && sor.currentLevel.currentWeather == LevelWeatherType.Foggy && PlayerHasFog();
            Set(FrameSettingsField.Volumetrics, fog);
            Set(FrameSettingsField.ReprojectionForVolumetrics, fog);
            d.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            BlackSky(sor);
            d.volumeLayerMask = indoors ? 1 | 1 << Layer : 1;
        }

        /// <summary>Nebel in den Grafik-Einstellungen abgeschaltet? Dann auch hier nicht zeichnen.</summary>
        private static bool PlayerHasFog()
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            var d = me != null && me.gameplayCamera != null ? me.gameplayCamera.GetComponent<HDAdditionalCameraData>() : null;
            return d == null || !d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Volumetrics]
                || d.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.Volumetrics);
        }

        // Im Gebäude legt das Spiel einen schwarzen Himmel über alles, aber nur wenn der eigene Spieler drinnen ist
        private static Volume blackSky;
        private static void BlackSky(StartOfRound sor)
        {
            if (blackSky != null || sor.blackSkyVolume == null) return;
            var go = new GameObject("LethalFlow Bodycam-Dunkelheit") { layer = Layer };
            go.transform.SetParent(sor.transform, false);
            blackSky = go.AddComponent<Volume>();
            blackSky.isGlobal = true;
            blackSky.priority = sor.blackSkyVolume.priority + 1f;
            blackSky.sharedProfile = sor.blackSkyVolume.sharedProfile;
        }

        // ---------- Regen ----------
        private static GameObject rain, rainOf;
        private static Camera rainCam;

        /// <summary>Regen des aktuellen Wetters an diese Kamera setzen (jeden Frame) oder für sie abschalten.</summary>
        internal static void Weather(Camera cam, StartOfRound sor, bool outside)
        {
            var src = outside ? Source(sor) : null;
            if (src == null) { WeatherOff(cam); return; }
            if (rain == null || rainOf != src) Build(src);
            rainCam = cam;
            rain.transform.position = cam.transform.position;
            if (!rain.activeSelf) rain.SetActive(true);
        }

        internal static void WeatherOff(Camera cam)
        {
            if (rainCam != cam) return;   // gehört gerade der anderen Kamera (Monitor oder Pilot)
            rainCam = null;
            if (rain != null) rain.SetActive(false);
        }

        private static GameObject Source(StartOfRound sor)
        {
            var tod = TimeOfDay.Instance;
            if (tod == null || tod.effects == null || sor.currentLevel == null) return null;
            var w = sor.currentLevel.currentWeather;
            if (w != LevelWeatherType.Rainy && w != LevelWeatherType.Stormy && w != LevelWeatherType.Flooded) return null;
            return (int)w < tod.effects.Length ? tod.effects[(int)w].effectObject : null;
        }

        private static void Build(GameObject src)
        {
            if (rain != null) Object.Destroy(rain);
            rainOf = src;
            // Unter einem ausgeschalteten Objekt kopieren, damit kein Skript und kein Ton der Kopie anläuft
            var off = new GameObject("LethalFlow Kopie") { layer = Layer };
            off.SetActive(false);
            rain = Object.Instantiate(src, off.transform, false);
            rain.name = "LethalFlow Regen im Kamerabild";
            foreach (var c in rain.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(c);
            // Filter zuerst: Unity löscht eine Tonquelle nicht, solange ein Filter an ihr hängt. Der Ton lief sonst doppelt.
            foreach (var f in new[] { typeof(AudioLowPassFilter), typeof(AudioHighPassFilter), typeof(AudioReverbFilter), typeof(AudioEchoFilter), typeof(AudioDistortionFilter), typeof(AudioChorusFilter), typeof(AudioReverbZone), typeof(AudioSource) })
                foreach (var c in rain.GetComponentsInChildren(f, true)) Object.DestroyImmediate(c);
            foreach (var c in rain.GetComponentsInChildren<AudioSource>(true)) { c.playOnAwake = false; c.mute = true; c.enabled = false; }   // falls doch etwas an ihr hängt
            foreach (var c in rain.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var t in rain.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            int n = 0;
            foreach (var p in rain.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = p.main;
                m.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                n++;
            }
            rain.SetActive(false);
            rain.transform.SetParent(src.transform.parent, false);
            rain.transform.localScale = src.transform.localScale;
            rain.transform.rotation = src.transform.rotation;
            Object.Destroy(off);
            LethalFlowPlugin.Log.LogInfo($"Drohnen-Ansicht: Regen für das Kamerabild bereit ({src.name}, {n} Partikelsysteme).");
        }
    }
}

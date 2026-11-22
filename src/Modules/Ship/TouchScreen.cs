// Schiff-Modul: Touchscreen (0.30, Idee von Touchscreen 1.1.5 von TheDeadSnake; eigener Code, Vergleich 22.11.: 5 % gleiche Zeilen).
// Auf einem Mond kann man den großen Radar-Monitor im Schiff direkt anschauen und bedienen:
//   [E] auf Geschütz/Mine/Tür/Stachelfalle = wie der Terminal-Code (aus, öffnen, schließen),
//       auf einen Spieler = Monitor zeigt diesen Spieler, auf einen Radar-Booster = Ping.
//   [Linke Maustaste] auf einen Radar-Booster = Blitz.
// Tasten einstellbar. Weggelassen: VR, GeneralImprovements-/ToilHead-Anpassungen, eigene Symbol-Dateien.

using System;
using System.IO;
using GameNetcodeStuff;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class TouchScreen
    {
        private static BepInEx.Configuration.ConfigEntry<bool> showTip;
        private static InputAction use, flash;
        internal static Sprite Icon;
        internal static bool OnPlanet;
        internal static TouchScreenBehaviour Screen;

        internal static void Install()
        {
            const string sec = "Touchscreen";
            // 0.68: Tasten im Reiter „Tasten“ (alte Werte aus [Touchscreen] werden einmal übernommen)
            var oldUse = Menu.FlowKeys.Adopt(LethalFlowPlugin.Cfg.Bind(sec, "Taste Benutzen", "<Keyboard>/e", "alt, steht jetzt unter [Tasten]"));
            var oldFlash = Menu.FlowKeys.Adopt(LethalFlowPlugin.Cfg.Bind(sec, "Taste Blitz", "<Mouse>/leftButton", "alt, steht jetzt unter [Tasten]"));
            var kUse = Menu.FlowKeys.Register("touch-benutzen", "Touchscreen: Benutzen", "Am großen Radar-Monitor: Geschütz, Mine, Tür, Spieler wählen.", "Monitor", "<Keyboard>/e", "", oldUse);
            var kFlash = Menu.FlowKeys.Register("touch-blitz", "Touchscreen: Blitz", "Am großen Radar-Monitor: Blitz eines Radar-Boosters.", "Monitor", "<Mouse>/leftButton", "", oldFlash);
            showTip = LethalFlowPlugin.Cfg.Bind(sec, "Tasten-Hinweis zeigen", true, "Beim Anschauen des Monitors stehen die Tasten neben dem Fadenkreuz.");
            use = kUse.Action;
            flash = kFlash.Action;
            use.performed += c => { if (Screen != null) Screen.Interact(false); };
            flash.performed += c => { if (Screen != null) Screen.Interact(true); };

            LoadIcon();
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                var sor = StartOfRound.Instance;
                if (sor == null || sor.levels == null || Array.FindIndex(sor.levels, l => l != null && l.sceneName == scene.name) < 0) return;
                var mesh = sor.mapScreen != null && sor.mapScreen.mesh != null ? sor.mapScreen.mesh.gameObject : null;
                if (mesh != null && mesh.GetComponent<TouchScreenBehaviour>() == null) mesh.AddComponent<TouchScreenBehaviour>();
                OnPlanet = true;
            };
            SceneManager.sceneUnloaded += scene => OnPlanet = false;
            LethalFlowPlugin.Log.LogInfo("Touchscreen: aktiv.");
        }

        internal static bool ShowTip => showTip.Value;
        internal static string Key(InputAction a)
        {
            var path = a.bindings.Count > 0 ? a.bindings[0].effectivePath : "";
            if (string.IsNullOrEmpty(path) && a.bindings.Count > 1) path = a.bindings[1].effectivePath;
            if (path == "<Mouse>/leftButton") return "LMB";
            if (path == "<Mouse>/rightButton") return "RMB";
            int i = path.LastIndexOf('/');
            return i >= 0 ? path.Substring(i + 1).ToUpperInvariant() : "?";
        }
        internal static string UseKey => Key(use);
        internal static string FlashKey => Key(flash);

        private static void Rebind(InputAction a, string path)
        {
            try { a.Disable(); a.ApplyBindingOverride(0, path); a.Enable(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Touchscreen: Taste '" + path + "' ungültig: " + e.Message); }
        }

        // 0.82: Symbol wird im Code gezeichnet (heller Ring mit Punkt), keine Bilddatei aus dem Original mehr.
        private static void LoadIcon()
        {
            try
            {
                const int N = 128; const float R = 54f, W = 7f, Dot = 6f;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f));
                        float ring = Mathf.Clamp01(W / 2f + 0.75f - Mathf.Abs(d - R));
                        float dot = Mathf.Clamp01(Dot + 0.75f - d);
                        px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Max(ring, dot)));
                    }
                tex.SetPixels32(px);
                tex.Apply(false, true);
                Icon = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f * N / 186f);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Touchscreen: Symbol nicht erzeugt: " + e.Message); }
        }
    }

    [DefaultExecutionOrder(100)]
    internal sealed class TouchScreenBehaviour : MonoBehaviour
    {
        private const int GroundDistance = 10;
        private const float Radius = 1.75f;
        private bool looking;

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static ManualCameraRenderer Map => StartOfRound.Instance != null ? StartOfRound.Instance.mapScreen : null;

        private Bounds GetBounds()
        {
            var p = transform.position;
            return new Bounds(new Vector3(p.x + 0.06f, p.y - 0.05f, p.z + 0.84f), new Vector3(0f, 1.05f, 1.36f));
        }

        private bool Looking(out Ray camRay)
        {
            camRay = default;
            var me = Me;
            var map = Map;
            if (me == null || map == null || map.cam == null || !me.isInHangarShipRoom || me.isPlayerDead || me.inTerminalMenu) return false;
            var ray = new Ray(me.gameplayCamera.transform.position, me.gameplayCamera.transform.forward);
            var b = GetBounds();
            if (!b.IntersectRay(ray, out float dist) || dist > me.grabDistance) return false;
            var pt = ray.GetPoint(dist);
            var uv = new Vector3(1f - (pt.z - b.min.z) / Math.Abs(b.max.z - b.min.z), (pt.y - b.min.y) / Math.Abs(b.max.y - b.min.y), 0f);
            camRay = map.cam.ViewportPointToRay(uv);
            return true;
        }

        private static bool Booster(RadarBoosterItem r, bool alt)
        {
            if (r == null) return false;
            if (alt) r.FlashAndSync(); else r.PlayPingAudioAndSync();
            return true;
        }

        internal void Interact(bool alt)
        {
            if (!TouchScreen.OnPlanet || !Looking(out var camRay)) return;
            var map = Map;
            foreach (var col in Physics.OverlapCapsule(camRay.origin, camRay.GetPoint(GroundDistance), Radius))
            {
                if (!alt)
                {
                    var tao = col.GetComponent<TerminalAccessibleObject>();
                    if (tao != null) { tao.CallFunctionFromTerminal(); return; }
                    var no = col.gameObject.GetComponentInParent<NetworkObject>();
                    if (no != null && no.name.StartsWith("SpikeRoofTrapHazard"))
                    {
                        var t2 = no.GetComponentInChildren<TerminalAccessibleObject>();
                        if (t2 != null) t2.CallFunctionFromTerminal();
                        return;
                    }
                }
                if (Booster(col.GetComponent<RadarBoosterItem>(), alt)) return;
                var p = col.GetComponent<PlayerControllerB>();
                if (p != null)
                {
                    var held = p.currentlyHeldObjectServer;
                    if (Booster(held != null ? held.GetComponent<RadarBoosterItem>() : null, alt) || alt) continue;
                    for (int j = 0; j < map.radarTargets.Count; j++)
                        if (map.radarTargets[j] != null && map.radarTargets[j].transform == p.transform) { map.SwitchRadarTargetAndSync(j); return; }
                }
            }
        }

        private void OnEnable() => TouchScreen.Screen = this;
        private void OnDisable() { if (TouchScreen.Screen == this) TouchScreen.Screen = null; }

        private void LateUpdate()
        {
            var me = Me;
            if (TouchScreen.OnPlanet && (!Skills.Skills.Active || Skills.Skills.Has("SCH-12")) && Looking(out _))   // 0.69 Taktik-Bildschirm
            {
                if (!looking)
                {
                    looking = true;
                    me.isGrabbingObjectAnimation = true; // blockiert das normale [E]
                    if (TouchScreen.Icon != null) { me.cursorIcon.enabled = true; me.cursorIcon.sprite = TouchScreen.Icon; }
                }
                if (TouchScreen.ShowTip) me.cursorTip.text = $"[{TouchScreen.UseKey}] Benutzen\n[{TouchScreen.FlashKey}] Blitz (Radar-Booster)";
            }
            else if (looking && me != null)
            {
                looking = false;
                me.isGrabbingObjectAnimation = false;
                me.cursorTip.text = "";
            }
        }
    }
}

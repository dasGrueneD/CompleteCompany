// Bodycam (eigener Code, 0.67, Vorschlag A aus analyse/bodycams-pruefung.md 16.11.). Ersetzt OpenBodyCams.
// Läuft im System der Drohnen-Ansicht (DroneRunner in DroneView.cs): gleiche Kamera, gleiche Textur, gleicher Monitor.
// Gelandet zeigt der rechte Schiffsmonitor das Bild des Ziels, das auf der Radarkarte gewählt ist:
//   Spieler lebt  -> Kopf-Kamera (7 cm seitlich, 12,5 cm vor dem Kopf wie OpenBodyCams), sein Körper wird dafür ausgeblendet,
//   Radar-Booster -> Blick vom Booster, langsam schwenkend,
//   Drohne        -> Drohnenbild wie bisher,
//   tot / weg     -> "KEIN SIGNAL" (Geheimnis-Regel).
// Kein Netzwerk: Jeder PC rechnet das Bild selbst aus der Kartenauswahl, die das Spiel für alle gleich hält.
// Freischaltung: Team-Skill NEU-8 „Bodycams“, im Klassik-Modus immer an. Kein Kauf mehr für 200 Credits.

using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using UnityEngine;
using UnityEngine.Rendering;

namespace LethalFlow.Modules.Ship
{
    internal static class BodyCam
    {
        internal const string Skill = "NEU-8";
        internal static bool Installed;
        internal static ConfigEntry<bool> on, lampOn;
        internal static ConfigEntry<float> fps;

        internal static void Install()
        {
            const string S = "Bodycam";
            var c = LethalFlowPlugin.Cfg;
            on = c.Bind(S, "Bodycam an", true, "Gelandet zeigt der rechte Schiffsmonitor die Kopf-Kamera des Spielers, der auf der Radarkarte gewählt ist. Aus = Vanilla-Außenkamera.");
            fps = c.Bind(S, "Bilder pro Sekunde", 15f, new ConfigDescription("Wie oft das Bodycam-Bild neu gezeichnet wird. Weniger = mehr FPS im Spiel.", new AcceptableValueRange<float>(2f, 30f)));
            lampOn = c.Bind(S, "Nachtsicht im Gebäude", true, "Im Gebäude bekommt das Bodycam-Bild dieselbe Nachtsicht wie der Spieler selbst (nur im Bodycam-Bild).");
            // Die Kartenauswahl schickt das Spiel nur beim Umschalten. Wer später beitritt, sah sonst ein anderes Ziel als alle anderen.
            HostSync.Register("karte.ziel", () => StartOfRound.Instance != null && StartOfRound.Instance.mapScreen != null ? StartOfRound.Instance.mapScreen.targetTransformIndex : -1f, -1f);
            Messages.OnReset += () => caughtUp = false;
            Installed = true;
        }

        internal static bool Active => Installed && on.Value && (!Skills.Skills.Active || Skills.Skills.Has(Skill));

        private static bool caughtUp;
        private static float waitUntil;
        /// <summary>Nur Gast, einmal nach dem Beitreten: das Kartenziel des Hosts übernehmen.</summary>
        internal static void CatchUp(StartOfRound sor)
        {
            if (caughtUp || HostSync.IsHost || !HostSync.Synced || sor.mapScreen == null) { waitUntil = 0f; return; }
            if (waitUntil == 0f) waitUntil = Time.unscaledTime + 15f;
            int i = Mathf.RoundToInt(HostSync.Get("karte.ziel"));
            var m = sor.mapScreen;
            // Drohne und Radar-Booster stehen erst kurz nach dem Beitreten in der Liste
            if (i >= m.radarTargets.Count && Time.unscaledTime < waitUntil) return;
            caughtUp = true;
            if (i < 0 || i >= m.radarTargets.Count || i == m.targetTransformIndex) return;
            if (m.updateMapCameraCoroutine != null) m.StopCoroutine(m.updateMapCameraCoroutine);
            m.updateMapCameraCoroutine = m.StartCoroutine(m.updateMapTarget(i));
            LethalFlowPlugin.Log.LogInfo($"Bodycam: Kartenziel {i} vom Host übernommen.");
        }

        internal enum Kind { None, Player, Booster, NoSignal }

        /// <summary>Was zeigt der Monitor für das gewählte Kartenziel? (Drohne wird vorher von DroneRunner behandelt)</summary>
        internal static Kind Resolve(StartOfRound sor, out PlayerControllerB player, out Transform booster)
        {
            player = null; booster = null;
            var m = sor.mapScreen;
            if (m == null || m.radarTargets == null) return Kind.None;
            int i = m.targetTransformIndex;
            if (i < 0 || i >= m.radarTargets.Count || m.radarTargets[i] == null || m.radarTargets[i].transform == null) return Kind.NoSignal;
            var t = m.radarTargets[i].transform;
            var p = t.GetComponent<PlayerControllerB>();
            if (p != null)
            {
                player = p;
                // disconnectedMidGame nicht prüfen: Das Spiel setzt es nie zurück, wer neu beitritt bliebe für immer ohne Signal
                if (p.isPlayerDead || !p.isPlayerControlled) return Kind.NoSignal;
                return Kind.Player;
            }
            if (t.GetComponent<RadarBoosterItem>() != null) { booster = t; return Kind.Booster; }
            return Kind.NoSignal;
        }

        internal static readonly Vector3 HeadOffset = new Vector3(0.07f, 0f, 0.125f);

        internal static int CullingMask(PlayerControllerB any) =>
            any.gameplayCamera.cullingMask & ~LayerMask.GetMask("Ignore Raycast", "UI", "HelmetVisor");

        // ---------- Körper beim Zeichnen ausblenden / einblenden ----------
        // Ziel: Körper nur noch Schatten (wie man sich selbst sieht). Eigener Spieler (wenn er nicht das Ziel ist): Körper sichtbar,
        // eigene Arme aus, damit er im Bild der anderen richtig aussieht.
        private static readonly List<(Renderer r, ShadowCastingMode mode, bool enabled)> saved = new List<(Renderer, ShadowCastingMode, bool)>();

        internal static void Hide(PlayerControllerB target, PlayerControllerB local)
        {
            Restore();
            if (target != null)
                foreach (var r in new Renderer[] { target.thisPlayerModel, target.thisPlayerModelLOD1, target.thisPlayerModelLOD2 })
                    if (r != null) { saved.Add((r, r.shadowCastingMode, r.enabled)); r.shadowCastingMode = ShadowCastingMode.ShadowsOnly; }
            if (target != null)
                foreach (var r in OnHead(target))
                    if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; hats.Add(r); }
            if (local != null && local != target)
            {
                if (local.thisPlayerModel != null) { var r = local.thisPlayerModel; saved.Add((r, r.shadowCastingMode, r.enabled)); r.shadowCastingMode = ShadowCastingMode.On; }
                if (local.thisPlayerModelArms != null) { var a = local.thisPlayerModelArms; saved.Add((a, a.shadowCastingMode, a.enabled)); a.enabled = false; }
            }
        }

        internal static void Restore()
        {
            foreach (var (r, mode, en) in saved) if (r != null) { r.shadowCastingMode = mode; r.enabled = en; }
            saved.Clear();
            foreach (var r in hats) if (r != null) r.forceRenderingOff = false;
            hats.Clear();
        }

        // Mützen, Masken und andere Kosmetik am Kopf sitzen genau vor der Kamera
        private static readonly List<Renderer> hats = new List<Renderer>(), onHead = new List<Renderer>();
        private static PlayerControllerB headOf;
        private static float headAt;
        private static List<Renderer> OnHead(PlayerControllerB p)
        {
            if (headOf == p && Time.unscaledTime - headAt < 1f) return onHead;
            headOf = p; headAt = Time.unscaledTime;
            onHead.Clear();
            if (p.playerGlobalHead != null) p.playerGlobalHead.GetComponentsInChildren(true, onHead);
            return onHead;
        }

        // ---------- "KEIN SIGNAL" ----------
        private static Texture2D noSignal;
        private static readonly Dictionary<char, string[]> glyphs = new Dictionary<char, string[]>
        {
            ['K'] = new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" },
            ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
            ['I'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" },
            ['N'] = new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" },
            ['S'] = new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" },
            ['G'] = new[] { "01111", "10000", "10000", "10111", "10001", "10001", "01111" },
            ['A'] = new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['L'] = new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },
            [' '] = new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" },
        };

        /// <summary>Standbild "KEIN SIGNAL" mit Rauschen, im Seitenverhältnis des Monitors.</summary>
        internal static Texture2D NoSignal(int w, int h)
        {
            if (noSignal != null && noSignal.width == w && noSignal.height == h) return noSignal;
            if (noSignal != null) Object.Destroy(noSignal);
            noSignal = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "LethalFlow Bodycam Kein Signal", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            var rnd = new System.Random(7);
            for (int i = 0; i < px.Length; i++) { byte v = (byte)(10 + rnd.Next(28)); px[i] = new Color32(v, v, v, 255); }
            const string text = "KEIN SIGNAL";
            int scale = Mathf.Max(1, w / (text.Length * 6 + 4));
            int tw = text.Length * 6 * scale - scale, th = 7 * scale;
            int x0 = (w - tw) / 2, y0 = (h - th) / 2;
            for (int c = 0; c < text.Length; c++)
            {
                var g = glyphs[text[c]];
                for (int gy = 0; gy < 7; gy++)
                    for (int gx = 0; gx < 5; gx++)
                    {
                        if (g[gy][gx] != '1') continue;
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int x = x0 + (c * 6 + gx) * scale + sx, y = y0 + (6 - gy) * scale + sy;   // Zeile 0 = unten
                                if (x >= 0 && x < w && y >= 0 && y < h) px[y * w + x] = new Color32(230, 230, 230, 255);
                            }
                    }
            }
            noSignal.SetPixels32(px);
            noSignal.Apply(false, false);
            return noSignal;
        }
    }
}

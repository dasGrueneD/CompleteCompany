// LethalFlow – Schattenwelt, Stimmung und Schiff (1.6.1, Schritt 2). Alles nur auf dem eigenen PC.
// Schiff: Bild aus (forceRenderingOff, fasst sonst niemand an), Licht und Ton aus, der eigene Spieler läuft
// hindurch (Physics.IgnoreCollision statt Collider aus: sonst sähen beim Host die Monster durch die Schiffswände).
using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Shadow
{
    internal static class ShadowScene
    {
        private static bool on;
        private static float refreshAt, flashAt, flashStart = -99f;

        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.SetHoverTipAndCurrentInteractTrigger)), postfix: new HarmonyMethod(typeof(ShadowScene), nameof(NoShipTrigger)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.BeginGrabObject)), prefix: new HarmonyMethod(typeof(ShadowScene), nameof(NoShipGrab)));
        }

        internal static void Set(bool want)
        {
            if (want == on) return;
            on = want;
            try
            {
                if (on) { refreshAt = 0f; flashAt = Time.time + UnityEngine.Random.Range(12f, 30f); }
                else ShowShip();
                Mood(on);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Schattenwelt Stimmung: " + e); }
        }

        internal static void Tick(PlayerControllerB me)
        {
            try
            {
                if (Time.time > refreshAt) { refreshAt = Time.time + 2f; HideShip(me); }
                var cam = me.gameplayCamera;
                if (ash != null && cam != null)
                {
                    ash.transform.position = cam.transform.position + Vector3.up * 2f;
                    // Flocken treiben zum nächsten Portal
                    var p = ShadowPortals.Nearest(me.transform.position);
                    var d = p.HasValue ? Vector3.ProjectOnPlane(p.Value - me.transform.position, Vector3.up).normalized * 1.1f : Vector3.zero;
                    var v = ash.velocityOverLifetime;
                    v.x = new ParticleSystem.MinMaxCurve(d.x - 0.25f, d.x + 0.25f);
                    v.y = new ParticleSystem.MinMaxCurve(-0.45f, -0.1f);
                    v.z = new ParticleSystem.MinMaxCurve(d.z - 0.25f, d.z + 0.25f);
                }
                Lightning(cam);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Schattenwelt Stimmung: " + e.Message); }
        }

        // ================= Schiff =================
        private static readonly HashSet<Renderer> rends = new HashSet<Renderer>();
        private static readonly HashSet<GrabbableObject> items = new HashSet<GrabbableObject>();
        private static readonly HashSet<Light> lights = new HashSet<Light>();
        private static readonly HashSet<AudioSource> sounds = new HashSet<AudioSource>();
        private static readonly HashSet<Collider> cols = new HashSet<Collider>();
        private static Collider body;

        private static bool OfPlayer(Component c) => c.GetComponentInParent<PlayerControllerB>() != null;

        private static void HideShip(PlayerControllerB me)
        {
            var ship = StartOfRound.Instance != null ? StartOfRound.Instance.elevatorTransform : null;
            if (ship == null) return;
            // Was die Crew inzwischen aus dem Schiff getragen hat, wieder zeigen
            foreach (var g in items.Where(g => g == null || !g.transform.IsChildOf(ship) || g.isHeld).ToList())
            {
                items.Remove(g);
                if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>(true)) if (rends.Remove(r)) r.forceRenderingOff = false;
            }
            foreach (var r in ship.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.forceRenderingOff || rends.Contains(r) || OfPlayer(r)) continue;
                var g = r.GetComponentInParent<GrabbableObject>();
                if (g != null)
                {
                    // Eigenes Ablegen am unsichtbaren Schiff: Item bleibt sichtbar, solange man daneben steht
                    if (g.isHeld || (!items.Contains(g) && Vector3.Distance(g.transform.position, me.transform.position) < 5f)) continue;
                    items.Add(g);
                }
                r.forceRenderingOff = true; rends.Add(r);
            }
            foreach (var l in ship.GetComponentsInChildren<Light>()) if (l != null && l.enabled && !OfPlayer(l)) { l.enabled = false; lights.Add(l); }
            foreach (var a in ship.GetComponentsInChildren<AudioSource>()) if (a != null && !a.mute && !OfPlayer(a)) { a.mute = true; sounds.Add(a); }
            body = me.thisController;
            if (body != null)
                foreach (var c in ship.GetComponentsInChildren<Collider>())
                    if (c != null && c.enabled && !c.isTrigger && c != body && !OfPlayer(c)) { Physics.IgnoreCollision(body, c, true); cols.Add(c); }
        }

        private static void ShowShip()
        {
            foreach (var r in rends) if (r != null) r.forceRenderingOff = false;
            foreach (var l in lights) if (l != null) l.enabled = true;
            foreach (var a in sounds) if (a != null) a.mute = false;
            if (body != null) foreach (var c in cols) if (c != null) Physics.IgnoreCollision(body, c, false);
            rends.Clear(); items.Clear(); lights.Clear(); sounds.Clear(); cols.Clear(); body = null;
        }

        private static bool OfShip(Transform t)
        {
            var ship = StartOfRound.Instance != null ? StartOfRound.Instance.elevatorTransform : null;
            return ship != null && t != null && t.IsChildOf(ship);
        }

        // Hebel, Türen, Terminal und Ladestation des unsichtbaren Schiffs nicht benutzbar
        private static void NoShipTrigger(PlayerControllerB __instance)
        {
            if (!on || __instance != GameNetworkManager.Instance.localPlayerController) return;
            var hc = __instance.hit.collider;
            var g = hc != null ? hc.GetComponent<GrabbableObject>() : null;
            bool ship = __instance.hoveringOverTrigger != null && OfShip(__instance.hoveringOverTrigger.transform);
            if (!ship && !(g != null && items.Contains(g))) return;
            __instance.hoveringOverTrigger = null;
            __instance.cursorIcon.enabled = false;
            __instance.cursorTip.text = "";
        }

        private static bool NoShipGrab(PlayerControllerB __instance)
        {
            if (!on || __instance != GameNetworkManager.Instance.localPlayerController || __instance.gameplayCamera == null) return true;
            var cam = __instance.gameplayCamera.transform;
            if (!Physics.Raycast(cam.position, cam.forward, out var h, __instance.grabDistance, __instance.interactableObjectsMask)) return true;
            var g = h.collider.GetComponent<GrabbableObject>();
            return g == null || !items.Contains(g);
        }

        // ================= Stimmung =================
        private static Volume vol;
        private static ParticleSystem ash;
        private static Light flash;
        private static HDAdditionalLightData flashData;
        private static AudioSource thunder, drone;

        private static void Mood(bool want)
        {
            if (want && vol == null) MakeVolume();
            if (want && ash == null) MakeAsh();
            if (want && flash == null) MakeStorm();
            if (vol != null) { vol.weight = want ? 1f : 0f; vol.enabled = want; }
            if (ash != null) { ash.gameObject.SetActive(want); if (want) ash.Play(); }
            if (flash != null) { flash.enabled = false; flash.transform.parent.gameObject.SetActive(want); }
            if (drone != null && want) drone.Play();
            flashStart = -99f;
        }

        private static void MakeVolume()
        {
            var go = new GameObject("LFSchattenwelt");
            Object.DontDestroyOnLoad(go);
            var other = Object.FindObjectsOfType<Volume>().FirstOrDefault(v => v != null && v.isGlobal);
            if (other != null) go.layer = other.gameObject.layer;
            vol = go.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 900f;   // unter der blauen Pyramide (1000)
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var ca = prof.Add<ColorAdjustments>(false);
            ca.saturation.Override(-55f);
            ca.colorFilter.Override(new Color(0.72f, 0.84f, 1f));
            ca.contrast.Override(12f);
            var fog = prof.Add<Fog>(false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(28f);
            fog.baseHeight.Override(60f);
            fog.maximumHeight.Override(160f);
            fog.tint.Override(new Color(0.55f, 0.68f, 0.85f));
            fog.albedo.Override(new Color(0.5f, 0.6f, 0.75f));
            vol.sharedProfile = prof;
        }

        private static void MakeAsh()
        {
            if (Scrap.OwnScrap.Template == null) return;
            var go = new GameObject("LFSchattenAsche");
            Object.DontDestroyOnLoad(go);
            ash = go.AddComponent<ParticleSystem>();
            ash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ash.main;
            main.loop = true; main.startLifetime = 7f; main.startSpeed = 0f; main.prewarm = false;
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.05f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.maxParticles = 600; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ash.emission; em.rateOverTime = 75f;
            var sh = ash.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(24f, 9f, 24f);
            var v = ash.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterials = Scrap.ScrapModel.Materials(Scrap.OwnScrap.Template, new List<Scrap.PartStyle>
                { new Scrap.PartStyle { Color = new Color(0.42f, 0.44f, 0.48f), Gloss = 0f, Glow = true, GlowStrength = 0.03f, Key = "LFAsche" } });
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void MakeStorm()
        {
            var root = new GameObject("LFSchattenGewitter");
            Object.DontDestroyOnLoad(root);
            var go = new GameObject("Blitz");
            go.transform.SetParent(root.transform, false);
            go.transform.rotation = Quaternion.Euler(55f, 40f, 0f);
            // Punktlicht hoch über dem Spieler: ein zweites Richtungslicht mit Schatten verträgt HDRP nicht
            flash = go.AddComponent<Light>();
            flash.type = LightType.Point; flash.range = 140f; flash.color = new Color(1f, 0.12f, 0.08f); flash.shadows = LightShadows.None;
            flashData = go.AddComponent<HDAdditionalLightData>();
            flash.enabled = false;
            thunder = root.AddComponent<AudioSource>();
            thunder.spatialBlend = 0f; thunder.volume = 0.5f; thunder.clip = Noise("LFSchattenDonner", 5f, false);
            drone = root.AddComponent<AudioSource>();
            drone.spatialBlend = 0f; drone.volume = 0.12f; drone.loop = true; drone.clip = Noise("LFSchattenWind", 8f, true);
            var mix = SoundManager.Instance != null && SoundManager.Instance.ambienceAudio != null ? SoundManager.Instance.ambienceAudio.outputAudioMixerGroup : null;
            thunder.outputAudioMixerGroup = mix; drone.outputAudioMixerGroup = mix;
        }

        /// <summary>Dumpfes Rauschen (doppelter Tiefpass). loop: nahtlos, sonst Donner mit Abklingen.</summary>
        internal static AudioClip Noise(string name, float seconds, bool loop)
        {
            const int rate = 22050;
            int n = (int)(rate * seconds), fade = rate;
            var raw = new float[n + fade];
            var rng = new System.Random(name.Length * 7919);
            float a = 0f, b = 0f, k = loop ? 0.025f : 0.012f, peak = 1e-4f;
            for (int i = 0; i < raw.Length; i++) { a += ((float)rng.NextDouble() * 2f - 1f - a) * k; b += (a - b) * k; raw[i] = b; }
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, x = raw[i];
                if (loop) { if (i < fade) { float w = i / (float)fade; x = raw[i] * w + raw[n + i] * (1f - w); } x *= 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 2f * t / seconds); }
                else x *= Mathf.Min(1f, t * 5f) * Mathf.Exp(-t * 0.9f) * (0.7f + 0.3f * Mathf.Sin(t * 9f));
                data[i] = x; peak = Mathf.Max(peak, Mathf.Abs(x));
            }
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            Object.DontDestroyOnLoad(clip);
            return clip;
        }

        private static void Lightning(Camera cam)
        {
            if (flash == null || cam == null) return;
            if (Time.time > flashAt)
            {
                flashAt = Time.time + UnityEngine.Random.Range(18f, 45f);
                flashStart = Time.time;
                var o = UnityEngine.Random.insideUnitCircle.normalized * 35f;
                flash.transform.position = cam.transform.position + new Vector3(o.x, 45f, o.y);
                thunder.pitch = UnityEngine.Random.Range(0.8f, 1.1f);
                thunder.PlayDelayed(UnityEngine.Random.Range(0.6f, 2f));
            }
            float t = Time.time - flashStart;
            // zwei kurze Zuckungen
            float w = t < 0f || t > 0.7f ? 0f : Mathf.Max(Mathf.Exp(-t * 14f), t > 0.22f ? 0.8f * Mathf.Exp(-(t - 0.22f) * 9f) : 0f);
            flash.enabled = w > 0.01f;
            if (flash.enabled) flashData.SetIntensity(w * 900000f, LightUnit.Lumen);
        }
    }
}

// Winterlook: Schneefall um die Kamera und Atemwolken.
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay.Scrap;
using LethalFlow.Modules.Gameplay.Shadow;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class SnowAir
    {
        private static ParticleSystem snow, puffs;
        private static Collider shipRoom;
        private static readonly Dictionary<int, float> nextBreath = new Dictionary<int, float>();
        private const float Side = 28f, Height = 12f, Life = 8f;
        private const int FlakesAt100 = 2200;

        internal static void Tick(StartOfRound sor, PlayerControllerB me)
        {
            var seen = me.isPlayerDead && me.spectatedPlayerScript != null ? me.spectatedPlayerScript : me;
            var cam = sor.activeCamera != null ? sor.activeCamera.transform : null;
            bool outside = cam != null && !sor.inShipPhase && sor.shipDoorsEnabled && !seen.isInsideFactory && !ShadowWorld.InShadow(me);

            if (outside) Daylight();
            bool falls = outside && WinterLook.fall.Value > 0 && !Wet(sor);
            if (falls && snow == null) MakeSnow();
            if (snow != null)
            {
                if (falls)
                {
                    snow.transform.position = cam.position + Vector3.up * 3f;   // vor dem Einschalten, sonst füllt sich die Luft am alten Ort
                    var em = snow.emission;
                    em.rateOverTime = FlakesAt100 / Life * WinterLook.fall.Value / 100f;
                    // Im Schiff schneit es nicht
                    if (shipRoom != sor.shipInnerRoomBounds) { shipRoom = sor.shipInnerRoomBounds; snow.trigger.SetCollider(0, shipRoom); }
                }
                if (snow.gameObject.activeSelf != falls) { snow.gameObject.SetActive(falls); if (falls) snow.Play(); }
            }

            if (outside && WinterLook.breath.Value) Breathe(sor, me, cam);
        }

        internal static void Off()
        {
            if (snow != null && snow.gameObject.activeSelf) snow.gameObject.SetActive(false);
        }

        private static bool Wet(StartOfRound sor)
        {
            var w = sor.currentLevel != null ? sor.currentLevel.currentWeather : LevelWeatherType.None;
            return w == LevelWeatherType.Rainy || w == LevelWeatherType.Stormy || w == LevelWeatherType.Flooded;
        }

        private static Material flakes, mist;
        private static float light = -1f;
        // Unlit-Material kennt kein Licht: tags hell, abends und nachts dunkler, sonst leuchten Flocken und Atem im Dunkeln
        private static void Daylight()
        {
            var tod = TimeOfDay.Instance;
            float day = tod != null ? tod.normalizedTimeOfDay : 0f;
            float now = Mathf.Lerp(1f, 0.42f, Mathf.InverseLerp(0.55f, 0.8f, day));
            if (Mathf.Abs(now - light) < 0.02f) return;
            light = now;
            if (flakes != null) Tint(flakes, new Color(now, now, now, 0.95f));
            if (mist != null) Tint(mist, new Color(now, now, now, 0.15f));
        }
        private static void Tint(Material m, Color c)
        {
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        private static bool snowTried;
        private static void MakeSnow()
        {
            if (snowTried) return;
            snowTried = true;
            // Weich und durchsichtig: So stehen die Flocken nicht im Tiefenbild, und der Comic-Filter zieht keine schwarzen Ränder darum
            flakes = ScrapModel.SmokeMaterial(Soft(), Color.white);
            if (flakes == null) { LethalFlowPlugin.Log.LogWarning("Winterlook: keine Vorlage für Schneeflocken gefunden."); return; }
            light = -1f;
            var go = new GameObject("LFSchneefall");
            go.SetActive(false);
            Object.DontDestroyOnLoad(go);
            snow = go.AddComponent<ParticleSystem>();
            var main = snow.main;
            main.loop = true; main.prewarm = true; main.startLifetime = Life; main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.085f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.maxParticles = FlakesAt100 * 2;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var sh = snow.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(Side, Height, Side);
            var v = snow.velocityOverLifetime;
            v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.5f);
            v.y = new ParticleSystem.MinMaxCurve(-1.5f, -0.9f);
            v.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            var tr = snow.trigger;
            tr.enabled = true;
            tr.inside = ParticleSystemOverlapAction.Kill; tr.enter = ParticleSystemOverlapAction.Kill;
            tr.exit = ParticleSystemOverlapAction.Ignore; tr.outside = ParticleSystemOverlapAction.Ignore;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = flakes;
            r.maxParticleSize = 0.012f;   // keine riesigen Flocken direkt vor dem Auge
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- Atem ----------
        private static void Breathe(StartOfRound sor, PlayerControllerB me, Transform cam)
        {
            if (puffs == null) MakePuffs();
            if (puffs == null) return;
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null || !p.isPlayerControlled || p.isPlayerDead || p.isInsideFactory || p.isInHangarShipRoom || p.playerGlobalHead == null) continue;
                if ((p.playerGlobalHead.position - cam.position).sqrMagnitude > 225f || (p != me && ShadowWorld.Separated(me, p))) continue;
                int id = (int)p.playerClientId;
                if (nextBreath.TryGetValue(id, out var t) && Time.time < t) continue;
                nextBreath[id] = Time.time + (p.isSprinting || p.isExhausted ? 1.3f : 3.6f) * Random.Range(0.85f, 1.15f);
                // Aus den eigenen Augen vor der Kamera, sonst (Third Person beim Emoten, Drohne, Mitspieler) vor dem Mund der Figur
                bool ownEyes = p == me && sor.activeCamera == me.gameplayCamera;
                var eye = ownEyes ? cam : p.playerGlobalHead;
                for (int i = 0; i < 4; i++)
                    puffs.Emit(new ParticleSystem.EmitParams
                    {
                        position = eye.position + eye.forward * (ownEyes ? 0.45f : 0.35f) + eye.up * (ownEyes ? -0.22f : 0.08f),
                        velocity = eye.forward * Random.Range(0.25f, 0.5f) + Vector3.up * Random.Range(0.02f, 0.12f) + Random.insideUnitSphere * 0.05f,
                        startLifetime = Random.Range(0.9f, 1.4f),
                        startSize = Random.Range(0.06f, 0.11f),
                        rotation = Random.Range(0f, 360f),
                    }, 1);
            }
        }

        private static bool puffsTried;
        private static void MakePuffs()
        {
            if (puffsTried) return;
            puffsTried = true;
            var mat = mist = ScrapModel.SmokeMaterial(Soft(), new Color(1f, 1f, 1f, 0.15f));
            if (mat == null) { LethalFlowPlugin.Log.LogWarning("Winterlook: keine Vorlage für Atemwolken gefunden."); return; }
            light = -1f;
            var go = new GameObject("LFAtem");
            Object.DontDestroyOnLoad(go);
            puffs = go.AddComponent<ParticleSystem>();
            puffs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = puffs.main;
            main.loop = true; main.maxParticles = 160; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = puffs.emission; em.enabled = false;
            var sh = puffs.shape; sh.enabled = false;
            var s = puffs.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.4f, 2.2f), new Keyframe(1f, 0f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            puffs.Play();
        }

        private static Texture2D Soft()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "LFAtem", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, d)));
                }
            t.Apply();
            Object.DontDestroyOnLoad(t);
            return t;
        }
    }
}

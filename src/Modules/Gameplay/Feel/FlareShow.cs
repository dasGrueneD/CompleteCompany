// Leuchtfackel, Bild und Ton: spielt auf jedem PC die Bahn ab, die der Host ausgerechnet hat (siehe Flare.cs).
// Höchstens vier Fackeln beleuchten die Umgebung wirklich (die nächsten zur Kamera, ohne Schatten), alle anderen sind nur zu sehen.
// Fackeln, die nah beieinander hoch am Himmel stehen, teilen sich ein Licht (jedes kostet Bildzeit): am Boden ist das kaum zu messen.
// Alle Töne sind selbst berechnet, keine Dateien.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay.Scrap;
using LethalFlow.Modules.Gameplay.Shadow;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal sealed class FlareShow : MonoBehaviour
    {
        private const int MaxLights = 4;
        private const int RadarLayer = 14;
        private const float ShadowDim = 0.5f;   // Schattenwelt: Licht und Schein nur halb so hell
        private static readonly Color Red = new Color(1f, 0.16f, 0.07f);
        private static FlareShow inst;
        private readonly List<Burning> flares = new List<Burning>();
        private readonly ParticleSystem.Particle[] glow = new ParticleSystem.Particle[1];

        private sealed class Burning
        {
            public Flare.Shot S;
            public GameObject Root, Dot;
            public Transform Stick;
            public Light Lamp;
            public HDAdditionalLightData Hd;
            public ParticleSystem Core, Halo, Smoke, Sparks;
            public AudioSource Bang, Hiss;
            public float Start, NextSmoke, NextGround, Height = 3f, Ground;
            public int Seg, NextHit;
            public bool Lit, Out;
            public Burning Host;          // trägt mein Licht mit, solange Own < 1
            public float Own = 1f;        // Anteil, den die eigene Lampe selbst leuchtet
            public float Power;           // Lumen, die diese Fackel gerade abgibt
            public float Load;            // Lumen der eigenen Lampe samt mitgetragener Fackeln
            public Vector3 LoadPos; public float LoadHeight;
            public Vector3 Pos;
        }

        internal static void Add(Flare.Shot s)
        {
            if (inst == null)
            {
                var go = new GameObject("LFLeuchtfackeln");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<FlareShow>();
            }
            inst.Begin(s);
        }

        internal static void Clear()
        {
            if (inst == null) return;
            foreach (var f in inst.flares) if (f.Root != null) Destroy(f.Root);
            inst.flares.Clear();
        }

        // ================= Aufbau =================
        private void Begin(Flare.Shot s)
        {
            var f = new Burning { S = s, Start = Time.time, Pos = s.Path[0].P };
            f.Root = new GameObject("LFLeuchtfackel");
            f.Root.transform.SetParent(transform, false);
            f.Root.transform.position = f.Pos;

            var lamp = new GameObject("Licht");
            lamp.transform.SetParent(f.Root.transform, false);
            f.Lamp = lamp.AddComponent<Light>();
            f.Lamp.type = LightType.Point; f.Lamp.color = Red;
            f.Hd = lamp.AddComponent<HDAdditionalLightData>();
            f.Hd.EnableShadows(false);
            f.Hd.affectsVolumetric = false;   // Nebel-Licht ist teuer
            f.Hd.fadeDistance = 400f;
            f.Lamp.enabled = false;

            if (Mats())
            {
                f.Halo = Particles(f.Root, "Schein", s.World == 0 ? halo : haloDim, 1);
                f.Core = Particles(f.Root, "Kern", s.World == 0 ? core : coreDim, 1);
                f.Smoke = Particles(f.Root, "Rauch", smoke, 260);
                Size(f.Smoke, new Keyframe(0f, 0.35f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0f));
                f.Sparks = Particles(f.Root, "Funken", spark, 60);
                Size(f.Sparks, new Keyframe(0f, 1f), new Keyframe(1f, 0f));
                var m = f.Sparks.main;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.8f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3f);
                m.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f); m.gravityModifier = 0.6f;
                var sh = f.Sparks.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.04f;
                var em = f.Sparks.emission; em.enabled = true; em.rateOverTime = 30f;

                var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Bare(stick, stickMat);
                f.Stick = stick.transform;
                f.Stick.SetParent(f.Root.transform, false);
                f.Stick.localScale = new Vector3(0.035f, 0.07f, 0.035f);

                // Punkt auf der Radarkarte, am Boden unter der Fackel
                f.Dot = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Bare(f.Dot, dot);
                f.Dot.layer = RadarLayer;
                f.Dot.transform.SetParent(f.Root.transform, false);
                f.Dot.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                f.Dot.transform.localScale = Vector3.one * 2.5f;
            }

            f.Bang = Source(f.Root, 8f, 120f);
            f.Hiss = Source(f.Root, 2f, 25f);
            f.Hiss.clip = HissClip(); f.Hiss.loop = true; f.Hiss.volume = 0.5f * Flare.Volume;
            f.Hiss.Play();
            flares.Add(f);
            Show(f, Seen(f));
            Shoot(f, f.Pos);
            f.Bang.PlayOneShot(WhooshClip(), Flare.Volume);

            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me != null && !me.isPlayerDead && f.Lit && (me.transform.position - f.Pos).sqrMagnitude < 16f) HUDManager.Instance?.ShakeCamera(ScreenShakeType.Small);
        }

        private static void Bare(GameObject go, Material m)
        {
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }

        private static ParticleSystem Particles(GameObject root, string name, Material m, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        private static void Size(ParticleSystem ps, params Keyframe[] keys)
        {
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(keys));
        }

        private static AudioSource Source(GameObject root, float near, float far)
        {
            var a = root.AddComponent<AudioSource>();
            a.spatialBlend = 1f; a.dopplerLevel = 0f; a.rolloffMode = AudioRolloffMode.Linear;
            a.minDistance = near; a.maxDistance = far; a.playOnAwake = false;
            var other = StartOfRound.Instance != null ? StartOfRound.Instance.speakerAudioSource : null;
            if (other != null) a.outputAudioMixerGroup = other.outputAudioMixerGroup;
            return a;
        }

        // ================= Ablauf =================
        private void LateUpdate()
        {
            if (flares.Count == 0) return;
            var sor = StartOfRound.Instance;
            if (sor == null || sor.inShipPhase) { Clear(); return; }
            var cam = Eye(out _);
            for (int i = flares.Count - 1; i >= 0; i--)
            {
                var f = flares[i];
                float t = Time.time - f.Start;
                if (f.Root == null || t > Flare.Burn + 5f) { if (f.Root != null) Destroy(f.Root); flares.RemoveAt(i); continue; }
                Tick(f, t, cam);
            }
            Lights(cam);
        }

        private void Tick(Burning f, float t, Vector3 cam)
        {
            var path = f.S.Path;
            while (f.Seg < path.Count - 2 && path[f.Seg + 1].T <= t) f.Seg++;
            var a = path[f.Seg]; var b = path[Mathf.Min(f.Seg + 1, path.Count - 1)];
            var pos = Vector3.Lerp(a.P, b.P, b.T > a.T ? Mathf.Clamp01((t - a.T) / (b.T - a.T)) : 1f);
            var move = b.P - a.P;
            var old = f.Pos;
            f.Pos = pos;
            f.Root.transform.position = pos;
            if (f.Stick != null && move.sqrMagnitude > 1e-4f) f.Stick.up = move;
            while (f.NextHit < f.S.Hits.Count && f.S.Hits[f.NextHit].T <= t) Shoot(f, f.S.Hits[f.NextHit++].P);

            bool burning = t < Flare.Burn;
            // Zündet in 0,15 s, flackert, wird in den letzten 2,5 s schwächer
            float power = !burning ? 0f : Mathf.Clamp01(t / 0.15f) * Mathf.Clamp01((Flare.Burn - t) / 2.5f) * (0.82f + 0.3f * Mathf.PerlinNoise(t * 9f, f.S.Who * 3.7f));
            if (!burning && !f.Out)
            {
                f.Out = true;
                f.Hiss.Stop();
                if (f.Sparks != null) { var em = f.Sparks.emission; em.enabled = false; }
                if (f.Dot != null) f.Dot.SetActive(false);
                if (f.Stick != null) f.Stick.gameObject.SetActive(false);
            }
            Show(f, Seen(f));

            if (Time.time >= f.NextGround)
            {
                f.NextGround = Time.time + 0.2f;
                f.Ground = Physics.Raycast(pos, Vector3.down, out var g, 150f, Flare.Solid, QueryTriggerInteraction.Ignore) ? g.distance : 60f;
                if (f.Dot != null) f.Dot.transform.position = pos + Vector3.down * Mathf.Max(0f, f.Ground - 0.4f);
            }
            f.Height = Mathf.Lerp(f.Height, Mathf.Clamp(f.Ground, 3f, 60f), Time.deltaTime * 4f);
            // Am Boden kommen immer rund 20 Lux an, egal wie hoch die Fackel steht
            f.Power = 4f * Mathf.PI * 20f * f.Height * f.Height * power * Flare.Bright * (f.S.World == 0 ? 1f : ShadowDim);

            if (f.Core == null) return;
            float size = Mathf.Max(0.55f, Vector3.Distance(cam, pos) * 0.03f) * power;   // aus der Ferne nicht kleiner als ein heller Stern
            Glow(f.Core, pos, size * 0.4f);
            Glow(f.Halo, pos, size * 1.8f);
            if (!burning || Time.time < f.NextSmoke) return;
            // Rauchspur: im Steigflug dicht, sonst gemächlich
            float dist = Vector3.Distance(old, pos);
            int n = Mathf.Clamp(Mathf.CeilToInt(dist / 0.5f), 1, 6);
            f.NextSmoke = Time.time + (dist > 0.2f ? 0f : 0.12f);
            for (int i = 0; i < n; i++)
                f.Smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = Vector3.Lerp(old, pos, (i + 1f) / n) + UnityEngine.Random.insideUnitSphere * 0.06f,
                    velocity = Vector3.up * UnityEngine.Random.Range(0.15f, 0.5f) + UnityEngine.Random.insideUnitSphere * 0.2f,
                    startLifetime = UnityEngine.Random.Range(1.8f, 3f),
                    startSize = UnityEngine.Random.Range(0.5f, 1f),
                    rotation = UnityEngine.Random.Range(0f, 360f),
                }, 1);
        }

        private void Glow(ParticleSystem ps, Vector3 pos, float size)
        {
            glow[0] = new ParticleSystem.Particle { position = pos, startSize = size, startLifetime = 10f, remainingLifetime = 5f, startColor = Color.white };
            ps.SetParticles(glow, size > 0.001f ? 1 : 0);
        }

        /// <summary>Knall an dieser Stelle, für alle hörbar; der Host meldet ihn auch den Monstern.</summary>
        private static void Shoot(Burning f, Vector3 at)
        {
            Flare.Noise(at, f.S.World);
            if (!f.Lit) return;
            f.Bang.pitch = UnityEngine.Random.Range(0.93f, 1.07f);
            f.Bang.PlayOneShot(BangClip(), Flare.Volume);
            WalkieTalkie.TransmitOneShotAudio(f.Bang, BangClip(), 0.7f);
            if (f.Sparks != null) f.Sparks.Emit(25);
        }

        // ================= Wer sieht was =================
        private static Vector3 Eye(out PlayerControllerB viewer)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            viewer = me;
            var pilot = Ship.DronePilot.PilotCam;
            if (pilot != null) return pilot.transform.position;
            if (me == null) return Vector3.zero;
            var spec = StartOfRound.Instance.spectateCamera;
            if (!me.isPlayerDead || spec == null || !spec.enabled) return me.gameplayCamera.transform.position;
            viewer = me.spectatedPlayerScript;
            return spec.transform.position;
        }

        // Schattenwelt: Fackeln sind nur in der Welt zu sehen und zu hören, in der sie gezündet wurden
        private static bool Seen(Burning f) { Eye(out var viewer); return ShadowWorld.World(viewer) == f.S.World; }

        private static void Show(Burning f, bool on)
        {
            if (f.Lit == on && f.Bang.mute == !on) return;
            f.Lit = on;
            f.Bang.mute = f.Hiss.mute = !on;
            if (!on) f.Lamp.enabled = false;
            foreach (var r in f.Root.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
        }

        /// <summary>Verteilt das Licht auf die Lampen. Wechsel blenden eine Sekunde lang über, die Summe bleibt dabei gleich.</summary>
        private void Lights(Vector3 cam)
        {
            foreach (var f in flares)
            {
                bool join = false;
                if (f.Host != null) join = !f.Host.Out && Near(f, f.Host, 0.45f);
                else if (f.Own >= 1f && !f.Out && !Carries(f))
                {
                    // Die älteste Fackel trägt, sie muss ihr Licht selbst machen
                    foreach (var h in flares)
                        if (h != f && h.Host == null && !h.Out && h.Start <= f.Start && (f.Host == null || h.Start < f.Host.Start) && Near(f, h, 0.35f)) f.Host = h;
                    join = f.Host != null;
                }
                f.Own = Mathf.MoveTowards(f.Own, join ? 0f : 1f, Time.deltaTime);
                if (!join && f.Own >= 1f) f.Host = null;
                f.Load = 0f; f.LoadPos = Vector3.zero; f.LoadHeight = 0f;
            }
            foreach (var f in flares)
            {
                Give(f, f, f.Power * f.Own);
                if (f.Host != null) Give(f.Host, f, f.Power * (1f - f.Own));
            }
            PickLights(cam);
            foreach (var f in flares)
            {
                if (!f.Lamp.enabled) continue;
                f.Lamp.transform.position = f.LoadPos / f.Load;
                f.Hd.SetIntensity(f.Load, LightUnit.Lumen);
                f.Hd.range = Mathf.Clamp(f.LoadHeight * 2.2f, 16f, 130f);
            }
        }

        private static void Give(Burning lamp, Burning from, float lumen)
        {
            if (lumen <= 0f) return;
            lamp.Load += lumen; lamp.LoadPos += from.Pos * lumen; lamp.LoadHeight = Mathf.Max(lamp.LoadHeight, from.Height);
        }

        // Im Verhältnis zur Höhe über dem Boden so nah, dass unten nur ein Lichtfleck zu sehen ist
        private static bool Near(Burning a, Burning b, float part)
        {
            float d = part * Mathf.Min(a.Height, b.Height);
            return a.S.World == b.S.World && (a.Pos - b.Pos).sqrMagnitude < d * d;
        }

        private bool Carries(Burning f)
        {
            foreach (var x in flares) if (x.Host == f) return true;
            return false;
        }

        private void PickLights(Vector3 cam)
        {
            flares.Sort((x, y) => (x.Pos - cam).sqrMagnitude.CompareTo((y.Pos - cam).sqrMagnitude));
            int n = 0;
            foreach (var f in flares) f.Lamp.enabled = f.Lit && f.Load > 0f && n++ < MaxLights;
        }

        // ================= Material =================
        private static Material core, halo, coreDim, haloDim, smoke, spark, stickMat, dot;
        private static bool matsTried;

        private static bool Mats()
        {
            if (matsTried) return core != null;
            matsTried = true;
            var soft = Soft(1f);
            var hard = Soft(0.5f);
            Color coreCol = new Color(9f, 5f, 4f, 1f), haloCol = new Color(4f, 0.45f, 0.2f, 0.6f);
            core = ScrapModel.SmokeMaterial(hard, coreCol);
            if (core == null) { LethalFlowPlugin.Log.LogWarning("Leuchtfackel: keine Material-Vorlage gefunden, nur Licht und Ton."); return false; }
            halo = ScrapModel.SmokeMaterial(soft, haloCol);
            coreDim = ScrapModel.SmokeMaterial(hard, Dim(coreCol));
            haloDim = ScrapModel.SmokeMaterial(soft, Dim(haloCol));
            smoke = ScrapModel.SmokeMaterial(soft, new Color(0.45f, 0.1f, 0.07f, 0.12f));
            spark = ScrapModel.SmokeMaterial(soft, new Color(8f, 3f, 1f, 1f));
            stickMat = ScrapModel.SmokeMaterial(Texture2D.whiteTexture, new Color(0.35f, 0.02f, 0.02f, 1f));
            dot = ScrapModel.SmokeMaterial(hard, new Color(1f, 0.1f, 0.05f, 1f));
            foreach (var m in new[] { core, halo, coreDim, haloDim, smoke, spark, stickMat, dot }) DontDestroyOnLoad(m);
            return true;
        }

        private static Color Dim(Color c) => new Color(c.r * ShadowDim, c.g * ShadowDim, c.b * ShadowDim, c.a);

        /// <summary>Weicher runder Fleck. hard: ab welchem Anteil des Radius er ausläuft (1 = ganz weich).</summary>
        private static Texture2D Soft(float fade)
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "LFFackel", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01((1f - d) / fade);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            t.Apply();
            DontDestroyOnLoad(t);
            return t;
        }

        // ================= Töne =================
        private const int Rate = 44100;
        private static AudioClip bang, whoosh, hiss;

        private static AudioClip Make(string name, float[] d)
        {
            float peak = 1e-4f;
            foreach (var x in d) peak = Mathf.Max(peak, Mathf.Abs(x));
            for (int i = 0; i < d.Length; i++) d[i] = d[i] / peak * 0.95f;
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            DontDestroyOnLoad(c);
            return c;
        }

        // Kurzer Knall mit tiefem Schlag und Nachhall
        private static AudioClip BangClip()
        {
            if (bang != null) return bang;
            var d = new float[(int)(Rate * 1.1f)];
            var rng = new System.Random(11);
            float low = 0f, rumble = 0f, phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, n = (float)rng.NextDouble() * 2f - 1f;
                low += (n - low) * 0.35f;
                rumble += (n - rumble) * 0.03f;
                phase += 2f * Mathf.PI * (45f + 110f * Mathf.Exp(-t * 22f)) / Rate;
                d[i] = Mathf.Min(1f, t * 1500f) * (low * 1.5f * Mathf.Exp(-t * 28f) + Mathf.Sin(phase) * 0.9f * Mathf.Exp(-t * 13f) + rumble * 2.2f * Mathf.Exp(-t * 5f));
            }
            for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Tanh(d[i] * 1.6f) * Mathf.Clamp01((d.Length - i) / (Rate * 0.1f));
            return bang = Make("LFFackelKnall", d);
        }

        // Zischen beim Steigen: Rauschen, das heller wird und verklingt
        private static AudioClip WhooshClip()
        {
            if (whoosh != null) return whoosh;
            const float len = 2.2f;
            var d = new float[(int)(Rate * len)];
            var rng = new System.Random(12);
            float lp = 0f, slow = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, n = (float)rng.NextDouble() * 2f - 1f;
                lp += (n - lp) * Mathf.Lerp(0.18f, 0.55f, t / len);
                slow += (lp - slow) * 0.06f;
                d[i] = (lp - slow) * Mathf.Min(1f, t * 25f) * Mathf.Exp(-t * 1.7f) * Mathf.Clamp01((len - t) / 0.3f);
            }
            return whoosh = Make("LFFackelStart", d);
        }

        // Brennen: Rauschen mit Knistern, nahtlose Schleife
        private static AudioClip HissClip()
        {
            if (hiss != null) return hiss;
            int n = Rate * 3, fade = Rate / 4;
            var raw = new float[n + fade];
            var rng = new System.Random(13);
            float lp = 0f, slow = 0f, crack = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float x = (float)rng.NextDouble() * 2f - 1f;
                lp += (x - lp) * 0.5f; slow += (lp - slow) * 0.1f;
                if (rng.NextDouble() < 14.0 / Rate) crack = 1f;
                crack *= 0.996f;
                raw[i] = (lp - slow) * (0.35f + crack);
            }
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float w = Mathf.Min(1f, i / (float)fade);
                d[i] = raw[i] * w + (i < fade ? raw[n + i] * (1f - w) : 0f);
            }
            return hiss = Make("LFFackelBrennen", d);
        }
    }
}

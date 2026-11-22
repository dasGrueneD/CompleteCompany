// Jarvis: Blackbox an Leichen früherer Crews (0.21.0).
// Die Leichen aus den Fundstücken haben keine echte Aufnahme. Jarvis spielt stattdessen eine gestörte "letzte Aufnahme"
// aus Spiel-Tönen: Rauschen, Schritte auf Teppich, die schneller werden, und das Monster, zu dem die Leiche passt
// (Spinne, Spring-Kopf, Ghost Girl, sonst Thumper). Jeder PC baut sie selbst zusammen, gleich für alle (Seed der Leiche).
// Nichts übers Netz, nichts auf der Festplatte. Kein Text, keine Details (Mystery-Regel).

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay.Remnants;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal static class RemnantBlackbox
    {
        private const float Range = 3.5f;

        internal static RemnantBody Near(PlayerControllerB me, HashSet<ulong> skip)
        {
            if (me == null || RemnantBody.All.Count == 0) return null;
            Vector3 p = me.transform.position;
            foreach (var b in RemnantBody.All)
            {
                if (b == null || b.isHeld || b.isInShipRoom || (skip != null && skip.Contains(b.NetworkObjectId))) continue;
                if (Vector3.Distance(p, b.transform.position) <= Range) return b;
            }
            return null;
        }

        private static bool playing;
        private static float startedAt;

        internal static string Play(JarvisBehaviour j, RemnantBody body)
        {
            if ((playing && Time.unscaledTime - startedAt < 12f) || body == null) return "";
            startedAt = Time.unscaledTime;
            j.StartCoroutine(Run(j, body.Kind, (int)(body.NetworkObjectId * 31) + body.Seed));
            return ""; // die Aufnahme ist die Antwort
        }

        // ---------- Töne aus dem Spiel ----------
        private static AudioClip[] steps, monster1, monster2;
        private static RemnantBody.BodyKind cachedKind = (RemnantBody.BodyKind)(-1);
        private static AudioClip noise;

        private static T Enemy<T>() where T : Component
        {
            foreach (var et in Resources.FindObjectsOfTypeAll<EnemyType>())
            {
                var c = et != null && et.enemyPrefab != null ? et.enemyPrefab.GetComponentInChildren<T>(true) : null;
                if (c != null) return c;
            }
            return null;
        }

        private static void LoadClips(RemnantBody.BodyKind kind)
        {
            if (steps == null)
            {
                var surf = StartOfRound.Instance != null ? StartOfRound.Instance.footstepSurfaces : null;
                var carpet = surf?.FirstOrDefault(s => s != null && s.surfaceTag == "Carpet") ?? surf?.FirstOrDefault(s => s != null && s.clips != null && s.clips.Length > 0);
                steps = carpet?.clips?.Where(c => c != null).ToArray() ?? new AudioClip[0];
            }
            if (cachedKind == kind) return;
            cachedKind = kind;
            monster1 = monster2 = new AudioClip[0];
            switch (kind)
            {
                case RemnantBody.BodyKind.Webbed:
                    var sp = Enemy<SandSpiderAI>();
                    if (sp != null) { monster1 = Clips(sp.footstepSFX); monster2 = Clips(sp.spoolPlayerSFX, sp.attackSFX); }
                    break;
                case RemnantBody.BodyKind.Coil:
                    var co = Enemy<SpringManAI>();
                    if (co != null) { monster1 = Clips(co.springNoises); monster2 = monster1; }
                    break;
                case RemnantBody.BodyKind.HeadBurst:
                    var gi = Enemy<DressGirlAI>();
                    if (gi != null) { monster1 = Clips(gi.breathingSFX, gi.skipWalkSFX); monster2 = Clips(gi.appearStaringSFX); }
                    break;
                default:
                    var cr = Enemy<CrawlerAI>();
                    if (cr != null) { monster1 = Clips(cr.shortRoar); monster2 = Clips(cr.longRoarSFX); }
                    break;
            }
        }

        private static AudioClip[] Clips(params AudioClip[] c) => c == null ? new AudioClip[0] : c.Where(x => x != null).ToArray();

        private static AudioClip Noise()
        {
            if (noise != null) return noise;
            const int rate = 22050;
            int n = rate * 2;
            var d = new float[n];
            var r = new System.Random(4711);
            float brown = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)r.NextDouble() * 2f - 1f;
                brown = Mathf.Clamp(brown * 0.98f + w * 0.12f, -1f, 1f);
                d[i] = (w * 0.55f + brown * 0.6f) * 0.5f;
            }
            noise = AudioClip.Create("LFRemnantNoise", n, 1, rate, false);
            noise.SetData(d, 0);
            return noise;
        }

        // ---------- Abspielen ----------
        private static IEnumerator Run(JarvisBehaviour j, RemnantBody.BodyKind kind, int seed)
        {
            playing = true;
            LoadClips(kind);
            var rnd = new System.Random(seed);
            const float Length = 8.6f;
            j.Hold(Length + 0.4f);

            var go = new GameObject("LFRemnantBlackbox");
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            try { if (HUDManager.Instance != null && HUDManager.Instance.UIAudio != null) src.outputAudioMixerGroup = HUDManager.Instance.UIAudio.outputAudioMixerGroup; } catch { }
            var hp = go.AddComponent<AudioHighPassFilter>(); hp.cutoffFrequency = 550f;
            var lp = go.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 3000f;
            var dist = go.AddComponent<AudioDistortionFilter>(); dist.distortionLevel = 0.4f;
            float vol = Jarvis.CfgVolume.Value * (World.DogNear(JarvisBehaviour.Local) ? 0.5f : 1f);

            // Zeitplan: (Zeit, Clip, Lautstärke)
            var plan = new List<(float t, AudioClip c, float v)>();
            if (steps.Length > 0)
            {
                for (float t = 0.4f; t < 4.8f; t += 0.5f + (float)rnd.NextDouble() * 0.12f) plan.Add((t, steps[rnd.Next(steps.Length)], 0.8f));
                for (float t = 5.0f; t < 7.2f; t += 0.26f + (float)rnd.NextDouble() * 0.06f) plan.Add((t, steps[rnd.Next(steps.Length)], 1f));
            }
            if (monster1.Length > 0) plan.Add((4.6f, monster1[rnd.Next(monster1.Length)], 0.45f));
            if (monster2.Length > 0) plan.Add((6.4f, monster2[rnd.Next(monster2.Length)], 1f));
            else if (monster1.Length > 0) plan.Add((6.4f, monster1[rnd.Next(monster1.Length)], 1f));
            plan.Sort((a, b) => a.t.CompareTo(b.t));

            src.clip = Noise();
            src.loop = true;
            src.volume = vol * 0.35f;
            src.Play();
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Blackbox einer früheren Crew wird abgespielt ({kind}, {plan.Count} Töne).");

            float start = Time.unscaledTime, nextDrop = 1.2f;
            int k = 0;
            while (true)
            {
                float now = Time.unscaledTime - start;
                if (now >= Length || go == null) break;
                while (k < plan.Count && plan[k].t <= now) { src.PlayOneShot(plan[k].c, plan[k].v * 2.2f); k++; }
                // Aussetzer wie bei schlechtem Empfang
                bool drop = now >= nextDrop && now < nextDrop + 0.12f;
                if (now >= nextDrop + 0.12f) nextDrop += 1.1f + (float)rnd.NextDouble() * 0.6f;
                float baseVol = now < 7.3f ? 0.35f : Mathf.Lerp(0.35f, 1f, (now - 7.3f) / 0.6f); // am Ende bricht das Signal ab
                if (now >= 7.3f) dist.distortionLevel = 0.75f;
                src.volume = vol * (drop ? 0.05f : baseVol);
                yield return null;
            }
            if (go != null) Object.Destroy(go);
            playing = false;
        }
    }
}

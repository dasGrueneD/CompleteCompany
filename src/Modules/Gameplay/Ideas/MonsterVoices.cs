// Gameplay-Modul: Monster-Stimmen (0.37, Idee von Skinwalkers 5.0.0 von RugbugRedfern; eigener Code, Vergleich 22.11.: 2 % gleiche Zeilen)
// Monster sprechen ab und zu mit Stimmfetzen eurer Mitspieler. Wie im Original:
// - Jeder PC nimmt nur auf, was er selbst von den ANDEREN hört (nie die eigene Stimme), nichts davon geht übers Netz.
// - Jedes Monster spielt alle 15-40 s (geteilt durch die Häufigkeit) einen zufälligen Fetzen ab, wenn man näher als 100 m ist.
// - Welche Monster sprechen und wie oft, bestimmt der Host (früher NetworkVariables, jetzt HostSync).
//
// Änderungen gegenüber dem Original (eigene Verbesserungen):
// - Keine WAV-Dateien mehr: Das Original ließ Dissonance JEDE empfangene Stimme als Datei in den Spielordner schreiben
//   und lud sie alle 8 s wieder ein (Ruckler, siehe dessen FAQ). Jetzt hört ein kleiner Audio-Filter direkt an der
//   Stimm-Quelle jedes Mitspielers mit und schneidet Sätze (1-4 s, an Pausen getrennt) im Speicher aus.
// - Höchstens 60 Fetzen im Speicher (Original 200, ~4x so viel RAM).
// - Monster-Suche über RoundManager.SpawnedEnemies statt FindObjectsOfType alle 5 s.
// - Logo-Einblendung und Debug-Spam des Originals weggelassen.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class MonsterVoices
    {
        internal static bool Active { get; private set; }
        private static readonly List<AudioClip> cache = new List<AudioClip>();
        internal static readonly ConcurrentQueue<float[]> Pending = new ConcurrentQueue<float[]>();
        internal static int Rate = 48000;
        private static int maxClips = 60;
        private static float nextScan;

        // Typname des Monsters -> (Config-Name, Standard). Unbekannte/Mod-Monster = "Andere Monster".
        private static readonly (Type t, string name, bool def)[] Enemies =
        {
            (typeof(MaskedPlayerEnemy), "Masked", true), (typeof(NutcrackerEnemyAI), "Nussknacker", true),
            (typeof(BaboonBirdAI), "Pavianfalke", true), (typeof(FlowermanAI), "Bracken", true),
            (typeof(SandSpiderAI), "Bunkerspinne", true), (typeof(CentipedeAI), "Snare Flea", true),
            (typeof(SpringManAI), "Coil-Head", true), (typeof(MouthDogAI), "Augenloser Hund", true),
            (typeof(ForestGiantAI), "Riese", false), (typeof(DressGirlAI), "Geistermädchen", true),
            (typeof(SandWormAI), "Erdwurm", false), (typeof(HoarderBugAI), "Hoarding Bug", true),
            (typeof(BlobAI), "Schleim", false), (typeof(JesterAI), "Jester", true),
            (typeof(PufferAI), "Sporenechse", true), (typeof(CrawlerAI), "Thumper", true),
        };
        private static readonly HashSet<Type> Never = new HashSet<Type> { typeof(RedLocustBees), typeof(DocileLocustBeesAI), typeof(DoublewingAI) };

        internal static void Install()
        {
            var cfg = LethalFlowPlugin.Cfg;
            const string S = "Monster-Stimmen";
            var freq = cfg.Bind(S, "Häufigkeit", 1f, "1 = jedes Monster alle 15-40 s, 2 = doppelt so oft, 0,5 = halb so oft, 0 = nie. Der Host entscheidet.");
            maxClips = Mathf.Clamp(cfg.Bind(S, "Max. Stimmfetzen im Speicher", 60, "Mehr = mehr Abwechslung, aber mehr RAM (60 ≈ 45 MB).").Value, 10, 200);
            HostSync.Register("mv.freq", () => freq.Value, 1f);
            foreach (var e in Enemies)
            {
                var c = cfg.Bind(S, e.name, e.def, $"{e.name} spricht mit Stimmen der Crew (Host entscheidet).");
                HostSync.Register("mv." + e.name, () => c.Value ? 1f : 0f, e.def ? 1f : 0f);
            }
            var other = cfg.Bind(S, "Andere Monster (auch aus Mods)", true, "Alle übrigen Monster (Host entscheidet).");
            HostSync.Register("mv.other", () => other.Value ? 1f : 0f, 1f);

            Rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(MonsterVoices), nameof(Tick)));
            Messages.OnReset += () => { cache.Clear(); while (Pending.TryDequeue(out _)) { } };
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Monster-Stimmen (Skinwalkers): aktiv.");
        }

        private static bool Enabled(EnemyAI ai)
        {
            var t = ai.GetType();
            if (Never.Contains(t)) return false;
            foreach (var e in Enemies) if (e.t == t) return HostSync.GetBool("mv." + e.name);
            return HostSync.GetBool("mv.other");
        }

        internal static float Frequency => HostSync.Get("mv.freq");

        // Läuft jeden Frame (HUDManager.Update): fertige Sätze zu AudioClips machen, alle 5 s Spieler und Monster prüfen.
        public static void Tick()
        {
            while (Pending.TryDequeue(out var s))
            {
                var clip = AudioClip.Create("lf_stimme", s.Length, 1, Rate, false);
                clip.SetData(s, 0);
                cache.Add(clip);
                while (cache.Count > maxClips) { int i = UnityEngine.Random.Range(0, cache.Count); UnityEngine.Object.Destroy(cache[i]); cache.RemoveAt(i); }
            }
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 5f;
            var sor = StartOfRound.Instance;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (sor == null || me == null) return;
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null || p == me) continue;
                var src = p.currentVoiceChatAudioSource;
                if (src != null && src.GetComponent<VoiceTap>() == null) src.gameObject.AddComponent<VoiceTap>();
            }
            var rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return;
            foreach (var ai in rm.SpawnedEnemies)
                if (ai != null && !ai.isEnemyDead && ai.creatureVoice != null && ai.GetComponent<VoiceMimic>() == null && Enabled(ai))
                    ai.gameObject.AddComponent<VoiceMimic>().ai = ai;
        }

        internal static AudioClip TakeSample()
        {
            if (cache.Count == 0) return null;
            int i = UnityEngine.Random.Range(0, cache.Count);
            var c = cache[i];
            cache.RemoveAt(i); // wie im Original: jeder Fetzen nur einmal
            return c;
        }
    }

    // Hört an der Stimm-Quelle eines Mitspielers mit (Audio-Thread) und schneidet Sätze aus. Das Signal bleibt unverändert.
    internal sealed class VoiceTap : MonoBehaviour
    {
        private const float Threshold = 0.012f; // RMS ab dem "gesprochen" wird
        private float[] buf;
        private int len, silent, minLen, maxLen, gap;
        private bool rec;

        private void Awake()
        {
            int r = MonsterVoices.Rate;
            buf = new float[r * 4]; maxLen = buf.Length; minLen = r; gap = r / 2;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (buf == null || channels <= 0) return;
            int frames = data.Length / channels;
            double sum = 0;
            for (int i = 0; i < data.Length; i++) sum += data[i] * data[i];
            bool loud = data.Length > 0 && Math.Sqrt(sum / data.Length) > Threshold;
            if (!rec && !loud) return;
            if (!rec) { rec = true; len = 0; silent = 0; }
            for (int f = 0; f < frames && len < maxLen; f++)
            {
                float m = 0f;
                for (int c = 0; c < channels; c++) m += data[f * channels + c];
                buf[len++] = m / channels;
            }
            silent = loud ? 0 : silent + frames;
            if (silent >= gap || len >= maxLen)
            {
                int keep = len - Math.Min(silent, len);
                if (keep >= minLen)
                {
                    var s = new float[keep + MonsterVoices.Rate / 10]; // kurzer Ausklang
                    Array.Copy(buf, s, Math.Min(s.Length, len));
                    MonsterVoices.Pending.Enqueue(s);
                }
                rec = false;
            }
        }
    }

    // Spielt in zufälligen Abständen einen Stimmfetzen über die Stimme des Monsters ab (nur lokal).
    internal sealed class VoiceMimic : MonoBehaviour
    {
        internal EnemyAI ai;
        private float next;

        private void Start() => SetNext();

        private void SetNext()
        {
            float f = MonsterVoices.Frequency;
            next = f <= 0f ? float.MaxValue : Time.time + UnityEngine.Random.Range(15f, 40f) / f;
        }

        private void Update()
        {
            if (Time.time < next) return;
            SetNext();
            if (ai == null || ai.isEnemyDead || ai.creatureVoice == null) return;
            var sor = StartOfRound.Instance;
            var me = sor != null ? sor.localPlayerController : null;
            if (me == null) return;
            if (ai is DressGirlAI g && (g.hauntingPlayer != me || (!g.staringInHaunt && !g.moveTowardsDestination))) return;
            Vector3 ear = me.isPlayerDead && sor.spectateCamera != null ? sor.spectateCamera.transform.position : me.transform.position;
            if (Vector3.Distance(ear, transform.position) >= 100f) return;
            var clip = MonsterVoices.TakeSample();
            if (clip != null) ai.creatureVoice.PlayOneShot(clip);
        }
    }
}

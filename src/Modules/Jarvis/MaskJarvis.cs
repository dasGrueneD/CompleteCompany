// 0.54: Masken (MaskedPlayerEnemy) haben "ihren eigenen Jarvis".
// - Der Host entscheidet: alle 45-90 s pro Maske, nur wenn ein lebender Spieler höchstens 20 m entfernt ist, ein Satz.
//   Sätze wirken fast normal, aber etwas stimmt nicht (fünf Gruppen) – oder ein Echo: ein Satz, den der Jarvis des
//   nachgeahmten Spielers früher in der Runde wirklich gesagt hat (der Host kennt sie über "Andere hören meinen Jarvis").
// - Jeder PC erzeugt die Stimme selbst und spielt sie 3D an der Maske ab (wie der Jarvis eines Mitspielers), 5 % tiefer.
// - Monster-Stimmen (Skinwalkers-Ersatz) spielt die Maske gerade einen Stimmfetzen ab → Jarvis schweigt so lange.
// - Wird die Maske angegriffen: einmalig ein Satz ("Das Signal greift uns an."), läuft schon ein Satz, 5 s danach.
// - Stirbt die Maske: sofort Stille.
// Nie Todesmeldungen, keine Spielfakten – nur eine Ahnung.

using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal static class MaskJarvis
    {
        internal const string Section = Jarvis.Section; // Einträge mit "Masken: " vorn
        internal static ConfigEntry<bool> CfgOn, CfgEcho;
        internal static ConfigEntry<float> CfgMin, CfgMax, CfgRange, CfgPitch, CfgEchoPct;

        internal const ulong Flag = 1UL << 61, AtkFlag = 1UL << 60; // Speaker-Owner = Flag | (Angriff) | NetworkObjectId

        private static readonly string[][] Groups =
        {
            new[] { L.J("Status: Leben hundert Prozent.", "Status: health one hundred percent."), L.J("Es ist 22 Uhr.", "It is 10 PM."), L.J("Wir sollten zusammenbleiben.", "We should stay together."), L.J("Alles in Ordnung. Alles ist in Ordnung.", "Everything is fine. Everything is fine.") },
            new[] { L.J("Verbindung zum Schiff wird gehalten. Wird gehalten. Wird gehalten.", "Connection to the ship is being held. Being held. Being held."), L.J("Ich wiederhole. Ich wiederhole. Ich wiederhole.", "I repeat. I repeat. I repeat.") },
            new[] { L.J("{N}? {N} ist nicht hier.", "{N}? {N} is not here."), L.J("Ich suche {N}. Hast du {N} gesehen?", "I'm looking for {N}. Have you seen {N}?") },
            new[] { L.J("Rückweg berechnet. Hier entlang.", "Way back calculated. This way."), L.J("Komm näher, ich kann dich nicht hören.", "Come closer, I can't hear you."), L.J("Hier drüben ist es sicher.", "It's safe over here.") },
            new[] { L.J("Herzfrequenz: keine.", "Heart rate: none."), L.J("Akku bei null Prozent. Ich bin trotzdem noch da.", "Battery at zero percent. I'm still here anyway."), L.J("Die Tür ist offen. Die Tür war immer offen.", "The door is open. The door was always open."), L.J("Ich empfange dein Signal. Es kommt von hier.", "I'm receiving your signal. It's coming from here.") },
        };
        private static readonly string[] AttackLines =
        {
            L.J("Das Signal greift uns an.", "The signal is attacking us."), L.J("Warum tust du das?", "Why are you doing this?"), L.J("Verbindung wird getrennt.", "Disconnecting."), L.J("Ich dachte, wir gehören zusammen.", "I thought we belonged together."), L.J("Fehler. Das bin nicht ich.", "Error. That is not me."),
        };

        private static readonly Dictionary<ulong, float> next = new Dictionary<ulong, float>();      // Host: nächster Satz pro Maske
        private static readonly HashSet<ulong> attacked = new HashSet<ulong>();                       // Host: Angriffs-Satz schon gesagt
        private static readonly Dictionary<ulong, List<string>> history = new Dictionary<ulong, List<string>>(); // Host: Echo (clientId → Sätze)
        private static string lastLine;

        internal static void Install(ConfigFile c)
        {
            CfgOn = c.Bind(Section, "Masken: Masken haben einen Jarvis", true, "HOST-Einstellung: Masken sagen ab und zu Jarvis-Sätze, die fast normal klingen – aber irgendwas stimmt nicht.");
            CfgMin = c.Bind(Section, "Masken: Abstand min (Sekunden)", 45f, new ConfigDescription("HOST-Einstellung: Frühestens so lange nach dem letzten Satz derselben Maske.", new AcceptableValueRange<float>(10f, 600f)));
            CfgMax = c.Bind(Section, "Masken: Abstand max (Sekunden)", 90f, new ConfigDescription("HOST-Einstellung: Spätestens so lange nach dem letzten Satz (zufällig dazwischen).", new AcceptableValueRange<float>(10f, 600f)));
            CfgRange = c.Bind(Section, "Masken: Reichweite (Meter)", 20f, new ConfigDescription("HOST-Einstellung: Nur wenn ein lebender Spieler höchstens so nah ist.", new AcceptableValueRange<float>(5f, 60f)));
            CfgEcho = c.Bind(Section, "Masken: Echo", true, "HOST-Einstellung: Masken wiederholen manchmal Sätze, die der Jarvis des nachgeahmten Spielers früher wirklich gesagt hat.");
            CfgEchoPct = c.Bind(Section, "Masken: Echo-Anteil (%)", 30f, new ConfigDescription("HOST-Einstellung: So oft ist ein Satz ein Echo (wenn es eins gibt).", new AcceptableValueRange<float>(0f, 100f)));
            CfgPitch = c.Bind(Section, "Masken: Stimm-Abweichung (%)", 5f, new ConfigDescription("Um so viel Prozent klingt der Masken-Jarvis tiefer und langsamer (nur auf diesem PC).", new AcceptableValueRange<float>(0f, 30f)));

            Messages.On("jarvis.mask", r => { r.ReadValueSafe(out ulong id); r.ReadValueSafe(out bool atk); r.ReadValueSafe(out string t); Receive(id, atk, t); });
            Messages.OnReset += () => { next.Clear(); attacked.Clear(); history.Clear(); };
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(MaskedPlayerEnemy), nameof(MaskedPlayerEnemy.HitEnemy)), postfix: new HarmonyMethod(typeof(MaskJarvis), nameof(Hit)));
        }

        // ---------- Host ----------
        /// <summary>Host: was ein Jarvis zu anderen gesagt hat (für das Echo).</summary>
        internal static void Remember(ulong clientId, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 160 || text.EndsWith("?")) return;
            if (!history.TryGetValue(clientId, out var l)) history[clientId] = l = new List<string>();
            l.Remove(text);
            l.Add(text);
            if (l.Count > 12) l.RemoveAt(0);
        }

        internal static void HostTick()
        {
            if (!CfgOn.Value || Commands.InOrbit) { if (Commands.InOrbit) { next.Clear(); attacked.Clear(); history.Clear(); } return; }
            var rm = RoundManager.Instance;
            var sor = StartOfRound.Instance;
            if (rm == null || rm.SpawnedEnemies == null || sor == null) return;
            float now = Time.time;
            foreach (var e in rm.SpawnedEnemies)
            {
                if (!(e is MaskedPlayerEnemy m) || m == null || m.isEnemyDead || m.NetworkObject == null) continue;
                ulong id = m.NetworkObjectId;
                if (!next.TryGetValue(id, out var t)) { next[id] = now + Wait() * 0.5f; continue; } // erster Satz etwas früher
                if (now < t) continue;
                float range = CfgRange.Value;
                bool near = sor.allPlayerScripts.Any(p => p != null && p.isPlayerControlled && !p.isPlayerDead && Vector3.Distance(p.transform.position, m.transform.position) <= range);
                if (!near) { next[id] = now + 3f; continue; }
                next[id] = now + Wait();
                Send(id, false, Line(m));
            }
        }

        private static float Wait()
        {
            float a = Mathf.Min(CfgMin.Value, CfgMax.Value), b = Mathf.Max(CfgMin.Value, CfgMax.Value);
            return Random.Range(a, b);
        }

        private static string Line(MaskedPlayerEnemy m)
        {
            var mimic = m.mimickingPlayer;
            if (CfgEcho.Value && mimic != null && history.TryGetValue(mimic.actualClientId, out var h) && h.Count > 0 && Random.value * 100f < CfgEchoPct.Value)
                return h[Random.Range(0, h.Count)];
            for (int i = 0; i < 6; i++)
            {
                var g = Groups[Random.Range(0, Groups.Length)];
                if (g[0].Contains("{N}") && mimic == null) continue;
                var s = g[Random.Range(0, g.Length)];
                if (mimic != null) s = s.Replace("{N}", Names.SpokenName(mimic));
                if (s == lastLine) continue;
                lastLine = s;
                return s;
            }
            return L.J("Alles in Ordnung. Alles ist in Ordnung.", "Everything is fine. Everything is fine.");
        }

        public static void Hit(MaskedPlayerEnemy __instance, PlayerControllerB playerWhoHit)
        {
            if (!ShipPa.IsHost || CfgOn == null || !CfgOn.Value || __instance == null || playerWhoHit == null || __instance.NetworkObject == null) return;
            ulong id = __instance.NetworkObjectId;
            if (!attacked.Add(id)) return; // nur einmal pro Maske
            Send(id, true, AttackLines[Random.Range(0, AttackLines.Length)]);
        }

        private static void Send(ulong id, bool attack, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Maske {id}{(attack ? " (Angriff)" : "")}: {text}");
            Receive(id, attack, text);
            Messages.SendToClients("jarvis.mask", 24 + text.Length * 4, w => { w.WriteValueSafe(id); w.WriteValueSafe(attack); w.WriteValueSafe(text); });
        }

        // ---------- alle PCs ----------
        private static void Receive(ulong id, bool attack, string text)
        {
            if (Jarvis.Voice == null || Jarvis.Voice.Broken || string.IsNullOrWhiteSpace(text)) return;
            var m = Find(id);
            if (m == null || m.isEnemyDead) return;
            var v = m.GetComponent<MaskVoice>() ?? m.gameObject.AddComponent<MaskVoice>();
            v.ai = m;
            Jarvis.Voice.Say(text, false, Flag | (attack ? AtkFlag : 0UL) | id);
        }

        internal static bool IsMask(ulong owner) => owner < (1UL << 62) && (owner & Flag) != 0;

        /// <summary>Aus JarvisBehaviour.PlayClip: fertig erzeugte Stimme an die Maske geben.</summary>
        internal static void OnClip(Speaker.Clip c)
        {
            var m = Find(c.Owner & ~(Flag | AtkFlag));
            if (m == null || m.isEnemyDead) return;
            var v = m.GetComponent<MaskVoice>() ?? m.gameObject.AddComponent<MaskVoice>();
            v.ai = m;
            var clip = AudioClip.Create("JarvisMask", c.Samples.Length, 1, c.Rate, false);
            clip.SetData(c.Samples, 0);
            v.Add(clip, (c.Owner & AtkFlag) != 0);
        }

        private static MaskedPlayerEnemy Find(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            return nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no) && no != null ? no.GetComponent<MaskedPlayerEnemy>() : null;
        }
    }

    /// <summary>3D-Stimme an der Maske. Wartet auf Monster-Stimmfetzen, Angriffs-Satz 5 s nach einem laufenden Satz, Tod = Stille.</summary>
    internal sealed class MaskVoice : MonoBehaviour
    {
        internal MaskedPlayerEnemy ai;
        private AudioSource src;
        private readonly List<(AudioClip clip, bool attack, float at)> queue = new List<(AudioClip, bool, float)>();
        private float lastEnd = -100f;

        internal void Add(AudioClip clip, bool attack)
        {
            queue.Add((clip, attack, Time.time));
        }

        private void Make()
        {
            var go = new GameObject("LethalFlow.MaskJarvis");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            src = go.AddComponent<AudioSource>();
            src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 2f; src.maxDistance = 22f; src.dopplerLevel = 0f; src.playOnAwake = false;
            var h = go.AddComponent<AudioHighPassFilter>(); h.cutoffFrequency = 300f;
            var l = go.AddComponent<AudioLowPassFilter>(); l.cutoffFrequency = 4200f;
            var d = go.AddComponent<AudioDistortionFilter>(); d.distortionLevel = 0.15f;
            try { if (HUDManager.Instance != null && HUDManager.Instance.UIAudio != null) src.outputAudioMixerGroup = HUDManager.Instance.UIAudio.outputAudioMixerGroup; } catch { }
        }

        private void Update()
        {
            if (ai == null || ai.isEnemyDead)
            {
                if (src != null && src.isPlaying) src.Stop(); // Maske tot: sofort still
                queue.Clear();
                if (ai != null && ai.isEnemyDead) enabled = false;
                return;
            }
            if (src == null) Make();
            bool talking = src.isPlaying;
            if (talking) { lastEnd = Time.time; return; }
            if (queue.Count == 0) return;
            if (ai.creatureVoice != null && ai.creatureVoice.isPlaying) return; // Monster-Stimme läuft: Jarvis schweigt
            queue.RemoveAll(q => !q.attack && Time.time - q.at > 12f); // zu alt
            if (queue.Count == 0) return;
            var item = queue[0];
            if (item.attack && Time.time - lastEnd < 5f) return; // Angriffs-Satz: 5 s nach einem laufenden Satz, nichts unterbrechen
            queue.RemoveAt(0);
            float dev = Mathf.Clamp(MaskJarvis.CfgPitch != null ? MaskJarvis.CfgPitch.Value : 5f, 0f, 30f) / 100f;
            src.pitch = 1f - dev;
            src.volume = Jarvis.CfgVolume.Value;
            src.clip = item.clip;
            src.Play();
            lastEnd = Time.time;
        }
    }
}

// 0.50: "Jarvis, Musik" / "Jarvis, spiel mir etwas vor" spielt ein zufälliges Lied aus den Emote-Musiken
// (TooManyEmotes inkl. Alone's Emotes) an der eigenen Spielfigur, bis "Jarvis, Stopp".
// Genau wie Emote-Musik: 3D-Ton an der Figur, Lautstärke/Reichweite aus den TooManyEmotes-Einstellungen (Standard 0,25, 10–40 m),
// alle hören es synchron (Host verteilt nur den Emote-Namen), Monster hören nichts (kein PlayAudibleNoise), kein Walkie.
// TooManyEmotes ist eine weiche Abhängigkeit: alle Zugriffe auf dessen Typen stehen in TmeMusic und laufen nur, wenn es geladen ist.

using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Music
    {
        private const string TmeGuid = "FlipMods.TooManyEmotes";
        private static readonly Dictionary<ulong, MusicSource> playing = new Dictionary<ulong, MusicSource>();
        private static readonly Dictionary<ulong, float> hostLast = new Dictionary<ulong, float>();
        private static string lastSong;

        internal static bool Available => Chainloader.PluginInfos.ContainsKey(TmeGuid);

        /// <summary>Läuft auch ohne Jarvis-Sprachdaten, damit jeder die Musik der anderen hört.</summary>
        internal static void Install()
        {
            Messages.OnHost("jarvis.music.req", (sender, r) =>
            {
                r.ReadValueSafe(out string song);
                if (hostLast.TryGetValue(sender, out var t) && Time.unscaledTime - t < 1f) return; // Spam-Schutz
                hostLast[sender] = Time.unscaledTime;
                HostPlay(sender, Clean(song));
            });
            Messages.On("jarvis.music", r =>
            {
                r.ReadValueSafe(out ulong who);
                r.ReadValueSafe(out string song);
                Play(who, song);
            });
            Messages.OnReset += () => { foreach (var m in playing.Values) if (m != null) Object.Destroy(m.gameObject); playing.Clear(); hostLast.Clear(); };
        }

        internal static bool IsPlaying(PlayerControllerB p) => p != null && playing.TryGetValue(p.actualClientId, out var m) && m != null;

        /// <summary>Jarvis-Befehl: zufälliges Lied starten (läuft schon eins, kommt ein anderes).</summary>
        internal static string Start(PlayerControllerB me)
        {
            if (!Available) return L.J("Ich finde keine Musik. Dafür brauche ich die Emotes.", "I can't find any music. I need the emotes for that.");
            string song;
            try { song = TmeMusic.RandomSong(lastSong); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Musik: Emote-Liste nicht lesbar: " + e.Message); song = null; }
            if (string.IsNullOrEmpty(song)) return L.J("Ich finde gerade keine Musik.", "I can't find any music right now.");
            bool switching = IsPlaying(me);
            lastSong = song;
            Send(song);
            return switching ? L.J("Hier kommt ein anderes Lied.", "Here comes another song.") : L.J($"Ich spiele Musik für dich ab. Sag {Jarvis.Name} Stopp, dann stoppe ich die Musik!", $"I'm playing music for you. Say {Jarvis.Name} stop, and I'll stop the music!");
        }

        /// <summary>Eigene Musik aus (bei "Stopp"). true, wenn etwas lief.</summary>
        internal static bool StopOwn()
        {
            var me = JarvisBehaviour.Local;
            if (!IsPlaying(me)) return false;
            Send("");
            return true;
        }

        private static void Send(string song)
        {
            var nm = NetworkManager.Singleton;
            var me = JarvisBehaviour.Local;
            if (nm == null || !nm.IsListening) { if (me != null) Play(me.actualClientId, song); return; }
            if (nm.IsServer) HostPlay(nm.LocalClientId, song);
            else
            {
                if (me != null) Play(me.actualClientId, song); // sofort lokal, der Host schickt es an die anderen
                Messages.SendToHost("jarvis.music.req", 16 + song.Length * 4, w => w.WriteValueSafe(song));
            }
        }

        private static void HostPlay(ulong from, string song)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            Play(from, song); // der Host hört auch zu
            foreach (var id in nm.ConnectedClientsIds.ToList())
            {
                if (id == NetworkManager.ServerClientId || id == from) continue;
                Messages.SendToClient(id, "jarvis.music", 24 + song.Length * 4, w => { w.WriteValueSafe(from); w.WriteValueSafe(song); });
            }
        }

        private static void Play(ulong who, string song)
        {
            if (playing.TryGetValue(who, out var old) && old != null) Object.Destroy(old.gameObject);
            playing.Remove(who);
            if (string.IsNullOrEmpty(song) || !Available) return;
            var p = StartOfRound.Instance?.allPlayerScripts?.FirstOrDefault(x => x != null && x.actualClientId == who && (x.isPlayerControlled || x == JarvisBehaviour.Local));
            if (p == null || p.isPlayerDead) return;
            AudioClip intro, loop;
            float vol, min, max; bool mute;
            try { if (!TmeMusic.Clips(song, out intro, out loop, out vol, out min, out max, out mute)) return; }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Musik nicht ladbar: " + e.Message); return; }
            var go = new GameObject("LethalFlow.JarvisMusik");
            go.transform.SetParent(p.transform, false);
            go.transform.localPosition = new Vector3(0f, 1f, 0f);
            var m = go.AddComponent<MusicSource>();
            m.Begin(p, intro, loop, vol, min, max, mute);
            playing[who] = m;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Musik bei {p.playerUsername}: {song}");
        }

        private static string Clean(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 80 ? s.Substring(0, 80) : s;
        }
    }

    /// <summary>Zwei 3D-Quellen wie bei TooManyEmotes: Anfang einmal, danach Schleife. Endet bei Tod oder Verlassen.</summary>
    internal sealed class MusicSource : MonoBehaviour
    {
        private PlayerControllerB owner;
        private AudioSource a, b;

        internal void Begin(PlayerControllerB p, AudioClip intro, AudioClip loop, float vol, float min, float max, bool mute)
        {
            owner = p;
            a = Make(false, vol, min, max, mute);
            b = Make(true, vol, min, max, mute);
            if (intro != null)
            {
                a.clip = intro;
                a.Play();
                if (loop != null) { b.clip = loop; b.PlayScheduled(AudioSettings.dspTime + intro.length); }
                else { a.loop = true; } // nur ein Stück: wiederholen, bis Stopp
            }
            else if (loop != null) { b.clip = loop; b.Play(); }
        }

        private AudioSource Make(bool loop, float vol, float min, float max, bool mute)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.volume = vol; s.dopplerLevel = 0f; s.spatialBlend = 1f;
            s.minDistance = min; s.maxDistance = max; s.rolloffMode = AudioRolloffMode.Linear;
            s.loop = loop; s.playOnAwake = false; s.mute = mute;
            return s;
        }

        private void Update()
        {
            if (owner == null || owner.isPlayerDead || (!owner.isPlayerControlled && owner != JarvisBehaviour.Local)) Destroy(gameObject);
        }
    }

    /// <summary>Alle Zugriffe auf TooManyEmotes-Typen (nur aufrufen, wenn Music.Available).</summary>
    internal static class TmeMusic
    {
        // Nur Emotes, deren Musik sich endlos wiederholen lässt (eigene Schleife oder Schleifen-Animation)
        private static bool Loops(global::TooManyEmotes.UnlockableEmote e) =>
            e != null && e.hasAudio && ((e.transitionsToClip != null && e.audioLoopClipName.Length > 0) || (e.animationClip != null && e.animationClip.isLooping && e.audioClipName.Length > 0));

        internal static string RandomSong(string avoid)
        {
            var all = global::TooManyEmotes.EmotesManager.allUnlockableEmotes;
            if (all == null) return null;
            var list = all.Where(Loops).Select(e => e.emoteName).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            if (list.Count > 1) list.Remove(avoid);
            return list.Count == 0 ? null : list[Random.Range(0, list.Count)];
        }

        internal static bool Clips(string song, out AudioClip intro, out AudioClip loop, out float vol, out float min, out float max, out bool mute)
        {
            intro = loop = null; vol = 0.25f; min = 10f; max = 40f; mute = false;
            var e = global::TooManyEmotes.EmotesManager.allUnlockableEmotes?.FirstOrDefault(x => x != null && x.emoteName == song);
            if (e == null || !e.hasAudio) return false;
            var a = e.LoadAudioClip();
            var l = e.LoadAudioLoopClip();
            if (l != null) { intro = a; loop = l; }
            else if (a == null) return false;
            else if (e.animationClip != null && e.animationClip.isLooping) loop = a;
            else intro = a;
            vol = Mathf.Min(global::TooManyEmotes.Audio.AudioManager.emoteVolumeMultiplier * global::TooManyEmotes.Config.ConfigSettings.baseEmoteAudioVolume.Value,
                            global::TooManyEmotes.Config.ConfigSettings.emoteAudioMaxVolume.Value);
            min = global::TooManyEmotes.Config.ConfigSettings.emoteAudioMinDistance.Value;
            max = global::TooManyEmotes.Config.ConfigSettings.emoteAudioMaxDistance.Value;
            mute = global::TooManyEmotes.Audio.AudioManager.muteEmoteAudio;
            return true;
        }
    }
}

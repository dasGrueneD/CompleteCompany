// Tod-Modul: Letzter Schrei (0.30, Idee von MoreScreams 1.0.3 von egeadam; eigener Code, Vergleich 22.11.: 3 % gleiche Zeilen).
// Stirbt ein Mitspieler, hören die Lebenden seine Stimme noch kurz (Standard 2 s) an seiner Leiche, statt dass er sofort verstummt.
// Danach gilt wieder Vanilla (Tote hören nur Tote). Rein lokal; jeder PC entscheidet für sich, was er hört.
// Jarvis: Die Blackbox wartet nach dem eigenen Tod genauso lange, damit der letzte Schrei mit in der Aufnahme ist.

using System.Collections.Generic;
using System.Linq;
using Dissonance.Audio.Playback;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Death
{
    internal static class LastScream
    {
        private sealed class Saved
        {
            public PlayerControllerB P; public float Until; public bool Low, High, Set2D; public float Pan, PitchTarget, Pitch, Blend, Volume;
            public bool Talking => Time.time < Until && P != null && P.isPlayerDead;
        }

        private static BepInEx.Configuration.ConfigEntry<float> seconds;
        private static readonly Dictionary<PlayerControllerB, Saved> saved = new Dictionary<PlayerControllerB, Saved>();
        internal static bool Active { get; private set; }
        internal static float Seconds => Active ? Mathf.Clamp(seconds.Value, 0f, 10f) : 0f;

        internal static void Install()
        {
            seconds = LethalFlowPlugin.Cfg.Bind("Letzter Schrei", "Hörbar nach dem Tod (Sekunden)", 2f, "So lange hört man einen gerade gestorbenen Mitspieler noch an seiner Leiche (0–10).");
            var h = LethalFlowPlugin.H;
            var upd = AccessTools.Method(typeof(StartOfRound), "UpdatePlayerVoiceEffects");
            h.Patch(upd, prefix: new HarmonyMethod(typeof(LastScream), nameof(Before)), postfix: new HarmonyMethod(typeof(LastScream), nameof(After)));
            var setT = AccessTools.GetDeclaredMethods(typeof(VoicePlayback)).FirstOrDefault(m => m.Name.Contains("SetTransform"));
            if (setT != null) h.Patch(setT, prefix: new HarmonyMethod(typeof(LastScream), nameof(KeepAtBody)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(LastScream), nameof(Tick)));
            Net.Messages.OnReset += () => saved.Clear();
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Letzter Schrei: aktiv.");
        }

        private static PlayerControllerB Local => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        private static float Pitch(PlayerControllerB p)
        {
            float r = 1f;
            if (SoundManager.Instance != null) SoundManager.Instance.diageticMixer.GetFloat($"PlayerPitch{(int)p.playerClientId}", out r);
            return r;
        }

        private static void Before()
        {
            var me = Local;
            var sor = StartOfRound.Instance;
            if (me == null || sor == null || sor.allPlayerScripts == null || SoundManager.Instance == null || Seconds <= 0f) return;
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null || p == me || !p.isPlayerDead || saved.ContainsKey(p)) continue;
                var src = p.currentVoiceChatAudioSource;
                if (src == null || p.voicePlayerState == null || p.currentVoiceChatIngameSettings == null) continue;
                var lp = src.GetComponent<AudioLowPassFilter>();
                var hp = src.GetComponent<AudioHighPassFilter>();
                saved[p] = new Saved
                {
                    P = p, Until = Time.time + Seconds,
                    Low = lp != null && lp.enabled, High = hp != null && hp.enabled, Pan = 0f,
                    PitchTarget = SoundManager.Instance.playerVoicePitchTargets[(int)p.playerClientId], Pitch = Pitch(p),
                    Blend = src.spatialBlend, Set2D = p.currentVoiceChatIngameSettings.set2D, Volume = p.voicePlayerState.Volume
                };
                src.panStereo = 0f;
            }
        }

        private static void After()
        {
            var me = Local;
            if (me == null) return;
            foreach (var s in saved.Values.ToArray())
            {
                var p = s.P;
                if (p == null || p == me) continue;
                if (!p.isPlayerDead) { saved.Remove(p); continue; }
                if (!s.Talking || me.isPlayerDead) continue; // Tote hören Tote ohnehin
                var src = p.currentVoiceChatAudioSource;
                if (src == null) continue;
                if (p.deadBody != null) src.transform.position = p.deadBody.transform.position;
                src.panStereo = s.Pan;
                src.spatialBlend = s.Blend;
                var lp = src.GetComponent<AudioLowPassFilter>(); if (lp != null) lp.enabled = s.Low;
                var hp = src.GetComponent<AudioHighPassFilter>(); if (hp != null) hp.enabled = s.High;
                if (SoundManager.Instance != null)
                {
                    SoundManager.Instance.playerVoicePitchTargets[(int)p.playerClientId] = s.PitchTarget;
                    SoundManager.Instance.SetPlayerPitch(s.Pitch, (int)p.playerClientId);
                }
                p.currentVoiceChatIngameSettings.set2D = s.Set2D;
                p.voicePlayerState.Volume = s.Volume;
                src.volume = s.Volume;
            }
        }

        // Dissonance soll die Stimme nicht zur (toten) Spielfigur zurückschieben, solange sie an der Leiche spricht
        private static bool KeepAtBody(object __instance)
        {
            if (saved.Count == 0 || !(__instance is Component c)) return true;
            foreach (var s in saved.Values)
                if (s.Talking && s.P.currentVoiceChatAudioSource != null && c.transform == s.P.currentVoiceChatAudioSource.transform) return false;
            return true;
        }

        // Stimme an der Leiche halten; wenn die Zeit um ist oder jemand lebt wieder: Vanilla neu anwenden
        private static float nextRefresh;
        private static void Tick()
        {
            if (saved.Count == 0) return;
            bool refresh = false;
            foreach (var s in saved.Values.ToArray())
            {
                if (s.P == null) { refresh = true; continue; }
                if (!s.P.isPlayerDead) { saved.Remove(s.P); refresh = true; continue; }
                if (s.Talking)
                {
                    var src = s.P.currentVoiceChatAudioSource;
                    if (src != null && s.P.deadBody != null) src.transform.position = s.P.deadBody.transform.position;
                }
                else if (s.Until > 0f) { s.Until = 0f; refresh = true; }
            }
            if (refresh && Time.unscaledTime >= nextRefresh && StartOfRound.Instance != null)
            {
                nextRefresh = Time.unscaledTime + 0.2f;
                StartOfRound.Instance.UpdatePlayerVoiceEffects();
            }
        }
    }
}

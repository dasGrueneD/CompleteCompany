// 0.51: Ansagen, die alle gleichzeitig betreffen, kommen nur noch einmal und für alle zur selben Zeit.
// - Landung (Auftrag/Wetter/Gefahrenstufe + Sale) und Abheben (Beute) laufen über den echten Schiffslautsprecher
//   (StartOfRound.speakerAudioSource), gebündelt in EINER Ansage. Der Host entscheidet und schickt nur den Text,
//   jeder PC erzeugt die Stimme selbst (ohne Jarvis-Sprachdaten hört man sie nicht – so gewollt).
// - Jagd-Erinnerung 15 Uhr, "Das Schiff fliegt bald!" 23:30, "Quote voll" bleiben beim eigenen Jarvis, aber der Host löst sie
//   für alle gleichzeitig aus. "Quote voll" hört man erst mit Schiffsverbindung (wie bisher).

using System.Collections.Generic;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal static class ShipPa
    {
        internal const byte Normal = 0, NeedsLink = 1;
        private static readonly List<KeyValuePair<byte, string>> pending = new List<KeyValuePair<byte, string>>();

        internal static void Install()
        {
            Messages.On("jarvis.pa", r => { r.ReadValueSafe(out string t); Speak(t); });
            Messages.On("jarvis.allwarn", r => { r.ReadValueSafe(out byte k); r.ReadValueSafe(out string t); Queue(k, t); });
            Messages.OnReset += () => pending.Clear();
        }

        internal static bool IsHost
        {
            get { var nm = NetworkManager.Singleton; return nm == null || !nm.IsListening || nm.IsServer; }
        }

        /// <summary>Host: Ansage über den Schiffslautsprecher bei allen.</summary>
        internal static void Announce(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = Clip(text);
            LethalFlowPlugin.Log.LogInfo("[Jarvis] Schiffslautsprecher: " + text);
            Speak(text);
            Messages.SendToClients("jarvis.pa", 16 + text.Length * 4, w => w.WriteValueSafe(text));
        }

        /// <summary>Host: Warnung, die jeder eigene Jarvis zur selben Zeit sagt.</summary>
        internal static void WarnAll(byte kind, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = Clip(text);
            Queue(kind, text);
            Messages.SendToClients("jarvis.allwarn", 20 + text.Length * 4, w => { w.WriteValueSafe(kind); w.WriteValueSafe(text); });
        }

        private static void Speak(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || Jarvis.Voice == null || Jarvis.Voice.Broken) return;
            if (!Jarvis.Unlocked) return;   // 0.73.3: ohne Funk-Grundmodul (JAR-1) auch keine Schiffs-Ansagen von Jarvis
            Jarvis.Voice.Say(Clip(text), false, Speaker.Ship);
        }

        private static void Queue(byte kind, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            pending.Add(new KeyValuePair<byte, string>(kind, Clip(text)));
            if (pending.Count > 6) pending.RemoveAt(0);
        }

        /// <summary>Client (in Warnings.Tick, nach Stumm/Tod/Hund-Prüfung): eine wartende gemeinsame Warnung sagen.</summary>
        internal static bool TickPending(JarvisBehaviour j, GameNetcodeStuff.PlayerControllerB me)
        {
            for (int i = 0; i < pending.Count; i++)
            {
                var p = pending[i];
                if (p.Key == NeedsLink && !Commands.ShipLink(me)) continue;
                pending.RemoveAt(i);
                j.WarnShared(p.Value);
                return true;
            }
            return false;
        }

        internal static void ClearPending() => pending.Clear();

        /// <summary>"640 Credits im Schiff, es fehlen noch 100." bzw. "740 Credits im Schiff."</summary>
        internal static string LootLine()
        {
            int sum = Commands.ShipScrap();
            var t = TimeOfDay.Instance;
            if (t != null && t.quotaFulfilled < t.profitQuota)
            {
                int missing = t.profitQuota - t.quotaFulfilled - sum;
                if (missing > 0) return L.J($"{sum} Credits im Schiff, es fehlen noch {missing}.", $"{sum} credits in the ship, {missing} still missing.");
            }
            return L.J($"{sum} Credits im Schiff.", $"{sum} credits in the ship.");
        }

        private static string Clip(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 400 ? s.Substring(0, 400) : s;
        }
    }
}

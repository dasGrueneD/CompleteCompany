// Flüstern (eigener Code, 0.23): kurze Nachricht an einen Spieler, erscheint nur bei ihm im Chat.
// Läuft über den Host (lf.whisper → lf.whisperd). 0.24: Walkie-Regel wie bei Jarvis-Nachrichten (Link in Jarvis/ShipLog.cs):
// ohne Walkie nur in Schiffsnähe senden; sonst für später gespeichert. Empfang wartet ebenso, bis Verbindung da ist.
// Geheimnis-Regel: Flüstern an Tote meldet „gesendet“, kommt aber nie an. Tote können nicht flüstern.

using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Modules.Jarvis;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Menu
{
    internal static class Whisper
    {
        internal const string Sent = "Nachricht erfolgreich gesendet!";
        private static float lastSend = -10f;
        private static readonly System.Collections.Generic.Dictionary<ulong, float> hostLast = new System.Collections.Generic.Dictionary<ulong, float>();

        internal static void Install()
        {
            Messages.OnHost("lf.whisper", (sender, r) =>
            {
                r.ReadValueSafe(out ulong to);
                r.ReadValueSafe(out string text);
                if (hostLast.TryGetValue(sender, out var t) && Time.unscaledTime - t < 0.8f) return; // Spam-Schutz
                hostLast[sender] = Time.unscaledTime;
                Deliver(sender, to, Clip(text));
            });
            Messages.On("lf.whisperd", r =>
            {
                r.ReadValueSafe(out ulong from);
                r.ReadValueSafe(out string text);
                Receive(from, Clip(text));
            });
            Messages.OnReset += () => hostLast.Clear();
        }

        private static string Clip(string s)
        {
            s = (s ?? "").Replace("<", "").Replace(">", "").Replace("\n", " ").Trim();
            return s.Length > 120 ? s.Substring(0, 120) : s;
        }

        private static PlayerControllerB Me => StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null;

        /// <summary>Abschicken. Rückgabe: Text für die Statuszeile.</summary>
        internal static string Send(PlayerControllerB target, string text)
        {
            text = Clip(text);
            var me = Me;
            if (text.Length == 0) return "Erst etwas eintippen.";
            if (me == null || target == null) return L.T("Nur in einer Lobby möglich.", "Only possible in a lobby.");
            if (me.isPlayerDead) return L.T("Tote können nicht flüstern.", "The dead cannot whisper.");
            if (Time.unscaledTime - lastSend < 1f) return "Kurz warten …";
            lastSend = Time.unscaledTime;
            if (!Link.Has(me))
            {
                Link.Queue(() => SendNow(target, text), true);
                return L.T("Keine Verbindung zum Schiff. Gespeichert, geht am Schiff (oder mit Walkie) raus.", "No link to the ship. Saved, it goes out at the ship (or with a walkie).");
            }
            return SendNow(target, text);
        }

        private static string SendNow(PlayerControllerB target, string text)
        {
            var me = Me;
            if (me == null || me.isPlayerDead || target == null) return "Nicht gesendet.";
            if (target == me) { Chat.Add(text, "Notiz"); return "Notiz in deinen Chat geschrieben."; }
            Chat.Add(text, L.T("an ", "to ") + Mates.Display(target) + L.T(" (geflüstert)", " (whispered)"));
            if (target.isPlayerDead) return Sent; // kommt nie an, verrät aber nichts
            var nm = NetworkManager.Singleton;
            if (nm == null) return "Keine Verbindung.";
            if (nm.IsServer) Deliver(nm.LocalClientId, target.actualClientId, text);
            else Messages.SendToHost("lf.whisper", 24 + text.Length * 4, w => { w.WriteValueSafe(target.actualClientId); w.WriteValueSafe(text); });
            return Sent;
        }

        private static void Deliver(ulong from, ulong to, string text)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || text.Length == 0 || from == to) return;
            var sor = StartOfRound.Instance;
            var sender = sor?.allPlayerScripts?.FirstOrDefault(p => p != null && p.actualClientId == from && p.isPlayerControlled);
            var target = sor?.allPlayerScripts?.FirstOrDefault(p => p != null && p.actualClientId == to && (p.isPlayerControlled || p.isPlayerDead));
            if (target == null || target.isPlayerDead || sender == null || sender.isPlayerDead) return;
            if (to == NetworkManager.ServerClientId) Receive(from, text);
            else if (nm.ConnectedClientsIds.Contains(to)) Messages.SendToClient(to, "lf.whisperd", 24 + text.Length * 4, w => { w.WriteValueSafe(from); w.WriteValueSafe(text); });
        }

        private static void Receive(ulong from, string text)
        {
            var me = Me;
            if (me == null || me.isPlayerDead || text.Length == 0) return;
            if (!Link.Has(me)) { Link.Hold(() => Receive(from, text)); return; } // 0.24: wartet bis Schiffsnähe/Walkie
            var sender = StartOfRound.Instance.allPlayerScripts.FirstOrDefault(p => p != null && p.actualClientId == from);
            Chat.Add(text, (sender != null ? Mates.Display(sender) : "?") + L.T(" (flüstert)", " (whispers)"));
        }
    }
}

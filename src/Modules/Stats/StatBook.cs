// Statistiken (M5): Zahlen, Speichern und Abgleich. Gezählt wird in StatTracker.cs, angezeigt in Menu/FlowMenuStats.cs.
// Jeder PC zählt nur sich selbst. All-Time liegt lokal neben der persönlichen cfg (über alle Spielstände, wandert beim
// Profil-Teilen nicht mit). Die Sitzung (= diese Lobby) schickt jeder an den Host, der Host verteilt alle an alle.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LethalFlow.Net;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Stats
{
    /// <summary>Zahlen eines Spielers. Schlüssel siehe Stat; unbekannte Schlüssel (andere Version) bleiben erhalten.</summary>
    internal sealed class StatSet
    {
        internal ulong Id;
        internal string Name = "";
        internal readonly SortedDictionary<string, float> V = new SortedDictionary<string, float>(StringComparer.Ordinal);

        internal float this[string key] => V.TryGetValue(key, out var v) ? v : 0f;
        internal void Add(string key, float n) => V[key] = this[key] + n;

        /// <summary>Häufigster Eintrag einer Gruppe, z. B. der Verursacher mit den meisten Toden.</summary>
        internal (string key, float n) Top(string prefix)
        {
            var best = ((string)null, 0f);
            foreach (var kv in V) if (kv.Value > best.Item2 && kv.Key.StartsWith(prefix, StringComparison.Ordinal)) best = (kv.Key.Substring(prefix.Length), kv.Value);
            return best;
        }
    }

    internal static class Stat
    {
        internal const string Deaths = "tode", Scrap = "schrott", Kills = "monster", Mines = "minen", Emotes = "emotes", In = "meter.innen", Out = "meter.aussen",
            Falls = "stuerze", Rounds = "runden", Quotas = "quoten", Spent = "credits", Door = "tuer";
        /// <summary>Gruppe „wodurch“: Monster, Falle oder Todesursache.</summary>
        internal const string By = "durch.";
    }

    internal static class StatBook
    {
        private const string MsgMine = "stats.mine", MsgAll = "stats.all";
        private const float SendEvery = 5f, SaveEvery = 60f;
        private const int MaxKeys = 200, MaxPlayers = 64;

        internal static readonly StatSet AllTime = new StatSet();
        /// <summary>Eigene Zahlen dieser Lobby.</summary>
        internal static StatSet Session { get; private set; } = new StatSet();
        /// <summary>Alle Spieler dieser Lobby mit LethalFlow, auch wer schon gegangen ist. Beim Host das Original, sonst die letzte Kopie.</summary>
        private static readonly Dictionary<ulong, StatSet> crew = new Dictionary<ulong, StatSet>();

        internal static bool InLobby { get; private set; }
        private static ulong lobby;
        private static bool sendDirty, crewDirty, saveDirty;
        private static float nextSend, nextSave;

        internal static void Install()
        {
            Load();
            Messages.OnHost(MsgMine, (sender, r) =>
            {
                var s = Read(r);
                if (s.Id == 0) s.Id = LocalId(sender);
                if (!crew.ContainsKey(s.Id) && crew.Count >= MaxPlayers) return;
                crew[s.Id] = s;
                crewDirty = true;
            });
            Messages.On(MsgAll, r =>
            {
                r.ReadValueSafe(out int n);
                crew.Clear();
                for (int i = 0; i < n && i < MaxPlayers; i++) { var s = Read(r); crew[s.Id] = s; }
            });
            Messages.OnReset += Left;
            Application.quitting += Save;
        }

        // ---------- Zählen ----------
        internal static void Add(string key, float n = 1f)
        {
            if (n == 0f || float.IsNaN(n) || float.IsInfinity(n)) return;
            AllTime.Add(key, n);
            saveDirty = true;
            if (!InLobby) return;
            Session.Add(key, n);
            sendDirty = true;
        }

        // ---------- Sitzung ----------
        /// <summary>Lobby betreten. Wer nach einem Verbindungsabbruch in dieselbe Steam-Lobby zurückkommt, zählt weiter.</summary>
        internal static void Joined(ulong lobbyId)
        {
            if (lobbyId == 0 || lobbyId != lobby) Session = new StatSet();
            lobby = lobbyId;
            crew.Clear();
            InLobby = true;
            sendDirty = true;
            nextSend = Time.unscaledTime + 2f;
        }

        private static void Left()
        {
            if (!InLobby) return;
            InLobby = false;
            crew.Clear();
            Save();
        }

        /// <summary>Steam-ID, im LAN eine kleine Zahl aus der Client-Nummer (auf allen PCs gleich).</summary>
        private static ulong LocalId(ulong clientId) => 1UL + clientId;
        private static ulong MyId()
        {
            var gm = GameNetworkManager.Instance;
            try { if (gm != null && !gm.disableSteam && Steamworks.SteamClient.IsValid) return Steamworks.SteamClient.SteamId.Value; } catch { }
            var nm = NetworkManager.Singleton;
            return LocalId(nm != null ? nm.LocalClientId : 0UL);
        }

        private static void StampSession()
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            Session.Id = MyId();
            if (me != null && !string.IsNullOrEmpty(me.playerUsername)) Session.Name = me.playerUsername;
        }

        /// <summary>Alle Spieler der Lobby, man selbst zuerst und immer mit den neuesten Zahlen.</summary>
        internal static List<StatSet> Crew()
        {
            StampSession();
            var list = new List<StatSet> { Session };
            list.AddRange(crew.Values.Where(s => s.Id != Session.Id).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase));
            return list;
        }

        /// <summary>Neueste Zahlen eines Spielers der Lobby (die Kopien werden bei jedem Abgleich ersetzt).</summary>
        internal static StatSet Of(ulong id) => id == Session.Id ? Session : crew.TryGetValue(id, out var s) ? s : null;

        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (saveDirty && now >= nextSave) { nextSave = now + SaveEvery; Save(); }
            if (!InLobby || now < nextSend) return;
            nextSend = now + SendEvery;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (sendDirty)
            {
                sendDirty = false;
                StampSession();
                if (nm.IsServer) { crew[Session.Id] = Session; crewDirty = true; }
                else Messages.SendToHost(MsgMine, Size(Session), w => Write(w, Session));
            }
            if (!crewDirty || !nm.IsServer) return;
            crewDirty = false;
            Messages.SendToClients(MsgAll, 4 + crew.Values.Sum(Size), w =>
            {
                w.WriteValueSafe(crew.Count);
                foreach (var s in crew.Values) Write(w, s);
            });
        }

        // ---------- Netz ----------
        private static int Size(StatSet s) => 32 + s.Name.Length * 2 + s.V.Keys.Sum(k => 8 + k.Length * 2);

        private static void Write(FastBufferWriter w, StatSet s)
        {
            w.WriteValueSafe(s.Id);
            w.WriteValueSafe(s.Name);
            var part = s.V.Take(MaxKeys).ToList();
            w.WriteValueSafe(part.Count);
            foreach (var kv in part) { w.WriteValueSafe(kv.Key); w.WriteValueSafe(kv.Value); }
        }

        private static StatSet Read(FastBufferReader r)
        {
            var s = new StatSet();
            r.ReadValueSafe(out s.Id);
            r.ReadValueSafe(out s.Name);
            r.ReadValueSafe(out int n);
            for (int i = 0; i < n && i < MaxKeys; i++) { r.ReadValueSafe(out string k); r.ReadValueSafe(out float v); s.V[k] = v; }
            return s;
        }

        // ---------- Datei (eine Zeile je Wert: schlüssel=zahl) ----------
        // Testläufe (-autotest) zählen in eine eigene Datei, damit sie die echten Zahlen nicht verfälschen.
        private static string FilePath => Path.Combine(Application.persistentDataPath, LethalFlowPlugin.Guid +
            (Environment.GetCommandLineArgs().Any(a => a.Equals("-autotest", StringComparison.OrdinalIgnoreCase)) ? ".statistik-test.txt" : ".statistik.txt"));

        private static void Load()
        {
            try
            {
                string f = File.Exists(FilePath) ? FilePath : FilePath + ".alt";
                if (!File.Exists(f)) return;
                foreach (var line in File.ReadAllLines(f))
                {
                    int i = line.LastIndexOf('=');
                    if (i > 0 && float.TryParse(line.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) AllTime.V[line.Substring(0, i)] = v;
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Statistik: nicht gelesen: " + e.Message); }
        }

        /// <summary>Erst daneben schreiben, dann tauschen: Ein Absturz mittendrin löscht nichts.</summary>
        internal static void Save()
        {
            if (!saveDirty) return;
            try
            {
                string f = FilePath, neu = f + ".neu", alt = f + ".alt";
                File.WriteAllLines(neu, AllTime.V.Select(kv => kv.Key + "=" + kv.Value.ToString("R", CultureInfo.InvariantCulture)));
                if (File.Exists(f)) { if (File.Exists(alt)) File.Delete(alt); File.Move(f, alt); }
                File.Move(neu, f);
                saveDirty = false;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Statistik: nicht gespeichert: " + e.Message); }
        }
    }
}

// 0.87 (Wunsch 22.11.): Host-Einstellungen gelten für alle.
// Der Host schickt beim Beitreten (und bei jeder Änderung) die Werte aller Host-Einstellungen (HostRules) an die Mitspieler.
// Beim Mitspieler gelten sie nur im Speicher: Seine Datei behält seine eigenen Werte (beim Speichern werden sie zurückgeschrieben),
// und beim Verlassen der Lobby kommen seine Werte zurück. Module an/aus werden nicht übertragen (wirken erst nach Neustart).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;

namespace LethalFlow.Modules.Menu
{
    internal static class HostConfig
    {
        private static readonly Dictionary<ConfigEntryBase, string> originals = new Dictionary<ConfigEntryBase, string>();
        private static bool applying, requested;

        internal static void Install()
        {
            Messages.OnHost("cfg.req", (sender, r) => SendAll(sender));
            Messages.On("cfg.vals", Receive);
            Messages.OnReset += () => { requested = false; RestoreOriginals(); };
            HostSync.OnSynced += () => { if (HostRules.IsGuest && !requested) { requested = true; Messages.SendToHost("cfg.req", 8, w => w.WriteValueSafe((byte)1)); } };
            LethalFlowPlugin.Cfg.SettingChanged += (_, a) =>
            {
                if (applying || !HostSync.IsHost || a?.ChangedSetting == null) return;
                var e = a.ChangedSetting;
                if (!Synced(e)) return;
                Send(new List<ConfigEntryBase> { e }, null);
            };
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(ConfigFile), nameof(ConfigFile.Save)), postfix: new HarmonyMethod(typeof(HostConfig), nameof(AfterSave)));
        }

        private static bool Synced(ConfigEntryBase e) => e.Definition.Section != "Module" && HostRules.IsHostEntry(LethalFlowPlugin.Cfg, e);

        private static void SendAll(ulong client)
        {
            var list = LethalFlowPlugin.Cfg.Select(kv => kv.Value).Where(Synced).ToList();
            Send(list, client);
        }

        private static void Send(List<ConfigEntryBase> list, ulong? client)
        {
            if (list.Count == 0) return;
            var items = list.Select(e => (e.Definition.Section, e.Definition.Key, e.GetSerializedValue() ?? "")).ToList();
            int size = 16 + items.Sum(x => 12 + (x.Section.Length + x.Key.Length + x.Item3.Length) * 4);
            Action<FastBufferWriter> write = w =>
            {
                w.WriteValueSafe(items.Count);
                foreach (var (s, k, v) in items) { w.WriteValueSafe(s); w.WriteValueSafe(k); w.WriteValueSafe(v); }
            };
            if (client.HasValue) Messages.SendToClient(client.Value, "cfg.vals", size, write);
            else Messages.SendToClients("cfg.vals", size, write);
        }

        private static void Receive(FastBufferReader r)
        {
            r.ReadValueSafe(out int n);
            int changed = 0;
            var cfg = LethalFlowPlugin.Cfg;
            bool save = cfg.SaveOnConfigSet;
            applying = true;
            cfg.SaveOnConfigSet = false;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    r.ReadValueSafe(out string s); r.ReadValueSafe(out string k); r.ReadValueSafe(out string v);
                    Find(cfg, s, k, out var e);
                    if (e == null || !HostRules.IsHostEntry(cfg, e)) continue;   // nur echte Host-Einstellungen annehmen
                    string cur = e.GetSerializedValue();
                    if (cur == v) continue;
                    if (!originals.ContainsKey(e)) originals[e] = cur;
                    try { e.SetSerializedValue(v); changed++; } catch { }
                }
            }
            finally { cfg.SaveOnConfigSet = save; applying = false; }
            if (changed > 0) LethalFlowPlugin.Log.LogInfo($"Host-Einstellungen: {changed} Werte vom Host übernommen (nur im Speicher).");
        }

        private static bool Find(ConfigFile cfg, string s, string k, out ConfigEntryBase e)
        {
            e = null;
            foreach (var kv in cfg) if (kv.Key.Section == s && kv.Key.Key == k) { e = kv.Value; return true; }
            return false;
        }

        private static void RestoreOriginals()
        {
            if (originals.Count == 0) return;
            var cfg = LethalFlowPlugin.Cfg;
            bool save = cfg.SaveOnConfigSet;
            applying = true;
            cfg.SaveOnConfigSet = false;
            try { foreach (var kv in originals) try { kv.Key.SetSerializedValue(kv.Value); } catch { } }
            finally { cfg.SaveOnConfigSet = save; applying = false; }
            LethalFlowPlugin.Log.LogInfo($"Host-Einstellungen: {originals.Count} eigene Werte wiederhergestellt.");
            originals.Clear();
        }

        // Datei soll die eigenen Werte behalten: nach dem Speichern die übernommenen Zeilen wieder auf die eigenen Werte setzen.
        public static void AfterSave(ConfigFile __instance)
        {
            if (originals.Count == 0 || __instance != LethalFlowPlugin.Cfg) return;
            try
            {
                var path = __instance.ConfigFilePath;
                var lines = File.ReadAllLines(path).ToList();
                var bySec = originals.GroupBy(kv => kv.Key.Definition.Section).ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Key.Definition.Key, x => x.Value));
                string sec = null; bool any = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    var t = lines[i].Trim();
                    if (t.StartsWith("[") && t.EndsWith("]")) { sec = t.Substring(1, t.Length - 2); continue; }
                    if (sec == null || t.StartsWith("#") || !bySec.TryGetValue(sec, out var keys)) continue;
                    int eq = lines[i].IndexOf(" = ", StringComparison.Ordinal);
                    if (eq <= 0) continue;
                    var key = lines[i].Substring(0, eq);
                    if (keys.TryGetValue(key, out var val)) { lines[i] = key + " = " + val; any = true; }
                }
                if (any) File.WriteAllLines(path, lines);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Host-Einstellungen: Datei nicht angepasst: " + e.Message); }
        }
    }
}

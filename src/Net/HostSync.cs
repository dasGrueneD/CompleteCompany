// Host-Sync: Gameplay-Einstellungen des Hosts an alle Clients schicken.
// Ersetzt die drei verschiedenen Eigenbau-Syncs der Original-Mods (BetterStamina, LethalRegeneration, Buyables).
//
// Regel: Es gelten immer die Werte des HOSTS. Wer hostet (oder Sam), bestimmt die Regeln für alle.
// Solange ein Client noch nichts vom Host gehört hat (oder der Host LethalFlow nicht hat), gelten die
// neutralen Vanilla-Werte. So bekommt niemand Vorteile, die der Host nicht vorgesehen hat.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace LethalFlow.Net
{
    internal static class HostSync
    {
        private const string MsgRequest = "LethalFlow_SyncRequest";
        private const string MsgValues = "LethalFlow_SyncValues";
        private const byte Version = 1;

        private class Entry { public Func<float> local; public float neutral; }
        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private static readonly Dictionary<string, float> received = new Dictionary<string, float>();
        private static bool installed;

        internal static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        internal static bool Synced { get; private set; }
        internal static event Action OnSynced;

        /// <summary>Wert anmelden: lokaler Config-Wert (gilt beim Host) und neutraler Vanilla-Wert (vor dem Sync).</summary>
        internal static void Register(string key, Func<float> local, float neutral)
        {
            entries[key] = new Entry { local = local, neutral = neutral };
            HookLivePush();
            if (!installed)
            {
                installed = true;
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "ConnectClientToPlayerObject"),
                    postfix: new HarmonyMethod(typeof(HostSync), nameof(OnLocalPlayerConnected)));
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GameNetworkManager), "StartDisconnect"),
                    postfix: new HarmonyMethod(typeof(HostSync), nameof(Reset)));
            }
        }

        // 0.69 Skill-Tree: Team-Skills überschreiben beim Host einzelne Werte (null = Config-Wert gilt).
        private static readonly Dictionary<string, Func<float?>> overrides = new Dictionary<string, Func<float?>>();
        internal static void Override(string key, Func<float?> f) => overrides[key] = f;
        private static float Local(string key, Entry e)
        {
            if (overrides.TryGetValue(key, out var f))
                try { var v = f(); if (v.HasValue) return v.Value; } catch { }
            return e.local();
        }

        internal static float Get(string key)
        {
            if (!entries.TryGetValue(key, out var e)) return 0f;
            if (IsHost) return Local(key, e);
            return Synced && received.TryGetValue(key, out var v) ? v : e.neutral;
        }

        internal static bool GetBool(string key) => Get(key) > 0.5f;

        public static void Reset() { Synced = false; received.Clear(); }

        public static void OnLocalPlayerConnected()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            Reset();
            if (nm.IsServer)
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgRequest, OnRequest);
                Synced = true;
                OnSynced?.Invoke();
                LethalFlowPlugin.Log.LogInfo($"Host-Sync: Du bist Host, deine {entries.Count} Gameplay-Werte gelten für alle.");
            }
            else
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(MsgValues, OnValues);
                using (var w = new FastBufferWriter(1, Allocator.Temp))
                {
                    w.WriteByte(Version);
                    nm.CustomMessagingManager.SendNamedMessage(MsgRequest, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
                }
                LethalFlowPlugin.Log.LogInfo("Host-Sync: Werte beim Host angefragt (bis zur Antwort gelten Vanilla-Werte).");
            }
        }

        private static void OnRequest(ulong clientId, FastBufferReader reader)
        {
            if (!IsHost) return;
            SendValues(clientId);
        }

        // Live-Push: Ändert der Host im Spiel eine Einstellung (Modify Flow), bekommen alle Clients die neuen
        // Werte sofort (kurz entprellt, damit Schieberegler nicht jede Zwischenstufe schicken).
        private static bool pushHooked, pushPending;
        internal static void HookLivePush()
        {
            if (pushHooked || LethalFlowPlugin.Cfg == null) return;
            pushHooked = true;
            LethalFlowPlugin.Cfg.SettingChanged += (_, __) => SchedulePush();
        }

        private static void SchedulePush()
        {
            if (!IsHost || pushPending || Modules.Gameplay.FlowRunner.I == null) return;
            pushPending = true;
            Modules.Gameplay.FlowRunner.I.StartCoroutine(PushLater());
        }

        private static System.Collections.IEnumerator PushLater()
        {
            yield return new UnityEngine.WaitForSecondsRealtime(0.5f);
            pushPending = false;
            Push();
        }

        internal static void Push()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !Synced) return;
            int n = 0;
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) { SendValues(id); n++; }
            try { OnSynced?.Invoke(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Host-Sync: " + e); }
            if (n > 0) LethalFlowPlugin.Log.LogInfo($"Host-Sync: geänderte Werte live an {n} Mitspieler geschickt.");
        }

        private static void SendValues(ulong clientId)
        {
            int size = 8;
            foreach (var kv in entries) size += 4 + kv.Key.Length * 4 + 4;
            using (var w = new FastBufferWriter(size, Allocator.Temp))
            {
                w.WriteByte(Version);
                w.WriteValueSafe(entries.Count);
                foreach (var kv in entries)
                {
                    w.WriteValueSafe(kv.Key);
                    w.WriteValueSafe(Local(kv.Key, kv.Value));
                }
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(MsgValues, clientId, w, w.Length > 1100 ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.Reliable); // >1280 Byte nur fragmentiert
            }
        }

        private static void OnValues(ulong _, FastBufferReader reader)
        {
            try
            {
                reader.ReadByte(out byte version);
                if (version != Version) { LethalFlowPlugin.Log.LogWarning($"Host-Sync: Host hat eine andere LethalFlow-Version (Sync-Format {version}), es gelten Vanilla-Werte."); return; }
                reader.ReadValueSafe(out int count);
                received.Clear();
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out string key);
                    reader.ReadValueSafe(out float value);
                    received[key] = value;
                }
                Synced = true;
                OnSynced?.Invoke();
                LethalFlowPlugin.Log.LogInfo($"Host-Sync: {count} Werte vom Host übernommen.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Host-Sync: Antwort des Hosts nicht lesbar: " + e.Message); }
        }
    }
}

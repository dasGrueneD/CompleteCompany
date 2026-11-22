// Internes Nachrichten-System von LethalFlow (Ausbau des Host-Syncs).
// Der HOST entscheidet, Clients hören zu (ab 0.11 dürfen Clients Anfragen an den Host schicken: OnHost/SendToHost). Jedes Modul meldet seine Nachricht mit einem Namen an:
//   Messages.On("traps.turret", reader => ...);                     // Client-Seite
//   Messages.SendToClients("traps.turret", 16, w => { ... });       // Host-Seite
// Bewusst nur für eigene Module (keine öffentliche Schnittstelle für fremde Mods). Die Namen bekommen
// automatisch den Vorsatz "LethalFlow_", damit sie sich nicht mit anderen Mods überschneiden.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace LethalFlow.Net
{
    internal static class Messages
    {
        // Normale Reliable-Nachrichten dürfen höchstens ~1280 Byte groß sein, größere müssen fragmentiert gehen.
        private static NetworkDelivery Delivery(FastBufferWriter w) => w.Length > 1100 ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.Reliable;

        private const string Prefix = "LethalFlow_";
        private static readonly Dictionary<string, Action<FastBufferReader>> handlers = new Dictionary<string, Action<FastBufferReader>>();
        private static readonly Dictionary<string, Action<ulong, FastBufferReader>> hostHandlers = new Dictionary<string, Action<ulong, FastBufferReader>>();
        private static readonly List<ulong> targets = new List<ulong>();
        private static bool installed;

        /// <summary>Wird beim Verlassen einer Lobby aufgerufen: Module räumen hier ihre Zustände auf.</summary>
        internal static event Action OnReset;

        internal static bool IsHost => HostSync.IsHost;

        /// <summary>Handler für eine Host-Nachricht anmelden (läuft nur bei Clients, nie beim Host selbst).</summary>
        internal static void On(string name, Action<FastBufferReader> handler)
        {
            handlers[name] = handler;
            EnsureInstalled();
        }

        /// <summary>0.11: Handler für eine Client-Anfrage anmelden (läuft nur beim Host). Der Host prüft selbst, ob er sie annimmt.</summary>
        internal static void OnHost(string name, Action<ulong, FastBufferReader> handler)
        {
            hostHandlers[name] = handler;
            EnsureInstalled();
        }

        private static void EnsureInstalled()
        {
            if (installed) return;
            installed = true;
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "ConnectClientToPlayerObject"),
                postfix: new HarmonyMethod(typeof(Messages), nameof(RegisterHandlers)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GameNetworkManager), "StartDisconnect"),
                postfix: new HarmonyMethod(typeof(Messages), nameof(Reset)));
        }

        public static void RegisterHandlers()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (nm.IsServer)
            {
                foreach (var kv in hostHandlers)
                {
                    var name = kv.Key;
                    var handler = kv.Value;
                    nm.CustomMessagingManager.RegisterNamedMessageHandler(Prefix + name, (sender, reader) =>
                    {
                        try { handler(sender, reader); }
                        catch (Exception e) { LethalFlowPlugin.Log.LogError($"Anfrage '{name}' von Client {sender} nicht lesbar: {e.Message}"); }
                    });
                }
                return;
            }
            foreach (var kv in handlers)
            {
                var name = kv.Key;
                var handler = kv.Value;
                nm.CustomMessagingManager.RegisterNamedMessageHandler(Prefix + name, (sender, reader) =>
                {
                    if (sender != NetworkManager.ServerClientId) return; // nur der Host darf entscheiden
                    try { handler(reader); }
                    catch (Exception e) { LethalFlowPlugin.Log.LogError($"Nachricht '{name}' vom Host nicht lesbar: {e.Message}"); }
                });
            }
        }

        public static void Reset() => OnReset?.Invoke();

        /// <summary>0.11: Client schickt eine Anfrage an den Host (der Host entscheidet und antwortet mit SendToClients).</summary>
        internal static void SendToHost(string name, int size, Action<FastBufferWriter> write)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || !nm.IsClient) return;
            using (var w = new FastBufferWriter(size, Allocator.Temp))
            {
                write(w);
                nm.CustomMessagingManager.SendNamedMessage(Prefix + name, NetworkManager.ServerClientId, w, Delivery(w));
            }
        }

        /// <summary>0.11: Host schickt eine Nachricht an genau einen Client (z. B. Zustand für einen Nachzügler).</summary>
        internal static void SendToClient(ulong clientId, string name, int size, Action<FastBufferWriter> write)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || clientId == NetworkManager.ServerClientId) return;
            using (var w = new FastBufferWriter(size, Allocator.Temp))
            {
                write(w);
                nm.CustomMessagingManager.SendNamedMessage(Prefix + name, clientId, w, Delivery(w));
            }
        }

        /// <summary>Host schickt eine Nachricht an alle Clients. size = Bytes, die write höchstens schreibt.</summary>
        internal static void SendToClients(string name, int size, Action<FastBufferWriter> write)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            targets.Clear();
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) targets.Add(id);
            if (targets.Count == 0) return;
            using (var w = new FastBufferWriter(size, Allocator.Temp))
            {
                write(w);
                nm.CustomMessagingManager.SendNamedMessage(Prefix + name, targets, w, Delivery(w));
            }
        }
    }
}

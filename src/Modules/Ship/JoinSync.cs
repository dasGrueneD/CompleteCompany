// Abgleich beim Beitritt absichern (nur Host).
// Netcode trägt den Neuen zuerst bei allen Objekten als Empfänger ein und packt danach den ganzen Spielstand in EINE Nachricht.
// Wirft dabei ein einziges Objekt einen Fehler, geht diese Nachricht nie raus: Der Neue ist verbunden, bekommt laufend
// "Deferred messages ... OnSpawn", lädt aber nie das Schiff und hängt beim Laden.
//  - Zerstörte Objekte fliegen vor dem Packen aus der Liste.
//  - Jedes Objekt wird einmal zur Probe gepackt; was dabei scheitert, bleibt weg und steht mit Name und Grund im Log.

using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace LethalFlow.Modules.Ship
{
    internal static class JoinSync
    {
        private const int MaxProbe = 16 * 1024 * 1024;

        internal static void Install(Harmony h)
        {
            var t = typeof(JoinSync);
            h.Patch(AccessTools.Method(typeof(SceneEventData), nameof(SceneEventData.AddSpawnedNetworkObjects)),
                prefix: new HarmonyMethod(t, nameof(DropDestroyed)), postfix: new HarmonyMethod(t, nameof(DropBroken)));
            h.Patch(AccessTools.Method(typeof(NetworkSceneManager), nameof(NetworkSceneManager.SynchronizeNetworkObjects)),
                finalizer: new HarmonyMethod(t, nameof(Report)));
        }

        public static void DropDestroyed(SceneEventData __instance)
        {
            var sm = __instance.m_NetworkManager.SpawnManager;
            int n = sm.SpawnedObjectsList.RemoveWhere(o => o == null);
            var dead = new List<ulong>();
            foreach (var kv in sm.SpawnedObjects) if (kv.Value == null) dead.Add(kv.Key);
            foreach (var id in dead) sm.SpawnedObjects.Remove(id);
            if (n > 0 || dead.Count > 0)
                LethalFlowPlugin.Log.LogWarning($"Beitritt: {Math.Max(n, dead.Count)} zerstörte Netzwerk-Objekte aus der Liste genommen (IDs {string.Join(", ", dead)}).");
        }

        public static void DropBroken(SceneEventData __instance)
        {
            var list = __instance.m_NetworkObjectsSync;
            ulong client = __instance.TargetClientId;
            int bytes = 0, dropped = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var no = list[i];
                // Netcode nimmt auch Kind-Objekte auf, die nie im Netzwerk angemeldet wurden; auch die scheitern an der Probe
                string why = no == null ? "zerstört" : Probe(no, client, ref bytes);
                if (why == null) continue;
                list.RemoveAt(i);
                dropped++;
                LethalFlowPlugin.Log.LogWarning($"Beitritt: Objekt ausgelassen: {Describe(no)}: {why}");
            }
            LethalFlowPlugin.Log.LogInfo($"Beitritt: Abgleich für Client {client}: {list.Count} Objekte, {bytes / 1024} KB, {dropped} ausgelassen.");
        }

        private static string Probe(NetworkObject no, ulong client, ref int bytes)
        {
            var w = new FastBufferWriter(4096, Allocator.Temp, MaxProbe);
            try
            {
                no.GetMessageSceneObject(client).Serialize(w);
                bytes += w.Length;
                return null;
            }
            catch (Exception e) { return e.ToString(); }
            finally { w.Dispose(); }
        }

        private static string Describe(NetworkObject no)
        {
            if (no == null) return "?";
            var tr = no.transform;
            string path = tr.name;
            while ((tr = tr.parent) != null) path = tr.name + "/" + path;
            return $"{path} (ID {no.NetworkObjectId}, angemeldet {no.IsSpawned}, Szenen-Objekt {no.IsSceneObject?.ToString() ?? "-"})";
        }

        public static Exception Report(Exception __exception, ulong clientId)
        {
            if (__exception != null)
                LethalFlowPlugin.Log.LogError($"Beitritt: Abgleich für Client {clientId} fehlgeschlagen, er hängt beim Laden: {__exception}");
            return __exception;
        }
    }
}

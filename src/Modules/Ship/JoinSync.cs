// Abgleich beim Beitritt absichern (nur Host).
// Netcode trägt den Neuen zuerst bei allen Objekten als Empfänger ein und packt danach den ganzen Spielstand in EINE Nachricht.
// Scheitert das an einem einzigen Objekt, geht die Nachricht nie raus: Der Neue ist verbunden, bekommt laufend
// "Deferred messages ... OnSpawn", lädt aber nie das Schiff. Der Host versucht den Beitritt danach in jedem Bild erneut (Log-Flut).
// Ursache laut Host-Log vom 27.12.: Jedes Objekt merkt sich beim Erzeugen seinen Eltern-Knoten (m_CachedParent). Bei Beute ist das ein
// Knoten des Mondes, und den gibt es nach dem Abflug nicht mehr. Beim Sortieren greift Netcode trotzdem darauf zu -> NullReferenceException.
//  - Veraltete Eltern-Knoten werden vor dem Sortieren vergessen.
//  - Zerstörte Objekte fliegen vor dem Packen aus der Liste.
//  - Jedes Objekt wird einmal zur Probe gepackt; was dabei scheitert, bleibt weg und steht mit Name und Grund im Log.
//  - Geht es trotzdem schief, wird der Neue mit Begründung getrennt, statt ewig zu hängen.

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
            h.Patch(AccessTools.Method(typeof(SceneEventData), nameof(SceneEventData.SortChildrenNetworkObjects)),
                prefix: new HarmonyMethod(t, nameof(ForgetDeadParents)));
            h.Patch(AccessTools.Method(typeof(NetworkSceneManager), nameof(NetworkSceneManager.SynchronizeNetworkObjects)),
                finalizer: new HarmonyMethod(t, nameof(Report)));
        }

        private static int healed;
        public static void ForgetDeadParents(NetworkObject first, NetworkObject second)
        {
            ForgetDeadParent(first);
            ForgetDeadParent(second);
        }

        private static void ForgetDeadParent(NetworkObject no)
        {
            var p = no.GetCachedParent();
            if (p is null || p != null) return;   // nie gesetzt oder noch da; übrig bleibt: zerstört
            no.SetCachedParent(null);
            healed++;
        }

        public static void DropDestroyed(SceneEventData __instance)
        {
            healed = 0;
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
            LethalFlowPlugin.Log.LogInfo($"Beitritt: Abgleich für Client {client}: {list.Count} Objekte, {bytes / 1024} KB, {dropped} ausgelassen, {healed} veraltete Eltern-Knoten.");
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

        private static readonly Queue<ulong> failed = new Queue<ulong>();

        // Fehler schlucken: Sonst bleibt der Beitritt in der Warteschlange und Netcode wiederholt ihn in jedem Bild.
        public static Exception Report(Exception __exception, ulong clientId)
        {
            if (__exception == null) return null;
            LethalFlowPlugin.Log.LogError($"Beitritt: Abgleich für Client {clientId} fehlgeschlagen, wird getrennt: {__exception}");
            failed.Enqueue(clientId);
            return null;
        }

        /// <summary>Aus LateJoin.Runner: Trennen erst im nächsten Bild, nicht mitten in der Beitritts-Prüfung.</summary>
        internal static void Tick()
        {
            if (failed.Count == 0) return;
            ulong id = failed.Dequeue();
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer && nm.ConnectedClients.ContainsKey(id))
                nm.DisconnectClient(id, L.T("Der Host konnte dir das Schiff nicht schicken. Bitte eine neue Lobby öffnen.", "The host could not send you the ship. Please open a new lobby."));
        }
    }
}

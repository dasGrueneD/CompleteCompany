// Modul 1: Außen-NavMesh asynchron neu bauen
//
// Problem (gemessen mit LagProbe, 04.11.2026): Vanilla v81 ruft in RoundManager.SpawnOutsideHazards()
// NavMeshSurface.BuildNavMesh() für die komplette Außenkarte auf – synchron auf dem Hauptthread.
// Das friert das Spiel bei jeder Landung ~2,2 s ein, auf jedem Client.
//
// Lösung: Den Aufruf per Transpiler durch NavMeshSurface.UpdateNavMesh() ersetzen. Das baut auf
// Worker-Threads im Hintergrund, das alte NavMesh bleibt bis zum Abschluss gültig.
// PathfindingLib hält während des asynchronen Updates seinen Schreib-Lock (bis AsyncOperation.completed),
// ist also kompatibel.

using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LethalFlow.Modules
{
    internal static class OutsideNavMeshAsync
    {
        private static readonly MethodInfo BuildNavMesh = AccessTools.Method(typeof(NavMeshSurface), nameof(NavMeshSurface.BuildNavMesh));
        private static readonly MethodInfo Replacement = AccessTools.Method(typeof(OutsideNavMeshAsync), nameof(RebuildAsync));
        private static int replaced;

        internal static void Install()
        {
            if (!LethalFlowPlugin.Enabled("Außen-NavMesh asynchron", "Baut das Außen-NavMesh nach dem Spawnen der Außen-Hindernisse im Hintergrund statt synchron (entfernt den ~2 s Freeze nach der Landung).")) return;
            var target = AccessTools.Method(AccessTools.TypeByName("RoundManager"), "SpawnOutsideHazards");
            if (target == null) { LethalFlowPlugin.Log.LogWarning("NavMesh: RoundManager.SpawnOutsideHazards nicht gefunden – Modul aus."); return; }
            InitWorkers();
            LethalFlowPlugin.H.Patch(target, transpiler: new HarmonyMethod(typeof(OutsideNavMeshAsync), nameof(Transpiler)));
            if (replaced == 0) LethalFlowPlugin.Log.LogWarning("NavMesh: Kein BuildNavMesh-Aufruf in SpawnOutsideHazards gefunden – Spielversion geändert? Modul wirkungslos.");
            else LethalFlowPlugin.Log.LogInfo($"NavMesh: {replaced} synchrone(r) BuildNavMesh-Aufruf(e) auf asynchron umgestellt.");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var ins in instructions)
            {
                if ((ins.opcode == OpCodes.Callvirt || ins.opcode == OpCodes.Call) && ins.operand is MethodInfo m && m == BuildNavMesh)
                {
                    replaced++;
                    // Stack: [NavMeshSurface] → statische Ersatzmethode mit gleicher Signatur
                    // Instruktion in-place umschreiben, damit Sprungmarken/Blöcke erhalten bleiben
                    ins.opcode = OpCodes.Call;
                    ins.operand = Replacement;
                }
                yield return ins;
            }
        }

        // --- 0.2: begrenzte Hintergrund-Threads ---
        // Messung #2/#3: Obwohl der Hauptthread nur 3 ms brauchte, kam ~1 s später ein Ruckler von 0,85–1,17 s,
        // fast genau so lang wie der ganze Hintergrund-Bau (967/1037 ms). Erklärung: Der Bau belegt ALLE
        // Job-Worker. Der Hauptthread wartet beim Rendern auf seine eigenen Jobs (Culling usw.), die hinter den
        // NavMesh-Kacheln in der Warteschlange stehen. Unity 2022 kennt dafür NavMeshBuildSettings.maxJobWorkers:
        // Wir lassen den Bau nur auf wenigen Workern laufen, der Rest bleibt fürs Rendern frei.
        // Dafür bauen wir das UpdateNavMesh() von NavMeshSurface 1:1 nach (gleiche Quellen, gleiche Grenzen),
        // nur mit begrenzten Workern. PathfindingLib-Sperre halten wir selbst, genau wie PathfindingLib es tut.
        private static readonly MethodInfo CollectSources = AccessTools.Method(typeof(NavMeshSurface), "CollectSources");
        private static readonly MethodInfo CalcBounds = AccessTools.Method(typeof(NavMeshSurface), "CalculateWorldBounds");
        private static System.Action lockBegin, lockEnd;
        private static int workers;

        internal static void InitWorkers()
        {
            workers = LethalFlowPlugin.Cfg.Bind("NavMesh", "Hintergrund-Threads", 2,
                "Wie viele Job-Worker das Außen-NavMesh höchstens benutzen darf. Weniger = kein Ruckler, dafür dauert der Bau im Hintergrund etwas länger (das alte NavMesh gilt solange weiter). 0 = alle (Verhalten von 0.1).").Value;
            var lockType = AccessTools.TypeByName("PathfindingLib.API.NavMeshLock");
            if (lockType != null)
            {
                var b = AccessTools.Method(lockType, "BeginWrite");
                var e = AccessTools.Method(lockType, "EndWrite");
                if (b != null && e != null)
                {
                    lockBegin = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), b);
                    lockEnd = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), e);
                }
            }
            if (CollectSources == null || CalcBounds == null) workers = 0; // andere Navigation-Version → 0.1-Weg
        }

        public static void RebuildAsync(NavMeshSurface surface)
        {
            if (surface == null) return;
            if (surface.navMeshData == null)
            {
                // Ohne vorhandene Daten gibt es nichts zu aktualisieren → Vanilla-Verhalten
                surface.BuildNavMesh();
                return;
            }
            var sw = Stopwatch.StartNew();
            AsyncOperation op = null;
            bool ownLock = false;
            try
            {
                if (workers > 0)
                {
                    var sources = (List<NavMeshBuildSource>)CollectSources.Invoke(surface, null);
                    var bounds = new Bounds(surface.center, Abs(surface.size));
                    if (surface.collectObjects != CollectObjects.Volume)
                        bounds = (Bounds)CalcBounds.Invoke(surface, new object[] { sources });
                    var settings = surface.GetBuildSettings();
                    settings.maxJobWorkers = (uint)workers;
                    if (lockBegin != null) { lockBegin(); ownLock = true; }
                    op = NavMeshBuilder.UpdateNavMeshDataAsync(surface.navMeshData, settings, sources, bounds);
                }
                else
                {
                    op = surface.UpdateNavMesh(surface.navMeshData); // PathfindingLib sperrt hier selbst
                }
            }
            catch (System.Exception e)
            {
                if (ownLock) { lockEnd(); ownLock = false; }
                LethalFlowPlugin.Log.LogWarning("NavMesh: Asynchrones Update fehlgeschlagen, baue synchron: " + e.Message);
                surface.BuildNavMesh();
                return;
            }
            long mainThreadMs = sw.ElapsedMilliseconds;
            if (op == null)
            {
                if (ownLock) lockEnd();
                surface.BuildNavMesh();
                return;
            }
            bool release = ownLock;
            op.completed += _ =>
            {
                if (release) lockEnd();
                LethalFlowPlugin.Log.LogInfo($"NavMesh: Außen-NavMesh im Hintergrund fertig ({mainThreadMs} ms Hauptthread, {sw.ElapsedMilliseconds} ms gesamt, Worker: {(workers > 0 ? workers.ToString() : "alle")}).");
            };
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}

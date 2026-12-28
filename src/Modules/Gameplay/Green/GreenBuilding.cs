// LethalFlow – Zweites Gebäude (1.7.0, Stufe 4 / grüne Pyramide).
// Antworten: analyse/schrott-stufe4-antworten.md (G1–G8). Liegt eine grüne Pyramide auf dem Mond, erzeugt nach dem
// Landen jeder PC ein zweites Innengebäude: gleicher Typ wie der Mond, eigener Seed, 1000 m neben dem ersten auf
// gleicher Höhe (viele Vanilla-Abfragen erkennen "drinnen" an der Höhe). Der Host spawnt danach Türen, Bonus-Schrott
// und 1–2 Monster. Erst wenn SetExitIDs gelaufen ist, damit Vanillas "suche alles auf der Karte" nur das erste
// Gebäude findet (Schrott, Fallen, Türcodes, Lüftungen).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DunGen;
using DunGen.Collision;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Modules.Gameplay.Scrap;
using LethalFlow.Net;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Green
{
    internal static class GreenBuilding
    {
        internal const string MsgGen = "green.gen", MsgDone = "green.done", MsgReady = "green.ready";
        internal const int MainId = 700;          // Eingangs-Nummern des zweiten Gebäudes, damit Vanilla sie nie verwechselt
        private const float Offset = 1000f, HalfWidth = 480f;
        private const float WaitClients = 60f;

        private static GameObject root;
        private static int run;                   // steigt bei jedem Aufräumen, alte Abläufe brechen dann ab
        private static bool started, vanillaDone;
        private static readonly HashSet<ulong> doneClients = new HashSet<ulong>();
        private static readonly HashSet<GrabbableObject> bonus = new HashSet<GrabbableObject>();
        internal static GameObject[] Nodes = new GameObject[0];
        internal static MineshaftElevatorController Elevator;

        /// <summary>Läge ein Fußabdruck an dieser Stelle ganz oder teilweise im Schacht eines Minen-Aufzugs (erstes oder zweites Gebäude)?</summary>
        internal static bool PrintInLift(Vector3 pos)
        {
            var rm = RoundManager.Instance;
            return Holds(rm != null ? rm.currentMineshaftElevator : null, pos) || Holds(Elevator, pos);
        }
        private static bool Holds(MineshaftElevatorController lift, Vector3 pos)
        {
            if (lift == null || lift.elevatorBounds == null) return false;
            // elevatorBounds umfasst den ganzen Schacht und fährt nicht mit. Der Kabinenboden ragt bis 0,26 m darüber hinaus
            // (gemessen), dazu ein halber Abdruck von 0,33 m: 0,6 m Rand je Seite.
            var b = lift.elevatorBounds.bounds;
            b.Expand(new Vector3(1.2f, 0f, 1.2f));
            return b.Contains(pos);
        }

        /// <summary>Gebäude steht und ist gefüllt, man darf hinein.</summary>
        internal static bool Ready { get; private set; }
        internal static bool Active => root != null;
        internal static bool Started => started;
        internal static bool IsBonus(GrabbableObject g) => g != null && bonus.Contains(g);
        internal static IEnumerable<GrabbableObject> Bonus => bonus;

        internal static bool In(Vector3 p)
        {
            if (root == null) return false;
            var c = root.transform.position;
            return p.y < -80f && Mathf.Abs(p.x - c.x) < HalfWidth && Mathf.Abs(p.z - c.z) < 900f;
        }

        /// <summary>Innen-Wegpunkte des Gebäudes, in dem p liegt.</summary>
        internal static GameObject[] NodesFor(Vector3 p) =>
            In(p) && Nodes.Length > 0 ? Nodes : RoundManager.Instance != null ? RoundManager.Instance.insideAINodes : null;

        /// <summary>Innerer Haupteingang des zweiten Gebäudes.</summary>
        internal static EntranceTeleport MainInside() =>
            Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(e => e.entranceId == MainId);

        internal static EntranceTeleport OutsideMain() =>
            Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(e => e.isEntranceToBuilding && e.entranceId == 0);

        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(RoundManager), nameof(RoundManager.SetExitIDs)), postfix: new HarmonyMethod(typeof(GreenBuilding), nameof(VanillaDone)));
            h.Patch(AccessTools.Method(typeof(RoundManager), nameof(RoundManager.GenerateNewLevelClientRpc)), prefix: new HarmonyMethod(typeof(GreenBuilding), nameof(NewLevel)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "EndOfGame"), prefix: new HarmonyMethod(typeof(GreenBuilding), nameof(Clear)));
            Messages.On(MsgGen, r => { r.ReadValueSafe(out int seed); Begin(seed); });
            Messages.OnHost(MsgDone, (sender, r) => { r.ReadValueSafe(out bool ok); if (!ok) LethalFlowPlugin.Log.LogWarning($"Zweites Gebäude: Client {sender} konnte es nicht erzeugen."); doneClients.Add(sender); });
            Messages.On(MsgReady, r =>
            {
                r.ReadValueSafe(out int n);
                var l = new List<KeyValuePair<ulong, int>>();
                for (int i = 0; i < n; i++) { r.ReadValueSafe(out ulong id); r.ReadValueSafe(out int v); l.Add(new KeyValuePair<ulong, int>(id, v)); }
                FlowRunner.I.StartCoroutine(ClientReady(l, run));
            });
            Messages.OnReset += Clear;
        }

        private static void NewLevel()
        {
            // Läuft beim Host zweimal (Senden und Ausführen), beide Male vor dem Erzeugen
            if (started || vanillaDone || root != null) Clear();
        }

        internal static void Clear()
        {
            run++;
            // Nur vergessen, nicht zerstören: die Räume verschwinden mit der Mond-Szene, bis dahin stehen noch Monster darin
            if (root != null) LethalFlowPlugin.Log.LogInfo("Zweites Gebäude: Tag vorbei.");
            root = null; started = false; vanillaDone = false; Ready = false; Elevator = null;
            Nodes = new GameObject[0];
            doneClients.Clear(); bonus.Clear(); lamps.Clear(); startTile = null; ownStart = null;
            GreenJump.Clear();
        }

        private static void VanillaDone()
        {
            vanillaDone = true;
            if (!HostSync.IsHost) return;
            if (Object.FindObjectsOfType<GrabbableObject>().Any(IsGreen)) HostStart("grüne Pyramide auf dem Mond");
            else LethalFlowPlugin.Log.LogInfo("Zweites Gebäude: heute keins, keine grüne Pyramide auf dem Mond.");
        }

        internal static bool IsGreen(GrabbableObject g) { var d = g != null ? OwnScrap.Def(g) : null; return d != null && d.Effect == Effect.GreenPyramid; }

        // ---------- Host: anstoßen ----------
        /// <summary>Host: Gebäude erzeugen lassen (höchstens eins pro Tag). false = hier nicht möglich.</summary>
        internal static bool HostStart(string why)
        {
            if (started) return true;
            var rm = RoundManager.Instance;
            var sor = StartOfRound.Instance;
            // Nicht nach inShipPhase fragen: Vanilla schaltet das erst nach SetExitIDs um (Test 1.7.0). vanillaDone gilt nur auf dem Mond.
            string no = !HostSync.IsHost ? "nicht Host" : rm == null || sor == null ? "keine Runde" : !vanillaDone ? "erstes Gebäude noch nicht fertig"
                : !rm.currentLevel.spawnEnemiesAndScrap ? "Mond ohne Gebäude" : rm.dungeonGenerator == null || rm.dungeonGenerator.Generator.CurrentDungeon == null ? "erstes Gebäude nicht gefunden" : null;
            if (no != null) { LethalFlowPlugin.Log.LogWarning($"Zweites Gebäude: nicht erzeugt ({why}): {no}."); return false; }
            int seed = new System.Random(sor.randomMapSeed + 7177).Next(1, int.MaxValue);
            LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: wird erzeugt ({why}), Seed {seed}.");
            Messages.SendToClients(MsgGen, 8, w => w.WriteValueSafe(seed));
            Begin(seed);
            FlowRunner.I.StartCoroutine(HostFill(seed, run));
            return true;
        }

        private static void Begin(int seed)
        {
            if (started) return;
            started = true;
            FlowRunner.I.StartCoroutine(Build(seed, run));
        }

        // ---------- Alle PCs: Gebäude erzeugen ----------
        private static IEnumerator Build(int seed, int my)
        {
            float t0 = Time.realtimeSinceStartup;
            // Clients: erst muss das erste Gebäude auch hier fertig sein
            while (my == run && !vanillaDone && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            if (my != run) yield break;
            yield return new WaitForSeconds(0.5f);
            if (my != run) yield break;

            DungeonGenerator gen = null;
            try { gen = Prepare(seed); gen.Generate(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Erzeugen gescheitert: " + e); }
            float t1 = Time.realtimeSinceStartup;
            while (my == run && gen != null && gen.Status != GenerationStatus.Complete && gen.Status != GenerationStatus.Failed && Time.realtimeSinceStartup - t1 < 45f) yield return null;
            if (my != run) yield break;
            bool ok = gen != null && gen.Status == GenerationStatus.Complete && gen.CurrentDungeon != null;
            if (ok)
            {
                yield return null;
                try { Prepared(gen); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Nacharbeit: " + e); ok = false; }
                if (ok) yield return Bake(my);
                if (my != run) yield break;
                try { Finish(gen.CurrentDungeon); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Abschluss: " + e); }
                LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: steht nach {Time.realtimeSinceStartup - t1:0.0} s, {gen.CurrentDungeon.AllTiles.Count} Räume, {Nodes.Length} Wegpunkte, Prüfzahl {Check(gen.CurrentDungeon)}.");
            }
            else LethalFlowPlugin.Log.LogError($"Zweites Gebäude: nicht fertig geworden (Status {(gen != null ? gen.Status.ToString() : "-")}).");

            if (HostSync.IsHost) doneClients.Add(NetworkManager.ServerClientId);
            else Messages.SendToHost(MsgDone, 4, w => w.WriteValueSafe(ok));
        }

        /// <summary>Vergleichszahl fürs Log: auf allen PCs gleich, wenn dasselbe Gebäude entstanden ist.</summary>
        private static int Check(Dungeon d)
        {
            int c = 17;
            foreach (var t in d.AllTiles) { var p = t.transform.localPosition; c = unchecked(c * 31 + Mathf.RoundToInt(p.x) * 7 + Mathf.RoundToInt(p.y) * 13 + Mathf.RoundToInt(p.z) * 19); }
            return c;
        }

        private static DungeonGenerator Prepare(int seed)
        {
            var rm = RoundManager.Instance;
            var o = rm.dungeonGenerator.Generator;
            var first = o.CurrentDungeon.transform;
            root = new GameObject("LethalFlow_ZweitesGebaeude");
            SceneManager.MoveGameObjectToScene(root, first.gameObject.scene);   // verschwindet mit dem Mond
            root.layer = first.gameObject.layer;
            root.transform.SetPositionAndRotation(first.position + Vector3.right * Offset, first.rotation);
            root.transform.localScale = first.lossyScale;
            var cs = o.CollisionSettings ?? new DungeonCollisionSettings();
            return new DungeonGenerator(root)
            {
                DungeonFlow = o.DungeonFlow,
                Seed = seed,
                ShouldRandomizeSeed = false,
                MaxAttemptCount = o.MaxAttemptCount,
                UseMaximumPairingAttempts = o.UseMaximumPairingAttempts,
                MaxPairingAttempts = o.MaxPairingAttempts,
                UpDirection = o.UpDirection,
                OverrideRepeatMode = o.OverrideRepeatMode,
                RepeatMode = o.RepeatMode,
                OverrideAllowTileRotation = o.OverrideAllowTileRotation,
                AllowTileRotation = o.AllowTileRotation,
                LengthMultiplier = o.LengthMultiplier,
                TriggerPlacement = o.TriggerPlacement,
                TileTriggerLayer = o.TileTriggerLayer,
                RestrictDungeonToBounds = o.RestrictDungeonToBounds,
                TilePlacementBounds = o.TilePlacementBounds,
                CollisionSettings = new DungeonCollisionSettings
                {
                    DisallowOverhangs = cs.DisallowOverhangs, OverlapThreshold = cs.OverlapThreshold, Padding = cs.Padding,
                    AvoidCollisionsWithOtherDungeons = false
                },
                AllowTilePooling = false,
                GenerateAsynchronously = true,
                MaxAsyncFrameMilliseconds = 3f,
                PauseBetweenRooms = 0f
            };
        }

        private static void Prepared(DungeonGenerator gen)
        {
            var rm = RoundManager.Instance;
            // Wegpunkte aus Vanillas Suche nehmen, sonst laufen Monster und Teleporter ins falsche Gebäude
            var nodes = new List<GameObject>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.CompareTag("AINode")) { nodes.Add(t.gameObject); t.gameObject.tag = "Untagged"; }
                else if (t.CompareTag("CaveNode")) t.gameObject.tag = "Untagged";
            }
            Nodes = nodes.Where(n => n.activeInHierarchy).ToArray();
            foreach (var m in root.GetComponentsInChildren<RandomMapObject>(true)) Object.Destroy(m.gameObject);
            if (rm.currentDungeonType == 4) CaveLights(gen.CurrentDungeon);
        }

        // wie RoundManager.SpawnCaveDoorLights, aber nur für die eigenen Räume
        private static void CaveLights(Dungeon d)
        {
            var rm = RoundManager.Instance;
            foreach (var tile in d.AllTiles)
            {
                if (!tile.Tags.HasTag(rm.MineshaftTunnelTag)) continue;
                foreach (var dw in tile.UsedDoorways)
                {
                    if (dw.ConnectedDoorway == null || !dw.ConnectedDoorway.Tags.HasTag(rm.CaveDoorwayTag)) continue;
                    Object.Instantiate(rm.caveEntranceProp, dw.transform, false);
                    foreach (var t in tile.gameObject.GetComponentsInChildren<Transform>(false))
                        if (t.CompareTag("PoweredLight")) Object.Destroy(t.gameObject);
                }
            }
        }

        // Laufflächen im Hintergrund backen (Vanilla macht es am Stück, da steht aber der Ladebildschirm davor)
        private static IEnumerator Bake(int my)
        {
            var rm = RoundManager.Instance;
            var mine = new List<NavMeshSurface>();
            int n = NavMesh.GetSettingsCount();
            for (int i = 0; i < n; i++)
            {
                NavMeshSurface s = null; NavMeshData data = null; AsyncOperation op = null;
                try
                {
                    var set = NavMesh.GetSettingsByIndex(i);
                    s = root.AddComponent<NavMeshSurface>();
                    s.agentTypeID = set.agentTypeID;
                    s.collectObjects = CollectObjects.Children;
                    s.layerMask = rm.dungeonLayermask;
                    mine.Add(s);
                    data = NavMeshBuilder.BuildNavMeshData(s.GetBuildSettings(), new List<NavMeshBuildSource>(), new Bounds(), root.transform.position, root.transform.rotation);
                    op = s.UpdateNavMesh(data);
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Laufflächen: " + e.Message); }
                if (op != null) while (my == run && !op.isDone) yield return null;
                if (my != run || root == null) yield break;
                if (op != null) { s.RemoveData(); s.navMeshData = data; s.AddData(); }
                yield return null;
            }
            foreach (var s in root.GetComponentsInChildren<NavMeshSurface>())
                if (!mine.Contains(s)) s.enabled = false;
        }

        private static void Finish(Dungeon d)
        {
            startTile = d.MainPathTiles.Count > 0 ? d.MainPathTiles[0] : null;
            shift = root.transform.position - RoundManager.Instance.dungeonGenerator.Generator.CurrentDungeon.transform.position;
            foreach (var c in Object.FindObjectsByType<AdjacentRoomCullingModified>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.AddDungeon(d);
            // Eigener Strom: die Lampen stehen nicht in RoundManagers Liste, der Sicherungskasten im ersten Gebäude schaltet sie also nicht
            bool indirect = IngamePlayerSettings.Instance.settings.advancedLightMode;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.CompareTag("PoweredLight")) continue;
                var a = t.GetComponentInChildren<Animator>(true);
                if (a == null) continue;
                lamps.Add(a);
                foreach (var l in t.GetComponentsInChildren<Light>(true)) if (l.CompareTag("IndirectLightSource")) l.enabled = indirect;
                a.SetFloat("flickerSpeed", UnityEngine.Random.Range(0.6f, 1.4f));
            }
            PowerOn();
        }

        private static readonly List<Animator> lamps = new List<Animator>();
        /// <summary>Alle Lampen des zweiten Gebäudes an. Wird beim Ankommen wiederholt, abgeschaltete Animatoren vergessen es.</summary>
        internal static void PowerOn() { foreach (var a in lamps) if (a != null && a.isActiveAndEnabled) a.SetBool("on", true); }
        internal static void Flicker() { foreach (var a in lamps) if (a != null && a.isActiveAndEnabled) a.SetTrigger("Flicker"); }

        // ---------- Startraum der Mine ----------
        private static Vector3 shift;
        private static Tile startTile;
        private static Collider ownStart;
        private static float ownStartAt;
        /// <summary>Der obere Raum der Mine liegt außerhalb der Raumgrenzen. Vanilla kennt dafür nur EINEN Sonderbereich, den des ersten Gebäudes.
        /// Beide Startraum-Teile stehen in ihrem Gebäude an derselben Stelle, der Bereich gilt also um den Abstand verschoben.</summary>
        internal static Tile StartTileAt(Vector3 p)
        {
            if (startTile == null || !In(p)) return null;
            var b = RoundManager.Instance.startRoomSpecialBounds;
            if (b != null && !In(b.transform.position)) return b.bounds.Contains(p - shift) ? startTile : null;
            if (ownStart == null && Time.time > ownStartAt)
            {
                ownStartAt = Time.time + 5f;
                ownStart = GameObject.FindGameObjectsWithTag("SpecialStartRoomBounds").Where(o => In(o.transform.position)).Select(o => o.GetComponent<Collider>()).FirstOrDefault(c => c != null);
            }
            return ownStart != null && ownStart.bounds.Contains(p) ? startTile : null;
        }

        // ---------- Host: Türen, Bonus-Schrott, Monster ----------
        private static IEnumerator HostFill(int seed, int my)
        {
            float t0 = Time.realtimeSinceStartup;
            while (my == run && Time.realtimeSinceStartup - t0 < WaitClients + 60f)
            {
                var nm = NetworkManager.Singleton;
                if (nm == null) yield break;
                bool host = doneClients.Contains(NetworkManager.ServerClientId);
                if (host && (nm.ConnectedClientsIds.All(doneClients.Contains) || Time.realtimeSinceStartup - t0 > WaitClients)) break;
                yield return null;
            }
            if (my != run || root == null || Nodes.Length == 0) yield break;
            try { SpawnProps(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Türen: " + e); }
            yield return new WaitForSeconds(1f);
            if (my != run || root == null) yield break;
            MarkEntrances();
            var rnd = new System.Random(seed + 1);
            var scrap = new List<KeyValuePair<ulong, int>>();
            try { SpawnBonus(rnd, scrap); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Schrott: " + e); }
            yield return null;
            try { SpawnMonsters(rnd); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: Monster: " + e); }
            yield return new WaitForSeconds(1f);
            if (my != run) yield break;
            SetDoors(seed);
            Ready = true;
            Messages.SendToClients(MsgReady, 8 + 12 * scrap.Count, w =>
            {
                int n = scrap.Count; w.WriteValueSafe(n);
                foreach (var kv in scrap) { ulong id = kv.Key; int v = kv.Value; w.WriteValueSafe(id); w.WriteValueSafe(v); }
            });
            LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: bereit, {scrap.Count} Bonus-Teile für zusammen {scrap.Sum(s => s.Value)}.");
        }

        private static void SpawnProps()
        {
            var rm = RoundManager.Instance;
            int n = 0;
            foreach (var s in root.GetComponentsInChildren<SpawnSyncedObject>())
            {
                if (s.spawnPrefab == null) continue;
                // Kein zweiter Reaktorkern und kein zweiter Sicherungskasten: beide schalten immer den Strom des ersten Gebäudes
                if (s.spawnPrefab.GetComponentInChildren<LungProp>(true) != null || s.spawnPrefab.GetComponentInChildren<BreakerBox>(true) != null) continue;
                try
                {
                    var go = Object.Instantiate(s.spawnPrefab, s.transform.position, s.transform.rotation, rm.mapPropsContainer.transform);
                    go.GetComponent<NetworkObject>().Spawn(true);
                    rm.spawnedSyncedObjects.Add(go);
                    n++;
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"Zweites Gebäude: {s.spawnPrefab.name}: {e.Message}"); }
            }
            LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: {n} Türen und Einbauten.");
        }

        /// <summary>Eingänge des zweiten Gebäudes bekommen eigene Nummern (Haupteingang 700, Notausgänge 701+).</summary>
        internal static void MarkEntrances()
        {
            foreach (var e in Object.FindObjectsOfType<EntranceTeleport>()) Mark(e);
        }
        internal static void Mark(EntranceTeleport e)
        {
            if (e.isEntranceToBuilding || e.entranceId >= MainId || !In(e.transform.position)) return;
            e.entranceId = e.entranceId == 0 ? MainId : MainId + Mathf.Max(1, e.entranceId);
            e.exitScript = null; e.gotExitPoint = false; e.thisEntranceAnimator = null;
        }

        private static void SpawnBonus(System.Random rnd, List<KeyValuePair<ulong, int>> list)
        {
            var rm = RoundManager.Instance;
            var level = rm.currentLevel;
            int count = Mathf.Max(3, Mathf.RoundToInt(rnd.Next(level.minScrap, Mathf.Max(level.minScrap + 1, level.maxScrap)) * rm.scrapAmountMultiplier * 0.5f));
            var pool = level.spawnableScrap.Where(s => s != null && s.rarity > 0 && s.spawnableItem != null && s.spawnableItem.spawnPrefab != null && !IsGreenItem(s.spawnableItem)).ToList();
            var free = root.GetComponentsInChildren<RandomScrapSpawn>().ToList();
            if (pool.Count == 0 || free.Count == 0) return;
            int total = pool.Sum(s => s.rarity);
            for (int i = 0; i < count && free.Count > 0; i++)
            {
                int r = rnd.Next(total); var pick = pool[pool.Count - 1].spawnableItem;
                foreach (var s in pool) { if (r < s.rarity) { pick = s.spawnableItem; break; } r -= s.rarity; }
                var fit = free.Where(f => pick.spawnPositionTypes == null || pick.spawnPositionTypes.Count == 0 || pick.spawnPositionTypes.Contains(f.spawnableItems)).ToList();
                if (fit.Count == 0) continue;
                var spot = fit[rnd.Next(fit.Count)];
                free.Remove(spot);
                Vector3 pos = spot.spawnedItemsCopyPosition
                    ? (spot.spawnWithParent != null ? spot.spawnWithParent.position : spot.transform.position)
                    : rm.GetRandomNavMeshPositionInBoxPredictable(spot.transform.position, spot.itemSpawnRange, rm.navHit, rnd, -8193) + Vector3.up * pick.verticalOffset;
                var go = Object.Instantiate(pick.spawnPrefab, pos, Quaternion.identity, null);
                var g = go.GetComponent<GrabbableObject>();
                g.transform.rotation = Quaternion.Euler(g.itemProperties.restingRotation);
                g.fallTime = 0f;
                g.isInFactory = true;
                int value = Mathf.Max(0, (int)(rnd.Next(pick.minValue, Mathf.Max(pick.minValue + 1, pick.maxValue)) * rm.scrapValueMultiplier));
                var no = go.GetComponent<NetworkObject>();
                no.Spawn();
                Value(g, value);
                list.Add(new KeyValuePair<ulong, int>(no.NetworkObjectId, value));
            }
        }

        private static bool IsGreenItem(Item i) => OwnScrap.ById.TryGetValue("pyramide_gruen", out var g) && g == i;

        /// <summary>Wert und Aussehen setzen (auf allen PCs gleich) und als Bonus merken: zählt nicht im Schiffs-Scan.</summary>
        private static void Value(GrabbableObject g, int value)
        {
            g.isInFactory = true;
            g.SetScrapValue(value);
            bonus.Add(g);
            var p = g.itemProperties;
            try
            {
                var rnd = new System.Random((int)(g.NetworkObjectId % 100000) + value);
                if (p.meshVariants != null && p.meshVariants.Length > 0) g.GetComponent<MeshFilter>().mesh = p.meshVariants[rnd.Next(p.meshVariants.Length)];
                if (p.materialVariants != null && p.materialVariants.Length > 0) g.GetComponent<MeshRenderer>().sharedMaterial = p.materialVariants[rnd.Next(p.materialVariants.Length)];
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Zweites Gebäude: Aussehen: " + e.Message); }
        }

        private static void SpawnMonsters(System.Random rnd)
        {
            var rm = RoundManager.Instance;
            // Ohne die, die das erste Gebäude, Lüftungen oder einen bestimmten Spieler brauchen
            var pool = rm.currentLevel.Enemies.Where(e => e != null && e.rarity > 0 && e.enemyType != null && e.enemyType.enemyPrefab != null && !e.enemyType.spawningDisabled && !e.enemyType.isOutsideEnemy)
                .Where(e =>
                {
                    var ai = e.enemyType.enemyPrefab.GetComponentInChildren<EnemyAI>(true);
                    return ai != null && !(ai is DressGirlAI) && !(ai is MaskedPlayerEnemy) && !(ai is CaveDwellerAI) && !(ai is ClaySurgeonAI);
                }).ToList();
            var main = MainInside();
            var from = main != null ? main.transform.position : root.transform.position;
            var spots = Nodes.Where(n => n != null && (n.transform.position - from).sqrMagnitude > 25f * 25f).ToList();
            if (spots.Count == 0) spots = Nodes.Where(n => n != null).ToList();
            if (pool.Count == 0 || spots.Count == 0) return;
            int want = rnd.Next(1, 3), total = pool.Sum(e => e.rarity);
            for (int i = 0; i < want; i++)
            {
                int r = rnd.Next(total); var type = pool[pool.Count - 1].enemyType;
                foreach (var e in pool) { if (r < e.rarity) { type = e.enemyType; break; } r -= e.rarity; }
                var pos = rm.GetNavMeshPosition(spots[rnd.Next(spots.Count)].transform.position, default(NavMeshHit), 5f);
                var nor = rm.SpawnEnemyGameObject(pos, rnd.Next(360), 0, type);
                if (!nor.TryGet(out var no)) continue;
                var ai = no.GetComponentInChildren<EnemyAI>();
                // zählt nicht zur Monster-Stärke des Mondes, also beim Tod auch nichts abziehen
                if (ai != null) ai.removedPowerLevel = true;
                LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: Monster {type.enemyName} bei {pos}.");
            }
        }

        // Codes und Anfangsstellung der großen Türen, wie RoundManager.SetBigDoorCodes
        private static void SetDoors(int seed)
        {
            var rm = RoundManager.Instance;
            var rnd = new System.Random(seed + 2);
            int open = 0;
            foreach (var t in Object.FindObjectsOfType<TerminalAccessibleObject>().Where(t => In(t.transform.position))
                         .OrderBy(t => Mathf.RoundToInt(t.transform.position.x * 10f)).ThenBy(t => Mathf.RoundToInt(t.transform.position.z * 10f)).ThenBy(t => Mathf.RoundToInt(t.transform.position.y * 10f)))
            {
                try
                {
                    t.InitializeValues();
                    t.SetCodeTo(rnd.Next(rm.possibleCodesForBigDoors.Length));
                    if (t.isBigDoor && (open < 3 || rnd.NextDouble() < 0.22)) { open++; t.SetDoorOpen(true); }
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Zweites Gebäude: Türcode: " + e.Message); }
            }
        }

        private static IEnumerator ClientReady(List<KeyValuePair<ulong, int>> items, int my)
        {
            // Die Nachricht kann schneller sein als die Teile selbst
            var left = new List<KeyValuePair<ulong, int>>(items);
            for (float t = 0f; t < 10f && left.Count > 0; t += 0.25f)
            {
                if (my != run) yield break;
                var nm = NetworkManager.Singleton;
                if (nm == null) yield break;
                for (int i = left.Count - 1; i >= 0; i--)
                    if (nm.SpawnManager.SpawnedObjects.TryGetValue(left[i].Key, out var no) && no != null)
                    {
                        var g = no.GetComponent<GrabbableObject>();
                        if (g != null) Value(g, left[i].Value);
                        left.RemoveAt(i);
                    }
                if (left.Count > 0) yield return new WaitForSeconds(0.25f);
            }
            if (my != run) yield break;
            MarkEntrances();
            SetDoors(new System.Random(StartOfRound.Instance.randomMapSeed + 7177).Next(1, int.MaxValue));
            Ready = true;
            LethalFlowPlugin.Log.LogInfo($"Zweites Gebäude: bereit, {items.Count - left.Count} von {items.Count} Bonus-Teilen gefunden.");
        }
    }
}

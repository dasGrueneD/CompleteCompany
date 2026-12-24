// Winterlook am Schiff: Lichterkette, Weihnachtsbaum, Schneedecke, Glöckchen.
// Alles hängt am Schiff und fliegt mit. Koordinaten = gelandetes Schiff in der Spielwelt (wie in OrbitOutside), Wurzel verschoben um -Elevator.
using System;
using System.Collections.Generic;
using System.Linq;
using LethalFlow.Modules.Gameplay.Feel;
using LethalFlow.Modules.Gameplay.Scrap;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class ShipDeco
    {
        private static readonly Vector3 Elevator = new Vector3(1.27f, 0.28f, -7.50f);
        private const int RailLayer = 28;
        private const int RoomMask = 1 << 8;

        private static Transform ship, root;
        private static GameObject chain, tree, snow, treeLight;
        private static int treePlace;

        internal static void Refresh(StartOfRound sor, bool run)
        {
            if (!run || sor.elevatorTransform == null || WinterAssets.Template == null)
            {
                if (root != null) Object.Destroy(root.gameObject);
                root = null; ship = null; chain = tree = snow = null; treePlace = 0;
                return;
            }
            if (root == null || ship != sor.elevatorTransform)
            {
                if (root != null) Object.Destroy(root.gameObject);
                ship = sor.elevatorTransform;
                root = new GameObject("LFWinterSchiff").transform;
                root.SetParent(ship, false);
                root.localPosition = -Elevator;
                chain = tree = snow = null; treePlace = 0;
            }

            if (WinterLook.lights.Value && chain == null) chain = BuildChain(WinterLook.ChainId);
            if (chain != null && chain.activeSelf != WinterLook.lights.Value) chain.SetActive(WinterLook.lights.Value);

            bool still = sor.inShipPhase || sor.shipHasLanded;   // beim Messen darf sich das Schiff nicht bewegen
            if (WinterLook.shipSnow.Value && snow == null && still) snow = BuildSnow(sor);
            if (snow != null && snow.activeSelf != WinterLook.shipSnow.Value) snow.SetActive(WinterLook.shipSnow.Value);

            int place = WinterLook.TreePlace;
            if (place != treePlace && still) PlaceTree(sor, place);
            // Ein Punktlicht kostet rund 0,4 ms je Bild. Am Tag sieht man es nicht, also nur im All und ab der Dämmerung
            bool dark = sor.inShipPhase || (TimeOfDay.Instance != null && TimeOfDay.Instance.normalizedTimeOfDay > 0.55f);
            if (treeLight != null && treeLight.activeSelf != dark) treeLight.SetActive(dark);
        }

        private static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject AddLight(Transform parent, Vector3 pos, Color c, float lumen, float range)
        {
            var go = Child("Licht", parent);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.SetIntensity(lumen, LightUnit.Lumen);
            hd.range = range;
            hd.EnableShadows(false);
            hd.affectsVolumetric = false;   // Nebel-Licht ist teuer und hier kaum zu sehen
            hd.fadeDistance = 25f;
            return go;
        }

        // ---------- Lichterkette ----------
        private const float RailTop = 1.71f;
        private static readonly Vector2[][] Rails =
        {
            new[] { new Vector2(-4.05f, -17.4f), new Vector2(-4f, -18.62f), new Vector2(-4.86f, -18.62f) },
            new[] { new Vector2(-5.8f, -18.62f), new Vector2(-8.94f, -18.62f), new Vector2(-8.94f, -9.26f), new Vector2(2.6f, -9.26f), new Vector2(4.9f, -8.12f), new Vector2(6.73f, -8.12f) },
            new[] { new Vector2(8.24f, -8.12f), new Vector2(11.7f, -8.12f), new Vector2(14.3f, -9.95f), new Vector2(14.3f, -18.3f), new Vector2(11.9f, -19.95f) },
        };

        private static GameObject BuildChain(string style)
        {
            // Ohne echte Lichter: Die Lampen leuchten selbst, Punktlichter kosten hier zu viel Bildzeit
            return LightChain.Build(root, "LFLichterkette", ChainStyle.Load(style), Rails.Select(r => r.Select(p => new Vector3(p.x, RailTop, p.y)).ToArray()));
        }

        // ---------- Weihnachtsbaum ----------
        // Reihenfolge wie WinterLook.TreePlaces (ohne "Aus"); y ist nur die Höhe, ab der nach unten gemessen wird
        private static readonly Vector3[] Spots = { new Vector3(-8.1f, 1.2f, -17.7f), new Vector3(-8.1f, 1.2f, -10.2f), new Vector3(12.4f, 1.2f, -19.1f), new Vector3(9.3f, 12f, -14.1f) };

        private static void PlaceTree(StartOfRound sor, int place)
        {
            treePlace = place;
            if (tree != null) tree.SetActive(place > 0);
            if (place <= 0) return;
            if (tree == null) tree = BuildTree(sor);
            if (tree == null) return;
            var spot = Spots[place - 1];
            if (FloorAt(spot, ~(1 << RailLayer), out var hit)) spot.y = root.InverseTransformPoint(hit.point).y;
            else
            {
                spot.y = place == 4 ? 5.6f : 0.25f;
                LethalFlowPlugin.Log.LogWarning($"Winterlook: kein Boden unter Baumplatz {place} gefunden, nehme feste Höhe.");
            }
            tree.transform.localPosition = spot;
        }

        /// <summary>Oberste Schiffsfläche unter einem Punkt (Schiffskoordinaten).</summary>
        private static bool FloorAt(Vector3 from, int mask, out RaycastHit best)
        {
            best = default;
            float d = float.MaxValue;
            int n = Physics.RaycastNonAlloc(root.TransformPoint(from), Vector3.down, hits, 14f, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].distance < d && hits[i].collider.transform.IsChildOf(ship) && hits[i].collider.GetComponentInParent<GrabbableObject>() == null
                    && hits[i].collider.GetComponentInParent<GameNetcodeStuff.PlayerControllerB>() == null) { d = hits[i].distance; best = hits[i]; }
            return d < float.MaxValue;
        }
        private static readonly RaycastHit[] hits = new RaycastHit[32];

        private static GameObject BuildTree(StartOfRound sor)
        {
            var model = ScrapModel.LoadFile(WinterAssets.File("baum/baum.obj"), WinterAssets.File("baum/farben.json"));
            if (model == null) return null;
            var mats = ScrapModel.Materials(WinterAssets.Template, model.MainStyles);
            for (int i = 0; i < mats.Length; i++)
                switch (model.MainStyles[i].Name)
                {
                    case "zweige": mats[i] = WinterAssets.Cutout(sor, WinterAssets.Png("baum/farn_schnee.png", FilterMode.Bilinear)) ?? mats[i]; break;
                    case "licht_warm": mats[i] = LightChain.Glow("warm", new Color(1f, 0.68f, 0.3f), 0.5f, 0); break;
                    case "blink_a": mats[i] = LightChain.Glow("warm_a", new Color(1f, 0.68f, 0.3f), 0.5f, 1); break;
                    case "blink_b": mats[i] = LightChain.Glow("warm_b", new Color(1f, 0.68f, 0.3f), 0.5f, 2); break;
                }
            var go = Child("LFWeihnachtsbaum", root);
            Leaves(model);
            go.AddComponent<MeshFilter>().sharedMesh = model.Main;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
            // Eigenes Kind auf der Geländer-Ebene: hält Spieler auf, verdeckt aber keine Monster-Sicht. Die Kamera zeigt diese Ebene nicht.
            var block = Child("Kollision", go.transform);
            block.layer = RailLayer;
            var col = block.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.95f, 0f); col.radius = 0.45f; col.height = 1.9f;
            // Über der Spitze: Die Zweige zeigen nach oben und außen, ein Licht im Baum ließe alles darüber schwarz
            treeLight = AddLight(go.transform, new Vector3(0f, 3.2f, 0f), new Color(1f, 0.93f, 0.82f), 220f, 5f);
            return go;
        }

        // Zweige sind flache Karten: Normalen nach außen und oben, dann ist der Baum rundum gleichmäßig beleuchtet statt halb schwarz
        private static void Leaves(LoadedModel model)
        {
            int sub = model.MainStyles.FindIndex(s => s.Name == "zweige");
            if (sub < 0) return;
            var v = model.Main.vertices; var n = model.Main.normals;
            foreach (int i in model.Main.GetTriangles(sub)) n[i] = (new Vector3(v[i].x, 0f, v[i].z).normalized * 0.8f + Vector3.up).normalized;
            model.Main.normals = n;
        }

        // ---------- Schnee auf dem Schiff ----------
        // Einmal von oben abtasten, was zum Schiff gehört und fast waagerecht ist, und eine dünne Decke darüberlegen.
        private const float Cell = 0.3f, X0 = -9.6f, Z0 = -21f;
        private const int NX = 84, NZ = 48;

        private static GameObject BuildSnow(StartOfRound sor)
        {
            var floor = new float[NX, NZ];
            for (int x = 0; x < NX; x++)
                for (int z = 0; z < NZ; z++)
                {
                    floor[x, z] = float.NaN;
                    var p = new Vector3(X0 + x * Cell, 12f, Z0 + z * Cell);
                    if (!FloorAt(p, RoomMask, out var hit) || hit.normal.y < 0.75f) continue;
                    if (sor.shipInnerRoomBounds != null && sor.shipInnerRoomBounds.bounds.Contains(hit.point)) continue;   // unter einem Dachfenster liegt kein Schnee
                    string name = hit.collider.name;
                    if (name.IndexOf("window", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    float y = root.InverseTransformPoint(hit.point).y;
                    bool roof = y > 2f;
                    if (!roof && Mathf.PerlinNoise(p.x * 0.55f + 40f, p.z * 0.55f + 40f) < 0.45f) continue;   // auf dem Laufsteg nur Flecken
                    floor[x, z] = y;
                }

            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var index = new int[NX, NZ];
            for (int x = 0; x < NX; x++)
                for (int z = 0; z < NZ; z++)
                {
                    float y = floor[x, z];
                    if (float.IsNaN(y)) continue;
                    bool edge = false;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++) edge |= !Joined(floor, x + dx, z + dz, y);
                    float px = X0 + x * Cell, pz = Z0 + z * Cell;
                    float thick = edge ? 0.004f : (y > 2f ? 0.03f : 0.012f) + (y > 2f ? 0.05f : 0.015f) * Mathf.PerlinNoise(px * 1.3f, pz * 1.3f);
                    index[x, z] = v.Count;
                    v.Add(new Vector3(px, y + thick, pz));
                    uv.Add(new Vector2(px, pz) * 0.5f);
                }
            for (int x = 0; x + 1 < NX; x++)
                for (int z = 0; z + 1 < NZ; z++)
                {
                    float y = floor[x, z];
                    if (float.IsNaN(y) || !Joined(floor, x + 1, z, y) || !Joined(floor, x, z + 1, y) || !Joined(floor, x + 1, z + 1, y)) continue;
                    int a = index[x, z], b = index[x, z + 1], c = index[x + 1, z + 1], d = index[x + 1, z];
                    tri.AddRange(new[] { a, b, c, a, c, d });
                }

            var go = Child("LFSchiffSchnee", root);
            LethalFlowPlugin.Log.LogInfo($"Winterlook: Schnee auf dem Schiff, {tri.Count / 6} Felder.");
            if (tri.Count == 0) return go;
            var mesh = new Mesh { name = "LFSchiffSchnee" };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterials = ScrapModel.Materials(WinterAssets.Template, new List<PartStyle> { new PartStyle { Color = Color.white, Tex = WinterAssets.Snow, Gloss = 0.15f, Key = "LFWinter_schnee" } });
            return go;
        }

        private static bool Joined(float[,] f, int x, int z, float y) =>
            x >= 0 && z >= 0 && x < NX && z < NZ && !float.IsNaN(f[x, z]) && Mathf.Abs(f[x, z] - y) < 0.2f;

        // ---------- Glöckchen ----------
        private static AudioClip bell;
        internal static void Ring(Transform at, float volume)
        {
            if (at == null) return;
            if (bell == null) { bell = Wav.Load(WinterAssets.File("gloeckchen.wav"), "LFGloeckchen"); if (bell == null) return; Object.DontDestroyOnLoad(bell); }
            var go = new GameObject("LFGloeckchen");
            go.transform.SetParent(at, false);
            go.transform.localPosition = new Vector3(0f, 3f, -6f);
            var a = go.AddComponent<AudioSource>();
            a.clip = bell; a.volume = volume; a.spatialBlend = 1f; a.dopplerLevel = 0f;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 8f; a.maxDistance = 70f;
            var other = StartOfRound.Instance.speakerAudioSource;
            if (other != null) a.outputAudioMixerGroup = other.outputAudioMixerGroup;
            a.Play();
            Object.Destroy(go, bell.length + 0.5f);
        }
    }
}

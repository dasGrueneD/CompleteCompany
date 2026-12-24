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
        private static GameObject chain, tree, snow;
        private static int treePlace;
        // Leuchtende Materialien: volle Farbe und Takt (0 = leuchtet immer, 1 und 2 blinken abwechselnd)
        private static readonly List<(Material mat, Color full, int phase)> bulbs = new List<(Material, Color, int)>();
        private static int blinkStep = -1;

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

            if (WinterLook.lights.Value && chain == null) chain = BuildChain();
            if (chain != null && chain.activeSelf != WinterLook.lights.Value) chain.SetActive(WinterLook.lights.Value);

            bool still = sor.inShipPhase || sor.shipHasLanded;   // beim Messen darf sich das Schiff nicht bewegen
            if (WinterLook.shipSnow.Value && snow == null && still) snow = BuildSnow(sor);
            if (snow != null && snow.activeSelf != WinterLook.shipSnow.Value) snow.SetActive(WinterLook.shipSnow.Value);

            int place = WinterLook.TreePlace;
            if (place != treePlace && still) PlaceTree(sor, place);
        }

        private static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        // ---------- Blinken ----------
        internal static void Blink()
        {
            int step = (int)(Time.unscaledTime / 0.9f) & 1;
            if (step == blinkStep) return;
            blinkStep = step;
            foreach (var (mat, full, phase) in bulbs)
                if (phase != 0 && mat != null) mat.SetColor("_EmissiveColor", phase - 1 == step ? full : full * 0.04f);
        }

        private static Material Bulb(string key, Color c, float strength, int phase)
        {
            var m = ScrapModel.Materials(WinterAssets.Template, new List<PartStyle>
                { new PartStyle { Color = c, Gloss = 0.4f, Glow = true, GlowStrength = strength, Key = "LFWinter_" + key } })[0];
            if (!bulbs.Any(b => b.mat == m)) bulbs.Add((m, m.GetColor("_EmissiveColor"), phase));
            blinkStep = -1;
            return m;
        }

        private static void AddLight(Transform parent, Vector3 pos, Color c, float lumen, float range)
        {
            var go = Child("Licht", parent);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.SetIntensity(lumen, LightUnit.Lumen);
            hd.range = range;
            hd.EnableShadows(false);
        }

        // ---------- Lichterkette ----------
        private const float RailTop = 1.74f, Spacing = 0.3f, Post = 1.5f, Sag = 0.13f, BulbSize = 0.045f;
        private static readonly Vector2[][] Rails =
        {
            new[] { new Vector2(-4.05f, -17.4f), new Vector2(-4f, -18.62f), new Vector2(-4.86f, -18.62f) },
            new[] { new Vector2(-5.8f, -18.62f), new Vector2(-8.94f, -18.62f), new Vector2(-8.94f, -9.26f), new Vector2(2.6f, -9.26f), new Vector2(4.9f, -8.12f), new Vector2(6.73f, -8.12f) },
            new[] { new Vector2(8.24f, -8.12f), new Vector2(11.7f, -8.12f), new Vector2(14.3f, -9.95f), new Vector2(14.3f, -18.3f), new Vector2(11.9f, -19.95f) },
        };

        private static GameObject BuildChain()
        {
            var v = new List<Vector3>();
            var tris = Enumerable.Range(0, 6).Select(_ => new List<int>()).ToArray();   // 5 Farben + Kabel
            int n = 0;
            foreach (var rail in Rails)
                for (int s = 0; s + 1 < rail.Length; s++)
                {
                    Vector3 a = new Vector3(rail[s].x, RailTop, rail[s].y), b = new Vector3(rail[s + 1].x, RailTop, rail[s + 1].y);
                    float len = Vector3.Distance(a, b);
                    int arcs = Mathf.Max(1, Mathf.RoundToInt(len / Post)), per = Mathf.Max(2, Mathf.RoundToInt(len / arcs / Spacing));
                    var last = a;
                    for (int i = 1; i <= arcs * per; i++)
                    {
                        float t = (float)i / (arcs * per), u = (float)(i % per) / per;
                        var p = Vector3.Lerp(a, b, t) + Vector3.down * (Sag * 4f * u * (1f - u));
                        Wire(v, tris[5], last, p);
                        AddBulb(v, tris[n++ % 5], p + Vector3.down * BulbSize);
                        last = p;
                    }
                }
            var mesh = new Mesh { name = "LFLichterkette" };
            mesh.SetVertices(v);
            mesh.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();

            var go = Child("LFLichterkette", root);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterials = new[]
            {
                Bulb("rot", new Color(1f, 0.08f, 0.05f), 0.6f, 0), Bulb("gruen", new Color(0.05f, 1f, 0.15f), 0.4f, 1), Bulb("blau", new Color(0.08f, 0.25f, 1f), 0.9f, 0),
                Bulb("gelb", new Color(1f, 0.6f, 0.08f), 0.5f, 2), Bulb("pink", new Color(1f, 0.12f, 0.6f), 0.6f, 0),
                ScrapModel.Materials(WinterAssets.Template, new List<PartStyle> { new PartStyle { Color = new Color(0.03f, 0.05f, 0.03f), Gloss = 0.2f, Key = "LFWinter_kabel" } })[0],
            };
            AddLight(go.transform, new Vector3(-8.6f, 1.6f, -14f), new Color(1f, 0.45f, 0.35f), 120f, 6f);
            AddLight(go.transform, new Vector3(-3f, 1.6f, -9.6f), new Color(1f, 0.75f, 0.35f), 120f, 6f);
            AddLight(go.transform, new Vector3(10f, 1.6f, -8.5f), new Color(0.5f, 0.7f, 1f), 120f, 6f);
            AddLight(go.transform, new Vector3(13.9f, 1.6f, -14.5f), new Color(1f, 0.45f, 0.7f), 120f, 6f);
            return go;
        }

        // Birnchen: gestreckter Doppelkegel mit 6 Seiten
        private static void AddBulb(List<Vector3> v, List<int> tri, Vector3 c)
        {
            Vector3 top = c + Vector3.up * BulbSize, bottom = c + Vector3.down * BulbSize * 1.4f;
            for (int i = 0; i < 6; i++)
            {
                float a0 = i * Mathf.PI / 3f, a1 = (i + 1) * Mathf.PI / 3f;
                var p0 = c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * BulbSize * 0.8f;
                var p1 = c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * BulbSize * 0.8f;
                Tri(v, tri, top, p1, p0);
                Tri(v, tri, bottom, p0, p1);
            }
        }

        // Kabel: dünnes dreieckiges Rohr
        private static void Wire(List<Vector3> v, List<int> tri, Vector3 a, Vector3 b)
        {
            var side = Vector3.Cross(Vector3.up, (b - a).normalized) * 0.007f;
            var o = new[] { Vector3.up * 0.007f, side - Vector3.up * 0.004f, -side - Vector3.up * 0.004f };
            for (int i = 0; i < 3; i++)
            {
                var p = o[i]; var q = o[(i + 1) % 3];
                Tri(v, tri, a + p, b + p, b + q);
                Tri(v, tri, a + p, b + q, a + q);
            }
        }

        private static void Tri(List<Vector3> v, List<int> tri, Vector3 a, Vector3 b, Vector3 c)
        {
            tri.Add(v.Count); tri.Add(v.Count + 1); tri.Add(v.Count + 2);
            v.Add(a); v.Add(b); v.Add(c);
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
                    case "licht_warm": mats[i] = Bulb("warm", new Color(1f, 0.68f, 0.3f), 0.5f, 0); break;
                    case "blink_a": mats[i] = Bulb("warm_a", new Color(1f, 0.68f, 0.3f), 0.5f, 1); break;
                    case "blink_b": mats[i] = Bulb("warm_b", new Color(1f, 0.68f, 0.3f), 0.5f, 2); break;
                }
            var go = Child("LFWeihnachtsbaum", root);
            go.layer = RailLayer;   // wie das Geländer: hält Spieler auf, verdeckt aber keine Monster-Sicht
            go.AddComponent<MeshFilter>().sharedMesh = model.Main;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.95f, 0f); col.radius = 0.45f; col.height = 1.9f;
            AddLight(go.transform, new Vector3(0f, 1.1f, 0.55f), new Color(1f, 0.72f, 0.4f), 160f, 5f);
            AddLight(go.transform, new Vector3(0f, 0.9f, -0.55f), new Color(1f, 0.72f, 0.4f), 160f, 5f);
            return go;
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

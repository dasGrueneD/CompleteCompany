// Winterlook am Schiff: Lichterkette, Weihnachtsbäume, Schneedecke, Glöckchen.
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

        private static Transform ship, root;
        private static GameObject chain, trees, snow;
        private static readonly List<GameObject> treeLights = new List<GameObject>();
        private static int snowWindows;

        internal static void Refresh(StartOfRound sor, bool run)
        {
            if (!run || sor.elevatorTransform == null || WinterAssets.Template == null)
            {
                if (root != null) Object.Destroy(root.gameObject);
                root = null; ship = null; chain = trees = snow = null; treeLights.Clear();
                return;
            }
            if (root == null || ship != sor.elevatorTransform)
            {
                if (root != null) Object.Destroy(root.gameObject);
                ship = sor.elevatorTransform;
                root = new GameObject("LFWinterSchiff").transform;
                root.SetParent(ship, false);
                root.localPosition = -Elevator;
                chain = trees = snow = null; treeLights.Clear();
            }

            if (WinterLook.lights.Value && chain == null) chain = BuildChain(WinterLook.ChainId);
            if (chain != null && chain.activeSelf != WinterLook.lights.Value) chain.SetActive(WinterLook.lights.Value);

            bool still = sor.inShipPhase || sor.shipHasLanded;   // beim Messen darf sich das Schiff nicht bewegen
            // Schiffsfenster tauschen Teile des Dachs aus
            if (snow != null && still && snowWindows != Ship.ShipWindows.Count) { Object.Destroy(snow); snow = null; }
            if (WinterLook.shipSnow.Value && snow == null && still) { snowWindows = Ship.ShipWindows.Count; snow = BuildSnow(); }
            if (snow != null && snow.activeSelf != WinterLook.shipSnow.Value) snow.SetActive(WinterLook.shipSnow.Value);

            bool wantTrees = WinterLook.TreesOn;
            if (wantTrees && trees == null && still) BuildTrees(sor);
            if (trees != null && trees.activeSelf != wantTrees) trees.SetActive(wantTrees);
            // Ein Punktlicht kostet rund 0,4 ms je Bild. Am Tag sieht man es nicht, also nur im All und ab der Dämmerung
            bool dark = sor.inShipPhase || (TimeOfDay.Instance != null && TimeOfDay.Instance.normalizedTimeOfDay > 0.55f);
            LightNearestTree(dark ? sor.activeCamera : null);
        }

        /// <summary>Nur der Baum, der der Kamera am nächsten ist, bekommt Licht. So kosten drei Bäume nicht mehr als einer.</summary>
        private static void LightNearestTree(Camera cam)
        {
            GameObject near = null;
            float best = float.MaxValue;
            if (cam != null)
                foreach (var l in treeLights)
                {
                    float d = (l.transform.position - cam.transform.position).sqrMagnitude;
                    if (d < best) { best = d; near = l; }
                }
            foreach (var l in treeLights) if (l.activeSelf != (l == near)) l.SetActive(l == near);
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

        // ---------- Weihnachtsbäume ----------
        // Platz, Größe (1 = 2 m hoch, ein Spieler misst 2,5 m) und Höhe, falls kein Boden gefunden wird. y im Platz ist nur die Höhe, ab der nach unten gemessen wird
        private static readonly (string name, Vector3 spot, float size, float floor)[] Trees =
        {
            ("links vor der Tür", new Vector3(-8.1f, 1.2f, -10.2f), 1f, 0.25f),
            ("Heck", new Vector3(12.2f, 1.2f, -18.6f), 1.8f, 0.25f),   // Mitte der Ecke, sonst stecken die Zweige im Geländer oder in der Wand
            ("Dach", new Vector3(9.3f, 12f, -14.1f), 1.8f, 5.6f),
        };

        private static void BuildTrees(StartOfRound sor)
        {
            trees = Child("LFWeihnachtsbaeume", root);
            var first = BuildTree(sor);
            if (first == null) return;
            for (int i = 0; i < Trees.Length; i++)
            {
                var (name, spot, size, floor) = Trees[i];
                if (FloorAt(spot, ~(1 << RailLayer), out var hit)) spot.y = root.InverseTransformPoint(hit.point).y;
                else
                {
                    spot.y = floor;
                    LethalFlowPlugin.Log.LogWarning($"Winterlook: kein Boden unter dem Baum ({name}) gefunden, nehme feste Höhe.");
                }
                var go = i == Trees.Length - 1 ? first : Object.Instantiate(first, trees.transform);   // Modell und Materialien sind geteilt
                go.name = "LFWeihnachtsbaum " + name;
                go.transform.localPosition = spot;
                go.transform.localScale = Vector3.one * size;
                // Über der Spitze: Die Zweige zeigen nach oben und außen, ein Licht im Baum ließe alles darüber schwarz.
                // Der Abstand wächst mit dem Baum, deshalb die Stärke im Quadrat
                var light = AddLight(go.transform, new Vector3(0f, 3.2f, 0f), new Color(1f, 0.93f, 0.82f), 220f * size * size, 5f * size);
                light.SetActive(false);
                treeLights.Add(light);
            }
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
            var go = Child("LFWeihnachtsbaum", trees.transform);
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
            TwoSided(model.Main, sub);
        }

        /// <summary>Flache Karten von beiden Seiten sichtbar machen: jede Fläche noch einmal andersherum. Braucht kein doppelseitiges Material.</summary>
        private static void TwoSided(Mesh m, int sub)
        {
            var t = m.GetTriangles(sub);
            var both = new int[t.Length * 2];
            t.CopyTo(both, 0);
            for (int i = 0; i < t.Length; i += 3) { both[t.Length + i] = t[i]; both[t.Length + i + 1] = t[i + 2]; both[t.Length + i + 2] = t[i + 1]; }
            m.SetTriangles(both, sub);
        }

        // ---------- Schnee auf dem Schiff ----------
        // Die Decke ist eine Kopie der Dachflächen des Schiffs, ein paar Zentimeter angehoben und am Rand nach unten geschlossen.
        // So folgt sie jeder Kante genau. Ein abgetastetes Raster ergab an den Schrägen Treppen, Löcher und Zacken (1.9.0 bis 1.15.3).
        private const float SnowHeight = 0.05f, RoofFrom = 3.4f;

        // Vorn hat das Dach Neigungen bis 62° (n.y 0,47), an den beiden Ecken der Nase noch steilere. Höher oben beginnen darunter die Wände des Aufbaus.
        private static bool SnowStays(float up, float y) => up >= (y < 5.2f ? 0.38f : 0.47f);

        private static readonly Vector3[] Probes =
        {
            new Vector3(1f, 1f, 1f) / 3f, new Vector3(0.8f, 0.1f, 0.1f), new Vector3(0.1f, 0.8f, 0.1f), new Vector3(0.1f, 0.1f, 0.8f),
            new Vector3(0.45f, 0.45f, 0.1f), new Vector3(0.1f, 0.45f, 0.45f), new Vector3(0.45f, 0.1f, 0.45f),
        };

        private static GameObject BuildSnow()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var index = new Dictionary<Vector3Int, int>();
            var pos = new List<Vector3>(); var nor = new List<Vector3>(); var faces = new List<int>();
            int Point(Vector3 p, Vector3 n)   // gleiche Ecken zusammenlegen, damit die Decke weich schattiert ist
            {
                var key = Vector3Int.RoundToInt(p * 500f);
                if (!index.TryGetValue(key, out int i)) { index[key] = i = pos.Count; pos.Add(p); nor.Add(Vector3.zero); }
                nor[i] += n;
                return i;
            }

            foreach (var col in ship.GetComponentsInChildren<MeshCollider>())
            {
                int layer = col.gameObject.layer;
                if (!col.enabled || (layer != 8 && layer != 0) || col.sharedMesh == null || !col.sharedMesh.isReadable || !IsHull(col.transform)) continue;
                var m = root.worldToLocalMatrix * col.transform.localToWorldMatrix;
                float side = m.determinant < 0f ? -1f : 1f;
                var verts = col.sharedMesh.vertices; var tris = col.sharedMesh.triangles;
                for (int i = 0; i < verts.Length; i++) verts[i] = m.MultiplyPoint3x4(verts[i]);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
                    if (side < 0f) (b, c) = (c, b);
                    float y = (a.y + b.y + c.y) / 3f;
                    if (y < RoofFrom) continue;
                    var n = Vector3.Cross(b - a, c - a);
                    float len = n.magnitude;
                    if (len < 1e-7f || !SnowStays(n.y / len, y) || !OpenSky(a, b, c)) continue;
                    n /= len;
                    int ia = Point(a, n * Vector3.Angle(b - a, c - a)), ib = Point(b, n * Vector3.Angle(c - b, a - b)), ic = Point(c, n * Vector3.Angle(a - c, b - c));
                    if (ia != ib && ib != ic && ia != ic) { faces.Add(ia); faces.Add(ib); faces.Add(ic); }
                }
            }

            var v = new List<Vector3>(); var norm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int Add(Vector3 p, Vector3 n) { v.Add(p); norm.Add(n); uv.Add(new Vector2(p.x, p.z) * 0.5f); return v.Count - 1; }
            var up = Vector3.up * SnowHeight;
            for (int i = 0; i < pos.Count; i++) Add(pos[i] + up, (nor[i].normalized + Vector3.up).normalized);   // Schnee rundet Knicke ab
            tri.AddRange(faces);
            // Rand: Kanten, die nur zu einem Dreieck gehören, bekommen eine Seitenfläche bis aufs Dach
            var edges = new Dictionary<(int, int), int>();
            for (int t = 0; t < faces.Count; t++)
            {
                int i = faces[t], j = faces[t % 3 == 2 ? t - 2 : t + 1];
                var key = i < j ? (i, j) : (j, i);
                edges[key] = edges.TryGetValue(key, out int have) ? have + 1 : 1;
            }
            for (int t = 0; t < faces.Count; t++)
            {
                int i = faces[t], j = faces[t % 3 == 2 ? t - 2 : t + 1];
                if (edges[i < j ? (i, j) : (j, i)] != 1) continue;
                var n = Vector3.Cross(Vector3.up, pos[i] - pos[j]).normalized;
                int p = Add(pos[i] + up, n), pd = Add(pos[i], n), q = Add(pos[j] + up, n), qd = Add(pos[j], n);
                tri.Add(p); tri.Add(pd); tri.Add(qd); tri.Add(p); tri.Add(qd); tri.Add(q);
            }

            var go = Child("LFSchiffSchnee", root);
            LethalFlowPlugin.Log.LogInfo($"Winterlook: Schnee auf dem Schiff, {tri.Count / 3} Dreiecke in {watch.ElapsedMilliseconds} ms.");
            if (tri.Count == 0) return go;
            var mesh = new Mesh { name = "LFSchiffSchnee" };
            mesh.SetVertices(v); mesh.SetNormals(norm); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterials = ScrapModel.Materials(WinterAssets.Template, new List<PartStyle> { new PartStyle { Color = Color.white, Tex = WinterAssets.Snow, Gloss = 0.15f, Key = "LFWinter_schnee" } });
            return go;
        }

        /// <summary>Teil der Schiffshülle? „ShipInside“, bei eingebauten Schiffsfenstern dessen Ersatzteile. Glas nicht.</summary>
        private static bool IsHull(Transform t)
        {
            if (t.GetComponent<MeshCollider>().sharedMesh.name.StartsWith("Window", StringComparison.Ordinal)) return false;
            for (; t != null && t != ship; t = t.parent)
                if (t.name == "ShipInside" || t.name.IndexOf("Window", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>Ist wenigstens ein Stück des Dreiecks von oben zu sehen? Decken und Möbel im Schiff fallen so heraus, Dach unter einem Fenster auch.</summary>
        private static bool OpenSky(Vector3 a, Vector3 b, Vector3 c)
        {
            foreach (var w in Probes)
            {
                var p = a * w.x + b * w.y + c * w.z;
                if (FloorAt(new Vector3(p.x, 12f, p.z), 1 << 8 | 1, out var hit) && root.InverseTransformPoint(hit.point).y < p.y + 0.03f) return true;
            }
            return false;
        }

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

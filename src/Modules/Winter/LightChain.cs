// Winterlook: Lichterketten zum Verlegen an beliebigen Stellen. Jede Art ist ein Ordner in assets/winter/ketten/<id>/:
// kette.txt (Abstand, Durchhang, Kabel, Lichter), ein oder mehrere Teile als OBJ (Gruppe "licht" leuchtet) und farben.json.
// Gruppen mit Textur (Tannenzweige) werden ausgeschnitten und beidseitig gezeichnet.
// Der Code hängt die Teile entlang einer Punktliste auf und erzeugt das Kabel dazu.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LethalFlow.Modules.Gameplay.Scrap;
using UnityEngine;
using UnityEngine.Rendering;

namespace LethalFlow.Modules.Winter
{
    internal sealed class ChainStyle
    {
        internal string Id;
        internal float Spacing = 0.3f, Arc = 1.5f, Sag = 0.13f, Cable = 0.007f, Tilt;
        internal Color CableColor = new Color(0.04f, 0.05f, 0.04f);
        internal readonly List<LoadedModel> Parts = new List<LoadedModel>();
        internal readonly List<(Color color, float strength, int beat)> Lights = new List<(Color, float, int)>();

        private static readonly Dictionary<string, ChainStyle> cache = new Dictionary<string, ChainStyle>();

        internal static ChainStyle Load(string id)
        {
            if (cache.TryGetValue(id, out var have)) return have;
            var s = new ChainStyle { Id = id };
            string dir = WinterAssets.File(Path.Combine("ketten", id));
            foreach (var raw in File.ReadAllLines(Path.Combine(dir, "kette.txt")))
            {
                int eq = raw.IndexOf('=');
                if (eq < 0 || raw.TrimStart().StartsWith("#")) continue;
                string key = raw.Substring(0, eq).Trim().ToLowerInvariant();
                var words = raw.Substring(eq + 1).Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                int note = words.IndexOf("#");   // "# Text" ist eine Bemerkung, "#RRGGBB" eine Farbe
                if (note >= 0) words.RemoveRange(note, words.Count - note);
                if (words.Count == 0) continue;
                switch (key)
                {
                    case "abstand": s.Spacing = Mathf.Max(0.05f, Num(words[0])); break;
                    case "bogen": s.Arc = Mathf.Max(0.2f, Num(words[0])); break;
                    case "durchhang": s.Sag = Num(words[0]); break;
                    case "kippen": s.Tilt = Num(words[0]); break;
                    case "kabel": s.Cable = Num(words[0]); if (words.Count > 1) s.CableColor = Hex(words[1]); break;
                    case "teile":
                        foreach (var w in words)
                        {
                            var m = ScrapModel.LoadFile(Path.Combine(dir, w + ".obj"), Path.Combine(dir, "farben.json"));
                            if (m != null) s.Parts.Add(m); else LethalFlowPlugin.Log.LogWarning($"Winterlook: Teil {w} der Lichterkette {id} fehlt.");
                        }
                        break;
                    case "licht": s.Lights.Add((Hex(words[0]), words.Count > 1 ? Num(words[1]) : 0.5f, words.Count > 2 ? (int)Num(words[2]) : 0)); break;
                }
            }
            if (s.Parts.Count == 0) throw new Exception("Lichterkette " + id + " hat keine Teile.");
            if (s.Lights.Count == 0) s.Lights.Add((new Color(1f, 0.68f, 0.3f), 0.5f, 0));
            return cache[id] = s;
        }

        private static float Num(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        private static Color Hex(string s) => ColorUtility.TryParseHtmlString(s, out var c) ? c : throw new Exception("Keine Farbe: " + s);
    }

    internal static class LightChain
    {
        // ---------- Leuchtende Materialien: volle Farbe und Takt (0 = ruhig, 1 und 2 blinken abwechselnd) ----------
        private static readonly List<(Material mat, Color full, int beat)> glowing = new List<(Material, Color, int)>();
        private static int step = -1;

        internal static Material Glow(string key, Color c, float strength, int beat)
        {
            var m = Plain(new PartStyle { Color = c, Gloss = 0.4f, Glow = true, GlowStrength = strength, Key = "LFWinter_" + key });
            if (!glowing.Any(b => b.mat == m)) glowing.Add((m, m.GetColor("_EmissiveColor"), beat));
            step = -1;
            return m;
        }

        internal static Material Plain(PartStyle s) => ScrapModel.Materials(WinterAssets.Template, new List<PartStyle> { s })[0];

        internal static void Blink()
        {
            int now = (int)(Time.unscaledTime / 0.9f) & 1;
            if (now == step) return;
            step = now;
            foreach (var (mat, full, beat) in glowing)
                if (beat != 0 && mat != null) mat.SetColor("_EmissiveColor", beat - 1 == now ? full : full * 0.04f);
        }

        // ---------- Verlegen ----------
        /// <summary>Kette einer Art entlang mehrerer Linienzüge aufhängen (Koordinaten von parent).</summary>
        internal static GameObject Build(Transform parent, string name, ChainStyle style, IEnumerable<Vector3[]> paths)
        {
            var g = new Geometry();
            var rnd = new System.Random(24);
            int n = 0, lamps = 0;
            foreach (var path in paths)
                for (int s = 0; s + 1 < path.Length; s++)
                {
                    Vector3 a = path[s], b = path[s + 1];
                    float len = Vector3.Distance(a, b);
                    int arcs = Mathf.Max(1, Mathf.RoundToInt(len / style.Arc)), per = Mathf.Max(2, Mathf.RoundToInt(len / arcs / style.Spacing));
                    var flat = new Vector3(b.x - a.x, 0f, b.z - a.z);
                    var along = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(Vector3.Cross(flat, Vector3.up)) : Quaternion.identity;   // X des Teils zeigt am Kabel entlang
                    var last = a;
                    for (int i = 1; i <= arcs * per; i++)
                    {
                        float t = (float)i / (arcs * per), u = (float)(i % per) / per;
                        var p = Vector3.Lerp(a, b, t) + Vector3.down * (style.Sag * 4f * u * (1f - u));
                        if (style.Cable > 0f) Cable(g, last, p, style.Cable);
                        var rot = along * Quaternion.Euler(Rand(rnd) * style.Tilt, 0f, Rand(rnd) * style.Tilt);
                        if (style.Cable <= 0f) rot = Quaternion.FromToRotation(along * Vector3.right, (p - last).normalized) * rot;   // ohne Kabel steckt der Draht im Teil: dem Durchhang folgen
                        var part = style.Parts[n++ % style.Parts.Count];
                        bool lit = part.MainStyles.Any(Geometry.IsLight);
                        g.Add(part, p, rot, "licht" + lamps % style.Lights.Count);
                        if (lit) lamps++;
                        last = p;
                    }
                }

            var mats = new List<Material>();
            foreach (var (key, look) in g.Order)
            {
                if (key == "kabel") mats.Add(Plain(new PartStyle { Color = style.CableColor, Gloss = 0.2f, Key = "LFWinter_kabel_" + style.Id }));
                else if (look != null) mats.Add(look.Tex != null ? Cut(look.Tex) : Plain(look));
                else
                {
                    int i = int.Parse(key.Substring(5), CultureInfo.InvariantCulture);
                    var (color, strength, beat) = style.Lights[i];
                    mats.Add(Glow(style.Id + "_" + i, color, strength, beat));
                }
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = g.ToMesh(name);
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.sharedMaterials = mats.ToArray();
            LethalFlowPlugin.Log.LogInfo($"Winterlook: Lichterkette {style.Id} mit {n} Teilen und {g.Triangles} Dreiecken verlegt.");
            return go;
        }

        private static Material Cut(Texture2D tex)
        {
            var m = WinterAssets.Cutout(StartOfRound.Instance, tex);
            if (m == null) throw new Exception("Vorlage für ausgeschnittene Texturen fehlt.");
            m.SetFloat("_AlphaCutoff", 0.45f);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", new Color(0.02f, 0.05f, 0.025f));   // im All noch als grün zu erkennen
            return m;
        }

        private static float Rand(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);

        // Kabel: dünnes dreieckiges Rohr
        private static void Cable(Geometry g, Vector3 a, Vector3 b, float radius)
        {
            var dir = (b - a).normalized;
            var side = Vector3.Cross(Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up, dir).normalized;
            var up = Vector3.Cross(dir, side);
            var o = new[] { up * radius, (side - up * 0.6f) * radius, (-side - up * 0.6f) * radius };
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = o[i], q = o[(i + 1) % 3], n = (p + q).normalized;
                g.Quad("kabel", a + p, b + p, b + q, a + q, n);
            }
        }

        /// <summary>Sammelt alle Teile in einem Mesh, je Material ein Submesh.</summary>
        private sealed class Geometry
        {
            private readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<List<int>> tris = new List<List<int>>();
            internal readonly List<(string key, PartStyle look)> Order = new List<(string, PartStyle)>();
            private readonly Dictionary<LoadedModel, (Vector3[] v, Vector3[] n, Vector2[] uv, int[][] t)> read = new Dictionary<LoadedModel, (Vector3[], Vector3[], Vector2[], int[][])>();
            internal int Triangles => tris.Sum(t => t.Count) / 3;

            private List<int> Sub(string key, PartStyle look)
            {
                int i = Order.FindIndex(o => o.key == key);
                if (i >= 0) return tris[i];
                Order.Add((key, look)); tris.Add(new List<int>());
                return tris[tris.Count - 1];
            }

            internal static bool IsLight(PartStyle s) => string.Equals(s.Name, "licht", StringComparison.OrdinalIgnoreCase);

            internal void Add(LoadedModel m, Vector3 pos, Quaternion rot, string light)
            {
                if (!read.TryGetValue(m, out var d))
                    read[m] = d = (m.Main.vertices, m.Main.normals, m.Main.uv, Enumerable.Range(0, m.Main.subMeshCount).Select(i => m.Main.GetTriangles(i)).ToArray());
                int first = v.Count;
                for (int i = 0; i < d.v.Length; i++) { v.Add(pos + rot * d.v[i]); n.Add(rot * d.n[i]); uv.Add(i < d.uv.Length ? d.uv[i] : Vector2.zero); }
                for (int s = 0; s < d.t.Length; s++)
                {
                    var look = m.MainStyles[s];
                    var sub = IsLight(look) ? Sub(light, null) : Sub("teil_" + look.Name, look);
                    foreach (int k in d.t[s]) sub.Add(first + k);
                    if (look.Tex == null || IsLight(look)) continue;
                    foreach (int k in d.t[s].Reverse())   // Rückseite
                    {
                        sub.Add(v.Count);
                        // Zweige auf beiden Seiten von oben beleuchten, sonst ist die Unterseite schwarz
                        n[first + k] = (n[first + k] * 0.4f + Vector3.up).normalized;
                        v.Add(v[first + k]); n.Add(n[first + k]); uv.Add(uv[first + k]);
                    }
                }
            }

            internal void Quad(string key, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                int f = v.Count;
                v.AddRange(new[] { a, b, c, d });
                for (int i = 0; i < 4; i++) { n.Add(normal); uv.Add(Vector2.zero); }
                Sub(key, null).AddRange(new[] { f, f + 1, f + 2, f, f + 2, f + 3 });
            }

            internal Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
                m.subMeshCount = tris.Count;
                for (int i = 0; i < tris.Count; i++) m.SetTriangles(tris[i], i);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}

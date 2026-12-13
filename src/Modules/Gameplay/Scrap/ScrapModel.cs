// Eigener Schrott: Modelle zur Laufzeit laden (OBJ + farben.json aus assets/schrott/<id>/).
// Format vom 3D-Modell-Thread: Y oben, Meter, Gruppen "g <teil>", je Teil eine Farbe. Teile, deren Name mit "nadel"
// beginnt, kommen in ein eigenes Kind-Objekt (der Code dreht sie). Fehlt ein Modell, gibt es einen einfachen Platzhalter.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal sealed class PartStyle
    {
        public Color Color = Color.gray;
        public float Gloss = 0.3f, Metal, Alpha = 1f;
        public bool Glow;
    }

    internal sealed class LoadedModel
    {
        public Mesh Main, Needle;
        public List<PartStyle> MainStyles = new List<PartStyle>();
        public List<PartStyle> NeedleStyles = new List<PartStyle>();
        public Bounds Bounds;
        public bool HasGlow;
        public bool Placeholder;
    }

    internal static class ScrapModel
    {
        internal static string Dir => Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "schrott");

        internal static LoadedModel Load(ScrapDef d) => Load(d.Id, d);

        internal static LoadedModel Load(string id, ScrapDef placeholderFor)
        {
            string obj = Path.Combine(Dir, id, id + ".obj");
            if (File.Exists(obj))
            {
                try { return FromObj(obj, ReadStyles(Path.Combine(Dir, id, "farben.json"))); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Modell " + id + " nicht lesbar: " + e.Message); }
            }
            return placeholderFor != null ? Placeholder(placeholderFor) : null;
        }

        private static LoadedModel Placeholder(ScrapDef d)
        {
            var tmp = GameObject.CreatePrimitive(d.Shape);
            var src = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            var m = Object.Instantiate(src);
            var v = m.vertices;
            // Unity-Primitive sind 1 m groß (Zylinder/Kapsel 2 m hoch)
            float hy = d.Shape == PrimitiveType.Cylinder || d.Shape == PrimitiveType.Capsule ? 0.5f : 1f;
            for (int i = 0; i < v.Length; i++) v[i] = new Vector3(v[i].x * d.Size.x, v[i].y * d.Size.y * hy, v[i].z * d.Size.z);
            m.vertices = v;
            m.RecalculateBounds();
            m.RecalculateNormals();
            var lm = new LoadedModel { Main = m, Bounds = m.bounds, Placeholder = true };
            lm.MainStyles.Add(new PartStyle { Color = d.Color, Glow = d.Effect == Effect.Glowsticks });
            lm.HasGlow = d.Effect == Effect.Glowsticks;
            return lm;
        }

        // ---------- farben.json (kleiner eigener Leser: { "teil": { "farbe": "#rrggbb", "glanz": 0.4, ... } }) ----------
        private static Dictionary<string, PartStyle> ReadStyles(string path)
        {
            var d = new Dictionary<string, PartStyle>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return d;
            string s = File.ReadAllText(path);
            foreach (Match m in Regex.Matches(s, "\"([^\"]+)\"\\s*:\\s*\\{([^}]*)\\}"))
            {
                var st = new PartStyle();
                string body = m.Groups[2].Value;
                var f = Regex.Match(body, "\"farbe\"\\s*:\\s*\"([^\"]+)\"");
                if (f.Success && ColorUtility.TryParseHtmlString(f.Groups[1].Value, out var c)) st.Color = c;
                st.Gloss = Num(body, "glanz", 0.3f);
                st.Metal = Num(body, "metall", 0f);
                st.Alpha = Num(body, "alpha", 1f);
                st.Glow = Regex.IsMatch(body, "\"leuchten\"\\s*:\\s*true");
                d[m.Groups[1].Value] = st;
            }
            return d;
        }

        private static float Num(string body, string key, float def)
        {
            var m = Regex.Match(body, "\"" + key + "\"\\s*:\\s*(-?[0-9.]+)");
            return m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : def;
        }

        // ---------- OBJ ----------
        private sealed class Group { public string Name; public List<Vector3> P = new List<Vector3>(); public List<Vector3> N = new List<Vector3>(); }

        private static LoadedModel FromObj(string path, Dictionary<string, PartStyle> styles)
        {
            var pos = new List<Vector3>();
            var nor = new List<Vector3>();
            var groups = new List<Group>();
            Group cur = null;
            foreach (var raw in File.ReadLines(path))
            {
                string line = raw.Trim();
                if (line.Length < 2 || line[0] == '#') continue;
                var t = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                switch (t[0])
                {
                    case "v": pos.Add(new Vector3(F(t[1]), F(t[2]), F(t[3]))); break;
                    case "vn": nor.Add(new Vector3(F(t[1]), F(t[2]), F(t[3]))); break;
                    case "g":
                    case "o":
                        string name = t.Length > 1 ? t[1] : "teil";
                        cur = groups.Find(g => g.Name == name);
                        if (cur == null) { cur = new Group { Name = name }; groups.Add(cur); }
                        break;
                    case "f":
                        if (cur == null) { cur = new Group { Name = "teil" }; groups.Add(cur); }
                        int n = t.Length - 1;
                        var vi = new int[n]; var ni = new int[n];
                        for (int i = 0; i < n; i++)
                        {
                            var parts = t[i + 1].Split('/');
                            vi[i] = Idx(parts[0], pos.Count);
                            ni[i] = parts.Length >= 3 && parts[2].Length > 0 ? Idx(parts[2], nor.Count) : -1;
                        }
                        for (int i = 1; i + 1 < n; i++) // Fächer: Dreiecke und Vielecke
                            foreach (int k in new[] { 0, i, i + 1 })
                            {
                                cur.P.Add(pos[vi[k]]);
                                cur.N.Add(ni[k] >= 0 ? nor[ni[k]] : Vector3.zero);
                            }
                        break;
                }
            }

            var lm = new LoadedModel();
            var main = new List<Group>(); var needle = new List<Group>();
            foreach (var g in groups)
            {
                if (g.P.Count == 0) continue;
                (g.Name.StartsWith("nadel", StringComparison.OrdinalIgnoreCase) ? needle : main).Add(g);
            }
            lm.Main = Build(main, styles, lm.MainStyles, lm);
            if (needle.Count > 0) lm.Needle = Build(needle, styles, lm.NeedleStyles, lm);
            var b = lm.Main.bounds;
            if (lm.Needle != null) b.Encapsulate(lm.Needle.bounds);
            lm.Bounds = b;
            return lm;
        }

        private static Mesh Build(List<Group> groups, Dictionary<string, PartStyle> styles, List<PartStyle> outStyles, LoadedModel lm)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>();
            var subs = new List<int[]>();
            bool missingNormals = false;
            foreach (var g in groups)
            {
                var tri = new int[g.P.Count];
                for (int i = 0; i < g.P.Count; i++)
                {
                    tri[i] = verts.Count;
                    verts.Add(g.P[i]);
                    norms.Add(g.N[i]);
                    if (g.N[i] == Vector3.zero) missingNormals = true;
                }
                subs.Add(tri);
                var st = styles.TryGetValue(g.Name, out var s) ? s : new PartStyle();
                if (st.Glow) lm.HasGlow = true;
                outStyles.Add(st);
            }
            var m = new Mesh { name = "LFSchrott" };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, new Vector2[verts.Count]);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            if (missingNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        private static int Idx(string s, int count) { int i = int.Parse(s, CultureInfo.InvariantCulture); return i < 0 ? count + i : i - 1; }

        // ---------- Materialien (Kopie eines Spiel-Materials, nur Farbe/Glanz/Metall/Leuchten) ----------
        internal static Material[] Materials(Material template, List<PartStyle> styles)
        {
            var mats = new Material[styles.Count];
            for (int i = 0; i < styles.Count; i++) mats[i] = Make(template, styles[i]);
            return mats;
        }

        private static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        private static Material Make(Material template, PartStyle s)
        {
            string key = ColorUtility.ToHtmlStringRGBA(s.Color) + s.Gloss + s.Metal + s.Alpha + s.Glow;
            if (cache.TryGetValue(key, out var have) && have != null) return have;
            var m = new Material(template) { name = "LFSchrott_" + key };
            foreach (var tex in new[] { "_BaseColorMap", "_MainTex", "_NormalMap", "_MaskMap", "_EmissiveColorMap", "_DetailMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            var col = s.Color; col.a = s.Alpha;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Clamp01(s.Gloss) * 0.8f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", Mathf.Clamp01(s.Metal));
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_MASKMAP");
            if (s.Glow)
            {
                var e = s.Color * 6f;
                if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", e);
                if (m.HasProperty("_EmissiveColorLDR")) m.SetColor("_EmissiveColorLDR", s.Color);
                if (m.HasProperty("_EmissiveIntensity")) m.SetFloat("_EmissiveIntensity", 6f);
                if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
                m.EnableKeyword("_EMISSION");
            }
            if (s.Alpha < 0.99f)
            {
                // HDRP: Oberfläche "Transparent"
                if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
                if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", 0f);
                if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.EnableKeyword("_BLENDMODE_ALPHA");
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.One);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_AlphaSrcBlend")) m.SetFloat("_AlphaSrcBlend", (float)BlendMode.One);
                if (m.HasProperty("_AlphaDstBlend")) m.SetFloat("_AlphaDstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                if (m.HasProperty("_TransparentZWrite")) m.SetFloat("_TransparentZWrite", 0f);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Eigener Schrott: ValidateMaterial: " + e.Message); }
            cache[key] = m;
            return m;
        }
    }
}

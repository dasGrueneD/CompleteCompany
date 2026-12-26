// Eigener Schrott: Modelle zur Laufzeit laden (OBJ + farben.json aus assets/schrott/<id>/).
// Format vom 3D-Modell-Thread: Y oben, Meter, Gruppen "g <teil>", je Teil eine Farbe. Teile, deren Name mit "nadel"
// beginnt, kommen in ein eigenes Kind-Objekt (der Code dreht sie). Fehlt ein Modell, gibt es einen einfachen Platzhalter.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal sealed class PartStyle
    {
        public Color Color = Color.gray;
        public float Gloss = 0.3f, Metal, Alpha = 1f, GlowStrength = 1f;
        public bool Glow, Glass;
        public float GlowFactor = 1f;
        public string Name;   // Teilname aus der OBJ-Gruppe   // farben.json "leuchten_faktor" (gleich helle Farben)
        public Texture2D Tex, Mask;   // Albedo (sRGB) und HDRP-MaskMap (linear: R Metall, G AO, A Glätte)
        public string Key;            // für den Material-Cache
    }

    internal sealed class LoadedModel
    {
        public Mesh Main, Needle;
        public List<PartStyle> MainStyles = new List<PartStyle>();
        public List<PartStyle> NeedleStyles = new List<PartStyle>();
        public Bounds Bounds;
        public bool HasGlow;
        public bool Placeholder;
        // 1.5.0: bewegliche Einzelteile (Spulen, Herz) – je eigenes Mesh, im Prefab als Kind "Teil_<name>" um die eigene Mitte
        public List<(string Name, Mesh Mesh, List<PartStyle> Styles)> Moving = new List<(string, Mesh, List<PartStyle>)>();
        public Dictionary<string, Vector3> Pivots = new Dictionary<string, Vector3>();   // Drehpunkt, falls nicht die Mitte des ganzen Teils
    }

    internal static class ScrapModel
    {
        internal static string Dir => Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "schrott");

        internal static LoadedModel Load(ScrapDef d)
        {
            var m = Load(d.Id, d);
            if (m != null && !Mathf.Approximately(d.GlowScale, 1f))
                foreach (var st in m.MainStyles.Concat(m.NeedleStyles))
                    if (st.Glow) { st.GlowStrength *= d.GlowScale; st.Key = (st.Key ?? "") + "|g" + d.GlowScale; }
            return m;
        }

        /// <summary>1.5.6: Modell in echten Metern (ohne ModelScale), null wenn die Datei fehlt.</summary>
        internal static LoadedModel LoadRaw(string id) => LoadFile(Path.Combine(Dir, id, id + ".obj"), Path.Combine(Dir, id, "farben.json"));

        /// <summary>Wie LoadRaw, aber mit freiem Pfad (Winterlook-Baum).</summary>
        internal static LoadedModel LoadFile(string obj, string styles)
        {
            if (!File.Exists(obj)) return null;
            try { return FromObj(obj, ReadStyles(styles), 1f); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Modell " + Path.GetFileName(obj) + " nicht lesbar: " + e.Message); return null; }
        }

        internal static LoadedModel Load(string id, ScrapDef placeholderFor)
        {
            string obj = Path.Combine(Dir, id, id + ".obj");
            if (File.Exists(obj))
            {
                try { return FromObj(obj, ReadStyles(Path.Combine(Dir, id, "farben.json")), placeholderFor != null ? placeholderFor.ModelScale : ModelScale); }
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
                st.Glass = Regex.IsMatch(body, "\"glas\"\\s*:\\s*true");
                if (st.Glass && !Regex.IsMatch(body, "\"alpha\"")) st.Alpha = 0.15f;
                st.GlowStrength = Num(body, "leuchten_staerke", 1f);
                st.GlowFactor = Num(body, "leuchten_faktor", 1f);
                if (Regex.IsMatch(body, "\"leuchten_staerke\"")) st.Glow = st.Glow || st.GlowStrength > 0f;
                string dir = Path.GetDirectoryName(path);
                var tx = Regex.Match(body, "\"textur\"\\s*:\\s*\"([^\"]+)\"");
                if (tx.Success) st.Tex = Png(Path.Combine(dir, tx.Groups[1].Value), false);
                var mk = Regex.Match(body, "\"maske\"\\s*:\\s*\"([^\"]+)\"");
                if (mk.Success) st.Mask = Png(Path.Combine(dir, mk.Groups[1].Value), true);
                st.Key = dir + "|" + m.Groups[1].Value + "|" + body.GetHashCode();
                st.Name = m.Groups[1].Value;
                d[m.Groups[1].Value] = st;
            }
            return d;
        }

        private static Texture2D Png(string file, bool linear)
        {
            try
            {
                if (!File.Exists(file)) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Textur fehlt: " + file); return null; }
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
                if (!ImageConversion.LoadImage(t, File.ReadAllBytes(file))) return null;
                t.filterMode = FilterMode.Point;
                t.wrapMode = TextureWrapMode.Repeat;
                t.name = Path.GetFileNameWithoutExtension(file);
                Object.DontDestroyOnLoad(t);
                return t;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Textur " + file + ": " + e.Message); return null; }
        }

        private static float Num(string body, string key, float def)
        {
            var m = Regex.Match(body, "\"" + key + "\"\\s*:\\s*(-?[0-9.]+)");
            return m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : def;
        }

        // ---------- OBJ ----------
        private sealed class Group { public string Name; public List<Vector3> P = new List<Vector3>(); public List<Vector3> N = new List<Vector3>(); public List<Vector2> U = new List<Vector2>(); }

        private static LoadedModel FromObj(string path, Dictionary<string, PartStyle> styles, float scale)
        {
            var pos = new List<Vector3>();
            var nor = new List<Vector3>();
            var uvs = new List<Vector2>();
            var groups = new List<Group>();
            Group cur = null;
            foreach (var raw in File.ReadLines(path))
            {
                string line = raw.Trim();
                if (line.Length < 2 || line[0] == '#') continue;
                var t = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                switch (t[0])
                {
                    case "v": pos.Add(new Vector3(F(t[1]), F(t[2]), F(t[3])) * scale); break;
                    case "vt": uvs.Add(new Vector2(F(t[1]), t.Length > 2 ? F(t[2]) : 0f)); break;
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
                        var vi = new int[n]; var ni = new int[n]; var ti = new int[n];
                        for (int i = 0; i < n; i++)
                        {
                            var parts = t[i + 1].Split('/');
                            vi[i] = Idx(parts[0], pos.Count);
                            ti[i] = parts.Length >= 2 && parts[1].Length > 0 ? Idx(parts[1], uvs.Count) : -1;
                            ni[i] = parts.Length >= 3 && parts[2].Length > 0 ? Idx(parts[2], nor.Count) : -1;
                        }
                        for (int i = 1; i + 1 < n; i++) // Fächer: Dreiecke und Vielecke
                            foreach (int k in new[] { 0, i, i + 1 })
                            {
                                cur.P.Add(pos[vi[k]]);
                                cur.N.Add(ni[k] >= 0 ? nor[ni[k]] : Vector3.zero);
                                cur.U.Add(ti[k] >= 0 ? uvs[ti[k]] : Vector2.zero);
                            }
                        break;
                }
            }

            var lm = new LoadedModel();
            var main = new List<Group>(); var needle = new List<Group>();
            var heartGroups = new List<Group>();
            foreach (var g in groups)
            {
                if (g.P.Count == 0) continue;
                if (g.Name.Equals("herz", StringComparison.OrdinalIgnoreCase) || g.Name.Equals("gefaesse", StringComparison.OrdinalIgnoreCase) || g.Name.Equals("adern", StringComparison.OrdinalIgnoreCase))
                {
                    heartGroups.Add(g);   // v3: Herz + Gefäße + Adern pochen gemeinsam um die Mitte von "herz"
                    continue;
                }
                // eigene Teile: Spulen drehen sich, der Bildschirm bekommt ein laufendes Bild
                if (g.Name.StartsWith("spule", StringComparison.OrdinalIgnoreCase) || g.Name.Equals("bildschirm", StringComparison.OrdinalIgnoreCase))
                {
                    var st = new List<PartStyle>();
                    lm.Moving.Add((g.Name, Build(new List<Group> { g }, styles, st, lm), st));
                    continue;
                }
                (g.Name.StartsWith("nadel", StringComparison.OrdinalIgnoreCase) || g.Name.StartsWith("figur", StringComparison.OrdinalIgnoreCase) ? needle : main).Add(g);
            }
            if (heartGroups.Count > 0)
            {
                var st = new List<PartStyle>();
                lm.Moving.Add(("herz", Build(heartGroups, styles, st, lm), st));
                var hz = heartGroups.FirstOrDefault(x => x.Name.Equals("herz", StringComparison.OrdinalIgnoreCase));
                if (hz != null) { var hb = new Bounds(hz.P[0], Vector3.zero); foreach (var v in hz.P) hb.Encapsulate(v); lm.Pivots["herz"] = hb.center; }
            }
            lm.Main = Build(main, styles, lm.MainStyles, lm);
            if (needle.Count > 0) lm.Needle = Build(needle, styles, lm.NeedleStyles, lm);
            var b = lm.Main.bounds;
            if (lm.Needle != null) b.Encapsulate(lm.Needle.bounds);
            foreach (var mv in lm.Moving) b.Encapsulate(mv.Mesh.bounds);
            lm.Bounds = b;
            return lm;
        }

        private static Mesh Build(List<Group> groups, Dictionary<string, PartStyle> styles, List<PartStyle> outStyles, LoadedModel lm)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uv = new List<Vector2>();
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
                    uv.Add(g.U[i]);
                    if (g.N[i] == Vector3.zero) missingNormals = true;
                }
                subs.Add(tri);
                var st = styles.TryGetValue(g.Name, out var s) ? s : new PartStyle { Name = g.Name };
                if (st.Glow) lm.HasGlow = true;
                outStyles.Add(st);
            }
            var m = new Mesh { name = "LFSchrott" };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uv);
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

        // Darius 14.12.: alle Items 40 % größer, danach alle außer Schneemann nochmal 40 % (Modelle bleiben in Originalgröße)
        internal const float ModelScale = 1.96f;
        internal static bool GlassRefraction = true;
        // Ohne Reflexionssonden wirkt volles Metall in LC fast schwarz -> Metall gedeckelt
        internal const float MetalCap = 0.55f;
        private static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        // 1.3.17: Glas nach der Nachbearbeitung zeichnen (HDRP/Unlit, Queue AfterPostprocessTransparent).
        // Transparentes Lit-Glas wird von der Bewegungsunschärfe mit dem Hintergrund verschmiert; nach der Nachbearbeitung nicht.
        internal static bool GlassAfterPost;
        private static Shader unlit;
        private static bool unlitSearched;
        private static Material MakeGlassAfterPost(PartStyle s)
        {
            if (!unlitSearched)
            {
                unlitSearched = true;
                unlit = Shader.Find("HDRP/Unlit") ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x != null && x.name == "HDRP/Unlit");
                LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Glas nach Nachbearbeitung, Shader " + (unlit != null ? unlit.name : "FEHLT"));
            }
            if (unlit == null) return null;
            // 1.3.18: eigene Unlit-Transparent-Materialien erscheinen deckend (Shader-Variante fehlt im Spiel).
            // Deshalb ein vorhandenes durchsichtiges Unlit-Material des Spiels kopieren (wie der Schrotflinten-Trick).
            var tpl = UnlitTemplate();
            if (tpl != null)
            {
                var t = new Material(tpl) { name = "LFSchrottGlas_" + cache.Count };
                var c2 = s.Color * GlassTint; c2.a = GlassOpacity;   // 1.3.19: kaum sichtbar, dunkler (unbeleuchtet)
                foreach (var tex in new[] { "_UnlitColorMap", "_MainTex", "_EmissiveColorMap" })
                    if (t.HasProperty(tex)) t.SetTexture(tex, null);
                if (t.HasProperty("_UnlitColor")) t.SetColor("_UnlitColor", c2);
                if (t.HasProperty("_Color")) t.SetColor("_Color", c2);
                if (t.HasProperty("_EmissiveColor")) t.SetColor("_EmissiveColor", Color.black);
                t.renderQueue = 3700;
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Glas-Material {t.name} aus Vorlage {tpl.name} Queue {t.renderQueue}");
                return t;
            }
            var m = new Material(unlit) { name = "LFSchrottGlas_" + cache.Count };
            var col = s.Color; col.a = Mathf.Clamp(s.Alpha * 1.6f, 0.12f, 0.5f);   // ohne Glanzlicht etwas kräftiger
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 1f);
            if (m.HasProperty("_BlendMode")) m.SetFloat("_BlendMode", 0f);
            if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 0f);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_TransparentZWrite")) m.SetFloat("_TransparentZWrite", 0f);
            if (m.HasProperty("_CullMode")) m.SetFloat("_CullMode", 0f);
            if (m.HasProperty("_DoubleSidedEnable")) m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_BLENDMODE_ALPHA");
            m.renderQueue = 3700;   // HDRenderQueue.AfterPostprocessTransparent
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Eigener Schrott: ValidateMaterial Glas: " + e.Message); }
            if (m.renderQueue < 3600 || m.renderQueue > 3800) m.renderQueue = 3700;
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Glas-Material {m.name} Queue {m.renderQueue}");
            return m;
        }

        private static Material unlitTpl;
        private static bool unlitTplSearched;
        private static Material UnlitTemplate()
        {
            if (unlitTplSearched) return unlitTpl;
            unlitTplSearched = true;
            var all = Resources.FindObjectsOfTypeAll<Material>()
                .Where(x => x != null && x.shader != null && x.shader.name == "HDRP/Unlit" && !x.name.StartsWith("LFSchrott")
                    && (x.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") || x.renderQueue >= 3000)).ToList();
            foreach (var x in all.Take(40))
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Unlit-Transparent-Kandidat {x.name} Queue {x.renderQueue} Keywords [{string.Join(",", x.shaderKeywords)}]");
            // 1.3.19: ohne Alpha-Test (BlueFlame schnitt aus), bevorzugt einfache Partikel-Materialien
            string[] pref = { "FlameMaterial 3", "Dust", "Steam", "Smoke 1", "Ash" };
            var clean = all.Where(x => x.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && !x.IsKeywordEnabled("_ALPHATEST_ON")).ToList();
            unlitTpl = pref.Select(n => clean.FirstOrDefault(x => x.name == n)).FirstOrDefault(x => x != null)
                       ?? clean.FirstOrDefault() ?? all.FirstOrDefault(x => x.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Unlit-Vorlage " + (unlitTpl != null ? unlitTpl.name : "keine") + $" ({all.Count} Kandidaten)");
            return unlitTpl;
        }

        internal static float GlassSmooth = 0.97f;

        /// <summary>Leuchtender Umriss für die Spiegel-Scherbe: Unlit nach der Nachbearbeitung, durch Wände sichtbar (ZTest Always).</summary>
        internal static Material GhostMaterial(Color c)
        {
            var tpl = UnlitTemplate();
            if (tpl == null) return null;
            var m = new Material(tpl) { name = "LFSpiegelUmriss" };
            foreach (var tex in new[] { "_UnlitColorMap", "_MainTex", "_EmissiveColorMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            foreach (var z in new[] { "_ZTestTransparent", "_ZTestDepthEqualForOpaque", "_ZTestMode" })
                if (m.HasProperty(z)) m.SetFloat(z, (float)CompareFunction.Always);
            if (m.HasProperty("_CullMode")) m.SetFloat("_CullMode", 0f);
            if (m.HasProperty("_CullModeForward")) m.SetFloat("_CullModeForward", 0f);
            m.renderQueue = 3750;
            return m;
        }

        /// <summary>Weiches, durchsichtiges Partikel-Material (Atemwolken): Kopie eines Unlit-Materials des Spiels.</summary>
        internal static Material SmokeMaterial(Texture2D tex, Color c)
        {
            var tpl = UnlitTemplate();
            if (tpl == null) return null;
            var m = new Material(tpl) { name = "LFSchrottRauch" };
            foreach (var t in new[] { "_UnlitColorMap", "_MainTex" })
                if (m.HasProperty(t)) { m.SetTexture(t, tex); m.SetTextureScale(t, Vector2.one); m.SetTextureOffset(t, Vector2.zero); }
            if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", null);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            return m;
        }
        internal static float GlassOpacity = 0.04f, GlassTint = 0.6f;

        private static Material Make(Material template, PartStyle s)
        {
            if (s.Glass && GlassAfterPost)
            {
                string gk = "AP|" + (s.Key ?? ColorUtility.ToHtmlStringRGBA(s.Color));
                if (cache.TryGetValue(gk, out var g) && g != null) return g;
                var gm = MakeGlassAfterPost(s);
                if (gm != null) { cache[gk] = gm; return gm; }
            }
            string key = s.Key ?? (ColorUtility.ToHtmlStringRGBA(s.Color) + s.Gloss + s.Metal + s.Alpha + s.Glow);
            if (cache.TryGetValue(key, out var have) && have != null) return have;
            var m = new Material(template) { name = "LFSchrott_" + cache.Count };
            foreach (var tex in new[] { "_BaseColorMap", "_MainTex", "_NormalMap", "_MaskMap", "_EmissiveColorMap", "_DetailMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_MASKMAP"); m.DisableKeyword("_DETAIL_MAP");
            var col = s.Tex != null ? Color.white : s.Color; col.a = s.Alpha;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (s.Tex != null)
            {
                if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", s.Tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", s.Tex);
                if (m.HasProperty("_BaseColorMap_ST")) m.SetVector("_BaseColorMap_ST", new Vector4(1, 1, 0, 0));
                m.mainTextureScale = Vector2.one; m.mainTextureOffset = Vector2.zero;
            }
            float smooth = s.Glass ? GlassSmooth : Mathf.Clamp01(s.Gloss) * 0.8f, metal = s.Glass ? 0f : Mathf.Clamp01(s.Metal) * MetalCap;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (s.Mask != null && !s.Glass && m.HasProperty("_MaskMap"))
            {
                m.SetTexture("_MaskMap", s.Mask);
                m.EnableKeyword("_MASKMAP");
                foreach (var (a, b) in new[] { ("_MetallicRemapMin", 0f), ("_MetallicRemapMax", MetalCap), ("_SmoothnessRemapMin", 0f), ("_SmoothnessRemapMax", 1f), ("_AORemapMin", 0f), ("_AORemapMax", 1f) })
                    if (m.HasProperty(a)) m.SetFloat(a, b);
            }
            if (!s.Glow)
            {
                // Vorlage kann selbst leuchten (Emission) -> sonst wirkt das Item im Dunkeln so hell wie im Schiff
                if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
                if (m.HasProperty("_EmissiveColorLDR")) m.SetColor("_EmissiveColorLDR", Color.black);
                if (m.HasProperty("_EmissiveIntensity")) m.SetFloat("_EmissiveIntensity", 0f);
                if (m.HasProperty("_AlbedoAffectEmissive")) m.SetFloat("_AlbedoAffectEmissive", 0f);
                m.DisableKeyword("_EMISSION"); m.DisableKeyword("_EMISSIVE_COLOR_MAP");
            }
            if (s.Glow)
            {
                float k = (s.GlowStrength >= 0.999f ? 12f : 6f) * Mathf.Max(0f, s.GlowStrength); k *= Mathf.Max(0f, s.GlowFactor);
                var baseCol = s.Tex != null ? Color.white : s.Color;
                if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", baseCol * k);
                if (m.HasProperty("_EmissiveColorLDR")) m.SetColor("_EmissiveColorLDR", baseCol);
                if (s.Tex != null && m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", s.Tex);
                if (m.HasProperty("_EmissiveIntensity")) m.SetFloat("_EmissiveIntensity", k);
                if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
                m.EnableKeyword("_EMISSION");
                if (s.Tex != null) m.EnableKeyword("_EMISSIVE_COLOR_MAP");
            }
            if (s.Alpha < 0.99f || s.Glass)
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
                // 1.3.15: Transparentes schreibt in HDRP sonst keine Bewegungsvektoren -> Bewegungsunschärfe/TAA
                // nimmt die Bewegung des Hintergrunds, Glas "zittert" beim Laufen und Umsehen (wie früher die Waffen).
                if (m.HasProperty("_TransparentWritingMotionVec")) m.SetFloat("_TransparentWritingMotionVec", 1f);
                m.EnableKeyword("_TRANSPARENT_WRITES_MOTION_VEC");
                m.SetShaderPassEnabled("MotionVectors", true);
                if (s.Glass)
                {
                    // Glanzpunkte/Fresnel behalten, dünne Brechung
                    if (m.HasProperty("_EnableBlendModePreserveSpecularLighting")) m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                    m.EnableKeyword("_BLENDMODE_PRESERVE_SPECULAR_LIGHTING");
                    if (GlassRefraction && m.HasProperty("_RefractionModel"))
                    {
                        m.SetFloat("_RefractionModel", 3f); // Thin
                        if (m.HasProperty("_Ior")) m.SetFloat("_Ior", 1.2f);
                        if (m.HasProperty("_Thickness")) m.SetFloat("_Thickness", 0.01f);
                        m.EnableKeyword("_REFRACTION_THIN");
                    }
                }
            }
            try { UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m); }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Eigener Schrott: ValidateMaterial: " + e.Message); }
            cache[key] = m;
            return m;
        }
    }
}

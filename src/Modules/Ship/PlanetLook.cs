// Planeten-Look (EIGENE IDEE, kein Original-Mod; abgesprochen am 06.11.2026)
//
// Befund im Spiel v81 (sharedassets3, per UnityPy geprüft):
//  - Es gibt nur DREI Planeten-Modelle für alle Monde (Moon1 grau/Gasriese, Moon2 Wald, Moon3 Eis), alle mit
//    derselben Kugel aus nur 128 Eckpunkten → kantig, wirkt oval und unsauber, sobald man sie durch die Fenster sieht.
//  - Die Materialien sind fast voll "metallisch" (0,92–0,96) ohne Glanz. Im schwarzen All spiegelt Metall nichts
//    → der Planet wirkt schwarz. Dazu folgt die Weltraum-Sonne der Tageszeit des Mondes, oft sieht man die Nachtseite.
//  - Titan, Rend, Dine und Artifice teilen sich z. B. denselben Eisplaneten.
//
// Was dieses Modul macht (nur Optik, rein lokal, kein Netzwerk):
//  1. Glatte Kugel (96×48 Segmente) statt der 128-Punkte-Kugel, gleiche Größe.
//  2. Material pro Mond: eine der vier Spiel-Texturen (Eis, Wald, Oase, Gasriese) + eigene Farbe, nicht metallisch.
//  3. Wolkenschicht (im Code erzeugtes Rauschen, keine Bilddatei), pro Mond Dichte/Farbe/Tempo. Titan: dichte, schnelle Schneestürme.
//  4. Weltraum-Sonne im Orbit so gedreht, dass man die Tagseite schräg von der Seite sieht.
//  5. Leichtes Eigenleuchten, damit die Nachtseite nicht pechschwarz ist.
// Fremde Monde (Mods) bekommen nur 1, 4 und 5.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class PlanetLook
    {
        private enum Tex { Ice, Alpine, Oasis, Gas }

        private class Style
        {
            public Tex tex; public Color tint; public float clouds; public Color cloudColor; public float cloudSpeed; public bool streaks;
            public Style(Tex t, Color tint, float clouds = 0f, Color? cloudColor = null, float speed = 1f, bool streaks = false)
            { tex = t; this.tint = tint; this.clouds = clouds; this.cloudColor = cloudColor ?? Color.white; cloudSpeed = speed; this.streaks = streaks; }
        }

        // Schlüssel = Name des SelectableLevel-Assets (z. B. "TitanLevel")
        private static readonly Dictionary<string, Style> Styles = new Dictionary<string, Style>
        {
            { "ExperimentationLevel", new Style(Tex.Oasis,  new Color(0.85f, 0.72f, 0.55f), 0.25f) },
            { "AssuranceLevel",       new Style(Tex.Oasis,  new Color(0.92f, 0.58f, 0.38f), 0.30f, new Color(0.95f, 0.75f, 0.55f)) },
            { "VowLevel",             new Style(Tex.Alpine, new Color(0.62f, 0.92f, 0.62f), 0.40f) },
            { "OffenseLevel",         new Style(Tex.Oasis,  new Color(0.78f, 0.42f, 0.32f), 0.20f, new Color(0.9f, 0.7f, 0.55f)) },
            { "MarchLevel",           new Style(Tex.Alpine, new Color(0.45f, 0.72f, 0.58f), 0.65f, new Color(0.72f, 0.75f, 0.8f), 1.3f) },
            { "AdamanceLevel",        new Style(Tex.Alpine, new Color(0.75f, 0.88f, 0.52f), 0.30f) },
            { "RendLevel",            new Style(Tex.Ice,    new Color(0.85f, 0.92f, 1.00f), 0.50f, null, 1.5f, true) },
            { "DineLevel",            new Style(Tex.Ice,    new Color(0.90f, 0.90f, 0.93f), 0.55f, null, 1.2f, true) },
            { "TitanLevel",           new Style(Tex.Ice,    new Color(1.00f, 1.00f, 1.00f), 0.75f, null, 2.5f, true) },
            { "ArtificeLevel",        new Style(Tex.Oasis,  new Color(0.60f, 0.63f, 0.66f)) },
            { "EmbrionLevel",         new Style(Tex.Oasis,  new Color(0.72f, 0.50f, 0.92f)) },
            { "LiquidationLevel",     new Style(Tex.Ice,    new Color(0.50f, 0.72f, 1.00f), 0.40f) },
            { "CompanyBuildingLevel", new Style(Tex.Gas,    new Color(1.00f, 0.86f, 0.78f)) },
        };

        public enum PlanetPos { Vanilla, Tuer, Links }
        private static ConfigEntry<PlanetPos> position;
        private static ConfigEntry<float> size;
        private static ConfigEntry<bool> smooth, colors, clouds, sunFix;
        private static ConfigEntry<float> nightGlow, sunAngle;
        private static Mesh sphere;
        private static bool loggedSun;
        private static readonly Dictionary<Tex, Texture> textures = new Dictionary<Tex, Texture>();
        private static Texture2D cloudSoft, cloudStreaks;
        private static Task<Color32[][]> cloudJob;
        private const int CW = 512, CH = 256;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Planeten-Look";
            smooth = c.Bind(S, "Glatte Planeten", true, "Runde Kugel statt der kantigen 128-Punkte-Kugel des Spiels.");
            colors = c.Bind(S, "Eigene Farben pro Mond", true, "Jeder Mond bekommt eigene Farbe und Oberfläche (z. B. Titan hell und eisig).");
            clouds = c.Bind(S, "Wolken und Stürme", true, "Wolkenschicht pro Mond, auf Titan dichte Schneestürme.");
            sunFix = c.Bind(S, "Tagseite zum Schiff", true, "Dreht im Orbit die Weltraum-Sonne, damit man die beleuchtete Seite sieht.");
            sunAngle = c.Bind(S, "Sonnen-Winkel", 55f, new ConfigDescription("Wie schräg die Sonne von der Seite kommt (0 = voll beleuchtet, 90 = halb).", new AcceptableValueRange<float>(0f, 90f)));
            nightGlow = c.Bind(S, "Planeten-Grundhelligkeit", 0.35f, new ConfigDescription("Eigenleuchten der Planeten-Oberfläche, damit sie im dunklen All erkennbar bleibt (0 = aus, 1 = sehr hell).", new AcceptableValueRange<float>(0f, 1f)));
            position = c.Bind(S, "Planet-Position", PlanetPos.Tuer, "Wo der Planet im Orbit steht: Vanilla = wie im Spiel (schräg unter/hinter dem Schiff, durch kein Fenster gut sichtbar), Tuer = vor dem Türfenster, Links = vor dem linken Fenster.");
            size = c.Bind(S, "Planet-Größe (Grad)", 12f, new ConfigDescription("Wie groß der Planet vom Schiff aus erscheint, als Winkel-Radius in Grad (10 = kleine Kugel, 20 = groß, 35 = füllt fast das Türfenster). Gilt nicht bei Planet-Position Vanilla.", new AcceptableValueRange<float>(4f, 40f)));

            cloudJob = Task.Run(() => new[] { MakeClouds(false), MakeClouds(true) });
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "ChangePlanet"), postfix: new HarmonyMethod(typeof(PlanetLook), nameof(AfterChangePlanet)));
            // 0.44: Änderungen im Menü wirken sofort am aktuellen Planeten
            Menu.Live.On(S, Reapply);
            LethalFlowPlugin.Log.LogInfo("Planeten-Look: aktiv.");
        }

        public static void AfterChangePlanet(StartOfRound __instance)
        {
            try { Apply(__instance); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Planeten-Look: " + e); }
        }

        private static void Reapply()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.currentPlanetPrefab == null) return;
            if (position.Value == PlanetPos.Vanilla && containerOwner == sor && sor.planetContainer != null)
            {
                // zurück an die Spiel-Position
                sor.planetContainer.localScale = originalScale.Value;
                sor.planetContainer.position = originalContainer.Value;
                followBox = null; HasPlanetDir = false;
            }
            Apply(sor);
        }

        // Original-Mesh und -Material jeder Kugel, damit ein erneutes Anwenden (Menü) vom Spiel-Zustand ausgeht
        private class Orig : MonoBehaviour { public Mesh mesh; public Material mat; }

        private static void Apply(StartOfRound sor)
        {
            var planet = sor.currentPlanetPrefab;
            if (planet == null || sor.currentLevel == null) return;
            // 0.44: Reste eines früheren Anwendens entfernen (Wolken, eigene Material-Kopien)
            foreach (var t in planet.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == "LethalFlow Wolken") UnityEngine.Object.Destroy(t.gameObject);
            var oldClean = planet.GetComponent<Cleanup>();
            if (oldClean != null) { foreach (var m in oldClean.mats) if (m != null) UnityEngine.Object.Destroy(m); oldClean.mats.Clear(); }
            if (textures.Count == 0) CollectTextures(sor);
            string key = sor.currentLevel.name;
            Styles.TryGetValue(key, out var style);

            MeshRenderer main = null;
            GlowMats.Clear();
            foreach (var mf in planet.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name == "LethalFlow Wolken") continue;   // alte Wolken (werden erst am Frame-Ende zerstört)
                var mr = mf.GetComponent<MeshRenderer>();
                var orig = mf.GetComponent<Orig>();
                if (orig == null)
                {
                    if (mr == null || mf.sharedMesh == null || !mf.sharedMesh.name.StartsWith("Sphere")) continue;
                    orig = mf.gameObject.AddComponent<Orig>(); orig.mesh = mf.sharedMesh; orig.mat = mr.sharedMaterial;
                }
                mf.sharedMesh = smooth.Value ? Sphere() : orig.mesh;
                if (mf.transform == planet.transform) main = mr;
                // 0.12.2: der kleine Begleitmond (Kind "Moon") bekam sonst das alte, spiegelnde Material.
                // Jetzt: Kopie des Planeten-Materials, graue Gestein-Textur.
                bool isMain = mf.transform == planet.transform;
                var mainOrig = main != null ? main.GetComponent<Orig>() : null;
                var mat = new Material(!isMain && mainOrig != null ? mainOrig.mat : orig.mat);
                if (!isMain && colors.Value && textures.TryGetValue(Tex.Ice, out var rock))
                {
                    mat.SetTexture("_BaseColorMap", rock);
                    mat.SetColor("_BaseColor", new Color(0.5f, 0.48f, 0.46f));
                }
                if (isMain && colors.Value && style != null && textures.TryGetValue(style.tex, out var tex))
                {
                    mat.SetTexture("_BaseColorMap", tex);
                    mat.SetColor("_BaseColor", style.tint);
                }
                mat.SetFloat("_Metallic", 0f);
                mat.SetFloat("_Smoothness", 0.15f);
                ApplyGlow(mat);
                mr.sharedMaterial = mat;
                Track(planet, mat);
            }
            if (main == null) return;

            if (clouds.Value && style != null && style.clouds > 0f) AddClouds(main, style);
            MovePlanet(sor, main);
            if (sunFix.Value) EnsureSun(sor, main.transform);
            LethalFlowPlugin.Log.LogInfo($"Planeten-Look: {key} ({(style != null ? style.tex.ToString() : "fremder Mond")}){(style != null && style.clouds > 0f && clouds.Value ? ", Wolken " + style.clouds.ToString("0.00") : "")}.");
        }

        private static void CollectTextures(StartOfRound sor)
        {
            foreach (var lvl in sor.levels)
            {
                if (lvl == null || lvl.planetPrefab == null) continue;
                foreach (var r in lvl.planetPrefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = r.sharedMaterial;
                    if (m == null || !m.HasProperty("_BaseColorMap")) continue;
                    var t = m.GetTexture("_BaseColorMap");
                    if (t == null) continue;
                    string n = t.name.ToLowerInvariant();
                    Tex? k = n.StartsWith("ice") ? Tex.Ice : n.StartsWith("alpine") ? Tex.Alpine : n.StartsWith("oasis") ? Tex.Oasis : n.StartsWith("gas") ? Tex.Gas : (Tex?)null;
                    // größte Version behalten (die Oase gibt es als 512er und als Normalmap)
                    if (k.HasValue && (!textures.TryGetValue(k.Value, out var old) || old.width < t.width)) textures[k.Value] = t;
                }
            }
            LethalFlowPlugin.Log.LogInfo($"Planeten-Look: {textures.Count} Planeten-Texturen gefunden ({string.Join(", ", textures.Keys)}).");
        }

        // 0.12.1: Eigenleuchten mit der Planeten-Textur und OHNE Belichtungs-Anpassung (_EmissiveExposureWeight 0).
        // Test 06.11.: mit 0.12.0 waren die Planeten fast schwarz – im All gibt es kaum Umgebungslicht, und die
        // Belichtung der Kamera macht kleine Leuchtwerte unsichtbar. So bleibt die Textur immer erkennbar.
        private static void ApplyGlow(Material mat)
        {
            if (nightGlow.Value <= 0f) return;
            Color baseCol = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
            var tex = mat.HasProperty("_BaseColorMap") ? mat.GetTexture("_BaseColorMap") : null;
            if (tex != null && mat.HasProperty("_EmissiveColorMap")) mat.SetTexture("_EmissiveColorMap", tex);
            if (mat.HasProperty("_EmissiveExposureWeight")) mat.SetFloat("_EmissiveExposureWeight", 0f);
            if (mat.HasProperty("_UseEmissiveIntensity")) mat.SetFloat("_UseEmissiveIntensity", 0f);
            var c = baseCol * nightGlow.Value; c.a = 1f;
            HDMaterial.SetEmissiveColor(mat, c);
            GlowMats.Add((mat, c));
            HDMaterial.ValidateMaterial(mat);
        }

        // ---------- Wolken ----------

        private static void AddClouds(MeshRenderer planet, Style style)
        {
            var tex = CloudTexture(style.streaks);
            if (tex == null) return;
            var go = new GameObject("LethalFlow Wolken");
            go.transform.SetParent(planet.transform, false);
            go.transform.localScale = Vector3.one * 1.025f;
            go.AddComponent<MeshFilter>().sharedMesh = Sphere();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mat = new Material(planet.sharedMaterial);
            mat.SetTexture("_BaseColorMap", tex);
            if (mat.HasProperty("_NormalMap")) mat.SetTexture("_NormalMap", null);
            var col = style.cloudColor; col.a = Mathf.Clamp01(style.clouds * 1.3f);
            mat.SetColor("_BaseColor", col);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0f);
            if (mat.HasProperty("_EmissiveColorMap")) mat.SetTexture("_EmissiveColorMap", null);
            if (mat.HasProperty("_EmissiveExposureWeight")) mat.SetFloat("_EmissiveExposureWeight", 0f);
            var glow = style.cloudColor * (nightGlow.Value * 0.8f); glow.a = 1f;
            HDMaterial.SetEmissiveColor(mat, glow);
            HDMaterial.SetSurfaceType(mat, true);
            mr.sharedMaterial = mat;
            Track(planet.gameObject, mat);
            var spin = go.AddComponent<Spin>();
            spin.degreesPerSecond = 1.2f * style.cloudSpeed;
        }

        // Eigene Material-Kopien wieder freigeben, wenn das Spiel den Planeten beim Mondwechsel zerstört
        private static void Track(GameObject planet, Material m)
        {
            var c = planet.GetComponent<Cleanup>() ?? planet.AddComponent<Cleanup>();
            c.mats.Add(m);
        }

        private class Cleanup : MonoBehaviour
        {
            public readonly List<Material> mats = new List<Material>();
            private void OnDestroy() { foreach (var m in mats) if (m != null) Object.Destroy(m); }
        }

        private class Spin : MonoBehaviour
        {
            public float degreesPerSecond;
            private void Update() => transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.Self);
        }

        private static Texture2D CloudTexture(bool streaks)
        {
            if (cloudSoft == null)
            {
                if (cloudJob == null || !cloudJob.IsCompleted) { LethalFlowPlugin.Log.LogWarning("Planeten-Look: Wolken noch nicht fertig berechnet."); return null; }
                cloudSoft = ToTexture(cloudJob.Result[0], "LethalFlow Wolken weich");
                cloudStreaks = ToTexture(cloudJob.Result[1], "LethalFlow Wolken Sturm");
                cloudJob = null;
            }
            return streaks ? cloudStreaks : cloudSoft;
        }

        private static Texture2D ToTexture(Color32[] px, string name)
        {
            var t = new Texture2D(CW, CH, TextureFormat.RGBA32, true) { name = name, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        // Nahtloses Rauschen auf der Kugel (Abtastung in 3D, damit es keine Kante und keine Pol-Verzerrung gibt)
        private static Color32[] MakeClouds(bool streaks)
        {
            var px = new Color32[CW * CH];
            for (int y = 0; y < CH; y++)
            {
                float lat = (y + 0.5f) / CH * Mathf.PI - Mathf.PI / 2f;
                float cy = Mathf.Sin(lat), cr = Mathf.Cos(lat);
                for (int x = 0; x < CW; x++)
                {
                    float lon = (x + 0.5f) / CW * Mathf.PI * 2f;
                    float px3 = Mathf.Cos(lon) * cr, pz3 = Mathf.Sin(lon) * cr, py3 = cy;
                    float n;
                    if (streaks)
                    {
                        // Stürme: in Breitenrichtung gestreckt, leicht verwirbelt
                        float warp = Fbm(px3 * 2f, py3 * 2f, pz3 * 2f, 3) * 0.6f;
                        n = Fbm(px3 * 2.5f + warp, py3 * 11f, pz3 * 2.5f + warp, 5);
                    }
                    else n = Fbm(px3 * 3f, py3 * 3f, pz3 * 3f, 5);
                    float a = Mathf.Clamp01((n - 0.42f) * 2.6f);
                    byte b = (byte)(a * 255f);
                    px[y * CW + x] = new Color32(255, 255, 255, b);
                }
            }
            return px;
        }

        private static float Fbm(float x, float y, float z, int oct)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < oct; i++) { sum += amp * Noise(x, y, z); norm += amp; x *= 2.03f; y *= 2.03f; z *= 2.03f; amp *= 0.5f; }
            return sum / norm;
        }

        private static float Noise(float x, float y, float z)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
            float xf = x - xi, yf = y - yi, zf = z - zi;
            float u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf), w = zf * zf * (3 - 2 * zf);
            float L(float a, float b, float t) => a + (b - a) * t;
            return L(L(L(H(xi, yi, zi), H(xi + 1, yi, zi), u), L(H(xi, yi + 1, zi), H(xi + 1, yi + 1, zi), u), v),
                     L(L(H(xi, yi, zi + 1), H(xi + 1, yi, zi + 1), u), L(H(xi, yi + 1, zi + 1), H(xi + 1, yi + 1, zi + 1), u), v), w);
        }

        private static float H(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        // ---------- Kugel ----------

        private static Mesh Sphere()
        {
            if (sphere != null) return sphere;
            const int lonSeg = 96, latSeg = 48;
            var verts = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            for (int la = 0; la <= latSeg; la++)
            {
                float v = (float)la / latSeg, theta = v * Mathf.PI;
                for (int lo = 0; lo <= lonSeg; lo++)
                {
                    float u = (float)lo / lonSeg, phi = u * Mathf.PI * 2f;
                    var n = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), -Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    verts.Add(n); normals.Add(n); uvs.Add(new Vector2(1f - u, v));
                }
            }
            for (int la = 0; la < latSeg; la++)
                for (int lo = 0; lo < lonSeg; lo++)
                {
                    int a = la * (lonSeg + 1) + lo, b = a + lonSeg + 1;
                    tris.Add(a); tris.Add(b); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
                }
            sphere = new Mesh { name = "LethalFlow Planet" };
            sphere.SetVertices(verts); sphere.SetNormals(normals); sphere.SetUVs(0, uvs); sphere.SetTriangles(tris, 0);
            sphere.RecalculateTangents();
            sphere.RecalculateBounds();
            return sphere;
        }

        // ---------- Position ----------

        // 0.12.1: Der Planet steht im Spiel schräg unter/hinter dem Schiff (Richtung −0,69/−0,39/−0,57), weil es
        // ohne Fenster egal war. Test 06.11.: durch kein Fenster sichtbar. Gleicher Abstand, nur andere Richtung.
        private static Vector3? originalContainer;
        private static StartOfRound containerOwner;
        private static Vector3? originalScale;

        // 0.12.3: Größe über den Sicht-Winkel statt über einen Faktor. Test 0.12.2: selbst mit Faktor 0,45 füllte
        // der Planet die Tür (der Planeten-Container ist im Spiel riesig skaliert). Jetzt wird gemessen:
        // Abstand Schiff→Planetenmitte und Planeten-Radius, dann so skaliert, dass der Radius genau
        // "Planet-Größe (Grad)" erscheint. Abstand bleibt wie im Spiel (keine Probleme mit der Sichtweite).
        // 0.40: Draußen auf dem Laufsteg merkte man, dass der Planet nah ist – beim Entlanglaufen
        // verschob er sich gegen das Schiff. Jetzt wird er vor jedem Bild der Spielerkamera um deren Abstand zum
        // Schiff mitverschoben: er steht dann immer in derselben Richtung und gleich groß, wie ein sehr ferner Himmelskörper.
        // Andere Kameras (Drohnen-Ansicht, Radar) sehen ihn an der normalen Stelle.
        // 0.42.2: Planet-/Mond-Materialien mit ihrem Grund-Eigenleuchten (SkyGlow färbt sie drinnen ein)
        internal static readonly List<(Material mat, Color glow)> GlowMats = new List<(Material, Color)>();
        internal static Vector3 PlanetDir;
        internal static float PlanetAngle;
        internal static bool HasPlanetDir;
        private static Transform followBox;
        private static Vector3 followBase, followAnchor;
        private static bool followHooked;

        private static void FollowCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
        {
            try
            {
                if (followBox == null || position.Value == PlanetPos.Vanilla) return;
                var sor = StartOfRound.Instance;
                if (sor == null || !sor.inShipPhase || sor.planetContainer != followBox) return;
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                bool playerCam = c == sor.activeCamera || (me != null && c == me.gameplayCamera);
                followBox.position = playerCam ? followBase + (c.transform.position - followAnchor) : followBase;
            }
            catch { }
        }

        private static void MovePlanet(StartOfRound sor, MeshRenderer main)
        {
            var box = sor.planetContainer;
            if (box == null || position.Value == PlanetPos.Vanilla) return;
            if (containerOwner != sor) { containerOwner = sor; originalContainer = box.position; originalScale = box.localScale; }
            box.localScale = originalScale.Value;
            Vector3 ship = sor.elevatorTransform.position;
            float dist = (originalContainer.Value - ship).magnitude;
            Vector3 local = position.Value == PlanetPos.Links ? new Vector3(0.93f, -0.20f, -0.30f) : new Vector3(-0.95f, -0.12f, -0.29f);
            Vector3 dir = sor.elevatorTransform.TransformDirection(local.normalized);

            var mf = main.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) { box.position = ship + dir * dist; return; }
            Vector3 ext = mf.sharedMesh.bounds.extents;
            Vector3 ls = main.transform.lossyScale;
            float radius = Mathf.Max(ext.x * Mathf.Abs(ls.x), ext.y * Mathf.Abs(ls.y), ext.z * Mathf.Abs(ls.z));
            float wanted = dist * Mathf.Tan(size.Value * Mathf.Deg2Rad);
            float factor = radius > 0.01f ? wanted / radius : 1f;
            box.localScale = originalScale.Value * factor;
            // Planetenmitte genau auf den Strahl setzen (der Planet sitzt nicht immer im Ursprung des Containers)
            Vector3 center = main.transform.TransformPoint(mf.sharedMesh.bounds.center);
            box.position += ship + dir * dist - center;
            // 0.40: Planet "unendlich weit weg": er wandert mit der Spielerkamera mit (keine Parallaxe), siehe FollowCamera
            followBase = box.position; followAnchor = ship; followBox = box;
            PlanetDir = dir; PlanetAngle = size.Value; HasPlanetDir = true;   // für SpaceSky (Sonne hinter dem Planeten)
            SkyGlow.TagPlanet(sor, box, ship + dir * dist, wanted);
            // 0.40.2: Das Mitwandern sah für HDRP wie eine schnelle Eigenbewegung aus → Bewegungsunschärfe (Testmeldung:
            // Planet sehr unscharf). Nur noch Kamera-Bewegung zählt, wie bei einem Himmelskörper.
            foreach (var r in box.GetComponentsInChildren<Renderer>(true)) r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            if (!followHooked) { followHooked = true; UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += FollowCamera; }
            LethalFlowPlugin.Log.LogInfo($"Planeten-Look: Planet {dist:0} m entfernt, Radius {radius:0.0} → {wanted:0.0} m ({size.Value:0}°).");
        }

        // ---------- Sonne ----------

        private static void EnsureSun(StartOfRound sor, Transform planet)
        {
            if (sor.outerSpaceSunAnimator == null) return;
            var keeper = sor.outerSpaceSunAnimator.GetComponent<SunKeeper>() ?? sor.outerSpaceSunAnimator.gameObject.AddComponent<SunKeeper>();
            keeper.planet = planet;
            keeper.lights = sor.outerSpaceSunAnimator.GetComponentsInChildren<Light>(true);
            if (!loggedSun) { loggedSun = true; LethalFlowPlugin.Log.LogInfo($"Planeten-Look: Weltraum-Sonne hat {keeper.lights.Length} Licht(er): {string.Join(", ", Array.ConvertAll(keeper.lights, l => $"{l.name}/{l.type}/aktiv={l.isActiveAndEnabled}/Stärke={l.intensity:0.##}"))}, Objekt aktiv={sor.outerSpaceSunAnimator.gameObject.activeInHierarchy}."); }
        }

        // Läuft nach dem Animator (LateUpdate): richtet das Sonnenlicht so aus, dass es von hinten-seitlich am Schiff vorbei auf den Planeten fällt
        private class SunKeeper : MonoBehaviour
        {
            public Transform planet;
            public Light[] lights;

            private void LateUpdate()
            {
                if (planet == null || lights == null || !sunFix.Value) return;
                var sor = StartOfRound.Instance;
                if (sor == null || (!sor.inShipPhase && sor.shipHasLanded)) return;   // gelandet: Vanilla-Sonne
                Vector3 ship = sor.elevatorTransform.position;
                Vector3 toPlanet = planet.position - ship;
                if (toPlanet.sqrMagnitude < 1f) return;
                var dir = Quaternion.AngleAxis(sunAngle.Value, Vector3.up) * toPlanet.normalized;
                var rot = Quaternion.LookRotation(dir);
                foreach (var l in lights) if (l != null && l.type == LightType.Directional) l.transform.rotation = rot;
            }
        }
    }
}

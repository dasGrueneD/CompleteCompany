// Licht vom Himmel (08.11.2026): Im Orbit färben die rote und die lila Milchstraße des
// Weltraum-Himmels (HDRI aus den Schiffsfenstern) das Schiff und die Spieler von ihrer Seite ein.
//
// Nur im Orbit, nur mit HDRI-Himmel und nur solange DEINE Kamera außerhalb des Schiffsraums ist (drinnen bleibt alles wie
// gewohnt – auch nichts schimmert durch die Wände): zwei farbige Richtungslichter ohne Schatten (günstig). Richtung und
// Farbe werden EINMAL aus dem Himmelsbild gelesen (Würfel-Textur per GPU klein gerechnet, Graphics.ConvertTexture –
// CopyTexture geht bei Crunch-Texturen nicht), danach folgen sie jedes Frame der Himmelsdrehung.
// (0.39.0 hatte zusätzlich ein verstärktes Umgebungslicht per IndirectLightingController – wirkte im Test nicht, entfernt.)
// Nur lokal, kein Netzwerk. Einstellungen in [Licht vom Himmel].

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class SkyGlow
    {
        private static ConfigEntry<float> lightStrength;
        // Für AutoTest: überschreibt den Config-Wert, wenn >= 0
        internal static float TestLight = -1f;

        private static GameObject root;
        private static Light redLight, purpleLight;
        private static HDAdditionalLightData redHd, purpleHd;
        private static Vector3 redDir, purpleDir;    // Richtung ZUM Leuchten im Himmelsbild (ohne Drehung)
        private static Color redCol = new Color(1f, 0.25f, 0.2f), purpleCol = new Color(0.65f, 0.3f, 1f);
        private static bool sampled, sampleFailed;
        private static Texture sampledFrom;
        private static float weight;

        internal static void Install()
        {
            const string S = "Licht vom Himmel";
            var c = LethalFlowPlugin.Cfg;
            lightStrength = c.Bind(S, "Stärke", 5f, new ConfigDescription("Wie stark die rote und die lila Milchstraße das Schiff und die Spieler von außen einfärben (0 = aus). Nur für dich.", new AcceptableValueRange<float>(0f, 15f)));
            LethalFlowPlugin.H.Patch(HarmonyLib.AccessTools.Method(typeof(StartOfRound), "LateUpdate"), postfix: new HarmonyLib.HarmonyMethod(typeof(SkyGlow), nameof(AfterLateUpdate)));
        }

        public static void AfterLateUpdate(StartOfRound __instance)
        {
            try { Tick(__instance); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Licht vom Himmel: " + e); sampleFailed = true; Off(); }
        }

        private static void Tick(StartOfRound sor)
        {
            var hdri = ShipWindows.ActiveHdri;
            bool orbit = sor.inShipPhase && !sor.shipDoorsEnabled;
            Camera cam = sor.activeCamera != null ? sor.activeCamera : (GameNetworkManager.Instance?.localPlayerController?.gameplayCamera);
            // 0.40.2: kein hartes An/Aus an der Kante des Schiffsraums mehr (die Kante verläuft nicht entlang
            // der Wand, z. B. in der Nische am Laufsteg ging das Licht aus). Innenraum seitlich um 0,8 m verkleinert, ab dort
            // fährt das Licht mit dem Abstand über 4 m sanft hoch.
            float outside = 0f;
            if (cam != null && sor.shipInnerRoomBounds != null)
            {
                var b = sor.shipInnerRoomBounds.bounds;
                b.SetMinMax(b.min + new Vector3(0.8f, 0f, 0.8f), b.max - new Vector3(0.8f, 0f, 0.8f));
                float d = Mathf.Sqrt(b.SqrDistance(cam.transform.position));
                outside = Mathf.SmoothStep(0f, 1f, d / 4f);
            }
            float target = hdri != null && orbit ? outside : 0f;
            if (TestWeight >= 0f) { target = TestWeight; weight = TestWeight; }
            weight = Mathf.MoveTowards(weight, target, Time.deltaTime * 0.8f);
            // 0.42.0: Planet behält die Farbe von draußen immer (eigene Lichtebene, nur der Planet)
            planetW = Mathf.MoveTowards(planetW, hdri != null && orbit && LayersOk() ? 1f : 0f, Time.deltaTime * 0.8f);
            bool shellWanted = hdri != null && orbit && !LayersOk() && PlanetLook.GlowMats.Count > 0;
            if (weight <= 0f && planetW <= 0f && !shellWanted) { Off(); TintPlanet(0f, 0f); return; }

            if (root == null) Build(sor);
            if (!root.activeSelf) root.SetActive(true);

            float ls = TestLight >= 0f ? TestLight : lightStrength.Value;
            if (hdri.hdriSky.value != sampledFrom) { sampled = false; sampleFailed = false; }
            if (!sampled && !sampleFailed && ls > 0f) Sample(hdri.hdriSky.value);
            bool lightsActive = ls > 0f && sampled;
            redLight.enabled = lightsActive && weight > 0f; purpleLight.enabled = lightsActive && weight > 0f;
            bool planetActive = lightsActive && planetW > 0f && planetRed != null;
            if (planetRed != null) { planetRed.enabled = planetActive; planetPurple.enabled = planetActive; }
            if (lightsActive)
            {
                float r = hdri.rotation.value * Mathf.Deg2Rad;
                SetLight(redLight, redHd, Rotate(redDir, r), redCol, ls * weight);
                SetLight(purpleLight, purpleHd, Rotate(purpleDir, r), purpleCol, ls * weight);
                TintPlanet(r, shellWanted ? ls * (1f - weight) : 0f);
                if (planetActive)
                {
                    SetLight(planetRed, planetRedHd, Rotate(redDir, r), redCol, ls * planetW);
                    SetLight(planetPurple, planetPurpleHd, Rotate(purpleDir, r), purpleCol, ls * planetW);
                }
            }
        }

        // Umkehrung der HDRP-HDRI-Drehung (HDRISkyRenderer: phi = -rotation, RotationUp)
        private static Vector3 Rotate(Vector3 d, float r)
        {
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector3(d.x * c + d.z * s, d.y, d.z * c - d.x * s);
        }

        private static void SetLight(Light l, HDAdditionalLightData hd, Vector3 dirToGlow, Color col, float strength)
        {
            l.transform.rotation = Quaternion.LookRotation(-dirToGlow, Vector3.up);
            l.color = col;
            hd.intensity = 2f * strength;   // Lux, sehr sanft (Orbit ist dunkel)
        }

        private static void Build(StartOfRound sor)
        {
            root = new GameObject("LethalFlow_SkyGlow");
            Object.DontDestroyOnLoad(root);
            redLight = MakeLight("Rot", out redHd);
            purpleLight = MakeLight("Lila", out purpleHd);
            if (LayersOk())
            {
                planetRed = MakeLight("Planet_Rot", out planetRedHd);
                planetPurple = MakeLight("Planet_Lila", out planetPurpleHd);
                planetRed.renderingLayerMask = PlanetLayer; planetPurple.renderingLayerMask = PlanetLayer;
                redLight.renderingLayerMask = AllButPlanet; purpleLight.renderingLayerMask = AllButPlanet;
            }
        }

        // ---------- Planet-Lichtebene (0.42.0: Planet immer in der Farbe von draußen) ----------
        // Der Planet bekommt eine eigene HDRP-Lichtebene (Bit 7). Die Schiffslichter (Rot/Lila) treffen ihn nicht mehr,
        // dafür zwei eigene Planet-Lichter, die im Orbit immer voll an sind – egal ob man drinnen oder draußen ist.
        // Die Weltraum-Sonne bekommt Bit 7 dazu, damit sie den Planeten weiter beleuchtet.
        private const int PlanetLayer = 1 << 7;
        private const int AllButPlanet = 0xFF & ~PlanetLayer;
        private static Light planetRed, planetPurple;
        private static HDAdditionalLightData planetRedHd, planetPurpleHd;
        private static float planetW;
        private static int layersOk = -1;

        private static bool LayersOk()
        {
            if (layersOk < 0)
            {
                bool ok = false;
                try
                {
                    var asset = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
                    ok = asset != null && asset.currentPlatformRenderPipelineSettings.supportLightLayers;
                }
                catch { }
                layersOk = ok ? 1 : 0;
                LethalFlowPlugin.Log.LogInfo("Licht vom Himmel: Lichtebenen " + (ok ? "verfügbar – Planet behält seine Farbe auch von drinnen." : "NICHT verfügbar – Planet nur von draußen gefärbt."));
            }
            return layersOk == 1;
        }

        // Von PlanetLook nach jedem Planeten-Aufbau aufgerufen (Mitte und Radius in Welt-Einheiten)
        internal static void TagPlanet(StartOfRound sor, Transform box, Vector3 center, float radius)
        {
            try
            {
                if (box == null) return;
                if (LayersOk())
                {
                    int n = 0;
                    foreach (var r in box.GetComponentsInChildren<Renderer>(true)) { r.renderingLayerMask = PlanetLayer; n++; }
                    if (sor.outerSpaceSunAnimator != null)
                        foreach (var l in sor.outerSpaceSunAnimator.GetComponentsInChildren<Light>(true)) l.renderingLayerMask |= PlanetLayer;
                    LethalFlowPlugin.Log.LogInfo($"Licht vom Himmel: Planet auf eigener Lichtebene ({n} Teile).");
                    return;
                }
                // 0.42.2: keine Hülle mehr (sah grau aus) – der Planet wird über sein eigenes Leuchten eingefärbt, siehe TintPlanet
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Licht vom Himmel: Planet-Farbe: " + e.Message); }
        }

        // ---------- Planet-Farbhülle (0.42.1) ----------
        // Ohne Lichtebenen (im Spiel aus) färben wir den Planeten mit einer hauchdünnen, leuchtenden Hülle ein: ihr Muster
        // ist genau das, was das rote und das lila Licht auf einer Kugel machen würden (aus denselben Richtungen).
        // Sie ist nur sichtbar, solange die echten Lichter aus sind (drinnen) und blendet im selben Maß über.
        private static GameObject shell;
        private static Material shellMat;
        private static Texture2D shellTex;
        private static float shellRot = float.NaN;
        internal static float TestWeight = -1f;   // AutoTest: erzwingt das Licht-Gewicht (0 = wie drinnen)

        private static void MakeShell(Transform box, Vector3 center, float radius)
        {
            if (shell != null) Object.Destroy(shell);
            shell = new GameObject("LethalFlow_PlanetFarbe");
            shell.transform.SetParent(box, true);
            shell.transform.position = center;
            shell.transform.rotation = Quaternion.identity;
            var ls = box.lossyScale;
            float d = radius * 2f * 1.025f;
            shell.transform.localScale = new Vector3(d / ls.x, d / ls.y, d / ls.z);
            shell.AddComponent<MeshFilter>().sharedMesh = LatLongSphere();
            var mr = shell.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            if (shellTex == null) shellTex = new Texture2D(64, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LF Planet-Farbe" };
            if (shellMat == null) shellMat = SpaceSky.Glow("Planet-Farbe", shellTex);
            if (shellMat.HasProperty("_DoubleSidedEnable")) { shellMat.SetFloat("_DoubleSidedEnable", 1f); HDMaterial.ValidateMaterial(shellMat); }
            mr.sharedMaterial = shellMat;
            shellRot = float.NaN;
            shell.SetActive(false);
            LethalFlowPlugin.Log.LogInfo($"Licht vom Himmel: Planet-Farbhülle gebaut (Radius {radius:0.0} m).");
        }

        private static void UpdateShell(float rotRad, float strength, float vis)
        {
            if (shell == null) return;
            bool on = vis > 0.001f && strength > 0f && sampled;
            if (shell.activeSelf != on) shell.SetActive(on);
            if (!on) return;
            if (float.IsNaN(shellRot) || Mathf.Abs(Mathf.DeltaAngle(shellRot * Mathf.Rad2Deg, rotRad * Mathf.Rad2Deg)) > 1f)
            {
                shellRot = rotRad;
                Vector3 rd = Rotate(redDir, rotRad), pd = Rotate(purpleDir, rotRad);
                var px = new Color32[64 * 32];
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        Vector3 n = LatLong((x + 0.5f) / 64f, (y + 0.5f) / 32f);
                        Color c = redCol * Mathf.Max(0f, Vector3.Dot(n, rd)) + purpleCol * Mathf.Max(0f, Vector3.Dot(n, pd));
                        float a = Mathf.Clamp01(Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
                        px[y * 64 + x] = new Color32((byte)(Mathf.Clamp01(c.r) * 255), (byte)(Mathf.Clamp01(c.g) * 255), (byte)(Mathf.Clamp01(c.b) * 255), (byte)(a * 255));
                    }
                shellTex.SetPixels32(px);
                shellTex.Apply(false, false);
            }
            // Alpha (über _BaseColor) blendet die Hülle ein, das Eigenleuchten liefert die Farbe
            shellMat.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0.45f * vis));
            SpaceSky.SetGlow(shellMat, Color.white, 0.12f * strength * vis);
        }

        // 0.42.2: Drinnen (echte Lichter aus) bekommt der Planet die Farbe der Lichter in sein Eigenleuchten gemischt:
        // Leuchten = Grundleuchten + Lichtfarbe × (wie viel der sichtbaren Seite das Licht trifft) × Stärke.
        // Wirkt wie die Lichter (Textur × Farbe), nur ohne Hell-Dunkel-Verlauf über die Kugel.
        private static float lastTint = -1f;
        private static Material lastTintMat;
        private static void TintPlanet(float rotRad, float amount)
        {
            var first = PlanetLook.GlowMats.Count > 0 ? PlanetLook.GlowMats[0].mat : null;
            if (first == lastTintMat && Mathf.Abs(amount - lastTint) < 0.01f && amount > 0f == lastTint > 0f) return;
            lastTint = amount; lastTintMat = first;
            Color add = Color.black;
            if (amount > 0f && sampled && PlanetLook.HasPlanetDir)
            {
                Vector3 toViewer = -PlanetLook.PlanetDir;
                float cr = 0.5f * (1f + Vector3.Dot(Rotate(redDir, rotRad), toViewer));
                float cp = 0.5f * (1f + Vector3.Dot(Rotate(purpleDir, rotRad), toViewer));
                add = (redCol * cr + purpleCol * cp) * (TintK * amount);
            }
            foreach (var (m, g) in PlanetLook.GlowMats)
            {
                if (m == null) continue;
                var c = new Color(g.r + add.r, g.g + add.g, g.b + add.b, 1f);
                HDMaterial.SetEmissiveColor(m, c);
            }
        }
        internal static float TintK = 0.09f;   // AutoTest kann nachjustieren

        private static Vector3 LatLong(float u, float v)
        {
            float lon = u * Mathf.PI * 2f, lat = (v - 0.5f) * Mathf.PI;
            return new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
        }

        private static Mesh sphereMesh;
        private static Mesh LatLongSphere()
        {
            if (sphereMesh != null) return sphereMesh;
            const int W = 48, H = 24;
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= H; i++)
                for (int j = 0; j <= W; j++)
                {
                    Vector3 n = LatLong(j / (float)W, i / (float)H);
                    v.Add(n * 0.5f); nrm.Add(n); uv.Add(new Vector2(j / (float)W, i / (float)H));
                }
            for (int i = 0; i < H; i++)
                for (int j = 0; j < W; j++)
                {
                    int a = i * (W + 1) + j, b = a + W + 1;
                    // Unity: im Uhrzeigersinn von außen gesehen = Vorderseite
                    t.Add(a); t.Add(a + 1); t.Add(b);
                    t.Add(a + 1); t.Add(b + 1); t.Add(b);
                }
            sphereMesh = new Mesh { name = "LF Planet-Farbe Kugel" };
            sphereMesh.SetVertices(v); sphereMesh.SetNormals(nrm); sphereMesh.SetUVs(0, uv); sphereMesh.SetTriangles(t, 0);
            sphereMesh.RecalculateBounds();
            return sphereMesh;
        }

        private static Light MakeLight(string name, out HDAdditionalLightData hd)
        {
            var go = new GameObject("LethalFlow_SkyGlow_" + name);
            go.transform.SetParent(root.transform, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.shadows = LightShadows.None;
            hd = go.AddComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = false;
            hd.EnableShadows(false);
            hd.intensity = 0f;
            l.enabled = false;
            return l;
        }

        private static void Off()
        {
            if (root != null && root.activeSelf) root.SetActive(false);
            if (sampleStep >= 0) { sampleStep = -1; if (sampleCam != null) sampleCam.enabled = false; }
        }

        // ---------- Himmel einmal auswerten (0.39.3) ----------
        // Die Himmels-Cubemap lässt sich nicht auslesen (Crunch: CopyTexture verboten, ConvertTexture kann keine Cubemap).
        // Darum: eine kleine Hilfskamera an der Schiffsposition, die NUR den Himmel zeichnet (cullingMask 0), schaut
        // nacheinander in die 6 Würfelrichtungen (90°), je ein Frame; danach Pixel auslesen. Einmalig, 64×64 Pixel.
        private static Camera sampleCam;
        private static RenderTexture sampleRt;
        private static int sampleStep = -1;
        private static float sampleRot;
        private static Vector3 rSum, pSum, rColSum, pColSum; private static float rW, pW;
        private static readonly System.Text.StringBuilder diag = new System.Text.StringBuilder();
        private static readonly Vector3[] faceFwd = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        private const int N = 64;

        private static void Sample(Texture tex)
        {
            var sor = StartOfRound.Instance;
            var hdri = ShipWindows.ActiveHdri;
            Camera src = GameNetworkManager.Instance?.localPlayerController?.gameplayCamera;
            if (sor == null || hdri == null || src == null) return;
            if (sampleStep < 0)
            {
                sampledFrom = tex;
                sampleRot = hdri.rotation.value * Mathf.Deg2Rad;
                rSum = pSum = rColSum = pColSum = Vector3.zero; rW = pW = 0f; diag.Clear();
                if (sampleRt == null) sampleRt = new RenderTexture(N, N, 16, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                if (sampleCam == null)
                {
                    var go = new GameObject("LethalFlow_SkyGlow_Kamera");
                    go.transform.SetParent(root.transform, false);
                    sampleCam = go.AddComponent<Camera>();
                    sampleCam.CopyFrom(src);
                    var data = go.AddComponent<HDAdditionalCameraData>();
                    var srcData = src.GetComponent<HDAdditionalCameraData>();
                    if (srcData != null) srcData.CopyTo(data);
                    data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
                    sampleCam.cullingMask = 0;
                    sampleCam.targetTexture = sampleRt;
                    sampleCam.fieldOfView = 90f;
                    sampleCam.aspect = 1f;
                    sampleCam.nearClipPlane = 0.3f;
                    sampleCam.farClipPlane = 2000f;
                }
                sampleCam.enabled = false;
                sampleStep = 0;
            }
            // Ergebnis des letzten Frames auslesen
            if (sampleStep > 0) ReadFace(sampleStep - 1);
            if (sampleStep < 6)
            {
                sampleCam.transform.position = sor.elevatorTransform != null ? sor.elevatorTransform.position + Vector3.up * 3f : src.transform.position;
                sampleCam.transform.rotation = Quaternion.LookRotation(faceFwd[sampleStep], sampleStep == 2 ? Vector3.back : sampleStep == 3 ? Vector3.forward : Vector3.up);
                sampleCam.enabled = true;
                sampleStep++;
                return;
            }
            // fertig
            sampleCam.enabled = false;
            sampleStep = -1;
            Vector3 rd = rW > 0f ? rSum.normalized : new Vector3(1f, 0.2f, 0f).normalized;
            Vector3 pd = pW > 0f ? pSum.normalized : new Vector3(-1f, 0.2f, 0f).normalized;
            // Weltrichtung bei Drehung sampleRot → Grundrichtung (Drehung 0)
            redDir = Rotate(rd, -sampleRot);
            purpleDir = Rotate(pd, -sampleRot);
            if (rW > 0f) redCol = Bright(rColSum / rW);
            if (pW > 0f) purpleCol = Bright(pColSum / pW);
            sampled = true;
            LethalFlowPlugin.Log.LogInfo($"Licht vom Himmel: Rot aus {rd} Farbe {redCol} (Gewicht {rW:0.0}), Lila aus {pd} Farbe {purpleCol} (Gewicht {pW:0.0}), Himmelsdrehung {sampleRot * Mathf.Rad2Deg:0}°. Helligkeit je Seite: {diag}");
        }

        private static void ReadFace(int f)
        {
            var read = new Texture2D(N, N, TextureFormat.RGBA32, false, true);
            var prev = RenderTexture.active;
            try
            {
                RenderTexture.active = sampleRt;
                read.ReadPixels(new Rect(0, 0, N, N), 0, 0);
                read.Apply(false);
                var px = read.GetPixels();
                var rot = sampleCam.transform.rotation;
                float mean = 0f;
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        var c = px[y * N + x];
                        mean += c.maxColorComponent;
                        Color.RGBToHSV(c, out float h, out float sat, out float v);
                        if (v < 0.03f || sat < 0.2f) continue;
                        Vector3 d = (rot * new Vector3((x + 0.5f) / N * 2f - 1f, (y + 0.5f) / N * 2f - 1f, 1f)).normalized;
                        float w = v * sat;
                        float deg = h * 360f;
                        if (deg < 20f || deg > 335f) { rSum += d * w; rColSum += new Vector3(c.r, c.g, c.b) * w; rW += w; }
                        else if (deg > 250f && deg < 320f) { pSum += d * w; pColSum += new Vector3(c.r, c.g, c.b) * w; pW += w; }
                    }
                diag.Append(f).Append(':').Append((mean / px.Length).ToString("0.000")).Append(' ');
            }
            finally { RenderTexture.active = prev; Object.Destroy(read); }
        }

        private static Color Bright(Vector3 c)
        {
            float m = Mathf.Max(c.x, Mathf.Max(c.y, c.z));
            return m > 0f ? new Color(c.x / m, c.y / m, c.z / m) : Color.white;
        }

        // Unity/D3D-Würfelseiten: +X, -X, +Y, -Y, +Z, -Z; sc nach rechts, tc nach unten
        private static Vector3 FaceDir(int f, float sc, float tc)
        {
            switch (f)
            {
                case 0: return new Vector3(1f, -tc, -sc);
                case 1: return new Vector3(-1f, -tc, sc);
                case 2: return new Vector3(sc, 1f, tc);
                case 3: return new Vector3(sc, -1f, -tc);
                case 4: return new Vector3(sc, -tc, 1f);
                default: return new Vector3(-sc, -tc, -1f);
            }
        }
    }
}

// Weltraum-Himmel (09.11.2026): Im Orbit zusätzlich zum HDRI-Himmel der Schiffsfenster
//  - funkelnde Sterne rundum, nach unten dichter (dort war der Himmel leer),
//  - eine grüne Galaxie unten,
//  - eine ferne Sonne knapp hinter dem Planeten; bei Eclipsed-Wetter als Sonnenfinsternis (dunkle Scheibe mit Korona).
// Alles ist ein "Himmels-Gestell", das vor jedem Kamerabild auf die Kamera gesetzt wird (wie ein Himmel: keine Parallaxe).
// Die Sonne steht in derselben festen Richtung wie der Planet (PlanetLook.PlanetDir), daher passt sie immer dazu.
// Nur lokal, kein Netzwerk: jeder PC baut dasselbe (fester Zufalls-Startwert). Einstellungen in [Weltraum-Himmel].

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using LethalFlow.Net;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class SpaceSky
    {
        private const float R = 290f;          // Abstand des Gestells (weiter weg als der Planet, 88 m + 22 m)
        private const int Groups = 8;          // Funkel-Gruppen (je ein Material)

        private static ConfigEntry<bool> starsOn, galaxyOn, sunOn, meteorsOn;
        private static ConfigEntry<float> starBright, twinkle, sunBright, meteorRate;
        internal enum Mirror { Aus, ObenNachUnten }
        private static ConfigEntry<Mirror> mirror;
        private static ConfigEntry<bool> oneSky;   // 0.70.0: ein kompletter Würfel-Himmel statt Kuppel (SkyCube.cs)
        private static ConfigEntry<float> mirrorBright;
        internal enum DomeTest { Aus, Magenta, Leuchten }
        private static ConfigEntry<DomeTest> domeTest;   // 0.66.3: Prüfschalter, ob/wo die Kuppel gezeichnet wird
        private static readonly List<Renderer> starRends = new List<Renderer>();   // 0.64: im Drohnenbild ausblendbar

        private static GameObject rig;
        private static Transform sunT;
        private static readonly List<Renderer> renderers = new List<Renderer>();
        private static readonly Material[] starMats = new Material[Groups];
        private static readonly Color[] starCols = new Color[Groups];
        private static readonly float[] seeds = new float[Groups];
        private static GameObject sunNormal, sunEclipse;
        private static Material sunCoreMat, sunGlowMat, coronaMat;
        private static bool hooked, shown, loggedCam;

        internal static void Install()
        {
            const string S = "Weltraum-Himmel";
            var c = LethalFlowPlugin.Cfg;
            starsOn = c.Bind(S, "Funkelnde Sterne", true, "Zusätzliche funkelnde Sterne im Orbit, nach unten dichter.");
            galaxyOn = c.Bind(S, "Grüne Galaxie", true, "Eine grüne Galaxie unten am Himmel.");
            sunOn = c.Bind(S, "Sonne", true, "Eine ferne Sonne knapp hinter dem Planeten (bei Eclipsed als Sonnenfinsternis).");
            starBright = c.Bind(S, "Sterne-Helligkeit", 1f, new ConfigDescription("Helligkeit der zusätzlichen Sterne.", new AcceptableValueRange<float>(0.1f, 5f)));
            twinkle = c.Bind(S, "Funkeln", 0.6f, new ConfigDescription("Wie stark die Sterne funkeln (0 = gar nicht).", new AcceptableValueRange<float>(0f, 1f)));
            mirrorBright = c.Bind(S, "Spiegelbild-Helligkeit", 1f, new ConfigDescription("Helligkeit des Spiegelbilds unten (1 = automatisch an den Himmel oben angeglichen). Ist der Übergang am Horizont unten heller, etwas kleiner stellen, sonst größer.", new AcceptableValueRange<float>(0.5f, 1.5f)));
            Menu.Live.On(S, () => { domeTint = DomeBase * mirrorBright.Value; SetDomeTint(); }, "Spiegelbild-Helligkeit");
            domeTest = c.Bind(S, "Spiegelbild-Prüfung", DomeTest.Aus, "0.66.3 (nur zum Testen): Magenta = Spiegelbild unten knallig lila färben, um zu sehen ob/wo es gezeichnet wird. Leuchten = Spiegelbild mit anderem Material (Lit-Eigenleuchten) zeichnen. Aus = normal.");
            Menu.Live.On(S, ApplyDomeTest, "Spiegelbild-Prüfung");
            mirror = c.Bind(S, "Himmel spiegeln", Mirror.ObenNachUnten, "0.64: Weltraum-Bild im Orbit. ObenNachUnten = unten erscheint ein Spiegelbild des oberen Sternenhimmels, Aus = wie bisher.");
            oneSky = c.Bind(S, "Ein kompletter Himmel", true, "0.70: Das Spiegelbild unten wird mit dem Himmel oben zu EINEM Himmel zusammengesetzt, der sich als Ganzes dreht (keine Naht, kein Gegendrehen, kein Springen). Aus = alte Spiegel-Kuppel.");
            meteorsOn = c.Bind(S, "Sternschnuppen", true, "0.64: Ab und zu zieht eine Sternschnuppe über den Himmel (nur im Orbit, nur für dich).");
            meteorRate = c.Bind(S, "Sternschnuppen pro Minute", 5f, new ConfigDescription("Wie oft im Schnitt eine Sternschnuppe kommt.", new AcceptableValueRange<float>(0.5f, 30f)));
            sunBright = c.Bind(S, "Sonnen-Helligkeit", 1f, new ConfigDescription("Helligkeit der Sonne.", new AcceptableValueRange<float>(0.1f, 5f)));
            LethalFlowPlugin.H.Patch(HarmonyLib.AccessTools.Method(typeof(StartOfRound), "LateUpdate"), postfix: new HarmonyLib.HarmonyMethod(typeof(SpaceSky), nameof(AfterLateUpdate)));
            Messages.OnReset += () => { shown = false; lever = null; if (rig != null) rig.SetActive(false); DomeOff(); SkyCube.Reset(); };   // 0.72: nicht im Menü hängen lassen; 0.73.3: Kuppel aus
            menuSky = c.Bind(S, "Sternhimmel im Hauptmenü", true, "0.72: Der Weltraum-Himmel mit Sternen und Sternschnuppen liegt fest hinter dem Hauptmenü.");
            LethalFlowPlugin.H.Patch(HarmonyLib.AccessTools.Method(typeof(MenuManager), "Start"), postfix: new HarmonyLib.HarmonyMethod(typeof(SpaceSky), nameof(MenuStart)));
        }

        public static void AfterLateUpdate(StartOfRound __instance)
        {
            try { Tick(__instance); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Weltraum-Himmel: " + e); if (rig != null) rig.SetActive(false); shown = false; }
        }

        private static StartMatchLever lever;
        private static ConfigEntry<bool> menuSky;

        // ---------- 0.72: Sternhimmel fest im Hauptmenü ----------
        // Eigene Perspektiv-Kamera hinter der UI-Kamera zeichnet den HDRI-Himmel der Schiffsfenster + Sterne/Galaxie/Sternschnuppen;
        // die UI-Kamera löscht dann nicht mehr (ClearColorMode.None) und legt nur das Menü darüber. Alles hängt am Menü-Objekt
        // und verschwindet mit der Menü-Szene; die Kamera-Einstellung der UI-Kamera wird beim Verlassen zurückgesetzt.
        public static void MenuStart(MenuManager __instance)
        {
            try
            {
                if (__instance == null || __instance.isInitScene || !menuSky.Value) return;
                if (Object.FindObjectOfType<MenuSkyRunner>() != null) return;
                var go = new GameObject("LethalFlow_MenueHimmel");
                go.AddComponent<MenuSkyRunner>();
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Menü-Himmel: " + e.Message); }
        }

        // 0.73.3: Die Spiegel-Kuppel (Fallback, und während der Würfel-Himmel im Orbit noch entsteht) hängt am DDOL-Gestell.
        // Verlässt man das Spiel in dieser Zeit, blieb sie an und lag im Hauptmenü fest unter dem sich drehenden HDRI:
        // untere Hälfte drehte anders als die obere. Im Menü und beim Verlassen deshalb immer aus; im Orbit schaltet
        // MirrorSky sie bei Bedarf wieder ein (Aufbau beginnt dann neu).
        private static void DomeOff()
        {
            if (dome != null && dome.activeSelf) dome.SetActive(false);
            if (mirrorCam != null && mirrorCam.gameObject.activeSelf && !calibrating && (mirrorStep < 0 || mirrorStep == 99)) mirrorCam.gameObject.SetActive(false);   // 0.73.3: im Menü nicht aktiv lassen
            if (mirrorStep >= 0 && mirrorStep != 99) { mirrorStep = -1; calibrating = false; if (mirrorCam != null) mirrorCam.enabled = false; }
        }

        private static void Twinkle(float t)
        {
            float tw = twinkle.Value, sb = starBright.Value;
            for (int g = 0; g < Groups; g++)
            {
                if (starMats[g] == null) continue;
                float n = Mathf.PerlinNoise(seeds[g], t * (1.3f + g * 0.37f));
                float f = Mathf.Lerp(1f, 0.25f + 1.5f * n * n, tw);
                SetUnlit(starMats[g], starCols[g] * (f * sb));
            }
        }

        private sealed class MenuSkyRunner : MonoBehaviour
        {
            private HDAdditionalCameraData uiData;
            private HDAdditionalCameraData.ClearColorMode oldMode;
            private Camera cam;

            private void Start()
            {
                ShipWindows.MenuSkyVolume(transform);
                if (rig == null) Build();
                rig.SetActive(true);
                shown = true;
                DomeOff();   // 0.73.3: Spiegel-Kuppel aus dem Spiel nicht ins Menü mitnehmen (drehte unten anders als der Himmel oben)
                if (sunT != null) sunT.gameObject.SetActive(false);
                var ui = GameObject.Find("UICamera");
                var uiCam = ui != null ? ui.GetComponent<Camera>() : null;
                var cgo = new GameObject("LethalFlow_MenueHimmel_Kamera");
                cgo.transform.SetParent(transform, false);
                cgo.transform.rotation = Quaternion.Euler(-8f, 20f, 0f);
                cam = cgo.AddComponent<Camera>();
                cam.depth = uiCam != null ? uiCam.depth - 1f : -3f;
                cam.fieldOfView = 60f; cam.nearClipPlane = 0.3f; cam.farClipPlane = R * 1.3f;
                cam.cullingMask = ~(1 << 5);   // ohne UI-Ebene
                var d = cgo.AddComponent<HDAdditionalCameraData>();
                d.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
                uiData = ui != null ? ui.GetComponent<HDAdditionalCameraData>() : null;
                if (uiData != null) { oldMode = uiData.clearColorMode; uiData.clearColorMode = HDAdditionalCameraData.ClearColorMode.None; }
                LethalFlowPlugin.Log.LogInfo($"Menü-Himmel: an (UI-Kamera {(uiCam != null ? "gefunden" : "fehlt")}).");
            }

            private void Update()
            {
                if (rig == null) return;
                if (!rig.activeSelf) rig.SetActive(true);
                shown = true;
                DomeOff();
                float t = Time.time;
                Twinkle(t);
                Meteors(t);
                if (cam != null) cam.transform.Rotate(0f, Time.deltaTime * 0.6f, 0f, Space.World);   // ganz langsames Schwenken
            }

            private void OnDestroy()
            {
                if (uiData != null) uiData.clearColorMode = oldMode;
                if (rig != null) rig.SetActive(false);
                shown = false;
            }
        }

        private static void Tick(StartOfRound sor)
        {
            if (lever == null) lever = Object.FindObjectOfType<StartMatchLever>();
            bool want = ShipWindows.ActiveHdri != null && sor.inShipPhase && !sor.shipDoorsEnabled
                        && (!(lever != null && lever.leverHasBeenPulled) || LandingHold.Active)
                        && (starsOn.Value || galaxyOn.Value || sunOn.Value);
            if (want && rig == null) Build();
            if (rig == null) return;
            if (want != rig.activeSelf) rig.SetActive(want);
            shown = want;
            if (!want) return;

            // Funkeln: jede Gruppe flackert mit eigenem, weichem Rauschen
            float t = Time.time, tw = twinkle.Value, sb = starBright.Value;
            for (int g = 0; g < Groups; g++)
            {
                if (starMats[g] == null) continue;
                float n = Mathf.PerlinNoise(seeds[g], t * (1.3f + g * 0.37f));
                float f = Mathf.Lerp(1f, 0.25f + 1.5f * n * n, tw);
                SetUnlit(starMats[g], starCols[g] * (f * sb));
            }

            Meteors(t);
            // 0.70.0: ein kompletter Himmel (SkyCube) – solange er aktiv ist, bleibt die Spiegel-Kuppel aus
            bool cubeSky = oneSky.Value && mirror.Value != Mirror.Aus
                           && SkyCube.Tick(ShipWindows.ActiveHdri, GameNetworkManager.Instance?.localPlayerController?.gameplayCamera);
            // 0.73.3: solange der Würfel-Himmel noch entsteht, NICHT parallel die alte Kuppel aufbauen (doppelte Arbeit,
            // Ruckler, Kameras blieben im Menü an) – die Kuppel bleibt reiner Notfall, wenn der Würfel fehlschlägt.
            bool cubePending = !cubeSky && oneSky.Value && mirror.Value != Mirror.Aus && !SkyCube.Failed;
            if (cubeSky || cubePending) { if (dome != null && dome.activeSelf) dome.SetActive(false); }
            else MirrorSky(sor, ShipWindows.ActiveHdri);

            // Sonne: Richtung = Planet + etwas nach oben/seitlich, so dass sie halb hinter dem Rand hervorschaut
            bool sunVisible = sunOn.Value && PlanetLook.HasPlanetDir && !sor.suckingPlayersOutOfShip;
            if (sunT.gameObject.activeSelf != sunVisible) sunT.gameObject.SetActive(sunVisible);
            if (sunVisible)
            {
                Vector3 d = PlanetLook.PlanetDir;
                Vector3 right = Vector3.Cross(Vector3.up, d).normalized;
                Vector3 up = Vector3.Cross(d, right).normalized;
                Vector3 p = (up * 0.75f + right * 0.65f).normalized;
                float o = (PlanetLook.PlanetAngle + 1.2f) * Mathf.Deg2Rad;
                Vector3 sd = (d * Mathf.Cos(o) + p * Mathf.Sin(o)).normalized;
                sunT.localPosition = sd * R;
                sunT.localRotation = Quaternion.LookRotation(sd, Vector3.up);
                bool ecl = sor.currentLevel != null && sor.currentLevel.currentWeather == LevelWeatherType.Eclipsed;
                if (sunNormal.activeSelf == ecl) sunNormal.SetActive(!ecl);
                if (sunEclipse.activeSelf != ecl) sunEclipse.SetActive(ecl);
                float s = sunBright.Value;
                SetUnlit(sunCoreMat, new Color(1f, 0.93f, 0.78f) * (6f * s));
                SetGlow(sunGlowMat, new Color(1f, 0.78f, 0.5f), 1.6f * s);
                SetGlow(coronaMat, new Color(1f, 0.6f, 0.4f), 2.2f * s);
            }
        }

        // Vor jedem Kamerabild: Gestell auf die Kamera setzen; nur echte Perspektiv-Kameras sehen es (nicht Radar/Karte)
        private static void BeforeCam(ScriptableRenderContext ctx, Camera c)
        {
            try
            {
                if (!shown || rig == null || c == null) return;
                bool show = !c.orthographic && c.cameraType == CameraType.Game && c.cullingMask != 0;
                foreach (var r in renderers) if (r != null) r.enabled = show;
                // 0.64.1: Abgleich-Kamera sieht nur die Kuppel
                if (calibrating && c == mirrorCam) { foreach (var r in renderers) if (r != null) r.enabled = domeRends.Contains(r); }
                if (!show) return;
                // 0.64: Drohnenbild ohne Sterne
                if (c == DroneView.Cam && !DroneView.stars.Value) foreach (var r in starRends) if (r != null) r.enabled = false;
                float scale = Mathf.Min(1f, c.farClipPlane * 0.85f / R);
                if (!loggedCam) { loggedCam = true; LethalFlowPlugin.Log.LogInfo($"Weltraum-Himmel: Kamera {c.name} Sichtweite {c.farClipPlane:0} m → Gestell-Maßstab {scale:0.00}."); }
                rig.transform.position = c.transform.position;
                rig.transform.localScale = Vector3.one * scale;
            }
            catch { }
        }

        // ---------- Bau ----------
        private static void Build()
        {
            rig = new GameObject("LethalFlow_WeltraumHimmel");
            Object.DontDestroyOnLoad(rig);
            renderers.Clear();
            var rnd = new System.Random(81);

            // Sterne: 8 Gruppen, nach unten dichter; bei der Galaxie zusätzlich ein dichtes, grünliches Band
            var verts = new List<Vector3>[Groups];
            var uvs = new List<Vector2>[Groups];
            for (int g = 0; g < Groups; g++) { verts[g] = new List<Vector3>(); uvs[g] = new List<Vector2>(); }
            if (starsOn.Value)
            {
                for (int i = 0; i < 2600; i++)
                {
                    Vector3 d = RandomDir(rnd);
                    // oben (dort hat das HDRI schon Sterne) nur jeder 5. Stern, unten alle
                    if (d.y > 0.1f && rnd.NextDouble() > 0.2) continue;
                    float size = 0.35f + (float)Math.Pow(rnd.NextDouble(), 3) * 1.3f;
                    AddQuad(verts[rnd.Next(Groups)], uvs[0], d * R, d, size);
                }
            }
            Vector3 gCenter = Quaternion.Euler(0f, 35f, 0f) * new Vector3(0.3f, -0.85f, 0.25f).normalized;
            if (galaxyOn.Value && starsOn.Value)
            {
                for (int i = 0; i < 1800; i++)
                {
                    Vector3 d = RandomDir(rnd);
                    // 0.42.5: Sternenstaub als weite Wolke um die Galaxie-Mitte (dichter zur Mitte), kein Band mehr
                    float ang = Vector3.Angle(d, gCenter);
                    if (ang > 70f || rnd.NextDouble() > Math.Exp(-ang * ang / (2 * 28.0 * 28.0))) continue;
                    float size = 0.3f + (float)Math.Pow(rnd.NextDouble(), 4) * 0.9f;
                    AddQuad(verts[rnd.Next(Groups)], uvs[0], d * R, d, size);
                }
            }
            for (int g = 0; g < Groups; g++)
            {
                if (verts[g].Count == 0) continue;
                // leichte Farbunterschiede: weiß, bläulich, gelblich, grünlich
                Color baseCol = (g % 4) switch { 0 => new Color(1f, 1f, 1f), 1 => new Color(0.75f, 0.85f, 1f), 2 => new Color(1f, 0.9f, 0.7f), _ => new Color(0.8f, 1f, 0.85f) };
                starCols[g] = baseCol * 1.6f;
                seeds[g] = (float)rnd.NextDouble() * 100f;
                starMats[g] = Unlit("Sterne " + g, false, null);
                starRends.Add(MakeMesh("Sterne " + g, verts[g], starMats[g]));
            }

            // Grüne Galaxie (0.42.5: wie die rote/lila Milchstraße): große, weiche Nebelwolken als Himmels-Kappen
            // (gewölbt, keine flachen Streifen), mehrere überlagert und leicht versetzt, fleckig wie echte Nebel.
            if (galaxyOn.Value)
            {
                Vector3 side = Vector3.Cross(gCenter, Vector3.up).normalized;
                Vector3 fwd = Vector3.Cross(side, gCenter).normalized;
                var caps = new (Vector3 dir, float rad, Color a, Color b, float glow, int seed)[]
                {
                    (gCenter, 75f, new Color(0.15f, 0.55f, 0.35f), new Color(0.1f, 0.4f, 0.45f), 0.30f, 1),
                    ((gCenter + side * 0.25f + fwd * 0.1f).normalized, 48f, new Color(0.3f, 0.95f, 0.45f), new Color(0.6f, 1f, 0.5f), 0.45f, 2),
                    ((gCenter - side * 0.35f - fwd * 0.2f).normalized, 38f, new Color(0.1f, 0.8f, 0.6f), new Color(0.25f, 0.9f, 0.4f), 0.35f, 3),
                    ((gCenter + fwd * 0.3f).normalized, 22f, new Color(0.7f, 1f, 0.6f), new Color(0.4f, 1f, 0.5f), 0.45f, 4),
                };
                for (int k = 0; k < caps.Length; k++)
                {
                    var cp = caps[k];
                    var m = Glow("Galaxie " + k, NebulaTexture(cp.a, cp.b, cp.seed));
                    if (m.HasProperty("_DoubleSidedEnable")) { m.SetFloat("_DoubleSidedEnable", 1f); HDMaterial.ValidateMaterial(m); }
                    // 0.42.6: Die Farbe kommt über die Leucht-Farbe (die Textur-Farbe wirkte im Spiel nicht, Nebel war grau)
                    var tint = Color.Lerp(cp.a, cp.b, 0.5f); tint /= Mathf.Max(tint.r, Mathf.Max(tint.g, tint.b));
                    SetGlow(m, tint, cp.glow * 1.6f);
                    var go = new GameObject("Galaxie " + k);
                    go.transform.SetParent(rig.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = CapMesh(cp.dir, cp.rad, R - 6f - k * 2f);
                    Prep(go.AddComponent<MeshRenderer>(), m);
                }
            }

            // Sonne
            sunT = new GameObject("Sonne").transform;
            sunT.SetParent(rig.transform, false);
            sunNormal = new GameObject("Normal"); sunNormal.transform.SetParent(sunT, false);
            sunEclipse = new GameObject("Finsternis"); sunEclipse.transform.SetParent(sunT, false);
            sunCoreMat = Unlit("Sonne Kern", false, null);
            sunGlowMat = Glow("Sonne Schein", RadialTexture(false));
            coronaMat = Glow("Korona", RadialTexture(true));
            var black = Unlit("Sonne dunkel", false, null); SetUnlit(black, Color.black);
            // normal: heller Kern + großer Schein
            Sphere(sunNormal.transform, 12f, sunCoreMat, 0f);
            Billboard(sunNormal.transform, 95f, sunGlowMat, 2f);
            // Finsternis: schwarze Scheibe, dahinter der Korona-Ring
            Sphere(sunEclipse.transform, 12f, black, 0f);
            Billboard(sunEclipse.transform, 58f, coronaMat, 2f);   // Ring (r 0,22 der halben Breite) liegt knapp außerhalb der Scheibe

            BuildMeteors();

            foreach (var r in rig.GetComponentsInChildren<Renderer>(true)) Prep(r, null);
            renderers.AddRange(rig.GetComponentsInChildren<Renderer>(true));
            if (!hooked) { hooked = true; RenderPipelineManager.beginCameraRendering += BeforeCam; }
            rig.SetActive(false);
            LethalFlowPlugin.Log.LogInfo($"Weltraum-Himmel: gebaut ({renderers.Count} Teile, Sterne {(starsOn.Value ? "an" : "aus")}, Galaxie {(galaxyOn.Value ? "an" : "aus")}, Sonne {(sunOn.Value ? "an" : "aus")}).");
        }

        private static Vector3 RandomDir(System.Random r)
        {
            float z = (float)(r.NextDouble() * 2 - 1), a = (float)(r.NextDouble() * Math.PI * 2);
            float s = Mathf.Sqrt(1 - z * z);
            return new Vector3(s * Mathf.Cos(a), z, s * Mathf.Sin(a));
        }

        private static void AddQuad(List<Vector3> v, List<Vector2> uv, Vector3 c, Vector3 d, float size)
        {
            Vector3 right = Vector3.Cross(Mathf.Abs(d.y) > 0.95f ? Vector3.forward : Vector3.up, d).normalized * (size * 0.5f);
            Vector3 up = Vector3.Cross(d, right).normalized * (size * 0.5f);
            v.Add(c - right - up); v.Add(c - right + up); v.Add(c + right + up); v.Add(c + right - up);
        }

        private static Renderer MakeMesh(string name, List<Vector3> v, Material m)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            var idx = new int[v.Count / 4 * 6];
            for (int q = 0, i = 0; q < v.Count; q += 4)
            {
                // beide Seiten, damit die Wickelrichtung egal ist
                idx[i++] = q; idx[i++] = q + 1; idx[i++] = q + 2;
                idx[i++] = q; idx[i++] = q + 2; idx[i++] = q + 3;
            }
            mesh.SetTriangles(idx, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (R * 2.2f));
            var go = new GameObject(name);
            go.transform.SetParent(rig.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            if (m.HasProperty("_DoubleSidedEnable")) m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(m);
            return mr;
        }

        private static void Sphere(Transform parent, float size, Material m, float back)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(s.GetComponent<Collider>());
            s.transform.SetParent(parent, false);
            s.transform.localPosition = new Vector3(0f, 0f, back);
            s.transform.localScale = Vector3.one * size;
            s.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        private static void Billboard(Transform parent, float size, Material m, float back)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localPosition = new Vector3(0f, 0f, back);   // Quad zeigt mit -Z zur Kamera (Sonne liegt in +Z)
            q.transform.localScale = new Vector3(size, size, 1f);
            q.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        private static void Prep(Renderer r, Material m)
        {
            if (m != null) r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;   // wandert mit der Kamera → sonst unscharf
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Material Unlit(string name, bool transparent, Texture tex)
        {
            var sh = Shader.Find("HDRP/Unlit");
            var m = new Material(sh) { name = "LethalFlow Himmel " + name };
            if (tex != null && m.HasProperty("_UnlitColorMap")) m.SetTexture("_UnlitColorMap", tex);
            if (transparent)
            {
                HDMaterial.SetSurfaceType(m, true);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            }
            if (m.HasProperty("_EnableFogOnTransparent")) m.SetFloat("_EnableFogOnTransparent", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        // 0.42.1: Weiche, durchsichtige Flächen als HDRP/Lit-Transparent mit Eigenleuchten (wie die Planeten-Wolken).
        // HDRP/Unlit-Transparent kam im Spiel deckend und ohne Textur heraus (Variante fehlt im Build, Test skyglow-0420).
        internal static Material Glow(string name, Texture tex)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "LethalFlow Himmel " + name };
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", tex);
            if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 0f);
            if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
            HDMaterial.SetEmissiveColor(m, Color.black);
            HDMaterial.SetSurfaceType(m, true);
            return m;
        }

        internal static void SetGlow(Material m, Color c, float intensity)
        {
            if (m == null) return;
            var e = c * intensity; e.a = 1f;
            HDMaterial.SetEmissiveColor(m, e);
        }

        private static void SetUnlit(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
        }

        // ---------- 0.64: Sternschnuppen ----------
        // Kleiner Vorrat an gestreckten Leucht-Streifen. Jede fliegt ein Stück auf einem Großkreis über den Himmel,
        // blendet weich ein und aus. Nur lokal (Zufall pro PC), reine Kosmetik.
        private sealed class Meteor { public Transform T; public Material M; public Vector3 D0, Tan; public float Start, Dur, Arc, Len; public bool On; }
        private static readonly Meteor[] meteors = new Meteor[3];
        private static float nextMeteor = -1f;
        private static readonly System.Random meteorRnd = new System.Random();

        private static void BuildMeteors()
        {
            var tex = StreakTexture();
            for (int i = 0; i < meteors.Length; i++)
            {
                var m = Glow("Sternschnuppe " + i, tex);
                if (m.HasProperty("_DoubleSidedEnable")) { m.SetFloat("_DoubleSidedEnable", 1f); HDMaterial.ValidateMaterial(m); }
                SetGlow(m, Color.black, 0f);
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(q.GetComponent<Collider>());
                q.name = "Sternschnuppe " + i;
                q.transform.SetParent(rig.transform, false);
                var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = m;
                starRends.Add(r);
                q.SetActive(false);
                meteors[i] = new Meteor { T = q.transform, M = m };
            }
        }

        private static float Rnd(float a, float b) => a + (float)meteorRnd.NextDouble() * (b - a);

        private static void Meteors(float now)
        {
            if (meteors[0] == null) return;
            if (!meteorsOn.Value) { foreach (var m in meteors) if (m.On) { m.On = false; m.T.gameObject.SetActive(false); } return; }
            if (nextMeteor < 0f) nextMeteor = now + Rnd(2f, 8f);
            if (now >= nextMeteor)
            {
                nextMeteor = now + Mathf.Max(0.5f, -Mathf.Log(Mathf.Max(0.001f, (float)meteorRnd.NextDouble())) * 60f / meteorRate.Value);
                foreach (var m in meteors)
                {
                    if (m.On) continue;
                    // Start irgendwo am Himmel, nicht direkt vor dem Planeten
                    Vector3 d0;
                    int tries = 0;
                    do d0 = RandomDir(meteorRnd); while (PlanetLook.HasPlanetDir && Vector3.Angle(d0, PlanetLook.PlanetDir) < 35f && ++tries < 8);
                    var any = RandomDir(meteorRnd);
                    m.D0 = d0; m.Tan = Vector3.Cross(d0, any).normalized;
                    m.Dur = Rnd(3.6f, 6.4f); m.Arc = Rnd(18f, 40f) * Mathf.Deg2Rad;   // 0.77.22: doppelte Lebenszeit, gleiche Geschwindigkeit
                    m.Len = Rnd(13f, 24f);   // 0.72: langsamer, länger sichtbar, kleiner
                    m.Start = now; m.On = true;
                    m.T.gameObject.SetActive(true);
                    break;
                }
            }
            foreach (var m in meteors)
            {
                if (!m.On) continue;
                float k = (now - m.Start) / m.Dur;
                if (k >= 1f) { m.On = false; m.T.gameObject.SetActive(false); SetGlow(m.M, Color.black, 0f); continue; }
                float a = m.Arc * k;
                Vector3 d = (m.D0 * Mathf.Cos(a) + m.Tan * Mathf.Sin(a)).normalized;
                Vector3 tan = (m.Tan * Mathf.Cos(a) - m.D0 * Mathf.Sin(a)).normalized;   // Flugrichtung am aktuellen Punkt
                float dist = R - 12f;
                // Kopf vorne (Textur u = 1 hell), Schweif hinten: Mitte liegt eine halbe Länge hinter dem Kopf
                m.T.localPosition = d * dist - tan * (m.Len * 0.5f);
                m.T.localRotation = Quaternion.LookRotation(d, Vector3.Cross(d, tan));
                m.T.localScale = new Vector3(m.Len, m.Len * 0.03f, 1f);
                float fade = Mathf.Sin(Mathf.PI * k);
                SetGlow(m.M, new Color(0.85f, 0.92f, 1f), 3.5f * fade * starBright.Value);
            }
        }

        private static Texture2D StreakTexture()
        {
            const int w = 128, h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LF Sternschnuppe" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h * 2f - 1f;
                    float tail = Mathf.Pow(u, 2.5f);
                    float width = Mathf.Lerp(0.15f, 0.55f, u);
                    float a = tail * Mathf.Exp(-v * v / (width * width)) + 0.9f * Mathf.Exp(-Mathf.Pow((u - 0.96f) / 0.035f, 2f) - v * v / 0.12f);
                    a *= Mathf.Clamp01((1f - u) * 40f);   // Kopf-Ende weich abschneiden
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // ---------- 0.64: Weltraum-Bild spiegeln ----------
        // 0.64.0 wollte die HDRI-Cubemap kopieren: geht nicht (Crunch-DXT5, ConvertTexture kann keine Cubemap-Quelle, Test neu-0640).
        // 0.64.1: Eine Hilfskamera zeichnet nur den Himmel (cullingMask 0) in 5 Richtungen (oben + 4 Seiten, je 90°, 512 px) in
        // Render-Texturen. Darunter liegt eine Kuppel (untere Himmelshälfte, Abstand R+4, hinter Galaxie/Sternen), deren Punkte
        // (x,-y,z) auf (x,y,z) im passenden Kamerabild zeigen = Spiegelbild des oberen Himmels. Helligkeit wird einmal
        // abgeglichen (Hilfskamera schaut nach oben in den Himmel und nach unten auf die Kuppel, Verhältnis der Mittelwerte).
        // Die Kuppel dreht sich mit der langsamen Himmelsdrehung mit (Richtung wie SkyGlow.Rotate).
        private const int FaceN = 1024;   // 0.66.4: 1024 statt 512, sonst ist das Spiegelbild unscharfer als der Himmel oben (Kante sichtbar)
        // 0.66.4: Test 0.66.3 (Magenta) zeigt: die Kuppel wird gezeichnet und deckt den unteren Halbraum. Sie kam in allen Läufen
        // 0.66.1–0.66.3 gleichbleibend um den Faktor 0,778 zu dunkel (Hilfskamera belichtet anders als die Spielerkamera).
        // Ausgleich 1/0,778; "Spiegelbild-Helligkeit" 1 = dieser Ausgleich.
        private const float DomeBase = 1f;   // 0.66.6: wieder 1 – die 0,778 aus 0.66.1–0.66.3 kamen vom falschen Bildteil (Dunst), nicht von der Belichtung
        private const float MirrorEl = 9f;
        private static readonly (Vector3 f, Vector3 u)[] faces =
        {
            (Vector3.right, Vector3.up), (Vector3.left, Vector3.up), (Vector3.forward, Vector3.up), (Vector3.back, Vector3.up), (Vector3.up, Vector3.forward)
        };
        private static readonly RenderTexture[] faceRt = new RenderTexture[5];
        private static RenderTexture calRt;
        private static Camera mirrorCam;
        private static GameObject dome;
        private static readonly List<Renderer> domeRends = new List<Renderer>();
        private static Material[] domeMats;
        private static int mirrorStep = -1;      // -1 = nichts zu tun, 0..4 Seiten, 5/6 Abgleich, 99 fertig
        private static float mirrorRot0, domeTint = 1f;
        private static bool mirrorFailed, calibrating;
        // 0.64.2–0.66.0 gab es hier einen Übergang vom echten Himmel ins Spiegelbild (BandDeg). Seit 0.66.1 entfernt, siehe BuildDome.
        private static int calLayer = -1;
        private static double calSky, calDome;


        private static void MirrorSky(StartOfRound sor, HDRISky h)
        {
            bool on = mirror.Value != Mirror.Aus && h != null && !mirrorFailed;
            bool domeOn = on && (mirrorStep == 99 || calibrating || (dome != null && mirrorStep >= 0));
            if (dome != null && dome.activeSelf != domeOn) dome.SetActive(domeOn);
            if (!on) return;
            try
            {
                if (mirrorStep == 99)
                {
                    dome.transform.localRotation = Quaternion.Euler(0f, h.rotation.value - mirrorRot0, 0f);
                    if (diagAt > 0f && Time.time > diagAt) { diagAt = -1f; DiagDome("nach 3 s"); }
                    // 0.66.5: alle 10 s neu aufnehmen (1 Seite pro Bild), falls der Himmel beim ersten Mal noch nicht fertig war
                    if (Time.time < nextCapture) return;
                    mirrorStep = 0; mirrorRot0 = h.rotation.value;
                    dome.transform.localRotation = Quaternion.identity;
                }
                Camera src = GameNetworkManager.Instance?.localPlayerController?.gameplayCamera;
                if (src == null) return;
                if (mirrorStep < 0)
                {
                    // 0.66.5: erst 4 s nach dem Einblenden aufnehmen (Himmel/Belichtung im Orbit noch im Übergang)
                    if (captureAt < 0f) captureAt = Time.time + 4f;
                    if (Time.time < captureAt) return;
                    if (mirrorCam == null) MakeMirrorCam(src);
                    mirrorRot0 = h.rotation.value;
                    domeTint = 1f;
                    mirrorStep = 0;
                }
                if (mirrorStep == 5)
                {
                    // 0.65.3: kein Kamera-Abgleich mehr. Tests 0.64.2/0.65.2: jeder gemessene Faktor (×1,26, ×1,59) machte die
                    // Stufe am Horizont im Spielbild größer (×1,16 bzw. ×1,27) – die Hilfskameras sehen die Kuppel dunkler als
                    // das Spiel. Die Kuppel-Texturen stammen aus demselben Himmel, also passt Faktor 1. Feinjustierbar im Menü.
                    bool first = dome == null;
                    nextCapture = Time.time + 10f;
                    BuildDome();
                    domeTint = DomeBase * mirrorBright.Value; SetDomeTint();
                    mirrorCam.enabled = false; calibrating = false;
                    dome.SetActive(true);
                    mirrorStep = 99;
                    LethalFlowPlugin.Log.LogInfo($"Weltraum-Himmel: Spiegelbild unten fertig (reines Spiegelbild, Helligkeit ×{domeTint:0.00}).");
                    if (!first) return;
                    ApplyDomeTest();
                    DiagDome("fertig");
                    try { LethalFlowPlugin.Log.LogInfo($"[Spiegel-Diag] Himmel {h.hdriSky.value?.name} Volumen global={ShipWindowsVolume()?.isGlobal} Gewicht={ShipWindowsVolume()?.weight} Drehung={h.rotation.value:0.0} Belichtung-Multiplikator={h.multiplier.value:0.00}"); } catch { }
                    if (domeTest.Value != DomeTest.Aus) DumpFaces();   // 0.73.3: PNG-Ausgabe nur noch im Prüf-Modus (war Teil des 1,5-s-Rucklers)
                    diagAt = Time.time + 3f;
                    return;
                }
                mirrorCam.cullingMask = 0;
                mirrorCam.targetTexture = faceRt[mirrorStep];
                mirrorCam.transform.position = Pos(sor, src);
                mirrorCam.transform.rotation = Quaternion.LookRotation(faces[mirrorStep].f, faces[mirrorStep].u);
                if (!mirrorCam.gameObject.activeSelf) mirrorCam.gameObject.SetActive(true);
                mirrorCam.enabled = true;
                mirrorStep++;
            }
            catch (Exception e)
            {
                mirrorFailed = true; calibrating = false;
                if (mirrorCam != null) mirrorCam.enabled = false;
                if (dome != null) dome.SetActive(false);
                LethalFlowPlugin.Log.LogError("Weltraum-Himmel: Spiegeln fehlgeschlagen, bleibt wie bisher: " + e);
            }
        }

        private static Vector3 Pos(StartOfRound sor, Camera src) =>
            sor.elevatorTransform != null ? sor.elevatorTransform.position + Vector3.up * 3f : src.transform.position;

        private static void MakeMirrorCam(Camera src)
        {
            for (int i = 0; i < 5; i++)
                if (faceRt[i] == null) { faceRt[i] = new RenderTexture(FaceN, FaceN, 16, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "LF Himmel Seite " + i, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; faceRt[i].Create(); }
            if (calRt == null) { calRt = new RenderTexture(FaceN, FaceN, 16, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "LF Himmel Abgleich" }; calRt.Create(); }
            var go = new GameObject("LethalFlow_Himmel_Spiegelkamera");
            Object.DontDestroyOnLoad(go);
            mirrorCam = go.AddComponent<Camera>();
            mirrorCam.CopyFrom(src);
            var data = go.AddComponent<HDAdditionalCameraData>();
            var srcData = src.GetComponent<HDAdditionalCameraData>();
            if (srcData != null) srcData.CopyTo(data);
            data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            // ohne Nachbearbeitung (kein Tonemapping), damit die Werte linear bleiben
            data.customRenderingSettings = true;
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;
            data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
            // 0.65.6: ExposureControl wieder wie in 0.65.3 (Test 0.65.4 mit fester Belichtung war unten heller).
            mirrorCam.cullingMask = 0;
            mirrorCam.fieldOfView = 90f;
            mirrorCam.aspect = 1f;
            mirrorCam.nearClipPlane = 0.3f;
            mirrorCam.farClipPlane = 2000f;
            mirrorCam.enabled = false;
        }

        private static void BuildDome()
        {
            if (dome != null) return;
            dome = new GameObject("Spiegelbild unten");
            dome.transform.SetParent(rig.transform, false);
            // 0.66.6: Seitenbilder (Test 0.66.5) zeigen: das Spiel-HDRI hat bis ca. 2° über dem Horizont nur sternlosen Dunst,
            // die Sterne/der Nebel blenden zwischen 2° und 8° ein. Darum liegt die Spiegel-Linie bei MirrorEl (9°) statt bei 0°:
            // die Kuppel reicht bis 9° hinauf und zeigt für Höhe el den Himmel bei 2·9° − el. Dann ist auf beiden Seiten der
            // Linie voller Sternennebel und das Bild läuft spiegelgleich durch.
            // Außerdem: die Render-Texturen liegen NICHT auf dem Kopf (PNG-Auszug 0.66.5 aufrecht), v also wieder ohne Umdrehen.
            const int Lat = 32, Lon = 96;
            float dist = R + 4f, e0 = MirrorEl * Mathf.Deg2Rad;
            var verts = new List<Vector3>[5]; var uvs = new List<Vector2>[5]; var tris = new List<int>[5];
            for (int i = 0; i < 5; i++) { verts[i] = new List<Vector3>(); uvs[i] = new List<Vector2>(); tris[i] = new List<int>(); }
            (Vector3 d, Vector3 p) Dir(int la, int lo)
            {
                float el = e0 - (Mathf.PI * 0.5f + e0) * la / Lat, az = Mathf.PI * 2f * lo / Lon;
                float em = 2f * e0 - el;
                var h = new Vector3(Mathf.Cos(az), 0f, Mathf.Sin(az));
                return (h * Mathf.Cos(el) + Vector3.up * Mathf.Sin(el), h * Mathf.Cos(em) + Vector3.up * Mathf.Sin(em));
            }
            void Tri((Vector3 d, Vector3 p) a, (Vector3 d, Vector3 p) b, (Vector3 d, Vector3 p) c)
            {
                int f = Face(a.p + b.p + c.p);
                var (fw, up) = faces[f];
                var right = Vector3.Cross(up, fw);
                foreach (var v in new[] { a, b, c })
                {
                    float z = Mathf.Max(1e-4f, Vector3.Dot(v.p, fw));
                    uvs[f].Add(new Vector2(0.5f + 0.5f * Vector3.Dot(v.p, right) / z, 0.5f + 0.5f * Vector3.Dot(v.p, up) / z));
                    tris[f].Add(verts[f].Count);
                    verts[f].Add(v.d * dist);
                }
            }
            for (int la = 0; la < Lat; la++)
                for (int lo = 0; lo < Lon; lo++)
                {
                    var a = Dir(la, lo); var b = Dir(la, lo + 1); var c = Dir(la + 1, lo); var d = Dir(la + 1, lo + 1);
                    Tri(a, b, d); Tri(a, d, c);
                }
            domeMats = new Material[5];
            domeRends.Clear();
            for (int f = 0; f < 5; f++)
            {
                if (verts[f].Count == 0) continue;
                var mesh = new Mesh { name = "LF Spiegel " + f, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(verts[f]); mesh.SetUVs(0, uvs[f]); mesh.SetTriangles(tris[f], 0);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (R * 2.2f));
                // 0.66.1: reines Spiegelbild (deckend). Das Spiel-HDRI hat selbst eine harte Kante am Horizont (oben heller
                // roter Nebel, unten dunkel, Bild landung_03_tuer). Das Überblenden vom echten unteren Himmel (0.64.2–0.66.0)
                // holte genau diese Kante zurück. Ein reines Spiegelbild ist an der Linie durch die Symmetrie nahtlos.
                // 0.66.7: Deckende Kuppel (Unlit, 0.64–0.66.6) bekommt in 294 m Entfernung den Nebel/Fog der Szene ab – dunkler,
                // flau, Sterne weg (Tests 0.66.4–0.66.6: unten nur dunkler Dunst). Der Himmel selbst bekommt keinen Fog.
                // Darum durchsichtiges Lit-Eigenleuchten (Deckkraft 1) OHNE Fog, Belichtung wie die Render-Textur (Gewicht 0).
                var m = DomeMat(f);
                domeMats[f] = m;
                var go = new GameObject("Spiegel " + f);
                go.transform.SetParent(dome.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                Prep(mr, m);
                mr.rendererPriority = -50;   // vor Galaxie/Sternschnuppen zeichnen (alle Teile haben dieselbe Mitte)
                domeRends.Add(mr); renderers.Add(mr); starRends.Add(mr);
            }
            SetDomeTint();
        }

        // ---------- 0.66.3: Prüfung, ob die Kuppel überhaupt zu sehen ist ----------
        private static float diagAt = -1f, captureAt = -1f, nextCapture;

        private static Volume ShipWindowsVolume()
        {
            foreach (var v in Object.FindObjectsOfType<Volume>())
                if (v.isActiveAndEnabled && v.profile != null && v.profile.TryGet(out HDRISky hs) && hs == ShipWindows.ActiveHdri) return v;
            return null;
        }

        // 0.66.5: Seitenbilder der Hilfskamera als PNG speichern (BepInEx/LethalFlow-Spiegel), aufgehellt auf gleiche Skala
        private static void DumpFaces()
        {
            try
            {
                var dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "LethalFlow-Spiegel");
                System.IO.Directory.CreateDirectory(dir);
                float k = 1f / Mathf.Max(1e-4f, Mean(faceRt[2]) * 6f);
                for (int f = 0; f < 5; f++)
                {
                    if (faceRt[f] == null) continue;
                    var px = Read(faceRt[f]);
                    var outTex = new Texture2D(FaceN, FaceN, TextureFormat.RGB24, false);
                    var o = new Color[px.Length];
                    for (int i = 0; i < px.Length; i++)
                        o[i] = new Color(Mathf.Pow(Mathf.Clamp01(px[i].r * k), 0.4545f), Mathf.Pow(Mathf.Clamp01(px[i].g * k), 0.4545f), Mathf.Pow(Mathf.Clamp01(px[i].b * k), 0.4545f));
                    outTex.SetPixels(o); outTex.Apply(false);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"seite_{f}.png"), outTex.EncodeToPNG());
                    Object.Destroy(outTex);
                }
                LethalFlowPlugin.Log.LogInfo($"[Spiegel-Diag] Seitenbilder gespeichert in {dir} (Faktor {k:0.0}).");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Spiegel-Diag] PNG: " + e.Message); }
        }
        private static Material magentaMat;
        private static Material[] litMats;

        private static void ApplyDomeTest()
        {
            if (domeMats == null || domeTest == null) return;
            var mode = domeTest.Value;
            if (mode == DomeTest.Magenta && magentaMat == null) { magentaMat = Unlit("Spiegel Prüfung", false, null); if (magentaMat.HasProperty("_DoubleSidedEnable")) { magentaMat.SetFloat("_DoubleSidedEnable", 1f); HDMaterial.ValidateMaterial(magentaMat); } SetUnlit(magentaMat, new Color(3f, 0f, 3f)); }
            if (mode == DomeTest.Leuchten && litMats == null)
            {
                litMats = new Material[5];
                for (int f = 0; f < 5; f++)
                {
                    var m = new Material(Shader.Find("HDRP/Lit")) { name = "LethalFlow Himmel Spiegel Lit " + f };
                    m.SetColor("_BaseColor", Color.black);
                    m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0f);
                    if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", faceRt[f]);
                    if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 0f);
                    if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
                    if (m.HasProperty("_DoubleSidedEnable")) m.SetFloat("_DoubleSidedEnable", 1f);
                    HDMaterial.SetEmissiveColor(m, Color.white);
                    HDMaterial.ValidateMaterial(m);
                    litMats[f] = m;
                }
            }
            int i = 0;
            foreach (var r in domeRends)
            {
                if (r == null) { i++; continue; }
                int f = FaceOf(r);
                r.sharedMaterial = mode == DomeTest.Magenta ? magentaMat : mode == DomeTest.Leuchten ? litMats[f] : domeMats[f];
                i++;
            }
            LethalFlowPlugin.Log.LogInfo($"Weltraum-Himmel: Spiegelbild-Prüfung = {mode}.");
        }

        private static int FaceOf(Renderer r)
        {
            var n = r.gameObject.name;
            return n.Length > 0 && char.IsDigit(n[n.Length - 1]) ? n[n.Length - 1] - '0' : 0;
        }

        private static void DiagDome(string when)
        {
            try
            {
                var log = LethalFlowPlugin.Log;
                var cam = GameNetworkManager.Instance?.localPlayerController?.gameplayCamera;
                log.LogInfo($"[Spiegel-Diag {when}] dome={(dome != null ? (dome.activeInHierarchy ? "aktiv" : dome.activeSelf ? "an, Eltern aus" : "aus") : "null")} rig={(rig != null && rig.activeSelf)} Maßstab={(rig != null ? rig.transform.localScale.x : 0f):0.00} rigPos={(rig != null ? rig.transform.position : Vector3.zero)} Schritt={mirrorStep} Prüfung={domeTest.Value}");
                if (cam != null)
                    log.LogInfo($"[Spiegel-Diag {when}] Spielerkamera {cam.name} far={cam.farClipPlane:0} near={cam.nearClipPlane:0.00} mask=0x{cam.cullingMask:X} Ebene0={(cam.cullingMask & 1) != 0} pos={cam.transform.position}");
                for (int f = 0; f < 5; f++)
                    if (faceRt[f] != null) log.LogInfo($"[Spiegel-Diag {when}] Seite {f}: {faceRt[f].width}x{faceRt[f].height} erstellt={faceRt[f].IsCreated()} Mittel-Helligkeit={Mean(faceRt[f]):0.0000}");
                foreach (var r in domeRends)
                {
                    if (r == null) continue;
                    var m = r.sharedMaterial;
                    var mf = r.GetComponent<MeshFilter>();
                    log.LogInfo($"[Spiegel-Diag {when}] {r.name}: an={r.enabled} sichtbar={r.isVisible} Ebene={r.gameObject.layer} Ecken={(mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount : 0)} Grenzen={r.bounds.center}/{r.bounds.size} Shader={(m != null && m.shader != null ? m.shader.name : "-")} unterstützt={(m != null && m.shader != null && m.shader.isSupported)} Pässe={(m != null ? m.passCount : 0)} Warteschlange={(m != null ? m.renderQueue : 0)}");
                }
                if (starRends.Count > 0 && starRends[0] != null) log.LogInfo($"[Spiegel-Diag {when}] Vergleich Sterne: an={starRends[0].enabled} sichtbar={starRends[0].isVisible} Warteschlange={starRends[0].sharedMaterial?.renderQueue}");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Spiegel-Diag] " + e.Message); }
        }

        private static void SetDomeLayer(int layer)
        {
            if (dome == null) return;
            foreach (var t in dome.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        /// <summary>Mittlere Helligkeit zweier schmaler Streifen direkt über und unter der Bildmitte (Horizont, 1°–4°).</summary>
        private static void HorizonStrips(RenderTexture rt, out float a, out float b)
        {
            var px = Read(rt);
            int n = FaceN, y0 = Mathf.RoundToInt(n * (0.5f + 0.5f * Mathf.Tan(1f * Mathf.Deg2Rad))), y1 = Mathf.RoundToInt(n * (0.5f + 0.5f * Mathf.Tan(4f * Mathf.Deg2Rad)));
            double sa = 0, sb = 0; int cnt = 0;
            for (int y = y0; y < y1; y++)
                for (int x = n / 8; x < n - n / 8; x++)
                {
                    Color ca = px[y * n + x], cb = px[(n - 1 - y) * n + x];
                    sa += ca.r * 0.3f + ca.g * 0.59f + ca.b * 0.11f;
                    sb += cb.r * 0.3f + cb.g * 0.59f + cb.b * 0.11f;
                    cnt++;
                }
            a = (float)(sa / Mathf.Max(1, cnt)); b = (float)(sb / Mathf.Max(1, cnt));
        }

        private static Color[] Read(RenderTexture rt)
        {
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAHalf, false, true);
            var prev = RenderTexture.active;
            try
            {
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
                tex.Apply(false);
                return tex.GetPixels();
            }
            finally { RenderTexture.active = prev; Object.Destroy(tex); }
        }

        /// <summary>0.64.2: Kuppel-Texturen der 4 Seiten mit weichem Übergang. Ein Pixel der Seite zeigt Richtung p (oben);
        /// die Kuppel zeigt ihn an der gespiegelten Stelle d = (x,-y,z). Nahe am Horizont wird dort statt des Spiegelbilds
        /// der echte Himmel bei d genommen (aus dem unteren Teil der Seitenbilder) und weich ins Spiegelbild überblendet.</summary>
        private static int Face(Vector3 p)
        {
            float ax = Mathf.Abs(p.x), ay = p.y, az = Mathf.Abs(p.z);
            if (ay >= ax && ay >= az) return 4;
            if (ax >= az) return p.x > 0 ? 0 : 1;
            return p.z > 0 ? 2 : 3;
        }

        private static void SetDomeTint()
        {
            if (domeMats == null) return;
            foreach (var m in domeMats) SetGlow(m, Color.white, domeTint);
        }

        private static Material DomeMat(int f)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "LethalFlow Himmel Spiegel " + f };
            m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", faceRt[f]);
            if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 0f);
            if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
            if (m.HasProperty("_DoubleSidedEnable")) m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetSurfaceType(m, true);
            if (m.HasProperty("_EnableFogOnTransparent")) m.SetFloat("_EnableFogOnTransparent", 0f);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        // Mittlere Helligkeit (verkleinert auf 32×32 und zurückgelesen)
        private static float Mean(RenderTexture rt)
        {
            const int s = 32;
            var small = RenderTexture.GetTemporary(s, s, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var read = new Texture2D(s, s, TextureFormat.RGBAHalf, false, true);
            var prev = RenderTexture.active;
            try
            {
                Graphics.Blit(rt, small);
                RenderTexture.active = small;
                read.ReadPixels(new Rect(0, 0, s, s), 0, 0, false);
                read.Apply(false);
                float sum = 0f;
                foreach (var c in read.GetPixels()) sum += c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                return sum / (s * s);
            }
            finally { RenderTexture.active = prev; RenderTexture.ReleaseTemporary(small); Object.Destroy(read); }
        }

        // ---------- Texturen (einmal berechnet) ----------
        private static Texture2D RadialTexture(bool ring)
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = ring ? "LF Korona" : "LF Sonnenschein" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a;
                    if (ring)
                    {
                        // heller Ring knapp außerhalb der schwarzen Scheibe (Scheibe 12 von 58 → r ≈ 0,21) + Strahlen
                        float ang = Mathf.Atan2(dy, dx);
                        float rays = 0.75f + 0.25f * Mathf.Sin(ang * 9f) * Mathf.Sin(ang * 4f + 1f);
                        a = Mathf.Exp(-Mathf.Pow((r - 0.22f) / 0.035f, 2f)) + 0.55f * Mathf.Exp(-Mathf.Max(0f, r - 0.21f) * 7f) * rays;
                        if (r < 0.2f) a = 0f;
                    }
                    else a = Mathf.Exp(-r * r * 9f) * 0.9f + Mathf.Exp(-r * 4.5f) * 0.25f;
                    a = Mathf.Clamp01(a * Mathf.Clamp01((1f - r) * 6f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // Gewölbte Himmels-Kappe um eine Richtung (Winkelradius in Grad), UV radial: Mitte = (0,5|0,5), Rand = Kreis
        private static Mesh CapMesh(Vector3 c, float radDeg, float dist)
        {
            const int Rings = 18, Seg = 48;
            c = c.normalized;
            Vector3 u = Vector3.Cross(c, Mathf.Abs(c.y) > 0.9f ? Vector3.forward : Vector3.up).normalized, v = Vector3.Cross(c, u);
            var vs = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>();
            vs.Add(c * dist); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 1; i <= Rings; i++)
            {
                float a = radDeg * Mathf.Deg2Rad * i / Rings, f = (float)i / Rings;
                for (int j = 0; j < Seg; j++)
                {
                    float p = Mathf.PI * 2f * j / Seg;
                    vs.Add((c * Mathf.Cos(a) + (u * Mathf.Cos(p) + v * Mathf.Sin(p)) * Mathf.Sin(a)) * dist);
                    uv.Add(new Vector2(0.5f + 0.5f * f * Mathf.Cos(p), 0.5f + 0.5f * f * Mathf.Sin(p)));
                }
            }
            for (int j = 0; j < Seg; j++) { tr.Add(0); tr.Add(1 + (j + 1) % Seg); tr.Add(1 + j); }
            for (int i = 1; i < Rings; i++)
                for (int j = 0; j < Seg; j++)
                {
                    int a = 1 + (i - 1) * Seg + j, b = 1 + (i - 1) * Seg + (j + 1) % Seg, a2 = a + Seg, b2 = b + Seg;
                    tr.Add(a); tr.Add(b); tr.Add(a2);
                    tr.Add(b); tr.Add(b2); tr.Add(a2);
                }
            var mesh = new Mesh { name = "LF Himmels-Kappe" };
            mesh.SetVertices(vs); mesh.SetUVs(0, uv); mesh.SetTriangles(tr, 0);
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (R * 2.2f));
            return mesh;
        }

        // Weicher, fleckiger Nebel: zur Mitte dichter, am Rand ganz weg, Farbe wechselt zwischen a und b
        private static float Fbm(float x, float y)
        {
            float s = 0f, amp = 0.5f, f = 1f;
            for (int o = 0; o < 5; o++) { s += amp * Mathf.PerlinNoise(x * f, y * f); f *= 2.03f; amp *= 0.5f; }
            return s / 0.97f;
        }

        private static Texture2D NebulaTexture(Color ca, Color cb, int seed)
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "LF Nebel " + seed };
            var px = new Color32[n * n];
            float ox = seed * 37.1f, oy = seed * 11.7f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(fx * fx + fy * fy);
                    // Domain-Warp für wolkige, verwirbelte Strukturen
                    float wx = Fbm(fx * 2.2f + ox, fy * 2.2f + oy), wy = Fbm(fx * 2.2f + ox + 5.2f, fy * 2.2f + oy + 1.3f);
                    float cloud = Fbm(fx * 3f + wx * 1.6f + ox, fy * 3f + wy * 1.6f + oy);
                    float fall = Mathf.Clamp01(1f - r); fall = fall * fall * (3f - 2f * fall);
                    float a = Mathf.Clamp01((cloud - 0.32f) * 2.2f) * fall;
                    a = a * a * 0.9f + fall * fall * 0.12f;   // Flecken + ganz leichter Grundschleier
                    float mix = Mathf.Clamp01(Fbm(fx * 1.5f + ox + 9f, fy * 1.5f + oy + 4f) * 1.6f - 0.3f);
                    Color c = Color.Lerp(ca, cb, mix) * (0.7f + 0.6f * cloud);
                    px[y * n + x] = new Color32((byte)(Mathf.Clamp01(c.r) * 255), (byte)(Mathf.Clamp01(c.g) * 255), (byte)(Mathf.Clamp01(c.b) * 255), (byte)(Mathf.Clamp01(a) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private static Texture2D GalaxyTexture()
        {
            const int w = 256, h = 96;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "LF Galaxie" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                    float n = 0.5f * Mathf.PerlinNoise(x * 0.035f, y * 0.06f) + 0.3f * Mathf.PerlinNoise(x * 0.09f + 13f, y * 0.14f + 7f) + 0.2f * Mathf.PerlinNoise(x * 0.2f + 31f, y * 0.3f);
                    float band = Mathf.Exp(-v * v * 4.5f);
                    float dust = Mathf.Clamp01(1f - 0.8f * Mathf.Exp(-Mathf.Pow((v - 0.1f) / 0.12f, 2f)) * Mathf.PerlinNoise(x * 0.05f + 5f, 3f));   // dunkles Staubband
                    float edge = Mathf.Clamp01((1f - Mathf.Abs(u)) * 3f) * Mathf.Clamp01((1f - Mathf.Abs(v)) * 4f);
                    float a = Mathf.Clamp01(band * (0.25f + 0.9f * n) * dust * edge);
                    byte g = (byte)(200 + 55 * n);
                    px[y * w + x] = new Color32((byte)(150 + 80 * n * band), g, (byte)(170 + 60 * n), (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}

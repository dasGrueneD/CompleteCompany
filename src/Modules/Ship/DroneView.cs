// Drohnen-Ansicht (06.11.2026)
//
// Im Orbit zeigt der Außenkamera-Monitor im Schiff ein Live-Bild von einer "Drohne" hinter dem Schiff:
// Schiff vorne, Planet dahinter.
//
// Befund im Spiel v81: Der Außenkamera-Monitor (StartOfRound.securityCameraScreen) ist im Orbit abgeschaltet
// (ShipHasLeft setzt overrideCameraForOtherUse = true und schaltet die Kamera aus, erst bei der Landung wieder an).
// Der Monitor zeigt dann nur das letzte, eingefrorene Bild. Genau diesen freien Bildschirm nutzen wir.
//
// Sparsam:
//  - Eigene Kamera rendert in die VORHANDENE Bild-Textur des Monitors (kein neuer Bildschirm, kein neuer Speicher).
//  - Nur im Orbit, nur wenn der Monitor eingeschaltet ist und gerade irgendwo im Bild ist (wie Vanilla).
//  - Nur wenige Bilder pro Sekunde (Kamera wird wie bei Vanilla nur jedes n-te Frame eingeschaltet).
//  - Auf dem Mond (Drohne auf der Karte gewählt oder Bodycam) gelten die Einstellungen der Spielerkamera: Die Außenkamera
//    zeichnet weder Himmel, Nebel, Wasser und Regen noch aufgelegten Schnee. Im Orbit bleibt es bei ihren Einstellungen.
// Rein lokal, kein Netzwerk.

using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class DroneView
    {
        internal static ConfigEntry<float> fps, distance, swayDegrees, swaySeconds;
        internal static ConfigEntry<int> height;
        internal static ConfigEntry<float> screenAspect, lightLumen, sideDegrees;
        internal static ConfigEntry<bool> stars;   // 0.64: Sterne im Drohnenbild aus
        internal static Camera Cam => DroneRunner.Cam;
        /// <summary>Himmel (Weltraum-Bild, Sterne) im Drohnenbild zeigen?</summary>

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Drohnen-Ansicht";
            fps = c.Bind(S, "Bilder pro Sekunde", 12f, new ConfigDescription("Wie oft das Drohnenbild neu gezeichnet wird. Weniger = mehr FPS im Spiel.", new AcceptableValueRange<float>(2f, 30f)));
            distance = c.Bind(S, "Abstand zum Schiff", 30f, new ConfigDescription("Wie weit die Drohne hinter dem Schiff fliegt (Meter).", new AcceptableValueRange<float>(12f, 80f)));
            swayDegrees = c.Bind(S, "Schwenk (Grad)", 10f, new ConfigDescription("Wie weit die Drohne langsam hin und her schwenkt (0 = steht still).", new AcceptableValueRange<float>(0f, 45f)));
            swaySeconds = c.Bind(S, "Schwenk-Dauer (Sekunden)", 60f, new ConfigDescription("Wie lange ein Schwenk hin und zurück dauert.", new AcceptableValueRange<float>(10f, 300f)));
            sideDegrees = c.Bind(S, "Seitlicher Winkel (Grad)", 45f, new ConfigDescription("Wie weit seitlich die Drohne steht. 0 = genau hinter dem Schiff (Schiff verdeckt den Planeten), 60 = stark von der Seite.", new AcceptableValueRange<float>(0f, 80f)));
            lightLumen = c.Bind(S, "Drohnen-Scheinwerfer (Lumen)", 5000f, new ConfigDescription("Licht der Drohne aufs Schiff, nur im Drohnenbild sichtbar (0 = aus, Schiff bleibt Silhouette).", new AcceptableValueRange<float>(0f, 500000f)));

            height = c.Bind(S, "Bildhöhe (Pixel)", 260, new ConfigDescription("Auflösung des Drohnenbilds (Höhe). Das Spiel nutzt für diesen Monitor nur 65 Pixel.", new AcceptableValueRange<int>(65, 720)));
            screenAspect = c.Bind(S, "Bildschirm-Seitenverhältnis", 1.45f, new ConfigDescription("Breite/Höhe des rechten Monitors. Das Spiel legt ein hochkantes Bild auf den querliegenden Bildschirm und streckt es; mit diesem Wert wirkt das Drohnenbild unverzerrt.", new AcceptableValueRange<float>(0.5f, 3f)));

            stars = c.Bind(S, "Sterne im Drohnenbild", false, "Aus = im Orbit zeigt das Drohnenbild schwarzes All ohne Sterne (Weltraum-Bild und Funkel-Sterne aus). Planet, Sonne und Schiff bleiben.");
            var go = new GameObject("LethalFlow Drohne");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<DroneRunner>();
        }
    }

    internal class DroneRunner : MonoBehaviour
    {
        private Camera cam;
        internal static Camera Cam;
        /// <summary>Bild der Drohnenkamera im Orbit für die Jarvis-Anzeige. Sie meldet über HudUntil, dass sie es gerade zeigt.</summary>
        internal static Texture Picture;
        internal static float HudUntil;
        private HDAdditionalCameraData hd;
        private HDAdditionalCameraData.ClearColorMode skyClear;
        private ManualCameraRenderer screen;
        private RenderTexture rt;
        private Texture vanillaTex;
        private readonly System.Collections.Generic.List<UnityEngine.UI.RawImage> raws = new System.Collections.Generic.List<UnityEngine.UI.RawImage>();
        private readonly System.Collections.Generic.List<(Renderer r, int index, string[] props)> rends = new System.Collections.Generic.List<(Renderer r, int index, string[] props)>();
        private bool onScreen;
        private float elapsed;
        private bool logged;

        private void Update()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.securityCameraScreen == null || sor.securityCameraScreen.cam == null) { Off(); return; }
            var scr = sor.securityCameraScreen;
            if (screen != scr) { DropCam(); screen = scr; }

            // Nur im Orbit (inShipPhase). Die Landung schaltet die Außenkamera wieder auf Vanilla.
            // 0.13.3: zusätzlich aus, sobald das Schiff gelandet ist oder die Türen freigegeben sind (Test: Kamera lief gelandet weiter).
            // 0.43: auf dem Mond zeigt der rechte Bildschirm die Drohnensicht, solange die Drohne auf der
            // Radarkarte ausgewählt ist (wie ein Spieler). Sonst bleibt dort die Vanilla-Außenkamera.
            bool drone = !Skills.Skills.Active || Skills.Skills.Has("SCH-6");   // 0.69 Kameradrohne, 0.81 in Lastendrohne (SCH-6) aufgegangen
            bool orbit = drone && sor.inShipPhase && !sor.shipHasLanded && !sor.shipDoorsEnabled && sor.currentPlanetPrefab != null;
            bool moonPick = drone && !sor.inShipPhase && DroneBody.HasPose && DroneRadar.Selected(sor);
            // 0.67: Bodycam – sonst gewähltes Kartenziel (Spieler/Booster) auf demselben Monitor
            BodyCam.CatchUp(sor);
            bodyKind = BodyCam.Kind.None; bodyPlayer = null; bodyBooster = null;
            if (!orbit && !moonPick && !sor.inShipPhase && BodyCam.Active)
                bodyKind = BodyCam.Resolve(sor, out bodyPlayer, out bodyBooster);
            bool body = bodyKind != BodyCam.Kind.None;
            if (!orbit && !moonPick && !body) { Off(); return; }

            // Den Monitor übernehmen. Im Orbit gibt Vanilla ihn bei der Landung selbst wieder frei; auf dem Mond geben wir
            // ihn in Off() zurück (tookOver).
            if (!scr.overrideCameraForOtherUse) { scr.overrideCameraForOtherUse = true; scr.cam.enabled = false; tookOver = !orbit; }
            else if (orbit) tookOver = false;

            if (cam == null && !Create(scr)) return;
            // 0.79.4 (Wunsch 21.11.): der kleine Monitor über dem Türschalter zeigt wieder die Vanilla-Außenkamera (Schiffstür).
            // Auf dem Mond lassen wir die Vanilla-Kamera dafür weiterlaufen, solange dieser Monitor zu sehen ist.
            if (tookOver && scr.cam != null)
            {
                bool doorSeen = doorScreen != null ? doorScreen.isVisible : doorRawRef != null && DoorMeshVisible(scr);
                bool want = (doorScreen != null || doorRawRef != null) && doorSeen && !scr.currentCameraDisabled;
                doorElapsed += Time.deltaTime;
                if (want && doorElapsed < 1f / DoorFps) want = false;   // das Bild bleibt in der Textur stehen
                if (want) doorElapsed = 0f;
                if (scr.cam.enabled != want) scr.cam.enabled = want;
            }
            SetMode(body);
            if (!orbit && !SetMoon(true)) { cam.enabled = false; return; }
            if (orbit) SetMoon(false);
            if (body && bodyKind == BodyCam.Kind.NoSignal) { ShowTex(BodyCam.NoSignal(rt.width, rt.height)); MoonCam.WeatherOff(cam); cam.enabled = false; return; }
            // 0.69.6: Gewitter -> Drohne im Standby auf dem Dach, Bild "KEIN SIGNAL"
            if (moonPick && DronePilot.Installed && DronePilot.Storm(sor)) { var ns = BodyCam.NoSignal(rt.width, rt.height); if (shown != ns) Graphics.Blit(ns, rt); ShowTex(ns); MoonCam.WeatherOff(cam); cam.enabled = false; return; }
            Show(true);
            // 0.64: im Orbit ohne Sterne -> Hintergrund schwarz statt Weltraum-Himmel (die Funkel-Sterne blendet SpaceSky aus)
            // Auf dem Mond Himmel wie beim Spieler, im Gebäude schwarz
            indoors = body && (bodyKind == BodyCam.Kind.Player ? bodyPlayer.isInsideFactory : bodyBooster.position.y < -80f);
            var clear = !orbit ? (indoors ? HDAdditionalCameraData.ClearColorMode.Color : HDAdditionalCameraData.ClearColorMode.Sky)
                : !DroneView.stars.Value ? HDAdditionalCameraData.ClearColorMode.Color : skyClear;
            if (hd != null && hd.clearColorMode != clear) { hd.clearColorMode = clear; hd.backgroundColorHDR = Color.black; }
            if (!active) { active = true; LethalFlowPlugin.Log.LogInfo(orbit ? "Drohnen-Ansicht: an (Orbit)." : body ? "Bodycam: an." : "Drohnen-Ansicht: an (Mond, Drohne auf der Karte gewählt)."); }

            // Monitor aus (Knopf) oder gerade nicht im Bild → nichts rendern.
            bool visible = scr.mesh == null || scr.mesh.isVisible || (scr.mesh2 != null && scr.mesh2.isVisible);
            // Zeigt nur die Jarvis-Anzeige das Bild (Skill Sonar-Karte), reichen 8 Bilder pro Sekunde.
            bool monitor = visible && !scr.currentCameraDisabled, hudOnly = !monitor && orbit && Time.unscaledTime < HudUntil;
            Picture = orbit ? cam.targetTexture : null;
            if (!monitor && !hudOnly) { MoonCam.WeatherOff(cam); cam.enabled = false; return; }

            if (!orbit && !DronePilot.Piloting) MoonCam.Weather(cam, sor, !indoors && !(body && bodyKind == BodyCam.Kind.Player && bodyPlayer.isInHangarShipRoom));

            elapsed += Time.deltaTime;
            float f = body ? BodyCam.fps.Value : hudOnly ? Mathf.Min(8f, DroneView.fps.Value) : DroneView.fps.Value;
            if (elapsed >= 1f / f) { elapsed = 0f; if (body) PlaceBody(); else Place(sor); if (!orbit) MoonCam.Settings(hd, sor, indoors); cam.enabled = true; wasShown = true; }
            else cam.enabled = false;
        }

        private bool Create(ManualCameraRenderer scr)
        {
            var src = scr.cam;
            var vanillaTex = src.targetTexture;
            if (vanillaTex == null) return false;

            // 0.13.1: Eigene, schärfere Textur. Die Vanilla-Textur ist nur 43×65 Pixel (Test 06.11.) – dort war das Schiff
            // nicht erkennbar. Gleiches Seitenverhältnis, damit das Bild auf dem Monitor genauso sitzt wie Vanilla.
            int h = DroneView.height.Value;
            // 0.13.4: Test-Muster 06.11.: der Monitor zeigt die GANZE Textur (UV 0–1), aber ca. 2× breit gestreckt.
            // Die Pixelzahl der Textur ist dafür egal, also gleich im Seitenverhältnis des Bildschirms rendern.
            int w = Mathf.Max(16, Mathf.RoundToInt(h * DroneView.screenAspect.Value));
            rt = new RenderTexture(w, h, 24, vanillaTex.format) { name = "LethalFlow Drohnenbild", filterMode = FilterMode.Bilinear };
            rt.Create();

            // Wo wird das Kamerabild angezeigt? 0.13.1-Test: NICHT direkt im Monitor-Material ("TerminalTex"), der Monitor
            // zeigt eine Bedienoberfläche ("Body cam"), in der das Bild steckt. Darum alles absuchen: UI-Bilder (RawImage)
            // und Materialien von Renderern, die genau diese Textur benutzen. Getauscht wird nur im Orbit, danach zurück.
            raws.Clear(); rends.Clear();
            foreach (var ri in Resources.FindObjectsOfTypeAll<UnityEngine.UI.RawImage>())
                if (ri != null && ri.texture == vanillaTex && ri.gameObject.scene.IsValid()) raws.Add(ri);
            foreach (var r in Object.FindObjectsOfType<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    var names = new System.Collections.Generic.List<string>();
                    foreach (var n in m.GetTexturePropertyNames()) if (m.GetTexture(n) == vanillaTex) names.Add(n);
                    if (names.Count > 0) rends.Add((r, i, names.ToArray()));
                }
            }
            this.vanillaTex = vanillaTex;
            // 0.79.4: Türmonitor (der Bildschirm nahe der Tür-Hydraulik-Anzeige) bekommt kein Drohnen-/Bodycam-Bild
            doorScreen = null; doorRawRef = null;
            var door = Object.FindObjectOfType<HangarShipDoor>();
            Vector3? panel = door != null && door.hydraulicsDisplay != null ? door.hydraulicsDisplay.transform.position : door != null && door.doorPowerDisplay != null ? door.doorPowerDisplay.transform.position : (Vector3?)null;
            if (panel.HasValue)
            {
                float bd = 3f; UnityEngine.UI.RawImage doorRaw = null;
                int distinct = 0; Renderer prev = null;
                foreach (var (r, _, _) in rends) { if (r == null) continue; if (r != prev) { distinct++; prev = r; } float d = Vector3.Distance(r.bounds.center, panel.Value); if (d < bd) { bd = d; doorScreen = r; } }
                foreach (var ri in raws) { if (ri == null) continue; float d = Vector3.Distance(ri.transform.position, panel.Value); if (d < bd) { bd = d; doorRaw = ri; doorScreen = null; } }
                if (doorRaw != null) { raws.Remove(doorRaw); doorRawRef = doorRaw; LethalFlowPlugin.Log.LogInfo($"Drohnen-Ansicht: Türmonitor (UI '{doorRaw.name}', {bd:0.0} m) behält die Außenkamera."); }
                else if (doorScreen != null && (distinct > 1 || raws.Count > 0)) { rends.RemoveAll(x => x.r == doorScreen); LethalFlowPlugin.Log.LogInfo($"Drohnen-Ansicht: Türmonitor '{doorScreen.name}' ({bd:0.0} m von der Tür-Anzeige) behält die Außenkamera."); }
                else if (doorScreen != null) { LethalFlowPlugin.Log.LogWarning($"Drohnen-Ansicht: Türmonitor '{doorScreen.name}' ist dasselbe Objekt wie der große Monitor, nicht getrennt."); doorScreen = null; }
                LethalFlowPlugin.Log.LogInfo($"Drohnen-Ansicht: Bildschirme mesh={(scr.mesh != null ? scr.mesh.name + " " + Vector3.Distance(scr.mesh.bounds.center, panel.Value).ToString("0.0") + " m" : "-")} mesh2={(scr.mesh2 != null ? scr.mesh2.name + " " + Vector3.Distance(scr.mesh2.bounds.center, panel.Value).ToString("0.0") + " m" : "-")}.");
            }
            bool found = raws.Count > 0 || rends.Count > 0;

            var go = new GameObject("LethalFlow Drohnenkamera");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<Camera>();
            cam.CopyFrom(src);
            var data = go.AddComponent<HDAdditionalCameraData>();
            var srcData = src.GetComponent<HDAdditionalCameraData>();
            if (srcData != null) srcData.CopyTo(data);
            data.hasPersistentHistory = true;
            hd = data; skyClear = data.clearColorMode; Cam = cam;
            Lean(data);
            cam.targetTexture = found ? rt : vanillaTex;
            cam.ResetAspect();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = Mathf.Max(src.farClipPlane, 600f);
            var planet = StartOfRound.Instance.currentPlanetPrefab;
            if (planet != null) cam.cullingMask |= 1 << planet.layer;
            cam.enabled = false;
            droneMask = cam.cullingMask; droneNear = cam.nearClipPlane; droneFov = cam.fieldOfView; droneFar = cam.farClipPlane;
            moon = false;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BodyBegin;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += BodyEnd;
            // 0.67.1: Licht wie die Nachtsicht des Spiels (Kopie von localPlayer.nightVision), nur im Gebäude.
            // 0.67.0 hatte einen 800-lm-Spot direkt an der Kamera: im Schiff war das Bild weiß ausgebrannt (Test bodycam-0670).
            var meP = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (BodyCam.Installed && BodyCam.lampOn.Value && meP != null && meP.nightVision != null)
            {
                var bg = Object.Instantiate(meP.nightVision.gameObject, cam.transform, false);
                bg.name = "LethalFlow Bodycam-Nachtsicht";
                bg.transform.localPosition = Vector3.zero; bg.transform.localRotation = Quaternion.identity;
                bodyLamp = bg.GetComponent<Light>();
                if (bodyLamp != null) bodyLamp.enabled = false;
            }

            // 0.13.5: Scheinwerfer der Drohne. Test 0.13.4: Schiff war nur eine schwarze Silhouette (im Orbit ist die
            // Weltraum-Sonne aus). Das Licht ist nur an, während die Drohnenkamera rendert, also nie im Spielerbild.
            if (DroneView.lightLumen.Value > 0f)
            {
                var lg = new GameObject("LethalFlow Drohnen-Scheinwerfer");
                lg.transform.SetParent(transform, false);
                lamp = lg.AddComponent<Light>();
                lamp.type = LightType.Spot;
                var hd = lg.AddComponent<HDAdditionalLightData>();
                hd.SetIntensity(DroneView.lightLumen.Value, LightUnit.Lumen);
                hd.range = DroneView.distance.Value * 3f;
                hd.SetSpotAngle(60f);
                hd.EnableShadows(false);
                hd.affectsVolumetric = false;
                lamp.enabled = false;
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += LampOn;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += LampOff;
            }
            if (!logged)
            {
                logged = true;
                var sb = new System.Text.StringBuilder();
                sb.Append($"Drohnen-Ansicht: Vanilla-Kamera aspect={src.aspect:0.###} fov={src.fieldOfView:0.#} physisch={src.usePhysicalProperties} lensShift={src.lensShift} sensor={src.sensorSize} gate={src.gateFit}");
                foreach (var (r, index, props) in rends)
                {
                    var m = r.sharedMaterials[index];
                    foreach (var n in props) sb.Append($" | {r.name}[{index}] {n} scale={m.GetTextureScale(n)} offset={m.GetTextureOffset(n)}");
                    var mfil = r.GetComponent<MeshFilter>();
                    var mesh = mfil != null ? mfil.sharedMesh : null;
                    if (mesh != null && mesh.isReadable && index < mesh.subMeshCount)
                    {
                        var uvs = mesh.uv; var tris = mesh.GetTriangles(index);
                        Vector2 mn = new Vector2(9, 9), mx = new Vector2(-9, -9);
                        foreach (var t in tris) { mn = Vector2.Min(mn, uvs[t]); mx = Vector2.Max(mx, uvs[t]); }
                        var b = mesh.bounds.size; var ls = r.transform.lossyScale;
                        sb.Append($" uv={mn}..{mx} meshGröße={Vector3.Scale(b, ls)}");
                    }
                    else sb.Append(" (Mesh nicht lesbar)");
                }
                LethalFlowPlugin.Log.LogInfo(sb.ToString());
                LethalFlowPlugin.Log.LogInfo($"Drohnen-Ansicht: Kamera bereit ({cam.targetTexture.width}×{cam.targetTexture.height}, Vanilla {vanillaTex.width}×{vanillaTex.height}, Anzeige: {raws.Count} UI-Bild(er) [{string.Join(", ", raws.ConvertAll(x => x.name))}], {rends.Count} Material(e) [{string.Join(", ", rends.ConvertAll(x => x.r.name + "/" + string.Join("+", x.props)))}]{(found ? "" : " – nicht gefunden, nutze Vanilla-Textur")}, {DroneView.fps.Value:0} Bilder/s).");
            }
            return true;
        }

        // 0.13.1: Test 06.11.: mit Drohne Ruckler bis 83 ms (nur bei offenen Rollläden). Vermutung: die Zusatzkamera
        // rendert Schatten der Schiffslampen, Volumen-Nebel, Spiegelungen usw. komplett neu. Für ein kleines Monitorbild
        // braucht es das alles nicht.
        internal static void Lean(HDAdditionalCameraData d)
        {
            d.customRenderingSettings = true;
            void Off(FrameSettingsField f)
            {
                d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                d.renderingPathCustomFrameSettings.SetEnabled(f, false);
            }
            Off(FrameSettingsField.ShadowMaps);
            Off(FrameSettingsField.ContactShadows);
            Off(FrameSettingsField.ScreenSpaceShadows);
            Off(FrameSettingsField.Volumetrics);
            Off(FrameSettingsField.ReprojectionForVolumetrics);
            Off(FrameSettingsField.SSR);
            Off(FrameSettingsField.SSAO);
            Off(FrameSettingsField.SSGI);
            Off(FrameSettingsField.Transmission);
            Off(FrameSettingsField.MotionVectors);
            Off(FrameSettingsField.ObjectMotionVectors);
            Off(FrameSettingsField.Decals);
            Off(FrameSettingsField.TransparentsWriteMotionVector);
            Off(FrameSettingsField.MotionBlur);
            Off(FrameSettingsField.DepthOfField);
            Off(FrameSettingsField.Refraction);
            Off(FrameSettingsField.Distortion);
            Off(FrameSettingsField.CustomPass);
        }

        // Drohne hinter dem Schiff (von der Planetenseite weg), leicht erhöht. Blickrichtung genau zwischen Schiff und
        // Planet, damit beide im Bild sind. Richtung immer aus der echten Planeten-Position (Tür, Links, Vanilla).
        // 0.41: Platz kommt aus DroneBody (gemeinsame Netzwerk-Uhr, gleiches Modell für alle). Ist das Modell an,
        // sitzt die Kamera genau im Modell; sonst der berechnete Orbit-Platz wie bisher.
        private void Place(StartOfRound sor)
        {
            Vector3 pos; Quaternion look;
            if (DroneBody.HasPose) { pos = DroneBody.Pos; look = DroneBody.Look; }
            else if (!DroneBody.OrbitPose(sor, out pos, out look)) return;
            DroneBody.HideFrom.Add(cam);
            cam.transform.SetPositionAndRotation(pos, look);
            if (lamp != null) lamp.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(sor.elevatorTransform.position - pos, sor.elevatorTransform.up));
        }

        // ---------- 0.67: Bodycam ----------
        private BodyCam.Kind bodyKind;
        private PlayerControllerB bodyPlayer, lastPlayer;
        private Transform bodyBooster;
        private bool bodyMode, bodyRendering;
        private int droneMask; private float droneNear, droneFov;
        private Light bodyLamp;

        // ---------- Mond: Einstellungen der Spielerkamera ----------
        private bool moon, indoors;
        private float droneFar, doorElapsed;
        private const float DoorFps = 15f;
        private Light sun, sunFill;   // für dieses Kamerabild abgeschaltet

        /// <summary>Kamera zwischen Orbit (Vorlage Außenkamera) und Mond (Vorlage Spielerkamera) umstellen. false = Spielerkamera noch nicht da.</summary>
        private bool SetMoon(bool on)
        {
            if (moon == on) return true;
            if (on)
            {
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                var src = me != null && me.gameplayCamera != null ? me.gameplayCamera.GetComponent<HDAdditionalCameraData>() : null;
                if (src == null) return false;
                src.CopyTo(hd);
                cam.cullingMask = BodyCam.CullingMask(me) | 1 << MoonCam.Layer;
                MoonCam.Far(cam, true);
            }
            else
            {
                var src = screen.cam.GetComponent<HDAdditionalCameraData>();
                if (src != null) src.CopyTo(hd);
                Lean(hd);
                cam.cullingMask = droneMask;
                MoonCam.Far(cam, false);
                cam.farClipPlane = droneFar;
                MoonCam.WeatherOff(cam);
            }
            hd.hasPersistentHistory = true;
            moon = on;
            return true;
        }

        private void SetMode(bool body)
        {
            if (body && bodyPlayer != lastPlayer) { lastPlayer = bodyPlayer; LethalFlowPlugin.Log.LogInfo("Bodycam: Ziel " + (bodyPlayer != null ? bodyPlayer.playerUsername : bodyBooster != null ? "Radar-Booster" : "?") + $" ({bodyKind})."); }
            if (body == bodyMode) return;
            bodyMode = body;
            if (body)
            {
                LethalFlowPlugin.Log.LogInfo("Bodycam: an.");
                cam.nearClipPlane = 0.01f; cam.fieldOfView = 65f;
            }
            else { cam.nearClipPlane = droneNear; cam.fieldOfView = droneFov; lastPlayer = null; }
        }

        private void PlaceBody()
        {
            if (bodyKind == BodyCam.Kind.Player && bodyPlayer != null && bodyPlayer.gameplayCamera != null)
            {
                var t = bodyPlayer.gameplayCamera.transform;
                cam.transform.SetPositionAndRotation(t.TransformPoint(BodyCam.HeadOffset), t.rotation);
            }
            else if (bodyKind == BodyCam.Kind.Booster && bodyBooster != null)
                cam.transform.SetPositionAndRotation(bodyBooster.position + Vector3.up * 0.6f, Quaternion.Euler(10f, Time.time * 60f % 360f, 0f));
        }

        private void BodyBegin(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
        {
            // HDRP bereitet erst alle Kameras vor und zeichnet dann. Kommt nach unserer noch eine, muss für sie wieder alles normal sein.
            if (c != cam) { if (bodyRendering) BodyDone(); return; }
            if (!bodyMode) return;
            try
            {
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                BodyCam.Hide(bodyKind == BodyCam.Kind.Player ? bodyPlayer : null, me);
                bodyRendering = true;
                // Die Sonne richtet sich im Spiel nach dem eigenen Spieler. Ohne Schatten schiene sie sonst durch Wände und Schiffsdach.
                bool inShip = bodyKind == BodyCam.Kind.Player && bodyPlayer != null && bodyPlayer.isInHangarShipRoom;
                var tod = TimeOfDay.Instance;
                if (tod != null && (indoors || inShip))
                {
                    if (tod.sunDirect != null && tod.sunDirect.enabled) { sun = tod.sunDirect; sun.enabled = false; }
                    if (indoors && tod.sunIndirect != null && tod.sunIndirect.enabled) { sunFill = tod.sunIndirect; sunFill.enabled = false; }
                }
                if (bodyLamp != null) bodyLamp.enabled = bodyKind == BodyCam.Kind.Player && bodyPlayer != null && bodyPlayer.isInsideFactory;
            }
            catch (System.Exception e) { if (!bodyError) { bodyError = true; LethalFlowPlugin.Log.LogWarning("Bodycam: " + e); } }
        }
        private bool bodyError;

        private void BodyEnd(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c)
        {
            if (c == cam && bodyRendering) BodyDone();
        }

        private void BodyDone()
        {
            bodyRendering = false;
            BodyCam.Restore();
            if (bodyLamp != null) bodyLamp.enabled = false;
            if (sun != null) { sun.enabled = true; sun = null; }
            if (sunFill != null) { sunFill.enabled = true; sunFill = null; }
        }

        private Texture shown;
        private void ShowTex(Texture t)
        {
            if (rt == null || t == shown) return;
            shown = t;
            onScreen = t != vanillaTex;
            foreach (var ri in raws) if (ri != null) ri.texture = t;
            foreach (var (r, index, props) in rends)
            {
                if (r == null) continue;
                var block = new MaterialPropertyBlock();
                if (t != vanillaTex) foreach (var n in props) block.SetTexture(n, t);
                r.SetPropertyBlock(block, index);
            }
        }

        private void Show(bool on)
        {
            if (rt == null) return;
            ShowTex(on ? (Texture)rt : vanillaTex);
        }

        private bool active;

        private void Off()
        {
            Picture = null;
            if (active) { active = false; LethalFlowPlugin.Log.LogInfo("Drohnen-Ansicht: aus."); }
            if (cam != null) cam.enabled = false;
            if (bodyRendering) BodyDone();
            MoonCam.WeatherOff(cam);
            Show(false);
            if (tookOver)
            {
                tookOver = false;
                // Im Orbit nicht freigeben: Dort hat das Spiel die Außenkamera selbst abgeschaltet, sonst liefe sie ohne Skill weiter
                var sor = StartOfRound.Instance;
                if (screen != null && (sor == null || !sor.inShipPhase)) screen.overrideCameraForOtherUse = false;
            }
            // Altes Bild löschen, damit beim nächsten Orbit nicht kurz eine alte Szene aufblitzt
            if (rt != null && wasShown) { wasShown = false; var prev = RenderTexture.active; RenderTexture.active = rt; GL.Clear(true, true, Color.black); RenderTexture.active = prev; }
        }
        private bool wasShown, tookOver;
        private Renderer doorScreen; private UnityEngine.UI.RawImage doorRawRef;
        /// <summary>UI-Türmonitor: sichtbar, wenn der nähere der beiden Monitor-Meshes im Bild ist.</summary>
        private bool DoorMeshVisible(ManualCameraRenderer scr)
        {
            if (doorRawRef == null) return false;
            var p = doorRawRef.transform.position;
            MeshRenderer m = scr.mesh, m2 = scr.mesh2;
            if (m == null) return m2 == null || m2.isVisible;
            if (m2 == null) return m.isVisible;
            return Vector3.Distance(m.bounds.center, p) < Vector3.Distance(m2.bounds.center, p) ? m.isVisible : m2.isVisible;
        }
        private Light lamp;
        private void LampOn(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) { if (lamp != null) lamp.enabled = c == cam && !bodyMode; }
        private void LampOff(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) { if (lamp != null && c == cam) lamp.enabled = false; }

        private void DropCam()
        {
            Picture = null;
            if (bodyRendering) BodyDone();
            MoonCam.WeatherOff(cam);
            Show(false);
            onScreen = false; shown = null; bodyMode = false; bodyLamp = null;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BodyBegin;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= BodyEnd;
            if (cam != null) Object.Destroy(cam.gameObject);
            cam = null; Cam = null; hd = null;
            if (lamp != null)
            {
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= LampOn;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= LampOff;
                Object.Destroy(lamp.gameObject); lamp = null;
            }
            if (rt != null) { rt.Release(); Object.Destroy(rt); rt = null; }
            raws.Clear(); rends.Clear();
        }
    }
}

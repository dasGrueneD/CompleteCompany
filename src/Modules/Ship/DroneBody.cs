// Sichtbare Drohne (08.11.2026; baut auf der Drohnen-Ansicht 0.13 auf)
//
// Die Drohnen-Ansicht hatte bisher nur eine unsichtbare Kamera hinter dem Schiff. Jetzt fliegt dort ein grobes
// Drohnen-Modell (Würfel, Zylinder, Kugeln – absichtlich einfach): Rumpf, 4 Arme mit drehenden Rotoren, Kamera-Kugel
// vorne unten, blinkende Positionslichter (rot/grün) und ein weißes Blitzlicht oben, damit man sie im dunklen All sieht.
//
//  - Orbit: genau dort, wo die Monitor-Kamera sitzt (das Monitorbild IST der Blick der Drohne). Wer im All auf den
//    Laufsteg geht (Im All nach draußen), sieht sie hinter dem Schiff schweben.
//  - Mond: sie parkt über dem Schiffsdach und kreist langsam. Die Monitor-Kamera bleibt gelandet aus wie bisher
//    (sonst würde die Drohne Monster am Schiff verraten).
//  - Start/Landung: sie fliegt weich zwischen beiden Plätzen hin und her und bleibt dabei am Schiff.
//
// Mehrspieler: KEIN Netzwerk nötig. Die Position wird auf jedem PC gleich aus Dingen berechnet, die das Spiel schon
// synct (Schiff, Planet, Phase) plus der gemeinsamen Netzwerk-Uhr (ServerTime) für Schwenk und Kreisen. Alle sehen
// die Drohne also am selben Platz. Spieler ohne LethalFlow sehen nichts (und können ohnehin nicht beitreten).
// Keine Collider: man kann nicht dagegen laufen, sie blockiert keine Klicks und keine Physik.

using BepInEx.Configuration;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class DroneBody
    {
        internal static ConfigEntry<bool> visible;
        internal static ConfigEntry<float> size, hoverHeight, circleRadius, selfLight;

        // Aktueller Platz der Drohne (Kamera sitzt hier). DroneRunner liest das, damit Bild und Modell übereinstimmen.
        internal static bool HasPose;
        internal static Vector3 Pos;
        internal static Quaternion Look = Quaternion.identity;
        // 0.78.3: Mündung des kleinen Geschützes vorne (für die Schussspur bei den anderen)
        internal static bool HasMuzzle;
        internal static Vector3 Muzzle;
        // Kameras, die im Modell sitzen (Drohnenkamera, Kopf-Kamera der Radarkarte) – für sie das Modell ausblenden.
        internal static readonly System.Collections.Generic.HashSet<Camera> HideFrom = new System.Collections.Generic.HashSet<Camera>();

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Drohne";
            visible = c.Bind(S, "Sichtbar", true, "Die Drohne als Modell zeigen (im All hinter dem Schiff, auf dem Mond über dem Dach). Nur Optik, lokal.");
            size = c.Bind(S, "Größe", 1.5f, new ConfigDescription("Größe des Modells (1 = ca. 1 m breit).", new AcceptableValueRange<float>(0.5f, 4f)));
            hoverHeight = c.Bind(S, "Höhe über dem Dach (Mond)", 4f, new ConfigDescription("Wie hoch die Drohne gelandet über dem Schiffsdach schwebt (Meter).", new AcceptableValueRange<float>(1f, 20f)));
            circleRadius = c.Bind(S, "Kreis (Mond)", 3f, new ConfigDescription("Wie groß der Kreis ist, den sie gelandet über dem Dach fliegt (0 = steht still).", new AcceptableValueRange<float>(0f, 15f)));
            selfLight = c.Bind(S, "Eigenlicht (Lumen)", 300f, new ConfigDescription("Kleines Licht, das nur die Drohne selbst anstrahlt, damit sie im dunklen All orange statt schwarz ist (0 = aus).", new AcceptableValueRange<float>(0f, 5000f)));

            DroneRadar.Install();
            DroneLoot.Install();
            try { DronePilot.Install(); } catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Drohnenpilot: " + e); }   // 0.69.6

            var go = new GameObject("LethalFlow Drohnen-Modell");
            Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<DroneBodyRunner>();
            Holder = go.transform;
        }
        internal static Transform Holder;   // 1.6.2: Schattenwelt blendet die Drohne lokal aus

        // Gemeinsame Uhr: auf allen PCs gleich, solange man in einer Lobby ist.
        internal static float SharedTime
        {
            get
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.IsListening) return (float)(nm.ServerTime.Time % 100000.0);
                return Time.time;
            }
        }

        // Orbit-Platz, identisch zur bisherigen Drohnen-Ansicht (0.13): hinter dem Schiff, seitlich, leicht erhöht,
        // Blick genau zwischen Schiff und Planet.
        internal static bool OrbitPose(StartOfRound sor, out Vector3 pos, out Quaternion look)
        {
            pos = default; look = Quaternion.identity;
            if (sor.elevatorTransform == null || sor.currentPlanetPrefab == null) return false;
            Transform ship = sor.elevatorTransform;
            Vector3 s = ship.position;
            Vector3 p = sor.currentPlanetPrefab.transform.position;
            Vector3 up = ship.up;
            Vector3 dir = Vector3.ProjectOnPlane(p - s, up);
            if (dir.sqrMagnitude < 0.01f) dir = ship.forward;
            dir.Normalize();
            float d = DroneView.distance != null ? DroneView.distance.Value : 30f;
            float swayDeg = DroneView.swayDegrees != null ? DroneView.swayDegrees.Value : 10f;
            float swaySec = DroneView.swaySeconds != null ? DroneView.swaySeconds.Value : 60f;
            float side = DroneView.sideDegrees != null ? DroneView.sideDegrees.Value : 45f;
            float sway = swayDeg * Mathf.Sin(SharedTime * 2f * Mathf.PI / swaySec);
            Vector3 back = Quaternion.AngleAxis(side + sway, up) * -dir;
            pos = s + back * d + up * (d * 0.6f);
            Vector3 l = ((s - pos).normalized + (p - pos).normalized).normalized;
            look = Quaternion.LookRotation(l, up);
            return true;
        }

        // Mond-Platz: über der Dachmitte (gemessen im Orbit: Schiffsmitte liegt vom elevatorTransform aus bei
        // (1.5, 4.2, -6.4), Dach-Oberkante ≈ 6.9 darüber), langsamer Kreis, leichtes Wippen, Blick nach außen.
        internal static bool MoonPose(StartOfRound sor, out Vector3 pos, out Quaternion look)
        {
            pos = default; look = Quaternion.identity;
            if (sor.elevatorTransform == null) return false;
            Transform ship = sor.elevatorTransform;
            float t = SharedTime;
            float a = t * 2f * Mathf.PI / 40f;
            float r = circleRadius.Value;
            var local = new Vector3(1.5f + Mathf.Cos(a) * r, 6.9f + hoverHeight.Value + Mathf.Sin(t * 1.3f) * 0.25f, -6.4f + Mathf.Sin(a) * r);
            pos = ship.TransformPoint(local);
            // Blick tangential + leicht nach unten (sie "bewacht" das Schiff)
            Vector3 tangent = ship.TransformDirection(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)));
            if (r < 0.1f) tangent = ship.forward;
            look = Quaternion.LookRotation(tangent - ship.up * 0.35f, ship.up);
            return true;
        }
    }

    internal class DroneBodyRunner : MonoBehaviour
    {
        private Transform root, gimbal, gun, muzzle;
        private readonly Transform[] rotors = new Transform[4];
        private Renderer[] renderers;
        private Material blinkRed, blinkGreen, strobe, flame, flameCore;
        private readonly System.Collections.Generic.List<Transform> flames = new System.Collections.Generic.List<Transform>();
        private Color red = new Color(1f, 0.08f, 0.05f), green = new Color(0.1f, 1f, 0.2f), white = new Color(1f, 1f, 1f);
        private bool hookOn, shown;

        // Ship-lokal geglättet, damit sie bei Start/Landung am Schiff bleibt und trotzdem weich umzieht.
        private Vector3 localPos;
        private Quaternion localRot = Quaternion.identity;
        private bool havePose;
        private Transform lastShip;

        private void Update()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.elevatorTransform == null || GameNetworkManager.Instance == null
                || sor.localPlayerController == null)
            { Hide(); return; }

            bool orbit = sor.inShipPhase && !sor.shipHasLanded;
            bool pilotSkill = DronePilot.Installed && Skills.Skills.Has("SCH-7");
            // 0.78.3: wenn jemand fliegt oder sie draußen steht, sehen sie alle
            bool inUse = DronePilot.Installed && (DronePilot.Active || DronePilot.Parked);
            if (Skills.Skills.Active && !inUse && !Skills.Skills.Has("SCH-6") && !pilotSkill) { Hide(); return; }   // 0.69 Kameradrohne
            Vector3 pos = default; Quaternion look = Quaternion.identity;
            // 0.43: Beute-Flug (DroneLoot) hat Vorrang, ohne Glättung (alle PCs spielen denselben Flug ab)
            // 0.69.6: selbst geflogen (Drohnenpilot) vor Beute-Flug; Gewitter = Standby auf dem Dach
            bool storm = DronePilot.Installed && DronePilot.Storm(sor);
            bool flying = DronePilot.Installed && DronePilot.Tick(sor, out pos, out look);
            if (!flying) flying = DroneLoot.Installed && DroneLoot.Tick(sor, out pos, out look);
            bool ok = flying || (orbit ? DroneBody.OrbitPose(sor, out pos, out look) : storm ? DronePilot.RoofPose(sor, out pos, out look) : DroneBody.MoonPose(sor, out pos, out look));
            if (!ok) { Hide(); return; }

            Transform ship = sor.elevatorTransform;
            Vector3 tLocal = ship.InverseTransformPoint(pos);
            Quaternion tRot = Quaternion.Inverse(ship.rotation) * look;
            if (!havePose || lastShip != ship || flying) { localPos = tLocal; localRot = tRot; havePose = true; lastShip = ship; }
            else if ((tLocal - localPos).sqrMagnitude > 4f)
            {
                // 0.78.3: nach dem Aussteigen fliegt sie von dort, wo der Pilot sie gelassen hat, sichtbar zurück
                // (erst steigen, dann mit Fluggeschwindigkeit geradeaus, Nase in Flugrichtung)
                Vector3 to = tLocal - localPos;
                float dt = Time.deltaTime;
                float y = Mathf.MoveTowards(localPos.y, tLocal.y, 7f * dt);
                Vector2 h = Vector2.MoveTowards(new Vector2(localPos.x, localPos.z), new Vector2(tLocal.x, tLocal.z), (Mathf.Abs(to.y) > 3f && to.y > 0f ? 4f : 11f) * dt);
                localPos = new Vector3(h.x, y, h.y);
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                Quaternion face = flat.sqrMagnitude > 1f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : tRot;
                localRot = Quaternion.Slerp(localRot, face, 1f - Mathf.Exp(-dt * 3f));
            }
            else
            {
                // ca. 3-5 s für den Weg Orbit-Platz ↔ Dach (30 m), danach steht sie genau auf dem Ziel
                float k = 1f - Mathf.Exp(-Time.deltaTime * 1.2f);
                localPos = Vector3.Lerp(localPos, tLocal, k);
                localRot = Quaternion.Slerp(localRot, tRot, k);
            }
            Vector3 wPos = ship.TransformPoint(localPos);
            Quaternion wLook = ship.rotation * localRot;

            DroneBody.HasPose = true;
            DroneBody.Pos = wPos;
            DroneBody.Look = wLook;
            // Radarziel auf ALLEN PCs gleich (unabhängig von "Sichtbar"), sonst stimmen die Ziel-Nummern nicht überein.
            DroneRadar.Tick(sor, wPos, wLook);

            if (!DroneBody.visible.Value) { HideModel(); return; }
            if (root == null) Build();

            // Rumpf bleibt waagerecht (nur Drehung um die Hochachse) und neigt sich ein wenig in Flugrichtung,
            // die Kamera-Kugel folgt dem echten Blick.
            Vector3 up = ship.up;
            Vector3 fwd = Vector3.ProjectOnPlane(wLook * Vector3.forward, up);
            if (fwd.sqrMagnitude < 0.001f) fwd = ship.forward;
            root.SetPositionAndRotation(wPos, Quaternion.LookRotation(fwd, up) * Quaternion.Euler(6f, 0f, 0f));
            root.localScale = Vector3.one * DroneBody.size.Value;
            gimbal.rotation = wLook;
            // 0.78.3: Geschütz nur mit Kampfpilot, zielt mit dem Blick
            bool armed = DronePilot.Installed && (!Skills.Skills.Active || Skills.Skills.Has("NEU-2"));
            if (gun != null)
            {
                if (gun.gameObject.activeSelf != armed) gun.gameObject.SetActive(armed);
                gun.rotation = wLook;
                DroneBody.HasMuzzle = armed; DroneBody.Muzzle = muzzle.position;
            }

            // 0.44.3: im All Düsen an, Rotoren aus; sonst umgekehrt
            bool space = sor.inShipPhase && !sor.shipHasLanded && !DroneLoot.Busy;
            float flick = 0.8f + 0.2f * Mathf.PerlinNoise(Time.time * 18f, 0.3f);
            foreach (var f in flames)
            {
                if (f == null) continue;
                if (f.gameObject.activeSelf != space) f.gameObject.SetActive(space);
                if (space) f.localScale = new Vector3(1f, f.name == "Steuerflamme" ? flick : 1f, f.name == "Steuerflamme" ? 1f : flick);
            }
            float spin = space || storm ? 0f : Time.deltaTime * 1800f;
            for (int i = 0; i < rotors.Length; i++) if (rotors[i] != null) rotors[i].Rotate(0f, (i % 2 == 0 ? spin : -spin), 0f, Space.Self);

            // Positionslichter: rot/grün 1 s an, 1 s aus; Blitz oben alle 1,5 s kurz
            float st = DroneBody.SharedTime;
            bool nav = (st % 2f) < 1f;
            SetColor(blinkRed, nav ? red * 4f : red * 0.15f);
            SetColor(blinkGreen, nav ? green * 4f : green * 0.15f);
            SetColor(strobe, (st % 1.5f) < 0.08f ? white * 12f : white * 0.1f);

            Show();
        }

        private void Show()
        {
            if (shown) return;
            shown = true;
            root.gameObject.SetActive(true);
            if (!hookOn)
            {
                hookOn = true;
                RenderPipelineManager.beginCameraRendering += BeforeCam;
                RenderPipelineManager.endCameraRendering += AfterCam;
            }
            LethalFlowPlugin.Log.LogInfo("Drohne: Modell sichtbar.");
        }

        private void Hide()
        {
            DroneRadar.Untrack();
            DroneBody.HasPose = false; DroneBody.HasMuzzle = false;
            havePose = false;
            HideModel();
        }

        private void HideModel()
        {
            if (!shown) return;
            shown = false;
            if (root != null) root.gameObject.SetActive(false);
        }

        // Die Drohnenkamera sitzt mitten im Modell – für sie das Modell kurz ausblenden.
        private void BeforeCam(ScriptableRenderContext ctx, Camera c)
        {
            if (renderers == null || c == null || !DroneBody.HideFrom.Contains(c)) return;
            foreach (var r in renderers) if (r != null) r.enabled = false;
        }
        private void AfterCam(ScriptableRenderContext ctx, Camera c)
        {
            if (renderers == null || c == null || !DroneBody.HideFrom.Contains(c)) return;
            foreach (var r in renderers) if (r != null) r.enabled = true;
        }

        private void OnDestroy()
        {
            if (!hookOn) return;
            RenderPipelineManager.beginCameraRendering -= BeforeCam;
            RenderPipelineManager.endCameraRendering -= AfterCam;
        }

        // ---------- Modell aus Grundformen ----------
        private void Build()
        {
            root = new GameObject("Drohne").transform;
            root.SetParent(transform, false);

            var dark = Lit(new Color(0.18f, 0.19f, 0.21f), 0.5f, 0.6f);
            var hull = Lit(new Color(0.85f, 0.55f, 0.12f), 0.2f, 0.45f);   // Company-Orange
            var rotorMat = Lit(new Color(0.08f, 0.08f, 0.08f), 0.1f, 0.3f);
            var lens = Unlit(new Color(0.3f, 0.7f, 1f) * 2f);
            blinkRed = Unlit(red); blinkGreen = Unlit(green); strobe = Unlit(white);

            // Rumpf: flache Box + Deckel
            // 0.44.3: oranger Kasten kleiner (vorher 0,42×0,14×0,55)
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0f, 0f), new Vector3(0.30f, 0.11f, 0.40f), Quaternion.identity, hull);
            Part(PrimitiveType.Cube, root, new Vector3(0f, 0.075f, -0.03f), new Vector3(0.22f, 0.05f, 0.26f), Quaternion.identity, dark);
            // Akku hinten
            Part(PrimitiveType.Cube, root, new Vector3(0f, -0.01f, -0.25f), new Vector3(0.18f, 0.08f, 0.10f), Quaternion.identity, dark);

            // 0.44.3: Düsen fürs All. Zwei Haupt-Düsen hinten, vier kleine unter den Motoren.
            // Die Flammen (blau, flackernd) brennen nur im Orbit; dort stehen die Rotoren still (kein Luft im All).
            var flameMat = Unlit(new Color(0.35f, 0.65f, 1f) * 4f);
            var coreMat = Unlit(new Color(0.9f, 0.95f, 1f) * 6f);
            flame = flameMat; flameCore = coreMat;
            for (int s = -1; s <= 1; s += 2)
            {
                var nz = new Vector3(0.09f * s, 0f, -0.31f);
                Part(PrimitiveType.Cylinder, root, nz, new Vector3(0.08f, 0.05f, 0.08f), Quaternion.Euler(90f, 0f, 0f), dark);
                Part(PrimitiveType.Cylinder, root, nz + new Vector3(0f, 0f, -0.05f), new Vector3(0.06f, 0.005f, 0.06f), Quaternion.Euler(90f, 0f, 0f), coreMat);
                var f = new GameObject("Flamme").transform;
                f.SetParent(root, false);
                f.localPosition = nz + new Vector3(0f, 0f, -0.06f);
                Part(PrimitiveType.Sphere, f, new Vector3(0f, 0f, -0.12f), new Vector3(0.06f, 0.06f, 0.24f), Quaternion.identity, flameMat);
                Part(PrimitiveType.Sphere, f, new Vector3(0f, 0f, -0.06f), new Vector3(0.035f, 0.035f, 0.12f), Quaternion.identity, coreMat);
                flames.Add(f);
            }

            // 4 Arme diagonal, Motoren, Rotoren
            float arm = 0.5f;
            for (int i = 0; i < 4; i++)
            {
                float ang = 45f + 90f * i;
                var rot = Quaternion.Euler(0f, ang, 0f);
                Vector3 dirv = rot * Vector3.forward;
                Part(PrimitiveType.Cube, root, dirv * (arm * 0.5f), new Vector3(0.05f, 0.04f, arm), rot, dark);
                Vector3 tip = dirv * arm;
                Part(PrimitiveType.Cylinder, root, tip + Vector3.up * 0.03f, new Vector3(0.07f, 0.04f, 0.07f), Quaternion.identity, dark);
                var hub = new GameObject("Rotor" + i).transform;
                hub.SetParent(root, false);
                hub.localPosition = tip + Vector3.up * 0.08f;
                // Rotor = flache Scheibe (Unschärfe) + 2 Blätter
                Part(PrimitiveType.Cylinder, hub, Vector3.zero, new Vector3(0.36f, 0.002f, 0.36f), Quaternion.identity, rotorMat);
                Part(PrimitiveType.Cube, hub, Vector3.up * 0.005f, new Vector3(0.38f, 0.008f, 0.04f), Quaternion.identity, rotorMat);
                rotors[i] = hub;
                // Positionslichter: vorne links rot, vorne rechts grün (wie bei Flugzeugen)
                if (i == 3) Part(PrimitiveType.Sphere, root, tip + Vector3.down * 0.02f, Vector3.one * 0.06f, Quaternion.identity, blinkRed);
                if (i == 0) Part(PrimitiveType.Sphere, root, tip + Vector3.down * 0.02f, Vector3.one * 0.06f, Quaternion.identity, blinkGreen);
                // kleine Steuerdüse unter dem Motor (Flamme nach unten)
                Part(PrimitiveType.Cylinder, root, tip + Vector3.down * 0.035f, new Vector3(0.045f, 0.02f, 0.045f), Quaternion.identity, dark);
                var sf = new GameObject("Steuerflamme").transform;
                sf.SetParent(root, false);
                sf.localPosition = tip + Vector3.down * 0.06f;
                Part(PrimitiveType.Sphere, sf, new Vector3(0f, -0.05f, 0f), new Vector3(0.03f, 0.1f, 0.03f), Quaternion.identity, flame);
                flames.Add(sf);
            }

            // Blitzlicht oben
            Part(PrimitiveType.Sphere, root, new Vector3(0f, 0.14f, -0.1f), Vector3.one * 0.05f, Quaternion.identity, strobe);

            // Kamera: Gimbal vorne unten, Kugel + leuchtende Linse
            gimbal = new GameObject("Gimbal").transform;
            gimbal.SetParent(root, false);
            gimbal.localPosition = new Vector3(0f, -0.12f, 0.2f);
            Part(PrimitiveType.Sphere, gimbal, Vector3.zero, Vector3.one * 0.14f, Quaternion.identity, dark);
            Part(PrimitiveType.Cylinder, gimbal, new Vector3(0f, 0f, 0.065f), new Vector3(0.07f, 0.01f, 0.07f), Quaternion.Euler(90f, 0f, 0f), lens);

            // 0.78.3: kleines Geschütz vorne am Rumpf, ein dünner Lauf, aus dem die Schüsse kommen
            gun = new GameObject("Geschuetz").transform;
            gun.SetParent(root, false);
            gun.localPosition = new Vector3(0f, 0f, 0.2f);
            Part(PrimitiveType.Cube, gun, new Vector3(0f, 0f, 0.025f), new Vector3(0.07f, 0.06f, 0.06f), Quaternion.identity, dark);
            Part(PrimitiveType.Cylinder, gun, new Vector3(0f, 0f, 0.16f), new Vector3(0.025f, 0.12f, 0.025f), Quaternion.Euler(90f, 0f, 0f), dark);
            Part(PrimitiveType.Cylinder, gun, new Vector3(0f, 0f, 0.275f), new Vector3(0.035f, 0.012f, 0.035f), Quaternion.Euler(90f, 0f, 0f), dark);
            muzzle = new GameObject("Muendung").transform;
            muzzle.SetParent(gun, false);
            muzzle.localPosition = new Vector3(0f, 0f, 0.29f);

            // Kufen
            for (int s = -1; s <= 1; s += 2)
            {
                Part(PrimitiveType.Cube, root, new Vector3(0.14f * s, -0.12f, 0f), new Vector3(0.02f, 0.12f, 0.02f), Quaternion.identity, dark);
                Part(PrimitiveType.Cube, root, new Vector3(0.14f * s, -0.18f, 0f), new Vector3(0.025f, 0.02f, 0.45f), Quaternion.identity, dark);
            }

            // 0.41.1: Test 0.41.0: im dunklen All war der Rumpf nur eine dunkelrote Silhouette. Kleines Eigenlicht ohne
            // Schatten, Reichweite nur ums Modell (das Schiff 30 m weiter bleibt unberührt).
            var lg = new GameObject("Eigenlicht").transform;
            lg.SetParent(root, false);
            lg.localPosition = new Vector3(0f, 0.6f, 0.4f);
            var lamp = lg.gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.92f, 0.8f);
            var hd = lg.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            hd.SetIntensity(DroneBody.selfLight.Value, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
            hd.range = 2.5f;
            hd.EnableShadows(false);
            hd.affectsVolumetric = false;
            lamp.enabled = DroneBody.selfLight.Value > 0f;

            renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            root.gameObject.SetActive(false);
            LethalFlowPlugin.Log.LogInfo($"Drohne: Modell gebaut ({renderers.Length} Teile).");
        }

        private static void Part(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.name = type.ToString();
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Material Lit(Color c, float metal, float smooth)
        {
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return Unlit(c * 0.6f);
            var m = new Material(sh) { name = "LethalFlow Drohne Lit" };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Smoothness", smooth);
            return m;
        }

        private static Material Unlit(Color c)
        {
            var sh = Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
            var m = new Material(sh) { name = "LethalFlow Drohne Licht" };
            SetColor(m, c);
            return m;
        }

        private static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }
}

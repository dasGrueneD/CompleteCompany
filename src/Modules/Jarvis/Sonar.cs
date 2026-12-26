// Skill „Sonar-Karte“ (JAR-16): eigene Nahbereichskarte in der Jarvis-Anzeige, nur Wände, Türen und Objekte im Puls, keine Monster.
// Vorlage: entwuerfe/jarvis-hud-modelle, Artefakt v9 (renderMap). Rein lokal, kein Netzwerk.
// Kartenbild „Schiffskarte“ (Standard): das grüne Bild der Radarkarte aus ShipMap, darüber eigene Zeichen, ohne Puls.
// Kartenbild „Linien“ und in den Höhlen der Mine: keine zweite Kamera. Der Grundriss sind die Ränder des Lauf-Netzes (NavMesh), das jeder PC beim Landen ohnehin baut.
//   Einmal je Mond werden die Randkanten im Hintergrund herausgesucht, pro Puls die in der Nähe geprüft und als Linien gezeichnet.
// Drohnen-Sonar („Jarvis, Drohne Sonar“): 5 s lang dieselbe Karte um die Drohne herum, dort mit Monstern.
// Im Orbit gibt es kein Sonar, dafür mit Lastendrohne und Bullaugen das Bild der Drohnenkamera (Sonar.Film).

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay.Feel;
using LethalFlow.Modules.Gameplay.Shadow;
using LethalFlow.Modules.Ship;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Sonar
    {
        internal const string Id = "JAR-16";
        internal static ConfigEntry<float> CfgPulse;
        internal static ConfigEntry<bool> CfgFilm;
        internal static ConfigEntry<MapLook> CfgLook;
        private static float droneUntil;

        internal enum Kind { None, Map, Film }

        internal static int Level => Skills.Skills.Level(Id);
        internal static float Range => Skills.Skills.Value(Id, 10f, 10f, 15f, 20f);
        internal static bool DroneOn => Time.unscaledTime < droneUntil && DroneBody.HasPose;

        /// <summary>Was gehört gerade in den Kartenplatz der Anzeige?</summary>
        internal static Kind Now
        {
            get
            {
                var sor = StartOfRound.Instance;
                if (sor == null || !Jarvis.Unlocked || Level <= 0) return Kind.None;
                if (!sor.inShipPhase) return Kind.Map;
                return CfgFilm.Value && Skills.Skills.Has("SCH-6") && Skills.Skills.Has("SCH-1") && sor.currentPlanetPrefab != null ? Kind.Film : Kind.None;
            }
        }

        internal static void Install(ConfigFile c, string section)
        {
            CfgLook = c.Bind(section, "Kartenbild", MapLook.Schiffskarte, "Skill Sonar-Karte: Schiffskarte = grüne Karte wie auf dem Schiffsmonitor, aber ohne Monster und Beute. Linien = nur Wände als orange Linien mit Puls (spart Leistung). Gilt sofort.");
            CfgPulse = c.Bind(section, "Sonar-Puls alle (Sekunden)", 4f, new ConfigDescription("Skill Sonar-Karte: so oft läuft ein neuer Puls über die Karte (nur beim Kartenbild Linien).", new AcceptableValueRange<float>(2f, 8f)));
            CfgFilm = c.Bind(section, "Drohnenbild im Orbit", true, "Skill Sonar-Karte: Im Orbit zeigt der Kartenplatz schwach das Bild der Drohnenkamera (braucht Lastendrohne und Bullaugen).");
        }

        // ---------- Sprachbefehl ----------
        internal static bool Wants(List<string> w)
        {
            bool H(params string[] a) { foreach (var x in a) if (w.Contains(x)) return true; return false; }
            bool looks = H("sieht", "siehts", "sieht's", "aussieht");
            if (H("drohne", "drone")) return looks || H("sonar", "kamera", "zeig", "zeige", "zeigen", "karte");
            return H("schiff") && H("wie") && looks;
        }

        internal static string Command(PlayerControllerB me)
        {
            var lk = Commands.Lock(Id) ?? Commands.Lock("SCH-6"); if (lk != null) return lk;
            var sor = StartOfRound.Instance;
            if (sor != null && sor.inShipPhase) return L.J("Wir sind im Orbit!", "We are in orbit!");
            if (!(Link.AtShip(me) || Link.Walkie(me))) return Commands.NoLinkHint(me);
            if (!JarvisHud.On) return L.J("Dafür muss die Jarvis-Anzeige eingeschaltet sein.", "The Jarvis display has to be switched on for that.");
            if (!DroneBody.HasPose) return L.J("Ich finde die Drohne gerade nicht.", "I can't find the drone right now.");
            droneUntil = Time.unscaledTime + 5f;
            return L.J("Hier ist die Umgebung der Drohne.", "Here are the drone's surroundings.");
        }
    }

    /// <summary>Randlinien des Lauf-Netzes (innen und draußen) und die Objekte der Karte.</summary>
    internal static class SonarLevel
    {
        private const float Cell = 8f;

        private sealed class Net
        {
            internal Vector3[] A, B;
            internal byte[] Seen;   // 0 = ungeprüft, 1 = Wand, 2 = keine
            internal readonly Dictionary<long, List<int>> Grid = new Dictionary<long, List<int>>();
        }

        private static Net net;
        private static Task<Net> work;
        private static float takenAt = -999f;
        private static int retakes;
        private static bool wasInside;
        internal static DoorLock[] Doors = new DoorLock[0];
        internal static Landmine[] Mines = new Landmine[0];
        internal static Turret[] Turrets = new Turret[0];

        /// <summary>Im Orbit: Grundriss des letzten Mondes vergessen.</summary>
        internal static void Reset() { if (retakes == 0) return; net = null; work = null; takenAt = -999f; retakes = 0; Doors = new DoorLock[0]; Mines = new Landmine[0]; Turrets = new Turret[0]; }

        /// <summary>Netz aufnehmen: nach dem Landen, noch einmal kurz danach (draußen wird es im Hintergrund neu gebaut) und beim Betreten oder Verlassen des Gebäudes.</summary>
        internal static void Tick(bool inside)
        {
            if (work != null && work.IsCompleted)
            {
                if (work.IsFaulted) LethalFlowPlugin.Log.LogWarning("[Sonar] Grundriss: " + work.Exception?.GetBaseException().Message);
                else { net = work.Result; LethalFlowPlugin.Log.LogInfo($"[Sonar] Grundriss: {net.A.Length} Randkanten, {Doors.Length} Türen, {Mines.Length} Minen, {Turrets.Length} Geschütze."); }
                work = null;
            }
            var sor = StartOfRound.Instance; var rm = RoundManager.Instance;
            if (work != null || sor == null || rm == null || !sor.shipHasLanded || !rm.dungeonCompletedGenerating) return;
            float age = Time.unscaledTime - takenAt;
            bool crossed = inside != wasInside && age > 30f;
            if (retakes > 0 && !crossed && !(retakes == 1 && age > 20f)) return;
            wasInside = inside; retakes++; takenAt = Time.unscaledTime;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Doors = Object.FindObjectsByType<DoorLock>(FindObjectsSortMode.None);
            Mines = Object.FindObjectsByType<Landmine>(FindObjectsSortMode.None);
            Turrets = Object.FindObjectsByType<Turret>(FindObjectsSortMode.None);
            var tri = NavMesh.CalculateTriangulation();
            Vector3[] v = tri.vertices; int[] ix = tri.indices;
            LethalFlowPlugin.Log.LogInfo($"[Sonar] Netz aufgenommen: {ix.Length / 3} Dreiecke in {watch.Elapsed.TotalMilliseconds:0.0} ms.");
            work = Task.Run(() => Borders(v, ix));
        }

        /// <summary>Kanten, die nur zu einem Dreieck gehören. Läuft im Hintergrund, darum ohne Unity-Aufrufe.</summary>
        private static Net Borders(Vector3[] v, int[] ix)
        {
            var ids = new Dictionary<(int, int, int), int>(); var map = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var k = ((int)Math.Round(v[i].x * 50f), (int)Math.Round(v[i].y * 20f), (int)Math.Round(v[i].z * 50f));
                if (!ids.TryGetValue(k, out int id)) ids[k] = id = i;
                map[i] = id;
            }
            var count = new Dictionary<(int, int), int>();
            for (int t = 0; t + 2 < ix.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = map[ix[t + e]], b = map[ix[t + (e + 1) % 3]];
                    if (a == b) continue;
                    var k = a < b ? (a, b) : (b, a);
                    count.TryGetValue(k, out int n); count[k] = n + 1;
                }
            var net = new Net(); var la = new List<Vector3>(); var lb = new List<Vector3>();
            foreach (var kv in count)
            {
                if (kv.Value != 1) continue;
                Vector3 a = v[kv.Key.Item1], b = v[kv.Key.Item2];
                int n = la.Count; la.Add(a); lb.Add(b);
                // in jede Zelle eintragen, die das Rechteck um die Kante berührt
                int x0 = (int)Math.Floor(Math.Min(a.x, b.x) / Cell), x1 = (int)Math.Floor(Math.Max(a.x, b.x) / Cell), z0 = (int)Math.Floor(Math.Min(a.z, b.z) / Cell), z1 = (int)Math.Floor(Math.Max(a.z, b.z) / Cell);
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                {
                    long c = Key(x, z);
                    if (!net.Grid.TryGetValue(c, out var l)) net.Grid[c] = l = new List<int>();
                    l.Add(n);
                }
            }
            net.A = la.ToArray(); net.B = lb.ToArray(); net.Seen = new byte[la.Count];
            return net;
        }

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        private static readonly HashSet<int> once = new HashSet<int>();

        /// <summary>Wandlinien im Umkreis auf dieser Höhe. Prüft höchstens so viele neue Kanten, wie das Budget erlaubt, der Rest folgt beim nächsten Bild.</summary>
        internal static void Walls(Vector3 c, float range, float height, List<(Vector3 a, Vector3 b)> to)
        {
            to.Clear(); once.Clear();
            if (net == null) return;
            int budget = 60;
            for (int x = Mathf.FloorToInt((c.x - range) / Cell); x <= Mathf.FloorToInt((c.x + range) / Cell); x++)
                for (int z = Mathf.FloorToInt((c.z - range) / Cell); z <= Mathf.FloorToInt((c.z + range) / Cell); z++)
                {
                    if (!net.Grid.TryGetValue(Key(x, z), out var l)) continue;
                    foreach (int i in l)
                    {
                        if (net.Seen[i] == 2 || !once.Add(i)) continue;
                        Vector3 a = net.A[i], b = net.B[i];
                        if (Mathf.Abs((a.y + b.y) / 2f - c.y) > height) continue;
                        if (net.Seen[i] == 0) { if (budget-- <= 0) continue; net.Seen[i] = (byte)(IsWall(a, b) ? 1 : 2); }
                        if (net.Seen[i] == 1) to.Add((a, b));
                    }
                }
        }

        /// <summary>Echter Rand: genau eine Seite ist begehbar. Das sortiert die Nähte zwischen den Kacheln aus und die Netze der anderen Monstergrößen, die leicht versetzt darüber liegen.</summary>
        private static bool IsWall(Vector3 a, Vector3 b)
        {
            var d = b - a; d.y = 0f;
            if (d.sqrMagnitude < 0.0001f) return false;
            var side = new Vector3(-d.z, 0f, d.x).normalized * 0.15f; var mid = (a + b) / 2f;
            return OnNet(mid + side) != OnNet(mid - side);
        }

        private static bool OnNet(Vector3 p)
        {
            var filter = new NavMeshQueryFilter { agentTypeID = NavMesh.GetSettingsByIndex(0).agentTypeID, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(p, out var hit, 0.4f, filter)) return false;
            float x = hit.position.x - p.x, z = hit.position.z - p.z;
            return x * x + z * z < 0.0025f;
        }
    }

    /// <summary>Fläche für das Drohnenbild im Orbit und für die Schiffskarte: Rechteck, Kreis oder zum Rand auslaufender Kreis.</summary>
    internal sealed class HudFilm : MaskableGraphic
    {
        internal Texture Tex; internal Rect Area; internal bool Round, Fade;
        internal Vector2 Half, Shift;   // Schiffskarte: halbe Bildgröße und Verschiebung in Einheiten des Panels, y nach oben. Half 0 = mittig zuschneiden
        public override Texture mainTexture => Tex != null ? Tex : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Tex == null) return;
            // Bild mittig zuschneiden statt strecken
            float want = Area.width / Area.height, have = Tex.width / (float)Tex.height;
            float sx = have > want ? want / have : 1f, sy = have > want ? 1f : have / want;
            Vector2 mid = Area.center;
            void Add(float x, float y, float a)   // x, y von -1 bis 1, y nach unten
            {
                var c = color; c.a *= a;
                float px = x * Area.width / 2f, py = -y * Area.height / 2f;
                var uv = Half.x > 0f ? new Vector2(0.5f + (px - Shift.x) / (2f * Half.x), 0.5f + (py - Shift.y) / (2f * Half.y)) : new Vector2(0.5f + x * sx / 2f, 0.5f - y * sy / 2f);
                vh.AddVert(new Vector3(mid.x + px, py - mid.y), c, uv);
            }
            if (!Round) { Add(-1, -1, 1); Add(1, -1, 1); Add(1, 1, 1); Add(-1, 1, 1); vh.AddTriangle(0, 1, 2); vh.AddTriangle(0, 2, 3); return; }
            const int N = 48; float inner = Fade ? 0.22f : 0.98f, a0 = Fade ? 0.9f : 1f;
            Add(0, 0, a0);
            for (int i = 0; i <= N; i++) { float w = i * 2f * Mathf.PI / N, x = Mathf.Cos(w), y = Mathf.Sin(w); Add(x * inner, y * inner, a0); Add(x, y, 0f); }
            for (int i = 0; i < N; i++) { int p = 1 + i * 2; vh.AddTriangle(0, p, p + 2); vh.AddTriangle(p, p + 1, p + 3); vh.AddTriangle(p, p + 3, p + 2); }
        }
    }

    /// <summary>Die Karte in einem Modell. Koordinaten in Einheiten des Panels, y nach unten.</summary>
    internal sealed class SonarView
    {
        // Damit die Karte flüssig läuft und trotzdem wenig kostet, liegt sie auf zwei Ebenen: Der Grundriss wird nur 15-mal je Sekunde neu
        // berechnet und dazwischen in jedem Bild mit der Bewegung verschoben. Pulsring, Pfeil und alles, was läuft, sind schnell gezeichnet.
        private const float Step = 1f / 15f, FastStep = 1f / 60f;
        private static readonly Color Mate = new Color(1f, 0.706f, 0.541f), Item = new Color(1f, 0.471f, 0.235f), Enemy = new Color(1f, 0.165f, 0.102f), Own = new Color(0.25f, 0.7f, 1f);   // Own: Blau der Spielerpunkte auf dem Schiffsmonitor
        private static readonly Color FilmTint = new Color(1f, 0.82f, 0.7f, 0.5f);

        private readonly HudPaint paint, top;   // Grundriss und bewegliche Zeichen
        private readonly HudFilm film;
        private readonly Rect area; private readonly Vector2 mid;
        private readonly bool round, fade; private readonly float edge;   // Kartenrand = Reichweite des Skills
        private readonly float unit;                                      // Größe eines Vorlagen-Pixels im Panel
        private readonly Rect box;                                        // Rahmen um Modell 1, sonst leer
        private readonly List<float> pulses = new List<float>();
        private readonly List<(Vector3 a, Vector3 b)> walls = new List<(Vector3 a, Vector3 b)>();
        private readonly NavMeshPath path = new NavMeshPath();
        private EnemyAI[] enemies = new EnemyAI[0];
        private bool pathOk, drone, ship;   // ship = grünes Bild der Schiffskarte statt Linien
        private float next, nextTop, nextEnemies, nextWay;
        private Vector3 drawnAt;   // Mitte, für die der Grundriss berechnet ist

        // je Bild
        private HudPen pen; private Vector3 centre; private Vector2 right, up; private float ppm, now, grow, life, height;

        internal SonarView(Transform panel, Rect area, bool round, bool fade, float unit, Rect box = default)
        {
            this.area = area; this.round = round; this.fade = fade; this.unit = unit; this.box = box;
            mid = area.center;
            edge = round ? area.width / 2f : Mathf.Sqrt(area.width * area.width + area.height * area.height) / 2f;
            film = Layer<HudFilm>("Film", panel); film.Area = area; film.Round = round; film.Fade = fade; film.color = FilmTint; film.enabled = false;
            paint = Paint("Sonar", panel); top = Paint("SonarOben", panel);
            top.transform.SetAsFirstSibling(); paint.transform.SetAsFirstSibling(); film.transform.SetAsFirstSibling();   // hinter Ringen, Gesicht und Schrift
            if (box.width > 0f) { var f = Paint("SonarRahmen", panel); f.transform.SetAsFirstSibling(); pen = f.Pen; Frame(); }   // ändert sich nie, darum nur einmal gezeichnet
        }

        private HudPaint Paint(string name, Transform panel)
        {
            var p = Layer<HudPaint>(name, panel);
            p.Pen.Shade = 0.9f;             // feine Linien brauchen vor Schnee einen kräftigeren Schatten
            if (fade) p.Power = 1f;         // die blasse Karte vom Visierrand wäre sonst vor hellem Grund weg
            return p;
        }

        private static T Layer<T>(string name, Transform panel) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = panel.gameObject.layer };
            var r = (RectTransform)go.transform; r.SetParent(panel, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = Vector2.zero; r.sizeDelta = Vector2.zero;
            go.AddComponent<Canvas>();   // eigene Leinwand, damit nur die Karte neu gebaut wird
            var g = go.AddComponent<T>(); g.raycastTarget = false;
            return g;
        }

        internal void Tick(PlayerControllerB me)
        {
            now = Time.unscaledTime;
            if (Sonar.Now == Sonar.Kind.Film) { Film(); return; }
            bool dr = Sonar.DroneOn, sm = Sonar.CfgLook.Value == MapLook.Schiffskarte && ShipMap.Usable(me, dr);
            if (dr != drone || sm != ship) { drone = dr; ship = sm; pulses.Clear(); nextEnemies = next = nextTop = nextWay = 0f; }   // Wechsel der Ansicht beginnt mit einem frischen Puls
            if (!ship) { film.enabled = false; ShipMap.Stop(); }
            if (now >= next) { next = now + Step; pen = paint.Pen; pen.Clear(); Map(me); paint.SetVerticesDirty(); }
            else
            {
                centre = dr ? DroneBody.Pos : me.transform.position;
                if (dr) centre.y = drawnAt.y;   // Boden unter der Drohne, wird nur mit dem Grundriss gesucht
            }
            float dx = (drawnAt.x - centre.x) * ppm, dz = (drawnAt.z - centre.z) * ppm;
            paint.rectTransform.anchoredPosition = new Vector2(dx * right.x + dz * right.y, dx * up.x + dz * up.y);
            if (ship) Picture(me);
            if (now >= nextTop) { nextTop = now + FastStep; pen = top.Pen; pen.Clear(); Moving(me); top.SetVerticesDirty(); }
        }

        /// <summary>Grünes Bild der Schiffskarte unter den Zeichen, in jedem Bild mit der Bewegung verschoben.</summary>
        private void Picture(PlayerControllerB me)
        {
            float slack = ShipMap.Slack * ppm; var half = new Vector2(area.width / 2f + slack, area.height / 2f + slack);
            var size = new Vector2Int(Mathf.RoundToInt(half.x * 3f), Mathf.RoundToInt(half.y * 3f));   // 1,5 Bildpunkte je Einheit
            bool room = !drone && me.isInHangarShipRoom;
            ShipMap.Tick(centre, half / ppm, size, room, drone || !me.isInsideFactory);
            if (film.Tex != ShipMap.Picture) { film.Tex = ShipMap.Picture; film.SetMaterialDirty(); }
            film.color = new Color(1f, 1f, 1f, fade ? 0.6f : 0.8f);
            film.enabled = true;
            float dx = (ShipMap.Centre.x - centre.x) * ppm, dz = (ShipMap.Centre.z - centre.z) * ppm;
            var shift = new Vector2(dx * right.x + dz * right.y, dx * up.x + dz * up.y);
            if (shift != film.Shift || half != film.Half) { film.Shift = shift; film.Half = half; film.SetVerticesDirty(); }
        }

        /// <summary>Im Orbit: Bild der Drohne statt der Karte.</summary>
        private void Film()
        {
            ShipMap.Stop();
            if (film.Half.x > 0f) { film.Half = Vector2.zero; film.color = FilmTint; film.SetVerticesDirty(); }
            if (now < next) return;
            next = now + Step;
            DroneRunner.HudUntil = now + 0.5f;
            var t = DroneRunner.Picture;
            if (film.Tex != t) { film.Tex = t; film.SetMaterialDirty(); film.SetVerticesDirty(); }
            film.enabled = t != null;
            pulses.Clear();
            foreach (var p in new[] { paint, top }) if (p.Pen.V.Count > 0) { p.Pen.Clear(); p.SetVerticesDirty(); }
        }

        private void Frame()
        {
            float x0 = box.xMin, x1 = box.xMax, y0 = box.yMin, y1 = box.yMax; const float l = 8f;
            Color dim = HudColors.O(0.28f), o = HudColors.O(1f);
            void S(float ax, float ay, float bx, float by, float w, Color c) => pen.Line(new Vector2(ax, ay), new Vector2(bx, by), w, c, c);
            S(x0, y0, x1, y0, 1f, dim); S(x1, y0, x1, y1, 1f, dim); S(x1, y1, x0, y1, 1f, dim); S(x0, y1, x0, y0, 1f, dim);
            foreach (float x in new[] { x0, x1 }) foreach (float y in new[] { y0, y1 })
                { S(x, y, x == x0 ? x + l : x - l, y, 2f, o); S(x, y, x, y == y0 ? y + l : y - l, 2f, o); }
        }

        private void Map(PlayerControllerB me)
        {
            SonarLevel.Tick(me.isInsideFactory);
            bool dr = drone;
            float range = Sonar.Range, period = Sonar.CfgPulse.Value;
            grow = fade ? 2.6f : 1.8f; life = fade ? 3.2f : period * 1.6f; ppm = edge / range;

            centre = drawnAt = dr ? Ground(DroneBody.Pos) : me.transform.position;
            var cam = StartOfRound.Instance.mapScreen != null ? StartOfRound.Instance.mapScreen.mapCamera : null;
            float yaw = (cam != null ? cam.transform.eulerAngles.y : 0f) * Mathf.Deg2Rad;   // Norden wie auf dem Schiffsmonitor
            up = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw)); right = new Vector2(up.y, -up.x);

            if (ship) { if (now >= nextWay) { nextWay = now + 1f; pathOk = false; if (!dr) FindWay(me); } }
            else if (pulses.Count == 0 || now - pulses[pulses.Count - 1] >= period) { pulses.Add(now); if (!dr) FindWay(me); }
            pulses.RemoveAll(p => now - p > life);

            height = !dr && me.isInsideFactory ? 2.5f : 6f;
            var wall = HudColors.O(0.95f); float thick = Mathf.Max(1.2f * unit, 0.3f * ppm);
            if (!ship)
            {
                SonarLevel.Walls(centre, range, height, walls);
                foreach (var (a, b) in walls) Seg(At(a), At(b), thick, wall);
            }
            if (!dr && pathOk) Way();

            int lv = Sonar.Level;
            foreach (var d in SonarLevel.Doors) if (d != null && Near(d.transform.position, height, out var q)) Square(q, 0.8f * ppm, 0.3f * ppm, wall);
            var targets = StartOfRound.Instance.mapScreen != null ? StartOfRound.Instance.mapScreen.radarTargets : null;
            if (targets != null) foreach (var t in targets) if (t != null && t.isNonPlayer && t.transform != null && t.transform.GetComponent<RadarBoosterItem>() != null && Near(t.transform.position, height, out var q)) Circle(q, 1.1f * ppm, 0.35f * ppm, new Color(1f, 0.706f, 0.471f, 0.9f));
            if (lv >= 2) foreach (var m in SonarLevel.Mines) if (m != null && !m.hasExploded && Near(m.transform.position, height, out var q)) Dot(q, 0.75f * ppm, Item);
            if (lv >= 3) foreach (var t in SonarLevel.Turrets) if (t != null && Near(t.transform.position, height, out var q)) Triangle(q, 1.4f * ppm, Item);
        }

        /// <summary>Alles, was sich gegenüber dem Grundriss bewegt.</summary>
        private void Moving(PlayerControllerB me)
        {
            bool dr = drone;
            bool shadow = ShadowWorld.InShadow(me);
            foreach (var p in StartOfRound.Instance.allPlayerScripts)
                if (p != null && (p != me || dr) && p.isPlayerControlled && !p.isPlayerDead && ShadowWorld.InShadow(p) == shadow && Near(p.transform.position, height, out var q)) Dot(q, 0.9f * ppm, ship ? Own : Mate);
            if (dr)
            {
                if (now >= nextEnemies) { nextEnemies = now + 1f; enemies = Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None); }
                foreach (var e in enemies) if (e != null && !e.isEnemyDead && Near(e.transform.position, 12f, out var q)) Dot(q, 1.1f * ppm, Enemy);
            }

            foreach (float p in pulses) Ring(now - p);
            if (dr) DroneSign(); else Arrow(me);
        }

        private static Vector3 Ground(Vector3 p) =>
            Physics.Raycast(p, Vector3.down, out var hit, 80f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore) ? hit.point : p;

        // ---------- Umrechnung und Puls ----------
        private Vector2 At(Vector3 w)
        {
            float x = w.x - centre.x, z = w.z - centre.z;
            return new Vector2(mid.x + (x * right.x + z * right.y) * ppm, mid.y - (x * up.x + z * up.y) * ppm);
        }

        private bool Near(Vector3 w, float height, out Vector2 p) { p = At(w); return Mathf.Abs(w.y - centre.y) <= height + 1f && Inside(p); }
        private bool Inside(Vector2 p) => round ? (p - mid).sqrMagnitude <= edge * edge : area.Contains(p);

        /// <summary>Sichtbarkeit an dieser Stelle: Summe aller laufenden Pulse.</summary>
        private float Vis(Vector2 p)
        {
            float d = (p - mid).magnitude, s = ship ? 1f : 0f;   // die Schiffskarte ist immer ganz zu sehen
            if (round && d > edge) return 0f;
            foreach (float t in pulses)
            {
                float age = now - t, r = Mathf.Max(1f, Mathf.Min(1f, age / grow) * edge * (fade ? 1f : 1.04f));
                float a = fade ? 1f - age / life * (age / life) : age < grow ? 1f : 1f - (age - grow) / (life - grow);
                s += Mathf.Clamp01(a) * Mathf.Clamp01((r - d) / (0.2f * r));
            }
            s = Mathf.Min(1f, s);
            // weicher Rand: der Grundriss verschiebt sich zwischen zwei Berechnungen ein Stück, eine harte Kante würde dabei zittern
            if (!fade) s *= Mathf.Clamp01((round ? edge - d : Mathf.Min(Mathf.Min(p.x - area.xMin, area.xMax - p.x), Mathf.Min(p.y - area.yMin, area.yMax - p.y))) / (7f * unit));
            if (fade) s *= 0.9f * Mathf.Clamp01(1f - (d / edge - 0.65f) / 0.35f);
            return s;
        }

        private static Color A(Color c, float a) { c.a *= a; return c; }

        /// <summary>Linie in kurzen Stücken, jedes Ende mit eigener Sichtbarkeit.</summary>
        private void Seg(Vector2 a, Vector2 b, float w, Color c)
        {
            if (!Clip(ref a, ref b)) return;
            int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / (10f * unit)));
            Vector2 p = a, q = a; float va = Vis(a), vb = va;
            // Nachbarstücke mit gleicher Sichtbarkeit werden ein Strich
            for (int i = 1; i <= n; i++)
            {
                var e = Vector2.Lerp(a, b, i / (float)n); float ve = Vis(e);
                if (i > 1 && (Mathf.Abs(vb - va) > 0.015f || Mathf.Abs(ve - va) > 0.015f)) { Piece(p, q, va, vb, w, c); p = q; va = vb; }
                q = e; vb = ve;
            }
            Piece(p, q, va, vb, w, c);
        }

        private void Piece(Vector2 p, Vector2 q, float va, float vb, float w, Color c) { if (va > 0.01f || vb > 0.01f) pen.Line(p, q, w, A(c, va), A(c, vb)); }

        /// <summary>Auf das Rechteck der Karte kürzen (Liang-Barsky). Beim Kreis erledigt das die Sichtbarkeit.</summary>
        private bool Clip(ref Vector2 a, ref Vector2 b)
        {
            float t0 = 0f, t1 = 1f; Vector2 d = b - a, s = a;
            bool Cut(float p, float q)
            {
                if (Mathf.Abs(p) < 1e-6f) return q >= 0f;
                float r = q / p;
                if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; } else { if (r < t0) return false; if (r < t1) t1 = r; }
                return true;
            }
            if (!(Cut(-d.x, a.x - area.xMin) && Cut(d.x, area.xMax - a.x) && Cut(-d.y, a.y - area.yMin) && Cut(d.y, area.yMax - a.y))) return false;
            a = s + d * t0; b = s + d * t1;
            return true;
        }

        private void Ring(float age)
        {
            float r = Mathf.Min(1f, age / grow) * edge * (fade ? 1f : 1.04f), k = age / (grow * 0.95f), a = fade ? 0.85f * Mathf.Max(0f, 1f - k * k) : age < grow ? 0.85f : 0f;
            if (a < 0.01f || r < 1f || round && r > edge) return;
            var c = HudColors.O(a); const int N = 48;
            Vector2 p = mid + new Vector2(r, 0f);
            for (int i = 1; i <= N; i++)
            {
                float w = i * 2f * Mathf.PI / N; Vector2 q = mid + new Vector2(Mathf.Cos(w), Mathf.Sin(w)) * r, x = p, y = q;
                if (round || Clip(ref x, ref y)) pen.Line(x, y, 1.3f * unit, c, c);
                p = q;
            }
        }

        // ---------- Zeichen ----------
        private void Dot(Vector2 p, float r, Color c) 
        {
            float v = Vis(p); if (v <= 0.01f) return;
            r = Mathf.Max(r, 2f * unit); var d = new Color(0f, 0f, 0f, 0.9f * v);
            pen.Under.Radial(p.x, p.y, r + 2.5f * unit, 14, (0f, d), (0.75f, d), (1f, Color.clear));   // dunkler Rand, damit Punkte auch vor Schnee auffallen
            pen.Radial(p.x, p.y, r, 14, (0f, A(c, v)), (0.8f, A(c, v)), (1.1f, A(c, 0f)));
        }
        private void Circle(Vector2 p, float r, float w, Color c) { float v = Vis(p); if (v > 0.01f) pen.Arc(p.x, p.y, Mathf.Max(r, 3f * unit), Mathf.Max(w, 1.2f * unit), 0f, 2f * Mathf.PI, A(c, v)); }
        private void Triangle(Vector2 p, float r, Color c)
        {
            float v = Vis(p); if (v <= 0.01f) return;
            r = Mathf.Max(r, 3f * unit); c = A(c, v);
            float g = r + 2.2f * unit; var k = new Color(0f, 0f, 0f, 0.9f * v);
            pen.Under.Tri(p + new Vector2(0f, -g - unit), p + new Vector2(g + unit, g * 0.8f), p + new Vector2(-g - unit, g * 0.8f), k, k, k);
            pen.Tri(p + new Vector2(0f, -r), p + new Vector2(r, r * 0.7f), p + new Vector2(-r, r * 0.7f), c, c, c);
        }
        private void Square(Vector2 p, float h, float w, Color c)
        {
            float v = Vis(p); if (v <= 0.01f) return;
            c = A(c, v); w = Mathf.Max(w, 1.1f * unit); h = Mathf.Max(h, 2.5f * unit);
            Vector2 a = p + new Vector2(-h, -h), b = p + new Vector2(h, -h), d = p + new Vector2(h, h), e = p + new Vector2(-h, h);
            pen.Line(a, b, w, c, c); pen.Line(b, d, w, c, c); pen.Line(d, e, w, c, c); pen.Line(e, a, w, c, c);
        }

        private void Arrow(PlayerControllerB me)
        {
            var f = me.transform.forward; var d = new Vector2(f.x * right.x + f.z * right.y, -(f.x * up.x + f.z * up.y)).normalized; var s = new Vector2(-d.y, d.x);
            Vector2 P(float x, float y) => mid + (s * x - d * y) * unit;
            var o = ship ? Own : HudColors.O(1f);
            pen.Radial(mid.x, mid.y, 9f * unit, 20, (0f, A(o, 0.35f)), (1f, A(o, 0f)));
            var k = new Color(0f, 0f, 0f, 0.9f);
            pen.Under.Tri(P(0f, -8.5f), P(6.5f, 6.5f), P(-6.5f, 6.5f), k, k, k);
            pen.Tri(P(0f, -5.5f), P(4f, 4.5f), P(0f, 2.2f), o, o, o); pen.Tri(P(0f, -5.5f), P(0f, 2.2f), P(-4f, 4.5f), o, o, o);
        }

        private void DroneSign()
        {
            float u = unit; var o = HudColors.O(1f);
            pen.Rect(mid.x - 2.5f * u, mid.y - 2.5f * u, 5f * u, 5f * u, o, 5f * u);
            foreach (int x in new[] { -5, 5 }) foreach (int y in new[] { -5, 5 }) pen.Disc(mid.x + x * u, mid.y + y * u, 1.8f * u, o);
        }

        // ---------- Rückweg: nur, solange Leuchtspuren zu sehen sind ----------
        private void FindWay(PlayerControllerB me)
        {
            pathOk = false;
            if (!me.isInsideFactory || !GlowTrails.Active || !(GlowTrails.AlwaysOn || Time.time < GlowTrails.RevealUntil)) return;
            var exit = RoundManager.FindMainEntrancePosition(getTeleportPosition: true);
            if (exit == Vector3.zero || !NavMesh.SamplePosition(me.transform.position, out var hit, 3f, NavMesh.AllAreas)) return;
            pathOk = NavMesh.CalculatePath(hit.position, exit, NavMesh.AllAreas, path) && path.corners.Length > 1;
            if (pathOk) way = path.corners;
        }
        private Vector3[] way;

        private void Way()
        {
            float on = 5f * unit, gap = 4f * unit, pos = 0f; var c = HudColors.O(0.9f);
            for (int i = 0; i + 1 < way.Length; i++)
            {
                if (Mathf.Abs(way[i].y - centre.y) > 4f && Mathf.Abs(way[i + 1].y - centre.y) > 4f) continue;
                Vector2 a = At(way[i]), b = At(way[i + 1]);
                if (!Clip(ref a, ref b)) continue;
                float len = (b - a).magnitude; if (len < 0.1f) continue;
                for (float t = -pos; t < len; t += on + gap)
                {
                    float s = Mathf.Max(0f, t), e = Mathf.Min(len, t + on);
                    if (e > s) Seg(Vector2.Lerp(a, b, s / len), Vector2.Lerp(a, b, e / len), 1.4f * unit, c);
                }
                pos = (pos + len) % (on + gap);
            }
        }
    }
}

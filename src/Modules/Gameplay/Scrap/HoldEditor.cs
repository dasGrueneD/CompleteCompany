// Eigener Schrott: Haltungs-Editor. Mit einem eigenen Schrott-Item in der Hand F8 drücken,
// dann mit Tasten drehen/kippen/verschieben/skalieren. Gespeichert pro PC in
// BepInEx/config/lethalflow.schrott-haltung.txt (überschreibt die eingebauten Werte nur auf diesem PC).

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal sealed class HoldPoseValues
    {
        public float Tilt, Yaw, Roll, Down, Fwd, Side, Scale = 1f;
        public static HoldPoseValues From(ScrapDef d) => new HoldPoseValues
        { Tilt = d.HoldTilt, Yaw = d.HoldYaw, Roll = d.HoldRoll, Down = d.HoldDown, Fwd = d.HoldFwd, Side = d.HoldSide, Scale = d.HoldScale };
    }

    internal sealed class HoldEditor : MonoBehaviour
    {
        private static readonly Dictionary<string, HoldPoseValues> overrides = new Dictionary<string, HoldPoseValues>();
        private static readonly Dictionary<string, HoldPoseValues> defaults = new Dictionary<string, HoldPoseValues>();
        private static HoldEditor inst;
        private static string FilePath => Path.Combine(Paths.ConfigPath, "lethalflow.schrott-haltung.txt");

        private bool open;
        private ScrapDef cur;
        private GUIStyle box, title, line;
        private Texture2D bg;

        internal static HoldPoseValues PoseOf(ScrapDef d)
        {
            if (overrides.TryGetValue(d.Id, out var o)) return o;
            if (!defaults.TryGetValue(d.Id, out var v)) defaults[d.Id] = v = HoldPoseValues.From(d);
            return v;
        }

        internal static void Install()
        {
            Load();
            BindKeys();
            if (inst != null) return;
            var go = new GameObject("LethalFlow.SchrottHaltung");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            inst = go.AddComponent<HoldEditor>();
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        // F9 (Host im Schiff) legt alle Items hin – bleibt drin zum Testen (Darius 14.12.).
        internal const bool TestSpawnKey = true;

        // ---------- Tasten (Darius 16.12.: frei belegbar in Modify Flow, Reiter „Sonstige (Nur Beta Version)“) ----------
        internal const string KeySection = "Beta-Tasten";
        private sealed class BKey
        {
            public ConfigEntry<string> E; public InputAction A;
            public bool Held => A != null && A.IsPressed();
            public bool Down => A != null && A.WasPressedThisFrame();
            public string Name => Menu.FlowKeys.Display(E.Value);
            public void Apply()
            {
                try
                {
                    A?.Disable(); A?.Dispose();
                    A = new InputAction("LF_beta_" + E.Definition.Key, InputActionType.Button);
                    if (!string.IsNullOrEmpty(E.Value)) A.AddBinding(E.Value);
                    A.Enable();
                }
                catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Beta-Tasten " + E.Definition.Key + ": " + e.Message); }
            }
        }
        private static BKey kToggle, kSpawn, kYawL, kYawR, kTiltA, kTiltT, kRollL, kRollR, kUp, kDown, kFwd, kBack, kEdge, kMid, kBig, kSmall, kFine, kReset;

        private static BKey K(string name, string def, string desc)
        {
            var k = new BKey { E = LethalFlowPlugin.Cfg.Bind(KeySection, name, def, desc + " Gilt nur auf deinem PC.") };
            k.Apply();
            k.E.SettingChanged += (_, __) => k.Apply();
            return k;
        }

        private static void BindKeys()
        {
            if (kToggle != null) return;
            Menu.Live.Mark(Menu.LiveKind.Now, KeySection);
            kToggle = K("Haltung: Editor öffnen/speichern", "<Keyboard>/f8", "Mit einem eigenen Schrott-Item in der Hand: Haltungs-Editor öffnen, nochmal = speichern und schließen.");
            kSpawn = K("Alle Items ins Schiff (Host)", "<Keyboard>/f9", "Als Host im Schiff: alle eigenen Items plus Vergleichs-Items vor dich legen.");
            kYawL = K("Haltung: drehen links", "<Keyboard>/leftArrow", "Haltungs-Editor: Item drehen.");
            kYawR = K("Haltung: drehen rechts", "<Keyboard>/rightArrow", "Haltungs-Editor: Item drehen.");
            kTiltA = K("Haltung: Oberseite zu dir", "<Keyboard>/upArrow", "Haltungs-Editor: kippen.");
            kTiltT = K("Haltung: Oberseite weg", "<Keyboard>/downArrow", "Haltungs-Editor: kippen.");
            kRollL = K("Haltung: neigen links", "<Keyboard>/numpad4", "Haltungs-Editor: seitlich neigen.");
            kRollR = K("Haltung: neigen rechts", "<Keyboard>/numpad6", "Haltungs-Editor: seitlich neigen.");
            kUp = K("Haltung: höher", "<Keyboard>/numpad8", "Haltungs-Editor: höher halten.");
            kDown = K("Haltung: tiefer", "<Keyboard>/numpad2", "Haltungs-Editor: tiefer halten.");
            kFwd = K("Haltung: weiter vor", "<Keyboard>/numpad9", "Haltungs-Editor: weiter vom Körper weg.");
            kBack = K("Haltung: näher heran", "<Keyboard>/numpad3", "Haltungs-Editor: näher zum Körper.");
            kEdge = K("Haltung: zum Rand", "<Keyboard>/numpad7", "Haltungs-Editor: zum Bildschirmrand schieben.");
            kMid = K("Haltung: zur Mitte", "<Keyboard>/numpad1", "Haltungs-Editor: zur Bildschirmmitte schieben.");
            kBig = K("Haltung: größer", "<Keyboard>/numpadPlus", "Haltungs-Editor: in der Hand größer.");
            kSmall = K("Haltung: kleiner", "<Keyboard>/numpadMinus", "Haltungs-Editor: in der Hand kleiner.");
            kFine = K("Haltung: feine Schritte (halten)", "<Keyboard>/leftAlt", "Haltungs-Editor: gedrückt halten = langsamer verstellen.");
            kReset = K("Haltung: auf Standard", "<Keyboard>/delete", "Haltungs-Editor: dieses Item auf Standard zurücksetzen.");
        }

        private bool moveBlocked;

        private void SetOpen(bool on, PlayerControllerB me)
        {
            if (open && !on) Save();
            open = on;
            // Während des Einstellens nicht laufen, falls Tasten auf WASD o. ä. liegen
            if (me != null && on != moveBlocked) { me.disableMoveInput = on; moveBlocked = on; }
        }

        private void Update()
        {
            BindKeys();
            var me = Me;
            if (me == null) { open = false; moveBlocked = false; return; }
            if (TestSpawnKey && kSpawn.Down && !open) SpawnAll(me);
            var g = me.currentlyHeldObjectServer;
            var d = g != null && g.isHeld && !g.isPocketed ? OwnScrap.Def(g) : null;

            if (kToggle.Down)
            {
                if (open) SetOpen(false, me);
                else if (d != null && !(me.isTypingChat || me.inTerminalMenu || me.quickMenuManager != null && me.quickMenuManager.isMenuOpen)) SetOpen(true, me);
            }
            if (!open) return;
            if (d == null || me.isPlayerDead) { SetOpen(false, me); return; }
            if (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen) return;
            if (cur != d) cur = d;

            if (!overrides.TryGetValue(d.Id, out var p))
            {
                var b = PoseOf(d);
                p = new HoldPoseValues { Tilt = b.Tilt, Yaw = b.Yaw, Roll = b.Roll, Down = b.Down, Fwd = b.Fwd, Side = b.Side, Scale = b.Scale };
            }
            float dt = Time.unscaledDeltaTime * (kFine.Held ? 0.2f : 1f);
            float deg = 60f * dt, m = 0.15f * dt, sc = 0.4f * dt;
            bool changed = false;
            void Step(BKey minus, BKey plus, ref float v, float amount)
            {
                if (plus.Held) { v += amount; changed = true; }
                if (minus.Held) { v -= amount; changed = true; }
            }
            Step(kYawL, kYawR, ref p.Yaw, deg);
            Step(kTiltT, kTiltA, ref p.Tilt, deg);
            Step(kRollL, kRollR, ref p.Roll, deg);
            Step(kUp, kDown, ref p.Down, m);
            Step(kBack, kFwd, ref p.Fwd, m);
            Step(kMid, kEdge, ref p.Side, m);
            Step(kSmall, kBig, ref p.Scale, sc);
            if (kReset.Down) { overrides.Remove(d.Id); return; }
            if (changed)
            {
                p.Scale = Mathf.Clamp(p.Scale, 0.1f, 2f);
                p.Yaw = Wrap(p.Yaw); p.Tilt = Wrap(p.Tilt); p.Roll = Wrap(p.Roll);
                p.Down = Mathf.Clamp(p.Down, -1f, 1.5f); p.Fwd = Mathf.Clamp(p.Fwd, -0.5f, 1f); p.Side = Mathf.Clamp(p.Side, -1f, 1f);
                overrides[d.Id] = p;
            }
        }

        private static void SpawnAll(PlayerControllerB me)
        {
            try
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                var sor = StartOfRound.Instance;
                if (nm == null || !nm.IsHost || sor == null) { Tip("Nur der Host kann Items erscheinen lassen.", "Only the host can spawn items."); return; }
                if (!me.isInHangarShipRoom) { Tip("Geh dafür ins Schiff.", "Go into the ship first."); return; }
                var fwd = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
                var right = Vector3.Cross(Vector3.up, fwd);
                int i = 0, n = ScrapDefs.All.Length;
                foreach (var d in ScrapDefs.All)
                {
                    if (!OwnScrap.ById.TryGetValue(d.Id, out var item) || item.spawnPrefab == null) continue;
                    int row = i / 8, col = i % 8;   // 1.5.0: 23 Items -> Reihen à 8, sonst durch die Schiffswand
                    var pos = me.transform.position + fwd * (1.3f + row * 0.6f) + right * ((col - 3.5f) * 0.42f) + Vector3.up * 0.6f;
                    pos = OnFloor(pos, me);
                    var go = Object.Instantiate(item.spawnPrefab, pos, Quaternion.LookRotation(-fwd, Vector3.up), sor.elevatorTransform);
                    var g = go.GetComponent<GrabbableObject>();
                    g.fallTime = 0f;
                    g.isInShipRoom = true; g.isInElevator = true; g.isInFactory = false;
                    go.GetComponent<Unity.Netcode.NetworkObject>().Spawn(false);
                    g.SetScrapValue(Mathf.Max(1, (d.Min + d.Max) / 2));
                    if (d.Effect == Effect.FlowerHeart) Stage3.MarkFresh(go);   // Test-Herz blüht erst, wenn es einmal draußen war
                    i++;
                }
                // Zweite Reihe: Vanilla-Items als Vergleich für die Haltung
                int k = 0;
                var names = new[] { "V-type engine", "Large axle", "Cash register", "Coffee mug", "Toy robot", "Fancy lamp", "Brass bell", "Magnifying glass", "Bottles", "Gold bar" };
                foreach (var nmItem in names)
                {
                    var item = sor.allItemsList.itemsList.Find(x => x != null && x.itemName == nmItem && x.spawnPrefab != null);
                    if (item == null) continue;
                    var pos = me.transform.position + fwd * (1.3f + ((n + 6) / 7) * 0.6f + (k / 5) * 0.6f) + right * ((k % 5 - 2f) * 0.45f) + Vector3.up * 0.6f; // 2 Reihen à 5, sonst fallen die äußeren durch die Schiffswand
                    pos = OnFloor(pos, me);
                    var go = Object.Instantiate(item.spawnPrefab, pos, Quaternion.LookRotation(-fwd, Vector3.up), sor.elevatorTransform);
                    var g = go.GetComponent<GrabbableObject>();
                    g.fallTime = 0f;
                    g.isInShipRoom = true; g.isInElevator = true; g.isInFactory = false;
                    go.GetComponent<Unity.Netcode.NetworkObject>().Spawn(false);
                    if (item.isScrap) g.SetScrapValue(Mathf.Max(1, item.minValue));
                    k++;
                }
                Tip($"{i} eigene + {k} Vergleichs-Items ins Schiff gelegt.", $"Spawned {i} own + {k} reference items in the ship.");
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: F9 fehlgeschlagen: " + e); }
        }

        /// <summary>Kein Boden unter der Stelle (außerhalb des Schiffs) -> dicht vor den Spieler legen.</summary>
        private static Vector3 OnFloor(Vector3 pos, PlayerControllerB me)
        {
            int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
            if (Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, 3f, mask, QueryTriggerInteraction.Ignore)) return pos;
            var near = me.transform.position + Vector3.up * 0.6f + Random.insideUnitSphere.normalized * 0.5f;
            near.y = me.transform.position.y + 0.6f;
            return near;
        }

        private static void Tip(string de, string en)
        {
            try { HUDManager.Instance?.DisplayTip(L.T("Schrott", "Scrap"), L.T(de, en)); } catch { }
        }

        private static float Wrap(float a) { a %= 360f; if (a > 180f) a -= 360f; if (a < -180f) a += 360f; return a; }

        private void OnGUI()
        {
            if (!open || cur == null) return;
            if (box == null)
            {
                bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.82f)); bg.Apply();
                box = new GUIStyle { normal = { background = bg }, padding = new RectOffset(14, 14, 10, 10) };
                title = new GUIStyle { fontSize = 20, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.45f, 0.1f) } };
                line = new GUIStyle { fontSize = 16, normal = { textColor = new Color(1f, 0.75f, 0.5f) }, richText = true };
            }
            var p = PoseOf(cur);
            bool en = L.En;
            float s = Screen.height / 1080f;
            var m = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            GUILayout.BeginArea(new Rect(30, 260, 560, 600), box);
            GUILayout.Label((en ? "HOLD POSE: " : "HALTUNG: ") + cur.Name, title);
            GUILayout.Space(6);
            string F(float v, string u) => v.ToString("0.0", CultureInfo.InvariantCulture) + u;
            string Cm(float v) => (v * 100f).ToString("0", CultureInfo.InvariantCulture) + " cm";
            string Two(BKey x, BKey y) => "  <b>" + x.Name + " / " + y.Name + "</b>   ";
            GUILayout.Label((en ? "Turn" : "Drehen") + Two(kYawL, kYawR) + F(p.Yaw, "°"), line);
            GUILayout.Label((en ? "Tilt (top to you / away)" : "Kippen (zu dir / weg)") + Two(kTiltA, kTiltT) + F(p.Tilt, "°"), line);
            GUILayout.Label((en ? "Lean sideways" : "Seitlich neigen") + Two(kRollL, kRollR) + F(p.Roll, "°"), line);
            GUILayout.Label((en ? "Higher / lower" : "Höher / tiefer") + Two(kUp, kDown) + Cm(-p.Down), line);
            GUILayout.Label((en ? "Forward / closer" : "Vor / näher") + Two(kFwd, kBack) + Cm(p.Fwd), line);
            GUILayout.Label((en ? "Toward edge / centre" : "Zum Rand / zur Mitte") + Two(kEdge, kMid) + Cm(p.Side), line);
            GUILayout.Label((en ? "Bigger / smaller" : "Größer / kleiner") + Two(kBig, kSmall) + (p.Scale * 100f).ToString("0", CultureInfo.InvariantCulture) + " %", line);
            GUILayout.Space(8);
            GUILayout.Label(en ? $"Hold {kFine.Name} = fine.  {kReset.Name} = default.  {kToggle.Name} = save and close." : $"{kFine.Name} halten = fein.  {kReset.Name} = Standard.  {kToggle.Name} = speichern und schließen.", line);
            GUILayout.Label(en ? "Change keys: Modify Flow > Other (beta only)" : "Tasten ändern: Modify Flow > Sonstige (Nur Beta Version)", line);
            GUILayout.Label(overrides.ContainsKey(cur.Id) ? (en ? "<i>changed (only on this PC)</i>" : "<i>geändert (nur auf diesem PC)</i>") : (en ? "<i>default</i>" : "<i>Standard</i>"), line);
            GUILayout.EndArea();
            GUI.matrix = m;
        }

        private static void Load()
        {
            overrides.Clear();
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    var t = raw.Trim();
                    if (t.Length == 0 || t[0] == '#') continue;
                    var a = t.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
                    if (a.Length < 8) continue;
                    float P(int i) => float.Parse(a[i], CultureInfo.InvariantCulture);
                    overrides[a[0]] = new HoldPoseValues { Tilt = P(1), Yaw = P(2), Roll = P(3), Down = P(4), Fwd = P(5), Side = P(6), Scale = P(7) };
                }
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: {overrides.Count} eigene Haltungen geladen.");
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Haltungen nicht lesbar: " + e.Message); }
        }

        private static void Save()
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# LethalFlow Schrott-Haltung (F8 im Spiel). Spalten: id kippen drehen neigen runter vor seite groesse");
                foreach (var kv in overrides)
                {
                    var p = kv.Value;
                    sb.AppendLine(string.Join(" ", kv.Key, N(p.Tilt), N(p.Yaw), N(p.Roll), N(p.Down), N(p.Fwd), N(p.Side), N(p.Scale)));
                }
                File.WriteAllText(FilePath, sb.ToString());
                LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Haltungen gespeichert:\n" + sb);
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Haltungen nicht gespeichert: " + e.Message); }
        }

        private static string N(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}

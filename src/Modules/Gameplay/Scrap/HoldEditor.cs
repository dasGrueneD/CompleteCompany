// Eigener Schrott: Haltungs-Editor. Mit einem eigenen Schrott-Item in der Hand F8 drücken,
// dann mit Tasten drehen/kippen/verschieben/skalieren. Gespeichert pro PC in
// BepInEx/config/lethalflow.schrott-haltung.txt (überschreibt die eingebauten Werte nur auf diesem PC).

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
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
            if (inst != null) return;
            var go = new GameObject("LethalFlow.SchrottHaltung");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            inst = go.AddComponent<HoldEditor>();
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        // Nur für Test-Builds: F9 legt als Host alle eigenen Items vor dich ins Schiff (zum Einstellen der Haltung).
        internal const bool TestSpawnKey = true;

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            var me = Me;
            if (TestSpawnKey && kb.f9Key.wasPressedThisFrame && me != null) SpawnAll(me);
            var g = me != null ? me.currentlyHeldObjectServer : null;
            var d = g != null && g.isHeld && !g.isPocketed ? OwnScrap.Def(g) : null;

            if (kb.f8Key.wasPressedThisFrame)
            {
                if (open) { open = false; Save(); }
                else if (d != null && !(me.isTypingChat || me.inTerminalMenu || me.quickMenuManager != null && me.quickMenuManager.isMenuOpen)) open = true;
            }
            if (!open) return;
            if (d == null) { open = false; Save(); return; }
            if (cur != d) cur = d;

            if (!overrides.TryGetValue(d.Id, out var p))
            {
                var b = PoseOf(d);
                p = new HoldPoseValues { Tilt = b.Tilt, Yaw = b.Yaw, Roll = b.Roll, Down = b.Down, Fwd = b.Fwd, Side = b.Side, Scale = b.Scale };
            }
            bool shift = kb.shiftKey.isPressed, fine = kb.altKey.isPressed;
            float dt = Time.unscaledDeltaTime * (fine ? 0.2f : 1f);
            float deg = 60f * dt, m = 0.15f * dt, sc = 0.4f * dt;
            bool changed = false;
            void Step(Key minus, Key plus, ref float v, float amount)
            {
                if (kb[plus].isPressed) { v += amount; changed = true; }
                if (kb[minus].isPressed) { v -= amount; changed = true; }
            }
            if (!shift)
            {
                Step(Key.LeftArrow, Key.RightArrow, ref p.Yaw, deg);
                Step(Key.DownArrow, Key.UpArrow, ref p.Tilt, deg);
                Step(Key.PageUp, Key.PageDown, ref p.Down, m);
                Step(Key.End, Key.Home, ref p.Fwd, m);
            }
            else
            {
                Step(Key.LeftArrow, Key.RightArrow, ref p.Roll, deg);
                Step(Key.PageDown, Key.PageUp, ref p.Scale, sc);
                Step(Key.Home, Key.End, ref p.Side, m);
            }
            if (kb.deleteKey.wasPressedThisFrame) { overrides.Remove(d.Id); return; }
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
                    var pos = me.transform.position + fwd * 1.6f + right * ((i - (n - 1) / 2f) * 0.35f) + Vector3.up * 0.6f;
                    pos = OnFloor(pos, me);
                    var go = Object.Instantiate(item.spawnPrefab, pos, Quaternion.LookRotation(-fwd, Vector3.up), sor.elevatorTransform);
                    var g = go.GetComponent<GrabbableObject>();
                    g.fallTime = 0f;
                    g.isInShipRoom = true; g.isInElevator = true; g.isInFactory = false;
                    go.GetComponent<Unity.Netcode.NetworkObject>().Spawn(false);
                    g.SetScrapValue(Mathf.Max(1, (d.Min + d.Max) / 2));
                    i++;
                }
                // Zweite Reihe: Vanilla-Items als Vergleich für die Haltung
                int k = 0;
                var names = new[] { "V-type engine", "Large axle", "Cash register", "Coffee mug", "Toy robot", "Fancy lamp", "Brass bell", "Magnifying glass", "Bottles", "Gold bar" };
                foreach (var nmItem in names)
                {
                    var item = sor.allItemsList.itemsList.Find(x => x != null && x.itemName == nmItem && x.spawnPrefab != null);
                    if (item == null) continue;
                    var pos = me.transform.position + fwd * (2.3f + (k / 5) * 0.6f) + right * ((k % 5 - 2f) * 0.45f) + Vector3.up * 0.6f; // 2 Reihen à 5, sonst fallen die äußeren durch die Schiffswand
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
            GUILayout.BeginArea(new Rect(30, 300, 470, 520), box);
            GUILayout.Label((en ? "HOLD POSE: " : "HALTUNG: ") + cur.Name, title);
            GUILayout.Space(6);
            string F(float v, string u) => v.ToString("0.0", CultureInfo.InvariantCulture) + u;
            string Cm(float v) => (v * 100f).ToString("0", CultureInfo.InvariantCulture) + " cm";
            GUILayout.Label((en ? "Turn" : "Drehen") + "  <b>← →</b>   " + F(p.Yaw, "°"), line);
            GUILayout.Label((en ? "Tilt (top to you)" : "Kippen (Oberseite zu dir)") + "  <b>↑ ↓</b>   " + F(p.Tilt, "°"), line);
            GUILayout.Label((en ? "Lean sideways" : "Seitlich neigen") + "  <b>Shift + ← →</b>   " + F(p.Roll, "°"), line);
            GUILayout.Label((en ? "Height" : "Höhe") + "  <b>" + (en ? "PgUp / PgDn" : "Bild ↑ / Bild ↓") + "</b>   " + Cm(-p.Down), line);
            GUILayout.Label((en ? "Forward / back" : "Vor / zurück") + "  <b>" + (en ? "Home / End" : "Pos1 / Ende") + "</b>   " + Cm(p.Fwd), line);
            GUILayout.Label((en ? "Toward edge / centre" : "Zum Rand / zur Mitte") + "  <b>Shift + " + (en ? "End / Home" : "Ende / Pos1") + "</b>   " + Cm(p.Side), line);
            GUILayout.Label((en ? "Size" : "Größe") + "  <b>Shift + " + (en ? "PgUp / PgDn" : "Bild ↑ / Bild ↓") + "</b>   " + (p.Scale * 100f).ToString("0", CultureInfo.InvariantCulture) + " %", line);
            GUILayout.Space(8);
            GUILayout.Label(en ? "Hold Alt = fine steps.  Del = default.  F8 = save and close." : "Alt halten = feine Schritte.  Entf = Standard.  F8 = speichern und schließen.", line);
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

// Gameplay-Modul: Ping / Markieren (eigener Code, 0.80, Wunsch eines Mitspielers).
// Taste (Standard: mittlere Maustaste, änderbar im Reiter „Tasten“) setzt eine Markierung an die Stelle, auf die man schaut.
// Alle Mitspieler sehen sie ein paar Sekunden lang, auch durch Wände, mit Text und Entfernung.
// - Monster = rote Warnung „GEFAHR!“ (ohne Namen, das Spiel soll geheimnisvoll bleiben)
// - Masked = wie ein Spieler (Name des Vorbilds), sonst würde der Ping ihn verraten
// - Gegenstand = Name, Spieler = Name, sonst „HIER“
// Jeder Spieler hat höchstens einen Ping, ein neuer ersetzt den alten. Noch einmal drücken innerhalb von 10 s nimmt ihn zurück.
// Sichtbar ist ein Ping nur dort, wo er liegt: draußen (auch Schiff/Drohne), im Gebäude, im zweiten Gebäude; dazu je Welt
// (Schattenwelt). Entschieden wird bei jedem Zuschauer selbst nach Ort des Pings und der eigenen (bzw. Zuschauer-)Kamera.
// Netz: Client -> Host "ping.req", Host -> alle "ping.show" (Host zeigt seine eigenen und die der Clients selbst an).
// 0.85: Drohne pingbar (Wunsch 22.11.), Markierungen auf Drohne/Monster/Spieler/Gegenstand fliegen mit (Ziel = Drohne oder NetworkObjectId).

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class Ping
    {
        internal enum Kind : byte { Here = 0, Item = 1, Player = 2, Danger = 3, Drone = 4, Remove = 5 }
        internal const byte TNone = 0, TDrone = 1, TNet = 2;   // 0.85: Ziel, dem die Markierung folgt
        private static ConfigEntry<float> duration, range, volume;
        private static ConfigEntry<int> size;
        private static ConfigEntry<bool> point;
        private static InputActionRef key;
        private static float nextAllowed;
        private const float UndoWindow = 10f;
        private static float undoUntil;   // bis dahin nimmt der nächste Druck den eigenen Ping zurück

        /// <summary>0 = draußen, 1 = Gebäude, 2 = zweites Gebäude (grüne Pyramide). Innenräume liegen weit unter der Oberfläche.</summary>
        internal static int Zone(Vector3 p) => p.y >= -80f ? 0 : Green.GreenBuilding.In(p) ? 2 : 1;

        private sealed class InputActionRef { public UnityEngine.InputSystem.InputAction A; }

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Ping";
            duration = c.Bind(S, "Anzeigedauer (s)", 8f, new ConfigDescription("So lange bleibt eine Markierung sichtbar.", new AcceptableValueRange<float>(2f, 30f)));
            range = c.Bind(S, "Reichweite (m)", 80f, new ConfigDescription("So weit reicht der Ping.", new AcceptableValueRange<float>(10f, 200f)));
            size = c.Bind(S, "Größe", 28, new ConfigDescription("Größe der Markierung und Schrift (Pixel bei 1080p).", new AcceptableValueRange<int>(14, 60)));
            volume = c.Bind(S, "Lautstärke", 0.6f, new ConfigDescription("Lautstärke des kurzen Pings (0 = stumm).", new AcceptableValueRange<float>(0f, 1f)));
            point = c.Bind(S, "Zeigen beim Ping", true, "0.80.2: Beim Pingen macht deine Figur die Zeige-Geste (wie Emote 2).");
            key = new InputActionRef { A = Menu.FlowKeys.Register("ping", "Ping / Markieren", "Markiert die Stelle, auf die du schaust, für alle. Auf Monstern als Warnung. Nochmal innerhalb von 10 s nimmt die Markierung zurück.", "Spieler", "<Mouse>/middleButton").Action };
            key.A.performed += _ => { try { Press(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Ping: " + e.Message); } };

            Messages.On("ping.show", r => { Read(r, out int who, out Vector3 pos, out Kind k, out string label, out Target t); PingUI.Get().Show(who, pos, k, label, t); });
            Messages.OnHost("ping.req", (sender, r) =>
            {
                Read(r, out int who, out Vector3 pos, out Kind k, out string label, out Target t);
                var p = PlayerOfClient(sender);
                if (p == null) return;
                who = (int)p.playerClientId;
                if (label.Length > 40) label = label.Substring(0, 40);
                Relay(who, pos, k, label, t);
            });
            Messages.OnReset += () => { PingUI.Clear(); undoUntil = 0f; };
            LethalFlowPlugin.Log.LogInfo("Ping: aktiv (Taste im Reiter Tasten).");
        }

        private static PlayerControllerB PlayerOfClient(ulong clientId)
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return null;
            if (sor.ClientPlayerList.TryGetValue(clientId, out int idx) && idx >= 0 && idx < sor.allPlayerScripts.Length) return sor.allPlayerScripts[idx];
            return null;
        }

        internal struct Target { public byte Type; public ulong Id; public float Up; }

        private static void Read(FastBufferReader r, out int who, out Vector3 pos, out Kind k, out string label, out Target t)
        {
            r.ReadValueSafe(out who); r.ReadValueSafe(out pos); r.ReadValueSafe(out byte kb); r.ReadValueSafe(out label);
            k = (Kind)kb;
            t = default;
            r.ReadValueSafe(out t.Type); r.ReadValueSafe(out t.Id); r.ReadValueSafe(out t.Up);
        }

        private static void Write(FastBufferWriter w, int who, Vector3 pos, Kind k, string label, Target t)
        {
            w.WriteValueSafe(who); w.WriteValueSafe(pos); w.WriteValueSafe((byte)k); w.WriteValueSafe(label ?? "");
            w.WriteValueSafe(t.Type); w.WriteValueSafe(t.Id); w.WriteValueSafe(t.Up);
        }

        private static void Relay(int who, Vector3 pos, Kind k, string label, Target t)
        {
            PingUI.Get().Show(who, pos, k, label, t);
            Messages.SendToClients("ping.show", 96 + label.Length * 4, w => Write(w, who, pos, k, label, t));
        }

        private static Target Net(Component c, float up)
        {
            var no = c != null ? c.GetComponentInParent<NetworkObject>() : null;
            return no != null && no.IsSpawned ? new Target { Type = TNet, Id = no.NetworkObjectId, Up = up } : default;
        }

        private static void Press()
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            var drone = Ship.DronePilot.PilotCam;   // 0.80.2: beim Drohnenfliegen pingt die Drohne
            if (me == null || !me.isPlayerControlled || me.isPlayerDead || me.isTypingChat || me.gameplayCamera == null) return;
            if (drone == null && me.inTerminalMenu) return;
            if (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen) return;
            if (Time.unscaledTime < nextAllowed) return;
            nextAllowed = Time.unscaledTime + 0.4f;
            int who = (int)me.playerClientId;
            var nm = NetworkManager.Singleton;
            if (Time.time < undoUntil)
            {
                undoUntil = 0f;
                if (nm == null || nm.IsServer) { Relay(who, default, Kind.Remove, "", default); return; }
                PingUI.Get().Show(who, default, Kind.Remove, "");
                Messages.SendToHost("ping.req", 96, w => Write(w, who, default, Kind.Remove, "", default));
                return;
            }
            var cam = drone != null ? drone.transform : me.gameplayCamera.transform;
            if (!Aim(me, cam.position, cam.forward, range.Value, drone != null ? 1.6f : 0f, out var pos, out var kind, out var label, out var tgt)) return;   // 0.80.4: Drohne traf sonst ihren eigenen Körper (~1 m)
            undoUntil = Time.time + Mathf.Min(UndoWindow, duration.Value);
            if (drone == null && point.Value) Point(me);
            if (nm == null || nm.IsServer) { Relay(who, pos, kind, label, tgt); return; }
            PingUI.Get().Show(who, pos, kind, label, tgt);   // sofort selbst sehen
            Messages.SendToHost("ping.req", 96 + label.Length * 4, w => Write(w, who, pos, kind, label, tgt));
        }

        // Zeige-Geste wie Emote 2 (PerformEmote ohne Tasten-Kontext nachgebaut)
        private static void Point(PlayerControllerB me)
        {
            try
            {
                if (me.performingEmote || !me.CheckConditionsForEmote() || me.timeSinceStartingEmote < 0.5f) return;
                me.timeSinceStartingEmote = 0f;
                me.performingEmote = true;
                me.playerBodyAnimator.SetInteger("emoteNumber", 2);
                me.StartPerformingEmoteServerRpc();
                PingUI.Get().StartCoroutine(StopPoint(me));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Ping Zeigen: " + e.Message); }
        }

        // 0.80.4: Zeigen nach kurzer Zeit beenden (Emotes laufen sonst, bis man sich bewegt)
        private static System.Collections.IEnumerator StopPoint(PlayerControllerB me)
        {
            float t0 = me.timeSinceStartingEmote;
            yield return new WaitForSeconds(1.6f);
            if (me == null || !me.performingEmote || me.playerBodyAnimator == null || me.playerBodyAnimator.GetInteger("emoteNumber") != 2) yield break;
            if (me.timeSinceStartingEmote < 1.4f) yield break;   // inzwischen neu gestartet
            me.performingEmote = false;
            me.StopPerformingEmoteServerRpc();
            me.timeSinceStartingEmote = 0f;
        }

        private static readonly RaycastHit[] hits = new RaycastHit[32];

        private static bool Aim(PlayerControllerB me, Vector3 from, Vector3 dir, float max, float minDist, out Vector3 pos, out Kind kind, out string label, out Target tgt)
        {
            pos = from + dir * 10f; kind = Kind.Here; label = L.T("HIER", "HERE"); tgt = default;
            int n = Physics.RaycastNonAlloc(from, dir, hits, max, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(hits, 0, n, Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
            // 0.85: Drohne hat keine Collider -> Strahl-Nähe prüfen (nicht beim Selbstfliegen), vor der ersten festen Fläche
            if (minDist <= 0f && Ship.DroneBody.HasPose)
            {
                Vector3 d = Ship.DroneBody.Pos - from;
                float along = Vector3.Dot(d, dir);
                float firstWall = max;
                for (int i = 0; i < n; i++) if (hits[i].collider != null && !hits[i].collider.isTrigger && !hits[i].collider.transform.IsChildOf(me.transform)) { firstWall = hits[i].distance; break; }
                if (along > 0.5f && along < max && along < firstWall + 0.5f && (d - dir * along).magnitude < Mathf.Max(0.9f, along * 0.04f))
                {
                    pos = Ship.DroneBody.Pos + Vector3.up * 0.4f; kind = Kind.Drone; label = L.T("DROHNE", "DRONE");
                    tgt = new Target { Type = TDrone, Up = 0.4f };
                    return true;
                }
            }
            if (n == 0) return false;
            for (int i = 0; i < n; i++)
            {
                var col = hits[i].collider;
                if (col == null || hits[i].distance < minDist || col.transform.IsChildOf(me.transform)) continue;
                var ecd = col.GetComponentInParent<EnemyAICollisionDetect>();
                if (ecd != null && ecd.mainScript != null && !ecd.mainScript.isEnemyDead)
                {
                    pos = ecd.mainScript.transform.position + Vector3.up * 1.2f; tgt = Net(ecd.mainScript, 1.2f);
                    if (ecd.mainScript is MaskedPlayerEnemy mk && (mk.mimickingPlayer != null || Ideas.MaskedCrew.Active))
                    {
                        // wie ein Spieler: angezeigter Name (Zufallsname/Mitspieler), sonst neutral – der Ping darf ihn nicht verraten
                        kind = Kind.Player;
                        Ideas.MaskedCrew.ShownName.TryGetValue(mk.GetInstanceID(), out var sn);
                        label = !string.IsNullOrEmpty(sn) ? sn : L.T("HIER", "HERE");
                        if (string.IsNullOrEmpty(sn)) kind = Kind.Here;
                    }
                    else { kind = Kind.Danger; label = L.T("GEFAHR!", "DANGER!"); }
                    return true;
                }
                var p = col.GetComponentInParent<PlayerControllerB>();
                if (p != null && Shadow.ShadowWorld.Separated(me, p)) continue;   // unsichtbar in der anderen Welt
                if (p != null && p != me && p.isPlayerControlled)
                {
                    pos = p.transform.position + Vector3.up * 1.2f; kind = Kind.Player; label = p.playerUsername; tgt = Net(p, 1.2f); return true;
                }
                var g = col.GetComponentInParent<GrabbableObject>();
                if (g != null && g.itemProperties != null && !g.isHeld)
                {
                    pos = g.transform.position + Vector3.up * 0.3f; kind = Kind.Item; label = g.itemProperties.itemName; tgt = Net(g, 0.3f); return true;
                }
                if (col.isTrigger) continue;   // Auslöser-Zonen (Räume, Türen) nicht als Wand werten
                pos = hits[i].point + hits[i].normal * 0.1f;
                // 0.80.2: kleine Gegenstände knapp verfehlt (Strahl traf den Boden daneben) -> nächster Gegenstand im Umkreis
                GrabbableObject best = null; float bd = 0.9f;
                foreach (var c2 in Physics.OverlapSphere(hits[i].point, 0.9f, ~0, QueryTriggerInteraction.Collide))
                {
                    var g2 = c2 != null ? c2.GetComponentInParent<GrabbableObject>() : null;
                    if (g2 == null || g2.isHeld || g2.itemProperties == null) continue;
                    float dd = Vector3.Distance(g2.transform.position, hits[i].point);
                    if (dd < bd) { bd = dd; best = g2; }
                }
                if (best != null) { pos = best.transform.position + Vector3.up * 0.3f; kind = Kind.Item; label = best.itemProperties.itemName; tgt = Net(best, 0.3f); }
                return true;
            }
            return false;
        }

        /// <summary>0.80 AutoTest: Ping auslösen wie mit der Taste (ohne Sperrzeit).</summary>
        internal static void TestPing() { nextAllowed = 0f; Press(); }

        internal static float Duration => duration.Value;
        internal static int Size => size.Value;
        internal static float Volume => volume.Value;
    }

    /// <summary>Anzeige der Pings (eigene Leinwand über dem Bild).</summary>
    internal sealed class PingUI : MonoBehaviour
    {
        private static PingUI inst;
        private sealed class Mark { public int Who; public byte World; public Vector3 Pos; public Ping.Kind Kind; public string Label; public float Until; public Ping.Target T; public Transform Follow; public RectTransform R; public Image Icon; public TextMeshProUGUI Text, Shadow; }
        private readonly Dictionary<int, Mark> marks = new Dictionary<int, Mark>();
        private RectTransform root;
        private static Sprite diamond;
        private AudioClip beep;

        internal static PingUI Get()
        {
            if (inst != null) return inst;
            var go = new GameObject("LFPing");
            DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            inst = go.AddComponent<PingUI>();
            inst.root = (RectTransform)go.transform;
            return inst;
        }

        internal static void Clear() { if (inst != null) { foreach (var m in inst.marks.Values) if (m.R != null) Destroy(m.R.gameObject); inst.marks.Clear(); } }

        private static Sprite Diamond()
        {
            if (diamond != null) return diamond;
            const int N = 64;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Mathf.Abs(x - N / 2f + 0.5f) + Mathf.Abs(y - N / 2f + 0.5f);
                    float a = Mathf.Clamp01((N / 2f - 1 - d)), inner = Mathf.Clamp01((N / 2f - 9 - d));
                    // Rand voll, innen halb durchsichtig
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Max(a - inner, inner * 0.45f)));
                }
            t.Apply();
            DontDestroyOnLoad(t);
            diamond = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
            DontDestroyOnLoad(diamond);
            return diamond;
        }

        private static Color ColorOf(Ping.Kind k)
        {
            switch (k)
            {
                case Ping.Kind.Danger: return new Color(1f, 0.25f, 0.2f);
                case Ping.Kind.Item: return new Color(1f, 0.85f, 0.3f);
                case Ping.Kind.Player: return new Color(0.45f, 0.85f, 1f);
                case Ping.Kind.Drone: return new Color(0.5f, 1f, 0.6f);
                default: return new Color(1f, 0.6f, 0.15f);   // Firmen-Orange
            }
        }

        private static TextMeshProUGUI NewText(Transform parent, string name)
        {
            var tg = new GameObject(name, typeof(RectTransform)); tg.transform.SetParent(parent, false);
            var t = tg.AddComponent<TextMeshProUGUI>();
            try { if (HUDManager.Instance != null && HUDManager.Instance.chatText != null) t.font = HUDManager.Instance.chatText.font; } catch { }
            t.raycastTarget = false; t.alignment = TextAlignmentOptions.Top; t.enableWordWrapping = false; t.richText = false;
            return t;
        }

        private static byte WorldOf(int idx)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            return all != null && idx >= 0 && idx < all.Length ? Shadow.ShadowWorld.World(all[idx]) : (byte)0;
        }

        internal void Show(int who, Vector3 pos, Ping.Kind kind, string label, Ping.Target t = default)
        {
            if (kind == Ping.Kind.Remove)
            {
                if (marks.TryGetValue(who, out var old)) { old.Until = 0f; if (old.R != null) old.R.gameObject.SetActive(false); }
                return;
            }
            if (!marks.TryGetValue(who, out var m) || m.R == null)
            {
                m = new Mark { Who = who };
                var go = new GameObject("Ping_" + who, typeof(RectTransform));
                m.R = (RectTransform)go.transform; m.R.SetParent(root, false);
                m.R.anchorMin = m.R.anchorMax = Vector2.zero; m.R.pivot = new Vector2(0.5f, 0.5f);
                var ig = new GameObject("Icon", typeof(RectTransform)); ig.transform.SetParent(m.R, false);
                m.Icon = ig.AddComponent<Image>(); m.Icon.sprite = Diamond(); m.Icon.raycastTarget = false;
                // 0.80.1: ohne Outline/Fett (verzerrte die Spielschrift zu Zeichensalat, Gerätetest 0.80.0) – Schatten als zweiter Text
                m.Shadow = NewText(m.R, "Shadow"); m.Text = NewText(m.R, "Text");
                marks[who] = m;
            }
            m.Pos = pos; m.World = WorldOf(who); m.Kind = kind; m.Label = label; m.Until = Time.time + Ping.Duration; m.T = t; m.Follow = null;
            if (t.Type == Ping.TNet)
                try { var nm = NetworkManager.Singleton; if (nm != null && nm.SpawnManager != null && nm.SpawnManager.SpawnedObjects.TryGetValue(t.Id, out var no) && no != null) m.Follow = no.transform; } catch { }
            int s = Ping.Size;
            ((RectTransform)m.Icon.transform).sizeDelta = new Vector2(s, s);
            var tr = (RectTransform)m.Text.transform; tr.sizeDelta = new Vector2(500, s * 3); tr.anchoredPosition = new Vector2(0, -s * 1.6f);
            var sr = (RectTransform)m.Shadow.transform; sr.sizeDelta = tr.sizeDelta; sr.anchoredPosition = tr.anchoredPosition + new Vector2(2, -2);
            m.Text.fontSize = m.Shadow.fontSize = Mathf.Max(22f, s * 0.9f);
            if (!Visible(m, ViewCam(out var viewer), viewer)) { m.R.gameObject.SetActive(false); return; }
            m.R.gameObject.SetActive(true);
            Beep(kind);
        }

        private void Beep(Ping.Kind kind)
        {
            try
            {
                var hud = HUDManager.Instance;
                if (hud == null || hud.UIAudio == null || Ping.Volume <= 0f) return;
                if (beep == null)
                {
                    // kurzer Zweiklang, selbst erzeugt (kein Asset nötig)
                    const int rate = 44100; int len = rate / 6;
                    var d = new float[len];
                    for (int i = 0; i < len; i++)
                    {
                        float t = i / (float)rate, f = i < len / 2 ? 880f : 1320f;
                        d[i] = Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 14f) * 0.5f;
                    }
                    beep = AudioClip.Create("LFPing", len, 1, rate, false); beep.SetData(d, 0);
                    DontDestroyOnLoad(beep);
                }
                hud.UIAudio.PlayOneShot(beep, Ping.Volume * (kind == Ping.Kind.Danger ? 1f : 0.7f));
            }
            catch { }
        }

        // Kamera, durch die ich gerade schaue, und der Spieler, dessen Welt ich dabei sehe
        private static Camera ViewCam(out PlayerControllerB viewer)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            viewer = me;
            if (Ship.DronePilot.PilotCam != null) return Ship.DronePilot.PilotCam;
            if (me == null) return null;
            var sor = StartOfRound.Instance;
            if (!me.isPlayerDead || sor == null || sor.spectateCamera == null || !sor.spectateCamera.enabled) return me.gameplayCamera;
            viewer = me.spectatedPlayerScript;
            return sor.spectateCamera;
        }

        private static bool Visible(Mark m, Camera cam, PlayerControllerB viewer) =>
            cam != null && Ping.Zone(m.Pos) == Ping.Zone(cam.transform.position) && m.World == Shadow.ShadowWorld.World(viewer);

        private void LateUpdate()
        {
            if (marks.Count == 0) return;
            var cam = ViewCam(out var viewer);
            var size = root.rect.size;
            foreach (var m in marks.Values)
            {
                if (m.R == null) continue;
                float left = m.Until - Time.time;
                if (left <= 0f || cam == null) { if (m.R.gameObject.activeSelf) m.R.gameObject.SetActive(false); continue; }
                // 0.85: mitfliegen (Drohne, Monster, Spieler, Gegenstand); verschwundenes Ziel = letzte Stelle bleibt
                if (m.T.Type == Ping.TDrone) { if (Ship.DroneBody.HasPose) m.Pos = Ship.DroneBody.Pos + Vector3.up * m.T.Up; }
                else if (m.Follow != null) m.Pos = m.Follow.position + Vector3.up * m.T.Up;
                if (!Visible(m, cam, viewer)) { if (m.R.gameObject.activeSelf) m.R.gameObject.SetActive(false); continue; }
                var v = cam.WorldToViewportPoint(m.Pos);
                bool behind = v.z < 0f;
                if (behind) { v.x = 1f - v.x; v.y = 1f - v.y; }
                bool edge = behind || v.x < 0.03f || v.x > 0.97f || v.y < 0.05f || v.y > 0.95f;
                if (edge)
                {
                    // am Rand festhalten (Richtung zeigen)
                    var c = new Vector2(v.x - 0.5f, v.y - 0.5f);
                    if (behind && c.sqrMagnitude < 1e-4f) c = new Vector2(0, -1);
                    float k = Mathf.Min(0.47f / Mathf.Max(1e-4f, Mathf.Abs(c.x)), 0.45f / Mathf.Max(1e-4f, Mathf.Abs(c.y)));
                    if (behind || k < 1f) c *= k;
                    v.x = c.x + 0.5f; v.y = c.y + 0.5f;
                }
                m.R.anchoredPosition = new Vector2(v.x * size.x, v.y * size.y);
                float dist = Vector3.Distance(cam.transform.position, m.Pos);
                var col = ColorOf(m.Kind);
                float a = Mathf.Clamp01(left / 0.8f);
                if (m.Kind == Ping.Kind.Danger) a *= 0.7f + 0.3f * Mathf.Abs(Mathf.Sin(Time.time * 6f));   // Warnung blinkt
                m.Icon.color = new Color(col.r, col.g, col.b, a);
                m.Text.color = new Color(col.r, col.g, col.b, a);
                m.Text.text = m.Shadow.text = $"{m.Label}\n{Mathf.RoundToInt(dist)} m";
                m.Shadow.color = new Color(0f, 0f, 0f, a * 0.85f);
                if (!m.R.gameObject.activeSelf) m.R.gameObject.SetActive(true);
            }
        }
    }
}

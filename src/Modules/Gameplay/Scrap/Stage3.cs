// Eigener Schrott Stufe 3 (1.5.0, Darius-Antworten 18.12.): Tonbandgerät, Blaue Pyramide, Blumen-Herz.
// Eigene Ideen, eigener Code, eigene Klänge. Was jeder PC selbst sehen kann (Inventar, im Gebäude), rechnet jeder PC selbst;
// den Bracken-Zustand schickt der Träger über den Host an alle, den Zeitpunkt fürs Abspielen des Tonbands bestimmt der Host.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    /// <summary>Zustand eines Stufe-3-Items (Tonbandgerät, Blumen-Herz). Hängt am Prefab, läuft auf jedem PC.</summary>
    internal class Stage3Item : MonoBehaviour
    {
        public Effect Fx;
        internal GrabbableObject G;
        internal NetworkObject No;
        internal AudioSource Src;

        // Tonband: höchstens 8 Schnipsel (Darius: Arbeitsspeicher)
        internal readonly List<AudioClip> Snips = new List<AudioClip>();
        private float nextPlay;
        private Transform spoolL, spoolR;
        // Herz
        internal bool Bloomed, Fresh;
        private Transform heart;
        private float beatAt, beatStart = -10f;

        private void Start()
        {
            G = GetComponent<GrabbableObject>();
            No = GetComponent<NetworkObject>();
            var baseSrc = GetComponent<AudioSource>();
            Src = gameObject.AddComponent<AudioSource>();
            Src.playOnAwake = false; Src.spatialBlend = 1f; Src.rolloffMode = AudioRolloffMode.Linear; Src.dopplerLevel = 0f;
            Src.minDistance = 2f; Src.maxDistance = Fx == Effect.Tape ? 26f : 13f;
            if (baseSrc != null) Src.outputAudioMixerGroup = baseSrc.outputAudioMixerGroup;
            spoolL = transform.Find("Modell/Teil_spulen_links");
            spoolR = transform.Find("Modell/Teil_spulen_rechts");
            heart = transform.Find("Modell/Teil_herz");
            if (No != null && Stage3.FreshIds.Remove(No.NetworkObjectId)) Fresh = true;
        }

        private void OnDestroy()
        {
            foreach (var c in Snips) if (c != null) Object.Destroy(c);
            Snips.Clear();
        }

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        internal bool Held => G != null && G.isHeld && G.playerHeldBy != null;
        internal bool InShip => G != null && (G.isInShipRoom || G.isInElevator || Stage3.InShipBounds(transform.position));

        private void Update()
        {
            if (G == null) return;
            if (Fx == Effect.Tape) Tape();
            else if (Fx == Effect.FlowerHeart) Heart();
        }

        // ---------- Tonbandgerät ----------
        internal void AddSnip(float[] samples, int rate)
        {
            var clip = AudioClip.Create("LFTonband", samples.Length, 1, rate, false);
            clip.SetData(Stage3.Distort(samples), 0);
            Snips.Add(clip);
            while (Snips.Count > 8) { Object.Destroy(Snips[0]); Snips.RemoveAt(0); }
        }

        private void Tape()
        {
            bool idle = !Held && G.parentObject == null && !InShip;
            if (spoolL != null && Src.isPlaying) { spoolL.Rotate(0f, 160f * Time.deltaTime, 0f, Space.Self); spoolR?.Rotate(0f, 160f * Time.deltaTime, 0f, Space.Self); }
            if (!idle) { nextPlay = 0f; if (Src.isPlaying && (Held || InShip)) Src.Stop(); return; }
            if (!IsServer) return;
            if (nextPlay <= 0f) { nextPlay = Time.time + UnityEngine.Random.Range(8f, 20f); return; }
            if (Time.time < nextPlay) return;
            nextPlay = Time.time + UnityEngine.Random.Range(8f, 20f);
            int seed = UnityEngine.Random.Range(0, 1 << 20);
            ulong id = No.NetworkObjectId;
            Messages.SendToClients(Stage3.MsgTape, 16, w => { w.WriteValueSafe(id); w.WriteValueSafe(seed); });
            Play(seed);
            try { RoundManager.Instance?.PlayAudibleNoise(transform.position, 20f, 0.8f, 0, G.isInShipRoom, 0); } catch { }
        }

        internal void Play(int seed)
        {
            if (Held || InShip || Snips.Count == 0) return;
            Src.clip = Snips[seed % Snips.Count];
            Src.pitch = 0.75f; Src.volume = 1f; Src.loop = false;
            Src.Play();
        }

        // ---------- Blumen-Herz ----------
        private void Heart()
        {
            if (Fresh && !InShip) Fresh = false;
            if (!Bloomed && !Fresh && InShip) Bloom();
            // Herzschlag: normal 0,9 s, beim Rennen doppelt so schnell
            if (Held && !G.isPocketed)
            {
                int st = Stage3.HeartState(G.playerHeldBy);
                float gap = st > 0 ? 0.45f : 0.9f;
                if (Time.time > beatAt)
                {
                    beatAt = Time.time + gap;
                    beatStart = Time.time;
                    if (Stage3.Beat != null) Src.PlayOneShot(Stage3.Beat, Bloomed ? 0.35f : 0.55f);
                }
            }
            if (heart != null)
            {
                float t = Time.time - beatStart;
                float pulse = 1f + 0.12f * Mathf.Exp(-t * 9f) + 0.07f * Mathf.Exp(-Mathf.Max(0f, t - 0.14f) * 9f) * (t > 0.14f ? 1f : 0f);
                heart.localScale = Vector3.one * pulse;
            }
        }

        internal void Bloom()
        {
            if (Bloomed) return;
            Bloomed = true;
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Blumen-Herz war im Schiff – blüht, Bracken-Wirkung für immer weg.");
            if (!OwnScrap.Models.TryGetValue("blumen_herz_bluehend", out var m) || m == null || OwnScrap.BloomMats == null) return;
            var mgo = transform.Find("Modell");
            if (mgo == null) return;
            var mf = mgo.GetComponent<MeshFilter>(); var mr = mgo.GetComponent<MeshRenderer>();
            if (mf != null) mf.sharedMesh = m.Main;
            if (mr != null) { mr.sharedMaterials = OwnScrap.BloomMats; mr.enabled = !G.isPocketed; }
            OwnScrap.AddMoving(mgo.gameObject, m);
            heart = mgo.Find("Teil_herz");
            if (G.isPocketed) G.EnableItemMeshes(false);
        }
    }

    /// <summary>Hört die Stimme eines anderen Spielers mit (Audio-Thread) und schneidet sie in Schnipsel.</summary>
    internal class VoiceTap : MonoBehaviour
    {
        internal volatile Stage3Item Target;
        private float[] buf;
        private int len, silent, rate;
        private bool inSnip;
        private Stage3Item snipFor;

        private void Awake() { rate = AudioSettings.outputSampleRate; buf = new float[rate * 4]; }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var t = Target;
            if (t == null) { if (inSnip) Finish(); return; }
            int frames = data.Length / channels;
            float sum = 0f;
            for (int i = 0; i < data.Length; i += channels) sum += data[i] * data[i];
            bool loud = Mathf.Sqrt(sum / Mathf.Max(1, frames)) > 0.012f;
            if (!inSnip && !loud) return;
            if (!inSnip || snipFor != t) { if (inSnip) Finish(); inSnip = true; len = 0; silent = 0; snipFor = t; }
            for (int i = 0; i < data.Length && len < buf.Length; i += channels) buf[len++] = data[i];
            silent = loud ? 0 : silent + frames;
            if (silent > rate * 0.6f || len >= buf.Length) Finish();
        }

        private void Finish()
        {
            inSnip = false;
            int keep = len - Mathf.Min(silent, len);
            if (keep > rate * 0.5f && snipFor != null)
            {
                var a = new float[keep];
                Array.Copy(buf, a, keep);
                Stage3.Done.Enqueue((snipFor, a, rate));
            }
            len = 0; silent = 0; snipFor = null;
        }
    }

    internal class Stage3Gui : MonoBehaviour
    {
        private void OnGUI() { try { Stage3.DrawTags(); } catch { } }
    }

    internal static class Stage3
    {
        internal const string MsgTape = "scrap.tape", MsgBrk = "scrap.brk", MsgKill = "scrap.brkkill";
        internal static readonly ConcurrentQueue<(Stage3Item tape, float[] data, int rate)> Done = new ConcurrentQueue<(Stage3Item, float[], int)>();
        internal static AudioClip Beat;
        internal const string MsgFresh = "scrap.fresh";
        internal static readonly HashSet<ulong> FreshIds = new HashSet<ulong>();

        /// <summary>F9-Test: ein im Schiff erzeugtes Herz blüht erst, nachdem es einmal draußen war.</summary>
        internal static void MarkFresh(GameObject go)
        {
            var s = go.GetComponent<Stage3Item>(); var no = go.GetComponent<NetworkObject>();
            if (s != null) s.Fresh = true;
            if (no == null) return;
            ulong id = no.NetworkObjectId;
            Messages.SendToClients(MsgFresh, 8, w => w.WriteValueSafe(id));
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        private static PlayerControllerB[] All => StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : new PlayerControllerB[0];

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            Beat = MakeBeat();
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(Stage3), nameof(Tick)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "Update"), prefix: new HarmonyMethod(typeof(Stage3), nameof(SpeedBefore)), postfix: new HarmonyMethod(typeof(Stage3), nameof(SpeedAfter)));
            Stamina.SpeedFactors.Add(HeartFactor);
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.BeginGrabObject)), prefix: new HarmonyMethod(typeof(Stage3), nameof(NoGrab)));
            // Test 1.5.0: Aufheben ging trotzdem (anderer Weg als BeginGrabObject) -> auch die Anfrage an den Host sperren
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "GrabObjectServerRpc"), prefix: new HarmonyMethod(typeof(Stage3), nameof(NoGrabRpc)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DiscardHeldObject)), prefix: new HarmonyMethod(typeof(Stage3), nameof(NoDrop)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.DamagePlayer)), prefix: new HarmonyMethod(typeof(Stage3), nameof(NoDamage)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.KillPlayer)), prefix: new HarmonyMethod(typeof(Stage3), nameof(NoKill)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.PlayerIsTargetable)), postfix: new HarmonyMethod(typeof(Stage3), nameof(NotTargetable)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForPlayer)), postfix: new HarmonyMethod(typeof(Stage3), nameof(HideOne)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.CheckLineOfSightForClosestPlayer)), postfix: new HarmonyMethod(typeof(Stage3), nameof(HideOne)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.GetAllPlayersInLineOfSight)), postfix: new HarmonyMethod(typeof(Stage3), nameof(HideMany)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), nameof(EnemyAI.MeetsStandardPlayerCollisionConditions)), postfix: new HarmonyMethod(typeof(Stage3), nameof(HideOne)));
            var tur = AccessTools.Method(typeof(Turret), "CheckForPlayersInLineOfSight");
            if (tur != null) h.Patch(tur, postfix: new HarmonyMethod(typeof(Stage3), nameof(HideOne)));

            Messages.On(MsgFresh, r => { r.ReadValueSafe(out ulong id); var s = Find(id); if (s != null) s.Fresh = true; else FreshIds.Add(id); });
            Messages.On(MsgTape, r => { r.ReadValueSafe(out ulong id); r.ReadValueSafe(out int seed); Find(id)?.Play(seed); });
            Messages.On(MsgBrk, r => { r.ReadValueSafe(out int idx); r.ReadValueSafe(out byte st); if (Me == null || idx != (int)Me.playerClientId) states[idx] = st; });
            Messages.OnHost(MsgBrk, (sender, r) =>
            {
                r.ReadValueSafe(out int idx); r.ReadValueSafe(out byte st);
                states[idx] = st;
                Messages.SendToClients(MsgBrk, 8, w => { w.WriteValueSafe(idx); w.WriteValueSafe(st); });
            });
            Messages.On(MsgKill, r => { r.ReadValueSafe(out int _); KillMe(); });
            Messages.OnHost(MsgKill, (sender, r) => { r.ReadValueSafe(out int idx); HostKill(idx); });
            Messages.OnReset += Reset;

            var gui = new GameObject("LFSchrottStufe3");
            Object.DontDestroyOnLoad(gui);
            gui.hideFlags = HideFlags.HideAndDontSave;
            gui.AddComponent<Stage3Gui>();
        }

        private static Stage3Item Find(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no)) return null;
            return no.GetComponent<Stage3Item>();
        }

        internal static bool InShipBounds(Vector3 p)
        {
            var b = StartOfRound.Instance != null ? StartOfRound.Instance.shipInnerRoomBounds : null;
            return b != null && p.y > -100f && b.bounds.Contains(p);
        }

        private static Effect Fx(GrabbableObject o) { var d = o != null ? OwnScrap.Def(o) : null; return d != null ? d.Effect : Effect.None; }

        // ================= Blaue Pyramide =================
        /// <summary>Geist: lebt, ist im Gebäude und hat die blaue Pyramide irgendwo im Inventar.</summary>
        internal static bool Ghost(PlayerControllerB p)
        {
            if (p == null || !p.isPlayerControlled || p.isPlayerDead || !p.isInsideFactory || p.ItemSlots == null) return false;
            foreach (var o in p.ItemSlots) if (o != null && Fx(o) == Effect.BluePyramid) return true;
            return false;
        }

        /// <summary>Mit ausgelöstem Aktenkoffer wissen Monster trotzdem, wo der Geist ist.</summary>
        private static bool CaseAlarm(PlayerControllerB p)
        {
            if (p == null || p.ItemSlots == null) return false;
            foreach (var o in p.ItemSlots)
            {
                var s = o != null ? o.GetComponent<Stage2Item>() : null;
                if (s != null && s.Fx == Effect.Briefcase && s.Alarmed) return true;
            }
            return false;
        }

        private static bool Unseen(PlayerControllerB p) => Ghost(p) && !CaseAlarm(p);

        internal static bool NoFists(PlayerControllerB p) => Ghost(p) || HeartState(p) == 2 || (p == Me && Green.GreenJump.Locked);   // 1.7.0: grüne Pyramide springt gleich

        private static bool NoGrab(PlayerControllerB __instance) => !(__instance == Me && Ghost(__instance));
        private static bool NoGrabRpc(PlayerControllerB __instance)
        {
            if (__instance != Me || !Ghost(__instance)) return true;
            // eigene Anfrage stoppen; Vanilla-GrabObject räumt bei grabInvalidated selbst auf (Gewicht, Animation)
            __instance.grabInvalidated = true;
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Geist kann nichts aufheben.");
            return false;
        }

        private static bool NoDrop(PlayerControllerB __instance)
        {
            if (__instance != Me) return true;
            if (HeartState(__instance) == 2) return false;
            if (Ghost(__instance) && Fx(__instance.currentlyHeldObjectServer) == Effect.BluePyramid) return false;
            return true;
        }

        private static bool Allowed(CauseOfDeath c) => c == CauseOfDeath.Gravity || c == CauseOfDeath.Blast || c == CauseOfDeath.Abandoned;
        private static bool NoDamage(PlayerControllerB __instance, CauseOfDeath causeOfDeath) => !(__instance == Me && Unseen(__instance) && !Allowed(causeOfDeath));
        private static bool NoKill(PlayerControllerB __instance, CauseOfDeath causeOfDeath) => !(__instance == Me && Unseen(__instance) && !Allowed(causeOfDeath));

        private static void NotTargetable(PlayerControllerB playerScript, ref bool __result) { if (__result && Unseen(playerScript)) __result = false; }
        private static void HideOne(ref PlayerControllerB __result) { if (__result != null && Unseen(__result)) __result = null; }
        private static void HideMany(ref PlayerControllerB[] __result)
        {
            if (__result == null || !__result.Any(Unseen)) return;
            var keep = __result.Where(p => p != null && !Unseen(p)).ToArray();
            __result = keep.Length > 0 ? keep : null;
        }

        // ---------- lokaler Geist: Schwarz-Weiß, leise Stimmen, durch Türen, Namensschilder ----------
        private static bool ghostOn;
        private static Volume gray;
        private static readonly List<Collider> doorCols = new List<Collider>();
        private static readonly Dictionary<AudioSource, float> voiceVol = new Dictionary<AudioSource, float>();

        private static void LocalGhost(PlayerControllerB me, bool on)
        {
            if (on != ghostOn)
            {
                ghostOn = on;
                LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Blaue Pyramide " + (on ? "wirkt (Geist)." : "wirkt nicht mehr."));
                SetGray(on);
                Doors(me, on);
                if (!on) RestoreVoices();
            }
            if (!on) return;
            var sm = SoundManager.Instance;
            foreach (var p in All)
            {
                if (p == null || p == me || !p.isPlayerControlled) continue;
                var src = p.currentVoiceChatAudioSource;
                if (src != null)
                {
                    if (!voiceVol.ContainsKey(src)) voiceVol[src] = src.volume;
                    src.volume = voiceVol[src] * 0.35f;
                }
                try { if (sm != null) sm.playerVoicePitchTargets[(int)p.playerClientId] = 0.8f; } catch { }
            }
        }

        private static void RestoreVoices()
        {
            foreach (var kv in voiceVol) if (kv.Key != null) kv.Key.volume = kv.Value;
            voiceVol.Clear();
            var sm = SoundManager.Instance;
            if (sm == null) return;
            try { foreach (var p in All) if (p != null) sm.playerVoicePitchTargets[(int)p.playerClientId] = 1f; } catch { }
        }

        private static void SetGray(bool on)
        {
            try
            {
                if (gray == null)
                {
                    var go = new GameObject("LFGeistBlick");
                    Object.DontDestroyOnLoad(go);
                    var other = Object.FindObjectsOfType<Volume>().FirstOrDefault(v => v != null && v.isGlobal);
                    if (other != null) go.layer = other.gameObject.layer;
                    gray = go.AddComponent<Volume>();
                    gray.isGlobal = true; gray.priority = 1000f;
                    var prof = ScriptableObject.CreateInstance<VolumeProfile>();
                    var ca = prof.Add<ColorAdjustments>(true);
                    ca.saturation.Override(-100f);
                    gray.sharedProfile = prof;
                }
                gray.weight = on ? 1f : 0f;
                gray.enabled = on;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Blaue Pyramide Schwarz-Weiß: " + e.Message); }
        }

        private static void Doors(PlayerControllerB me, bool on)
        {
            var cc = me != null ? me.thisController : null;
            if (!on)
            {
                foreach (var c in doorCols) if (c != null && cc != null) Physics.IgnoreCollision(cc, c, false);
                doorCols.Clear();
                return;
            }
            if (cc == null) return;
            var set = new HashSet<Collider>();
            foreach (var d in Object.FindObjectsOfType<DoorLock>())
            {
                if (d == null) continue;
                foreach (var c in d.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) set.Add(c);
                var par = d.transform.parent;
                if (par != null)
                    foreach (var c in par.GetComponentsInChildren<Collider>(true))
                        if (!c.isTrigger && c.name.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0 && c.bounds.size.x < 4f && c.bounds.size.z < 4f) set.Add(c);
            }
            foreach (var t in Object.FindObjectsOfType<TerminalAccessibleObject>())
                if (t != null && t.isBigDoor)
                    foreach (var c in t.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) set.Add(c);
            foreach (var c in set) { Physics.IgnoreCollision(cc, c, true); doorCols.Add(c); }
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Geist geht durch {doorCols.Count} Tür-Kollider.");
        }

        internal static void DrawTags()
        {
            var me = Me;
            if (!ghostOn || me == null || me.gameplayCamera == null) return;
            var cam = me.gameplayCamera;
            bool flicker = CaseAlarm(me);
            if (flicker && UnityEngine.Random.value < 0.35f) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Screen.height / 50f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            void Tag(Vector3 w, string text, Color col)
            {
                if ((w - cam.transform.position).sqrMagnitude > 30f * 30f) return;
                var sp = cam.WorldToScreenPoint(w);
                if (sp.z <= 0.1f) return;
                float x = sp.x / cam.pixelWidth * Screen.width, y = Screen.height - sp.y / cam.pixelHeight * Screen.height;
                style.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
                GUI.Label(new Rect(x - 149f, y - 11f, 300f, 24f), text, style);
                style.normal.textColor = col;
                GUI.Label(new Rect(x - 150f, y - 12f, 300f, 24f), text, style);
            }
            foreach (var p in All)
                if (p != null && p != me && p.isPlayerControlled && !p.isPlayerDead) Tag(p.transform.position + Vector3.up * 2.3f, p.playerUsername, new Color(1f, 0.6f, 0.2f));
            if (RoundManager.Instance != null)
                foreach (var e in RoundManager.Instance.SpawnedEnemies)
                    if (e != null && !e.isEnemyDead && e.enemyType != null) Tag(e.transform.position + Vector3.up * 2f, e.enemyType.enemyName, new Color(1f, 0.3f, 0.25f));
        }

        // ---------- andere Spieler: unsichtbar, stumm, Fußspuren ----------
        private sealed class HideInfo { public List<Renderer> R = new List<Renderer>(); public bool Canvas; public GrabbableObject Item; }
        private static readonly Dictionary<int, HideInfo> hidden = new Dictionary<int, HideInfo>();
        private static readonly Dictionary<int, Vector3> lastStep = new Dictionary<int, Vector3>();
        private static readonly Dictionary<int, bool> stepSide = new Dictionary<int, bool>();
        private static readonly HashSet<AudioSource> muted = new HashSet<AudioSource>();
        private static Material stepMat;

        private static void SetHidden(PlayerControllerB p, bool hide)
        {
            int id = (int)p.playerClientId;
            bool was = hidden.TryGetValue(id, out var info);
            if (hide)
            {
                if (!was)
                {
                    info = new HideInfo();
                    foreach (var r in p.GetComponentsInChildren<Renderer>()) if (r != null && r.enabled) { r.enabled = false; info.R.Add(r); }
                    if (p.usernameCanvas != null) { info.Canvas = p.usernameCanvas.enabled; p.usernameCanvas.enabled = false; }
                    hidden[id] = info;
                }
                var o = p.currentlyHeldObjectServer;
                if (o != null && !o.isPocketed) { o.EnableItemMeshes(false); foreach (var l in o.GetComponentsInChildren<Light>()) l.enabled = false; info.Item = o; }
                return;
            }
            if (!was) return;
            hidden.Remove(id);
            if (!p.isPlayerDead)
            {
                foreach (var r in info.R) if (r != null) r.enabled = true;
                if (p.usernameCanvas != null) p.usernameCanvas.enabled = info.Canvas;
            }
            var it = info.Item;
            if (it != null && it.isHeld && !it.isPocketed) { it.EnableItemMeshes(true); foreach (var l in it.GetComponentsInChildren<Light>(true)) l.enabled = true; }
        }

        private static bool LitByMe(PlayerControllerB me, PlayerControllerB p)
        {
            if (me == null || me.gameplayCamera == null) return false;
            bool light = me.helmetLight != null && me.helmetLight.enabled;
            if (me.currentlyHeldObjectServer is FlashlightItem f && f.isBeingUsed) light = true;
            if (!light) return false;
            var cam = me.gameplayCamera.transform;
            var to = p.transform.position + Vector3.up - cam.position;
            return to.magnitude < 15f && Vector3.Angle(cam.forward, to) < 22f;
        }

        private static bool MyWalkieOn(PlayerControllerB me)
        {
            if (me == null || me.ItemSlots == null) return false;
            foreach (var o in me.ItemSlots) if (o is WalkieTalkie w && w.isBeingUsed) return true;
            return me.ItemOnlySlot is WalkieTalkie u && u.isBeingUsed;   // Tab-Platz (v80)
        }

        private static void Others(PlayerControllerB me)
        {
            foreach (var p in All)
            {
                if (p == null || p == me) continue;
                int id = (int)p.playerClientId;
                bool ghost = Ghost(p);
                bool alarm = ghost && CaseAlarm(p);
                bool brk = HeartState(p) == 2 && p.isPlayerControlled && !p.isPlayerDead;
                bool other = Shadow.ShadowWorld.Separated(me, p);   // 1.6.0: andere Welt = unsichtbar und stumm, auch über Funk
                SetHidden(p, (ghost && !(alarm && LitByMe(me, p))) || brk || other);
                Bracken(p, brk);
                // Stimme: stumm, außer man hört ihn über das eigene Funkgerät
                var src = p.currentVoiceChatAudioSource;
                if (src != null)
                {
                    bool mute = other || (ghost && !(p.speakingToWalkieTalkie && MyWalkieOn(me)));
                    if (mute) { src.mute = true; muted.Add(src); }
                    else if (muted.Remove(src)) src.mute = false;
                }
                if (ghost && !other) Footsteps(p, id); else lastStep.Remove(id);
            }
        }

        private static void Footsteps(PlayerControllerB p, int id)
        {
            var pos = p.transform.position;
            if (!lastStep.TryGetValue(id, out var last)) { lastStep[id] = pos; return; }
            if ((pos - last).sqrMagnitude < 0.55f * 0.55f) return;
            lastStep[id] = pos;
            if (p.thisController != null && !p.thisController.isGrounded && !Physics.Raycast(pos + Vector3.up * 0.3f, Vector3.down, 0.8f, StartOfRound.Instance.collidersAndRoomMaskAndDefault)) return;
            if (stepMat == null)
            {
                var sh = Shader.Find("HDRP/Unlit");
                if (sh == null) return;
                stepMat = new Material(sh) { name = "LFGeistSpur" };
                stepMat.SetColor("_UnlitColor", new Color(0.18f, 0.32f, 0.75f));
            }
            bool side = stepSide.TryGetValue(id, out var s) && s;
            stepSide[id] = !side;
            var fwd = Vector3.ProjectOnPlane(p.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, fwd);
            var at = pos + right * (side ? 0.11f : -0.11f);
            if (Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, out var hit, 1.2f, StartOfRound.Instance.collidersAndRoomMaskAndDefault)) at = hit.point;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(q.GetComponent<Collider>());
            q.name = "LFGeistSpur";
            q.transform.position = at + Vector3.up * 0.015f;
            q.transform.rotation = Quaternion.LookRotation(Vector3.down, fwd);
            q.transform.localScale = new Vector3(0.11f, 0.26f, 1f);
            q.GetComponent<MeshRenderer>().sharedMaterial = stepMat;
            Object.Destroy(q, 2f);
        }

        // ================= Blumen-Herz =================
        private static readonly Dictionary<int, byte> states = new Dictionary<int, byte>();
        private static float sprintSince = -1f;
        private static byte myState;
        private static bool heartFast;
        private static float savedMove;
        private static readonly Dictionary<int, float> killedAt = new Dictionary<int, float>();

        private static Stage3Item HeldHeart(PlayerControllerB p)
        {
            var o = p != null ? p.currentlyHeldObjectServer : null;
            if (o == null || o.isPocketed || Fx(o) != Effect.FlowerHeart) return null;
            var s = o.GetComponent<Stage3Item>();
            return s != null && !s.Bloomed ? s : null;
        }

        /// <summary>0 = nichts, 1 = rennt mit dem Herz, 2 = ist ein Bracken.</summary>
        internal static int HeartState(PlayerControllerB p)
        {
            if (p == null) return 0;
            if (p == Me) return myState;
            if (HeldHeart(p) == null || p.isPlayerDead) return 0;
            return states.TryGetValue((int)p.playerClientId, out var s) ? s : 0;
        }

        private static void SpeedBefore(PlayerControllerB __instance)
        {
            heartFast = false;
            if (Stamina.Installed) return;   // 1.5.x: läuft über Stamina.SpeedFactors (eine Sicherung)
            if (__instance != Me || __instance.isPlayerDead || !__instance.isSprinting || HeldHeart(__instance) == null) return;
            savedMove = __instance.movementSpeed;
            if (savedMove <= 0.01f || float.IsNaN(savedMove) || float.IsInfinity(savedMove)) return;
            heartFast = true;
            __instance.movementSpeed = savedMove * 2f;
        }

        /// <summary>Faktor für Stamina.SpeedFactors: mit dem Herz sprinten = Laufen x2.</summary>
        internal static Vector2 HeartFactor(PlayerControllerB p)
            => p == Me && !p.isPlayerDead && p.isSprinting && HeldHeart(p) != null ? new Vector2(2f, 1f) : Vector2.one;

        private static void SpeedAfter(PlayerControllerB __instance)
        {
            if (!heartFast || __instance != Me) return;
            heartFast = false;
            __instance.movementSpeed = savedMove;
        }

        private static void LocalHeart(PlayerControllerB me)
        {
            byte st = 0;
            if (!me.isPlayerDead && HeldHeart(me) != null && me.isSprinting)
            {
                if (sprintSince < 0f) sprintSince = Time.time;
                st = (byte)(Time.time - sprintSince >= 1f ? 2 : 1);
            }
            else sprintSince = -1f;
            if (st != myState)
            {
                myState = st;
                if (st == 2 || st == 0) LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Blumen-Herz " + (st == 2 ? "– du bist ein Bracken." : "– wieder Mensch."));
                int idx = (int)me.playerClientId;
                if (IsServer) Messages.SendToClients(MsgBrk, 8, w => { w.WriteValueSafe(idx); w.WriteValueSafe(st); });
                else Messages.SendToHost(MsgBrk, 8, w => { w.WriteValueSafe(idx); w.WriteValueSafe(st); });
            }
            if (myState != 2) return;
            // Mitspieler, die zu nah kommen, sterben (1,5 m)
            foreach (var p in All)
            {
                if (p == null || p == me || !p.isPlayerControlled || p.isPlayerDead) continue;
                if ((p.transform.position - me.transform.position).sqrMagnitude > 1.5f * 1.5f) continue;
                int idx = (int)p.playerClientId;
                if (killedAt.TryGetValue(idx, out var t) && Time.time - t < 3f) continue;
                killedAt[idx] = Time.time;
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Bracken erwischt {p.playerUsername}.");
                if (IsServer) HostKill(idx);
                else Messages.SendToHost(MsgKill, 8, w => w.WriteValueSafe(idx));
            }
        }

        private static void HostKill(int idx)
        {
            var all = All;
            if (idx < 0 || idx >= all.Length || all[idx] == null) return;
            var p = all[idx];
            if (p == Me) KillMe();
            else Messages.SendToClient(p.actualClientId, MsgKill, 8, w => w.WriteValueSafe(idx));
        }

        private static void KillMe()
        {
            var me = Me;
            if (me == null || me.isPlayerDead || !me.isPlayerControlled) return;
            try { me.KillPlayer(Vector3.zero, true, CauseOfDeath.Strangulation, 0); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Bracken-Treffer: " + e.Message); }
        }

        // Bracken-Aussehen für die anderen: Kopie des Vanilla-Bracken-Modells ohne KI
        private static GameObject brackenTpl;
        private static bool brackenSearched;
        private static readonly Dictionary<int, (GameObject go, Animator anim, Vector3 last)> brackens = new Dictionary<int, (GameObject, Animator, Vector3)>();

        private static void Bracken(PlayerControllerB p, bool on)
        {
            int id = (int)p.playerClientId;
            bool has = brackens.TryGetValue(id, out var b);
            if (!on) { if (has) { if (b.go != null) Object.Destroy(b.go); brackens.Remove(id); } return; }
            if (!has || b.go == null)
            {
                var go = MakeBracken();
                if (go == null) return;
                b = (go, go.GetComponentInChildren<Animator>(), p.transform.position);
                brackens[id] = b;
            }
            b.go.transform.position = p.transform.position;
            b.go.transform.rotation = Quaternion.Euler(0f, p.transform.eulerAngles.y, 0f);
            if (b.anim != null)
            {
                float speed = (p.transform.position - b.last).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
                foreach (var prm in b.anim.parameters)
                {
                    if (prm.type == AnimatorControllerParameterType.Float && prm.name.IndexOf("speed", StringComparison.OrdinalIgnoreCase) >= 0) b.anim.SetFloat(prm.nameHash, Mathf.Clamp(speed / 4f, 0.5f, 3f));
                    if (prm.type == AnimatorControllerParameterType.Bool && (prm.name.IndexOf("walk", StringComparison.OrdinalIgnoreCase) >= 0 || prm.name.IndexOf("mov", StringComparison.OrdinalIgnoreCase) >= 0)) b.anim.SetBool(prm.nameHash, speed > 0.3f);
                }
            }
            brackens[id] = (b.go, b.anim, p.transform.position);
        }

        private static GameObject MakeBracken()
        {
            if (!brackenSearched)
            {
                brackenSearched = true;
                var et = Resources.FindObjectsOfTypeAll<EnemyType>().FirstOrDefault(e => e != null && e.enemyPrefab != null && e.enemyPrefab.GetComponent<FlowermanAI>() != null);
                brackenTpl = et != null ? et.enemyPrefab : null;
                LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Bracken-Vorlage " + (brackenTpl != null ? brackenTpl.name : "nicht gefunden") + ".");
            }
            if (brackenTpl == null) return null;
            GameObject c;
            bool was = brackenTpl.activeSelf;
            try { brackenTpl.SetActive(false); c = Object.Instantiate(brackenTpl); }
            finally { brackenTpl.SetActive(was); }
            c.name = "LFBrackenSpieler";
            try
            {
                foreach (var m in c.GetComponentsInChildren<MonoBehaviour>(true)) if (!(m is NetworkObject)) Object.DestroyImmediate(m);
                foreach (var a in c.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) Object.DestroyImmediate(a);
                foreach (var col in c.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
                foreach (var rb in c.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
                foreach (var au in c.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(au);
                foreach (var no in c.GetComponentsInChildren<NetworkObject>(true)) Object.DestroyImmediate(no);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Bracken-Modell: " + e.Message); }
            c.SetActive(true);
            var anim = c.GetComponentInChildren<Animator>();
            if (anim != null && !loggedParams) { loggedParams = true; LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Bracken-Animator " + string.Join(", ", anim.parameters.Select(x => x.name + ":" + x.type))); }
            return c;
        }
        private static bool loggedParams;

        // ================= Tonbandgerät: Mithören =================
        private static void TapeTick(PlayerControllerB me)
        {
            while (Done.TryDequeue(out var d)) { if (d.tape != null) { d.tape.AddSnip(d.data, d.rate); LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Tonband hat {d.tape.Snips.Count} Schnipsel."); } }
            List<Stage3Item> tapes = null;
            foreach (var g in Object.FindObjectsOfType<Stage3Item>())
                if (g.Fx == Effect.Tape && g.Held) (tapes ?? (tapes = new List<Stage3Item>())).Add(g);
            foreach (var p in All)
            {
                if (p == null || p == me) continue;
                var src = p.currentVoiceChatAudioSource;
                if (src == null) continue;
                var tap = src.GetComponent<VoiceTap>();
                Stage3Item target = null;
                if (tapes != null && p.isPlayerControlled && !p.isPlayerDead)
                    foreach (var t in tapes)
                        if ((t.transform.position - p.transform.position).sqrMagnitude < 5f * 5f) { target = t; break; }
                if (target != null && tap == null) tap = src.gameObject.AddComponent<VoiceTap>();
                if (tap != null) tap.Target = target;
            }
        }

        // ================= Takt =================
        private static float tapeAt;
        private static void Tick()
        {
            var me = Me;
            if (me == null || StartOfRound.Instance == null) return;
            try { LocalGhost(me, Ghost(me)); } catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Geist: " + e.Message); }
            try { LocalHeart(me); } catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Herz: " + e.Message); }
            try { Others(me); } catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Stufe 3 andere: " + e.Message); }
            if (Time.time > tapeAt) { tapeAt = Time.time + 0.25f; try { TapeTick(me); } catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Tonband: " + e.Message); } }
        }

        private static void Reset()
        {
            states.Clear(); FreshIds.Clear(); killedAt.Clear(); lastStep.Clear(); hidden.Clear(); muted.Clear(); voiceVol.Clear(); doorCols.Clear();
            foreach (var b in brackens.Values) if (b.go != null) Object.Destroy(b.go);
            brackens.Clear();
            myState = 0; sprintSince = -1f;
            if (ghostOn) { ghostOn = false; SetGray(false); }
            while (Done.TryDequeue(out _)) { }
        }

        // ================= Klänge =================
        internal static float[] Distort(float[] s)
        {
            // altes Band: leicht übersteuert, grob aufgelöst, etwas Rauschen
            var o = new float[s.Length];
            var rnd = new System.Random(s.Length);
            float peak = 0.001f;
            for (int i = 0; i < s.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(s[i]));
            float gain = Mathf.Min(6f, 0.7f / peak);
            for (int i = 0; i < s.Length; i++)
            {
                float x = (float)Math.Tanh(s[i] * gain * 2.2f) * 0.75f;
                x = Mathf.Round(x * 40f) / 40f;
                o[i] = x + ((float)rnd.NextDouble() - 0.5f) * 0.02f;
            }
            return o;
        }

        private static AudioClip MakeBeat()
        {
            // Herzschlag "lub-dub": zwei tiefe, kurz abklingende Schläge
            int rate = 22050;
            var data = new float[(int)(rate * 0.45f)];
            void Thump(float at, float f, float amp)
            {
                int st = (int)(at * rate);
                for (int i = st; i < data.Length; i++)
                {
                    float t = (i - st) / (float)rate;
                    data[i] += amp * Mathf.Exp(-t * 22f) * Mathf.Sin(2f * Mathf.PI * f * t * (1f - t * 0.8f));
                }
            }
            Thump(0f, 58f, 0.9f);
            Thump(0.16f, 50f, 0.65f);
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            var clip = AudioClip.Create("LFHerzschlag", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            Object.DontDestroyOnLoad(clip);
            return clip;
        }
    }
}

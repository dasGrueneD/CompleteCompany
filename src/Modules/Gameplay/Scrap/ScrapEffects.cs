// Eigener Schrott: Effekte (1.3.0).
// Linksklick läuft über die Vanilla-Benutzung (ItemActivate, syncUseFunction): Der Besitzer und alle anderen PCs
// führen den Effekt gleich aus. Nur was der Host entscheiden muss (Vase zerbricht, Gutschein), geht über eigene Nachrichten.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    /// <summary>Hängt an jedem eigenen Schrott-Prefab: Zustand pro Item und laufende Anzeigen (Kompass, Klappern, Jarvis).</summary>
    internal class ScrapItem : MonoBehaviour
    {
        public string Id;
        public float NeedleAngle;
        internal int Used;            // verbrauchte Ladungen
        internal bool Broken, Busy, Said, Named;
        private GrabbableObject g;
        private Transform needle;
        private Light glow;
        private bool glowSearched, wasHeld, holderInShip;
        private PlayerControllerB lastHolder;
        private Vector3 lastPos;
        private float rattleAt, needleYaw;

        private Transform model;
        private float holdScale = 1f;

        internal void SetHoldScale(float s)
        {
            if (Mathf.Approximately(s, holdScale)) return;
            holdScale = s;
            if (model == null) model = transform.Find("Modell");
            if (model != null) model.localScale = Broken ? new Vector3(1.15f * s, 0.25f * s, 1.15f * s) : Vector3.one * s;
        }

        private void Start()
        {
            g = GetComponent<GrabbableObject>();
            needle = transform.Find("Modell/Nadel");
            lastPos = transform.position;
        }

        private void Update()
        {
            if (g == null) return;
            var local = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (!Said && g.isHeld && g.playerHeldBy != null && g.playerHeldBy == local) { Said = true; ScrapEffects.JarvisFind(this); }
            if (!glowSearched) { glowSearched = true; glow = GetComponentInChildren<Light>(true); }
            if (glow != null && g.mainObjectRenderer != null) glow.enabled = g.mainObjectRenderer.enabled;
            if (g.isHeld && g.playerHeldBy != null) { lastHolder = g.playerHeldBy; holderInShip = g.playerHeldBy.isInHangarShipRoom; wasHeld = true; }
            else if (wasHeld && !g.isHeld)
            {
                wasHeld = false;
                SetHoldScale(1f);
                if (Id == "vase") ScrapEffects.VaseLeftHand(g, lastHolder, holderInShip);
            }
            switch (Id)
            {
                case "konservendose": Rattle(); break;
                case "pokal": if (!Named) Name(); break;
                case "kompass": Compass(); break;
            }
        }

        private void Rattle()
        {
            var p = transform.position;
            float speed = (p - lastPos).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
            lastPos = p;
            if (!g.isHeld || speed < 1.5f || Time.time < rattleAt) return;
            rattleAt = Time.time + UnityEngine.Random.Range(0.35f, 0.6f);
            var src = GetComponent<AudioSource>();
            var clip = g.itemProperties.dropSFX != null ? g.itemProperties.dropSFX : g.itemProperties.grabSFX;
            if (src == null || clip == null) return;
            src.pitch = UnityEngine.Random.Range(1.5f, 1.9f);
            src.PlayOneShot(clip, 0.12f);
            src.pitch = 1f;
        }

        private void Name()
        {
            var sor = StartOfRound.Instance;
            var no = GetComponent<NetworkObject>();
            if (sor == null || no == null || !no.IsSpawned) return;
            var names = sor.allPlayerScripts.Where(p => p != null && (p.isPlayerControlled || p.isPlayerDead) && !string.IsNullOrEmpty(p.playerUsername))
                .Select(p => p.playerUsername).OrderBy(n => n, StringComparer.Ordinal).ToList();
            if (names.Count == 0) return;
            Named = true;
            var scan = GetComponentInChildren<ScanNodeProperties>();
            if (scan != null) scan.headerText = L.T("Mitarbeiter des Monats: ", "Employee of the month: ") + names[(int)(no.NetworkObjectId % (ulong)names.Count)];
        }

        private void Compass()
        {
            if (needle == null) return;
            bool inside = g.isHeld && g.playerHeldBy != null ? g.playerHeldBy.isInsideFactory : g.isInFactory;
            Vector3? target = null;
            if (inside)
            {
                var e = ScrapEffects.MainEntranceInside();
                if (e != null) target = e.position;
            }
            else if (StartOfRound.Instance != null && StartOfRound.Instance.elevatorTransform != null) target = StartOfRound.Instance.elevatorTransform.position;
            float want;
            var up = needle.parent.up;
            if (target.HasValue)
            {
                var dir = Vector3.ProjectOnPlane(target.Value - needle.position, up);
                var fwd = Vector3.ProjectOnPlane(needle.parent.forward, up);
                want = dir.sqrMagnitude < 0.01f ? needleYaw + 200f * Time.deltaTime : Vector3.SignedAngle(fwd, dir, up);
            }
            else want = needleYaw + 90f * Time.deltaTime;
            want += Mathf.Sin(Time.time * 7f) * 3f; // leichtes Zittern
            needleYaw = Mathf.LerpAngle(needleYaw, want, Mathf.Clamp01(Time.deltaTime * 4f));
            needle.localRotation = Quaternion.Euler(0f, needleYaw - NeedleAngle, 0f);
        }
    }

    internal static class ScrapEffects
    {
        private const string MsgVase = "scrap.vase", MsgVoucher = "scrap.voucher", MsgVoucherUsed = "scrap.voucher.used";
        internal static bool VoucherActive;
        private static float jarvisAt;
        private static readonly HashSet<string> saidThisRound = new HashSet<string>();
        private static Transform mainEntrance;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(GrabbableObject), nameof(GrabbableObject.ItemActivate)), postfix: new HarmonyMethod(typeof(ScrapEffects), nameof(Activate)));
            h.Patch(AccessTools.Method(typeof(Terminal), "LoadNewNodeIfAffordable"),
                prefix: new HarmonyMethod(typeof(ScrapEffects), nameof(BuyPrefix)),
                postfix: new HarmonyMethod(typeof(ScrapEffects), nameof(BuyPostfix)),
                transpiler: new HarmonyMethod(typeof(ScrapEffects), nameof(BuyTranspiler)));
            h.Patch(AccessTools.Method(typeof(GrabbableObject), "LateUpdate"), postfix: new HarmonyMethod(typeof(ScrapEffects), nameof(HoldPose)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "LateUpdate"), postfix: new HarmonyMethod(typeof(TvHands), nameof(TvHands.AfterPlayer)) { priority = Priority.Last });
            h.Patch(AccessTools.Method(typeof(StartOfRound), "ShipLeave"), postfix: new HarmonyMethod(typeof(ScrapEffects), nameof(RoundEnd)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "ConnectClientToPlayerObject"), postfix: new HarmonyMethod(typeof(ScrapEffects), nameof(GlassMotionCamera)));
            h.Patch(AccessTools.Method(typeof(MenuManager), "Start"), postfix: new HarmonyMethod(typeof(ScrapEffects), nameof(GrabMenuShatter)));

            Messages.On(MsgVase, r => { r.ReadValueSafe(out ulong id); Break(id); });
            Messages.On(MsgVoucher, r => { r.ReadValueSafe(out bool on); SetVoucher(on); });
            Messages.OnHost(MsgVase, (sender, r) => { r.ReadValueSafe(out ulong id); HostBreak(id); });
            Messages.OnHost(MsgVoucher, (sender, r) => HostVoucher(true));
            Messages.OnHost(MsgVoucherUsed, (sender, r) => HostVoucher(false));
            Messages.OnReset += Reset;
        }

        internal static void Reset() { VoucherActive = false; saidThisRound.Clear(); mainEntrance = null; }
        private static void RoundEnd() { saidThisRound.Clear(); mainEntrance = null; }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        // 1.4.2 (Darius): keine Hinweise am Rand – wie bei Vanilla-Items soll man alles selbst herausfinden
        private static readonly bool ShowTips = false;
        private static void Tip(string de, string en, bool warn = false)
        {
            if (!ShowTips) return;
            try { HUDManager.Instance?.DisplayTip(L.T("Schrott", "Scrap"), L.T(de, en), warn); } catch { }
        }

        // ---------- Jarvis beim Fund ----------
        internal static void JarvisFind(ScrapItem s)
        {
            var d = ScrapDefs.All.FirstOrDefault(x => x.Id == s.Id);
            if (d == null || string.IsNullOrEmpty(d.JarvisDe)) return;
            if (d.Effect == Effect.YellowPyramid || d.Effect == Effect.GreenPyramid) return;   // 1.6.1: erst nach dem Wechsel (JarvisLate)
            if (Time.time < jarvisAt || !saidThisRound.Add(d.Id)) return;
            jarvisAt = Time.time + 30f;
            try
            {
                if (!Jarvis.Jarvis.Unlocked) return;
                var j = Jarvis.JarvisBehaviour.Instance;
                if (j != null && Jarvis.Jarvis.Ear != null) j.SayText(L.J(d.JarvisDe, d.JarvisEn));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Eigener Schrott: Jarvis: " + e.Message); }
        }

        internal static void JarvisShadow() => JarvisLate(Effect.YellowPyramid);
        internal static void JarvisLate(Effect fx)
        {
            var d = ScrapDefs.All.FirstOrDefault(x => x.Effect == fx);
            if (d == null || !saidThisRound.Add(d.Id)) return;
            try
            {
                if (!Jarvis.Jarvis.Unlocked) return;
                var j = Jarvis.JarvisBehaviour.Instance;
                if (j != null && Jarvis.Jarvis.Ear != null) j.SayText(L.J(d.JarvisDe, d.JarvisEn));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Schattenwelt: Jarvis: " + e.Message); }
        }

        // ---------- Linksklick ----------
        private static void Activate(GrabbableObject __instance, bool used, bool buttonDown)
        {
            if (!buttonDown) return;
            var d = OwnScrap.Def(__instance);
            if (d == null) return;
            var s = __instance.GetComponent<ScrapItem>();
            if (s == null) return;
            var holder = __instance.playerHeldBy;
            bool mine = holder != null && holder == Me;
            try
            {
                switch (d.Effect)
                {
                    case Effect.Coffee: Coffee(__instance, s, holder, mine, d); break;
                    case Effect.Glowsticks: Glowstick(__instance, s, holder, mine); break;
                    case Effect.Plasters: Plaster(__instance, s, holder, mine); break;
                    case Effect.CarBattery: CarBattery(__instance, s, holder, mine); break;
                    case Effect.Voucher: if (mine) Redeem(holder); break;
                    case Effect.MusicBox: case Effect.Extinguisher: case Effect.Mirror: Stage2.Activate(__instance, d, holder, mine); break;
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: " + d.Id + ": " + e.Message); }
        }

        private static void SetHeader(GrabbableObject g, string text)
        {
            var scan = g.GetComponentInChildren<ScanNodeProperties>();
            if (scan != null) scan.headerText = text;
        }

        private static void Coffee(GrabbableObject g, ScrapItem s, PlayerControllerB holder, bool mine, ScrapDef d)
        {
            if (s.Used > 0) { if (mine) Tip("Der Becher ist leer.", "The mug is empty."); return; }
            s.Used = 1;
            g.SetScrapValue(g.scrapValue / 2);
            SetHeader(g, L.T("Leerer Kaffeebecher", "Empty coffee mug"));
            if (mine) holder.StartCoroutine(FullStamina(holder, HostSync.Get("scrap.coffee")));
        }

        private static IEnumerator FullStamina(PlayerControllerB p, float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end && p != null && !p.isPlayerDead) { p.sprintMeter = 1f; p.isExhausted = false; yield return null; }
        }

        private static void Plaster(GrabbableObject g, ScrapItem s, PlayerControllerB holder, bool mine)
        {
            if (s.Busy) return;
            if (s.Used >= 2) { if (mine) Tip("Die Dose ist leer.", "The tin is empty."); return; }
            if (mine && holder.health >= Skills.ThickSkin.Max(holder)) { Tip("Du bist nicht verletzt.", "You are not hurt."); return; }
            s.Used++;
            s.Busy = true;
            if (s.Used >= 2) SetHeader(g, L.T("Leere Pflaster-Dose", "Empty plaster tin"));
            g.StartCoroutine(PlasterRun(s, holder, mine));
        }

        private static IEnumerator PlasterRun(ScrapItem s, PlayerControllerB p, bool mine)
        {
            if (mine && p != null) { p.isMovementHindered++; if (p.hinderedMultiplier < 2f) p.hinderedMultiplier = 2f; }
            yield return new WaitForSeconds(3f);
            s.Busy = false;
            if (!mine || p == null) yield break;
            p.isMovementHindered = Mathf.Max(0, p.isMovementHindered - 1);
            if (p.isMovementHindered == 0) p.hinderedMultiplier = 1f;
            if (p.isPlayerDead) yield break;
            p.health = Mathf.Min(Skills.ThickSkin.Max(p), p.health + Mathf.RoundToInt(HostSync.Get("scrap.heal")));
            HUDManager.Instance.UpdateHealthUI(p.health, false);
            if (p.health >= 20 && p.criticallyInjured) p.MakeCriticallyInjured(false);
        }

        private static void CarBattery(GrabbableObject g, ScrapItem s, PlayerControllerB holder, bool mine)
        {
            if (s.Used > 0) { if (mine) Tip("Die Batterie ist leer.", "The battery is empty."); return; }
            if (holder == null || !holder.isInHangarShipRoom) { if (mine) Tip("Das geht nur im Schiff.", "This only works inside the ship."); return; }
            s.Used = 1;
            int n = 0;
            foreach (var o in Object.FindObjectsOfType<GrabbableObject>())
            {
                if (o == null || o == g || o.insertedBattery == null || !o.itemProperties.requiresBattery) continue;
                if (!o.isInShipRoom && !(o.isHeld && o.playerHeldBy != null && o.playerHeldBy.isInHangarShipRoom)) continue;
                o.insertedBattery.charge = 1f;
                o.insertedBattery.empty = false;
                n++;
            }
            g.SetScrapValue(g.scrapValue / 2);
            SetHeader(g, L.T("Leere Autobatterie", "Empty car battery"));
            if (mine) Tip(n == 1 ? "1 Gerät im Schiff aufgeladen." : $"{n} Geräte im Schiff aufgeladen.", n == 1 ? "Charged 1 device in the ship." : $"Charged {n} devices in the ship.");
        }

        // ---------- Knicklichter ----------
        private static void Glowstick(GrabbableObject g, ScrapItem s, PlayerControllerB holder, bool mine)
        {
            if (s.Used >= 3) { if (mine) Tip("Keine Knicklichter mehr.", "No glow sticks left."); return; }
            s.Used++;
            if (s.Used >= 3) SetHeader(g, L.T("Leeres Knicklicht-Band", "Empty glow stick band"));
            if (holder == null) return;
            var cam = holder.gameplayCamera != null ? holder.gameplayCamera.transform : holder.transform;
            var go = new GameObject("LFKnicklicht");
            go.transform.position = cam.position + cam.forward * 0.6f - Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.LookRotation(cam.forward) * Quaternion.Euler(0f, 90f, 0f);
            var model = OwnScrap.StickModel;
            if (model != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = model.Main;
                go.AddComponent<MeshRenderer>().sharedMaterials = ScrapModel.Materials(OwnScrap.Template, model.MainStyles);
            }
            var col = go.AddComponent<CapsuleCollider>();
            col.direction = 0; col.radius = 0.012f; col.height = 0.18f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.05f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.velocity = cam.forward * 9f + Vector3.up * 1.5f;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
            foreach (var c in holder.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, c);
            var lgo = new GameObject("Licht");
            lgo.transform.SetParent(go.transform, false);
            AddLight(lgo, new Color(0.3f, 1f, 0.4f), 120f, 5f);
            go.AddComponent<GlowStick>();
        }

        /// <summary>Nach der Vanilla-Haltung: eigene Items stehen aufrecht vor dem Spieler, Vorderseite zu ihm.
        /// Vanilla dreht nach der Handhaltung (schräg); unsere OBJ-Modelle sind aufrecht gebaut.</summary>
        internal static void HoldPose(GrabbableObject __instance)
        {
            var g = __instance;
            if (g.parentObject == null || g.playerHeldBy == null || !g.isHeld) return;
            var si = g.GetComponent<ScrapItem>();
            if (si == null) return;
            var d = OwnScrap.Def(g);
            if (d == null) return;
            var p = HoldEditor.PoseOf(d);
            if (d.Id.StartsWith("pyramide"))
            {
                // 1.4.2 (Darius): Pyramide schwebt neben dem Spieler und dreht sich langsam, ohne Hand
                var c = g.playerHeldBy.gameplayCamera != null ? g.playerHeldBy.gameplayCamera.transform : g.playerHeldBy.transform;
                // 1.4.3: im Blickrahmen der Kamera, damit sie beim Hoch-/Runterschauen im Bild bleibt
                float bob = Mathf.Sin(Time.time * 1.6f) * 0.03f;
                g.transform.position = c.position + c.forward * (0.6f + p.Fwd) + c.right * (0.38f + p.Side) + c.up * (-0.22f - p.Down + bob);
                g.transform.rotation = Quaternion.Euler(p.Tilt, Time.time * 35f + p.Yaw, p.Roll);
                si.SetHoldScale(g.isPocketed ? 1f : p.Scale);
                return;
            }
            if (d.Effect == Effect.Television)
            {
                TvHands.Place(g, si, p);   // Lage aus Kamera bzw. Schultern, nicht aus der Hand: die Hände greifen danach zu
                return;
            }
            if (MirrorView.IsLooking(g))
            {
                // Spiegel-Scherbe vors Gesicht halten (Blick hindurch)
                var c = g.playerHeldBy.gameplayCamera != null ? g.playerHeldBy.gameplayCamera.transform : g.playerHeldBy.transform;
                g.transform.rotation = Quaternion.LookRotation(-c.forward, c.up);
                g.transform.position = c.position + c.forward * 0.32f - c.up * 0.02f;
                si.SetHoldScale(p.Scale);
                return;
            }
            // Bezugsrahmen = Kamera des Trägers: das Item bewegt sich mit dem Blick wie Vanilla-Items,
            // sieht also geradeaus und beim Blick nach unten gleich aus.
            var cam = g.playerHeldBy.gameplayCamera != null ? g.playerHeldBy.gameplayCamera.transform : g.playerHeldBy.transform;
            var fwd = cam.forward; var up = cam.up; var right = cam.right;
            g.transform.rotation = Quaternion.LookRotation(-fwd, up)
                * Quaternion.AngleAxis(p.Tilt, Vector3.right) * Quaternion.AngleAxis(p.Roll, Vector3.forward) * Quaternion.AngleAxis(p.Yaw, Vector3.up);
            g.transform.position = g.parentObject.position - up * p.Down + fwd * p.Fwd + right * p.Side;
            si.SetHoldScale(g.isPocketed ? 1f : p.Scale);
        }

        internal static void AddLight(GameObject go, Color color, float lumen, float range)
        {
            var li = go.AddComponent<Light>();
            li.type = LightType.Point; li.color = color; li.range = range; li.shadows = LightShadows.None;
            var hd = go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            hd.SetIntensity(lumen, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
            hd.range = range;
            hd.EnableShadows(false);
            hd.affectsVolumetric = false;
        }

        private class GlowStick : MonoBehaviour
        {
            private float born;
            private UnityEngine.Rendering.HighDefinition.HDAdditionalLightData hd;
            private void Start() { born = Time.time; hd = GetComponentInChildren<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(); }
            private void Update()
            {
                float age = Time.time - born;
                if (hd != null && age > 50f) hd.SetIntensity(Mathf.Lerp(120f, 0f, (age - 50f) / 10f), UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
                if (age > 60f) Destroy(gameObject);
            }
        }

        // ---------- Vase ----------
        /// <summary>Vase hat die Hand verlassen (G, Q, Fäuste, Tod). Läuft beim letzten Träger. Im Schiff oder auf eine Fläche
        /// gestellt (Verkaufstheke, Möbel) bleibt sie heil.</summary>
        internal static void VaseLeftHand(GrabbableObject g, PlayerControllerB holder, bool holderInShip)
        {
            if (holder == null || holder != Me || holderInShip) return;
            if (holder.isCrouching && !holder.isPlayerDead) return;   // Darius 22.12.: geduckt (schleichen) vorsichtig abgelegt = bleibt heil
            var s = g.GetComponent<ScrapItem>();
            if (s == null || s.Broken) return;
            var parent = g.transform.parent;
            bool placed = parent != null
                && (RoundManager.Instance == null || parent != RoundManager.Instance.spawnedScrapContainer)
                && (StartOfRound.Instance == null || (parent != StartOfRound.Instance.elevatorTransform && parent != StartOfRound.Instance.propsContainer));
            if (placed || g.isInShipRoom || g.isInElevator) return;
            int dmg = Mathf.RoundToInt(HostSync.Get("scrap.vasedmg"));
            if (dmg > 0 && !holder.isPlayerDead) holder.DamagePlayer(dmg, true, true, CauseOfDeath.Unknown);
            RequestBreak(g);
        }

        /// <summary>Faustschlag (Fists.cs) auf eine liegende Vase: zerbricht ohne Schaden.</summary>
        internal static bool PunchVase(Transform t)
        {
            var g = t != null ? t.GetComponentInParent<GrabbableObject>() : null;
            var d = OwnScrap.Def(g);
            if (d == null || d.Effect != Effect.Vase || g.isHeld) return false;
            var s = g.GetComponent<ScrapItem>();
            if (s == null || s.Broken) return false;
            RequestBreak(g);
            return true;
        }

        private static void RequestBreak(GrabbableObject g)
        {
            var no = g.GetComponent<NetworkObject>();
            if (no == null) return;
            ulong id = no.NetworkObjectId;
            if (HostSync.IsHost) HostBreak(id);
            else { Break(id); Messages.SendToHost(MsgVase, 8, w => w.WriteValueSafe(id)); }
        }

        private static void HostBreak(ulong id)
        {
            Break(id);
            Messages.SendToClients(MsgVase, 8, w => w.WriteValueSafe(id));
        }

        private static void Break(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no)) return;
            var g = no.GetComponent<GrabbableObject>();
            var s = no.GetComponent<ScrapItem>();
            if (g == null || s == null || s.Broken) return;
            s.Broken = true;
            g.SetScrapValue(0);
            // Darius 22.12.: kaputt ist kaputt – Scherben lassen sich nicht mehr aufheben
            g.grabbable = false;
            g.grabbableToEnemies = false;
            // Test 1.5.3: sonst bleibt "Greifen : [E]" beim Hinsehen – Greif-Kollider aus (Scan-Knoten hat seinen eigenen)
            foreach (var c in g.GetComponents<Collider>()) if (c != null && !c.isTrigger) c.enabled = false;
            if (g.isHeld && g.playerHeldBy != null && g.playerHeldBy == Me) { try { Me.DiscardHeldObject(); } catch { } }
            SetHeader(g, L.T("Scherben", "Shards"));
            var m = g.transform.Find("Modell");
            if (m != null) { m.localScale = new Vector3(1.15f, 0.25f, 1.15f); m.localPosition = new Vector3(0f, -g.itemProperties.verticalOffset * 0.7f, 0f); }
            var src = g.GetComponent<AudioSource>();
            var clip = Shatter() ?? g.itemProperties.dropSFX;
            if (src != null && clip != null) src.PlayOneShot(clip, 1f);
        }

        /// <summary>1.3.16: Durchsichtiges schreibt nur Bewegungsvektoren, wenn die Kamera es erlaubt
        /// (FrameSettings TransparentsWriteMotionVector). Sonst verschmiert Bewegungsunschärfe/TAA das Glas.</summary>
        private static void GlassMotionCamera(PlayerControllerB __instance)
        {
            try
            {
                if (__instance == null || !__instance.IsOwner || __instance.gameplayCamera == null) return;
                var d = __instance.gameplayCamera.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                if (d == null) return;
                var f = UnityEngine.Rendering.HighDefinition.FrameSettingsField.TransparentsWriteMotionVector;
                bool was = d.customRenderingSettings && d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f]
                    ? d.renderingPathCustomFrameSettings.IsEnabled(f) : true;
                d.customRenderingSettings = true;
                d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                d.renderingPathCustomFrameSettings.SetEnabled(f, true);
                var ap = UnityEngine.Rendering.HighDefinition.FrameSettingsField.AfterPostprocess;
                LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Kamera AfterPostprocess " + (d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)ap] ? d.renderingPathCustomFrameSettings.IsEnabled(ap).ToString() : "Standard"));
                if (ScrapModel.GlassAfterPost)
                {
                    d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)ap] = true;
                    d.renderingPathCustomFrameSettings.SetEnabled(ap, true);
                }
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Spielerkamera Glas-Bewegungsvektoren an (vorher Override {(was ? "an/keiner" : "aus")}).");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Glas-Kamera: " + e.Message); }
        }

        private static AudioClip shatter;
        private static bool shatterSearched;
        /// <summary>1.3.15 (Darius): Klirren vom Löschen eines Spielstands im Hauptmenü. Wird im Menü gemerkt
        /// (Szene wird danach entladen, die Referenz hält den Clip).</summary>
        internal static void GrabMenuShatter()
        {
            try
            {
                var b = Resources.FindObjectsOfTypeAll<DeleteFileButton>().FirstOrDefault(x => x != null && x.deleteFileSFX != null);
                if (b == null || shatter == b.deleteFileSFX) return;
                shatter = b.deleteFileSFX; shatterSearched = true;
                shatter.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Vasen-Geräusch aus dem Menü " + shatter.name);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Menü-Klirren: " + e.Message); }
        }

        private static AudioClip Shatter()
        {
            if (shatterSearched && shatter != null) return shatter;
            shatterSearched = true;
            shatter = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => c != null && (c.name.IndexOf("Shatter", StringComparison.OrdinalIgnoreCase) >= 0 || c.name.IndexOf("GlassBreak", StringComparison.OrdinalIgnoreCase) >= 0 || c.name.IndexOf("BreakGlass", StringComparison.OrdinalIgnoreCase) >= 0));
            if (shatter != null) LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Vasen-Geräusch " + shatter.name);
            return shatter;
        }

        // ---------- Kompass ----------
        internal static Transform MainEntranceInside()
        {
            // 1.7.0: im zweiten Gebäude zu dessen Haupteingang
            if (Me != null && Green.GreenBuilding.In(Me.transform.position)) { var g = GreenExit(); if (g != null) return g; }
            if (mainEntrance != null) return mainEntrance;
            var e = Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(t => t.entranceId == 0 && !t.isEntranceToBuilding);
            mainEntrance = e != null ? (e.entrancePoint != null ? e.entrancePoint : e.transform) : null;
            return mainEntrance;
        }

        private static Transform greenExit;
        private static Transform GreenExit()
        {
            if (greenExit != null) return greenExit;
            var e = Green.GreenBuilding.MainInside();
            return greenExit = e != null ? (e.entrancePoint != null ? e.entrancePoint : e.transform) : null;
        }

        // ---------- Boxhandschuhe (wirken in Fists.cs) ----------
        internal static bool HasGloves() => HasGloves(Me);
        internal static bool HasGloves(PlayerControllerB p)
        {
            if (p == null || p.ItemSlots == null) return false;
            foreach (var o in p.ItemSlots) if (IsGloves(o)) return true;
            return IsGloves(p.ItemOnlySlot);
        }
        internal static bool IsGloves(GrabbableObject o) { var d = OwnScrap.Def(o); return d != null && d.Effect == Effect.Gloves; }
        internal static float GloveRange => HasGloves() ? 1.4f : 1f;
        internal static float GloveCooldown => HasGloves() ? 0.6f : 1f;
        internal static float GloveDamage => HasGloves() ? 2f : 1f;
        internal static float GlovePlayerDamage => HasGloves() ? 1.5f : 1f;

        // ---------- Gutschein ----------
        private static void Redeem(PlayerControllerB p)
        {
            if (VoucherActive) { Tip("Es ist schon ein Gutschein eingelöst.", "A voucher is already active."); return; }
            p.DespawnHeldObject();
            if (HostSync.IsHost) HostVoucher(true);
            else Messages.SendToHost(MsgVoucher, 4, w => w.WriteValueSafe(true));
        }

        private static void HostVoucher(bool on)
        {
            SetVoucher(on);
            Messages.SendToClients(MsgVoucher, 4, w => w.WriteValueSafe(on));
        }

        private static void SetVoucher(bool on)
        {
            if (VoucherActive == on) return;
            VoucherActive = on;
            int pct = Mathf.RoundToInt(HostSync.Get("scrap.voucher"));
            if (on) Tip($"Gutschein eingelöst: Der nächste Kauf am Terminal kostet {pct} % weniger.", $"Voucher redeemed: the next terminal purchase is {pct}% off.");
            else Tip("Gutschein verbraucht.", "Voucher used.");
        }

        private static TerminalNode buyNode;
        private static int creditsBefore;

        private static void BuyPrefix(Terminal __instance, TerminalNode node) { buyNode = node; creditsBefore = __instance.groupCredits; }

        private static void BuyPostfix(Terminal __instance, TerminalNode node)
        {
            bool discounted = VoucherActive && Eligible(node) && __instance.groupCredits < creditsBefore;
            buyNode = null;
            if (!discounted) return;
            if (HostSync.IsHost) HostVoucher(false);
            else { SetVoucher(false); Messages.SendToHost(MsgVoucherUsed, 4, w => w.WriteValueSafe(false)); }
        }

        private static bool Eligible(TerminalNode n) => n != null && (n.buyRerouteToMoon == -1 || n.buyRerouteToMoon == -2) && (n.buyItemIndex != -1 || n.buyVehicleIndex != -1 || n.shipUnlockableID != -1);

        private static void SetCost(Terminal t, int value)
        {
            if (VoucherActive && Eligible(buyNode))
                value = Mathf.Max(0, Mathf.RoundToInt(value * (100f - HostSync.Get("scrap.voucher")) / 100f));
            t.totalCostOfItems = value;
        }

        private static IEnumerable<CodeInstruction> BuyTranspiler(IEnumerable<CodeInstruction> code)
        {
            var field = AccessTools.Field(typeof(Terminal), nameof(Terminal.totalCostOfItems));
            var call = AccessTools.Method(typeof(ScrapEffects), nameof(SetCost));
            int n = 0;
            foreach (var ci in code)
            {
                if (ci.opcode == OpCodes.Stfld && Equals(ci.operand, field)) { n++; yield return new CodeInstruction(OpCodes.Call, call).MoveLabelsFrom(ci).MoveBlocksFrom(ci); }
                else yield return ci;
            }
            if (n == 0) LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Gutschein-Rabatt nicht eingebaut (Terminal geändert?).");
        }
    }
}

// Gameplay-Modul: Wiederbeleben am Bett (0.27, Idee von BunkbedRevive 2.0.0 von ViViKo; eigener Code, Vergleich 22.11.: 2 % gleiche Zeilen).
// Wer einen toten Mitspieler zum Etagenbett im Schiff trägt, kann ihn dort für Credits wiederbeleben
// (Standard: 30 % der aktuellen Quote). Auch per Jarvis: "Jarvis, belebe Sam wieder" (mit Preis-Rückfrage).
// Eigener Code für v81 (Original war kaputt: bodyID ist in v81 keine NetworkVariable mehr) und jetzt HOST-geprüft:
// Der Client fragt nur an, der Host prüft Leiche, Bett-Nähe, Credits und Limits, zieht die Credits ab und
// schickt die Wiederbelebung an alle. Die Wiederbelebung selbst folgt Vanilla StartOfRound.ReviveDeadPlayers
// (nur für den einen Spieler). Nicht übernommen: Leichen-Gewicht und "teleportierte Leichen sperren" (war aus).

using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.LateGame
{
    internal static class BedRevive
    {
        private const string Sec = "Wiederbeleben am Bett";
        private const float BedRange = 6f;
        internal static bool Active { get; private set; }
        internal static Transform Bed;

        // Host-Zähler (gelten für einen Tag)
        private static int revivesToday;
        private static readonly System.Collections.Generic.Dictionary<int, int> perPlayer = new System.Collections.Generic.Dictionary<int, int>();

        /// <summary>Antwort des Hosts an den Anfragenden (für Jarvis): Text bei Erfolg oder Ablehnung.</summary>
        internal static event System.Action<bool, string> OnResult;
        private static bool pendingJarvis;

        private static void Reg(string key, float def, float neutral, string desc)
        {
            var e = LethalFlowPlugin.Cfg.Bind(Sec, key, def, "[Host] " + desc);
            HostSync.Register("bett." + key, () => e.Value, neutral);
        }
        private static float V(string key) => HostSync.Get("bett." + key);

        internal static void Install()
        {
            Reg("Kosten Prozent der Quote", 30f, 30f, "Wiederbeleben kostet so viel Prozent der aktuellen Quote (0–100).");
            Reg("Feste Kosten", 0f, 0f, "Wenn größer als 0: fester Preis in Credits statt Prozent der Quote.");
            Reg("Limit pro Tag", 0f, 0f, "Höchstens so viele Wiederbelebungen pro Tag für die ganze Crew (0 = kein Limit).");
            Reg("Limit pro Spieler pro Tag", 0f, 0f, "Höchstens so oft pro Tag derselbe Spieler (0 = kein Limit).");

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Start"), postfix: new HarmonyMethod(typeof(BedRevive), nameof(OnShipStart)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "EndOfGame"), prefix: new HarmonyMethod(typeof(BedRevive), nameof(ResetDay)));

            Messages.OnHost("bett.req", (sender, r) => { r.ReadValueSafe(out int id); HostHandle(sender, id); });
            Messages.OnHost("bett.reqs", (sender, r) => { r.ReadValueSafe(out int id); HostHandle(sender, id, true); });   // 0.71 Leiche im Schiff (Jarvis-Sanitäter)
            Messages.On("bett.do", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out ulong carrier); r.ReadValueSafe(out int cost); DoRevive(id, carrier, cost); });
            Messages.On("bett.no", r => { r.ReadValueSafe(out string why); Fail(why); });
            Messages.OnReset += () => { revivesToday = 0; perPlayer.Clear(); pendingJarvis = false; };
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Wiederbeleben am Bett: aktiv.");
        }

        // ---------- Preis und Ort ----------
        internal static int Cost()
        {
            int fix = Mathf.RoundToInt(V("Feste Kosten"));
            if (fix > 0) return fix;
            float pct = Mathf.Clamp(V("Kosten Prozent der Quote"), 0f, 100f);
            int quota = TimeOfDay.Instance != null ? TimeOfDay.Instance.profitQuota : 0;
            return Mathf.Max(0, Mathf.FloorToInt(quota * pct / 100f));
        }

        internal static bool NearBed(PlayerControllerB p) =>
            p != null && Bed != null && Vector3.Distance(p.transform.position, Bed.position) <= BedRange;

        internal static RagdollGrabbableObject HeldBody(PlayerControllerB p) =>
            p != null && p.isHoldingObject ? p.currentlyHeldObjectServer as RagdollGrabbableObject : null;

        /// <summary>0.71 Jarvis-Sanitäter (CRW-8): Leichen, die frei im Schiff liegen (nicht getragen).</summary>
        internal static List<RagdollGrabbableObject> BodiesInShip()
        {
            var list = new List<RagdollGrabbableObject>();
            foreach (var b in Object.FindObjectsOfType<RagdollGrabbableObject>())
                if (b != null && !b.isHeld && (b.isInShipRoom || b.isInElevator) && BodyPlayer(b) != null && BodyPlayer(b).isPlayerDead) list.Add(b);
            return list;
        }

        internal static RagdollGrabbableObject BodyInShip(int id) => BodiesInShip().FirstOrDefault(b => BodyId(b) == id);

        internal static int BodyId(RagdollGrabbableObject b)
        {
            if (b == null) return -1;
            if (b.bodyID >= 0) return b.bodyID;
            var ps = b.ragdoll != null ? b.ragdoll.playerScript : null;
            return ps != null ? (int)ps.playerClientId : -1;
        }

        internal static PlayerControllerB BodyPlayer(RagdollGrabbableObject b)
        {
            int id = BodyId(b);
            var all = StartOfRound.Instance?.allPlayerScripts;
            return all != null && id >= 0 && id < all.Length ? all[id] : null;
        }

        internal static string Name(PlayerControllerB p)
        {
            if (p == null) return "Spieler";
            try { if (p != GameNetworkManager.Instance?.localPlayerController) { var n = Modules.Jarvis.Names.SpokenName(p); if (!string.IsNullOrEmpty(n)) return n; } }
            catch { }   // Jarvis aus: Steam-Name
            return p.playerUsername;
        }

        // ---------- Anfrage (Client oder Host) ----------
        internal static void Request(int bodyId, bool viaJarvis = false, bool inShip = false)
        {
            pendingJarvis = viaJarvis;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (nm.IsServer) HostHandle(NetworkManager.ServerClientId, bodyId, inShip);
            else if (inShip) Messages.SendToHost("bett.reqs", 8, w => w.WriteValueSafe(bodyId));
            else Messages.SendToHost("bett.req", 8, w => w.WriteValueSafe(bodyId));
        }

        private static void HostHandle(ulong sender, int id, bool inShip = false)
        {
            string why = Check(sender, id, inShip, out var carrier, out int cost);
            if (why != null)
            {
                if (sender == NetworkManager.ServerClientId) Fail(why);
                else Messages.SendToClient(sender, "bett.no", 8 + why.Length * 4, w => w.WriteValueSafe(why));
                return;
            }
            var t = Object.FindObjectOfType<Terminal>();
            if (cost > 0 && t != null)
            {
                t.groupCredits = Mathf.Max(0, t.groupCredits - cost);
                t.SyncGroupCreditsClientRpc(t.groupCredits, t.numberOfItemsInDropship);
            }
            revivesToday++;
            perPlayer[id] = (perPlayer.TryGetValue(id, out int n) ? n : 0) + 1;
            ulong carrierId = carrier.actualClientId;
            if (inShip)   // 0.71: Leiche lag im Schiff, der Host räumt sie weg
            {
                var b = BodyInShip(id);
                try { if (b != null && b.NetworkObject != null && b.NetworkObject.IsSpawned) b.NetworkObject.Despawn(true); }
                catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Wiederbeleben: Leiche im Schiff nicht entfernt: " + e.Message); }
            }
            Messages.SendToClients("bett.do", 32, w => { w.WriteValueSafe(id); w.WriteValueSafe(carrierId); w.WriteValueSafe(cost); });
            DoRevive(id, carrierId, cost);
        }

        private static string Check(ulong sender, int id, bool inShip, out PlayerControllerB carrier, out int cost)
        {
            cost = Cost();
            var sor = StartOfRound.Instance;
            carrier = sor?.allPlayerScripts.FirstOrDefault(p => p != null && p.isPlayerControlled && p.actualClientId == sender);
            if (sor == null || carrier == null) return L.T("Wiederbeleben gerade nicht möglich.", "Reviving is not possible right now.");
            if (sor.inShipPhase) return L.T("Im All geht das nicht.", "That doesn't work in space.");
            if (Skills.Skills.Active && !Skills.Skills.Has("CRW-6")) return L.T("Wiederbeleben ist noch nicht freigeschaltet (Team-Skill Lazarus).", "Reviving is not unlocked yet (team skill Lazarus).");   // 0.69
            if (inShip)
            {
                if (Skills.Skills.Active && !Skills.Skills.Has("CRW-8")) return L.T("Dafür fehlt der Team-Skill Jarvis-Sanitäter.", "That needs the team skill Jarvis Medic.");
                if (BodyInShip(id) == null) return L.T("Diese Leiche liegt nicht im Schiff.", "This body is not in the ship.");
            }
            else
            {
                var body = HeldBody(carrier);
                if (body == null || BodyId(body) != id) return L.T("Du musst den Körper in der Hand halten.", "You have to hold the body in your hand.");
                if (!NearBed(carrier)) return L.T("Bring den Körper zum Bett im Schiff.", "Bring the body to the bed in the ship.");
            }
            if (id < 0 || id >= sor.allPlayerScripts.Length || !sor.allPlayerScripts[id].isPlayerDead) return L.T("Diesen Körper kann ich nicht zurückholen.", "I can't bring this body back.");
            int max = Mathf.RoundToInt(V("Limit pro Tag")), maxP = Mathf.RoundToInt(V("Limit pro Spieler pro Tag"));
            if (max > 0 && revivesToday >= max) return L.T("Für heute sind keine Wiederbelebungen mehr übrig.", "No revives left for today.");
            if (maxP > 0 && perPlayer.TryGetValue(id, out int n) && n >= maxP) return L.T($"{Name(sor.allPlayerScripts[id])} wurde heute schon zu oft zurückgeholt.", $"{Name(sor.allPlayerScripts[id])} has been brought back too often today.");
            var t = Object.FindObjectOfType<Terminal>();
            if (t == null || t.groupCredits < cost) return L.T($"Das kostet {cost} Credits, ihr habt nur {(t != null ? t.groupCredits : 0)}.", $"That costs {cost} credits, you only have {(t != null ? t.groupCredits : 0)}.");
            return null;
        }

        private static void Fail(string why)
        {
            if (pendingJarvis) { pendingJarvis = false; OnResult?.Invoke(false, why); }
            else HUDManager.Instance?.DisplayTip(L.T("Wiederbeleben", "Revive"), why, true);
        }

        public static void ResetDay() { revivesToday = 0; perPlayer.Clear(); }

        // ---------- Wiederbelebung (auf allen Rechnern) ----------
        private static void DoRevive(int id, ulong carrierClientId, int cost)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || id < 0 || id >= sor.allPlayerScripts.Length) return;
            var p = sor.allPlayerScripts[id];
            var local = GameNetworkManager.Instance?.localPlayerController;
            try
            {
                // Träger: Leiche aus der Hand entfernen (Host löscht sie, damit verschwindet auch der Ragdoll)
                if (local != null && local.actualClientId == carrierClientId && HeldBody(local) != null) local.DespawnHeldObject();
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Wiederbeleben: Leiche nicht entfernt: " + e.Message); }
            try { RevivePlayer(sor, p, id); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Wiederbeleben: " + e); }

            string name = Name(p);
            bool mine = local != null && local.actualClientId == carrierClientId;
            if (mine && pendingJarvis) { pendingJarvis = false; OnResult?.Invoke(true, L.T($"{name} ist wieder da.", $"{name} is back.")); }
            else if (p == local) HUDManager.Instance?.DisplayTip(L.T("Wiederbelebt", "Revived"), L.T("Du bist zurück im Schiff.", "You are back in the ship."));
            else HUDManager.Instance?.DisplayTip(L.T("Wiederbelebt", "Revived"), name + L.T(" ist wieder da", " is back") + (mine && cost > 0 ? $" ({cost} Credits)" : "") + ".");
            LethalFlowPlugin.Log.LogInfo($"Wiederbeleben: Spieler {id} ({p?.playerUsername}) wiederbelebt, {cost} Credits.");
        }

        // Nach Vanilla ReviveDeadPlayers (v81), nur für einen Spieler.
        private static void RevivePlayer(StartOfRound sor, PlayerControllerB p, int i)
        {
            if (p == null || !p.isPlayerDead) return;
            var hud = HUDManager.Instance;
            p.ResetPlayerBloodObjects(true);
            p.isClimbingLadder = false;
            p.clampLooking = false;
            p.inVehicleAnimation = false;
            p.overridePoisonValue = false;
            p.disableMoveInput = false;
            p.ResetZAndXRotation();
            p.thisController.enabled = true;
            p.health = Skills.ThickSkin.Max(p);
            p.hasBeenCriticallyInjured = false;
            p.disableLookInput = false;
            p.disableInteract = false;
            if (p.nightVisionRadar != null) p.nightVisionRadar.enabled = false;

            p.isPlayerDead = false;
            p.enemyWaitingForBodyRagdoll = null;
            p.isPlayerControlled = true;
            p.isInElevator = true;
            p.isInHangarShipRoom = true;
            p.isInsideFactory = false;
            p.parentedToElevatorLastFrame = false;
            p.overrideGameOverSpectatePivot = null;
            sor.SetPlayerObjectExtrapolate(false);
            p.TeleportPlayer(sor.playerSpawnPositions[Mathf.Clamp(i, 0, sor.playerSpawnPositions.Length - 1)].position);
            p.setPositionOfDeadPlayer = false;
            p.DisablePlayerModel(sor.allPlayerObjects[i], true, true);
            p.helmetLight.enabled = false;
            p.Crouch(false);
            p.criticallyInjured = false;
            if (p.playerBodyAnimator != null) p.playerBodyAnimator.SetBool("Limp", false);
            p.bleedingHeavily = false;
            p.activatingItem = false;
            p.twoHanded = false;
            p.inShockingMinigame = false;
            p.inSpecialInteractAnimation = false;
            p.freeRotationInInteractAnimation = false;
            p.disableSyncInAnimation = false;
            p.inAnimationWithEnemy = null;
            p.holdingWalkieTalkie = false;
            p.speakingToWalkieTalkie = false;
            p.isSinking = false;
            p.isUnderwater = false;
            p.sinkingValue = 0f;
            p.statusEffectAudio.Stop();
            p.DisableJetpackControlsLocally();
            p.mapRadarDotAnimator.SetBool("dead", false);
            p.externalForceAutoFade = Vector3.zero;
            p.carryWeight = 1f;
            p.deadBody = null;

            if (p.IsOwner)
            {
                hud.SetCracksOnVisor(100f);
                hud.gasHelmetAnimator.SetBool("gasEmitting", false);
                p.hasBegunSpectating = false;
                hud.RemoveSpectateUI();
                hud.gameOverAnimator.SetTrigger("revive");
                p.hinderedMultiplier = 1f;
                p.isMovementHindered = 0;
                p.sourcesCausingSinking = 0;
                sor.SendChangedWeightEvent();
                p.reverbPreset = sor.shipReverb;

                hud.spitOnCameraAlpha = 1f;
                SoundManager.Instance.earsRingingTimer = 0f;
                SoundManager.Instance.alternateEarsRinging = false;
                hud.cadaverFilter = 0f;
                p.spectatedPlayerScript = null;
                hud.UpdateHealthUI(p.health, false);
                hud.audioListenerLowPass.enabled = false;
                sor.SetSpectateCameraToGameOverMode(false, p);
                TimeOfDay.Instance.DisableAllWeather(false);
                p.thisPlayerModel.enabled = true;
                hud.HideHUD(false);
            }
            else
            {
                p.thisPlayerModel.enabled = true;
                p.thisPlayerModelLOD1.enabled = true;
                p.thisPlayerModelLOD2.enabled = true;
            }

            p.voiceMuffledByEnemy = false;
            SoundManager.Instance.playerVoicePitchTargets[i] = 1f;
            SoundManager.Instance.SetPlayerPitch(1f, i);
            if (p.currentVoiceChatIngameSettings == null) sor.RefreshPlayerVoicePlaybackObjects();
            if (p.currentVoiceChatIngameSettings != null)
            {
                if (p.currentVoiceChatIngameSettings.voiceAudio == null) p.currentVoiceChatIngameSettings.InitializeComponents();
                var occ = p.currentVoiceChatIngameSettings.voiceAudio != null ? p.currentVoiceChatIngameSettings.voiceAudio.GetComponent<OccludeAudio>() : null;
                if (occ != null) occ.overridingLowPass = false;
            }

            sor.livingPlayers = Mathf.Min(sor.livingPlayers + 1, sor.connectedPlayersAmount + 1);
            sor.allPlayersDead = false;
            sor.UpdatePlayerVoiceEffects();
        }

        // ---------- Bett-Schalter ----------
        public static void OnShipStart(StartOfRound __instance)
        {
            try
            {
                int bunk = __instance.unlockablesList.unlockables.FindIndex(u => u.unlockableName != null && u.unlockableName.IndexOf("bunkbeds", System.StringComparison.OrdinalIgnoreCase) >= 0);
                var obj = Object.FindObjectsOfType<PlaceableShipObject>().FirstOrDefault(o => o.unlockableID == bunk);
                if (obj == null) { LethalFlowPlugin.Log.LogWarning("Wiederbeleben: Etagenbett nicht gefunden."); return; }
                if (obj.GetComponentInChildren<BedTrigger>() == null)
                {
                    var go = new GameObject("LethalFlow_Bett");
                    go.transform.SetParent(obj.transform, false);
                    go.AddComponent<BedTrigger>();
                }
                Bed = obj.transform;
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Wiederbeleben: Bett-Schalter fehlt: " + e); }
        }

        internal class BedTrigger : MonoBehaviour
        {
            private InteractTrigger it;
            private BoxCollider box;
            private float next;

            private void Awake()
            {
                gameObject.layer = LayerMask.NameToLayer("InteractableObject");
                gameObject.tag = "InteractTrigger";
                box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(2.5f, 3f, 1f);
                box.enabled = false;
                it = gameObject.AddComponent<InteractTrigger>();
                var lever = Object.FindObjectOfType<StartMatchLever>();
                Sprite icon = lever != null && lever.triggerScript != null ? lever.triggerScript.hoverIcon : null;
                it.hoverIcon = icon; it.disabledHoverIcon = icon;
                it.interactable = true; it.oneHandedItemAllowed = true; it.twoHandedItemAllowed = true;
                it.holdInteraction = false; it.interactCooldown = true; it.cooldownTime = 1f; it.timeToHold = 0.4f; it.timeToHoldSpeedMultiplier = 1f;
                it.onInteract = new InteractEvent(); it.onInteractEarly = new InteractEvent(); it.onCancelAnimation = new InteractEvent();
                it.onStopInteract = new InteractEvent(); it.holdingInteractEvent = new InteractEventFloat();
                it.hoverTip = ""; it.disabledHoverTip = "";
                it.onInteract.AddListener(_ => Use());
            }

            private void Update()
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 0.2f;
                var me = GameNetworkManager.Instance?.localPlayerController;
                var body = HeldBody(me);
                var who = BodyPlayer(body);
                bool on = body != null && who != null && who.isPlayerDead && StartOfRound.Instance != null && !StartOfRound.Instance.inShipPhase;
                box.enabled = on;   // ohne Leiche in der Hand stört der Schalter nichts im Schiff
                if (!on) return;
                int cost = Cost();
                it.hoverTip = $"{Name(who)} wiederbeleben ({(cost > 0 ? cost + " Credits" : "gratis")}) : [E]";
            }

            private void Use()
            {
                var body = HeldBody(GameNetworkManager.Instance?.localPlayerController);
                if (body != null) Request(BodyId(body));
            }
        }
    }
}

// Gameplay-Modul: Faustkampf (0.35, Idee von LethalHands von Slap It Now / ZetaArcade, eigener Code;
// Vergleich 22.11.: 1 % gleiche Zeilen, nur Vanilla-Aufrufe)
// - Taste (Standard F, 0.61) = Fäuste hoch / runter. Teile bleiben im Inventar: das gehaltene wird eingesteckt,
//   der gewählte Platz wird blass, Platzwechsel ist gesperrt, bis die Fäuste wieder unten sind (11.11.).
// - Linke Maustaste = linker Schlag, rechte = rechter Schlag (Scannen ist gesperrt, solange die Fäuste oben sind).
// - Schaden an Monstern: halber Schaufelschlag (Bruchteile werden pro Monster gesammelt), an Spielern 10.
// Unterschiede zum Original: kein LethalEmotesAPI (35 MB) und kein InputUtils; Netzwerk über LethalFlow-Messages,
// Einstellungen über HostSync (Host-Regel). Animation: die Vanilla-Wurfbewegung ("Throw") des Spielers,
// bei allen anderen über eine Nachricht ausgelöst. Sounds aus dem Spiel selbst (0.82): Schwung = Wurf-Zischen, Treffer = Schubsen.

using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class Fists
    {
        internal static bool Active;
        private static Menu.FlowKey key;
        private static ConfigEntry<float> range, cooldown, enemyDamage;
        private static ConfigEntry<int> playerDamage, clingers, drain, requirement;
        private static ConfigEntry<bool> haltRegen, allowItems;

        internal const int Marker = -22;              // Kennzahl für "Faustschlag" im Hit-Aufruf (wie im Original)
        private const int ShovelMask = 11012424;
        private static readonly string[] Tips = { "Linker Schlag : [Linksklick]", "Rechter Schlag : [Rechtsklick]" };
        private static readonly List<AudioClip> hits = new List<AudioClip>(), swings = new List<AudioClip>();
        private static readonly Dictionary<EnemyAI, float> partial = new Dictionary<EnemyAI, float>();

        private static InputAction toggle;
        internal static bool Up;
        private static bool punching, freezeRegen;
        private static float recordedStamina = 1f;
        private static Coroutine unfreeze;
        private static float heldSince = -1f;   // seit wann trotz Deckung etwas in der Hand ist

        // Host-Regeln
        // 0.69 Skill-Tree: Flinke Fäuste (KOE-12) = Pause/Reichweite, Harte Rechte (KOE-11) = Schaden an Monstern
        private static float Range => (Skills.Skills.Active ? Skills.Skills.Value("KOE-12", 1.2f, 1.35f, 1.5f, 1.65f) : HostSync.Get("fist.range")) * Scrap.ScrapEffects.GloveRange;   // 1.3.0 Boxhandschuhe
        private static float Cooldown => (Skills.Skills.Active ? Skills.Skills.Value("KOE-12", 1f, 0.8f, 0.6f, 0.5f) : HostSync.Get("fist.cd")) * Scrap.ScrapEffects.GloveCooldown;
        internal static float EnemyDamage => (Skills.Skills.Active ? Skills.Skills.Value("KOE-11", 0.5f, 0.75f, 1f, 1.25f) : HostSync.Get("fist.edmg")) * Scrap.ScrapEffects.GloveDamage;
        private static int PlayerDamage => Mathf.RoundToInt(HostSync.Get("fist.pdmg") * Scrap.ScrapEffects.GlovePlayerDamage);
        private static int Clingers => Mathf.RoundToInt(HostSync.Get("fist.cling"));
        private static float Drain => HostSync.Get("fist.drain") * 0.01f;
        private static float Requirement => HostSync.Get("fist.req") * 0.01f;
        private static bool HaltRegen => HostSync.GetBool("fist.halt");
        private static bool AllowItems => HostSync.GetBool("fist.items");

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Faustkampf";
            // 0.68: Taste im Reiter „Tasten“ (alter Wert aus [Faustkampf] Fäuste-Taste wird einmal übernommen)
            var old = Menu.FlowKeys.Adopt(c.Bind(S, "Fäuste-Taste", "<Keyboard>/f", "alt, steht jetzt unter [Tasten]"));
            key = Menu.FlowKeys.Register("faeuste", "Fäuste hoch/runter", "Faustkampf: Fäuste hoch, Teile bleiben im Inventar.", "Spieler", "<Keyboard>/f", "", old);
            range = c.Bind(S, "Reichweite", 1.2f, new ConfigDescription("Reichweite eines Schlags (Schaufel 1,5, Messer 0,75). Host-Regel.", new AcceptableValueRange<float>(0.5f, 3f)));
            cooldown = c.Bind(S, "Pause zwischen Schlägen (s)", 1f, new ConfigDescription("Host-Regel.", new AcceptableValueRange<float>(0.2f, 5f)));
            enemyDamage = c.Bind(S, "Schaden an Monstern", 0.5f, new ConfigDescription("1 = ein Schaufelschlag. Host-Regel.", new AcceptableValueRange<float>(0.1f, 5f)));
            playerDamage = c.Bind(S, "Schaden an Spielern", 10, new ConfigDescription("Schaufel/Messer machen 20. Host-Regel.", new AcceptableValueRange<int>(0, 100)));
            clingers = c.Bind(S, "Klammernde abschlagen (%)", 100, new ConfigDescription("Wie sicher man Schlingflöhe/Tulpenschlangen/Fuchszungen an sich selbst trifft. Host-Regel.", new AcceptableValueRange<int>(0, 100)));
            drain = c.Bind(S, "Ausdauer pro Schlag (%)", 0, new ConfigDescription("Host-Regel.", new AcceptableValueRange<int>(0, 100)));
            requirement = c.Bind(S, "Ausdauer nötig (%)", 0, new ConfigDescription("Host-Regel.", new AcceptableValueRange<int>(0, 100)));
            haltRegen = c.Bind(S, "Schlagen stoppt Erholung", false, "Nach einem Schlag erholt sich die Ausdauer kurz nicht. Host-Regel.");
            allowItems = c.Bind(S, "Teile in der Hand erlaubt", false, "Fäuste bleiben oben, auch wenn man etwas aufhebt. Host-Regel.");

            HostSync.Register("fist.range", () => range.Value, 1.2f);
            HostSync.Register("fist.cd", () => cooldown.Value, 1f);
            HostSync.Register("fist.edmg", () => enemyDamage.Value, 0.5f);
            HostSync.Register("fist.pdmg", () => playerDamage.Value, 10f);
            HostSync.Register("fist.cling", () => clingers.Value, 100f);
            HostSync.Register("fist.drain", () => drain.Value, 0f);
            HostSync.Register("fist.req", () => requirement.Value, 0f);
            HostSync.Register("fist.halt", () => haltRegen.Value ? 1f : 0f, 0f);
            HostSync.Register("fist.items", () => allowItems.Value ? 1f : 0f, 0f);


            // Schlag-Bewegung + Schwung-Ton bei allen: Client → Host → alle
            Messages.OnHost("fist.anim", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int sw); r.ReadValueSafe(out int side); Relay("fist.animc", id, sw, side); PlayAnim(id, sw, side); });
            Messages.On("fist.animc", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int sw); r.ReadValueSafe(out int side); PlayAnim(id, sw, side); });
            // Fäuste-oben-Haltung bei allen sichtbar (0.45)
            Messages.OnHost("fist.up", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int up); Relay("fist.upc", id, up, 0); FistPose.SetGuard(Player(id), up == 1); });
            Messages.On("fist.upc", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int up); r.ReadValueSafe(out int _); if (Player(id) != Me) FistPose.SetGuard(Player(id), up == 1); });
            Messages.OnHost("fist.hit", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int s); r.ReadValueSafe(out int t); Relay("fist.hitc", id, s, t); HitSound(id, s, t); });
            Messages.On("fist.hitc", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int s); r.ReadValueSafe(out int t); HitSound(id, s, t); });
            // 0.61: gehaltenes Teil einstecken / wieder in die Hand (statt fallen lassen)
            Messages.OnHost("fist.hold", (sender, r) => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int hide); r.ReadValueSafe(out int _); Relay("fist.holdc", id, hide, 0); Hold(Player(id), hide == 1); });
            Messages.On("fist.holdc", r => { r.ReadValueSafe(out int id); r.ReadValueSafe(out int hide); r.ReadValueSafe(out int _); Hold(Player(id), hide == 1); });

            toggle = key.Action;
            toggle.performed += _ => Toggle();
            LethalFlowPlugin.H.PatchAll(typeof(Fists));
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Faustkampf: aktiv.");
        }

        // 0.82: Sounds kommen aus dem Spiel selbst (Wahl 22.11.), nichts wird mitgeliefert.
        // Schwung = einfaches Wurf-Zischen der Spiel-Gegenstände (Item.throwSFX), Treffer = Schubsen zwischen Spielern
        // (StartOfRound.playerShoveSFX). Reihenfolge ist auf allen PCs gleich, die Indizes im Netz passen also.
        // 0.83.1: Item.throwSFX ist bei vielen Gegenständen ein stummer Platzhalter ("silence")
        private static bool Audible(AudioClip c) => c != null && c.length > 0.08f && c.name.IndexOf("silence", System.StringComparison.OrdinalIgnoreCase) < 0;

        private static void EnsureSounds()
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return;
            try
            {
                if (hits.Count == 0 && sor.playerShoveSFX != null)
                    foreach (var c in sor.playerShoveSFX) if (c != null && hits.Count < 4) hits.Add(c);
                if (swings.Count == 0 && sor.allItemsList != null && sor.allItemsList.itemsList != null)
                {
                    foreach (var it in sor.allItemsList.itemsList)
                        if (it != null && Audible(it.throwSFX) && !swings.Contains(it.throwSFX) && swings.Count < 2) swings.Add(it.throwSFX);
                    // Ersatz, falls kein Gegenstand ein hörbares Wurf-Zischen hat: Schwung der Schaufel
                    if (swings.Count == 0)
                        foreach (var it in sor.allItemsList.itemsList)
                        {
                            var sh = it?.spawnPrefab != null ? it.spawnPrefab.GetComponent<Shovel>() : null;
                            if (sh != null && Audible(sh.swing)) { swings.Add(sh.swing); break; }
                        }
                    if (swings.Count > 0) LethalFlowPlugin.Log.LogInfo("Faustkampf: Schwung-Sound(s) aus dem Spiel: " + string.Join(", ", swings.ConvertAll(c => c.name)));
                }
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Faustkampf: Spiel-Sounds nicht gefunden: " + e.Message); }
        }

        // ---------- Netz ----------
        private static void Send(string name, int id, int a, int b)
        {
            if (HostSync.IsHost) { Relay(name + "c", id, a, b); return; }
            Messages.SendToHost(name, 16, w => { w.WriteValueSafe(id); w.WriteValueSafe(a); w.WriteValueSafe(b); });
        }

        private static void Relay(string name, int id, int a, int b) =>
            Messages.SendToClients(name, 16, w => { w.WriteValueSafe(id); w.WriteValueSafe(a); w.WriteValueSafe(b); });

        private static PlayerControllerB Player(int id)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            return all != null && id >= 0 && id < all.Length ? all[id] : null;
        }

        private static void PlayAnim(int id, int swing, int side)
        {
            var p = Player(id);
            if (p == null || p == Me) return;
            FistPose.Jab(p, side);
            EnsureSounds();
            if (swings.Count > 0 && p.movementAudio != null) p.movementAudio.PlayOneShot(swings[Mathf.Clamp(swing, 0, swings.Count - 1)]);
        }

        private static void HitSound(int id, int s, int terrain)
        {
            EnsureSounds();
            var p = Player(id);
            if (p == null || p == Me || p.movementAudio == null) return;
            var a = p.movementAudio;
            if (hits.Count > 0) { var clip = hits[Mathf.Clamp(s, 0, hits.Count - 1)]; a.PlayOneShot(clip); WalkieTalkie.TransmitOneShotAudio(a, clip); }
            if (terrain >= 0 && terrain < StartOfRound.Instance.footstepSurfaces.Length)
            {
                var sfx = StartOfRound.Instance.footstepSurfaces[terrain].hitSurfaceSFX;
                a.PlayOneShot(sfx); WalkieTalkie.TransmitOneShotAudio(a, sfx);
            }
        }

        // ---------- Fäuste hoch / runter ----------
        private static void Toggle()
        {
            var p = Me;
            if (Ship.DronePilot.Piloting) return;
            if (p == null || p.quickMenuManager == null || p.quickMenuManager.isMenuOpen || !p.isPlayerControlled || p.isPlayerDead || p.inSpecialInteractAnimation || p.isTypingChat || p.inTerminalMenu) return;
            if (!Up && !Skills.Skills.Has("KOE-0")) { HUDManager.Instance?.DisplayTip(L.T("Faustkampf", "Fist fight"), L.T("Erst im Skill-Tree freischalten: Fäuste hoch.", "Unlock it in the skill tree first: Fists up.")); return; }   // 0.69
            if (Up) Down(); else SquareUp(p);
        }

        private static void SquareUp(PlayerControllerB p)
        {
            if (Up || p.inSpecialInteractAnimation) return;
            if (Scrap.Stage3.NoFists(p)) return;   // 1.5.0: blaue Pyramide (Geist) / Bracken-Herz: keine Fäuste
            if (p.isGrabbingObjectAnimation || p.throwingObject || p.activatingItem) return;
            var held = p.isHoldingObject ? p.currentlyHeldObjectServer : null;
            // 1.5.6: Boxhandschuhe fallen nie, die Fäuste SIND dann die Handschuhe. In der Hand: einstecken.
            int keepG = Scrap.ScrapEffects.HasGloves(p) ? Gameplay.Feel.DropAll.KeepGloves : 0;
            // 1.7.4: Tab-Teil (Taschenlampe) ebenso, bei jeder Griffbereit-Stufe. Es fällt nicht mit, blieb ohne "Griffbereit 2" aber in
            // der Hand – während die Arme in die Deckung gingen, schwebte die Lampe vor der Figur.
            if (held != null && (p.currentItemSlot == 50 || Scrap.ScrapEffects.IsGloves(held))) { Hold(p, true); Send("fist.hold", (int)p.playerClientId, 1, 0); held = null; }
            // 0.69.6: Fäuste lassen standardmäßig alles fallen (Tab-Platz bleibt). Griffbereit (KOE-13):
            // Stufe 1 = nur Plätze 1-4 fallen, Stufe 2 = nur das Teil in der Hand. Klassik = Stufe 2.
            int grip = Skills.Skills.Level("KOE-13");
            if (grip >= 2)
            {
                if (held != null) p.DiscardHeldObject();
            }
            else if (grip == 1)
            {
                if (held != null && p.currentItemSlot >= 4 && p.currentItemSlot < p.ItemSlots.Length)
                {
                    if (held.itemProperties.twoHanded) p.DiscardHeldObject();
                    else { Hold(p, true); Send("fist.hold", (int)p.playerClientId, 1, 0); }
                }
                Gameplay.Feel.DropAll.DropSynced(p, 4 + keepG);
            }
            else Gameplay.Feel.DropAll.DropSynced(p, 99 + keepG);
            Dim(p, true);
            p.performingEmote = false;
            p.StopPerformingEmoteServerRpc();
            p.timeSinceStartingEmote = 0f;
            Up = true;
            var acts = IngamePlayerSettings.Instance.playerInput.actions;
            acts.FindAction("ActivateItem").performed += Left;
            acts.FindAction("PingScan").performed += Right;
            HUDManager.Instance.ClearControlTips();
            HUDManager.Instance.ChangeControlTipMultiple(Tips);
            FistPose.SetGuard(p, true);
            Send("fist.up", (int)p.playerClientId, 1, 0);
            tipToken++;
            FlowRunner.I.StartCoroutine(HideTips(tipToken));
        }

        // Hinweis "Linker/Rechter Schlag" nach 10 s wieder ausblenden (0.45)
        private static int tipToken;
        private static IEnumerator HideTips(int token)
        {
            yield return new WaitForSeconds(10f);
            if (token != tipToken || !Up || HUDManager.Instance == null) yield break;
            var me = Me;
            if (me != null && me.isHoldingObject) yield break;
            try { HUDManager.Instance.ClearControlTips(); } catch { }
        }

        internal static void Down()
        {
            if (!Up) return;
            Up = false;
            tipToken++;
            try
            {
                var me = Me;
                if (me != null)
                {
                    FistPose.SetGuard(me, false); Send("fist.up", (int)me.playerClientId, 0, 0);
                    Dim(me, false);
                    if (!me.isPlayerDead && !me.isHoldingObject && Slot(me, me.currentItemSlot) != null) { Hold(me, false); Send("fist.hold", (int)me.playerClientId, 0, 0); }
                }
                var acts = IngamePlayerSettings.Instance.playerInput.actions;
                acts.FindAction("ActivateItem").performed -= Left;
                acts.FindAction("PingScan").performed -= Right;
                HUDManager.Instance.ClearControlTips();
            }
            catch { }
        }

        private static void Left(InputAction.CallbackContext c) => TryPunch(c, 0);
        private static void Right(InputAction.CallbackContext c) => TryPunch(c, 1);

        private static void TryPunch(InputAction.CallbackContext c, int side)
        {
            var p = Me;
            if (!c.performed || !Up || punching || p == null || p.sprintMeter < Requirement) return;
            p.StartCoroutine(Punch(p, side));
        }

        private static IEnumerator Punch(PlayerControllerB p, int side)
        {
            punching = true;
            p.sprintMeter = Mathf.Max(p.sprintMeter - Drain, 0f);
            recordedStamina = p.sprintMeter;
            freezeRegen = true;
            EnsureSounds();
            int sw = Random.Range(0, Mathf.Max(1, swings.Count));
            FistPose.Jab(p, side);
            EnsureSounds();
            if (swings.Count > 0) p.movementAudio.PlayOneShot(swings[sw]);
            Send("fist.anim", (int)p.playerClientId, sw, side);
            float cd = Cooldown;
            yield return new WaitForSeconds(Mathf.Min(0.1f * cd, 0.1f));
            Throw(p);
            yield return new WaitForSeconds(Mathf.Max(0.9f * cd, 0.1f));
            punching = false;
            if (unfreeze != null) p.StopCoroutine(unfreeze);
            unfreeze = p.StartCoroutine(Unfreeze());
        }

        private static IEnumerator Unfreeze() { yield return new WaitForSeconds(0.5f); freezeRegen = false; }

        private static void Throw(PlayerControllerB p)
        {
            var cam = p.gameplayCamera.transform;
            var list = Physics.SphereCastAll(cam.position, 0.8f, cam.forward, Range, ShovelMask, QueryTriggerInteraction.Collide).OrderBy(h => h.distance).ToList();
            bool hit = false;
            int terrain = -1;
            foreach (var h in list)
            {
                if ((h.transform.gameObject.layer == 8 || h.transform.gameObject.layer == 11) && !h.collider.isTrigger)
                {
                    hit = true;
                    var tag = h.collider.gameObject.tag;
                    for (int i = 0; i < StartOfRound.Instance.footstepSurfaces.Length; i++)
                        if (StartOfRound.Instance.footstepSurfaces[i].surfaceTag == tag) { terrain = i; break; }
                    continue;
                }
                if (Scrap.ScrapEffects.PunchVase(h.transform)) { hit = true; break; }   // 1.3.0: liegende Vase zerbricht
                if (!h.transform.TryGetComponent<IHittable>(out var target) || h.transform == p.transform) continue;
                if (h.point != Vector3.zero && Physics.Linecast(cam.position, h.point, out _, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) continue;
                if (target is EnemyAICollisionDetect other && Shadow.ShadowEnemies.Apart(other.mainScript, p)) continue;   // Monster der anderen Welt: hindurchschlagen
                hit = true;
                bool clingHit = Clingers > 0 && Random.Range(0, 100) < Clingers;
                if (!clingHit && target is BushWolfTongueCollider t && t.bushWolfScript.draggingPlayer == p) continue;
                if (target is EnemyAICollisionDetect col)
                {
                    var m = col.mainScript;
                    if (m.isEnemyDead || (!clingHit && m is CentipedeAI ce && ce.clingingToPlayer == p) || (!clingHit && m is FlowerSnakeEnemy fs && fs.clingingToPlayer == p)) continue;
                    col.onlyCollideWhenGrounded = false;
                }
                try { target.Hit(Marker, cam.forward, p, true); } catch { }
                break;
            }
            if (!hit) return;
            EnsureSounds();
            int s = Random.Range(0, Mathf.Max(1, hits.Count));
            Send("fist.hit", (int)p.playerClientId, s, terrain);
            if (hits.Count > 0) RoundManager.PlayRandomClip(p.movementAudio, hits.ToArray());
            RoundManager.Instance.PlayAudibleNoise(p.transform.position);
        }

        // ---------- 0.61: Teil einstecken statt fallen lassen ----------
        private static GrabbableObject Slot(PlayerControllerB p, int slot)
        {
            if (p == null) return null;
            if (slot == 50) return p.ItemOnlySlot;
            return slot >= 0 && slot < p.ItemSlots.Length ? p.ItemSlots[slot] : null;
        }

        /// <summary>hide = Teil in der Hand einstecken (bleibt im Platz), sonst den gewählten Platz wieder in die Hand nehmen. Läuft bei allen.</summary>
        internal static void Hold(PlayerControllerB p, bool hide)
        {
            if (p == null) return;
            try
            {
                if (hide)
                {
                    var g = p.currentlyHeldObjectServer;
                    if (g == null) return;
                    if (p.IsOwner) p.SetSpecialGrabAnimationBool(false, g);
                    g.playerHeldBy = p;
                    g.PocketItem();
                    if (!p.IsOwner && p.heldObjectServerCopy != null) p.heldObjectServerCopy.SetActive(false);
                    p.currentlyHeldObjectServer = null;
                    p.currentlyHeldObject = null;
                    p.isHoldingObject = false;
                    p.twoHanded = false;
                    p.twoHandedAnimation = false;
                    p.playerBodyAnimator.SetBool("cancelHolding", true);
                    if (p.IsOwner) HUDManager.Instance.holdingTwoHandedItem.enabled = false;
                }
                else
                {
                    if (p.isHoldingObject || p.isPlayerDead || Slot(p, p.currentItemSlot) == null) return;
                    p.SwitchToItemSlot(p.currentItemSlot);   // nimmt das Teil des gewählten Platzes wieder in die Hand (wie Vanilla)
                }
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Faustkampf: Teil ein-/ausstecken: " + e.Message); }
        }

        // Gewählter Platz blass, solange die Fäuste oben sind
        private static UnityEngine.UI.Image dimmed;
        private static Color dimmedColor;
        private static void Dim(PlayerControllerB p, bool on)
        {
            try
            {
                if (dimmed != null) { dimmed.color = dimmedColor; dimmed = null; }
                if (!on || p == null || HUDManager.Instance == null) return;
                var hud = HUDManager.Instance;
                var img = p.currentItemSlot == 50 ? hud.itemOnlySlotIcon : (p.currentItemSlot >= 0 && p.currentItemSlot < hud.itemSlotIcons.Length ? hud.itemSlotIcons[p.currentItemSlot] : null);
                if (img == null) return;
                dimmed = img; dimmedColor = img.color;
                img.color = new Color(dimmedColor.r, dimmedColor.g, dimmedColor.b, dimmedColor.a * 0.3f);
            }
            catch { }
        }

        // Platzwechsel gesperrt, solange die Fäuste oben sind
        [HarmonyPatch(typeof(PlayerControllerB), "ScrollMouse_performed"), HarmonyPrefix]
        private static bool NoScroll(PlayerControllerB __instance) => !(Up && __instance == Me && !__instance.inTerminalMenu);

        [HarmonyPatch(typeof(PlayerControllerB), "UseUtilitySlot_performed"), HarmonyPrefix]
        private static bool NoUtility(PlayerControllerB __instance) => !(Up && __instance == Me);

        // ---------- Schaden ----------
        private static bool Immune(EnemyAI e) => e is NutcrackerEnemyAI n && !n.isInspecting && n.currentBehaviourStateIndex != 2;
        /// <summary>Ganze HP, die der nächste Faustschlag abziehen wird (halbe Schläge werden je Monster gesammelt).</summary>
        internal static int NextDamage(EnemyAI e) { partial.TryGetValue(e, out var v); return Immune(e) ? 0 : (int)(v + EnemyDamage); }
        private static int Damage(EnemyAI e)
        {
            if (Immune(e)) return 0;
            partial.TryGetValue(e, out var v);
            v += EnemyDamage;
            int dmg = 0;
            while (v >= 1f) { v -= 1f; dmg++; }
            partial[e] = v;
            return dmg;
        }

        [HarmonyPatch(typeof(EnemyAI), "HitEnemyOnLocalClient"), HarmonyPrefix, HarmonyPriority(Priority.High)]
        private static bool HitLocal(EnemyAI __instance, int force, PlayerControllerB playerWhoHit, bool playHitSFX, int hitID)
        {
            if (force != Marker) return true;
            if (Shadow.ShadowEnemies.Apart(__instance, playerWhoHit)) return false;   // 1.6.5: HarmonyX führt diesen Prefix auch aus, wenn die Schattenwelt den Schlag schon gesperrt hat
            __instance.HitEnemy(Damage(__instance), playerWhoHit, playHitSFX, hitID);
            __instance.HitEnemyServerRpc(force, (int)playerWhoHit.playerClientId, playHitSFX, hitID);
            return false;
        }

        [HarmonyPatch(typeof(EnemyAI), "HitEnemyClientRpc"), HarmonyPrefix]
        private static void HitRemote(EnemyAI __instance, ref int force, int playerWhoHit)
        {
            if (force == Marker && Me != null && playerWhoHit != (int)Me.playerClientId) force = Damage(__instance);
        }

        [HarmonyPatch(typeof(PlayerControllerB), "IHittable.Hit"), HarmonyPrefix]
        private static bool HitPlayer(PlayerControllerB __instance, int force, Vector3 hitDirection, PlayerControllerB playerWhoHit)
        {
            if (force != Marker) return true;
            if (!__instance.AllowPlayerDeath() || __instance.inAnimationWithEnemy) return false;
            foreach (var c in Object.FindObjectsByType<CentipedeAI>(FindObjectsSortMode.None)) if (c.clingingToPlayer == __instance) return false;
            __instance.DamagePlayerFromOtherClientServerRpc(PlayerDamage, hitDirection, (int)playerWhoHit.playerClientId);
            return false;
        }

        [HarmonyPatch(typeof(StartOfRound), "StartGame"), HarmonyPostfix]
        private static void NewDay() => partial.Clear();

        // ---------- Fäuste automatisch runter ----------
        [HarmonyPatch(typeof(PlayerControllerB), "GrabObject"), HarmonyPrefix]
        private static void Grab() { if (!AllowItems) Down(); }

        [HarmonyPatch(typeof(PlayerControllerB), "BeginGrabObject"), HarmonyPostfix]
        private static void BeginGrab(PlayerControllerB __instance) { if (!AllowItems && __instance == Me && __instance.isGrabbingObjectAnimation) Down(); }

        [HarmonyPatch(typeof(PlayerControllerB), "SwitchToItemSlot"), HarmonyPostfix]
        private static void Switched(PlayerControllerB __instance) { if (!AllowItems && __instance == Me && __instance.isHoldingObject) Down(); }

        [HarmonyPatch(typeof(PlayerControllerB), "PerformEmote"), HarmonyPrefix]
        private static void Emote(PlayerControllerB __instance) { if (__instance == Me) Down(); }

        [HarmonyPatch(typeof(PlayerControllerB), "KillPlayer"), HarmonyPostfix]
        private static void Killed(PlayerControllerB __instance) { if (__instance == Me && __instance.isPlayerDead) Down(); }

        [HarmonyPatch(typeof(PlayerControllerB), "CancelSpecialTriggerAnimations"), HarmonyPrefix]
        private static void Cancel(PlayerControllerB __instance) { if (__instance == Me) Down(); }

        [HarmonyPatch(typeof(PlayerControllerB), "LateUpdate"), HarmonyPostfix]
        private static void Regen(PlayerControllerB __instance)
        {
            // 1.5.7: Fäuste oben, aber Handschuhe sind (z. B. nach dem Ablegen eines anderen Items) in die Hand gerutscht -> einstecken
            if (Up && __instance == Me && __instance.isHoldingObject && !__instance.isGrabbingObjectAnimation
                && Scrap.ScrapEffects.IsGloves(__instance.currentlyHeldObjectServer))
            { Hold(__instance, true); Send("fist.hold", (int)__instance.playerClientId, 1, 0); }
            // 1.7.4: dasselbe für jedes andere Teil, das trotz Deckung in der Hand bleibt (z. B. draußen im All, da fällt nichts)
            else if (Up && __instance == Me && !AllowItems && __instance.isHoldingObject && __instance.currentlyHeldObjectServer != null
                && !__instance.isGrabbingObjectAnimation && !__instance.throwingObject)
            {
                if (heldSince < 0f) heldSince = Time.time;
                else if (Time.time - heldSince > 0.5f)
                {
                    heldSince = -1f;
                    if (__instance.currentlyHeldObjectServer.itemProperties.twoHanded) Down();
                    else { Hold(__instance, true); Send("fist.hold", (int)__instance.playerClientId, 1, 0); }
                }
            }
            else if (__instance == Me) heldSince = -1f;
            if (__instance != Me || !HaltRegen || !freezeRegen) return;
            __instance.sprintMeter = Mathf.Clamp(__instance.sprintMeter, 0f, recordedStamina);
            if (__instance.sprintMeterUI != null) __instance.sprintMeterUI.fillAmount = __instance.sprintMeter;
        }

        [HarmonyPatch(typeof(HUDManager), "CanPlayerScan"), HarmonyPostfix]
        private static void NoScan(ref bool __result) { if (Up) __result = false; }

        [HarmonyPatch(typeof(InteractTrigger), "SetUsingLadderOnLocalClient"), HarmonyPrefix]
        private static void Ladder() => Down();

        [HarmonyPatch(typeof(StartMatchLever), "LeverAnimation"), HarmonyPrefix]
        private static void Lever() => Down();

        [HarmonyPatch(typeof(Terminal), "BeginUsingTerminal"), HarmonyPrefix]
        private static void Term() => Down();

        [HarmonyPatch(typeof(VehicleController), "TakeControlOfVehicle"), HarmonyPrefix]
        private static void Car() => Down();

        [HarmonyPatch(typeof(VehicleController), "SetPassengerInCar"), HarmonyPrefix]
        private static void Passenger(PlayerControllerB player) { if (player == Me) Down(); }

        [HarmonyPatch(typeof(GameNetworkManager), "StartDisconnect"), HarmonyPostfix]
        private static void OnLeave() { Down(); dimmed = null; punching = false; freezeRegen = false; partial.Clear(); FistPose.Clear(); }

        [HarmonyPatch(typeof(PlayerControllerB), "LateUpdate"), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Pose(PlayerControllerB __instance) => FistPose.Apply(__instance);
    }

    // Eigene Schlag-Bewegung (0.45): Die Vanilla-Trigger "Throw" bewegt mit leeren Händen nichts. Deshalb biegt
    // LethalFlow nach dem Animator (LateUpdate) die Arm-Knochen selbst: Oberarm zum Ellbogen-Ziel, Unterarm zur
    // Faust. Achsen-unabhängig über FromToRotation in Weltkoordinaten, gilt für die Ego-Arme und den ganzen Körper.
    internal static class FistPose
    {
        internal sealed class Arm { public Transform upper, lower, hand, thumb; public bool ego; public Vector3 upperRest; public Quaternion handLocal; public GameObject glove; public Vector3 fistLocal, handScale; public bool shrunk, noGlove; public Renderer skin; }
        internal sealed class State
        {
            public readonly List<Arm[]> sets = new List<Arm[]>();   // je Satz: [0] links, [1] rechts
            public bool guard; public float guardW;
            public readonly float[] jabStart = { -9f, -9f };
        }
        private static readonly Dictionary<PlayerControllerB, State> states = new Dictionary<PlayerControllerB, State>();
        private const float JabTime = 0.38f;

        internal static void Clear() { foreach (var s in states.Values) HideGloves(s); states.Clear(); }

        internal static State Get(PlayerControllerB p, bool create)
        {
            if (p == null) return null;
            if (states.TryGetValue(p, out var s) && s.sets.Count > 0) return s;
            if (!create) return null;
            s = new State();
            foreach (var up in p.GetComponentsInChildren<Transform>(true))
            {
                if (up.name != "arm.L_upper") continue;
                var root = up.parent != null ? up.parent.parent : null;   // shoulder.L -> spine.003
                if (root == null) continue;
                var l = Build(up, "L"); var r = Build(Find(root, "arm.R_upper"), "R");
                if (l == null || r == null) continue;
                // Ego-Arme hängen an der Kamera, der Körper nicht (0.61: Körper rechnet ohne Kamera-Neigung)
                // 0.61.6: Ego-Arme über die Knochen von thisPlayerModelArms erkennen (Test 0615: hängen NICHT unter der Kamera)
                bool ego = (p.thisPlayerModelArms != null && p.thisPlayerModelArms.bones != null && System.Array.IndexOf(p.thisPlayerModelArms.bones, up) >= 0)
                    || (p.gameplayCamera != null && up.IsChildOf(p.gameplayCamera.transform));
                l.ego = r.ego = ego;
                s.sets.Add(new[] { l, r });
            }
            states[p] = s;
            if (s.sets.Count == 0) LethalFlowPlugin.Log.LogWarning("Faustkampf: Arm-Knochen nicht gefunden, Schlag-Bewegung aus.");
            return s;
        }

        private static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private static Arm Build(Transform upper, string side)
        {
            if (upper == null) return null;
            var lower = Find(upper, "arm." + side + "_lower");
            var hand = lower != null ? Find(lower, "hand." + side) : null;
            if (lower == null || hand == null) return null;
            // 1.5.7: Mitte der Faust (alle Finger-Knochen) im Raum der Hand, solange die Hand noch normal groß ist
            Vector3 c = Vector3.zero; int n = 0;
            foreach (var t in hand.GetComponentsInChildren<Transform>(true)) { if (t == hand || t.name.StartsWith("LF_") || t.name.IndexOf("Holder", System.StringComparison.OrdinalIgnoreCase) >= 0 || t.GetComponentInParent<GrabbableObject>() != null) continue; c += t.position; n++; }
            Vector3 fl = n > 0 ? hand.InverseTransformPoint(c / n) : hand.InverseTransformPoint(hand.position + (hand.position - lower.position));
            return new Arm { upper = upper, lower = lower, hand = hand, handLocal = hand.localRotation, upperRest = upper.localPosition, thumb = Thumb(hand), fistLocal = fl, handScale = hand.localScale };
        }

        /// <summary>Daumen = der Finger, dessen Ansatz am nächsten am Handgelenk sitzt.</summary>
        private static Transform Thumb(Transform hand)
        {
            Transform best = null; float min = float.MaxValue;
            for (int i = 0; i < hand.childCount; i++)
            {
                var c = hand.GetChild(i);
                if (!c.name.StartsWith("finger", System.StringComparison.OrdinalIgnoreCase)) continue;
                float d = (c.position - hand.position).sqrMagnitude;
                if (d < min) { min = d; best = c; }
            }
            return best;
        }

        internal static void SetGuard(PlayerControllerB p, bool on) { var s = Get(p, on); if (s != null) s.guard = on; }

        internal static void Jab(PlayerControllerB p, int side)
        {
            var s = Get(p, true);
            if (s != null) s.jabStart[Mathf.Clamp(side, 0, 1)] = Time.time;
        }

        private static float JabW(float start)
        {
            float t = Time.time - start;
            if (t < 0f || t > JabTime) return 0f;
            if (t < 0.09f) return t / 0.09f;                 // schnell raus
            if (t < 0.14f) return 1f;                         // kurz halten
            float k = (t - 0.14f) / (JabTime - 0.14f);       // zurück
            return 1f - k * k * (3f - 2f * k);
        }

        // 0.61: Ziele hängen an den Schultern statt am Kopf. Körper: nur die Blickrichtung (Gieren) des
        // Spielers, keine Neigung und kein Kopfwippen, damit Arme beim Laufen/Runterschauen nicht in den Körper rutschen.
        // Ego-Arme: an der Kamera (hängen ohnehin an ihr). Längen aus den Knochen, also für jede Modellgröße gleich.
        // Handgelenk fest zum Unterarm (sonst wackelt es mit der Lauf-Animation).
        internal static void Apply(PlayerControllerB p)
        {
            if (!states.TryGetValue(p, out var s) || s.sets.Count == 0) return;
            s.guardW = Mathf.MoveTowards(s.guardW, s.guard ? 1f : 0f, Time.deltaTime * 6f);
            float jl = JabW(s.jabStart[0]), jr = JabW(s.jabStart[1]);
            bool show = !(s.guardW <= 0f && jl <= 0f && jr <= 0f) && !(p.isPlayerDead || p.inSpecialInteractAnimation || p.isClimbingLadder || p.inVehicleAnimation);
            bool gloves = show && s.guard && Scrap.ScrapEffects.HasGloves(p);   // nur solange die Fäuste oben sind (beim Runternehmen sofort weg)
            if (!gloves) HideGloves(s);
            if (!show) return;
            var cam = p.gameplayCamera != null ? p.gameplayCamera.transform : p.transform;
            foreach (var set in s.sets)
            {
                var L = set[0]; var R = set[1];
                if (L.upper == null || R.upper == null) continue;
                Vector3 f, r, u;
                if (L.ego) { f = cam.forward; r = cam.right; u = cam.up; }
                else
                {
                    f = Vector3.ProjectOnPlane(p.transform.forward, Vector3.up);
                    if (f.sqrMagnitude < 1e-4f) f = p.transform.forward;
                    f.Normalize(); u = Vector3.up; r = Vector3.Cross(u, f);
                }
                for (int i = 0; i < 2; i++)
                {
                    var a = set[i]; if (a.upper == null || a.lower == null || a.hand == null) continue;
                    float jab = i == 0 ? jl : jr;
                    float w = Mathf.Max(s.guardW, jab);
                    if (w <= 0f) continue;
                    Vector3 sh = a.upper.position;
                    Vector3 outV = r * (i == 0 ? -1f : 1f);           // nach außen
                    float l1 = Vector3.Distance(a.upper.position, a.lower.position), l2 = Vector3.Distance(a.lower.position, a.hand.position);
                    // Deckung: Ellbogen unten-vorn dicht neben dem Körper, Faust vor Brust/Kinn (gleichmäßig auf beiden Seiten)
                    Vector3 gElbow = sh + (-u * 0.8f + f * 0.5f + outV * 0.04f).normalized * l1;   // 0.61.4: Ellbogen nah am Körper
                    Vector3 gFist = gElbow + (u * 0.02f + f * 1f - outV * 0.25f).normalized * l2;   // 0.61.4: Fäuste vor der Brust (Schultern des Modells sitzen sehr hoch)
                    // Schlag: Arm gestreckt nach vorn zur Mitte
                    Vector3 jElbow = sh + (f * 0.92f - u * 0.18f - outV * 0.14f).normalized * l1;
                    Vector3 jFist = jElbow + (f * 0.98f - outV * 0.12f + u * 0.04f).normalized * l2;
                    if (a.ego)
                    {
                        // 0.61.1: eigene Sicht wie 0.45.1 (an der Kamera, Fäuste sichtbar unten im Bild; Test 0.61.0: an den Schultern zu tief)
                        float sgn = i == 0 ? -1f : 1f; Vector3 o = cam.position;
                        gElbow = o + r * (0.27f * sgn) - u * 0.5f + f * 0.24f;   // 0.61.2: höher und mittiger, damit die Fäuste unten im Bild zu sehen sind
                        gFist = o + r * (0.2f * sgn) - u * 0.3f + f * 0.55f;   // 0.61.7: unten links/rechts im Bild (0.61.6 zu hoch und zu mittig)
                        jElbow = o + r * (0.13f * sgn) - u * 0.26f + f * 0.42f;
                        jFist = o + r * (0.05f * sgn) - u * 0.14f + f * 0.8f;
                    }
                    Vector3 elbow = Vector3.Lerp(gElbow, jElbow, jab), fist = Vector3.Lerp(gFist, jFist, jab);
                    Aim(a.upper, a.lower.position, elbow, w);
                    Aim(a.lower, a.hand.position, fist, w);
                    a.hand.localRotation = Quaternion.Slerp(a.hand.localRotation, a.handLocal, w);
                    if (gloves) PlaceGlove(p, a, i, u);
                }
            }
        }

        // ---------- 1.5.6: Fäuste aus Boxhandschuhen ----------
        // Modelle assets/schrott/faust_links|faust_rechts: Ursprung = Handgelenk, +Z = Schlagrichtung, +Y = Handrücken.
        private static readonly Scrap.LoadedModel[] gloveModels = new Scrap.LoadedModel[2];
        private static bool glovesLoaded;
        internal static float GloveSize = 1f;

        private static void HideGloves(State s)
        {
            foreach (var set in s.sets) foreach (var a in set)
            {
                if (a == null) continue;
                if (a.glove != null && a.glove.activeSelf) a.glove.SetActive(false);
                if (a.shrunk && a.hand != null) { a.hand.localScale = a.handScale; a.shrunk = false; }
            }
        }

        private static void PlaceGlove(PlayerControllerB p, Arm a, int side, Vector3 up)
        {
            if (a.noGlove) return;
            if (a.glove == null)
            {
                a.glove = MakeGlove(p, a, side);
                if (a.glove == null) { a.noGlove = true; return; }
            }
            // 1.5.8: nur wenn das Modell, das diese Knochen benutzt, gerade gezeichnet wird (sonst lag z. B. ein
            // Handschuh einer ungenutzten Detailstufe am Boden)
            bool drawn = a.skin != null && a.skin.enabled && a.skin.gameObject.activeInHierarchy;
            if (!drawn)
            {
                if (a.glove.activeSelf) a.glove.SetActive(false);
                if (a.shrunk) { a.hand.localScale = a.handScale; a.shrunk = false; }
                return;
            }
            var mr0 = a.glove.GetComponent<MeshRenderer>();
            if (mr0 != null && mr0.shadowCastingMode != a.skin.shadowCastingMode) mr0.shadowCastingMode = a.skin.shadowCastingMode;
            if (a.glove.layer != a.skin.gameObject.layer) a.glove.layer = a.skin.gameObject.layer;
            if (!a.glove.activeSelf) a.glove.SetActive(true);
            // 1.5.7: Richtung = vom Handgelenk zur Faust-Mitte (Drehung der Hand, Größe egal), die eigene Hand verschwindet im Handschuh
            Vector3 dir = a.hand.rotation * Vector3.Scale(a.fistLocal, a.handScale);
            if (dir.sqrMagnitude < 1e-8f) dir = a.hand.position - a.lower.position;
            if (dir.sqrMagnitude < 1e-8f) return;
            dir.Normalize();
            Vector3 upv = Vector3.ProjectOnPlane(up, dir);
            if (upv.sqrMagnitude < 1e-6f) upv = Vector3.ProjectOnPlane(Vector3.up, dir);
            a.glove.transform.SetPositionAndRotation(a.hand.position, Quaternion.LookRotation(dir, upv));
            var ps = a.glove.transform.parent != null ? a.glove.transform.parent.lossyScale.x : 1f;
            a.glove.transform.localScale = Vector3.one * (GloveSize / Mathf.Max(1e-4f, ps));   // Weltgröße = Modell in Metern x GloveSize
            if (!a.shrunk) { a.hand.localScale = a.handScale * 0.01f; a.shrunk = true; }
            else if (a.hand.localScale != a.handScale * 0.01f) a.hand.localScale = a.handScale * 0.01f;   // falls der Animator die Größe zurücksetzt
        }

        private static GameObject MakeGlove(PlayerControllerB p, Arm a, int side)
        {
            if (!glovesLoaded)
            {
                glovesLoaded = true;
                gloveModels[0] = Scrap.ScrapModel.LoadRaw("faust_links");
                gloveModels[1] = Scrap.ScrapModel.LoadRaw("faust_rechts");
                if (gloveModels[0] == null || gloveModels[1] == null) LethalFlowPlugin.Log.LogWarning("Faustkampf: Handschuh-Modelle (faust_links/faust_rechts) fehlen, Fäuste ohne Handschuhe.");
            }
            var m = gloveModels[side];
            if (m == null || m.Main == null || Scrap.OwnScrap.Template == null) return null;
            // das Modell, das genau diese Hand benutzt
            foreach (var smr in p.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr != null && smr.bones != null && System.Array.IndexOf(smr.bones, a.hand) >= 0) { a.skin = smr; break; }
            if (a.skin == null) return null;
            var go = new GameObject(side == 0 ? "LF_Handschuh_L" : "LF_Handschuh_R");
            go.transform.SetParent(a.lower, false);   // nicht an die Hand: die wird verkleinert
            go.AddComponent<MeshFilter>().sharedMesh = m.Main;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = Scrap.ScrapModel.Materials(Scrap.OwnScrap.Template, m.MainStyles);
            // gleiche Sichtbarkeit wie das Modell, an dessen Knochen der Handschuh hängt (Ego-Arme nur für einen selbst,
            // eigener Körper nur als Schatten)
            Renderer skin = a.skin;
            if (skin != null)
            {
                go.layer = skin.gameObject.layer;
                mr.shadowCastingMode = skin.shadowCastingMode;
                mr.renderingLayerMask = skin.renderingLayerMask;
            }
            return go;
        }

        internal static void Aim(Transform bone, Vector3 childPos, Vector3 target, float w)
        {
            Vector3 cur = childPos - bone.position, want = target - bone.position;
            if (cur.sqrMagnitude < 1e-6f || want.sqrMagnitude < 1e-6f) return;
            var q = Quaternion.FromToRotation(cur, want);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * bone.rotation;
        }
    }
}

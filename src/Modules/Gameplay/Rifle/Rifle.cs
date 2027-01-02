// Gameplay-Modul: Sturmgewehr (0.46) – M4A1 + Magazine aus Piggys Variety Mod 1.4.2 (Piggy).
// Das Original lädt in v81 nicht richtig: GrabbableObject.isSendingItemRPC fehlt (Item-Skripte können nicht laden,
// "referenced script missing"), und CreateAndPatchAll bricht an DunGen ab, bevor die RPCs angemeldet werden.
// Hier: nur Gewehr + Magazin, Bundle-Skript M4Item auf LethalFlow umgeschrieben (UnityPy), Netz über LethalFlow-
// Nachrichten statt RPCs, Spieler-Animator NICHT ausgetauscht (Vanilla-Schrotflinten-Haltung), keine Elektrotür,
// kein Revolver/Axt/Gummi-Lampe. Preise und Schaden bestimmt der Host.

using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using LethalFlow.Ext.Piggy;
using LethalFlow.Net;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Rifle
    {
        internal static Item RifleItem, MagItem, RevolverItemDef, BulletItem, AxeItem;
        internal static AudioClip FireClip;
        internal static RuntimeAnimatorController LocalAnim, OtherAnim;   // Piggys Spieler-Animator mit M4-Bewegungen
        internal static bool OwnAnim => ownAnim != null && ownAnim.Value && LocalAnim != null && OtherAnim != null;
        private static BepInEx.Configuration.ConfigEntry<bool> ownAnim;
        internal static InputAction ReloadKey;
        private static BepInEx.Configuration.ConfigEntry<int> riflePrice, magPrice, rifleRarity, magRarity, playerDmg, monsterDmg;
        private static BepInEx.Configuration.ConfigEntry<bool> infinite;
        private static BepInEx.Configuration.ConfigEntry<int> revPrice, bulletPrice, axePrice, revRarity, bulletRarity, axeRarity, revPlayerDmg, revMonsterDmg;
        internal static int RevPlayerDamage => Mathf.RoundToInt(HostSync.Get("rev.pdmg"));
        internal static int RevMonsterDamage => Mathf.Max(1, Mathf.RoundToInt(HostSync.Get("rev.edmg")));

        private sealed class ShopEntry { public Item item; public BepInEx.Configuration.ConfigEntry<int> price; public string key; }
        private static readonly List<ShopEntry> shop = new List<ShopEntry>();

        internal static int PlayerDamage => Mathf.RoundToInt(HostSync.Get("rifle.pdmg"));
        internal static int MonsterDamage => Mathf.Max(1, Mathf.RoundToInt(HostSync.Get("rifle.edmg")));
        internal static bool Infinite => HostSync.GetBool("rifle.inf");

        // 0.77.20 (20.11., Probe-Build F8): die Bundle-Materialien verschmierten bei Landung/Bewegung extrem.
        // Gewehr, Revolver, Magazin und Patronen bekommen das Material der Vanilla-Schrotflinte (scharf und sieht gut aus).
        private static void ShotgunLook(StartOfRound __instance)
        {
            try { FillFromGame(__instance); } catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Sturmgewehr: Spiel-Sounds/Animationen nicht übernommen: " + e); }
            Material sm = null;
            ShotgunItem sg = null;
            foreach (var it in __instance.allItemsList.itemsList)
                if (sm == null && it != null && it.spawnPrefab != null && it.spawnPrefab.GetComponent<ShotgunItem>() != null)
                {
                    sg = it.spawnPrefab.GetComponent<ShotgunItem>();
                    sm = it.spawnPrefab.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
                }
            if (sm == null) { LethalFlowPlugin.Log.LogWarning("Sturmgewehr: Schrotflinten-Material nicht gefunden."); return; }
            var items = new[] { RifleItem, MagItem, RevolverItemDef, BulletItem };
            var roots = new List<GameObject>();
            foreach (var it in items) if (it != null && it.spawnPrefab != null) roots.Add(it.spawnPrefab);
            foreach (var g in Object.FindObjectsOfType<GrabbableObject>()) if (System.Array.IndexOf(items, g.itemProperties) >= 0) roots.Add(g.gameObject);
            int scan = LayerMask.NameToLayer("ScanNode");
            foreach (var root in roots)
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.gameObject.layer == scan) continue;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = sm;
                    r.sharedMaterials = mats;
                }
        }

        // 1.2.0 (Wunsch 23.11.): assets/sturmgewehr enthält nur noch Piggys eigene Teile. Was Piggy aus dem Spiel selbst kopiert
        // hatte (Greif-/Ablege-Sounds, Schaufel-Sounds, Abpraller, Munitions-Icon, alle Spieler-Animationen), holen wir hier zur
        // Laufzeit aus dem geladenen Spiel. Piggys Spieler-Animator behält seine Zustände; die Spiel-Bewegungen darin sind im
        // Bundle nur leere Platzhalter mit gleichem Namen und werden per AnimatorOverrideController durch die Spiel-Clips ersetzt.
        private static readonly HashSet<string> OwnClips = new HashSet<string> { "HoldM4", "ShootM4", "ReloadM4", "InspectM4",
            "RevolverClose", "RevolverHold", "RevolverInsertBullet", "RevolverInspect", "RevolverOpen", "RevolverOpenIdle", "RevolverShoot" };
        private static bool animFilled;

        private static void FillFromGame(StartOfRound sor)
        {
            Item shotgun = null, key = null, shovel = null, ammo = null;
            foreach (var it in sor.allItemsList.itemsList)
            {
                if (it == null || it.spawnPrefab == null) continue;
                var pf = it.spawnPrefab;
                if (shotgun == null && pf.GetComponent<ShotgunItem>() != null) shotgun = it;
                else if (ammo == null && pf.GetComponent<GunAmmo>() != null) ammo = it;
                else if (key == null && pf.GetComponent<KeyItem>() != null) key = it;
                else if (shovel == null && it != AxeItem && pf.GetComponent<Shovel>() != null && it.itemName == "Shovel") shovel = it;
            }
            var sg = shotgun != null ? shotgun.spawnPrefab.GetComponent<ShotgunItem>() : null;
            var rico = sg != null && sg.gunBulletsRicochetAudio != null ? sg.gunBulletsRicochetAudio.clip : null;
            if (RevolverItemDef != null && shotgun != null) { RevolverItemDef.grabSFX = shotgun.grabSFX; RevolverItemDef.dropSFX = shotgun.dropSFX; }
            if (BulletItem != null && key != null) { BulletItem.grabSFX = key.grabSFX; BulletItem.dropSFX = key.dropSFX; }
            if (ammo != null && ammo.itemIcon != null) { if (MagItem != null) MagItem.itemIcon = ammo.itemIcon; if (BulletItem != null) BulletItem.itemIcon = ammo.itemIcon; }
            var vs = shovel != null ? shovel.spawnPrefab.GetComponent<Shovel>() : null;
            // 1.2.0b: Test 23.11.: Axt blieb stumm, obwohl die Schaufel gefunden wurde. Darum zusätzlich Suche nach den
            // Clip-Namen des Spiels (dieselben Namen, die Piggys Bundle als Kopie hatte) und Haltung von der Schaufel.
            AudioClip grabS = shovel != null ? shovel.grabSFX : null, dropS = shovel != null ? shovel.dropSFX : null, pocketS = shovel != null ? shovel.pocketSFX : null;
            AudioClip reel = vs != null ? vs.reelUp : null, swing = vs != null ? vs.swing : null;
            if (grabS == null || dropS == null || pocketS == null || reel == null || swing == null)
            {
                var byName = new Dictionary<string, AudioClip>();
                foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>()) if (c != null && !byName.ContainsKey(c.name)) byName[c.name] = c;
                AudioClip N(string n) => byName.TryGetValue(n, out var c) ? c : null;
                grabS = grabS ?? N("GrabShovel"); dropS = dropS ?? N("DropShovel"); pocketS = pocketS ?? N("PocketShovel");
                reel = reel ?? N("ShovelReelUp"); swing = swing ?? N("ShovelSwing");
            }
            if (AxeItem != null)
            {
                AxeItem.grabSFX = grabS; AxeItem.dropSFX = dropS; AxeItem.pocketSFX = pocketS;
                if (shovel != null) { AxeItem.grabAnim = shovel.grabAnim; AxeItem.twoHandedAnimation = shovel.twoHandedAnimation; }
            }
            foreach (var it in sor.allItemsList.itemsList) if (it != null && it != AxeItem && IsAxe(it)) EnsureAxe(it, null);
            var roots = new List<GameObject>();
            foreach (var it in new[] { RifleItem, RevolverItemDef, AxeItem }) if (it != null && it.spawnPrefab != null) roots.Add(it.spawnPrefab);
            foreach (var g in Object.FindObjectsOfType<GrabbableObject>()) if (g.itemProperties == RifleItem || g.itemProperties == RevolverItemDef || g.itemProperties == AxeItem) roots.Add(g.gameObject);
            foreach (var go in roots)
            {
                var m = go.GetComponent<M4Item>();
                if (m != null && rico != null && m.gunBulletsRicochetAudio != null) m.gunBulletsRicochetAudio.clip = rico;
                var r = go.GetComponent<RevolverItem>();
                if (r != null && rico != null && r.gunBulletsRicochetAudio != null) r.gunBulletsRicochetAudio.clip = rico;
                var ax = go.GetComponent<Shovel>();
                if (ax != null) { if (reel != null) ax.reelUp = reel; if (swing != null) ax.swing = swing; }
            }
            if (!animFilled && LocalAnim != null && OtherAnim != null && sor.localClientAnimatorController != null && sor.otherClientsAnimatorController != null)
            {
                LocalAnim = GameClips(LocalAnim, sor.localClientAnimatorController);
                OtherAnim = GameClips(OtherAnim, sor.otherClientsAnimatorController);
                animFilled = true;
            }
            LethalFlowPlugin.Log.LogInfo($"Sturmgewehr: Spiel-Teile übernommen (Schrotflinte {shotgun != null}, Schlüssel {key != null}, Schaufel {(shovel != null ? shovel.itemName : "nein")}, Munition {ammo != null}; Axt: greifen {grabS?.name ?? "-"}, ablegen {dropS?.name ?? "-"}, ausholen {reel?.name ?? "-"}, schwingen {swing?.name ?? "-"}, Haltung {AxeItem?.grabAnim}).");
        }

        // 1.2.0c: Nachtest 23.11.: Die Axt-Töne waren nach dem Laden wieder leer, obwohl sie beim Start gesetzt wurden.
        // Darum prüft die Axt selbst beim Erscheinen und vor jedem Schlag, ob ihre Spiel-Töne noch da sind, und holt sie sonst neu.
        private static bool axeLogged;
        // Auch Kopien der Axt (z. B. Fundstücke "LFFundAxe", vor dem Laden geklont) – erkannt am Namen "Axe".
        private static bool IsAxe(Item it) => it != null && (it == AxeItem || (it.itemName == "Axe" && it.spawnPrefab != null && it.spawnPrefab.GetComponent<Shovel>() != null));
        private static void AxeStart(GrabbableObject __instance) { if (__instance != null && IsAxe(__instance.itemProperties)) EnsureAxe(__instance.itemProperties, __instance as Shovel); }
        private static void AxeUse(Shovel __instance) { if (__instance != null && IsAxe(__instance.itemProperties)) EnsureAxe(__instance.itemProperties, __instance); }

        private static void EnsureAxe(Item item, Shovel axe)
        {
            if (item == null) return;
            bool itemOk = item.grabSFX != null && item.dropSFX != null;
            bool axeOk = axe == null || (axe.reelUp != null && axe.swing != null);
            if (itemOk && axeOk) return;
            Shovel src = null; Item srcItem = null;
            var sor = StartOfRound.Instance;
            if (sor != null && sor.allItemsList != null)
                foreach (var it in sor.allItemsList.itemsList)
                {
                    if (it == null || IsAxe(it) || it.spawnPrefab == null || it.itemName != "Shovel") continue;
                    var sh = it.spawnPrefab.GetComponent<Shovel>();
                    if (sh != null && sh.swing != null && sh.reelUp != null) { src = sh; srcItem = it; break; }
                }
            AudioClip grabS = srcItem?.grabSFX, dropS = srcItem?.dropSFX, pocketS = srcItem?.pocketSFX, reel = src?.reelUp, swing = src?.swing;
            if (grabS == null || dropS == null || reel == null || swing == null)
            {
                foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>())
                {
                    if (c == null) continue;
                    if (grabS == null && c.name == "GrabShovel") grabS = c;
                    else if (dropS == null && c.name == "DropShovel") dropS = c;
                    else if (pocketS == null && c.name == "PocketShovel") pocketS = c;
                    else if (reel == null && c.name == "ShovelReelUp") reel = c;
                    else if (swing == null && c.name == "ShovelSwing") swing = c;
                }
            }
            if (item.grabSFX == null) item.grabSFX = grabS;
            if (item.dropSFX == null) item.dropSFX = dropS;
            if (item.pocketSFX == null) item.pocketSFX = pocketS;
            if (axe != null) { if (axe.reelUp == null) axe.reelUp = reel; if (axe.swing == null) axe.swing = swing; }
            var pf = item.spawnPrefab != null ? item.spawnPrefab.GetComponent<Shovel>() : null;
            if (pf != null) { if (pf.reelUp == null) pf.reelUp = reel; if (pf.swing == null) pf.swing = swing; }
            if (!axeLogged)
            {
                axeLogged = true;
                LethalFlowPlugin.Log.LogInfo($"Sturmgewehr: Axt-Töne nachgeholt für {item.name} (Quelle {(src != null ? "Schaufel-Prefab" : "Clip-Namen")}; greifen {grabS?.name ?? "-"}, ablegen {dropS?.name ?? "-"}, ausholen {reel?.name ?? "-"}, schwingen {swing?.name ?? "-"}).");
            }
        }

        private static RuntimeAnimatorController GameClips(RuntimeAnimatorController piggy, RuntimeAnimatorController game)
        {
            var map = new Dictionary<string, AnimationClip>();
            foreach (var c in game.animationClips) if (c != null && !map.ContainsKey(c.name)) map[c.name] = c;
            var oc = new AnimatorOverrideController(piggy) { name = piggy.name + " (LethalFlow)" };
            var list = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            oc.GetOverrides(list);
            var miss = new List<string>();
            int hit = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var orig = list[i].Key;
                if (orig == null || OwnClips.Contains(orig.name)) continue;
                if (map.TryGetValue(orig.name, out var clip)) { list[i] = new KeyValuePair<AnimationClip, AnimationClip>(orig, clip); hit++; }
                else miss.Add(orig.name);
            }
            oc.ApplyOverrides(list);
            LethalFlowPlugin.Log.LogInfo($"Sturmgewehr: {piggy.name}: {hit} Spiel-Bewegungen übernommen" + (miss.Count > 0 ? ", ohne Gegenstück: " + string.Join(", ", miss) : "") + ".");
            return oc;
        }

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Sturmgewehr";
            riflePrice = c.Bind(S, "Preis Gewehr", 1000, "[Host] Preis im Laden (Terminal: buy rifle). -1 = nicht im Laden (Neustart).");
            magPrice = c.Bind(S, "Preis Magazin", 400, "[Host] Preis eines Magazins mit 30 Schuss (buy magazine). -1 = nicht im Laden (Neustart).");
            rifleRarity = c.Bind(S, "Gewehr als Fundstück", 10, "Wie oft das Gewehr als Schrott auf Monden liegt (0 = nie, Original 20). Neustart.");
            magRarity = c.Bind(S, "Magazin als Fundstück", 30, "Wie oft Magazine als Schrott liegen (0 = nie, Original 60). Neustart.");
            playerDmg = c.Bind(S, "Schaden an Spielern", 22, "[Host] Pro Treffer unter 10 m (weiter weg weniger).");
            monsterDmg = c.Bind(S, "Schaden an Monstern", 1, "[Host] Pro Treffer.");
            infinite = c.Bind(S, "Unendlich Munition", false, "[Host] Nachladen braucht kein Magazin.");
            ownAnim = c.Bind(S, "Eigene Gewehr-Animation", true, "An = Haltung, Schuss, Nachladen und Prüfen mit den M4-Bewegungen aus Piggys Mod (Spieler-Animator wird nur getauscht, solange das Gewehr in der Hand ist). Aus = Haltung der Schrotflinte. Neustart.");
            HostSync.Register("rifle.pdmg", () => playerDmg.Value, 22f);
            HostSync.Register("rifle.edmg", () => monsterDmg.Value, 1f);
            HostSync.Register("rifle.inf", () => infinite.Value ? 1f : 0f, 0f);
            // 0.47: Revolver, Patronen, Axt, eigener Abschnitt
            const string R = "Revolver und Axt";
            revPrice = c.Bind(R, "Preis Revolver", 550, "[Host] Preis im Laden (buy revolver). -1 = nicht im Laden (Neustart).");
            bulletPrice = c.Bind(R, "Preis Patrone", 30, "[Host] Preis einer Revolver-Patrone (buy bullet). -1 = nicht im Laden (Neustart).");
            axePrice = c.Bind(R, "Preis Axt", 45, "[Host] Preis der Axt (buy axe). -1 = nicht im Laden (Neustart).");
            revRarity = c.Bind(R, "Revolver als Fundstück", 10, "Wie oft der Revolver als Schrott liegt (0 = nie, Original 20). Neustart.");
            bulletRarity = c.Bind(R, "Patronen als Fundstück", 30, "Wie oft Patronen als Schrott liegen (0 = nie, Original 60). Neustart.");
            axeRarity = c.Bind(R, "Axt als Fundstück", 0, "Wie oft die Axt als Schrott liegt (0 = nie, wie im Original). Neustart.");
            revPlayerDmg = c.Bind(R, "Revolver Schaden an Spielern", 70, "[Host] Pro Treffer unter 10 m (weiter weg weniger).");
            revMonsterDmg = c.Bind(R, "Revolver Schaden an Monstern", 4, "[Host] Pro Treffer unter 3 m (weiter weg weniger).");
            HostSync.Register("rev.pdmg", () => revPlayerDmg.Value, 70f);
            HostSync.Register("rev.edmg", () => revMonsterDmg.Value, 4f);

            var path = Path.Combine(Path.GetDirectoryName(typeof(Rifle).Assembly.Location), "assets", "sturmgewehr");
            if (!File.Exists(path)) { LethalFlowPlugin.Log.LogWarning("Sturmgewehr: assets/sturmgewehr fehlt – Modul aus."); return; }
            var b = AssetBundle.LoadFromFile(path);
            RifleItem = b.LoadAsset<Item>("M4A1.asset");
            MagItem = b.LoadAsset<Item>("Magazine.asset");
            FireClip = b.LoadAsset<AudioClip>("M4Fire1.wav");
            LocalAnim = b.LoadAsset<RuntimeAnimatorController>("PlayerAnimator.controller");
            OtherAnim = b.LoadAsset<RuntimeAnimatorController>("OtherPlayerAnimator.controller");
            RevolverItemDef = b.LoadAsset<Item>("Revolver.asset");
            BulletItem = b.LoadAsset<Item>("RevolverAmmo.asset");
            AxeItem = b.LoadAsset<Item>("Axe.asset");
            if (RifleItem == null || MagItem == null) { LethalFlowPlugin.Log.LogWarning("Sturmgewehr: Items nicht im Bundle."); return; }
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "Start"), postfix: new HarmonyMethod(typeof(Rifle), nameof(ShotgunLook)));
            if (AxeItem != null)
            {
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GrabbableObject), "Start"), postfix: new HarmonyMethod(typeof(Rifle), nameof(AxeStart)));
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(Shovel), nameof(Shovel.ItemActivate)), prefix: new HarmonyMethod(typeof(Rifle), nameof(AxeUse)));
            }
            RifleItem.itemName = "Rifle";
            MagItem.itemName = "Magazine";
            RifleItem.toolTips = new[] { L.T("Schießen : [LMB]", "Shoot : [LMB]"), L.T("Nachladen : [R]", "Reload : [R]"), L.T("Munition prüfen : [Q]", "Check ammo : [Q]") };
            Add(RifleItem, riflePrice, "rifle.price", rifleRarity, L.T("M4A1-Sturmgewehr. Vollautomatisch, 30 Schuss pro Magazin. [R] nachladen, [Q] Munition prüfen.", "M4A1 assault rifle. Fully automatic, 30 rounds per magazine. [R] reload, [Q] check ammo."));
            Add(MagItem, magPrice, "rifle.mprice", magRarity, L.T("Magazin für das Sturmgewehr (30 Schuss).", "Magazine for the assault rifle (30 rounds)."));
            if (RevolverItemDef != null && BulletItem != null)
            {
                RevolverItemDef.itemName = "Revolver";
                BulletItem.itemName = "Bullet";
                RevolverItemDef.toolTips = new[] { L.T("Schießen : [LMB]", "Shoot : [LMB]"), L.T("Patrone laden : [E]", "Load bullet : [E]"), L.T("Trommel öffnen : [Q]", "Open cylinder : [Q]") };
                Add(RevolverItemDef, revPrice, "rev.price", revRarity, L.T("Revolver mit 6 Schuss. [Q] Trommel öffnen, [E] eine Patrone laden, [Q] schließen. Patronen kauft man einzeln (buy bullet).", "Revolver with 6 rounds. [Q] open cylinder, [E] load a bullet, [Q] close. Bullets are bought one by one (buy bullet)."));
                Add(BulletItem, bulletPrice, "rev.bprice", bulletRarity, L.T("Eine Revolver-Patrone.", "A revolver bullet."));
            }
            if (AxeItem != null)
            {
                AxeItem.itemName = "Axe";
                AxeItem.toolTips = new[] { L.T("Axt schwingen : [LMB]", "Swing axe : [LMB]") };
                Add(AxeItem, axePrice, "axe.price", axeRarity, L.T("Axt. Schlägt fester zu als die Schaufel.", "Axe. Hits harder than the shovel."));
            }

            // 0.68: im Reiter „Tasten“ umstellbar (vorher fest R)
            ReloadKey = Menu.FlowKeys.Register("gewehr-nachladen", "Sturmgewehr: nachladen", "Mit dem Sturmgewehr in der Hand.", "Gewehr", "<Keyboard>/r").Action;

            // Netz: Client → Host → alle anderen
            foreach (var name in new[] { "m4.shoot", "m4.reload", "rev.shoot", "rev.open", "rev.load" })
            {
                var n = name;
                Messages.OnHost(n, (sender, r) => { Read(r, out var id, out var shooter, out var pos, out var fwd); Relay(n + "c", id, shooter, pos, fwd); Dispatch(n, id, shooter, pos, fwd); });
                Messages.On(n + "c", r => { Read(r, out var id, out var shooter, out var pos, out var fwd); Dispatch(n, id, shooter, pos, fwd); });
            }

            HostSync.OnSynced += Prices;
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GameNetworkManager), "Start"), postfix: new HarmonyMethod(typeof(Rifle), nameof(CopyShotgunPose)));
            LethalFlowPlugin.Log.LogInfo($"Sturmgewehr: aktiv ({shop.Count} Items: {string.Join(", ", shop.ConvertAll(e => e.item.itemName))}; {(OwnAnim ? "M4-Animator" : "Schrotflinten-Haltung")}).");
        }

        private static void Add(Item item, BepInEx.Configuration.ConfigEntry<int> price, string key, BepInEx.Configuration.ConfigEntry<int> rarity, string info)
        {
            var e = new ShopEntry { item = item, price = price, key = key };
            HostSync.Register(key, () => e.price.Value, price.Value);
            LethalLib.Modules.NetworkPrefabs.RegisterNetworkPrefab(item.spawnPrefab);
            Utilities.FixMixerGroups(item.spawnPrefab);
            Items.RegisterItem(item);
            if (price.Value >= 0) { Items.RegisterShopItem(item, null, null, Info(item.itemName, info), price.Value); shop.Add(e); }
            if (rarity.Value > 0) Items.RegisterScrap(item, rarity.Value, Levels.LevelTypes.All);
        }

        // Nachricht eines anderen Spielers auf das passende Item anwenden (eigene Aktionen liefen schon lokal)
        private static void Dispatch(string kind, ulong id, int shooter, Vector3 pos, Vector3 fwd)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me != null && (int)me.playerClientId == shooter) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no) || no == null) return;
            var m4 = no.GetComponent<M4Item>();
            if (m4 != null) { if (kind == "m4.shoot") m4.ShootGun(pos, fwd); else if (kind == "m4.reload") m4.StartCoroutine(m4.ReloadGunAnimation()); return; }
            var rev = no.GetComponent<LethalFlow.Ext.Piggy.RevolverItem>();
            if (rev != null) rev.Remote(kind, pos, fwd);
        }

        // Haltung wie die Vanilla-Schrotflinte (der Piggy-Animator ist für ältere Spielversionen gebaut)
        private static void CopyShotgunPose()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || RifleItem == null || OwnAnim) return;
            foreach (var p in nm.NetworkConfig.Prefabs.Prefabs)
            {
                var it = p.Prefab != null ? p.Prefab.GetComponent<ShotgunItem>()?.itemProperties : null;
                if (it == null) continue;
                RifleItem.grabAnim = it.grabAnim;
                RifleItem.twoHandedAnimation = it.twoHandedAnimation;
                LethalFlowPlugin.Log.LogInfo($"Sturmgewehr: Haltung '{it.grabAnim}' von der Schrotflinte.");
                return;
            }
        }

        private static void Prices()
        {
            try
            {
                foreach (var e in shop) Items.UpdateShopItemPrice(e.item, Mathf.Max(0, Mathf.RoundToInt(HostSync.Get(e.key))));
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Sturmgewehr Preise: " + e.Message); }
        }

        // ---------- 0.58: FPS-schonendes Schießen (gemeinsam für Gewehr und Revolver) ----------
        internal const float Range = 200f;                       // statt unendlich weit casten
        private static readonly HashSet<EnemyAI> hitOnce = new HashSet<EnemyAI>();
        private static readonly RaycastHit[] enemyHits = new RaycastHit[35];
        private static readonly IComparer<RaycastHit> byDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        /// <summary>Ein Schuss auf Monster, jedes höchstens einmal, nächster Treffer zuerst.
        /// 1.7.2: Steht die Kamera schon im Trefferbereich (Hund: bis etwa 4 m), meldet der Kugelstrahl Abstand 0 ohne Trefferpunkt.
        /// Solche Treffer fielen früher weg, der Schuss ging daneben. Jetzt zählen sie als Treffer aus nächster Nähe, wenn man auf das Monster zielt.</summary>
        internal static void HitEnemies(Transform cam, GameNetcodeStuff.PlayerControllerB shooter, EnemyAI holder, System.Func<float, int> force)
        {
            int n = Physics.SphereCastNonAlloc(new Ray(cam.position, cam.forward), 0.25f, enemyHits, Range, 524288, QueryTriggerInteraction.Collide);
            System.Array.Sort(enemyHits, 0, n, byDistance);
            hitOnce.Clear();
            for (int i = 0; i < n; i++)
            {
                var hit = enemyHits[i];
                if (!hit.transform.TryGetComponent<EnemyAICollisionDetect>(out var det)) continue;
                var enemy = det.mainScript;
                if (enemy == null || enemy == holder || hitOnce.Contains(enemy) || clingHits.Contains(enemy)) continue;
                bool inside = hit.distance == 0f;
                if (inside ? !AimedAt(cam, enemy, hit.collider) : Blocked(cam.position, hit.point, enemy)) continue;
                float d = inside ? 0f : Vector3.Distance(cam.position, hit.point);
                if (((IHittable)det).Hit(force(d), cam.forward, shooter, true)) hitOnce.Add(enemy);
            }
        }

        // Saßen bei diesem Schuss am Schützen und haben ihren Schaden schon von HitClinging. Sie lassen beim Treffer sofort los,
        // clingingToPlayer ist danach leer. Darum merken, sonst trifft HitEnemies sie noch einmal.
        private static readonly HashSet<EnemyAI> clingHits = new HashSet<EnemyAI>();
        private static bool Clinging(EnemyAI e, GameNetcodeStuff.PlayerControllerB p) =>
            (e is CentipedeAI c && c.clingingToPlayer == p) || (e is FlowerSnakeEnemy f && f.clingingToPlayer == p);

        private static bool AimedAt(Transform cam, EnemyAI e, Collider col) =>
            AimedAt(cam, e, col.bounds.center) || AimedAt(cam, e, e.transform.position + Vector3.up * 0.5f) || (e.eye != null && AimedAt(cam, e, e.eye.position));

        // Höchstens 35 Grad neben dem Punkt, oder bis 60 Grad und 1 m an ihm vorbei, und keine Wand dazwischen.
        private static bool AimedAt(Transform cam, EnemyAI e, Vector3 point)
        {
            var to = point - cam.position;
            float ahead = Vector3.Dot(to, cam.forward);
            if (ahead <= 0f) return false;
            float angle = Vector3.Angle(cam.forward, to);
            if (angle > 60f || angle > 35f && (to - cam.forward * ahead).sqrMagnitude > 1f) return false;
            return !Blocked(cam.position, point, e);
        }

        private static bool Blocked(Vector3 from, Vector3 to, EnemyAI e) =>
            Physics.Linecast(from, to, out var wall, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(e.transform);

        private static float noiseUntil;

        /// <summary>Hundertfüßer/Tulpenschlange am Schützen treffen: Liste der gespawnten Monster statt FindObjectsByType (Szenen-Scan pro Schuss).</summary>
        internal static void HitClinging(GameNetcodeStuff.PlayerControllerB p, int force)
        {
            clingHits.Clear();
            var rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return;
            var l = rm.SpawnedEnemies;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                var e = l[i];
                if (e == null || e.isEnemyDead) continue;
                if (!Clinging(e, p)) continue;
                clingHits.Add(e);
                e.HitEnemy(force, p, true);
            }
        }

        /// <summary>Lärm für Monster höchstens alle 0,25 s melden (Dauerfeuer = 14 Schuss/s, jeder Aufruf prüft alle Monster).</summary>
        internal static void Noise(Vector3 pos, float range, float loud)
        {
            if (Time.time < noiseUntil) return;
            noiseUntil = Time.time + 0.25f;
            var rm = RoundManager.Instance;
            if (rm != null) rm.PlayAudibleNoise(pos, range, loud);
        }

        internal static void Send(string name, ulong id, int shooter, Vector3 pos, Vector3 fwd)
        {
            if (HostSync.IsHost) { Relay(name + "c", id, shooter, pos, fwd); return; }
            Messages.SendToHost(name, 64, w => Write(w, id, shooter, pos, fwd));
        }

        private static void Relay(string name, ulong id, int shooter, Vector3 pos, Vector3 fwd) =>
            Messages.SendToClients(name, 64, w => Write(w, id, shooter, pos, fwd));

        private static void Write(FastBufferWriter w, ulong id, int shooter, Vector3 pos, Vector3 fwd)
        { w.WriteValueSafe(id); w.WriteValueSafe(shooter); w.WriteValueSafe(pos); w.WriteValueSafe(fwd); }

        private static void Read(FastBufferReader r, out ulong id, out int shooter, out Vector3 pos, out Vector3 fwd)
        { r.ReadValueSafe(out id); r.ReadValueSafe(out shooter); r.ReadValueSafe(out pos); r.ReadValueSafe(out fwd); }

        private static TerminalNode Info(string name, string text)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            Object.DontDestroyOnLoad(node);
            node.clearPreviousText = true;
            node.name = name + "InfoNode";
            node.displayText = text + "\n\n";
            return node;
        }

        // ---------- Spieler-Animator (wie Piggy, aber der vorherige Controller wird gemerkt, nicht der Vanilla-Standard) ----------
        private static readonly System.Collections.Generic.Dictionary<GameNetcodeStuff.PlayerControllerB, RuntimeAnimatorController> saved = new Dictionary<GameNetcodeStuff.PlayerControllerB, RuntimeAnimatorController>();

        internal static void SwapAnim(GameNetcodeStuff.PlayerControllerB p, bool on, bool force = false)
        {
            if ((!OwnAnim && !(force && LocalAnim != null && OtherAnim != null)) || p == null || p.playerBodyAnimator == null) return;
            var a = p.playerBodyAnimator;
            var cur = a.runtimeAnimatorController;
            if (on)
            {
                if (cur == LocalAnim || cur == OtherAnim) return;
                saved[p] = cur;
                Replace(a, p == GameNetworkManager.Instance.localPlayerController ? LocalAnim : OtherAnim);
            }
            else
            {
                if (cur != LocalAnim && cur != OtherAnim) return;
                if (!saved.TryGetValue(p, out var back) || back == null)
                    back = p == GameNetworkManager.Instance.localPlayerController ? StartOfRound.Instance.localClientAnimatorController : StartOfRound.Instance.otherClientsAnimatorController;
                saved.Remove(p);
                Replace(a, back);
            }
        }

        private static void Replace(Animator a, RuntimeAnimatorController c)
        {
            bool crouch = a.GetBool("crouching"), jump = a.GetBool("Jumping"), walk = a.GetBool("Walking"), sprint = a.GetBool("Sprinting");
            var st = a.GetCurrentAnimatorStateInfo(0);
            a.runtimeAnimatorController = c;
            try { a.Play(st.fullPathHash, 0, st.normalizedTime); } catch { }
            a.SetBool("crouching", crouch); a.SetBool("Jumping", jump); a.SetBool("Walking", walk); a.SetBool("Sprinting", sprint);
        }

    }
}

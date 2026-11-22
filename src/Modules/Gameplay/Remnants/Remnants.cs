// Gameplay-Modul: Fundstücke und Leichen (0.21.0, ersetzt Remnants 1.4.4 von KawaiiBone).
// Wie im Original: Shop-Items liegen als Scrap auf den Monden (mit halbleerem Akku), manchmal liegt daneben die Leiche
// einer früheren Crew. Die Leichen-Modelle kommen aus dem Asset-Bundle des Originals (assets/remnants).
//
// Anders als im Original (eigene Korrekturen und Ideen):
// 1. Feste Netzwerk-IDs aus "LethalFlow.Fund." + Name (LethalLib rechnet sie aus der aufrufenden Assembly, wie beim Shop-Bug).
// 2. Fundstücke und Leichen hängen direkt in der Vanilla-Scrap-Synchronisierung (waitForScrapToSpawnToSync):
//    eine Synchronisierung, richtige Rundenend-Statistik ohne eigenen Zähler.
// 3. Eigener Zufall aus dem Karten-Seed (das Original zog aus AnomalyRandom und verschob damit den Vanilla-Zufall).
// 4. Keine Suche über alle Objekte im Spiel beim Landen (Original: 21 ms laut LagProbe).
// 5. Leichen liegen flach und werden nach dem Fallen ruhig gestellt (Original: zufällige Drehung, Zappeln).
// 6. Leichen tragen alle Anzüge (auch More-Suits-Anzüge) und auf Wunsch MoreCompany-Cosmetics.
// 7. Config auf 17 deutsche Einträge gekürzt (Original: 70).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Remnants
{
    internal static class Remnants
    {
        internal static ConfigEntry<int> CfgMin, CfgMax, CfgDup, CfgBatMin, CfgBatMax, CfgValMin, CfgValMax, CfgBodyValMin, CfgBodyValMax, CfgOnBodyMin, CfgOnBodyMax, CfgFavChance, CfgCosmetics;
        internal static ConfigEntry<float> CfgRiskMod, CfgBodyChance, CfgBodyRisk;
        internal static ConfigEntry<string> CfgBanned, CfgFavSuits, CfgUtilityBanned;
        internal static ConfigEntry<bool> CfgBodies;

        private static readonly string[] Risk = { "Safe", "D", "C", "B", "A", "S", "S+", "S++", "S+++" };
        private const float SpawnBalance = 0.55f;

        // Kopien der Shop-Items als Scrap
        internal static readonly List<Item> Items = new List<Item>();
        private static readonly HashSet<Item> itemSet = new HashSet<Item>();
        private static readonly HashSet<string> utilityBanned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Leichen: Name des Prefabs -> Item
        internal static readonly Dictionary<string, Item> Bodies = new Dictionary<string, Item>();
        private static bool created;

        private static readonly AccessTools.FieldRef<NetworkObject, uint> globalHash = AccessTools.FieldRefAccess<NetworkObject, uint>("GlobalObjectIdHash");

        internal static void Install()
        {
            const string S = "Fundstücke";
            CfgMin = LethalFlowPlugin.Cfg.Bind(S, "Fundstücke pro Mond min", 3, "[Host] Shop-Items, die als Fundstück im Gebäude liegen (vor Gefahren-Faktor).");
            CfgMax = LethalFlowPlugin.Cfg.Bind(S, "Fundstücke pro Mond max", 8, "[Host]");
            CfgRiskMod = LethalFlowPlugin.Cfg.Bind(S, "Gefahren-Faktor", 1f, "[Host] Gefährlichere Monde haben mehr Fundstücke. 0 = überall gleich viele.");
            CfgDup = LethalFlowPlugin.Cfg.Bind(S, "Höchstens gleiche", 4, "[Host] Wie oft dasselbe Item höchstens auf einem Mond liegt.");
            CfgBatMin = LethalFlowPlugin.Cfg.Bind(S, "Akku min %", 20, "[Host]");
            CfgBatMax = LethalFlowPlugin.Cfg.Bind(S, "Akku max %", 90, "[Host]");
            CfgValMin = LethalFlowPlugin.Cfg.Bind(S, "Wert min % vom Shop-Preis", 5, "[Host] Verkaufswert eines Fundstücks.");
            CfgValMax = LethalFlowPlugin.Cfg.Bind(S, "Wert max % vom Shop-Preis", 20, "[Host]");
            CfgBanned = LethalFlowPlugin.Cfg.Bind(S, "Keine Fundstücke", "Clipboard,StickyNote,Binoculars,MapDevice,Key,Error", "Items, die nie als Fundstück liegen (Komma-Liste, Name oder Anzeigename). Alle Spieler gleich lassen.");
            CfgUtilityBanned = LethalFlowPlugin.Cfg.Bind(S, "Nicht in den Gürtelplatz", "Shovel", "Fundstücke, die nicht in den Gürtel-/Helmplatz dürfen (Komma-Liste).");
            const string L = "Leichen";
            CfgBodies = LethalFlowPlugin.Cfg.Bind(L, "Leichen", true, "[Host] Leichen früherer Crews neben Fundstücken.");
            CfgBodyChance = LethalFlowPlugin.Cfg.Bind(L, "Leichen-Chance %", 2f, "[Host] Chance pro Fundstück-Gruppe, wird mit der Gefahrenstufe multipliziert.");
            CfgBodyRisk = LethalFlowPlugin.Cfg.Bind(L, "Faktor pro Gefahrenstufe", 1.2f, "[Host]");
            CfgBodyValMin = LethalFlowPlugin.Cfg.Bind(L, "Wert min", 8, "[Host]");
            CfgBodyValMax = LethalFlowPlugin.Cfg.Bind(L, "Wert max", 25, "[Host]");
            CfgOnBodyMin = LethalFlowPlugin.Cfg.Bind(L, "Fundstücke bei der Leiche min", 1, "[Host]");
            CfgOnBodyMax = LethalFlowPlugin.Cfg.Bind(L, "Fundstücke bei der Leiche max", 4, "[Host]");
            CfgFavSuits = LethalFlowPlugin.Cfg.Bind(L, "Lieblings-Anzüge", "", "[Host] Diese Anzüge tragen Leichen öfter (Komma-Liste). Sonst ein zufälliger aus allen Anzügen.");
            CfgFavChance = LethalFlowPlugin.Cfg.Bind(L, "Lieblings-Anzug Chance %", 25, "[Host]");
            CfgCosmetics = LethalFlowPlugin.Cfg.Bind(L, "Cosmetics höchstens", 2, "[Host] So viele MoreCompany-Cosmetics trägt eine Leiche höchstens. 0 = keine.");

            foreach (var s in CfgUtilityBanned.Value.Split(',')) if (s.Trim().Length > 0) utilityBanned.Add(s.Trim());

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(MenuManager), "Start"), postfix: new HarmonyMethod(typeof(Remnants), nameof(Create)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Awake"), postfix: new HarmonyMethod(typeof(Remnants), nameof(AddToItemList)));
            h.Patch(AccessTools.Method(typeof(RoundManager), "waitForScrapToSpawnToSync"), prefix: new HarmonyMethod(typeof(Remnants), nameof(BeforeScrapSync)));
            // Gürteltasche und Gürtelplatz nehmen Fundstücke wie Shop-Items
            var bagT = new HarmonyMethod(typeof(Remnants), nameof(BagTranspiler));
            h.Patch(AccessTools.Method(typeof(BeltBagItem), "ItemInteractLeftRight"), transpiler: bagT);
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "FirstEmptyItemSlot"), transpiler: new HarmonyMethod(typeof(Remnants), nameof(SlotTranspiler)));
            RemnantBody.InstallNet();
            LethalFlowPlugin.Log.LogInfo("Fundstücke: aktiv.");
        }

        // ---------- Anmelden (einmal im Hauptmenü, vor dem ersten Hosten/Beitreten) ----------
        private static void Create()
        {
            if (created) return;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            created = true;
            try { CreateItems(nm); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Fundstücke: Items nicht angemeldet: " + e); }
            // Leichen immer anmelden (auch wenn der Host sie abschaltet): Netzwerk-Prefabs müssen bei allen gleich sein
            try { CreateBodies(nm); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Fundstücke: Leichen nicht geladen: " + e); }
        }

        private static void CreateItems(NetworkManager nm)
        {
            var banned = new HashSet<string>(CfgBanned.Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>();
            var originals = new List<Item>();
            foreach (var p in nm.NetworkConfig.Prefabs.Prefabs.ToList())
            {
                var go = p.Prefab;
                var item = go != null ? go.GetComponent<GrabbableObject>()?.itemProperties : null;
                if (item == null || item.isScrap || item.spawnPrefab == null || item.spawnPrefab.GetComponent<NetworkObject>() == null) continue;
                if (banned.Contains(item.name) || banned.Contains(item.itemName) || !seen.Add(item.itemName)) continue;
                if (Price(item) < 1) continue;
                originals.Add(item);
            }
            originals.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); // gleiche Reihenfolge auf allen PCs

            foreach (var orig in originals)
            {
                int price = Price(orig);
                string name = "LFFund" + orig.name;
                var prefab = PrefabUtils.ClonePrefab(orig.spawnPrefab, name);
                prefab.AddComponent<Shop.Unflagger>();
                Object.DontDestroyOnLoad(prefab);
                globalHash(prefab.GetComponent<NetworkObject>()) = StableHash("LethalFlow.Fund." + orig.name);

                var item = Object.Instantiate(orig);
                Object.DontDestroyOnLoad(item);
                item.name = name;
                item.isScrap = true;
                item.itemSpawnsOnGround = true;
                item.minValue = Mathf.Max(1, price * CfgValMin.Value / 100);
                item.maxValue = Mathf.Max(item.minValue + 1, price * CfgValMax.Value / 100);
                item.spawnPrefab = prefab;
                var g = prefab.GetComponent<GrabbableObject>();
                if (g != null) { g.itemProperties = item; g.isInFactory = true; }
                if (prefab.GetComponentInChildren<ScanNodeProperties>() == null && LethalLib.Modules.Items.scanNodePrefab != null)
                {
                    var sn = Object.Instantiate(LethalLib.Modules.Items.scanNodePrefab, prefab.transform);
                    sn.name = "ScanNode";
                    sn.transform.localPosition = Vector3.zero;
                    sn.GetComponent<ScanNodeProperties>().headerText = item.itemName;
                }
                try { Utilities.FixMixerGroups(prefab); } catch { }
                nm.AddNetworkPrefab(prefab);
                Items.Add(item);
                itemSet.Add(item);
                prices[item] = price;
            }
            LethalFlowPlugin.Log.LogInfo($"Fundstücke: {Items.Count} Shop-Items als Fundstück angemeldet: {string.Join(", ", Items.Select(i => i.itemName))}.");
        }

        private static int Price(Item item)
        {
            var shop = LethalLib.Modules.Items.shopItems.FirstOrDefault(s => s.origItem != null && s.origItem.itemName == item.itemName);
            return shop != null ? shop.price : item.creditsWorth;
        }

        private static void CreateBodies(NetworkManager nm)
        {
            string dir = Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location);
            string path = Path.Combine(dir, "assets", "remnants");
            if (!File.Exists(path)) path = Path.Combine(dir, "remnants");
            if (!File.Exists(path)) { LethalFlowPlugin.Log.LogWarning("Fundstücke: assets/remnants fehlt – keine Leichen."); return; }
            var bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null) { LethalFlowPlugin.Log.LogError("Fundstücke: assets/remnants nicht lesbar."); return; }

            // Symbol und Töne einmal im Menü suchen (nicht beim Landen)
            Sprite icon = null;
            foreach (var p in nm.NetworkConfig.Prefabs.Prefabs)
            {
                var it = p.Prefab != null ? p.Prefab.GetComponent<GrabbableObject>()?.itemProperties : null;
                if (it == null || !it.isScrap || it.itemIcon == null) continue;
                if (icon == null || it.itemIcon.name == "ScrapItemIcon2") icon = it.itemIcon;
                if (icon.name == "ScrapItemIcon2") break;
            }
            AudioClip drop = null, grab = null;
            foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if (c.name == "BodyCollision2") drop = c;
                else if (c.name == "StartJump") grab = c;
            }

            foreach (var n in new[] { "DefaultBodyItem", "HeadBurstBodyItem", "CoilBodyItem", "WebbedBodyItem" })
            {
                var item = bundle.LoadAsset<Item>(n + ".asset");
                if (item == null || item.spawnPrefab == null) { LethalFlowPlugin.Log.LogWarning("Fundstücke: " + n + " fehlt im Bundle."); continue; }
                if (icon != null) item.itemIcon = icon;
                if (drop != null) item.dropSFX = drop;
                if (grab != null) item.grabSFX = grab;
                item.saveItemVariable = true;
                var body = item.spawnPrefab.AddComponent<RemnantBody>();
                body.itemProperties = item;
                body.grabbable = true;
                body.grabbableToEnemies = true;
                body.isInFactory = true;
                nm.AddNetworkPrefab(item.spawnPrefab);
                Bodies[item.spawnPrefab.name] = item;
            }
            LethalFlowPlugin.Log.LogInfo($"Fundstücke: {Bodies.Count} Leichen-Arten geladen ({string.Join(", ", Bodies.Keys)}).");
        }

        private static void AddToItemList(StartOfRound __instance)
        {
            var list = __instance.allItemsList.itemsList;
            foreach (var i in Items) if (!list.Contains(i)) list.Add(i);
            foreach (var i in Bodies.Values) if (!list.Contains(i)) list.Add(i);
        }

        internal static bool IsRemnant(Item item) => item != null && itemSet.Contains(item);

        // ---------- Spawnen (Host, kurz vor der Vanilla-Scrap-Synchronisierung) ----------
        private static void BeforeScrapSync(RoundManager __instance, ref NetworkObjectReference[] spawnedScrap, ref int[] scrapValues)
        {
            try
            {
                if (!__instance.IsServer || StartOfRound.Instance == null) return;
                var refs = new List<NetworkObjectReference>(spawnedScrap ?? new NetworkObjectReference[0]);
                var vals = new List<int>(scrapValues ?? new int[0]);
                int before = refs.Count;
                try { Story.LeftBehind.HostSpawn(__instance, refs, vals); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Der Zurückgelassene: " + e); }   // 0.78
                if (Items.Count > 0 && !(Skills.Skills.Active && !Skills.Skills.Has("CRW-2")))   // 0.71 Skill "Spuren früherer Crews"
                    Spawn(__instance, refs, vals);
                if (refs.Count == before) return;
                spawnedScrap = refs.ToArray();
                scrapValues = vals.ToArray();
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Fundstücke: Spawnen fehlgeschlagen: " + e); }
        }

        private static void Spawn(RoundManager rm, List<NetworkObjectReference> refs, List<int> vals)
        {
            var level = rm.currentLevel;
            if (level == null || rm.insideAINodes == null || rm.insideAINodes.Length == 0) return;
            var rnd = new System.Random(StartOfRound.Instance.randomMapSeed + 7349);
            int risk = Mathf.Clamp(Array.IndexOf(Risk, level.riskLevel), 0, Risk.Length);

            int min = Mathf.Max(0, CfgMin.Value), max = Mathf.Max(min, CfgMax.Value);
            float mod = CfgRiskMod.Value > 0f ? risk * SpawnBalance * CfgRiskMod.Value : 1f;
            int count = (int)(rnd.Next(min, max + 1) * rm.scrapAmountMultiplier * mod);

            // Topf: jedes Item höchstens "Höchstens gleiche" mal, seltener je teurer (wie im Original)
            var pot = new List<KeyValuePair<Item, int>>();
            for (int d = 0; d < Mathf.Max(1, CfgDup.Value); d++)
                foreach (var it in Items) pot.Add(new KeyValuePair<Item, int>(it, Weight(it)));
            int potSum = pot.Sum(x => x.Value);

            float bodyChance = CfgBodies.Value && Bodies.Count > 0 ? CfgBodyChance.Value * (Mathf.Approximately(CfgBodyRisk.Value, 0f) ? 1f : risk * CfgBodyRisk.Value) : 0f;
            int onBodyMin = Mathf.Max(1, CfgOnBodyMin.Value), onBodyMax = Mathf.Max(onBodyMin, CfgOnBodyMax.Value);
            var bodySpots = new List<Vector3>();
            int aroundBody = 0, total = 0, n = 0;
            Vector3 last = Vector3.zero;

            for (int i = 0; i < count && pot.Count > 0 && potSum > 0; i++)
            {
                int pick = rnd.Next(potSum), acc0 = 0, idx = pot.Count - 1;
                for (int j = 0; j < pot.Count; j++) { acc0 += pot[j].Value; if (acc0 > pick) { idx = j; break; } }
                var item = pot[idx].Key;
                potSum -= pot[idx].Value;
                pot.RemoveAt(idx);
                Vector3 pos;
                bool fresh;
                if (aroundBody > 0 && bodySpots.Count > 0 && Near(bodySpots[bodySpots.Count - 1], rnd, out pos)) { aroundBody--; fresh = false; }
                else
                {
                    var node = rm.insideAINodes[rnd.Next(rm.insideAINodes.Length)];
                    pos = rm.GetRandomNavMeshPositionInBoxPredictable(node.transform.position, 8f, rm.navHit, rnd, -1, 1f);
                    fresh = true;
                    aroundBody = 0;
                }
                if (fresh && rnd.Next(100) < bodyChance)
                {
                    aroundBody = rnd.Next(onBodyMin, onBodyMax + 1) - 1;
                    bodySpots.Add(pos);
                }
                var go = Object.Instantiate(item.spawnPrefab, pos, Quaternion.identity, rm.spawnedScrapContainer);
                var no = go.GetComponent<NetworkObject>();
                no.Spawn(false);
                int val = (int)(rnd.Next(item.minValue, item.maxValue) * rm.scrapAmountMultiplier);
                var g = go.GetComponent<GrabbableObject>();
                if (g != null && item.requiresBattery && g.insertedBattery != null)
                {
                    int lo = Mathf.Clamp(CfgBatMin.Value, 0, 100), hi = Mathf.Clamp(CfgBatMax.Value, lo, 100);
                    g.SyncBatteryServerRpc(rnd.Next(lo, hi + 1));
                }
                refs.Add(no);
                vals.Add(val);
                total += val;
                n++;
            }

            int bodies = 0;
            if (bodySpots.Count > 0)
            {
                var kinds = BodyWeights(level);
                int sum = kinds.Sum(k => k.Value);
                foreach (var spot in bodySpots)
                {
                    if (sum <= 0) break;
                    if (!OnNavMesh(spot, out var p)) continue;
                    int r = rnd.Next(sum), acc = 0;
                    Item kind = kinds[0].Key;
                    foreach (var k in kinds) { acc += k.Value; if (acc > r) { kind = k.Key; break; } }
                    var rot = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                    var go = Object.Instantiate(kind.spawnPrefab, p, rot, rm.spawnedScrapContainer);
                    var no = go.GetComponent<NetworkObject>();
                    no.Spawn(false);
                    int lo = Mathf.Max(1, CfgBodyValMin.Value), hi = Mathf.Max(lo + 1, CfgBodyValMax.Value);
                    int val = (int)(rnd.Next(lo, hi) * rm.scrapAmountMultiplier);
                    go.GetComponent<RemnantBody>()?.HostPickLook(rnd);
                    refs.Add(no);
                    vals.Add(val);
                    bodies++;
                }
            }
            LethalFlowPlugin.Log.LogInfo($"Fundstücke: {n} Fundstücke (Wert {total}) und {bodies} Leichen auf {level.PlanetName} ({level.riskLevel}).");
        }

        // Seltenheit wie im Original: je teurer, desto seltener (1..100, ab 400 Credits am seltensten)
        private static readonly Dictionary<Item, int> prices = new Dictionary<Item, int>();
        private static int Weight(Item it)
        {
            int price = prices.TryGetValue(it, out var p) ? p : 100;
            float c = Mathf.Clamp(price, 1f, 400f);
            return Mathf.Clamp((int)Mathf.Abs(c / 400f * 100f - 100f), 1, 100);
        }

        // Leichen-Art nach den Innen-Monstern des Mondes (wie im Original)
        private static List<KeyValuePair<Item, int>> BodyWeights(SelectableLevel level)
        {
            var w = new Dictionary<string, int>();
            foreach (var e in level.Enemies)
            {
                if (e?.enemyType == null || e.enemyType.isOutsideEnemy) continue;
                string kind;
                switch (e.enemyType.enemyName)
                {
                    case "Spring": kind = "CoilHeadBody"; break;
                    case "Bunker Spider": kind = "WebbedBody"; break;
                    case "Girl": kind = "HeadBurstBody"; break;
                    default: kind = "DefaultBody"; break;
                }
                w[kind] = Math.Max(w.TryGetValue(kind, out var v) ? v : 0, Math.Max(1, e.rarity));
            }
            if (w.Count == 0) w["DefaultBody"] = 1;
            var list = new List<KeyValuePair<Item, int>>();
            foreach (var kv in w.OrderBy(k => k.Key, StringComparer.Ordinal))
                if (Bodies.TryGetValue(kv.Key, out var item)) list.Add(new KeyValuePair<Item, int>(item, kv.Value));
            if (list.Count == 0 && Bodies.Count > 0) list.Add(new KeyValuePair<Item, int>(Bodies.Values.First(), 1));
            return list;
        }

        private static bool Near(Vector3 start, System.Random rnd, out Vector3 pos)
        {
            pos = start;
            if (!NavMesh.SamplePosition(start, out _, 0.5f, -1)) return false;
            var off = new Vector3((float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f);
            if (NavMesh.SamplePosition(start + off, out var hit, 1f, -1)) pos = hit.position;
            return true;
        }

        private static bool OnNavMesh(Vector3 start, out Vector3 pos)
        {
            pos = start;
            if (!NavMesh.SamplePosition(start, out var hit, 6f, -1)) return false;
            pos = hit.position + Vector3.up * 0.6f;
            return true;
        }

        // ---------- Gürteltasche / Gürtelplatz: "isScrap" gilt für Fundstücke nicht ----------
        public static bool ScrapForBag(GrabbableObject g) =>
            g != null && g.itemProperties != null && g.itemProperties.isScrap && !IsRemnant(g.itemProperties);

        public static bool ScrapForSlot(GrabbableObject g) =>
            g != null && g.itemProperties != null && g.itemProperties.isScrap &&
            (!IsRemnant(g.itemProperties) || utilityBanned.Contains(g.itemProperties.itemName) || utilityBanned.Contains(g.itemProperties.name.Replace("LFFund", "")));

        private static IEnumerable<CodeInstruction> BagTranspiler(IEnumerable<CodeInstruction> code) => SwapIsScrap(code, nameof(ScrapForBag), "Gürteltasche");
        private static IEnumerable<CodeInstruction> SlotTranspiler(IEnumerable<CodeInstruction> code) => SwapIsScrap(code, nameof(ScrapForSlot), "Gürtelplatz");

        // Ersetzt "x.itemProperties.isScrap" durch "Remnants.ScrapForX(x)" (erste Stelle)
        private static IEnumerable<CodeInstruction> SwapIsScrap(IEnumerable<CodeInstruction> code, string helper, string what)
        {
            var list = code.ToList();
            var fProps = AccessTools.Field(typeof(GrabbableObject), "itemProperties");
            var fScrap = AccessTools.Field(typeof(Item), "isScrap");
            for (int i = 0; i < list.Count - 1; i++)
            {
                if (list[i].LoadsField(fProps) && list[i + 1].LoadsField(fScrap))
                {
                    list[i].opcode = OpCodes.Call;
                    list[i].operand = AccessTools.Method(typeof(Remnants), helper);
                    list[i + 1].opcode = OpCodes.Nop;
                    list[i + 1].operand = null;
                    return list;
                }
            }
            LethalFlowPlugin.Log.LogWarning($"Fundstücke: {what}-Stelle nicht gefunden, Fundstücke passen dort nicht hinein.");
            return list;
        }

        internal static uint StableHash(string s)
        {
            using (var md5 = MD5.Create()) return BitConverter.ToUInt32(md5.ComputeHash(Encoding.UTF8.GetBytes(s)), 0);
        }
    }
}

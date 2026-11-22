// Gameplay-Modul: Shop (Schrotflinte, Munition, Messer kaufbar)
// Ersetzt Buyable Shotgun 1.3.0, Buyable Shotgun Shells 1.3.0 (MegaPiggy) und Buyable Kitchen Knives 1.0.0 (IyeQ).
// Gleiche Items, gleiche Namen ("BuyableShotgun", "BuyableGunAmmo", "BuyableKnife"), gleiche Shop-Texte,
// Standardpreise = eure bisherige Config (700 / 20 / 5). Preise des HOSTS gelten für alle (Host-Sync).
//
// Repariert gegenüber den Originalen (eigene Korrekturen):
// 1. Netzwerk-ID: Die Originale berechnen die ID ihrer Item-Kopie aus Assembly.GetCallingAssembly(). Das liefert je
//    nach JIT mal "BuyableShotgunShells", mal "LethalLib" → Host und Client können verschiedene IDs haben
//    ("NetworkConfig mismatch" beim Joinen, Munition spawnt beim Client nicht; gesehen am 05.11. bei einem Mitspieler,
//    Hash 925576051 = LethalLib+BuyableGunAmmo). Jetzt: feste ID aus "LethalFlow.Shop." + Name.
// 2. Die Kopie wird direkt beim NetworkManager angemeldet, unabhängig davon, in welcher Reihenfolge
//    LethalLib und die Mod-Patches laufen.
// 3. Die Original-Items werden in der Netzwerk-Prefab-Liste gesucht statt über Resources.FindObjectsOfTypeAll.
// 4. Ein Modul und eine Host-Abfrage statt drei Mods mit drei eigenen Syncs.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using LethalFlow.Net;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Shop
    {
        private class Entry
        {
            public string source, cfgKey, info, itemName;
            public float defaultPrice;
            public Item clone;
        }

        private static readonly List<Entry> entries = new List<Entry>
        {
            new Entry { source = "Shotgun", cfgKey = "Preis Schrotflinte", defaultPrice = 700,
                info = "Nutcracker's Shotgun. Can hold 2 shells. Recommended to keep safety on while not using or it might shoot randomly." },
            new Entry { source = "GunAmmo", cfgKey = "Preis Munition", defaultPrice = 20, itemName = "Shells",
                info = "Ammo for the Nutcracker's Shotgun." },
            new Entry { source = "Knife", cfgKey = "Preis Messer", defaultPrice = 5,
                info = "Butler's knife. Only use it for safety purposes. Do not attempt to attack your colleagues." },
        };

        private static readonly AccessTools.FieldRef<NetworkObject, uint> globalHash = AccessTools.FieldRefAccess<NetworkObject, uint>("GlobalObjectIdHash");
        private static bool created;

        internal static void Install()
        {
            foreach (var e in entries)
            {
                var cfg = LethalFlowPlugin.Cfg.Bind("Shop", e.cfgKey, (int)e.defaultPrice, "[Host] Preis in Credits.");
                HostSync.Register("shop." + e.cfgKey, () => cfg.Value, e.defaultPrice);
            }
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GameNetworkManager), "Start"), postfix: new HarmonyMethod(typeof(Shop), nameof(CreateItems)));
            HostSync.OnSynced += ApplyPrices;
            LethalFlowPlugin.Log.LogInfo("Shop: aktiv (Schrotflinte, Munition, Messer).");
        }

        private static int Price(Entry e) => Mathf.Max(0, Mathf.RoundToInt(HostSync.Get("shop." + e.cfgKey)));

        public static void CreateItems()
        {
            if (created) return;
            var nm = NetworkManager.Singleton;
            if (nm == null) { LethalFlowPlugin.Log.LogError("Shop: kein NetworkManager – Shop-Items fehlen."); return; }
            created = true;

            // Original-Items aus der Netzwerk-Prefab-Liste holen (immer vorhanden, unabhängig von Ladezustand)
            var found = new Dictionary<string, Item>();
            foreach (var p in nm.NetworkConfig.Prefabs.Prefabs)
            {
                var item = p.Prefab != null ? p.Prefab.GetComponent<GrabbableObject>()?.itemProperties : null;
                if (item != null && item.spawnPrefab != null && !found.ContainsKey(item.name)) found[item.name] = item;
            }

            int ok = 0;
            foreach (var e in entries)
            {
                if (!found.TryGetValue(e.source, out var original)) { LethalFlowPlugin.Log.LogWarning($"Shop: Item '{e.source}' nicht gefunden – nicht im Shop."); continue; }
                string name = "Buyable" + original.name;

                var prefab = PrefabUtils.ClonePrefab(original.spawnPrefab, name);
                prefab.AddComponent<Unflagger>();
                UnityEngine.Object.DontDestroyOnLoad(prefab);
                globalHash(prefab.GetComponent<NetworkObject>()) = StableHash("LethalFlow.Shop." + name);

                var item = UnityEngine.Object.Instantiate(original);
                UnityEngine.Object.DontDestroyOnLoad(item);
                item.name = name;
                item.spawnPrefab = prefab;
                item.isScrap = false;
                item.creditsWorth = Price(e);
                if (e.itemName != null) item.itemName = e.itemName;
                prefab.GetComponent<GrabbableObject>().itemProperties = item;
                e.clone = item;

                nm.AddNetworkPrefab(prefab);
                Items.RegisterShopItem(item, null, null, InfoNode(e.source, e.info), item.creditsWorth);
                ok++;
            }
            LethalFlowPlugin.Log.LogInfo($"Shop: {ok}/{entries.Count} Items im Shop angemeldet (feste Netzwerk-IDs).");
        }

        private static void ApplyPrices()
        {
            foreach (var e in entries)
            {
                if (e.clone == null) continue;
                int price = Price(e);
                e.clone.creditsWorth = price;
                Items.UpdateShopItemPrice(e.clone, price);
            }
            LethalFlowPlugin.Log.LogInfo("Shop: Preise vom Host übernommen.");
        }

        private static TerminalNode InfoNode(string name, string text)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            UnityEngine.Object.DontDestroyOnLoad(node);
            node.clearPreviousText = true;
            node.name = name + "InfoNode";
            node.displayText = text + "\n\n";
            return node;
        }

        private static uint StableHash(string s)
        {
            using (var md5 = MD5.Create()) return BitConverter.ToUInt32(md5.ComputeHash(Encoding.UTF8.GetBytes(s)), 0);
        }

        // Wie im Original: gespawnte Kopien sollen nicht die HideAndDontSave-Flags der Vorlage erben.
        internal class Unflagger : MonoBehaviour
        {
            private void Awake() { gameObject.hideFlags = HideFlags.None; }
        }
    }
}

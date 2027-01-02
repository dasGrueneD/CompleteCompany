// Gameplay-Modul: Eigener Schrott (1.3.0). Anmelden der Items, Spawn auf den Monden, Einstellungen.
// Wie bei den Fundstücken: Die Items sind Kopien eines Vanilla-Schrott-Prefabs (gleiche Netz-Logik, Greif-Animation,
// Geräusche), bekommen aber ein eigenes Modell, eigene Werte und eine feste Netzwerk-ID aus "LethalFlow.Schrott.<id>".
// Spawn: Host trägt sie mit Gewicht nach Seltenheit in die Schrott-Liste jedes Mondes ein (Schnee-Items nur auf Schneemonden).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal static class OwnScrap
    {
        internal const string S = "Eigener Schrott";
        internal static ConfigEntry<bool> CfgOn;
        internal static ConfigEntry<int> CfgCommon, CfgRare, CfgLegend, CfgVoucher, CfgVaseDmg, CfgPlasterHeal;
        internal static ConfigEntry<float> CfgCoffee;

        internal static readonly Dictionary<Item, ScrapDef> ByItem = new Dictionary<Item, ScrapDef>();
        internal static readonly Dictionary<string, Item> ById = new Dictionary<string, Item>();
        internal static readonly Dictionary<string, LoadedModel> Models = new Dictionary<string, LoadedModel>();
        internal static LoadedModel StickModel;
        internal static Material Template;
        private static bool created, registered;

        private static readonly AccessTools.FieldRef<NetworkObject, uint> globalHash = AccessTools.FieldRefAccess<NetworkObject, uint>("GlobalObjectIdHash");

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            // 1.3.16: Testschalter (Beta-Seite) gegen verschmiertes Glas; Neustart nötig
            ScrapModel.GlassRefraction = c.Bind(HoldEditor.KeySection, "Glas Lichtbrechung", true, "Glas der eigenen Items bricht das Licht (aus = einfaches durchsichtiges Glas). Test gegen Verschmieren, Neustart nötig.").Value;
            ScrapModel.GlassAfterPost = c.Bind(HoldEditor.KeySection, "Glas nach Nachbearbeitung", true, "Glas der eigenen Items wird nach der Bewegungsunschärfe gezeichnet (scharf, aber ohne Glanzlicht). Test gegen Verschmieren, Neustart nötig.").Value;
            ScrapModel.GlassSmooth = Mathf.Clamp01(c.Bind(HoldEditor.KeySection, "Glas Glanz", 0.97f, "Glätte des Glases (0 = matt, 1 = spiegelnd). Weniger Glanz = weniger Verschmieren der Glanzlichter. Neustart nötig.").Value);
            ScrapModel.GlassOpacity = Mathf.Clamp01(c.Bind(HoldEditor.KeySection, "Glas Deckkraft", 0.04f, "Nur mit „Glas nach Nachbearbeitung“: wie stark das Glas sichtbar ist (0 = unsichtbar). Neustart nötig.").Value);
            ScrapModel.GlassTint = Mathf.Clamp01(c.Bind(HoldEditor.KeySection, "Glas Helligkeit", 0.6f, "Nur mit „Glas nach Nachbearbeitung“: Helligkeit der Glasfarbe (Glas wird nicht beleuchtet). Neustart nötig.").Value);
            LethalFlow.Modules.Gameplay.Ideas.FistPose.GloveSize = Mathf.Clamp(c.Bind(HoldEditor.KeySection, "Faust-Handschuhe Größe", 1f, "Größe der Boxhandschuhe an den Fäusten (1 = wie das Modell).").Value, 0.3f, 3f);
            CfgOn = c.Bind(S, "Auf den Monden", true, "[Host] Eigene Schrott-Items (Konservendose, Vase, Kompass usw.) liegen auf den Monden.");
            CfgCommon = c.Bind(S, "Häufigkeit gewöhnlich", 12, new ConfigDescription("[Host] Gewicht in der Schrott-Auslosung (Spiel-Items haben etwa 10–80).", new AcceptableValueRange<int>(0, 100)));
            CfgRare = c.Bind(S, "Häufigkeit selten", 8, new ConfigDescription("[Host]", new AcceptableValueRange<int>(0, 100)));
            CfgLegend = c.Bind(S, "Häufigkeit legendär", 3, new ConfigDescription("[Host]", new AcceptableValueRange<int>(0, 100)));
            CfgVoucher = c.Bind(S, "Gutschein Rabatt %", 70, new ConfigDescription("[Host] So viel billiger ist der nächste Kauf nach dem Einlösen.", new AcceptableValueRange<int>(0, 100)));
            CfgVaseDmg = c.Bind(S, "Vase Schaden", 20, new ConfigDescription("[Host] Leben, die eine zerbrochene Vase dem Träger nimmt.", new AcceptableValueRange<int>(0, 100)));
            CfgPlasterHeal = c.Bind(S, "Pflaster Heilung", 20, new ConfigDescription("[Host] Leben pro Pflaster.", new AcceptableValueRange<int>(0, 100)));
            CfgCoffee = c.Bind(S, "Kaffee Sekunden", 15f, new ConfigDescription("[Host] So lange gibt der Kaffee volle Ausdauer.", new AcceptableValueRange<float>(1f, 120f)));
            Net.HostSync.Register("scrap.voucher", () => CfgVoucher.Value, 70f);
            Net.HostSync.Register("scrap.vasedmg", () => CfgVaseDmg.Value, 20f);
            Net.HostSync.Register("scrap.heal", () => CfgPlasterHeal.Value, 20f);
            Net.HostSync.Register("scrap.coffee", () => CfgCoffee.Value, 15f);

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(MenuManager), "Start"), postfix: new HarmonyMethod(typeof(OwnScrap), nameof(Create)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Awake"), postfix: new HarmonyMethod(typeof(OwnScrap), nameof(AddToItemList)));
            h.Patch(AccessTools.Method(typeof(Terminal), "Start"), postfix: new HarmonyMethod(typeof(OwnScrap), nameof(Register)));
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "StartDisconnect"), postfix: new HarmonyMethod(typeof(OwnScrap), nameof(Left)));
            ScrapEffects.Install();
            Stage2.Install();
            Stage3.Install();
            // 1.6.0: gelbe Pyramide -> Schattenwelt (Pyramide irgendwo im Inventar, auch Tab-Platz)
            Shadow.ShadowWorld.Install();
            Shadow.ShadowWorld.Entered += ScrapEffects.JarvisShadow;
            Shadow.ShadowWorld.CarriesYellow = p =>
            {
                if (p == null || p.ItemSlots == null) return false;
                foreach (var o in p.ItemSlots) { var d = Def(o); if (d != null && d.Effect == Effect.YellowPyramid) return true; }
                var t = Def(p.ItemOnlySlot); return t != null && t.Effect == Effect.YellowPyramid;
            };
            // 1.7.0: grüne Pyramide -> zweites Gebäude
            try { Green.GreenPatches.Install(h); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Zweites Gebäude: nicht eingerichtet: " + e); }
            HoldEditor.Install();
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: aktiv.");
        }

        // ---------- Anmelden (einmal im Hauptmenü) ----------
        private static void Create()
        {
            if (created) return;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            created = true;
            try { CreateItems(nm); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Eigener Schrott: nicht angemeldet: " + e); }
        }

        private static GrabbableObject Base(NetworkManager nm, bool twoHanded)
        {
            // Schlichtes Vanilla-Schrott-Prefab (nur PhysicsProp) als Vorlage, gleiche Wahl auf allen PCs
            return nm.NetworkConfig.Prefabs.Prefabs
                .Select(p => p.Prefab != null ? p.Prefab.GetComponent<GrabbableObject>() : null)
                .Where(g => g != null && g.GetType() == typeof(PhysicsProp) && g.itemProperties != null && g.itemProperties.isScrap
                            && g.itemProperties.twoHanded == twoHanded && g.GetComponent<NetworkObject>() != null
                            && g.GetComponentInChildren<MeshRenderer>() != null && g.GetComponentInChildren<ScanNodeProperties>() != null
                            && !g.itemProperties.name.StartsWith("LF"))
                .OrderBy(g => g.itemProperties.name, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        private static void CreateItems(NetworkManager nm)
        {
            var ball = nm.NetworkConfig.Prefabs.Prefabs
                .Select(p => p.Prefab != null ? p.Prefab.GetComponent<SoccerBallProp>() : null)
                .Where(g => g != null && g.itemProperties != null && g.GetComponent<NetworkObject>() != null)
                .OrderBy(g => g.itemProperties.name, StringComparer.Ordinal).FirstOrDefault();
            DullClip = FindDullClip(nm);
            var one = Base(nm, false);
            var two = Base(nm, true) ?? one;
            if (one == null) { LethalFlowPlugin.Log.LogError("Eigener Schrott: keine Vorlage gefunden."); return; }
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Vorlagen {one.itemProperties.name} / {two.itemProperties.name}.");
            TemplateRenderer = one.GetComponentInChildren<MeshRenderer>();
            Template = TemplateRenderer.sharedMaterial;
            try
            {
                var tm = Template;
                LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Vorlage-Material {tm.name} Shader {tm.shader.name}, Emission {(tm.HasProperty("_EmissiveColor") ? tm.GetColor("_EmissiveColor").ToString() : "-")}, Lichtebenen {TemplateRenderer.renderingLayerMask}, Sonden {TemplateRenderer.lightProbeUsage}.");
            }
            catch { }
            StickModel = ScrapModel.Load("knicklicht_stab", null);

            foreach (var d in ScrapDefs.All)
            {
                try { CreateOne(nm, d, d.Kick && ball != null ? ball : d.TwoHanded ? two : one); }
                catch (Exception e) { LethalFlowPlugin.Log.LogError("Eigener Schrott: " + d.Id + " nicht angelegt: " + e); }
            }
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: {ById.Count} Items angemeldet: {string.Join(", ", ById.Keys)}.");
        }

        private static void CreateOne(NetworkManager nm, ScrapDef d, GrabbableObject baseObj)
        {
            var orig = baseObj.itemProperties;
            string name = "LFSchrott_" + d.Id;
            var prefab = PrefabUtils.ClonePrefab(baseObj.gameObject, name);
            prefab.AddComponent<Shop.Unflagger>();
            Object.DontDestroyOnLoad(prefab);
            globalHash(prefab.GetComponent<NetworkObject>()) = StableHash("LethalFlow.Schrott." + d.Id);

            // altes Aussehen und alte Kollider weg
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(r);
            foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(f);
            foreach (var l in prefab.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(l);
            foreach (var col in prefab.GetComponentsInChildren<Collider>(true))
                if (col.GetComponentInParent<ScanNodeProperties>() == null && col.GetComponent<ScanNodeProperties>() == null
                    && col.GetComponent<GrabbableObjectPhysicsTrigger>() == null) Object.DestroyImmediate(col);
            prefab.transform.localScale = Vector3.one;

            // neues Modell
            var model = ScrapModel.Load(d);
            Models[d.Id] = model;
            var mgo = new GameObject("Modell");
            mgo.transform.SetParent(prefab.transform, false);
            mgo.layer = prefab.layer;
            mgo.AddComponent<MeshFilter>().sharedMesh = model.Main;
            var mr = mgo.AddComponent<MeshRenderer>();
            CopyRendererSettings(mr);
            mr.sharedMaterials = ScrapModel.Materials(Template, model.MainStyles);
            if (model.Needle != null)
            {
                var ngo = new GameObject("Nadel");
                ngo.transform.SetParent(mgo.transform, false);
                ngo.layer = prefab.layer;
                if (d.Id == "spieluhr")
                {
                    // Tänzerin dreht sich um ihre eigene Mitte: Drehpunkt in die Figur legen
                    var nb = model.Needle.bounds;
                    var piv = new Vector3(nb.center.x, nb.min.y, nb.center.z);
                    var vs = model.Needle.vertices;
                    for (int i = 0; i < vs.Length; i++) vs[i] -= piv;
                    model.Needle.vertices = vs; model.Needle.RecalculateBounds();
                    ngo.transform.localPosition = piv;
                }
                ngo.AddComponent<MeshFilter>().sharedMesh = model.Needle;
                var nmr = ngo.AddComponent<MeshRenderer>();
                CopyRendererSettings(nmr);
                nmr.sharedMaterials = ScrapModel.Materials(Template, model.NeedleStyles);
            }
            AddMoving(mgo, model);
            if (d.Effect == Effect.FlowerHeart)
            {
                // 1.5.0: blühende Fassung (nach dem ersten Mal im Schiff) – Meshes + Materialien vorbereiten, Tausch in Stage3
                var bloom = ScrapModel.Load(d.Id + "_bluehend", null);
                if (bloom != null) { Models[d.Id + "_bluehend"] = bloom; BloomMats = ScrapModel.Materials(Template, bloom.MainStyles); }
            }
            if (model.HasGlow && d.Id.StartsWith("pyramide"))
            {
                // 1.4.2 (Darius: "leuchten nicht"): kleines Licht in Kantenfarbe, damit die Pyramide sichtbar glüht
                var kst = model.MainStyles.FirstOrDefault(s => s.Glow);
                var lgo = new GameObject("Leuchten");
                lgo.transform.SetParent(mgo.transform, false);
                lgo.transform.localPosition = model.Bounds.center;
                ScrapEffects.AddLight(lgo, kst != null ? kst.Color : Color.red, 90f, 2.5f);
            }
            if (model.HasGlow && d.Effect == Effect.Glowsticks)
            {
                var lgo = new GameObject("Leuchten");
                lgo.transform.SetParent(mgo.transform, false);
                ScrapEffects.AddLight(lgo, new Color(0.3f, 1f, 0.4f), 40f, 2f);
            }
            var b = model.Bounds;
            var box = prefab.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = Vector3.Max(b.size, new Vector3(0.08f, 0.08f, 0.08f));

            var scan = prefab.GetComponentInChildren<ScanNodeProperties>();
            if (scan != null)
            {
                scan.transform.localPosition = b.center;
                scan.headerText = d.Name;
            }

            var item = Object.Instantiate(orig);
            Object.DontDestroyOnLoad(item);
            item.name = name;
            item.itemName = d.Name;
            item.isScrap = true;
            item.itemSpawnsOnGround = true;
            item.twoHanded = d.TwoHanded;
            item.twoHandedAnimation = d.TwoHanded;
            item.isConductiveMetal = d.Metal;
            item.weight = 1f + d.Lb / 100f;
            item.requiresBattery = false;
            item.creditsWorth = 0;
            item.verticalOffset = Mathf.Max(0.02f, -b.min.y);
            item.restingRotation = Vector3.zero;
            // Abstellen: Vanilla dreht auf Spieler-Blick + floorYOffset + 90 -> +90 dazu = Vorderseite zum Spieler wie in der Hand
            item.clinkAudios = new AudioClip[0]; // Vorlage Flaschen klirrte beim Laufen (Darius 16.12.)
            item.floorYOffset = 90 + Mathf.RoundToInt(d.HoldYaw);
            if (d.DullDrop && DullClip != null) item.dropSFX = DullClip;
            item.rotationOffset = Vector3.zero;
            item.positionOffset = Vector3.zero;
            item.meshVariants = new Mesh[0];
            item.materialVariants = new Material[0];
            item.spawnPrefab = prefab;
            item.syncUseFunction = true;
            item.toolTips = d.TipDe != null ? new[] { L.En ? d.TipEn : d.TipDe } : new string[0];
            item.canBeInspected = false;
            var icon = LoadIcon(d.Id);
            if (icon != null) item.itemIcon = icon;

            var g = prefab.GetComponent<GrabbableObject>();
            g.itemProperties = item;
            g.mainObjectRenderer = mr;
            g.isInFactory = true;
            g.grabbable = true;
            var ballProp = prefab.GetComponent<SoccerBallProp>();
            if (ballProp != null && ballProp.ballCollider != null)
            {
                // Tritt-Auslöser auf die Modellmitte, ungefähr so groß wie das Modell
                ballProp.ballCollider.localPosition = b.center;
                ballProp.ballHitUpwardAmount = 0.35f;
                if (DullClip != null) ballProp.ballHitFloorSFX = new[] { DullClip }; // kein Ball-Ploppen beim Aufkommen
            }
            if (d.Effect >= Effect.MusicBox && d.Effect < Effect.Tape) prefab.AddComponent<Stage2Item>().Fx = d.Effect;
            if (d.Effect == Effect.Television) prefab.AddComponent<TvItem>();
            else if (d.Effect >= Effect.Tape) prefab.AddComponent<Stage3Item>().Fx = d.Effect;
            if (d.Effect == Effect.GreenPyramid) prefab.AddComponent<Green.GreenItem>();
            var si = prefab.AddComponent<ScrapItem>();
            si.Id = d.Id;
            // Nadel: rote Spitze = +Z im Modell (3D-Thread v3.5), also kein Versatz
            si.NeedleAngle = 0f;
            try { Utilities.FixMixerGroups(prefab); } catch { }

            nm.AddNetworkPrefab(prefab);
            ByItem[item] = d;
            ById[d.Id] = item;
        }

        internal static Material[] BloomMats;

        /// <summary>Bewegliche Teile als Kinder "Teil_&lt;name&gt;", Drehpunkt = Mitte des Teils.</summary>
        internal static void AddMoving(GameObject mgo, LoadedModel model)
        {
            foreach (var t in mgo.transform.Cast<Transform>().Where(c => c.name.StartsWith("Teil_")).ToList()) Object.DestroyImmediate(t.gameObject);
            foreach (var mv in model.Moving)
            {
                var mesh = Object.Instantiate(mv.Mesh);
                var c = model.Pivots.TryGetValue(mv.Name, out var pv) ? pv : mesh.bounds.center;
                var vs = mesh.vertices;
                for (int i = 0; i < vs.Length; i++) vs[i] -= c;
                mesh.vertices = vs; mesh.RecalculateBounds();
                var go = new GameObject("Teil_" + mv.Name);
                go.transform.SetParent(mgo.transform, false);
                go.transform.localPosition = c;
                go.layer = mgo.layer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                CopyRendererSettings(r);
                r.sharedMaterials = ScrapModel.Materials(Template, mv.Styles);
            }
        }

        /// <summary>Inventarbild assets/schrott/&lt;id&gt;/&lt;id&gt;_icon.png (256x256, transparent). Fehlt es, bleibt das Bild der Vorlage.</summary>
        private static Sprite LoadIcon(string id)
        {
            try
            {
                string p = System.IO.Path.Combine(ScrapModel.Dir, id, id + "_icon.png");
                if (!System.IO.File.Exists(p)) return null;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(tex, System.IO.File.ReadAllBytes(p))) return null;
                tex.wrapMode = TextureWrapMode.Clamp;
                Object.DontDestroyOnLoad(tex);
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sp.name = "LFSchrott_" + id;
                Object.DontDestroyOnLoad(sp);
                return sp;
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Eigener Schrott: Icon " + id + ": " + e.Message); return null; }
        }

        internal static AudioClip DullClip;
        private static MeshRenderer TemplateRenderer;

        /// <summary>Lichtebenen/Sonden wie beim Vanilla-Schrott, damit Raumlicht und Dunkelheit gleich wirken.</summary>
        private static void CopyRendererSettings(MeshRenderer mr)
        {
            var t = TemplateRenderer;
            if (t == null) return;
            mr.renderingLayerMask = t.renderingLayerMask;
            mr.lightProbeUsage = t.lightProbeUsage;
            mr.reflectionProbeUsage = t.reflectionProbeUsage;
            mr.shadowCastingMode = t.shadowCastingMode;
            mr.receiveShadows = t.receiveShadows;
            mr.motionVectorGenerationMode = t.motionVectorGenerationMode;   // 1.3.15: wie Vanilla-Schrott (Bewegungsunschärfe)
        }

        /// <summary>Dumpfer Abstell-Ton aus einem Vanilla-Item (weich, Stoff/Sack). Gleich auf allen PCs, Wahl steht im Log.</summary>
        private static AudioClip FindDullClip(NetworkManager nm)
        {
            var items = nm.NetworkConfig.Prefabs.Prefabs
                .Select(p => p.Prefab != null ? p.Prefab.GetComponent<GrabbableObject>() : null)
                .Where(g => g != null && g.itemProperties != null && g.itemProperties.dropSFX != null)
                .Select(g => g.itemProperties).Distinct().OrderBy(i => i.name, StringComparer.Ordinal).ToList();
            LethalFlowPlugin.Log.LogDebug("Eigener Schrott: Abstell-Töne: " + string.Join(", ", items.Select(i => i.itemName + "=" + i.dropSFX.name)));
            foreach (var key in new[] { "thud", "sack", "bag", "soft", "plush", "cloth", "fabric", "body", "flesh" })
            {
                var hit = items.FirstOrDefault(i => i.dropSFX.name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0);
                if (hit != null) { LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: Schneemann-Ton {hit.dropSFX.name} (von {hit.itemName})."); return hit.dropSFX; }
            }
            LethalFlowPlugin.Log.LogInfo("Eigener Schrott: kein dumpfer Abstell-Ton gefunden.");
            return null;
        }

        private static void AddToItemList(StartOfRound __instance)
        {
            var list = __instance.allItemsList.itemsList;
            foreach (var d in ScrapDefs.All)
                if (ById.TryGetValue(d.Id, out var i) && !list.Contains(i)) list.Add(i);
        }

        // ---------- Spawn (Host) ----------
        private static void Register(Terminal __instance)
        {
            if (registered || !Net.HostSync.IsHost || ById.Count == 0) return;
            registered = true;
            float mult = RoundManager.Instance != null && RoundManager.Instance.scrapValueMultiplier > 0.01f ? RoundManager.Instance.scrapValueMultiplier : 0.4f;
            foreach (var kv in ByItem)
            {
                kv.Key.minValue = Mathf.RoundToInt(kv.Value.Min / mult);
                kv.Key.maxValue = Mathf.RoundToInt(kv.Value.Max / mult) + 1;
            }
            int added = 0;
            var share = new List<string>();
            foreach (var lvl in __instance.moonsCatalogueList)
            {
                if (lvl == null || lvl.spawnableScrap == null) continue;
                lvl.spawnableScrap.RemoveAll(s => s.spawnableItem != null && ByItem.ContainsKey(s.spawnableItem));
                if (!CfgOn.Value) continue;
                int vanilla = lvl.spawnableScrap.Sum(s => s != null ? s.rarity : 0), own = 0;
                foreach (var kv in ByItem)
                {
                    var d = kv.Value;
                    if (d.SnowOnly && !lvl.levelIncludesSnowFootprints) continue;
                    int w = Mathf.RoundToInt(Weight(d.Tier) * d.WeightFactor);
                    if (w <= 0) continue;
                    lvl.spawnableScrap.Add(new SpawnableItemWithRarity(kv.Key, w));
                    added++; own += w;
                }
                if (vanilla + own > 0) share.Add($"{lvl.PlanetName} {100f * own / (vanilla + own):0}%");
            }
            LethalFlowPlugin.Log.LogInfo($"Eigener Schrott: {added} Einträge auf {__instance.moonsCatalogueList.Length} Monden (Wert-Faktor {mult}).");
            if (share.Count > 0) LethalFlowPlugin.Log.LogInfo("Eigener Schrott: Anteil an den Funden je Mond: " + string.Join(", ", share));
        }

        private static int Weight(Tier t) => t == Tier.Legendaer ? CfgLegend.Value : t == Tier.Selten ? CfgRare.Value : CfgCommon.Value;

        private static void Left() { registered = false; ScrapEffects.Reset(); }

        internal static ScrapDef Def(GrabbableObject g) => g != null && g.itemProperties != null && ByItem.TryGetValue(g.itemProperties, out var d) ? d : null;

        internal static uint StableHash(string s)
        {
            using (var md5 = MD5.Create()) return BitConverter.ToUInt32(md5.ComputeHash(Encoding.UTF8.GetBytes(s)), 0);
        }
    }
}

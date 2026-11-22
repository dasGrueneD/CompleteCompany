// Gameplay-Modul: Anzüge (More Suits + TooManySuits)
// Ersetzt More Suits 1.5.4 (x753) und TooManySuits 2.0.4 (Verity).
// More Suits: lädt Anzüge aus allen Ordnern "BepInEx/plugins/**/moresuits" (PNG + advanced/*.json + *.matbundle/*.suitbundle),
//   mitgeliefert wird seit 0.82 nur noch der Glow-Anzug in "LethalFlow/moresuits" (Marken- und Fremd-Anzüge raus). Anzug-Pakete
//   funktionieren weiter. Gleiche Reihenfolge, gleiche Namen, gleiche Shop-Logik (PRICE in der JSON) → mit Freunden kompatibel,
//   solange alle LethalFlow haben.
// TooManySuits: Seiten am Anzug-Ständer ("< 1/2 >"), 13 Anzüge pro Seite, gleiche Schrift (assets/toomanysuits).
//
// Verbessert gegenüber den Originalen (eigene Korrekturen):
// 1. Anzug-Texturen kommen aus dem LethalFlow-Cache (seit 0.3), kein PNG-Dekodieren beim Schiff-Laden.
// 2. TooManySuits suchte die Anzüge mit Resources.FindObjectsOfTypeAll (durchsucht ALLE geladenen Objekte inkl. Prefabs;
//    an genau dieser Stelle lag der Absturz vom 05.11.). Jetzt: nur die Anzüge in der Szene (FindObjectsOfType).
// Config-Werte = eure bisherigen (alles Standard).
// Reihenfolge: AddSuits läuft als ERSTER Prefix auf StartOfRound.Start. DawnLib registriert danach alle Anzüge
// (wie beim Original über [HarmonyAfter("x753.More_Suits")]); sonst fehlen sie im Spielstand (AutoTest 0.8.0).

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Suits
    {
        private static string disabledSuits; private static bool loadAllSuits, fitOnRack, unlockAll, appendSuffix;
        private static int maxSuits, suitsPerPage; private static float labelScale;
        private static bool suitsAdded;
        private static readonly List<Material> customMaterials = new List<Material>();
        private static readonly List<AudioClip> customAudioClips = new List<AudioClip>();
        private static TerminalNode cancelPurchase;
        private static TerminalKeyword buyKeyword;
        internal static TMP_FontAsset Font;
        internal static event Action SuitsUpdated;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            disabledSuits = c.Bind("Anzüge", "Deaktivierte Anzüge", "UglySuit751.png,UglySuit752.png,UglySuit753.png", "Kommagetrennte Liste von Anzügen, die nicht geladen werden.").Value;
            loadAllSuits = c.Bind("Anzüge", "!less-suits.txt ignorieren", false, "true = !less-suits.txt ignorieren und alle Anzüge laden.").Value;
            fitOnRack = c.Bind("Anzüge", "Anzüge zusammenschieben", true, "Anzüge rücken enger zusammen, damit mehr auf den Ständer passen.").Value;
            unlockAll = c.Bind("Anzüge", "Alle freischalten", false, "Schaltet auch Anzüge frei, die sonst im Shop verkauft werden.").Value;
            maxSuits = c.Bind("Anzüge", "Max Anzüge", 100, "Maximale Zahl zusätzlicher Anzüge.").Value;
            appendSuffix = c.Bind("Anzüge", "Suit an Namen anhängen", false, "Hängt ' suit' an jeden Anzugnamen an.").Value;
            suitsPerPage = Mathf.Clamp(c.Bind("Anzüge", "Anzüge pro Seite", 13, "Anzüge pro Seite am Ständer (13–20).").Value, 13, 20);
            labelScale = Mathf.Clamp(c.Bind("Anzüge", "Seitenanzeige Größe", 1f, "Größe der Seitenanzeige über dem Ständer (0,5–3).").Value, 0.5f, 3f);

            string bundlePath = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "toomanysuits");
            var bundle = File.Exists(bundlePath) ? AssetBundle.LoadFromFile(bundlePath) : null;
            Font = bundle != null ? bundle.LoadAsset<TMP_FontAsset>("Perfect DOS VGA 437 SDF") : null;
            if (Font == null) LethalFlowPlugin.Log.LogWarning("Anzüge: Schrift (assets/toomanysuits) fehlt – Seitenanzeige ohne eigene Schrift.");

            MoreSuitsTextureCache.InitStandalone();
            var t = typeof(Suits);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "Start"), prefix: new HarmonyMethod(t, nameof(AddSuits)) { priority = Priority.First }, postfix: new HarmonyMethod(t, nameof(CreatePager)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "PositionSuitsOnRack"), prefix: new HarmonyMethod(t, nameof(PositionSuitsOnRack)), postfix: new HarmonyMethod(t, nameof(AfterPosition)));
            LethalFlowPlugin.Log.LogInfo("Anzüge: aktiv (More Suits + Seiten).");
        }

        // ---------------- More Suits: Anzüge hinzufügen (Original-Logik) ----------------
        public static void AddSuits(StartOfRound __instance)
        {
            try
            {
                if (suitsAdded) return;
                MoreSuitsTextureCache.Begin();
                var unlockables = __instance.unlockablesList.unlockables;
                int count = unlockables.Count;
                UnlockableItem baseSuit = new UnlockableItem();
                int added = 0;
                for (int i = 0; i < unlockables.Count; i++)
                {
                    var u = unlockables[i];
                    if (u.suitMaterial == null || !u.alreadyUnlocked) continue;
                    baseSuit = u;

                    var dirs = MoreSuitsTextureCache.TimedGetDirectories(Paths.PluginPath, "moresuits", SearchOption.AllDirectories).ToList();
                    var pngs = new List<string>(); var bundles = new List<string>();
                    var disabled = disabledSuits.ToLower().Replace(".png", "").Split(',').ToList();
                    var lessSuits = new List<string>();
                    if (!loadAllSuits && dirs.Any(d => File.Exists(Path.Combine(d, "!less-suits.txt"))))
                        lessSuits.AddRange(new[] { "glow", "kirby", "knuckles", "luigi", "mario", "minion", "skeleton", "slayer", "smile" });
                    foreach (var d in dirs)
                    {
                        if (d == "") continue;
                        pngs.AddRange(Directory.GetFiles(d, "*.png"));
                        bundles.AddRange(Directory.GetFiles(d, "*.matbundle", SearchOption.AllDirectories));
                        bundles.AddRange(Directory.GetFiles(d, "*.suitbundle", SearchOption.AllDirectories));
                    }
                    bundles.Sort(); pngs.Sort();
                    try
                    {
                        foreach (var b in bundles)
                            foreach (var o in AssetBundle.LoadFromFile(b).LoadAllAssets())
                            {
                                if (o is Material m) customMaterials.Add(m);
                                if (o is AudioClip a) customAudioClips.Add(a);
                            }
                    }
                    catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Anzüge: Material-Bundle nicht ladbar: " + e.Message); }

                    string ownDir = Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location);
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var png in pngs)
                    {
                        string name = Path.GetFileNameWithoutExtension(png);
                        if (disabled.Contains(name.ToLower())) continue;
                        // Eigene Korrektur: gleicher Anzug in zwei Ordnern (z. B. Lidl im LethalFlow-Ordner UND noch im alten Paket) nur einmal
                        if (!seen.Add(name)) { LethalFlowPlugin.Log.LogInfo("Anzüge: doppelt, übersprungen: " + png); continue; }
                        if (lessSuits.Contains(name.ToLower()) && png.Contains(ownDir)) continue;

                        UnlockableItem suit; Material mat;
                        if (name.ToLower() == "default") { suit = baseSuit; mat = suit.suitMaterial; }
                        else { suit = JsonUtility.FromJson<UnlockableItem>(JsonUtility.ToJson(baseSuit)); mat = UnityEngine.Object.Instantiate(suit.suitMaterial); }

                        var tex = LoadTex(png);
                        mat.mainTexture = tex;
                        suit.unlockableName = name;
                        if (appendSuffix && !suit.unlockableName.Contains("suit", StringComparison.OrdinalIgnoreCase)) suit.unlockableName += " suit";
                        try { mat = ApplyAdvanced(__instance, png, suit, mat, tex, ref suit); }
                        catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Anzüge: Fehler bei " + name + ": " + e.Message); }
                        suit.suitMaterial = mat;
                        if (suit.unlockableName.ToLower() != "default")
                        {
                            if (added == maxSuits) { LethalFlowPlugin.Log.LogWarning("Anzüge: Maximum erreicht, weitere werden ignoriert."); continue; }
                            unlockables.Add(suit);
                            added++;
                        }
                    }
                    suitsAdded = true;
                    break;
                }
                // Platzhalter wie im Original (gleiche Länge der Liste bei allen Spielern)
                var filler = JsonUtility.FromJson<UnlockableItem>(JsonUtility.ToJson(baseSuit));
                filler.alreadyUnlocked = false; filler.hasBeenMoved = false;
                filler.placedPosition = Vector3.zero; filler.placedRotation = Vector3.zero;
                filler.unlockableType = 753;
                while (unlockables.Count < count + maxSuits) unlockables.Add(filler);
                MoreSuitsTextureCache.End();
                LethalFlowPlugin.Log.LogInfo($"Anzüge: {added} zusätzliche Anzüge geladen.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Anzüge: " + e); }
        }

        private static Texture2D LoadTex(string file)
        {
            var tex = new Texture2D(2, 2);
            MoreSuitsTextureCache.CachedLoadImage(tex, File.ReadAllBytes(file));
            MoreSuitsTextureCache.ApplyIfNeeded(tex, true, true);
            return tex;
        }

        private static Material ApplyAdvanced(StartOfRound sor, string png, UnlockableItem suitIn, Material mat, Texture2D tex, ref UnlockableItem suit)
        {
            string baseName = Path.GetFileNameWithoutExtension(png);
            string path = Path.Combine(Path.GetDirectoryName(png), "advanced", baseName + ".json");
            string over = Path.Combine(Path.GetDirectoryName(Paths.ConfigPath), "config\\MoreSuitsConfig", suit.unlockableName + ".json");
            if (File.Exists(over)) path = over;
            if (!File.Exists(path)) return mat;
            foreach (var line in File.ReadAllLines(path))
            {
                var kv = line.Trim().Split(':');
                if (kv.Length != 2) continue;
                string key = kv[0].Trim('"', ' ', ','), val = kv[1].Trim('"', ' ', ',');
                if (val.Contains(".png")) { mat.SetTexture(key, LoadTex(Path.Combine(Path.GetDirectoryName(png), "advanced", val))); continue; }
                if (key == "PRICE" && int.TryParse(val, out int price))
                {
                    try { if (!unlockAll) { suit.alreadyUnlocked = false; suit = AddToRotatingShop(suit, price, sor.unlockablesList.unlockables.Count); } }
                    catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Anzüge: Shop-Eintrag fehlgeschlagen: " + e.Message); }
                    continue;
                }
                switch (val)
                {
                    case "KEYWORD": mat.EnableKeyword(key); continue;
                    case "DISABLEKEYWORD": mat.DisableKeyword(key); continue;
                    case "SHADERPASS": mat.SetShaderPassEnabled(key, true); continue;
                    case "DISABLESHADERPASS": mat.SetShaderPassEnabled(key, false); continue;
                }
                switch (key)
                {
                    case "SHADER": mat.shader = Shader.Find(val); break;
                    case "MATERIAL":
                        foreach (var cm in customMaterials) if (cm.name == val) { mat = UnityEngine.Object.Instantiate(cm); mat.mainTexture = tex; break; }
                        break;
                    case "AUDIOCLIP":
                        foreach (var ac in customAudioClips) if (ac.name == val) { suit.jumpAudio = ac; break; }
                        break;
                    default:
                        if (float.TryParse(val, out float f)) mat.SetFloat(key, f);
                        else if (TryParseVector4(val, out var v)) mat.SetVector(key, v);
                        break;
                }
            }
            return mat;
        }

        private static UnlockableItem AddToRotatingShop(UnlockableItem s, int price, int id)
        {
            var terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            foreach (var k in terminal.terminalNodes.allKeywords) if (k.name == "Buy") { buyKeyword = k; break; }
            s.alreadyUnlocked = false; s.hasBeenMoved = false; s.placedPosition = Vector3.zero; s.placedRotation = Vector3.zero;
            string text = s.unlockableName;
            if (appendSuffix && !text.Contains("suit", StringComparison.OrdinalIgnoreCase)) text += " suit";
            bool plural = appendSuffix && !text.Contains("suit", StringComparison.OrdinalIgnoreCase);

            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = s.unlockableName + "SuitBuy1"; node.creatureName = text;
            node.displayText = plural ? $"You have requested to order {text}s.\nTotal cost of item: [totalCost].\n\nPlease CONFIRM or DENY.\n\n"
                                      : $"You have requested to order {text} suits.\nTotal cost of item: [totalCost].\n\nPlease CONFIRM or DENY.\n\n";
            node.clearPreviousText = true; node.shipUnlockableID = id; node.itemCost = price; node.overrideOptions = true;
            s.shopSelectionNode = node;

            var confirm = new CompatibleNoun(null, null) { noun = ScriptableObject.CreateInstance<TerminalKeyword>(), result = ScriptableObject.CreateInstance<TerminalNode>() };
            confirm.noun.word = "confirm"; confirm.noun.isVerb = true;
            confirm.result.name = s.unlockableName + "SuitBuyConfirm"; confirm.result.creatureName = "";
            confirm.result.displayText = plural ? $"Ordered {text}s! Your new balance is [playerCredits].\n\n" : $"Ordered {text} suits! Your new balance is [playerCredits].\n\n";
            confirm.result.clearPreviousText = true; confirm.result.shipUnlockableID = id; confirm.result.buyUnlockable = true;
            confirm.result.itemCost = price; confirm.result.terminalEvent = ""; confirm.result.playSyncedClip = 0;

            var deny = new CompatibleNoun(null, null) { noun = ScriptableObject.CreateInstance<TerminalKeyword>() };
            deny.noun.word = "deny"; deny.noun.isVerb = true;
            if (cancelPurchase == null) cancelPurchase = ScriptableObject.CreateInstance<TerminalNode>();
            deny.result = cancelPurchase; deny.result.name = "MoreSuitsCancelPurchase"; deny.result.displayText = "Cancelled order.\n";
            node.terminalOptions = new[] { confirm, deny };

            var kw = ScriptableObject.CreateInstance<TerminalKeyword>();
            kw.name = s.unlockableName + "Suit"; kw.word = text.ToLower(); kw.defaultVerb = buyKeyword; kw.specialKeywordResult = node;
            buyKeyword.compatibleNouns = buyKeyword.compatibleNouns.Concat(new[] { new CompatibleNoun(null, null) { noun = kw, result = node } }).ToArray();
            terminal.terminalNodes.allKeywords = terminal.terminalNodes.allKeywords.Concat(new[] { kw, confirm.noun, deny.noun }).ToArray();
            return s;
        }

        private static bool TryParseVector4(string input, out Vector4 v)
        {
            v = Vector4.zero;
            var p = input.Split(',');
            if (p.Length == 4 && float.TryParse(p[0], out var a) && float.TryParse(p[1], out var b) && float.TryParse(p[2], out var c) && float.TryParse(p[3], out var d)) { v = new Vector4(a, b, c, d); return true; }
            return false;
        }

        // ---------------- Ständer ----------------
        public static bool PositionSuitsOnRack(StartOfRound __instance)
        {
            var suits = GetSuits().ToList();
            int i = 0;
            foreach (var s in suits)
            {
                var ap = s.gameObject.GetComponent<AutoParentToShip>();
                if (ap == null) continue;
                ap.overrideOffset = true;
                float step = 0.18f;
                if (fitOnRack && suits.Count > 13) step /= Math.Min(suits.Count, 20) / 12f;
                ap.positionOffset = new Vector3(-2.45f, 2.75f, -8.41f) + __instance.rightmostSuitPosition.forward * step * i;
                ap.rotationOffset = new Vector3(0f, 90f, 0f);
                i++;
            }
            return false;
        }

        public static void AfterPosition() { SuitsUpdated?.Invoke(); }

        // Original More Suits: alle UnlockableSuit-Objekte; TooManySuits zusätzlich nur gespawnte
        internal static IEnumerable<UnlockableSuit> GetSuits() =>
            UnityEngine.Object.FindObjectsOfType<UnlockableSuit>().OrderBy(s => s.syncedSuitID.Value);

        internal static IEnumerable<UnlockableSuit> GetUnlockedSuits() => GetSuits().Where(s => s.IsSpawned);

        // ---------------- TooManySuits: Seitenanzeige ----------------
        public static void CreatePager()
        {
            var go = new GameObject("TooManySuitsPageLabel");
            go.SetActive(false);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(StartOfRound.Instance.rightmostSuitPosition, false);
            rt.localPosition = Vector3.zero; rt.localEulerAngles = Vector3.zero;
            rt.localScale = Vector3.one * labelScale * 0.05f;
            go.AddComponent<SuitPager>();
            var ap = go.AddComponent<AutoParentToShip>();
            ap.overrideOffset = true;
            ap.positionOffset = new Vector3(-2.45f, 3f, -8.41f) + StartOfRound.Instance.rightmostSuitPosition.forward * 2.0700002f / 2f;
            ap.rotationOffset = new Vector3(0f, 180f, 0f);
            go.SetActive(true);
            SuitsUpdated?.Invoke();
        }

        internal class SuitPager : MonoBehaviour
        {
            private UnlockableSuit[] all = new UnlockableSuit[0];
            private TextMeshPro label;
            private GameObject pageGo, prevGo, nextGo;
            private bool dirty;
            private int page, pageCount;

            private void Awake()
            {
                var size = new Vector2(10f, 10f);
                pageGo = new GameObject("page"); pageGo.transform.SetParent(transform, false);
                label = Tmp(pageGo, "Page");
                prevGo = Button("previousButton", "<", new Vector2(0f, 0.5f), size, () => { if (page > 0) { page--; Show(); } });
                nextGo = Button("nextButton", ">", new Vector2(1f, 0.5f), size, () => { if (page < pageCount - 1) { page++; Show(); } });
            }

            private GameObject Button(string name, string text, Vector2 anchor, Vector2 size, Action click)
            {
                var go = new GameObject(name);
                var rt = go.AddComponent<RectTransform>(); rt.SetParent(transform, false); rt.anchorMin = rt.anchorMax = anchor;
                Tmp(go, text);
                var trig = new GameObject("trigger");
                var trt = trig.AddComponent<RectTransform>(); trt.SetParent(rt, false);
                trig.AddComponent<BoxCollider>().size = size;
                var icon = FindObjectOfType<Terminal>()?.GetComponent<InteractTrigger>()?.hoverIcon;
                var it = trig.AddComponent<InteractTrigger>();
                trig.tag = "InteractTrigger"; trig.layer = LayerMask.NameToLayer("InteractableObject");
                it.interactable = true; it.oneHandedItemAllowed = true; it.holdInteraction = false; it.interactCooldown = false;
                it.onInteract = new InteractEvent(); it.onInteractEarly = new InteractEvent(); it.onCancelAnimation = new InteractEvent();
                it.onStopInteract = new InteractEvent(); it.holdingInteractEvent = new InteractEventFloat();
                it.hoverTip = ""; it.disabledHoverTip = ""; it.hoverIcon = icon; it.disabledHoverIcon = icon;
                it.onInteract.AddListener(_ => click());
                return go;
            }

            private static TextMeshPro Tmp(GameObject go, string text)
            {
                var t = go.AddComponent<TextMeshPro>();
                t.autoSizeTextContainer = true; t.enableWordWrapping = false; t.alignment = (TextAlignmentOptions)514; t.text = text;
                if (Font != null) { t.font = Font; t.fontMaterial = Font.material; }
                t.color = new Color(255f, 255f, 255f, 255f);   // wie im Original
                t.outlineColor = new Color32(0, 0, 0, byte.MaxValue); t.outlineWidth = 0.25f;
                return t;
            }

            private void Start() { SuitsUpdated += MarkDirty; Skills.Skills.Changed += MarkDirty; Refresh(); }
            private void OnDestroy() { SuitsUpdated -= MarkDirty; Skills.Skills.Changed -= MarkDirty; }
            private bool lastActive;
            private float nextCheck;
            private void MarkDirty() { dirty = true; }
            private void Update()
            {
                // Skill-Tree-Haken kann sich ändern (HostSync), ohne dass Skills.Changed feuert
                if (Time.unscaledTime >= nextCheck) { nextCheck = Time.unscaledTime + 1f; if (Skills.Skills.Active != lastActive) { lastActive = Skills.Skills.Active; dirty = true; } }
                if (dirty) { dirty = false; Refresh(); }
            }

            private void Refresh()
            {
                var spawned = GetUnlockedSuits().ToArray();
                all = spawned;
                pageCount = Mathf.CeilToInt((float)all.Length / suitsPerPage);
                if (page > pageCount - 1) page = Mathf.Max(0, pageCount - 1);
                Show();
            }

            private void Show()
            {
                int first = page * suitsPerPage, last = Mathf.Min(first + suitsPerPage, all.Length);
                float step = 0.18f;
                if (suitsPerPage > 13 && all.Length > 13) step /= Mathf.Min(all.Length, suitsPerPage) / 12f;
                int slot = 0;
                for (int i = 0; i < all.Length; i++)
                {
                    var s = all[i];
                    if (s == null) continue;
                    var ap = s.GetComponent<AutoParentToShip>();
                    if (ap == null) continue;
                    bool vis = i >= first && i < last;
                    foreach (var r in s.GetComponentsInChildren<Renderer>()) r.enabled = vis;
                    foreach (var col in s.GetComponentsInChildren<Collider>()) col.enabled = vis;
                    var it = s.GetComponent<InteractTrigger>();
                    if (it != null) { it.enabled = vis; it.interactable = vis; }
                    if (vis)
                    {
                        ap.overrideOffset = true;
                        ap.positionOffset = new Vector3(-2.45f, 2.75f, -8.41f) + StartOfRound.Instance.rightmostSuitPosition.forward * (step * slot);
                        ap.rotationOffset = new Vector3(0f, 90f, 0f);
                        slot++;
                    }
                }
                StartCoroutine(UpdateLabel());
            }

            private IEnumerator UpdateLabel()
            {
                label.text = $"<b>{page + 1}/{pageCount}</b>";
                yield return null;
                var info = label.textInfo.characterInfo; int n = label.textInfo.characterCount;
                if (n > 0)
                {
                    var off = new Vector3(2f, 0f, 0f); var o = new Vector3(0f, 1f, 0f) * label.outlineWidth;
                    prevGo.transform.localPosition = info[0].topLeft - o * 2f - off + new Vector3(0f, info[0].baseLine, 0f);
                    nextGo.transform.localPosition = info[n - 1].topRight - o * 2f + off + new Vector3(0f, info[n - 1].baseLine, 0f);
                }
                prevGo.SetActive(pageCount > 0 && page > 0);
                nextGo.SetActive(pageCount > 0 && page < pageCount - 1);
                pageGo.SetActive(pageCount > 0);
            }
        }
    }
}

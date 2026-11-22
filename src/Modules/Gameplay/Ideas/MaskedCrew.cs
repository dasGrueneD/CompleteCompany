// Gameplay-Modul: Masked-Crew (0.34, Idee von MaskedEnemyOverhaulFork 3.4.0 von Coppertiel; eigener Code, Vergleich 22.11.: 1 % gleiche Zeilen)
// - Masked tragen keine Maske und den Anzug eines zufälligen Crew-Mitglieds (auch Mod-Anzüge), keine Zombie-Arme.
// - Spawnen auf allen Monden ungefähr so oft wie der Bracken (höchstens "Höchstzahl", Standard 3).
// - Masked lösen Landminen aus.
// - Zombie-Apokalypse des Originals weggelassen (laut Original-Readme kaputt).
// Jarvis (Idee aus dem Plan): solange das Modul an ist, hält Jarvis Masked für Mitspieler und warnt nicht vor ihnen.
// Alle Spieler brauchen das Modul (Anzug-Zuordnung läuft auf jedem PC gleich ab).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class MaskedCrew
    {
        internal static bool Active;
        internal enum NameMode { Aus, Zufallsname, Mitspieler }
        private static ConfigEntry<NameMode> names;
        private static ConfigEntry<bool> removeMasks, revealMasks, removeArms, mines, vanillaSpawns, invisibleFix, useRarity, outside, boostPower;
        private static ConfigEntry<int> health, rarity, maxCount;
        private static ConfigEntry<float> power;

        private static SpawnableEnemyWithRarity maskedPrefab, flowerPrefab;
        private static readonly HashSet<int> firstUpdateDone = new HashSet<int>();
        private const string MaskPath = "ScavengerModel/metarig/spine/spine.001/spine.002/spine.003/spine.004/";

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Masked-Crew";
            removeMasks = c.Bind(S, "Ohne Maske", true, "Masked tragen keine Maske, man erkennt sie erst, wenn es zu spät ist.");
            names = c.Bind(S, "Namensschild", NameMode.Zufallsname, "0.80 HOST-Einstellung: Namensschild über Masked. Zufallsname = erfundener Name aus einer Liste, Mitspieler = Name des Mitspielers, dessen Anzug er trägt, Aus = kein Schild. Der Host würfelt, alle sehen dasselbe.");
            Net.HostSync.Register("masked.names", () => (float)(int)names.Value, 0f);
            Net.HostSync.Register("masked.spawns", () => vanillaSpawns.Value ? 0f : 1f, 0f);
            revealMasks = c.Bind(S, "Maske beim Angriff zeigen", false, "Die Maske taucht auf, sobald ein Masked angreift, und verschwindet danach wieder.");
            removeArms = c.Bind(S, "Ohne Zombie-Arme", true, "Masked strecken nicht die Arme nach vorn.");
            mines = c.Bind(S, "Lösen Minen aus", true, "Masked gehen hoch, wenn sie über eine Landmine laufen.");
            health = c.Bind(S, "Lebenspunkte", 4, new ConfigDescription("So viele Schaufelschläge braucht ein Masked.", new AcceptableValueRange<int>(1, 20)));
            invisibleFix = c.Bind(S, "Unsichtbar-Fix", true, "Behebt unsichtbare Masked nach dem Öffnen/Schließen der Schiffstür (MoreCompany).");
            vanillaSpawns = c.Bind(S, "Spawns wie im Spiel", false, "Spawn-Regeln des Moduls aus: Masked kommen nur dort, wo sie im Spiel vorgesehen sind.");
            useRarity = c.Bind(S, "Eigene Häufigkeit", false, "Aus = so häufig wie der Bracken; an = Wert aus \"Häufigkeit\".");
            rarity = c.Bind(S, "Häufigkeit", 15, new ConfigDescription("Spawn-Gewicht (höher = öfter), nur mit \"Eigene Häufigkeit\".", new AcceptableValueRange<int>(0, 1000)));
            outside = c.Bind(S, "Auch draußen", false, "Masked dürfen auch draußen spawnen.");
            maxCount = c.Bind(S, "Höchstzahl", 3, new ConfigDescription("Mehr Masked kommen nicht aus den Lüftungen (Besessene zählen nicht).", new AcceptableValueRange<int>(0, 20)));
            power = c.Bind(S, "Stärke-Punkte", 1f, new ConfigDescription("So viel vom Monster-Budget des Mondes kostet ein Masked (höher = weniger Monster).", new AcceptableValueRange<float>(0f, 10f)));
            boostPower = c.Bind(S, "Mond-Budget erhöhen", false, "Erhöht das Monster-Budget um Höchstzahl × Stärke-Punkte (mehr Monster insgesamt).");

            var h = LethalFlowPlugin.H;
            h.PatchAll(typeof(MaskedCrew));
            if (invisibleFix.Value) h.Patch(AccessTools.Method(typeof(EnemyAI), "EnableEnemyMesh"), prefix: new HarmonyMethod(typeof(MaskedCrew), nameof(StupidFix)));
            if (mines.Value)
            {
                h.Patch(AccessTools.Method(typeof(Landmine), "OnTriggerEnter"), postfix: new HarmonyMethod(typeof(MaskedCrew), nameof(MineEnter)));
                h.Patch(AccessTools.Method(typeof(Landmine), "OnTriggerExit"), postfix: new HarmonyMethod(typeof(MaskedCrew), nameof(MineExit)));
            }
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Masked-Crew: aktiv.");
        }

        private static GameObject Mask(MaskedPlayerEnemy m, string name) { var t = m.transform.Find(MaskPath + name); return t != null ? t.gameObject : null; }

        // ---------- Aussehen ----------
        [HarmonyPatch(typeof(MaskedPlayerEnemy), "Start"), HarmonyPostfix]
        private static void RemoveMask(MaskedPlayerEnemy __instance)
        {
            if (!removeMasks.Value && !revealMasks.Value) return;
            Mask(__instance, "HeadMaskComedy")?.SetActive(false);
            Mask(__instance, "HeadMaskTragedy")?.SetActive(false);
        }

        // 0.80: Der HOST würfelt das Vorbild (zufälliger LEBENDER Mitspieler) und schickt es an alle ("masked.who"),
        // damit alle denselben Anzug und dasselbe Namensschild sehen. Vorher würfelte jeder PC selbst mit festem Startwert
        // und konnte einen toten Spieler treffen: Liegt dessen Leiche noch, macht das Spiel den Masked UNSICHTBAR und
        // friert ihn ein (SetVisibilityOfMaskedEnemy / Update) – so in der Praktikanten-Mission (4 Masked auf einmal).
        private static readonly HashSet<int> ours = new HashSet<int>();                       // von uns zugeteilt (nicht aus einer Leiche entstanden)
        private static readonly Dictionary<ulong, (int idx, string name)> pending = new Dictionary<ulong, (int, string)>();
        /// <summary>0.80: angezeigter Name eines Masked (leer = kein Schild). Auch für Ping.</summary>
        internal static readonly Dictionary<int, string> ShownName = new Dictionary<int, string>();
        // erfundene Namen im Stil von Steam-Namen (keine echten Personen)
        private static readonly string[] Fake = { "Kev", "xXSlayerXx", "Mo", "Jonas_99", "Lukas", "Finn", "Ben", "toaster", "Snacky", "NoScope", "Paul", "Elias", "Tim", "Luca", "Max", "Dodo", "Felix", "Noah", "Leon", "Jan", "Nico", "GamerTom", "Kalle", "Bruno", "Pixel", "Schnitzel", "Hannes", "Ole", "Mika", "Emil", "Theo", "Ricky", "Lenny", "Tobi", "Basti", "ZeroCool", "Moritz", "Sven", "Henry", "Kai" };  // Client: Zuteilung kam vor dem Masked an
        private static bool netHooked;

        private static void HookNet()
        {
            if (netHooked) return;
            netHooked = true;
            Net.Messages.On("masked.who", r =>
            {
                r.ReadValueSafe(out ulong id); r.ReadValueSafe(out int idx); r.ReadValueSafe(out string nm2);
                var nm = Unity.Netcode.NetworkManager.Singleton;
                if (nm != null && nm.SpawnManager != null && nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no) && no != null)
                {
                    var m = no.GetComponent<MaskedPlayerEnemy>();
                    if (m != null) { Apply(m, idx, nm2); return; }
                }
                pending[id] = (idx, nm2);
            });
            Net.Messages.OnReset += () => { pending.Clear(); ours.Clear(); firstUpdateDone.Clear(); ShownName.Clear(); };
        }

        [HarmonyPatch(typeof(MaskedPlayerEnemy), "Update"), HarmonyPostfix]
        private static void AssignPlayer(MaskedPlayerEnemy __instance)
        {
            HookNet();
            if (__instance.mimickingPlayer != null && !ours.Contains(__instance.GetInstanceID())) { firstUpdateDone.Add(__instance.GetInstanceID()); return; }   // aus einer Leiche entstanden: wie im Spiel
            if (firstUpdateDone.Contains(__instance.GetInstanceID())) return;
            var sor = StartOfRound.Instance;
            if (sor == null || __instance.NetworkObject == null) return;
            if (!__instance.IsServer)
            {
                if (pending.TryGetValue(__instance.NetworkObjectId, out var pi)) { pending.Remove(__instance.NetworkObjectId); Apply(__instance, pi.idx, pi.name); }
                return;   // sonst auf die Nachricht des Hosts warten
            }
            var alive = new List<int>();
            for (int i = 0; i < sor.allPlayerScripts.Length; i++)
            {
                var p = sor.allPlayerScripts[i];
                if (p != null && p.isPlayerControlled && !p.isPlayerDead) alive.Add(i);
            }
            if (alive.Count == 0)
                for (int i = 0; i < sor.allPlayerScripts.Length; i++)
                    if (sor.allPlayerScripts[i] != null && sor.allPlayerScripts[i].isPlayerControlled) alive.Add(i);
            if (alive.Count == 0) alive.Add(0);
            int idx = alive[Random.Range(0, alive.Count)];
            string shown = "";
            if (names.Value == NameMode.Mitspieler) shown = sor.allPlayerScripts[idx].playerUsername ?? "";
            else if (names.Value == NameMode.Zufallsname)
            {
                // nicht zweimal derselbe Name gleichzeitig und kein Name eines echten Mitspielers
                var used = new HashSet<string>(ShownName.Values);
                foreach (var p in sor.allPlayerScripts) if (p != null && p.isPlayerControlled) used.Add(p.playerUsername);
                var free = new List<string>(); foreach (var f in Fake) if (!used.Contains(f)) free.Add(f);
                shown = free.Count > 0 ? free[Random.Range(0, free.Count)] : Fake[Random.Range(0, Fake.Length)];
            }
            Apply(__instance, idx, shown);
            ulong nid = __instance.NetworkObjectId;
            Net.Messages.SendToClients("masked.who", 32 + shown.Length * 4, w => { w.WriteValueSafe(nid); w.WriteValueSafe(idx); w.WriteValueSafe(shown); });
        }

        private static void Apply(MaskedPlayerEnemy m, int idx, string shown)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || idx < 0 || idx >= sor.allPlayerScripts.Length) return;
            firstUpdateDone.Add(m.GetInstanceID());
            ours.Add(m.GetInstanceID());
            m.mimickingPlayer = sor.allPlayerScripts[idx];
            try { m.SetSuit(m.mimickingPlayer.currentSuitID); } catch { }
            m.SetEnemyOutside(m.isOutside);
            ShownName[m.GetInstanceID()] = shown ?? "";
            if (!string.IsNullOrEmpty(shown)) MaskName.For(m, shown);
        }

        // Unsichtbar-Schutz: von uns zugeteilte Masked bleiben sichtbar, auch wenn die Leiche ihres Vorbilds noch liegt
        [HarmonyPatch(typeof(MaskedPlayerEnemy), "SetVisibilityOfMaskedEnemy"), HarmonyPrefix]
        private static bool KeepVisible(MaskedPlayerEnemy __instance)
        {
            if (!ours.Contains(__instance.GetInstanceID())) return true;
            if (!__instance.enemyEnabled) { __instance.enemyEnabled = true; __instance.EnableEnemyMesh(true); }
            return false;
        }

        [HarmonyPatch(typeof(MaskedPlayerEnemy), "OnDestroy"), HarmonyPostfix]
        private static void Destroyed(MaskedPlayerEnemy __instance) { firstUpdateDone.Remove(__instance.GetInstanceID()); ours.Remove(__instance.GetInstanceID()); ShownName.Remove(__instance.GetInstanceID()); }

        [HarmonyPatch(typeof(MaskedPlayerEnemy), "SetHandsOutClientRpc"), HarmonyPrefix]
        private static void HandsOut(ref bool setOut, MaskedPlayerEnemy __instance)
        {
            var mask = Mask(__instance, "HeadMaskComedy");
            if (revealMasks.Value && mask != null && !mask.activeSelf && __instance.currentBehaviourStateIndex == 1)
                __instance.StartCoroutine(Fade(mask, true, 1f));
            if (removeArms.Value) setOut = false;
        }

        [HarmonyPatch(typeof(MaskedPlayerEnemy), "DoAIInterval"), HarmonyPostfix]
        private static void HideMask(MaskedPlayerEnemy __instance)
        {
            if (!revealMasks.Value || __instance.targetPlayer != null) return;
            var mask = Mask(__instance, "HeadMaskComedy");
            if (mask != null && mask.activeSelf) __instance.StartCoroutine(Fade(mask, false, 1f));
        }

        private static IEnumerator Fade(GameObject mask, bool fadeIn, float duration)
        {
            float t = 0f;
            mask.SetActive(true);
            float a = fadeIn ? 0.095f : 0.215f, b = fadeIn ? 0.215f : 0.095f;
            while (t < duration)
            {
                t += Time.deltaTime;
                mask.transform.localPosition = new Vector3(-0.009f, 0.143f, Mathf.Lerp(a, b, t / duration));
                yield return null;
            }
            if (!fadeIn) mask.SetActive(false);
        }

        public static void StupidFix(EnemyAI __instance)
        {
            if (__instance is MaskedPlayerEnemy m)
            {
                m.skinnedMeshRenderers = m.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>();
                m.meshRenderers = m.gameObject.GetComponentsInChildren<MeshRenderer>();
            }
        }

        // ---------- Spawns ----------
        [HarmonyPatch(typeof(Terminal), "Start"), HarmonyPostfix]
        private static void FindPrefabs(Terminal __instance)
        {
            foreach (var lvl in __instance.moonsCatalogueList)
                foreach (var e in lvl.Enemies)
                {
                    if (e?.enemyType == null) continue;
                    if (e.enemyType.enemyName == "Masked") maskedPrefab = e;
                    else if (e.enemyType.enemyName == "Flowerman") flowerPrefab = e;
                }
        }

        private static bool IsMasked(SpawnableEnemyWithRarity e) => e?.enemyType != null && e.enemyType.enemyName == "Masked";

        // 0.80.3: Der Host ändert die Monster-Liste des Mondes (Masked ans Ende). Clients hatten die alte Liste ->
        // EnemyVent.SyncVentSpawnTimeClientRpc mit Index außerhalb der Liste (Fehler im Log eines Mitspielers, Lüftung zeigt falsches Monster).
        // Clients spiegeln jetzt dieselbe Listen-Änderung beim Laden des Mondes.
        [HarmonyPatch(typeof(RoundManager), "GenerateNewLevelClientRpc"), HarmonyPostfix]
        private static void MirrorList(RoundManager __instance)
        {
            try
            {
                if (__instance.IsServer || maskedPrefab == null || !Net.HostSync.GetBool("masked.spawns")) return;
                var lvl = __instance.currentLevel;
                if (lvl == null) return;
                lvl.Enemies.RemoveAll(IsMasked);
                lvl.Enemies.Add(maskedPrefab);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Masked-Crew: Liste nicht gespiegelt: " + e.Message); }
        }

        [HarmonyPatch(typeof(RoundManager), "BeginEnemySpawning"), HarmonyPrefix]
        private static void SpawnRates(RoundManager __instance)
        {
            if (vanillaSpawns.Value || maskedPrefab == null) return;
            var lvl = __instance.currentLevel;
            if (lvl == null) return;
            try
            {
                var flower = lvl.Enemies.Find(e => e?.enemyType != null && e.enemyType.enemyName == "Flowerman") ?? flowerPrefab;
                maskedPrefab.enemyType.enemyPrefab.GetComponent<EnemyAI>().enemyHP = health.Value;
                float budget = 0f;
                foreach (var e in lvl.Enemies.FindAll(IsMasked)) budget -= e.enemyType.MaxCount * e.enemyType.PowerLevel;
                lvl.Enemies.RemoveAll(IsMasked);
                lvl.Enemies.Add(maskedPrefab);
                if (outside.Value)
                {
                    lvl.OutsideEnemies.RemoveAll(IsMasked); lvl.OutsideEnemies.Add(maskedPrefab);
                    lvl.DaytimeEnemies.RemoveAll(IsMasked); lvl.DaytimeEnemies.Add(maskedPrefab);
                }
                maskedPrefab.enemyType.PowerLevel = power.Value;
                if (flower != null) maskedPrefab.enemyType.probabilityCurve = flower.enemyType.probabilityCurve;
                maskedPrefab.enemyType.isOutsideEnemy = outside.Value;
                maskedPrefab.enemyType.MaxCount = maxCount.Value;
                maskedPrefab.rarity = useRarity.Value || flower == null ? rarity.Value : flower.rarity;
                budget += maskedPrefab.enemyType.MaxCount * power.Value;
                if (boostPower.Value)
                {
                    lvl.maxEnemyPowerCount += (int)budget;
                    lvl.maxDaytimeEnemyPowerCount += (int)budget;
                    lvl.maxOutsideEnemyPowerCount += (int)budget;
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Masked-Crew: Spawn-Werte nicht gesetzt: " + e.Message); }
        }

        // ---------- Minen ----------
        public static void MineEnter(Collider other, Landmine __instance)
        {
            if (__instance.hasExploded || __instance.pressMineDebounceTimer > 0f || !other.CompareTag("Player") || !other.name.StartsWith("Masked")) return;
            __instance.pressMineDebounceTimer = 0.5f;
            __instance.PressMineServerRpc();
        }

        public static void MineExit(Collider other, Landmine __instance)
        {
            if (__instance.hasExploded || !__instance.mineActivated || !other.CompareTag("Player") || !other.name.StartsWith("Masked")) return;
            __instance.TriggerMineOnLocalClientByExiting();
        }
    }
    /// <summary>0.80: Namensschild über einem Masked – Kopie des Schilds seines Vorbilds, verhält sich wie ein Spieler-Schild
    /// (Namensschilder-Modul: Sichtweite/Größe/Ausblenden), damit man Masked daran NICHT erkennt.</summary>
    internal sealed class MaskName : MonoBehaviour
    {
        private MaskedPlayerEnemy m;
        private Transform head, plate;
        private CanvasGroup alpha;
        private TMPro.TextMeshProUGUI text;
        private float look;
        private GameObject go;

        private static string Rel(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent) parts.Insert(0, x.name);
            return string.Join("/", parts);
        }

        private void OnDestroy() { if (go != null) Destroy(go); }

        private string shown;
        internal static void For(MaskedPlayerEnemy m, string shown)
        {
            var old = m.GetComponent<MaskName>();
            if (old != null) Destroy(old);
            var mn = m.gameObject.AddComponent<MaskName>(); mn.m = m; mn.shown = shown;
        }

        private void Start()
        {
            var mp = m != null ? m.mimickingPlayer : null;
            if (mp == null || mp.usernameCanvas == null || mp.usernameBillboard == null) { Destroy(this); return; }
            // Schild-Teile: Canvas und gedrehtes/skaliertes Billboard (eins kann im anderen liegen) – das obere kopieren
            Transform cv = mp.usernameCanvas.transform, bb = mp.usernameBillboard, root = bb.IsChildOf(cv) ? cv : cv.IsChildOf(bb) ? bb : cv;
            string rel = bb == root ? null : Rel(root, bb);
            go = Instantiate(root.gameObject);   // ohne Eltern: Größe des Masked (Riesen-Mission) wirkt nicht mit
            go.name = "LFMaskedName";
            foreach (Transform c in go.GetComponentsInChildren<Transform>(true)) if (c != null && c.name.StartsWith("LFSprech")) Destroy(c.gameObject);
            plate = rel == null ? go.transform : go.transform.Find(rel);
            if (plate == null) plate = go.transform;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
            alpha = go.GetComponentInChildren<CanvasGroup>(true);
            text = go.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
            if (text != null) { text.text = shown; text.enabled = true; }
            head = m.transform.Find("ScavengerModel/metarig/spine/spine.001/spine.002/spine.003/spine.004");
        }

        private void LateUpdate()
        {
            if (m == null) { Destroy(this); return; }
            if (plate == null || go == null) return;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            bool show = !m.isEnemyDead && m.enemyEnabled && me != null && me.gameplayCamera != null;
            var pos = head != null ? head.position : m.transform.position + Vector3.up * 2f;
            plate.position = new Vector3(pos.x, pos.y + 0.55f, pos.z);
            float d = show ? Vector3.Distance(me.gameplayCamera.transform.position, plate.position) : 999f;
            float a = 0f;
            if (show)
            {
                bool feel = Feel.Nameplates.distance != null;
                if (feel && Feel.Nameplates.hide.Value) a = 0f;
                else if (feel && Feel.Nameplates.distance.Value > 0f) a = d < Feel.Nameplates.distance.Value ? 1f : 0f;
                else
                {
                    // wie im Spiel: Name erscheint, wenn man den Masked ansieht, und verblasst dann
                    var cam = me.gameplayCamera.transform;
                    if (d < 15f && Vector3.Angle(cam.forward, plate.position - cam.position) < 8f) look = 1f;
                    look = Mathf.Max(0f, look - Time.deltaTime);
                    a = look;
                }
                float k = feel ? Feel.Nameplates.scale.Value * (Feel.Nameplates.scaleWithDistance.Value ? 1f + Mathf.Max(0f, (d - 4f) * 0.11f) : 1f) : 1f;
                plate.localScale = new Vector3(-0.0025f, 0.0025f, 0.0025f) * k;
                if (me.localVisorTargetPoint != null) plate.LookAt(me.localVisorTargetPoint);
            }
            if (alpha != null) alpha.alpha = a;
            if (go.activeSelf != (a > 0f)) go.SetActive(a > 0f);
        }
    }

}

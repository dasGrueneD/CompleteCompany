// Tod-Modul: Monstern zuschauen (0.30, eigene Fassung von SpectateEnemies 2.8.1 von AllToasters/ZetaArcade, MIT).
// Als Toter: [E] wechselt zwischen Mitspielern und Monstern. Bei Monstern schaltet Linksklick zum nächsten Monster,
// das Mausrad zoomt (1x–10x), [F] schaltet eine Lampe an der Zuschau-Kamera an/aus (auch bei Mitspielern).
// Tagsüber-Monster (Vögel, Bienen …), Geschütze und Minen sind standardmäßig aus (einstellbar).
// Weggelassen: das Fenster zum Ein-/Ausschalten einzelner Monster (dafür Config) und die InputUtils-Tasten.

using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Death
{
    internal static class WatchMonsters
    {
        private static BepInEx.Configuration.ConfigEntry<bool> daytime, turrets, mines, showKeys;
        private static BepInEx.Configuration.ConfigEntry<string> keySwap, keyLight;
        private static InputAction swap, light, zoomIn, zoomOut;
        private static System.Action<PlayerControllerB> raycast;
        private static System.Action<HUDManager, string> tip;

        internal static bool Watching;
        private static Component target;
        private static float zoom = 1f;
        internal static Component Target => Watching ? target : null;
        internal static bool Active { get; private set; }

        internal static void Install()
        {
            const string sec = "Monstern zuschauen";
            daytime = LethalFlowPlugin.Cfg.Bind(sec, "Tagsüber-Monster", false, "Auch Vögel, Bienen, Heuschrecken usw. zum Zuschauen anbieten.");
            turrets = LethalFlowPlugin.Cfg.Bind(sec, "Geschütze", false, "Auch Geschütze anbieten.");
            mines = LethalFlowPlugin.Cfg.Bind(sec, "Minen", false, "Auch Landminen anbieten.");
            showKeys = LethalFlowPlugin.Cfg.Bind(sec, "Tasten anzeigen", true, "Als Toter stehen die Tasten rechts auf dem Bildschirm.");
            // 0.68: Tasten im Reiter „Tasten“ (alte Werte werden einmal übernommen), Zoom jetzt auch umstellbar
            keySwap = LethalFlowPlugin.Cfg.Bind(sec, "Taste Wechseln", "<Keyboard>/e", "alt, steht jetzt unter [Tasten]");
            keyLight = LethalFlowPlugin.Cfg.Bind(sec, "Taste Lampe", "<Mouse>/rightButton", "alt, steht jetzt unter [Tasten]");
            const string dead = "Als Toter beim Zuschauen.";
            swap = Menu.FlowKeys.Register("zuschauen-wechseln", "Zuschauen: Spieler/Monster wechseln", dead, "Tot", "<Keyboard>/e", "", Menu.FlowKeys.Adopt(keySwap)).Action;
            // Die Lampe lag auf der rechten Maustaste, wie die Abstimmung „früher losfliegen“. Neue Zeile mit Standard F;
            // wer selbst eine andere Taste gewählt hatte, behält sie.
            var oldLight = LethalFlowPlugin.Cfg.Bind(Menu.FlowKeys.Section, "zuschauen-lampe", "<Mouse>/rightButton", "alt, ersetzt durch zuschauen-licht");
            string own = Menu.FlowKeys.Adopt(oldLight), older = Menu.FlowKeys.Adopt(keyLight);   // beide Zeilen entfernen
            own = own ?? older;
            if (own == "<Mouse>/rightButton") own = null;
            light = Menu.FlowKeys.Register("zuschauen-licht", "Zuschauen: Lampe", dead, "Tot", "<Keyboard>/f", "", own).Action;
            zoomIn = Menu.FlowKeys.Register("zuschauen-naeher", "Zuschauen: näher", dead, "Tot", "<Mouse>/scroll/up").Action;
            zoomOut = Menu.FlowKeys.Register("zuschauen-weiter", "Zuschauen: weiter weg", dead, "Tot", "<Mouse>/scroll/down").Action;
            swap.performed += c => { if (CanAct(out var me)) Toggle(me); };
            light.performed += c => { if (CanAct(out _)) ToggleLight(); };
            zoomIn.performed += c => { if (Watching) zoom = Mathf.Max(1f, zoom - 0.1f); };
            zoomOut.performed += c => { if (Watching) zoom = Mathf.Min(10f, zoom + 0.1f); };


            raycast = AccessTools.MethodDelegate<System.Action<PlayerControllerB>>(AccessTools.Method(typeof(PlayerControllerB), "RaycastSpectateCameraAroundPivot"));
            tip = AccessTools.MethodDelegate<System.Action<HUDManager, string>>(AccessTools.Method(typeof(HUDManager), "DisplaySpectatorTip"));
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "SpectateNextPlayer"), prefix: new HarmonyMethod(typeof(WatchMonsters), nameof(BlockNextPlayer)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "ActivateItem_performed"), prefix: new HarmonyMethod(typeof(WatchMonsters), nameof(Click)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "LateUpdate"), postfix: new HarmonyMethod(typeof(WatchMonsters), nameof(Camera)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(WatchMonsters), nameof(Hud)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "ShipLeave"), postfix: new HarmonyMethod(typeof(WatchMonsters), nameof(Stop)));
            Net.Messages.OnReset += Stop;
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Monstern zuschauen: aktiv.");
        }

        private static bool CanAct(out PlayerControllerB me)
        {
            me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            return me != null && me.isPlayerDead && StartOfRound.Instance != null && !StartOfRound.Instance.shipIsLeaving && !me.quickMenuManager.isMenuOpen && !(HUDManager.Instance != null && HUDManager.Instance.typingIndicator.enabled);
        }

        internal static void Stop() { Watching = false; target = null; }

        // ---------- Liste ----------
        private static List<Component> Candidates()
        {
            var list = new List<Component>();
            var rm = RoundManager.Instance;
            if (rm != null && rm.SpawnedEnemies != null)
                foreach (var e in rm.SpawnedEnemies)
                {
                    if (e == null || e.isEnemyDead || e.enemyType == null) continue;
                    if (e.enemyType.isDaytimeEnemy && !daytime.Value) continue;
                    list.Add(e);
                }
            if (turrets.Value) list.AddRange(Object.FindObjectsOfType<Turret>());
            if (mines.Value) list.AddRange(Object.FindObjectsOfType<Landmine>().Where(m => m != null && !m.hasExploded));
            return list;
        }

        private static bool Valid(Component c) => c != null && !(c is EnemyAI e && (e.isEnemyDead || !e.gameObject.activeInHierarchy));

        private static void Next()
        {
            var list = Candidates();
            if (list.Count == 0) { Watching = false; target = null; Tip(L.T("Keine Monster zum Zuschauen.", "No monsters to watch.")); return; }
            int i = target != null ? list.IndexOf(target) : -1;
            target = list[(i + 1) % list.Count];
        }

        private static void Toggle(PlayerControllerB me)
        {
            if (!Watching)
            {
                if (Skills.Skills.Active && !Skills.Skills.Has("CRW-13")) { Tip(L.T("Erst im Skill-Tree freischalten: Geisterkamera.", "Unlock it in the skill tree first: Ghost Camera.")); return; }   // 0.69
                var list = Candidates();
                if (list.Count == 0) { Tip(L.T("Keine Monster zum Zuschauen.", "No monsters to watch.")); return; }
                if (!Valid(target) || !list.Contains(target))
                {
                    Vector3 from = me.spectatedPlayerScript != null ? me.spectatedPlayerScript.transform.position : me.spectateCameraPivot.position;
                    target = list.OrderBy(c => (c.transform.position - from).sqrMagnitude).First();
                }
                Watching = true;
                me.spectatedPlayerScript = null;
            }
            else
            {
                Watching = false;
                me.spectatedPlayerScript = me.playersManager.allPlayerScripts.FirstOrDefault(x => x != null && !x.isPlayerDead && x.isPlayerControlled);
                if (me.spectatedPlayerScript != null && HUDManager.Instance != null) HUDManager.Instance.SetSpectatingTextToPlayer(me.spectatedPlayerScript);
            }
        }

        private static void ToggleLight()
        {
            var cam = StartOfRound.Instance.spectateCamera;
            var l = cam != null ? cam.GetComponent<Light>() : null;
            if (l != null) l.enabled = !l.enabled;
        }

        private static void Tip(string s) { if (HUDManager.Instance != null) tip(HUDManager.Instance, s); }

        // ---------- Patches ----------
        private static bool BlockNextPlayer() => !Watching;

        private static void Click(PlayerControllerB __instance, InputAction.CallbackContext context)
        {
            if (!Watching || !context.performed || !__instance.IsOwner || !__instance.isPlayerDead) return;
            Next();
        }

        private static string Name(Component c)
        {
            if (c is MaskedPlayerEnemy m && m.mimickingPlayer != null) return m.mimickingPlayer.playerUsername;
            if (c is EnemyAI e) return e.enemyType != null ? e.enemyType.enemyName : "Monster";
            if (c is Turret) return L.T("Geschütz", "Turret");
            if (c is Landmine) return "Mine";
            return "?";
        }

        private static Vector3? Pos(Component c)
        {
            if (c is EnemyAI e) return e.eye != null ? e.eye.position : e.transform.position;
            if (c is Turret t) return t.centerPoint != null ? t.centerPoint.position : t.transform.position;
            return c != null ? c.transform.position : (Vector3?)null;
        }

        private static void Camera(PlayerControllerB __instance)
        {
            if (!Watching || GameNetworkManager.Instance == null || __instance != GameNetworkManager.Instance.localPlayerController) return;
            if (!__instance.isPlayerDead) { Stop(); return; }
            if (!Valid(target)) { Next(); if (!Watching) return; }
            var pos = Pos(target);
            if (!pos.HasValue) { Next(); return; }
            if (target is DressGirlAI girl) girl.EnableEnemyMesh(true, true);
            __instance.spectateCameraPivot.position = pos.Value;
            raycast(__instance);
            var cam = __instance.spectateCameraPivot.GetComponentInChildren<UnityEngine.Camera>();
            if (cam != null) cam.transform.localPosition = Vector3.back * (zoom + 0.5f);
            if (HUDManager.Instance != null)
            {
                string extra = target is DressGirlAI g2 ? (g2.targetPlayer != null ? L.T($"\n(Ziel: {g2.targetPlayer.playerUsername})", $"\n(target: {g2.targetPlayer.playerUsername})") : L.T("\n(kein Ziel)", "\n(no target)")) : "";
                HUDManager.Instance.spectatingPlayerText.text = L.T($"(Zuschauen: {Name(target)}) [{zoom:F1}x]{extra}", $"(Watching: {Name(target)}) [{zoom:F1}x]{extra}");
            }
        }

        // Tastennamen merken: ToHumanReadableString in jedem Frame kostete messbar Leistung
        private static readonly Dictionary<string, string> keyNames = new Dictionary<string, string>();
        private static string KeyName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "?";
            if (!keyNames.TryGetValue(path, out var n))
                keyNames[path] = n = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            return n;
        }

        private static string vanillaText, pad = "";

        private static void Hud(HUDManager __instance)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me == null || !me.isPlayerDead) return;
            if (StartOfRound.Instance.shipIsLeaving)
            {
                Stop();
                var l = StartOfRound.Instance.spectateCamera != null ? StartOfRound.Instance.spectateCamera.GetComponent<Light>() : null;
                if (l != null) l.enabled = false;
                return;
            }
            if (!showKeys.Value) return;
            string k(InputAction a) => a.bindings.Count > 0 ? KeyName(a.bindings[0].effectivePath) : "?";
            // Unsere Zeilen beginnen immer in Zeile 7. Vanilla schrumpft seinen Text nach der eigenen Stimme von zwei Zeilen
            // auf eine, sonst rutschen unsere Zeilen auf „(1/2 Votes)“.
            var text = __instance.holdButtonToEndGameEarlyText;
            if (text.text != vanillaText)
            {
                vanillaText = text.text;
                pad = new string('\n', Mathf.Max(2, 7 - text.GetTextInfo(vanillaText).lineCount));
            }
            text.text += pad + (Watching
                ? L.T($"Mitspieler zuschauen: [{k(swap)}]\nNächstes Monster: [Linksklick]\nLampe: [{k(light)}]\nZoom: [Mausrad]", $"Watch teammates: [{k(swap)}]\nNext monster: [Left click]\nLight: [{k(light)}]\nZoom: [Mouse wheel]")
                : L.T($"Monstern zuschauen: [{k(swap)}]\nLampe: [{k(light)}]", $"Watch monsters: [{k(swap)}]\nLight: [{k(light)}]"));
        }
    }
}

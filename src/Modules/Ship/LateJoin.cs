// Später beitreten (0.72.2 17.11.): Mitspieler können auch nach dem ersten Hebelzug noch joinen,
// solange das Schiff im Orbit ist. Vanilla verlässt der Host beim ersten Start die Steam-Lobby (LeaveLobbyAtGameStart)
// und lehnt danach jede Verbindung ab ("Game has already started!").
//  - Host: Lobby bleibt bestehen; im Orbit offen, gelandet zu (Steam-"joinable").
//  - Verbindung: im Orbit wird "Spiel läuft schon" für die Prüfung ignoriert, gelandet bleibt die Absage.
//  - "Freunde einladen" im Pausenmenü geht im Orbit wieder.
//  - Nachzügler: übernimmt "Spiel läuft schon" vom Host (HostSync "game.started"), damit Hebel/Anzeigen wie bei allen sind.
//  - Abgleich beim Beitritt (JoinSync.cs): Ein einziges kaputtes Netzwerk-Objekt beim Host lässt ihn sonst ganz ausfallen.
// Nur der HOST braucht die Einstellung an; alle anderen Daten (Geld, Quote, Mond, Möbel) schickt Vanilla beim Verbinden.

using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Ship
{
    internal static class LateJoin
    {
        internal static BepInEx.Configuration.ConfigEntry<bool> on;

        internal static void Install()
        {
            on = LethalFlowPlugin.Cfg.Bind("Später beitreten", "Im Orbit beitreten erlaubt", true,
                "[Host] Mitspieler können auch nach dem ersten Flug noch joinen, solange das Schiff im Orbit ist (gelandet nicht).");
            HostSync.Register("game.started", () => GameNetworkManager.Instance != null && GameNetworkManager.Instance.gameHasStarted ? 1f : 0f, 0f);
            HostSync.OnSynced += () =>
            {
                var g = GameNetworkManager.Instance;
                if (g != null && !HostSync.IsHost && HostSync.GetBool("game.started") && !g.gameHasStarted) g.gameHasStarted = true;
            };
            var h = LethalFlowPlugin.H;
            var t = typeof(LateJoin);
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "LeaveLobbyAtGameStart"), prefix: new HarmonyMethod(t, nameof(KeepLobby)));
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "ConnectionApproval"),
                prefix: new HarmonyMethod(t, nameof(ApprovalPre)) { priority = Priority.First },
                postfix: new HarmonyMethod(t, nameof(ApprovalPost)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(QuickMenuManager), "InviteFriendsButton"), prefix: new HarmonyMethod(t, nameof(Invite)));
            JoinSync.Install(h);
            var go = new GameObject("LethalFlow.LateJoin") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            LethalFlowPlugin.Log.LogInfo("Später beitreten: aktiv.");
        }

        /// <summary>Darf gerade jemand dazukommen? (nur Host sinnvoll)</summary>
        internal static bool Open
        {
            get
            {
                var sor = StartOfRound.Instance;
                return on.Value && sor != null && sor.inShipPhase && !sor.shipIsLeaving && !sor.firingPlayersCutsceneRunning && !sor.newGameIsLoading;
            }
        }

        public static bool KeepLobby() => !on.Value;   // an = Lobby NICHT verlassen

        private static bool faked;
        public static void ApprovalPre()
        {
            faked = false;
            var g = GameNetworkManager.Instance;
            if (g == null || !g.gameHasStarted || !Open) return;
            g.gameHasStarted = false; faked = true;
        }

        public static void ApprovalPost(NetworkManager.ConnectionApprovalResponse response)
        {
            var g = GameNetworkManager.Instance;
            if (faked && g != null) g.gameHasStarted = true;
            if (faked && response != null && response.Approved) LethalFlowPlugin.Log.LogInfo("Später beitreten: Nachzügler im Orbit zugelassen.");
            faked = false;
        }

        public static bool Invite()
        {
            var g = GameNetworkManager.Instance;
            if (g == null || !g.gameHasStarted || !NetworkManager.Singleton.IsServer || !Open) return true;
            g.InviteFriendsUI();
            return false;
        }

        private sealed class Runner : MonoBehaviour
        {
            private float next;
            private int last = -1;

            private void Update()
            {
                JoinSync.Tick();
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 1f;
                var g = GameNetworkManager.Instance;
                var nm = NetworkManager.Singleton;
                if (g == null || nm == null || !nm.IsServer || !g.gameHasStarted || !g.currentLobby.HasValue) { last = -1; return; }
                bool open = Open;
                int want = open ? 1 : 0;
                if (want == last) return;
                last = want;
                try
                {
                    g.SetLobbyJoinable(open);
                    var qm = Object.FindObjectOfType<QuickMenuManager>();
                    if (qm != null && qm.inviteFriendsTextAlpha != null) qm.inviteFriendsTextAlpha.alpha = open ? 1f : 0.2f;
                    LethalFlowPlugin.Log.LogInfo($"Später beitreten: Lobby {(open ? "offen (Orbit)" : "zu (gelandet)")}.");
                }
                catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Später beitreten: " + e.Message); }
            }
        }
    }
}

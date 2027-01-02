// Third Person beim Emoten (TooManyEmotes): Die Emote-Kamera und die normale Spielerkamera sind dort gleichzeitig an und zeichnen
// in dasselbe Bild. Wer zuletzt zeichnet, gewinnt. Solange die Emote-Kamera aktiv ist, bleibt die Spielerkamera deshalb aus.
// Dazu nach jedem Emote eine Zeile im Log, falls die Ansicht umgeschaltet wurde oder die Kamera an die Figur gesprungen ist.
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.EmoteFix
{
    internal static class EmoteView
    {
        internal static void Install()
        {
            var go = new GameObject("LFEmoteAnsicht") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<EmoteViewRunner>();
        }
    }

    internal sealed class EmoteViewRunner : MonoBehaviour
    {
        private Camera known, off;   // off = von uns abgeschaltete Spielerkamera
        private bool isEmote;
        private float started, lastSeen = -99f, distance;
        private int switches, jumps;
        private string hitBy;

        private void LateUpdate()
        {
            var sor = StartOfRound.Instance;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            var cam = sor != null ? sor.activeCamera : null;
            if (cam != known) { known = cam; isEmote = cam != null && cam.name == "EmoteCamera"; if (isEmote) Begin(cam); }

            bool on = isEmote && cam != null && cam.isActiveAndEnabled && me != null && !me.isPlayerDead;
            if (on)
            {
                Watch(cam);
                if (me.gameplayCamera != null && me.gameplayCamera.enabled) { off = me.gameplayCamera; off.enabled = false; }
                return;
            }
            // Nur zurückgeben, was wir genommen haben, und nur dem lebenden Spieler: im Zuschauer-Modus bleibt sie aus
            if (off != null)
            {
                if (me != null && !me.isPlayerDead && off == me.gameplayCamera && !Ship.DronePilot.Piloting) off.enabled = true;
                off = null;
            }
            if (started > 0f && Time.unscaledTime - lastSeen > 2f) Report();
        }

        private void Begin(Camera cam)
        {
            if (started > 0f) switches++;   // war weniger als 2 s weg
            else { started = Time.unscaledTime; switches = jumps = 0; hitBy = null; }
            distance = -cam.transform.localPosition.z;
        }

        private void Watch(Camera cam)
        {
            lastSeen = Time.unscaledTime;
            float d = -cam.transform.localPosition.z;
            if (distance - d > 0.4f)
            {
                jumps++;
                var pivot = cam.transform.parent;
                if (hitBy == null && pivot != null && Physics.Raycast(pivot.position, -pivot.forward, out var hit, 6f, LayerMask.GetMask("Room", "PlaceableShipObject", "Terrain", "MiscLevelGeometry")))
                    hitBy = $"{hit.collider.name} (Ebene {LayerMask.LayerToName(hit.collider.gameObject.layer)}{(hit.collider.isTrigger ? ", Auslöser" : "")})";
            }
            distance = d;
        }

        private void Report()
        {
            if (switches + jumps > 0)
                LethalFlowPlugin.Log.LogInfo($"Emote-Ansicht: {lastSeen - started:0} s, {switches} Mal kurz verlassen, {jumps} Sprünge zur Figur{(hitBy != null ? ", zuerst an " + hitBy : "")}.");
            started = 0f;
        }
    }
}

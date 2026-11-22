// Gameplay-Modul: Namensschilder (0.31, ersetzt NameplateTweaks 1.0.6 von taffyko)
// - Namensschilder der Mitspieler größer ("Größe", 1,5x) und in Sichtweite ("Sichtweite (m)", 20) immer sichtbar,
//   optional mit der Entfernung mitwachsen; das eigene Schild ist immer aus.
// - Sprech-Anzeige: das Push-to-Talk-Symbol des Spiels schwebt über dem Namen, solange jemand spricht
//   (Deckkraft je nach Lautstärke).
// - Fix aus dem Original: bei Push-to-Talk leuchtet das eigene Symbol in der Zuschauer-Liste beim Drücken der Taste.
// Rein lokal (nur Anzeige).

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class Nameplates
    {
        internal static ConfigEntry<bool> speaking, variableAlpha, speakAlways, hide, scaleWithDistance;
        internal static ConfigEntry<float> scale, distance;
        private static readonly Vector3 VanillaScale = new Vector3(-0.0025f, 0.0025f, 0.0025f);
        private static readonly AccessTools.FieldRef<HUDManager, Dictionary<Animator, PlayerControllerB>> boxes =
            AccessTools.FieldRefAccess<HUDManager, Dictionary<Animator, PlayerControllerB>>("spectatingPlayerBoxes");

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            speaking = c.Bind("Namensschilder", "Sprech-Anzeige", true, "Über dem Namen erscheint ein Mikrofon-Symbol, solange der Spieler spricht.");
            variableAlpha = c.Bind("Namensschilder", "Anzeige nach Lautstärke", true, "Das Sprech-Symbol ist kräftiger, je lauter jemand spricht.");
            speakAlways = c.Bind("Namensschilder", "Sprech-Anzeige ohne Namen", true, "Sprech-Symbol auch zeigen, wenn das Namensschild gerade nicht sichtbar ist.");
            hide = c.Bind("Namensschilder", "Namen ausblenden", false, "Namensschilder der Mitspieler gar nicht zeigen.");
            scale = c.Bind("Namensschilder", "Größe", 1.5f, new ConfigDescription("Größe der Namensschilder (1 = wie im Spiel).", new AcceptableValueRange<float>(0.5f, 4f)));
            distance = c.Bind("Namensschilder", "Sichtweite (m)", 20f, new ConfigDescription("Bis zu dieser Entfernung sind Namen sichtbar (0 = wie im Spiel). Das Schiff ist etwa 20 m lang.", new AcceptableValueRange<float>(0f, 100f)));
            scaleWithDistance = c.Bind("Namensschilder", "Mit Entfernung wachsen", false, "Namen werden mit der Entfernung größer und bleiben so gleich gut lesbar.");

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "Update"), postfix: new HarmonyMethod(typeof(Nameplates), nameof(PlayerUpdate)));
            h.Patch(AccessTools.Method(typeof(HUDManager), "UpdateSpectateBoxSpeakerIcons"), postfix: new HarmonyMethod(typeof(Nameplates), nameof(SpectateIcons)));
            LethalFlowPlugin.Log.LogInfo("Namensschilder: aktiv.");
        }

        public static void SpectateIcons(HUDManager __instance)
        {
            try
            {
                var settings = IngamePlayerSettings.Instance;
                if (settings == null || settings.settings == null || !settings.settings.pushToTalk) return;
                foreach (var kv in boxes(__instance))
                {
                    if (kv.Value == null || !kv.Value.IsOwner) continue;
                    var a = settings.playerInput != null && settings.playerInput.actions != null ? settings.playerInput.actions.FindAction("VoiceButton", false) : null;
                    kv.Key.SetBool("speaking", a != null && a.IsPressed());
                    break;
                }
            }
            catch { }
        }

        public static void PlayerUpdate(PlayerControllerB __instance)
        {
            try
            {
                if (__instance.usernameBillboard == null || __instance.playerGlobalHead == null) return;
                if (speaking.Value && __instance.isPlayerControlled) SpeakIcon.For(__instance);
                var head = __instance.playerGlobalHead.position;
                __instance.usernameBillboard.position = new Vector3(head.x, head.y + 0.55f, head.z);
                Signature.ApplyPlate(__instance);   // 0.71 KOS-9: Namensfarbe + Titel
                var me = StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null;
                if (hide.Value || __instance == me)
                {
                    __instance.usernameAlpha.alpha = 0f;
                    __instance.usernameBillboard.localScale = Vector3.zero;
                    return;
                }
                if (me == null || me.gameplayCamera == null) return;
                float d = Vector3.Distance(me.gameplayCamera.transform.position, __instance.usernameBillboard.position);
                if (d < distance.Value && __instance.isPlayerControlled)
                {
                    __instance.usernameAlpha.alpha = 1f;
                    __instance.usernameBillboardText.enabled = true;
                    __instance.usernameCanvas.gameObject.SetActive(true);
                }
                float k = scaleWithDistance.Value ? 1f + Math.Max(0f, (d - 4f) * 0.11f) : 1f;
                __instance.usernameBillboard.localScale = VanillaScale * scale.Value * k;
            }
            catch { }
        }
    }

    internal sealed class SpeakIcon : MonoBehaviour
    {
        private static readonly Dictionary<PlayerControllerB, SpeakIcon> all = new Dictionary<PlayerControllerB, SpeakIcon>();
        private static Sprite icon;
        private PlayerControllerB player;
        private GameObject item;
        private CanvasGroup group;

        internal static void For(PlayerControllerB p)
        {
            if (all.TryGetValue(p, out var s) && s != null) return;
            var go = new GameObject("LFSprechAnzeige");
            go.SetActive(false);
            s = go.AddComponent<SpeakIcon>();
            s.player = p;
            go.transform.SetParent(p.transform, false);
            all[p] = s;
            go.SetActive(true);
        }

        private static Sprite Icon()
        {
            if (icon != null) return icon;
            var ptt = GameObject.Find("PTTIcon");
            var img = ptt != null ? ptt.GetComponent<Image>() : null;
            if (img == null || img.sprite == null) return null;
            var t = img.sprite.texture;
            icon = Sprite.Create(t, new Rect(0f, 0f, Mathf.Min(260f, t.width), Mathf.Min(280f, t.height)), new Vector2(0.5f, 0.5f), 100f);
            return icon;
        }

        private void Awake()
        {
            // 0.31: TooManyEmotes kopiert den ganzen Spieler für die Emote-Vorschau – die Kopie hat kein player-Feld
            if (player == null || player.usernameBillboard == null) { Destroy(gameObject); return; }
            item = new GameObject("LFSprechSymbol", typeof(RectTransform));
            item.transform.SetParent(player.usernameBillboard, false);
            item.AddComponent<CanvasRenderer>();
            group = item.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            item.transform.localPosition = new Vector3(0f, 60f, 0f);
            var img = item.AddComponent<Image>();
            img.sprite = Icon();
            img.raycastTarget = false;
            if (img.sprite == null) img.enabled = false;
        }

        private static float Lexp(float a, float b, float t) => Mathf.Lerp(a, b, Mathf.Exp(-t));

        private void Update()
        {
            if (player == null || group == null || !Nameplates.speaking.Value) { Destroy(gameObject); return; }
            var v = player.voicePlayerState;
            if (v != null)
            {
                float n = Mathf.Clamp(v.Amplitude * 35f, 0f, 1f);
                if (Nameplates.variableAlpha.Value) group.alpha = Lexp(group.alpha, n, Time.deltaTime * (n > 0.01f ? 100f : 50f));
                else if (n > 0.05f) group.alpha = 1f;
                else if (n < 0.01f) group.alpha = 0f;
            }
            if (!Nameplates.speakAlways.Value) group.alpha = Math.Min(group.alpha, player.usernameAlpha.alpha);
            if (player.IsOwner || player.isPlayerDead || !player.isPlayerControlled) group.alpha = 0f;
        }

        private void OnDestroy()
        {
            if (player != null && all.TryGetValue(player, out var s) && s == this) all.Remove(player);
            if (item != null) Destroy(item);
        }
    }
}

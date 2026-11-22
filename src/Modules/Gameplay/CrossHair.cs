// Gameplay-Modul: Fadenkreuz
// Ersetzt CrossHair 1.1.x (CTNOriginals). Gleiches Aussehen (Text "-  +  -", Größe, Schatten, Farbe,
// Deckkraft) und gleiches Ausblenden beim Laufen, Sprinten, Springen, Klettern usw. mit denselben Zeiten.
//
// Verbessert gegenüber dem Original (eigene Umsetzung):
// - Statt 14 Reflection-Abfragen pro Frame (mit Boxing) werden die Spieler-Felder direkt gelesen.
// - Die Farbe wird mit Unitys eigener Funktion gelesen statt über System.Drawing.
// Rein lokal (nur die eigene Anzeige).

using GameNetcodeStuff;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class CrossHair
    {
        private struct Fade
        {
            public AccessTools.FieldRef<PlayerControllerB, bool> field;
            public float target, outTime, inTime, current, timer;
            public bool fading;
        }

        private static string text; private static float size; private static bool shadow, fadingEnabled;
        private static Color32 color; private static float alpha, shadowAlpha;
        private static TextMeshProUGUI main, shade;
        private static Fade[] fades;

        private static ConfigEntry<string> cText, cColor;
        private static ConfigEntry<float> cSize;
        private static ConfigEntry<bool> cShadow, cFade;
        private static ConfigEntry<int> cOpacity;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            cText = c.Bind("Fadenkreuz", "Text", "-  +  -", "Text des Fadenkreuzes (\\n für neue Zeile).");
            cSize = c.Bind("Fadenkreuz", "Größe", 50f, "Schriftgröße.");
            cShadow = c.Bind("Fadenkreuz", "Schatten", true, "Schatten hinter dem Fadenkreuz.");
            cColor = c.Bind("Fadenkreuz", "Farbe", "ffffff", "Farbe als Hex ohne #.");
            cOpacity = c.Bind("Fadenkreuz", "Deckkraft", 80, "Deckkraft 0–100 %.");
            cFade = c.Bind("Fadenkreuz", "Ausblenden", true, "Beim Laufen, Sprinten, Springen usw. ausblenden.");
            Read();
            // 0.44: Änderungen im Menü wirken sofort
            Menu.Live.On("Fadenkreuz", () => { Read(); Restyle(); });

            // Gleiche Felder und Zeiten wie im Original: (Feld, Ziel-Deckkraft, Ausblendzeit, Einblendzeit)
            fades = new[]
            {
                F("isWalking", 0.5f, 1f, 0.25f), F("isSprinting", 0.25f, 0.5f, 0.25f), F("isJumping", 0.1f, 0.05f, 1f),
                F("isFallingFromJump", 0.1f, 0.01f, 1f), F("isFallingNoJump", 0.1f, 0.01f, 1f), F("isCrouching", 0.5f, 0.5f, 1f),
                F("isClimbingLadder", 0.01f, 0.25f, 2f), F("twoHanded", 0.1f, 0.01f, 0.5f), F("performingEmote", 0.05f, 0.2f, 2f),
                F("isUnderwater", 0.025f, 0.1f, 1f), F("inTerminalMenu", 0f, 0.2f, 1.5f), F("isPlayerDead", 0.05f, 2.5f, 1f),
                F("hasBegunSpectating", 0f, 5f, 50f), F("isHoldingInteract", 0.1f, 0.5f, 0.5f),
            };

            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Start"), postfix: new HarmonyMethod(typeof(CrossHair), nameof(CreateUi)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "Update"), postfix: new HarmonyMethod(typeof(CrossHair), nameof(Tick)));
            LethalFlowPlugin.Log.LogInfo("Fadenkreuz: aktiv.");
        }

        private static void Read()
        {
            text = (cText.Value ?? "").Replace("\\n", "\n");
            size = cSize.Value; shadow = cShadow.Value; fadingEnabled = cFade.Value;
            if (!ColorUtility.TryParseHtmlString("#" + (cColor.Value ?? "").Trim().TrimStart('#'), out Color col)) col = Color.white;
            alpha = Mathf.Clamp(cOpacity.Value, 0, 100) * 255 / 100;
            shadowAlpha = alpha * 0.5f;
            color = new Color32((byte)(col.r * 255), (byte)(col.g * 255), (byte)(col.b * 255), (byte)alpha);
        }

        /// <summary>Vorhandenes Fadenkreuz an die neuen Werte anpassen (ohne Neustart).</summary>
        private static void Restyle()
        {
            if (main == null) return;
            foreach (var t in new[] { main, shade })
            {
                if (t == null) continue;
                t.text = text; t.fontSize = size;
            }
            main.color = color;
            if (shade != null) { shade.color = new Color32(0, 0, 0, (byte)shadowAlpha); shade.gameObject.SetActive(shadow); }
            else if (shadow) MakeShade(main.rectTransform.parent, main.font);
            main.rectTransform.SetAsLastSibling();
            if (!fadingEnabled) { main.alpha = alpha / 255f; if (shade != null) shade.alpha = shadowAlpha / 255f; }
        }

        private static void MakeShade(Transform parent, TMP_FontAsset font)
        {
            shade = Make("CrossHairShadow", parent, font, new Color32(0, 0, 0, (byte)shadowAlpha));
            shade.rectTransform.localPosition = new Vector3(2f, -2f, 0f);
        }

        private static Fade F(string name, float target, float outTime, float inTime) =>
            new Fade { field = AccessTools.FieldRefAccess<PlayerControllerB, bool>(name), target = target, outTime = outTime, inTime = inTime, current = 1f };

        public static void CreateUi(HUDManager __instance)
        {
            var cursor = __instance.PTTIcon.transform.parent.parent.parent.Find("PlayerCursor")?.Find("Cursor");
            if (cursor == null) { LethalFlowPlugin.Log.LogWarning("Fadenkreuz: HUD-Element 'PlayerCursor/Cursor' nicht gefunden."); return; }
            var font = __instance.controlTipLines[0].font;
            shade = null;
            if (shadow) MakeShade(cursor, font);
            main = Make("CrossHair", cursor, font, color);
            main.rectTransform.SetAsLastSibling();
        }

        private static TextMeshProUGUI Make(string name, Transform parent, TMP_FontAsset font, Color32 c)
        {
            var go = new GameObject(name);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            var rt = tmp.rectTransform;
            rt.SetParent(parent, false);
            rt.anchoredPosition = Vector2.zero;
            rt.localPosition = Vector3.zero;
            rt.offsetMin = new Vector2(-500f, -500f);
            rt.offsetMax = new Vector2(500f, 500f);
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = c;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.font = font;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>0.78.3: beim Drohnenfliegen kein eigenes Fadenkreuz im Drohnenbild.</summary>
        internal static void SetHidden(bool hidden)
        {
            if (main != null && main.enabled == hidden) main.enabled = !hidden;
            if (shade != null && shade.enabled == hidden) shade.enabled = !hidden;
        }

        public static void Tick(PlayerControllerB __instance)
        {
            if (main == null || !fadingEnabled || __instance != GameNetworkManager.Instance?.localPlayerController) return;
            float dt = Time.deltaTime, min = 1f;
            for (int i = 0; i < fades.Length; i++)
            {
                ref Fade f = ref fades[i];
                bool on = f.field(__instance);
                // gleiche Logik wie das Original (TargetFieldHook.Update)
                if (f.fading)
                {
                    if (!on) { f.fading = false; f.timer = f.current; }
                    else if (f.current > f.target) { f.current = Mathf.Lerp(1f, f.target, f.timer); f.timer += dt / f.outTime; }
                }
                else if (on) { f.fading = true; f.timer = 1f - f.current; }
                else if (f.current < 1f) { f.current = Mathf.Lerp(f.target, 1f, f.timer); f.timer += dt / f.inTime; }
                f.current = Mathf.Clamp01(f.current); f.timer = Mathf.Clamp01(f.timer);
                if (f.current < min) min = f.current;
            }
            float a = min * (alpha / 255f);
            if (Mathf.Abs(main.alpha - a) > 0.0001f)
            {
                main.alpha = a;
                if (shade != null) shade.alpha = min * (shadowAlpha / 255f);
            }
        }
    }
}

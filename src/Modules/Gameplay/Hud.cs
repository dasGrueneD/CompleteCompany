// Gameplay-Modul: HUD (ersetzt Elads HUD 1.2.3 von EladNLG)
// Gleiches HUD wie das Original: Lebensbalken, Ausdauerbalken mit Prozent und Gewicht, Akku-Anzeige mit Restzeit,
// eigene Anzeige für die Taschenlampe in der Tasche. Gleiches HUD-Modell (assets/eladshud = das Asset-Bundle aus
// der Original-DLL, unverändert), gleiche Formeln, gleiche Farben. Eure Config-Werte (alles Standard) übernommen.
//
// Technisch: Im Bundle hängt am HUD ein Skript aus der Original-DLL ("CustomHUD_Mono"). Ohne die DLL fehlt es,
// daher sucht LethalFlow die 15 Anzeige-Elemente selbst über ihre Pfade im Modell (geprüft am 05.11. per Bundle-Analyse)
// und hängt eine eigene Komponente mit derselben Logik an. Unity meldet einmal "referenced script is missing" – harmlos.
//
// Verbessert gegenüber dem Original (eigene Korrekturen):
// 1. Kein Log-Spam: Das Original schrieb bei JEDEM Schaden drei Zeilen ("o shit", Leben, altes Leben) ins Log.
// 2. Das private Feld "isWalking" wird über einen schnellen Feld-Zugriff gelesen statt per Reflection in jedem Frame.
// 3. Fehlt ein Element im Modell, bleibt nur das HUD-Modul aus, statt jeden Frame Fehler zu werfen.

using System;
using System.IO;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Gameplay
{
    internal enum HealthShow { Immer, NurBeiSchaden }

    internal static class Hud
    {
        public enum PocketFlashlightOptions { Disabled, Vanilla, Separate }
        public enum StaminaTextOptions { Disabled, PercentageOnly, Full }

        internal static ConfigEntry<float> hudScale, hideDelay;
        internal static ConfigEntry<bool> timeLeft, hidePlanetInfo, weightKg;
        internal static ConfigEntry<HealthShow> healthShow;
        internal static ConfigEntry<PocketFlashlightOptions> flashlightMode;
        internal static ConfigEntry<StaminaTextOptions> staminaText;
        internal static bool kg;
        private static GameObject prefab;
        private static readonly AccessTools.FieldRef<HUDManager, HUDElement[]> hudElements = AccessTools.FieldRefAccess<HUDManager, HUDElement[]>("HUDElements");
        internal static readonly AccessTools.FieldRef<PlayerControllerB, bool> isWalking = AccessTools.FieldRefAccess<PlayerControllerB, bool>("isWalking");

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            hudScale = c.Bind("HUD", "Größe", 1f, "Größe des HUD.");
            // Neuer Eintrag mit Standard „Immer“; der alte Schalter (Standard „ausblenden“) entfällt
            var old = c.Bind("HUD", "Lebensbalken automatisch ausblenden", true, "");
            c.Remove(old.Definition);
            healthShow = c.Bind("HUD", "Leben anzeigen", HealthShow.Immer, "Immer = der Lebensbalken bleibt sichtbar. NurBeiSchaden = er blendet aus, wenn man eine Weile keinen Schaden bekommt.");
            hideDelay = c.Bind("HUD", "Ausblenden nach (Sekunden)", 4f, "Zeit ohne Schaden, bis der Lebensbalken ausblendet.");
            flashlightMode = c.Bind("HUD", "Taschenlampen-Akku", PocketFlashlightOptions.Separate, "Disabled = aus, Vanilla = wenn kein Akku-Item in der Hand, Separate = eigenes Feld (empfohlen).");
            staminaText = c.Bind("HUD", "Ausdauer-Text", StaminaTextOptions.PercentageOnly, "Disabled = aus, PercentageOnly = nur Prozent (empfohlen), Full = Prozent und Änderung pro Sekunde.");
            timeLeft = c.Bind("HUD", "Restzeit anzeigen", true, "Restzeit bzw. verbleibende Nutzungen bei Akku-Items anzeigen.");
            hidePlanetInfo = c.Bind("HUD", "Planeten-Info ausblenden", false, "Planeten-Info beim Landen ausblenden (wirkt nach erneutem Beitreten).");

            weightKg = c.Bind("HUD", "Gewicht in kg", false, "Gewicht in Kilogramm statt in Pfund (lb) anzeigen. Nur auf deinem PC.");

            string path = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "eladshud");
            var bundle = File.Exists(path) ? AssetBundle.LoadFromFile(path) : null;
            prefab = bundle != null ? bundle.LoadAsset<GameObject>("PlayerInfo") : null;
            if (prefab == null) { LethalFlowPlugin.Log.LogWarning("HUD: assets/eladshud fehlt – Modul aus."); return; }

            var t = typeof(Hud);
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Awake"), postfix: new HarmonyMethod(t, nameof(HudAwake)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "LateUpdate"), prefix: new HarmonyMethod(t, nameof(PlayerLateUpdate)));
            // 0.44: HUD-Größe wirkt sofort
            Menu.Live.On("HUD", () => { if (HudView.instance != null) HudView.instance.transform.localScale = Vector3.one * 0.75f * hudScale.Value; }, "Größe");
            LethalFlowPlugin.Log.LogInfo("HUD: aktiv.");
        }

        // Wie im Original: Plugin.Start prüft, ob die Mod "lb to kg" installiert ist
        private static bool kgChecked;

        public static void HudAwake(HUDManager __instance)
        {
            try
            {
                if (!kgChecked) { kgChecked = true; kg = Chainloader.PluginInfos.ContainsKey("com.zduniusz.lethalcompany.lbtokg"); }
                var elems = hudElements(__instance);
                var el = elems[2];
                var go = UnityEngine.Object.Instantiate(prefab, el.canvasGroup.transform.parent);
                go.transform.localScale = Vector3.one * 0.75f * hudScale.Value;
                el.canvasGroup.alpha = 0f;
                var cine = el.canvasGroup.transform.Find("CinematicGraphics");
                if (cine != null && !hidePlanetInfo.Value) cine.SetParent(go.transform.parent);
                elems[2].canvasGroup = go.GetComponent<CanvasGroup>();
                var view = go.AddComponent<HudView>();
                if (!view.Wire()) { UnityEngine.Object.Destroy(view); LethalFlowPlugin.Log.LogError("HUD: Elemente im Modell nicht gefunden – Anzeige bleibt leer."); }
                else HealthOnTop(go.transform);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("HUD: " + e); }
        }

        /// <summary>0.25.3: Lebensleiste über die Ausdauer, Batterie-Anzeige rückt mit nach oben.
        /// Darunter ist Platz für den Jarvis-Kasten mit dem Chat. Maße aus dem HUD-Dump (Modell-Einheiten):
        /// Ausdauer-Balken Oberkante 0, Lebensleiste unten -65 bis -41, Batterie-Gruppe ab +6.</summary>
        private static void HealthOnTop(Transform root)
        {
            var health = root.Find("Health") as RectTransform;
            var battery = root.Find("BatteryLayout") as RectTransform;
            if (health == null || battery == null) { LethalFlowPlugin.Log.LogWarning("HUD: Lebensleiste nicht umgesetzt (Teile fehlen)."); return; }
            health.anchoredPosition += new Vector2(0f, 73f);   // Unterkante 8 über dem Ausdauer-Balken
            battery.anchoredPosition += new Vector2(0f, 32f);  // Batterie bleibt 6 über der Lebensleiste
        }

        /// <summary>Getragenes Gewicht, wie es angezeigt wird: in lb oder kg (Schalter „Gewicht in kg“ oder Mod „lb to kg“).</summary>
        internal static int Weight(PlayerControllerB p, out string unit)
        {
            float lb = Mathf.RoundToInt(Mathf.Clamp(p.carryWeight - 1f, 0f, 100f) * 105f);
            bool k = kg || (weightKg != null && weightKg.Value);
            unit = k ? "kg" : "lb";
            return Mathf.RoundToInt(k ? lb * 0.4536f : lb);
        }

        /// <summary>Element, in dem Leben, Ausdauer und Akku hängen (Elads HUD oder die Figur des Spiels).</summary>
        internal static Transform PlayerInfo(HUDManager hud)
        {
            var e = hudElements(hud);
            return e != null && e.Length > 2 && e[2] != null && e[2].canvasGroup != null ? e[2].canvasGroup.transform : null;
        }

        /// <summary>Sichtbarkeit des Lebens nach „Leben anzeigen“.</summary>
        internal static float HealthAlpha => HudView.instance != null ? HudView.instance.HealthAlpha : 1f;

        internal static readonly Color BatteryYellow = new Color(1f, 0.824f, 0.227f);   // #FFD23A

        public static void PlayerLateUpdate(PlayerControllerB __instance)
        {
            if (__instance.IsOwner && (!__instance.IsServer || __instance.isHostPlayerObject) && HudView.instance != null)
                HudView.instance.UpdateFromPlayer(__instance);
        }

        /// <summary>Feiner dunkler Rand um eine kleine Schrift, damit sie ohne Kasten auch vor Schnee lesbar ist.
        /// Vier dunkle, leicht versetzte Kopien hinter der Schrift: das klappt mit jeder Schriftart und jedem Shader, auch bei Umlauten.</summary>
        internal sealed class TextEdge : MonoBehaviour
        {
            internal const float Strong = 5f;   // Schrift beim Oszilloskop: sie ist selbst halb durchsichtig, der Rand soll trotzdem voll decken
            private static readonly Vector2[] Dirs = { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) };
            private TMP_Text text; private CanvasGroup group; private float width, alpha;
            private readonly TextMeshProUGUI[] copies = new TextMeshProUGUI[4];

            internal static void Around(TMP_Text t, float alpha = 0.6f, float width = 0.6f)
            {
                var e = t.gameObject.AddComponent<TextEdge>();
                e.text = t; e.group = t.GetComponent<CanvasGroup>(); e.width = width; e.alpha = alpha;
                for (int i = 0; i < Dirs.Length; i++)
                {
                    var go = new GameObject("LethalFlow.TextEdge", typeof(RectTransform)) { layer = t.gameObject.layer };
                    go.transform.SetParent(t.transform.parent, false);
                    go.transform.SetSiblingIndex(t.transform.GetSiblingIndex());   // direkt hinter der Schrift
                    go.AddComponent<LayoutElement>().ignoreLayout = true;
                    var c = e.copies[i] = go.AddComponent<TextMeshProUGUI>();
                    c.font = t.font; c.fontSharedMaterial = t.fontSharedMaterial; c.fontStyle = t.fontStyle; c.fontWeight = t.fontWeight;
                    c.alignment = t.alignment; c.margin = t.margin; c.richText = t.richText; c.characterSpacing = t.characterSpacing; c.wordSpacing = t.wordSpacing;
                    c.enableWordWrapping = t.enableWordWrapping; c.overflowMode = t.overflowMode; c.raycastTarget = false; c.text = "";
                }
            }

            // Setter von TextMeshPro und RectTransform tun nichts, wenn der Wert gleich bleibt
            private void LateUpdate()
            {
                var r = text.rectTransform; bool on = text.isActiveAndEnabled;
                var c = new Color(0f, 0f, 0f, Mathf.Min(1f, alpha * text.color.a) * (group != null ? group.alpha : 1f));
                for (int i = 0; i < copies.Length; i++)
                {
                    var t = copies[i];
                    if (t == null) return;
                    if (t.enabled != on) t.enabled = on;
                    if (!on) continue;
                    var q = t.rectTransform;
                    q.anchorMin = r.anchorMin; q.anchorMax = r.anchorMax; q.pivot = r.pivot; q.sizeDelta = r.sizeDelta;
                    q.anchoredPosition3D = r.anchoredPosition3D + (Vector3)(Dirs[i] * width);
                    q.localRotation = r.localRotation; q.localScale = r.localScale;
                    if (t.fontSize != text.fontSize) t.fontSize = text.fontSize;
                    if (t.text != text.text) t.text = text.text;
                    if (t.color != c) t.color = c;
                }
            }

            private void OnDisable() { foreach (var t in copies) if (t != null) t.enabled = false; }
        }

        internal class HudView : MonoBehaviour
        {
            internal static HudView instance;
            private CanvasGroup healthGroup, batteryGroup, flashlightGroup;
            private Image healthBar, staminaBar, staminaBarChangeFG, batteryBar, flashlightBar;
            private TextMeshProUGUI healthText, healthText2, staminaText, carryText, batteryText, flashlightText;
            private Color staminaColor;
            internal float HealthAlpha => healthGroup.alpha;
            private readonly Color staminaWarnColor = new Color(255f, 0f, 0f);   // wie im Original
            private float colorLerp, lastHealthChange;
            private int lastHealth = 100;

            private T F<T>(string path) where T : Component { var tr = transform.Find(path); return tr != null ? tr.GetComponent<T>() : null; }

            internal bool Wire()
            {
                healthGroup = F<CanvasGroup>("Health");
                healthBar = F<Image>("Health/Healthbar");
                healthText = F<TextMeshProUGUI>("Health/Healthbar/Health Text");
                healthText2 = F<TextMeshProUGUI>("Health/Healthbar/Health Text (1)");
                staminaBar = F<Image>("Stamina/Bar/StaminaBar");
                staminaBarChangeFG = F<Image>("Stamina/Bar/Stamina Change FG");
                staminaText = F<TextMeshProUGUI>("Stamina/StaminaInfo");
                carryText = F<TextMeshProUGUI>("Stamina/CarryInfo");
                batteryGroup = F<CanvasGroup>("BatteryLayout/Battery");
                batteryBar = F<Image>("BatteryLayout/Battery/Fill");
                batteryText = F<TextMeshProUGUI>("BatteryLayout/Battery/BatteryStuf");
                flashlightGroup = F<CanvasGroup>("BatteryLayout/PocketedFlashlight");
                flashlightBar = F<Image>("BatteryLayout/PocketedFlashlight/Icon");
                flashlightText = F<TextMeshProUGUI>("BatteryLayout/PocketedFlashlight/Battery");
                bool ok = healthGroup && healthBar && healthText && staminaBar && staminaBarChangeFG && staminaText && carryText
                          && batteryGroup && batteryBar && batteryText && flashlightGroup && flashlightBar && flashlightText;
                if (ok)
                {
                    instance = this; staminaColor = staminaBar.color;
                    TextEdge.Around(staminaText, TextEdge.Strong); TextEdge.Around(carryText, TextEdge.Strong);
                    foreach (var grp in new[] { batteryGroup, flashlightGroup })   // Akku immer in der gleichen gelben Farbe
                        foreach (var gr in grp.GetComponentsInChildren<Graphic>(true)) gr.color = new Color(BatteryYellow.r, BatteryYellow.g, BatteryYellow.b, gr.color.a);
                }
                return ok;
            }

            private void OnDestroy() { if (instance == this) instance = null; }

            public void UpdateFromPlayer(PlayerControllerB player)
            {
                lastHealthChange += Time.deltaTime;
                if (player.health < lastHealth) lastHealthChange = 0f;
                lastHealth = player.health;
                int health = player.health;
                float meter = player.sprintMeter;

                colorLerp = Mathf.Clamp01(colorLerp + ((double)meter < 0.3 ? 1f : -1f) * Time.deltaTime * 8f);
                staminaBar.color = Color.Lerp(staminaColor, staminaWarnColor, colorLerp);
                int pct = Mathf.FloorToInt(meter * 100f);
                float rate = StaminaRate(player);
                float ratePct = rate * 100f;
                var mode = Hud.staminaText.Value;
                staminaText.text = mode != StaminaTextOptions.Disabled ? $"{pct}<size=75%><voffset=1>%</voffset></size>" : "";
                float sign = Mathf.Sign(rate);
                if (sign == -1f)
                {
                    staminaBar.fillAmount = meter - Mathf.Abs(rate);
                    staminaBarChangeFG.color = Color.Lerp(Color.white, staminaWarnColor, colorLerp);
                    staminaBarChangeFG.fillAmount = Mathf.Min(meter, Mathf.Abs(rate));
                    staminaBarChangeFG.rectTransform.localPosition = new Vector3(1f + 276f * Mathf.Max(0f, meter - Mathf.Abs(rate)) + 0.05f, 0f);
                    if (mode == StaminaTextOptions.Full) staminaText.text += " | " + ratePct.ToString("0.0") + "<size=75%>/sec</size>";
                }
                else
                {
                    staminaBar.fillAmount = meter;
                    staminaBarChangeFG.fillAmount = 0f;
                    if (mode == StaminaTextOptions.Full)
                        staminaText.text += sign == 0f ? " | +0.0<size=75%>/sec</size>" : " | +" + ratePct.ToString("0.0") + "<size=75%>/sec</size>";
                }

                carryText.text = $"{Weight(player, out var unit)}<size=60%>{unit}</size>";

                healthBar.fillAmount = health / (float)Skills.ThickSkin.Max(player);
                healthText.text = health.ToString();
                if (healthText2 != null) healthText2.text = health.ToString();
                float delay = hideDelay.Value;
                healthGroup.alpha = healthShow.Value == HealthShow.NurBeiSchaden ? Mathf.InverseLerp(delay + 1f, delay, lastHealthChange) : 1f;
                flashlightGroup.gameObject.SetActive(UpdateFlashlight(player));
                batteryGroup.gameObject.SetActive(UpdateBattery(player));
            }

            private bool UpdateFlashlight(PlayerControllerB player)
            {
                if (flashlightMode.Value != PocketFlashlightOptions.Separate) return false;
                if (!player.helmetLight.enabled) return false;
                var fl = player.pocketedFlashlight;
                if (fl == null || !fl.itemProperties.requiresBattery) return false;
                flashlightBar.fillAmount = fl.insertedBattery.charge;
                int secs = Mathf.CeilToInt(fl.insertedBattery.charge * fl.itemProperties.batteryUsage);
                flashlightText.text = $"{Mathf.CeilToInt(fl.insertedBattery.charge * 100f)}%";
                if (timeLeft.Value) flashlightText.text += string.Format(" <size=60%>{0}:{1}", secs / 60, (secs % 60).ToString("D2"));
                return true;
            }

            private bool UpdateBattery(PlayerControllerB player)
            {
                var item = player.currentlyHeldObjectServer;
                if (item == null && flashlightMode.Value == PocketFlashlightOptions.Vanilla) item = player.pocketedFlashlight;
                if (item == null || !item.itemProperties.requiresBattery) return false;
                batteryBar.fillAmount = item.insertedBattery.charge;
                int uses = (int)(item.insertedBattery.charge / item.itemProperties.batteryUsage);
                int secs = Mathf.CeilToInt(item.insertedBattery.charge * item.itemProperties.batteryUsage);
                batteryText.text = $"{Mathf.CeilToInt(item.insertedBattery.charge * 100f)}%";
                if (!timeLeft.Value) return true;
                if (item.itemProperties.itemIsTrigger) batteryText.text += $" ({uses} uses remaining)";
                else batteryText.text += string.Format(" ({0}:{1} remaining)", secs / 60, (secs % 60).ToString("D2"));
                return true;
            }

            private static float StaminaRate(PlayerControllerB p)
            {
                if (p.sprintMeter == 1f) return 0f;
                bool walking = isWalking(p);
                float t = p.sprintTime, m = 1f;
                if ((double)p.drunkness > 0.019999999552965164) m *= Mathf.Abs(StartOfRound.Instance.drunknessSpeedEffect.Evaluate(p.drunkness) - 1.25f);
                if (p.isSprinting) return -1f / t * p.carryWeight * m;
                if (p.isMovementHindered > 0 && walking) return -1f / t * m * 0.5f;
                return !walking ? 1f / (t + 4f) * m : 1f / (t + 9f) * m;
            }
        }
    }
}

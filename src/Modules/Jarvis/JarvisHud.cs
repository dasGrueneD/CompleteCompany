// Jarvis-Anzeige „Oszilloskop-Linie“ (eigener Code, 0.25, Entwurf v01 gewählt, entwuerfe/jarvis-anzeige/v01.html).
// Kasten oben links unter der Ausdauer (Elads HUD), gleich nach hinten gedreht, mit dem Chat darunter (07.11.).
// Orange nachleuchtende Messkurve wie auf einer alten Röhre:
//   Still   = fast unsichtbare Nulllinie, kein Rahmen.
//   Hört zu = Rahmen + „HÖRT ZU“, zackige Linie aus dem echten Mikropegel, Ablaufbalken (Hotword-Fenster / Diktat).
//   Spricht = Rahmen + „SPRICHT“, runde, hellere und dickere Wellen nach der echten Lautstärke der Jarvis-Stimme.
//   Wartet  = Rahmen + „JA / NEIN ?“, ruhige Linie mit Fragezeichen-Impuls alle 1,4 s, Ablaufbalken.
// Der Chat (Spiel-Element BottomLeftCorner) hängt im Kasten, die alten gestrichelten Ecken sind aus.
// Er erscheint nur bei „-“ oder neuer Nachricht und blendet dann ganz aus (im Spiel sonst auf 13–20 %).
// Technik: 112×26-Textur, jedes Bild abgedunkelt (Nachleuchten) und neu gezeichnet; kein Shader.
// Maße aus dem HUD-Dump 07.11. (Canvas 900×450, bei 1080p ×2,13; Elads HUD pos 32,-25, Unterkante ~146 von oben).

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using S = LethalFlow.Modules.Jarvis.HudState;

namespace LethalFlow.Modules.Jarvis
{
    /// <summary>Modell der Jarvis-Anzeige ([Jarvis] Anzeige), im Spiel umschaltbar.</summary>
    internal enum HudModel { Aus, Oszilloskop, Linse, Visierrand }

    internal sealed class JarvisHud : MonoBehaviour
    {
        private const int TW = 112, TH = 26;
        private const float PW = 205f, ChatH = 279f, HeadH = 31f; // 0.25.7: Zeitleiste unter dem Ausschlag der Linie; // 0.25.6: Text jetzt volle Breite, 4 lange Nachrichten brauchen ~234 // 0.25.5: ein Kasten: Linie = Oberkante, darunter Zeitbalken + JARVIS/HÖRT ZU, dann 4 lange Nachrichten
        private static readonly Color Hud = new Color(1f, 0.353f, 0.12f);
        private static readonly Color HudDim = new Color(0.66f, 0.25f, 0.10f);
        private static readonly Color HudDark = new Color(0.35f, 0.13f, 0.05f);

        private RectTransform chatRect;
        private bool typingShown;
        private GameObject root;
        private HUDManager builtFor;
        private HudModel builtModel;
        private bool builtMap;      // mit Kartenplatz gebaut (Skill Sonar-Karte)
        private SonarView sonar;
        private ChatHome home;   // Chat, wie das Spiel ihn gebaut hat
        private CanvasGroup frameGroup, headGroup, cdGroup;
        private Image cdBar;
        private TextMeshProUGUI tag, title;
        private RawImage line;
        private Texture2D tex;
        private Color32[] px;
        private float level, t0;
        private HudFaceView face;   // Linse oder Visierrand, sonst null
        private float seconds;      // Restzeit beim Zuhören, kleiner 0 = keine
        private S state = S.Still;

        internal static void Create()
        {
            var go = new GameObject("LethalFlow.JarvisHud") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<JarvisHud>();
            LethalFlowPlugin.H.Patch(HarmonyLib.AccessTools.Method(typeof(HUDManager), nameof(HUDManager.PingHUDElement)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(JarvisHud), nameof(PingPrefix)));
        }

        private static HudModel Model => Jarvis.CfgIndicator != null ? Jarvis.CfgIndicator.Value : HudModel.Aus;
        internal static bool On => Model != HudModel.Aus;

        /// <summary>Chat blendet ganz aus statt auf 13–20 % (nur bei „-“ oder neuer Nachricht sichtbar).</summary>
        private static void PingPrefix(HUDManager __instance, HUDElement element, ref float delay, ref float startAlpha, ref float endAlpha)
        {
            if (element == null || element != __instance.Chat || !On) return;
            // 0.26.4: nach einer Nachricht (Spiel: empfangen 4 s, selbst gesendet 2 s) bleibt der Chat einstellbar lange sichtbar (Standard 10 s).
            // Esc ohne Senden (1 s) und Chat öffnen (1 → 1) bleiben wie im Spiel.
            if (startAlpha >= 0.5f && endAlpha < 0.5f && delay >= 2f && Jarvis.CfgChatHide != null) delay = Jarvis.CfgChatHide.Value;
            if (endAlpha < 0.5f) endAlpha = 0f;
            if (startAlpha < 0.5f) startAlpha = 0f;
        }

        // ---------- Aufbau im Spiel-HUD (pro Lobby neu, das HUD kommt mit der Szene) ----------
        private bool Build(HUDManager hud)
        {
            shownHot = null;
            root = null;
            if (hud.Chat == null || hud.Chat.canvasGroup == null || hud.chatText == null) return false;
            var blc = (RectTransform)hud.Chat.canvasGroup.transform;   // BottomLeftCorner = Chat-Element
            if (Model != HudModel.Oszilloskop)
            {
                face = new HudFaceView(hud, blc.parent, Model);
                root = face.Root.gameObject;
                if (builtMap)
                    sonar = Model == HudModel.Linse
                        ? new SonarView(face.Root, new Rect(LensFace.Cx - LensFace.R, LensFace.Cy - LensFace.R, 2f * LensFace.R, 2f * LensFace.R), true, false, 1f)
                        : new SonarView(face.Root, new Rect(106f - 132f, 106f - 132f, 264f, 264f), true, true, 1f);
                HangChat(hud, blc, face.Root, new Vector2(17f, -face.ChatTop), 1f / HudFaceView.Scale, (440f - face.ChatTop) * HudFaceView.Scale, 4f);
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Anzeige {Model} mit Chat oben links eingebaut.");
                return true;
            }
            var panel = Child("LethalFlow.JarvisPanel", blc.parent);
            panel.gameObject.layer = blc.parent.gameObject.layer;   // die Karte hat eigene Leinwände, und die zeichnet die HUD-Kamera nur auf der UI-Ebene
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0, 1);
            panel.anchoredPosition = new Vector2(31, -118);   // 0.25.5: Mitte der Jarvis-Linie = Oberkante des Kastens;   // 0.25.4: linke Kante bündig mit den Balken; 0.25.3: Lebensleiste steht jetzt über der Ausdauer, Jarvis dicht unter dem Ausdauer-Text
            panel.sizeDelta = new Vector2(PW, 46);
            panel.localRotation = Quaternion.Euler(358f, 355f, 0f);   // wie Elads HUD
            panel.localScale = Vector3.one;
            root = panel.gameObject;
            var font = hud.chatText.font;

            var frame = Child("Frame", panel); Stretch(frame);
            // 0.25.5: kein eigener Rahmen mehr, nur noch Linie, Zeitbalken und Schrift
            frameGroup = frame.gameObject.AddComponent<CanvasGroup>();

            var head = Top(Child("Head", panel), 0, -29, 0, -17);     // 0.25.6: unter dem Zeitbalken, bündig mit den Enden der Linie
            headGroup = head.gameObject.AddComponent<CanvasGroup>();
            title = Text(head, "JARVIS", TextAlignmentOptions.MidlineLeft, 0.6f, font);
            tag = Text(head, "", TextAlignmentOptions.MidlineRight, 1f, font);
            Gameplay.Hud.TextEdge.Around(title, Gameplay.Hud.TextEdge.Strong); Gameplay.Hud.TextEdge.Around(tag, Gameplay.Hud.TextEdge.Strong);   // vor Schnee lesbar

            var l = Top(Child("Line", panel), 0, -12, 0, 12);        // Linie mittig auf der Oberkante, volle Breite
            line = l.gameObject.AddComponent<RawImage>();
            if (tex == null)
            {
                tex = new Texture2D(TW, TH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                px = new Color32[TW * TH];
            }
            line.texture = tex;

            var cd = Top(Child("Countdown", panel), 0, -15, 0, -13);   // 0.25.7: unterhalb des größten Ausschlags (Linie reicht bis -12)   // 0.25.6: so lang wie die Linie, direkt darunter
            cd.gameObject.AddComponent<Image>().color = new Color(Hud.r, Hud.g, Hud.b, 0.12f);
            cdGroup = cd.gameObject.AddComponent<CanvasGroup>();
            var bar = Child("Bar", cd); Stretch(bar); bar.pivot = new Vector2(0, 0.5f);
            cdBar = bar.gameObject.AddComponent<Image>(); cdBar.color = Hud;

            if (builtMap)   // Kasten um Akku, Leben, Ausdauer und Linie, darunter die Karte, darunter der halbe Chat. Oben 94, damit das Akku-Symbol (bis etwa 86) ganz im Rahmen liegt
            {
                sonar = new SonarView(panel, new Rect(0f, 32f, PW, 135f), false, false, HudFaceView.Scale, new Rect(-7f, -94f, PW + 14f, 267f));
                HangChat(hud, blc, panel, new Vector2(0f, -178f), 1f, 125f, 4f);
            }
            else HangChat(hud, blc, panel, Vector2.zero, 1f, ChatH, HeadH);
            LethalFlowPlugin.Log.LogInfo("[Jarvis] Anzeige mit Chat oben links eingebaut.");
            return true;
        }

        /// <summary>Hängt den Chat des Spiels in die Anzeige: Platz der linken oberen Ecke, Höhe und oberer Rand für den Text.</summary>
        private void HangChat(HUDManager hud, RectTransform blc, RectTransform panel, Vector2 pos, float scale, float height, float head)
        {
            home = new ChatHome(hud, blc);
            blc.SetParent(panel, false);
            blc.anchorMin = blc.anchorMax = blc.pivot = new Vector2(0, 1);
            blc.anchoredPosition = pos;
            blc.SetAsFirstSibling();   // Chat-Hintergrund hinter Linie und Schrift
            blc.sizeDelta = new Vector2(PW, height);
            blc.localRotation = Quaternion.identity;
            blc.localScale = Vector3.one * scale;
            foreach (Transform ch in blc)
            {
                var img = ch.GetComponent<Image>();
                if (img != null && ch.GetComponent<TMP_InputField>() == null) img.enabled = false; // DialogueBox-Ecken
            }
            var bg = Child("LethalFlow.ChatBg", blc); Stretch(bg); bg.SetAsFirstSibling();
            home.Added = bg.gameObject;
            bg.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.016f, 0.008f, 0.55f);

            var ct = hud.chatText.rectTransform;
            chatRect = ct; typingShown = false;
            ct.anchorMin = Vector2.zero; ct.anchorMax = Vector2.one; ct.pivot = new Vector2(0.5f, 0.5f);
            ct.offsetMin = new Vector2(0, 4); ct.offsetMax = new Vector2(0, -head);   // 0.25.6: Text bündig mit der Linie
            hud.chatText.alignment = TextAlignmentOptions.TopLeft;   // 0.26.5: Nachrichten beginnen an der Oberkante und laufen nach unten
            hud.chatText.margin = Vector4.zero;   // unten nur beim Tippen Platz für die Eingabezeile (siehe Update)
            ct.localRotation = Quaternion.identity; ct.localScale = Vector3.one;
            if (hud.chatTextField != null)
            {
                var f = (RectTransform)hud.chatTextField.transform;
                f.anchorMin = f.anchorMax = new Vector2(0.5f, 0f); f.pivot = new Vector2(0.5f, 0f);
                f.anchoredPosition = new Vector2(0, 3);
                f.localScale = Vector3.one * 0.8f;
                f.sizeDelta = new Vector2(PW / 0.8f, 20f / 0.8f);
                // „Press "/" to talk." weg: auf deutscher Tastatur falsch und kostet eine Zeile (0.25.4)
                if (hud.chatTextField.placeholder is TMP_Text ph) ph.text = "";
                // Sichtfenster der Eingabe auf den Kasten kürzen, sonst ragt langer Text links und rechts hinaus.
                // Die Maske lässt von Haus aus noch 8 Einheiten Überstand zu, darum auf 0.
                var view = InputView(hud);
                if (view.TryGetComponent<RectMask2D>(out var mask)) mask.padding = Vector4.zero;
                var corners = new Vector3[4]; view.GetWorldCorners(corners);
                float over = blc.InverseTransformPoint(corners[2]).x - (PW - 4f);   // blc hat den Drehpunkt links oben
                if (over > 0f) view.offsetMax -= new Vector2(over / 0.8f, 0f);
                over = 4f - blc.InverseTransformPoint(corners[0]).x;
                if (over > 0f) view.offsetMin += new Vector2(over / 0.8f, 0f);
            }
            foreach (var g in panel.GetComponentsInChildren<Graphic>(true))
                if (g.GetComponentInParent<TMP_InputField>() == null) g.raycastTarget = false;
            hud.PingHUDElement(hud.Chat, 0f, 0f, 0f);
        }

        /// <summary>Anzeige abbauen und den Chat wieder so hinstellen, wie das Spiel ihn gebaut hat.</summary>
        private void Teardown(HUDManager hud)
        {
            home?.Restore(hud);
            face?.Restore(); face = null; sonar = null;
            home = null; chatRect = null; typingShown = false;
            if (root != null) Destroy(root);
            root = null; line = null; tag = title = null; cdBar = null; frameGroup = headGroup = cdGroup = null;
            state = S.Still; level = 0f;
            Gameplay.ChatFit.Refresh(hud);
        }

        /// <summary>Merkt sich Platz und Aussehen des Spiel-Chats vor dem Umhängen.</summary>
        private sealed class ChatHome
        {
            private readonly struct Place
            {
                private readonly RectTransform r; private readonly Transform parent; private readonly int index;
                private readonly Vector2 min, max, pivot, size; private readonly Vector3 pos, scale; private readonly Quaternion rot;
                internal Place(RectTransform t)
                {
                    r = t; parent = t.parent; index = t.GetSiblingIndex();
                    min = t.anchorMin; max = t.anchorMax; pivot = t.pivot; size = t.sizeDelta; pos = t.anchoredPosition3D; scale = t.localScale; rot = t.localRotation;
                }
                internal void Restore()
                {
                    if (r == null || parent == null) return;
                    if (r.parent != parent) r.SetParent(parent, false);
                    r.SetSiblingIndex(index);
                    r.anchorMin = min; r.anchorMax = max; r.pivot = pivot; r.sizeDelta = size; r.anchoredPosition3D = pos; r.localScale = scale; r.localRotation = rot;
                }
            }

            internal GameObject Added;   // eigener Chat-Hintergrund
            private readonly Place[] places;
            private readonly Image[] images;
            private readonly RectMask2D mask; private readonly Vector4 padding;
            private readonly TextAlignmentOptions align; private readonly Vector4 margin; private readonly string placeholder;

            internal ChatHome(HUDManager hud, RectTransform chat)
            {
                var field = hud.chatTextField != null ? (RectTransform)hud.chatTextField.transform : null;
                places = field != null ? new[] { new Place(chat), new Place(hud.chatText.rectTransform), new Place(field), new Place(InputView(hud)) } : new[] { new Place(chat), new Place(hud.chatText.rectTransform) };
                var on = new System.Collections.Generic.List<Image>();
                foreach (Transform ch in chat) { var i = ch.GetComponent<Image>(); if (i != null && i.enabled) on.Add(i); }
                images = on.ToArray();
                if (field != null && InputView(hud).TryGetComponent(out mask)) padding = mask.padding;
                align = hud.chatText.alignment; margin = hud.chatText.margin;
                placeholder = hud.chatTextField != null && hud.chatTextField.placeholder is TMP_Text ph ? ph.text : null;
            }

            internal void Restore(HUDManager hud)
            {
                if (Added != null) DestroyImmediate(Added);   // sofort weg, sonst stimmt die Reihenfolge der Geschwister nicht
                foreach (var p in places) p.Restore();
                foreach (var i in images) if (i != null) i.enabled = true;
                if (mask != null) mask.padding = padding;
                hud.chatText.alignment = align; hud.chatText.margin = margin;
                if (placeholder != null && hud.chatTextField != null && hud.chatTextField.placeholder is TMP_Text ph) ph.text = placeholder;
            }
        }

        private static RectTransform InputView(HUDManager hud) => hud.chatTextField.textViewport != null ? hud.chatTextField.textViewport : hud.chatTextField.textComponent.rectTransform;

        private static RectTransform Child(string name, Transform parent)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            return r;
        }

        private static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        /// <summary>Oben an die volle Breite gehängt: Abstände links, unten (negativ), rechts (negativ), oben (negativ).</summary>
        private static RectTransform Top(RectTransform r, float left, float bottom, float right, float top)
        {
            r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0.5f, 1);
            r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(right, top);
            return r;
        }

        private static TextMeshProUGUI Text(RectTransform parent, string s, TextAlignmentOptions a, float alpha, TMP_FontAsset font)
        {
            var r = Child("T", parent); Stretch(r);
            var t = r.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = s; t.fontSize = 11; t.alignment = a; t.characterSpacing = 6;
            t.color = new Color(Hud.r, Hud.g, Hud.b, alpha);
            t.enableWordWrapping = false; t.raycastTarget = false;
            return t;
        }

        // ---------- Zustand ----------
        private S Current(JarvisBehaviour j, float now, out float countdown)
        {
            countdown = -1f; seconds = -1f;
            if (ForceState != null && Enum.TryParse(ForceState, out S fs)) { countdown = fs == S.Speak || fs == S.Still ? -1f : 0.6f; return fs; }
            if (j.IsSpeaking) return S.Speak;
            if (Dialog.Active && Dialog.Dictating)
            {
                if (Dialog.DictStart > 0f) { seconds = Mathf.Max(0f, 10f - (now - Dialog.DictStart)); countdown = Mathf.Clamp01(seconds / 10f); }
                return S.Listen;
            }
            if (Dialog.Active)
            {
                float total = Mathf.Max(1f, Jarvis.CfgListenSeconds.Value + 2f);
                if (Dialog.Until > 0f) countdown = Mathf.Clamp01((Dialog.Until - now) / total);
                return S.Wait;
            }
            if (Jarvis.Ear != null && Jarvis.Ear.KeyHeld) { countdown = 1f; return S.Listen; }
            float left = j.ArmedLeft(now);
            if (left > 0f) { seconds = left; countdown = Mathf.Clamp01(left / Mathf.Max(1f, Jarvis.CfgListenSeconds.Value)); return S.Listen; }
            return S.Still;
        }

        // 0.78.4 (Abschlussliste, Fehlersuche): Chat blieb manchmal offen, wenn er ohne die Ausblend-Meldung des Spiels
        // geschlossen wurde (z. B. Terminal, Tod). Wächter: nicht am Tippen, keine neue Zeile seit "Chat ausblenden nach" + 2 s -> aus.
        private float chatActiveAt; private int chatTextLen = -1;
        private void ChatWatchdog(HUDManager hud, bool typing)
        {
            if (hud.Chat == null || hud.chatText == null) return;
            float now = Time.unscaledTime;
            int len = hud.chatText.text != null ? hud.chatText.text.Length : 0;
            if (typing || len != chatTextLen) { chatActiveAt = now; chatTextLen = len; return; }
            float hide = Jarvis.CfgChatHide != null ? Jarvis.CfgChatHide.Value : 10f;
            if (hud.Chat.targetAlpha > 0.01f && now - chatActiveAt > hide + 2f) hud.Chat.targetAlpha = 0f;
        }

        private void Update()
        {
            var hud = HUDManager.Instance;
            if (hud == null) return;
            if (StartOfRound.Instance != null && StartOfRound.Instance.inShipPhase) SonarLevel.Reset();
            bool map = On && Sonar.Now != Sonar.Kind.None;
            if (hud != builtFor || Model != builtModel || map != builtMap)   // neue Lobby oder anderes Modell gewählt (wirkt sofort)
            {
                bool switched = hud == builtFor, chosen = Model != builtModel;
                if (!switched) { home = null; face = null; sonar = null; }                // altes HUD ist mit der Szene verschwunden
                builtFor = hud; builtModel = Model; builtMap = map;
                try
                {
                    if (switched) Teardown(hud);
                    if (On) Build(hud);
                    if (switched && chosen) hud.PingHUDElement(hud.Chat, 2f, 1f, 0.2f);   // Chat kurz zeigen, damit man den neuen Platz sieht
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Anzeige: " + e); }
            }
            if (root == null) return;                      // aus (Chat bleibt, wie das Spiel ihn baut) oder Aufbau nicht möglich
            var j = JarvisBehaviour.Instance;
            var me = JarvisBehaviour.Local;
            bool typing = me != null && me.isTypingChat;
            if (typing != typingShown && chatRect != null)
            {
                typingShown = typing;
                chatRect.offsetMin = new Vector2(0, typing ? 24 : 4);
                Gameplay.ChatFit.Refresh(hud);
            }
            ChatWatchdog(hud, typing);
            bool show = On && Jarvis.Unlocked && j != null && Jarvis.Ear != null && me != null && !me.isPlayerDead;   // 0.71: Balken erst mit Funk-Grundmodul
            if (show) sonar?.Tick(me);
            if (face != null) { if (me != null && !me.isPlayerDead) TickFace(me, j, show); return; }
            line.enabled = show;
            title.enabled = tag.enabled = show;
            if (!show) { frameGroup.alpha = 0f; cdGroup.alpha = 0f; return; }

            float now = Time.unscaledTime;
            var s = Current(j, now, out float cd);
            if (s != state) { state = s; t0 = now; }
            float t = now - t0;

            bool active = s != S.Still;
            frameGroup.alpha = Mathf.MoveTowards(frameGroup.alpha, active ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            headGroup.alpha = frameGroup.alpha;
            cdGroup.alpha = Mathf.MoveTowards(cdGroup.alpha, cd >= 0f ? 1f : 0f, Time.unscaledDeltaTime * 5f);
            if (cd >= 0f) cdBar.rectTransform.localScale = new Vector3(cd, 1f, 1f);
            cdBar.color = s == S.Wait ? HudDim : Hud;
            line.color = new Color(1, 1, 1, s == S.Still ? 0.85f : 1f);   // 0.25.5: Ruhelinie kräftig wie der Ausdauer-Balken
            // 0.64: geändertes Hotword steht auch im Kasten
            var hot = Jarvis.CfgHotword.Value;
            if (!ReferenceEquals(hot, shownHot)) { shownHot = hot; title.text = Jarvis.Hotword.ToUpperInvariant(); }
            tag.text = StateText(s);

            float target = s == S.Listen ? Mathf.Clamp01(Jarvis.Ear.Level * 6f) + 0.06f : s == S.Speak ? Mathf.Clamp01(j.VoiceLevel * 5f) : 0f;
            if (ForceState != null && s != S.Still) target = 0.45f + 0.35f * Mathf.Sin(now * 9f) * Mathf.Sin(now * 3.1f);
            level += (target - level) * (target > level ? 0.45f : 0.18f);
            Draw(s, now, t);
        }

        internal static string StateText(S s) => s == S.Listen ? L.J("HÖRT ZU", "LISTENING") : s == S.Speak ? L.J("SPRICHT", "SPEAKING") : s == S.Wait ? L.J("JA / NEIN ?", "YES / NO ?") : "";

        /// <summary>Linse und Visierrand zeigen Leben und Ausdauer immer, den Jarvis-Teil erst mit dem Funk-Grundmodul.</summary>
        private void TickFace(GameNetcodeStuff.PlayerControllerB me, JarvisBehaviour j, bool jarvis)
        {
            float now = Time.unscaledTime;
            var i = new HudInput { Jarvis = jarvis, Map = sonar != null, Left = -1f };
            seconds = -1f;
            if (jarvis)
            {
                i.State = Current(j, now, out i.Left);
                i.Mic = Mathf.Clamp01(Jarvis.Ear.Level * 6f); i.Voice = Mathf.Clamp01(j.VoiceLevel * 5f);
                if (ForceState != null) { i.Mic = i.Voice = 0.45f + 0.35f * Mathf.Sin(now * 9f) * Mathf.Sin(now * 3.1f); if (i.State == S.Listen) seconds = 3f; }
            }
            if (i.State != state) { state = i.State; t0 = now; }
            i.T = now - t0;
            face.Tick(me, i, Jarvis.Hotword.ToUpperInvariant(), seconds);
        }

        // ---------- Zeichnen ----------
        private void Draw(S s, float tn, float t)
        {
            byte keep = (byte)(s == S.Still ? 102 : 148); // Nachleuchten: ~40 % bzw. ~58 % bleiben
            for (int i = 0; i < px.Length; i++) if (px[i].a > 0) px[i].a = (byte)(px[i].a * keep / 255);

            var col = s == S.Speak ? new Color32(255, 130, 45, 255) : new Color32(255, 100, 40, 235);
            int thick = s == S.Still ? 5 : s == S.Speak ? 3 : 2;   // 5 Texel ≈ Höhe des Ausdauer-Balkens
            float mid = TH / 2f;
            int prevY = -1;
            for (int x = 0; x < TW; x++)
            {
                float edge = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * x / (TW - 1))), 0.6f), y; // sin(π) ist minimal negativ → Pow = NaN → senkrechter Strich am rechten Ende (0.25.2 behoben)
                switch (s)
                {
                    case S.Listen:
                        float a = level * 10.5f * edge;
                        y = a * (Mathf.Sin(x * 0.95f + tn * 31f) * 0.45f + Mathf.Sin(x * 2.3f - tn * 47f) * 0.3f + (UnityEngine.Random.value - 0.5f) * 0.9f) + (UnityEngine.Random.value - 0.5f) * 0.5f;
                        break;
                    case S.Speak:
                        float a2 = level * 10f * edge;
                        y = a2 * Mathf.Sin(x * 0.32f - tn * 15f) * (0.75f + 0.25f * Mathf.Sin(x * 0.06f + tn * 2.2f)) + (UnityEngine.Random.value - 0.5f) * 0.25f;
                        break;
                    case S.Wait:
                        float ph = t % 1.4f, amp = ph < 0.75f ? Mathf.Sin(Mathf.PI * ph / 0.75f) : 0f;
                        float d = x - TW * 0.5f;
                        float hook = d > -10f && d < 3f ? -Mathf.Sin(Mathf.PI * (d + 10f) / 13f) * 10f : 0f;
                        float dot = Mathf.Abs(d - 8f) < 1.2f ? -4.5f : 0f;
                        y = (hook + dot) * amp + (UnityEngine.Random.value - 0.5f) * 0.35f;
                        break;
                    default:
                        y = (UnityEngine.Random.value - 0.5f) * 0.35f;
                        break;
                }
                int py = Mathf.Clamp(Mathf.RoundToInt(mid - y), 0, TH - 1);
                int from = prevY < 0 ? py : Mathf.Min(py, prevY), to = prevY < 0 ? py : Mathf.Max(py, prevY);
                for (int yy = from; yy <= to; yy++)
                    for (int k = 0; k < thick; k++) { int y2 = yy + k - thick / 2; if (y2 >= 0 && y2 < TH) px[y2 * TW + x] = col; }
                prevY = py;
            }
            tex.SetPixels32(px);
            tex.Apply(false);
        }

        private void OnDestroy() { if (tex != null) Destroy(tex); }

        // ---------- für den AutoTest ----------
        internal static string ForceState;
        private string shownHot;   // "Listen", "Speak", "Wait" oder null
    }
}

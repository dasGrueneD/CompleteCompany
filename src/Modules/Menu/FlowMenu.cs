// Modify Flow – eigenes Einstellungsmenü (eigener Code, 0.22). Ersetzt LethalConfig.
// Knopf „> Modify Flow“ im Hauptmenü und im Pausenmenü (geklont vom Beenden-Knopf, wie LethalConfig es macht).
// Fenster aus Code (uGUI + TextMeshPro), Schrift vom Spielmenü übernommen, kein AssetBundle.
// 0.73 (Entwurf 08 „Firmen-Formular“ 18.11.): Vollbild mit 16 px Rand.
// 0.73.3: randlos über den ganzen Bildschirm. Breite Bildschirme (21:9, 32:9, Sam) behalten 1080 logische Pixel
// Höhe und bekommen die zusätzliche Breite (Inhalt rechts wird breiter); schmalere (16:10, 4:3) richten sich nach der Breite.
//   Kopfleiste: Überschrift, Suche in der Mitte, ein Knopf LIGHT MODE / DARK MODE (zeigt das Ziel, schaltet sofort), SKILL TREE > / < MODIFY FLOW, Schließen.
//   Links die Seitenliste (im Skill-Tree ausgeblendet), rechts die Seite als Formular mit Abschnitten, unten Status + Übernehmen.
//   Der Menüpunkt „Skill-Tree“ öffnet die Aussehen-Einstellungen (FlowMenuLook.cs), der Baum selbst nur über den Kopf-Knopf.
// Änderungen werden gesammelt, „Übernehmen“ schreibt sie in die Config. HOST-Einstellungen wirken weiter über HostSync.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal static class FlowMenu
    {
        internal const string ButtonText = "> Modify Flow";
        private static FlowMenuUI ui;

        public static void Install()
        {
            ModToggle.ApplyPending();
            Whisper.Install();
            Jarvis.ShipLog.Install(); // 0.24: Totenmeldungen und Nachrichten-Speicher übers Schiff
            Theme.Load();             // 0.73: White/Dark Mode + Overlay (nur dieser PC)
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(MenuManager), "Start"), postfix: new HarmonyMethod(typeof(FlowMenu), nameof(MainMenuStart)));
            h.Patch(AccessTools.Method(typeof(QuickMenuManager), "Start"), postfix: new HarmonyMethod(typeof(FlowMenu), nameof(QuickMenuStart)));
            h.Patch(AccessTools.Method(typeof(QuickMenuManager), "CloseQuickMenuPanels"), postfix: new HarmonyMethod(typeof(FlowMenu), nameof(Close)));
            // 0.68: Solange Modify Flow offen ist, schließt die Pausenmenü-Taste nicht das Pausenmenü darunter,
            // sondern fragt bei ungespeicherten Änderungen nach.
            h.Patch(AccessTools.Method(typeof(QuickMenuManager), "CloseQuickMenu"), prefix: new HarmonyMethod(typeof(FlowMenu), nameof(BlockQuickClose)));
            FlowKeys.Install();
            Theme.Changed += () => { if (ui != null) ui.Rebuild(); };
            L.Changed += () => { if (ui != null) ui.Relang(); };   // 0.74: Sprache umgeschaltet
            LethalFlowPlugin.Log.LogInfo("[Modify Flow] Menü aktiv.");
        }

        private static bool BlockQuickClose()
        {
            if (!IsOpen) return true;
            var kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) ui.RequestClose();   // Esc erledigt FlowMenuUI.Update selbst
            return false;
        }

        /// <summary>Andere Seite öffnen, mit Rückfrage bei ungespeicherten Änderungen.</summary>
        internal static void GoTo(string id)
        {
            if (ui != null && IsOpen) ui.RequestLeave(() => ui.Select(id));
        }

        private static void MainMenuStart(MenuManager __instance)
        {
            if (__instance == null || __instance.isInitScene) return;
            __instance.StartCoroutine(InjectMainMenuLater());
        }

        private static IEnumerator InjectMainMenuLater()
        {
            yield return null;
            var container = GameObject.Find("MenuContainer");
            var buttons = container ? container.transform.Find("MainButtons") : null;
            var quit = buttons ? buttons.Find("QuitButton") : null;
            if (quit) Inject(buttons, quit.gameObject); else LethalFlowPlugin.Log.LogWarning("[Modify Flow] Hauptmenü-Knöpfe nicht gefunden.");
        }

        private static void QuickMenuStart(QuickMenuManager __instance)
        {
            var buttons = __instance.menuContainer ? __instance.menuContainer.transform.Find("MainButtons") : null;
            var quit = buttons ? buttons.Find("Quit") : null;
            if (quit) Inject(buttons, quit.gameObject); else LethalFlowPlugin.Log.LogWarning("[Modify Flow] Pausenmenü-Knöpfe nicht gefunden.");
        }

        private static void Inject(Transform buttons, GameObject quit)
        {
            try
            {
                var srcText = quit.GetComponentInChildren<TextMeshProUGUI>(true);
                if (srcText != null && W.Font == null) W.Font = srcText.font;
                var clone = UnityEngine.Object.Instantiate(quit, buttons);
                clone.name = "ModifyFlowButton";
                var b = clone.GetComponent<Button>();
                b.onClick = new Button.ButtonClickedEvent();
                b.onClick.AddListener(Open);
                var t = clone.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null) t.text = ButtonText;

                // Andere Knöpfe eine Zeile nach oben, unserer kommt direkt über „Beenden“ (gleiches Vorgehen wie LethalConfig)
                var all = buttons.GetComponentsInChildren<Button>().Select(x => x.gameObject).ToList();
                var ys = all.Where(g => g != clone).Select(g => ((RectTransform)g.transform).anchoredPosition.y).OrderBy(y => y).ToList();
                float step = 0f;
                for (int i = 1; i < ys.Count; i++) { float d = Mathf.Abs(ys[i] - ys[i - 1]); if (d > 1f && (step == 0f || d < step)) step = d; }
                if (step == 0f) step = ((RectTransform)quit.transform).sizeDelta.y + 4f;
                foreach (var g in all.Where(g => g != quit && g != clone)) ((RectTransform)g.transform).anchoredPosition += new Vector2(0, step);
                ((RectTransform)clone.transform).anchoredPosition = ((RectTransform)quit.transform).anchoredPosition + new Vector2(0, step);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] Knopf nicht eingebaut: " + e); }
        }

        internal static bool IsOpen => ui != null && ui.gameObject.activeSelf;
        /// <summary>Für AutoTest (0.68): Zugriff auf das offene Menü (TestSetKey, TestApply, DialogText, DialogPress, RequestClose).</summary>
        internal static FlowMenuUI UI => ui;

        internal static void Open()
        {
            try
            {
                if (ui == null) ui = FlowMenuUI.Create();
                ui.Show();
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] Öffnen fehlgeschlagen: " + e); }
        }

        internal static void Close()
        {
            if (ui != null) ui.Hide();
        }

        /// <summary>Für AutoTest: Menü öffnen und eine Seite wählen (Titel oder Id). „skills“ = Skill-Tree, „look“ = Aussehen.</summary>
        internal static void OpenPage(string titleOrId)
        {
            Open();
            if (ui != null) ui.Select(titleOrId);
        }
    }

    internal sealed partial class FlowMenuUI : MonoBehaviour
    {
        private RectTransform canvasRoot, listContent, rowsContent, window, head, body, left, right, pageHead, rowsArea, foot;
        private ScrollRect rowsScroll, listScroll;
        private TextMeshProUGUI pageTitle, pageSub, pageNo, descText, statusText, headT1, headT2, pendText;
        private RectTransform pendBadge, formNo, searchBox;
        private Button modeBtn;
        private TMP_InputField search;
        private List<MenuPage> pages = new List<MenuPage>();
        private MenuPage current;
        private static string lastPageId = "lf";
        private static bool lastInSkill;
        private bool inSkill;
        private string filter = "";
        private readonly Dictionary<MenuPage, (Button btn, Image check, TextMeshProUGUI text)> pageButtons = new Dictionary<MenuPage, (Button, Image, TextMeshProUGUI)>();
        // 0.44: Änderungen sammeln, erst „Übernehmen“ schreibt sie in die Config
        private readonly Dictionary<ConfigEntryBase, (MenuRow row, object value)> pending = new Dictionary<ConfigEntryBase, (MenuRow, object)>();
        private readonly Dictionary<MenuRow, TextMeshProUGUI> rowLabels = new Dictionary<MenuRow, TextMeshProUGUI>();
        private Button applyBtn, closeBtn;
        private string applyNote = "";       // Ergebnis des letzten Übernehmens (rot = Neustart nötig), steht oben auf der Seite
        // Einklappen: Zustand pro Seite/Abschnitt bzw. Gruppe links (nur für diese Spielsitzung)
        private static readonly Dictionary<string, bool> folded = new Dictionary<string, bool>();
        private static string Red => Theme.RichHex(Theme.C.Red);
        private int secNo;                   // laufender Buchstabe der Abschnitte (A, B, C …)

        /// <summary>Breite des Menüs in Menü-Pixeln (hängt an Bildschirmformat und Schriftgröße).</summary>
        private static float VW => Screen.height <= 0 ? RefSize.x : Match() > 0.5f ? RefSize.y * Screen.width / Screen.height : RefSize.x;
        private static Vector2 RefSize => new Vector2(1920f, 1080f) * (100f / Theme.FontScale);
        /// <summary>Wenig Breite (große Schrift auf 16:9): Kopf, Fuß und Skill-Tree rücken enger zusammen.</summary>
        private static bool Compact => VW < 1800f;
        /// <summary>Breite der Zeilen auf einer Seite (ohne Rand und Leiste).</summary>
        private static float RowsW => Mathf.Min(1300f, VW - NavW - 24f - 12f);
        private static float ContentW => RowsW - 16f - 32f;
        private bool builtCompact;
        private float headRight;   // Platz, den die Knöpfe rechts im Kopf brauchen
        private const float HeadH = 88f, FootH = 76f, NavW = 316f, Border = 3f;

        internal static FlowMenuUI Create()
        {
            Theme.Load();   // vor dem Scaler: die Schriftgröße bestimmt die Menü-Auflösung
            var root = new GameObject("ModifyFlowCanvas") { layer = 5 };
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1000;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = RefSize;
            scaler.matchWidthOrHeight = Match();
            root.AddComponent<GraphicRaycaster>();
            var ui = root.AddComponent<FlowMenuUI>();
            ui.scaler = scaler;
            ui.canvasRoot = (RectTransform)root.transform;
            ui.Build(ui.canvasRoot);
            root.SetActive(false);
            return ui;
        }

        private CanvasScaler scaler;
        private int lastW, lastH;
        /// <summary>0.73.3: ab 16:9 nach der Höhe skalieren (Ultra-Wide nutzt die ganze Breite), darunter nach der Breite.</summary>
        private static float Match() => Screen.height > 0 && (float)Screen.width / Screen.height >= 16f / 9f - 0.01f ? 1f : 0f;

        // ---------- Aufbau ----------
        private void Build(RectTransform root)
        {
            var P = Theme.C;
            builtCompact = Compact;
            var dim = W.Stretch(W.Rect("Dimmer", root));
            W.Img(dim, new Color(P.Outer.r, P.Outer.g, P.Outer.b, 0.92f));   // blockt Klicks aufs Spielmenü

            // Bühne randlos über den ganzen Bildschirm (0.73.3; vorher 16 px Rand)
            var win = W.Stretch(W.Rect("Window", root), 0, 0, 0, 0);
            W.Img(win, P.Paper);
            window = win;

            // ---------- Kopf ----------
            head = W.TopBar(W.Rect("Head", win), 0, HeadH);
            W.Img(head, P.Head);
            headT1 = W.Text(head, "MODIFY FLOW", 38, P.HeadFg, TextAlignmentOptions.BottomLeft, "Title");
            headT1.fontStyle = FontStyles.Bold;
            W.Place(headT1.rectTransform, 0, 1, 28, -10, 640, 44);
            headT2 = W.Text(head, "", 18, P.HeadDim, TextAlignmentOptions.TopLeft, "Subtitle");
            W.Place(headT2.rectTransform, 0, 1, 28, -58, 640, 24);
            formNo = W.Rect("FormNo", head);
            var fnt = W.Text(formNo, L.T("FORMULAR LF-", "FORM LF-") + LethalFlowPlugin.PluginVersion, 16, P.HeadStamp, TextAlignmentOptions.Center, "FormNoText");
            fnt.fontStyle = FontStyles.Bold; W.Stretch(fnt.rectTransform, 8, 0, 8, 0);
            W.Frame(formNo, P.Stamp, 2f);
            formNo.localRotation = Quaternion.Euler(0, 0, 2f);

            // Suche (Mitte)
            var sbox = W.Place(W.Rect("Search", head), 0.5f, 1f, 0, -20, 420, 48);   // Lage und Breite setzt UpdateHead
            searchBox = sbox;
            W.Img(sbox, P.Paper, false); W.Frame(sbox, P.HeadDim, 2f);
            var sl = W.Text(sbox, L.T("SUCHE", "SEARCH"), 16, P.Ink, TextAlignmentOptions.MidlineLeft, "SearchLabel"); sl.fontStyle = FontStyles.Bold;
            W.Place(sl.rectTransform, 0, 0.5f, 14, 0, 80, 40);
            search = W.Input(sbox, filter, 20, L.T("Einstellung, Skill …", "Setting, skill …"));
            var sr = (RectTransform)search.transform; sr.anchorMin = Vector2.zero; sr.anchorMax = Vector2.one; sr.offsetMin = new Vector2(84, 2); sr.offsetMax = new Vector2(-4, -2);
            search.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            var sf = search.transform.Find("Frame"); if (sf) Destroy(sf.gameObject);
            search.onValueChanged.AddListener(OnSearch);

            // rechts: Schließen, Modus-Knopf, White/Dark
            var close = W.Btn(head, "<size=26>X</size>\n<size=16>Esc</size>", 16, RequestClose, out var ct, BtnStyle.HeadGhost);
            ct.richText = true; ct.lineSpacing = -30f; close.name = "CloseX";
            float hg = Compact ? 10f : 24f, hx = 24f, modeW = Compact ? 204f : 236f, TW = Compact ? 136f : 180f, langW = Compact ? 104f : 150f;
            W.Place((RectTransform)close.transform, 1, 0.5f, -hx, 0, 56, 56); hx += 56 + hg;
            modeBtn = W.Btn(head, "", 20, ToggleTree, out _, BtnStyle.Primary);
            modeBtn.name = "ModeButton";
            modeBtn.GetComponent<BtnLook>().SetHover(P.HeadFg, P.Head);
            var mf = modeBtn.transform.Find("Frame"); if (mf) Destroy(mf.gameObject);
            W.Frame((RectTransform)modeBtn.transform, P.Stamp, 2f);
            W.Place((RectTransform)modeBtn.transform, 1, 0.5f, -hx, 0, modeW, 56); hx += modeW + hg;
            // 0.79.7 (Wunsch 21.11.): EIN Knopf statt WHITE MODE | DARK MODE – er zeigt den Modus, zu dem er umschaltet.
            var tb = W.Place(W.Rect("ThemeToggle", head), 1, 0.5f, -hx, 0, TW, 56); hx += TW + (Compact ? 10f : 16f);
            W.Frame(tb, P.HeadFg, 2f);
            {
                bool dark = Theme.Mode == Theme.Dark;
                string target = dark ? Theme.White : Theme.Dark;
                var hb = W.Btn(tb, dark ? "LIGHT MODE" : "DARK MODE", 16, () => SetMode(target), out _, BtnStyle.HeadGhost, 0f);
                hb.name = "ThemeMode";
                var hr = (RectTransform)hb.transform; hr.anchorMin = Vector2.zero; hr.anchorMax = Vector2.one; hr.offsetMin = new Vector2(2, 2); hr.offsetMax = new Vector2(-2, -2);
            }
            // 0.74: Sprache DE | EN (nur dieser PC), links neben White/Dark
            var lb = W.Place(W.Rect("LangToggle", head), 1, 0.5f, -hx, 0, langW, 56);
            headRight = hx + langW;
            W.Frame(lb, P.HeadFg, 2f);
            for (int i = 0; i < 2; i++)
            {
                var lang = i == 0 ? Language.Deutsch : Language.English;
                var lbn = W.Btn(lb, i == 0 ? "DE" : "EN", 16, () => L.Set(lang), out _, BtnStyle.HeadGhost, 0f);
                lbn.name = i == 0 ? "LangDE" : "LangEN";
                var lr = (RectTransform)lbn.transform; lr.anchorMin = new Vector2(i * 0.5f, 0); lr.anchorMax = new Vector2(i * 0.5f + 0.5f, 1); lr.offsetMin = new Vector2(2, 2); lr.offsetMax = new Vector2(-2, -2);
                if (L.Current == lang) W.Recolor(lbn, P.HeadFg, P.Head);
            }

            // ---------- Fuß ----------
            foot = W.Rect("Foot", win);
            foot.anchorMin = Vector2.zero; foot.anchorMax = new Vector2(1, 0); foot.pivot = new Vector2(0.5f, 0);
            foot.offsetMin = Vector2.zero; foot.offsetMax = new Vector2(0, FootH);
            W.Img(foot, P.Paper2, false); W.Edge(foot, 0, P.Ink, Border);
            float closeW = Compact ? 168f : 200f, applyW = Compact ? 232f : 260f, badgeW = Compact ? 180f : 190f;
            closeBtn = W.Btn(foot, L.T("Schließen", "Close"), 20, RequestClose, out _, BtnStyle.Normal, 3f);
            closeBtn.name = "CloseButton";
            W.Place((RectTransform)closeBtn.transform, 1, 0.5f, -24, -1, closeW, 52);
            applyBtn = W.Btn(foot, L.T("Übernehmen", "Apply"), 20, ApplyAll, out _, BtnStyle.Primary, 3f);
            applyBtn.name = "ApplyButton";
            W.Place((RectTransform)applyBtn.transform, 1, 0.5f, -24 - closeW - 16, -1, applyW, 52);
            // 0.73.3: Aufleuchten, wenn man mit offenen Änderungen woandershin klickt
            applyFlash = W.Img(W.Stretch(W.Rect("ApplyFlash", (RectTransform)applyBtn.transform), -6, -6, -6, -6), new Color(P.Stamp.r, P.Stamp.g, P.Stamp.b, 0f), false);
            applyFlash.raycastTarget = false; applyFlash.transform.SetAsFirstSibling();   // unter der Schrift
            pendBadge = W.Place(W.Rect("Pending", foot), 1, 0.5f, -24 - closeW - 16 - applyW - 16, -1, badgeW, 32);
            W.Img(pendBadge, P.Stamp, false);
            pendText = W.Text(pendBadge, "", 16, P.OnStamp, TextAlignmentOptions.Center, "PendingText"); pendText.fontStyle = FontStyles.Bold;
            W.Stretch(pendText.rectTransform, 6, 0, 6, 0);
            pendBadge.gameObject.SetActive(false);
            statusText = W.Text(foot, "", 20, P.Ink, TextAlignmentOptions.BottomLeft, "Status");
            statusText.richText = true;
            var st = statusText.rectTransform; st.anchorMin = new Vector2(0, 0.5f); st.anchorMax = new Vector2(1, 0.5f); st.pivot = new Vector2(0, 0);
            st.offsetMin = new Vector2(28, 0); st.offsetMax = new Vector2(-(24 + closeW + 16 + applyW + 16 + badgeW + 16), 28);
            descText = W.Text(foot, "", 16, P.Ink2, TextAlignmentOptions.TopLeft, "DescText");
            descText.richText = true;
            descText.enableAutoSizing = true; descText.fontSizeMin = 12; descText.fontSizeMax = 16;   // lange Beschreibungen etwas kleiner statt abgeschnitten
            var dt = descText.rectTransform; dt.anchorMin = new Vector2(0, 0.5f); dt.anchorMax = new Vector2(1, 0.5f); dt.pivot = new Vector2(0, 1);
            dt.offsetMin = new Vector2(28, -26); dt.offsetMax = new Vector2(-(24 + closeW + 16 + applyW + 16 + 16), -2);

            // ---------- Körper ----------
            body = W.Stretch(W.Rect("Body", win), 0, HeadH, 0, FootH);

            left = W.Rect("Left", body);
            left.anchorMin = Vector2.zero; left.anchorMax = new Vector2(0, 1); left.pivot = new Vector2(0, 0.5f);
            left.offsetMin = Vector2.zero; left.offsetMax = new Vector2(NavW, 0);
            W.Img(left, P.Paper, false); W.Edge(left, 3, P.Ink, Border);
            var listArea = W.Stretch(W.Rect("List", left), 0, 4, Border + 2, 4);
            listContent = W.Scroll(listArea, 2, out listScroll, 12, 4, 6, 16);

            right = W.Rect("Right", body);
            right.anchorMin = Vector2.zero; right.anchorMax = Vector2.one;
            right.offsetMin = new Vector2(NavW, 0); right.offsetMax = Vector2.zero;

            pageHead = W.TopBar(W.Rect("PageHead", right), 0, 84);
            W.Edge(pageHead, 1, P.Ink, 2f);
            var ph = W.HRow(pageHead, 20, 40, 40, 18, 14);
            ph.childAlignment = TextAnchor.LowerLeft; ph.childForceExpandHeight = false;
            pageTitle = W.Text(pageHead, "", 34, P.Ink, TextAlignmentOptions.BottomLeft, "PageTitle"); pageTitle.fontStyle = FontStyles.Bold;
            W.Size(pageTitle, minH: 44, prefH: 44);
            pageSub = W.Text(pageHead, "", 20, P.Ink2, TextAlignmentOptions.BottomLeft, "PageSub");
            W.Size(pageSub, minH: 30, prefH: 30, minW: 100, flexW: 1);
            pageNo = W.Text(pageHead, "", 16, P.Ink2, TextAlignmentOptions.BottomRight, "PageNo"); pageNo.fontStyle = FontStyles.Bold;
            W.Size(pageNo, minH: 26, prefH: 26, minW: 150, prefW: 150);

            rowsArea = W.Rect("Rows", right);
            rowsArea.anchorMin = Vector2.zero; rowsArea.anchorMax = new Vector2(0, 1); rowsArea.pivot = new Vector2(0, 1);
            rowsArea.offsetMin = new Vector2(24, 0); rowsArea.offsetMax = new Vector2(24 + RowsW, -84);
            rowsContent = W.Scroll(rowsArea, 0, out rowsScroll, 16, 16, 24, 40);

            MenuOverlay.Create(win);
            UpdateHead();
        }

        /// <summary>0.73: nach Wechsel White/Dark oder neuen Farben alles neu bauen (Seite, Scroll und offene Änderungen bleiben).</summary>
        internal void Rebuild()
        {
            if (canvasRoot == null) return;
            bool wasOpen = gameObject.activeSelf;
            if (scaler != null) { scaler.referenceResolution = RefSize; scaler.matchWidthOrHeight = Match(); Canvas.ForceUpdateCanvases(); }   // Schriftgröße kann sich geändert haben
            float scroll = rowsScroll != null ? rowsScroll.verticalNormalizedPosition : 1f;
            float navScroll = listScroll != null ? listScroll.verticalNormalizedPosition : 1f;
            capture = null;
            foreach (Transform c in canvasRoot) { c.name = "Old_" + c.name; c.gameObject.SetActive(false); Destroy(c.gameObject); }
            dialog = null; dialogCancel = null; skView = null; pageButtons.Clear(); rowLabels.Clear();
            Build(canvasRoot);
            if (!wasOpen) return;
            UpdateApply();
            RefreshList();
            if (inSkill) ShowSkills();
            else if (current != null) { ShowPage(current, keepScroll: false); Canvas.ForceUpdateCanvases(); rowsScroll.verticalNormalizedPosition = scroll; }
            Canvas.ForceUpdateCanvases();
            if (listScroll != null) listScroll.verticalNormalizedPosition = navScroll;
        }

        /// <summary>0.74: Sprache gewechselt: Seiten neu erzeugen (Titel/Texte) und alles neu bauen. Offene Änderungen bleiben.</summary>
        internal void Relang()
        {
            if (canvasRoot == null) return;
            if (gameObject.activeSelf && pages != null)
            {
                string id = current?.Id;
                pages = MenuPages.All().Select((p, i) => (p, i)).OrderBy(x => GroupRank(x.p.Group)).ThenBy(x => x.i).Select(x => x.p).ToList();
                current = pages.FirstOrDefault(p => p.Id == id) ?? current;
            }
            Rebuild();
            if (statusText != null) statusText.text = L.T("Sprache: Deutsch.", "Language: English.") + (L.En != L.JarvisEn && Jarvis.Jarvis.CfgTrigger != null ? L.T(" Jarvis wechselt nach einem Neustart.", " Jarvis switches after a restart.") : "");
        }

        private void SetMode(string m)
        {
            if (Theme.Mode == m) return;
            Theme.Mode = m;
            Theme.Save();     // baut das Menü über Theme.Changed neu
            if (statusText != null) statusText.text = m == Theme.Dark ? L.T("Dark Mode an.", "Dark mode on.") : L.T("Light Mode an.", "Light mode on.");
        }

        /// <summary>Kopfzeile, Modus-Knopf und linke Liste passend zu Skill-Tree bzw. Modify Flow.</summary>
        private void UpdateHead()
        {
            if (headT1 == null) return;
            headT1.text = inSkill ? "SKILL TREE" : "MODIFY FLOW";
            headT2.text = $"LethalFlow {LethalFlowPlugin.PluginVersion}  ·  " + (inSkill ? L.T("Fähigkeiten freischalten", "Unlock skills") : L.T("Einstellungen aller Mods", "Settings of all mods"));
            float winW = VW, titleW = headT1.GetPreferredValues("MODIFY FLOW").x;
            // Suche zwischen Überschrift und Knöpfe; reicht der Platz nicht, fällt der Zusatz unter der Überschrift weg
            if (winW - headRight - 16f - (28f + Mathf.Max(titleW, headT2.GetPreferredValues(headT2.text).x) + 20f) < 300f)
                headT2.text = "LethalFlow " + LethalFlowPlugin.PluginVersion;
            var mt = modeBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (mt) mt.text = inSkill ? "< MODIFY FLOW" : "SKILL TREE >";
            // Formular-Nummer nur, wenn sie zwischen Überschrift und Suche passt
            float w = Mathf.Max(titleW, headT2.GetPreferredValues(headT2.text).x);
            float x = 28 + w + 28;
            var fntxt = formNo.GetComponentInChildren<TextMeshProUGUI>();
            float fw = (fntxt != null ? fntxt.GetPreferredValues(fntxt.text).x : 200) + 20;
            float free = winW - headRight - 16f - (28f + w + 20f), searchW = Mathf.Clamp(free, 200f, 420f);
            float searchX = Mathf.Min(winW / 2f - (Compact ? 0f : 110f), winW - headRight - 16f - searchW / 2f);   // Mitte der Suche
            searchX = Mathf.Max(searchX, 28f + w + 20f + searchW / 2f);
            W.Place(searchBox, 0.5f, 1f, searchX - winW / 2f, -20, searchW, 48);
            float searchLeft = searchX - searchW / 2f;
            W.Place(formNo, 0, 0.5f, x, 0, fw, 32);
            formNo.gameObject.SetActive(x + fw + 16 < searchLeft);
            left.gameObject.SetActive(!inSkill);
            right.offsetMin = new Vector2(inSkill ? 0 : NavW, 0);
            pageHead.gameObject.SetActive(!inSkill);
            rowsArea.gameObject.SetActive(!inSkill);
        }

        private void ToggleTree()
        {
            if (inSkill)
            {
                var back = pages.FirstOrDefault(p => p.Id == lastPageId && !p.Hidden) ?? pages.FirstOrDefault(p => !p.Hidden);
                if (back != null) ShowPage(back, keepScroll: false);
            }
            else RequestLeave(OpenTree);
        }

        private void OpenTree()
        {
            inSkill = true; lastInSkill = true;
            ShowSkills();
        }

        private void OnSearch(string s)
        {
            filter = (s ?? "").Trim();
            if (inSkill) { SkRedraw(); return; }
            RefreshList();
            // Passt die offene Seite nicht zur Suche, die erste passende Seite zeigen (0.68: nicht bei ungespeicherten Änderungen)
            var target = current != null && pageButtons.ContainsKey(current) ? current : (PendingCount == 0 ? pageButtons.Keys.FirstOrDefault() : current);
            if (target != null) ShowPage(target, keepScroll: false);
        }

        // ---------- Anzeigen ----------
        private static int GroupRank(string g) => g == MenuPages.GroupFlow ? 0 : g == MenuPages.GroupKeys ? 1 : g == MenuPages.GroupRecommended ? 2 : 3;

        internal void Show()
        {
            gameObject.SetActive(true);
            pages = MenuPages.All().Select((p, i) => (p, i)).OrderBy(x => GroupRank(x.p.Group)).ThenBy(x => x.i).Select(x => x.p).ToList();
            pending.Clear(); keyPending.Clear(); applyNote = ""; CloseDialog();
            statusText.text = DefaultStatus;
            UpdateApply();
            RefreshList();
            var p = pages.FirstOrDefault(x => x.Id == lastPageId && !x.Hidden) ?? pages.FirstOrDefault(x => !x.Hidden);
            if (lastInSkill) { current = p; OpenTree(); }
            else if (p != null) ShowPage(p, keepScroll: false);
        }

        /// <summary>Schließen ohne Rückfrage (nur von außen, wenn das Pausenmenü trotzdem zugeht). 0.73.3: offene Änderungen werden verworfen.</summary>
        internal void Hide()
        {
            if (!gameObject.activeSelf) return;
            capture = null;
            CloseDialog();
            if (search != null && search.isFocused) search.DeactivateInputField();
            if (PendingCount > 0) DiscardAll();   // 0.73.3: nur „Übernehmen“ macht Änderungen wirksam
            gameObject.SetActive(false);
        }

        /// <summary>0.68: Schließen-Knopf, X und Esc. Bei ungespeicherten Änderungen erst nachfragen.</summary>
        internal void RequestClose()
        {
            if (capture != null || DialogOpen) return;         // erst Belegen bzw. Rückfrage beenden
            if (Time.frameCount == lastCloseFrame) return;   // Esc kommt evtl. zweimal im selben Frame an
            lastCloseFrame = Time.frameCount;
            RequestLeave(() =>
            {
                capture = null;
                if (search != null && search.isFocused) search.DeactivateInputField();
                gameObject.SetActive(false);
            });
        }
        private int lastCloseFrame = -1;

        internal int PendingCount => pending.Count + keyPending.Count;

        /// <summary>0.73.3 (ersetzt die Rückfrage aus 0.68): Änderungen wirken nur über „Übernehmen“.
        /// Klickt man mit offenen Änderungen woandershin (anderer Reiter, Skill-Tree, Schließen), bleibt man erst stehen:
        /// der Übernehmen-Knopf leuchtet einmal auf und unten steht, was noch offen ist. Klickt man danach wieder woandershin,
        /// werden die offenen Änderungen verworfen und es geht weiter.</summary>
        internal void RequestLeave(Action then)
        {
            if (search != null && search.isFocused) search.DeactivateInputField();
            if (PendingCount == 0) { leaveWarned = false; then?.Invoke(); return; }
            if (leaveWarned)
            {
                leaveWarned = false;
                DiscardAll();
                then?.Invoke();
                return;
            }
            leaveWarned = true;
            flashStart = Time.unscaledTime;
            var names = pending.Values.Select(v => v.row.Label).ToList();
            if (keyPending.Count > 0) names.Add(keyPending.Count == 1 ? L.T("1 Taste", "1 key") : keyPending.Count + L.T(" Tasten", " keys"));
            string list = names.Count <= 4 ? string.Join(", ", names) : string.Join(", ", names.Take(4)) + L.T($" und {names.Count - 4} weitere", $" and {names.Count - 4} more");
            statusText.text = L.T($"<b>Noch nicht übernommen:</b> {list}.\nAuf „Übernehmen“ klicken – oder nochmal woandershin, dann wird es verworfen.", $"<b>Not applied yet:</b> {list}.\nClick \"Apply\" – or click elsewhere again to discard.");
        }
        private bool leaveWarned;
        private float flashStart = -10f;
        private Image applyFlash;

        private void DiscardAll()
        {
            pending.Clear(); keyPending.Clear(); applyNote = ""; leaveWarned = false;
            statusText.text = L.T("Nicht übernommene Änderungen verworfen.", "Unapplied changes discarded.");
            UpdateApply();
            if (gameObject.activeSelf && current != null && !inSkill) ShowPage(current, keepScroll: true);
        }

        // ---------- 0.68: Rückfrage-Fenster ----------
        private RectTransform dialog;
        private Action dialogCancel;
        internal bool DialogOpen => dialog != null && dialog.gameObject.activeSelf;

        /// <summary>Fenster mitten im Menü mit Text und bis zu drei Knöpfen. Der letzte Knopf gilt auch für Esc.</summary>
        internal void ShowDialog(string text, params (string label, Action act, bool filled)[] buttons)
        {
            CloseDialog();
            var P = Theme.C;
            dialog = W.Stretch(W.Rect("Dialog", window));
            W.Img(dialog, new Color(0, 0, 0, 0.6f));               // blockt Klicks aufs Menü dahinter
            var shadow = W.Place(W.Rect("Shadow", dialog), 0.5f, 0.5f, 8, -8, 840, 270);
            W.Img(shadow, P.Ink, false);
            var box = W.Place(W.Rect("Box", dialog), 0.5f, 0.5f, 0, 0, 840, 270);
            W.Img(box, P.Card); W.Frame(box, P.Ink, 3f);
            var bar = W.TopBar(W.Rect("Bar", box), 0, 40);
            W.Img(bar, P.Ink, false);
            var bt = W.Text(bar, L.T("RÜCKFRAGE", "CONFIRM"), 16, P.Paper, TextAlignmentOptions.MidlineLeft, "BarText"); bt.fontStyle = FontStyles.Bold;
            W.Stretch(bt.rectTransform, 16, 0, 16, 0);
            var t = W.Text(box, text, 22, P.Ink, TextAlignmentOptions.Center, "DialogText");
            t.enableWordWrapping = true; t.richText = true; t.overflowMode = TextOverflowModes.Overflow;
            W.Stretch(t.rectTransform, 24, 50, 24, 90);
            int n = buttons.Length; float w = 230, gap = 20, x0 = -(n * w + (n - 1) * gap) / 2f + w / 2f;
            for (int i = 0; i < n; i++)
            {
                var (label, act, filled) = buttons[i];
                var a = act;
                var b = W.Btn(box, label, 20, () => { CloseDialog(); a?.Invoke(); }, out _, filled ? BtnStyle.Primary : BtnStyle.Normal, 3f);
                b.name = "DialogButton" + i;
                W.Place((RectTransform)b.transform, 0.5f, 0f, x0 + i * (w + gap), 24 + 24, w, 48);
            }
            var last = buttons.Length > 0 ? buttons[buttons.Length - 1].act : null;
            dialogCancel = () => { CloseDialog(); last?.Invoke(); };
        }

        private void CloseDialog()
        {
            if (dialog != null) Destroy(dialog.gameObject);
            dialog = null; dialogCancel = null;
        }

        /// <summary>Für AutoTest: Knopf im Rückfrage-Fenster drücken (0, 1, 2).</summary>
        internal string DialogText => DialogOpen ? dialog.GetComponentsInChildren<TextMeshProUGUI>().FirstOrDefault(x => x.name == "DialogText")?.text : null;
        internal void DialogPress(int i)
        {
            if (!DialogOpen) return;
            var b = dialog.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name == "DialogButton" + i);
            if (b != null) b.onClick.Invoke();
        }

        internal void Select(string titleOrId)
        {
            var p = pages.FirstOrDefault(x => x.Id == titleOrId)
                    ?? pages.FirstOrDefault(x => !x.Hidden && string.Equals(x.Title, titleOrId, StringComparison.OrdinalIgnoreCase))
                    ?? pages.FirstOrDefault(x => string.Equals(x.Title, titleOrId, StringComparison.OrdinalIgnoreCase));
            if (p != null) ShowPage(p, keepScroll: false);
        }

        private void Update()
        {
            if (scaler != null && (Screen.width != lastW || Screen.height != lastH))
            {
                lastW = Screen.width; lastH = Screen.height;
                scaler.matchWidthOrHeight = Match();
                try { Canvas.ForceUpdateCanvases(); if (Compact != builtCompact || Mathf.Abs(rowsArea.rect.width - RowsW) > 1f) Rebuild(); else UpdateHead(); } catch { }
            }
            if (applyFlash != null)
            {
                float ft = (Time.unscaledTime - flashStart) / 0.9f;   // einmal auf- und abblenden (0,9 s)
                float a = ft >= 0f && ft <= 1f ? Mathf.Sin(ft * Mathf.PI) : 0f;
                var fc = Theme.C.Stamp; fc.a = 0.85f * a;
                if (applyFlash.color != fc) applyFlash.color = fc;
            }
            var kb = Keyboard.current;
            if (capture != null) { PollCapture(kb); return; }
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
            if (DialogOpen) { dialogCancel?.Invoke(); return; }
            RequestClose();
        }

        // ---------- 0.61: Taste belegen ----------
        private sealed class Capture { public int fmt; public Action<string> done; public float start; public bool released; }
        private Capture capture;

        /// <summary>0 = keine Taste, 1 = Input-System-Pfad (&lt;Keyboard&gt;/f, &lt;Mouse&gt;/rightButton), 2 = reiner Tastenname (Jarvis: J, F4).</summary>
        private static int KeyFormat(string v, ConfigEntryBase e)
        {
            if (string.IsNullOrEmpty(v)) return 0;
            if (v.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase) || v.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase)) return 1;
            if (e.Definition.Key.IndexOf("Taste", StringComparison.OrdinalIgnoreCase) >= 0 && Enum.TryParse(v.Trim(), true, out Key k) && k != Key.None) return 2;
            return 0;
        }

        private static string KeyName(string v)
        {
            if (string.IsNullOrEmpty(v)) return "-";
            string n = v.Contains("/") ? v.Substring(v.LastIndexOf('/') + 1) : v.Trim();
            if (v.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase))
                switch (n) { case "leftButton": return L.T("Maus links", "Left mouse"); case "rightButton": return L.T("Maus rechts", "Right mouse"); case "middleButton": return L.T("Mausrad-Klick", "Mouse wheel click"); case "backButton": return L.T("Maus-Taste 4", "Mouse button 4"); case "forwardButton": return L.T("Maus-Taste 5", "Mouse button 5"); default: return L.T("Maus ", "Mouse ") + n; }
            try
            {
                var kb = Keyboard.current;
                if (kb != null && Enum.TryParse(n, true, out Key k) && k != Key.None) { var c = kb[k]; if (c != null && !string.IsNullOrEmpty(c.displayName)) return c.displayName.ToUpperInvariant(); }
            }
            catch { }
            return n.Length <= 1 ? n.ToUpperInvariant() : char.ToUpperInvariant(n[0]) + n.Substring(1);
        }

        private void PollCapture(Keyboard kb)
        {
            var c = capture;
            var mouse = Mouse.current;
            bool anyMouse = mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed || mouse.backButton.isPressed || mouse.forwardButton.isPressed);
            bool anyKey = kb != null && kb.anyKey.isPressed;
            if (!c.released) { if (!anyMouse && !anyKey && Time.unscaledTime - c.start > 0.1f) c.released = true; return; }   // erst den Klick auf „Belegen“ loslassen
            string result = null; bool cancel = false;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) cancel = true;
            else if (kb != null)
            {
                foreach (var k in kb.allKeys)
                    if (k != null && k.wasPressedThisFrame && k.keyCode != Key.None) { result = c.fmt == 1 ? "<Keyboard>/" + k.name : k.keyCode.ToString(); break; }
            }
            if (result == null && !cancel && c.fmt == 1 && mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) result = "<Mouse>/leftButton";
                else if (mouse.rightButton.wasPressedThisFrame) result = "<Mouse>/rightButton";
                else if (mouse.middleButton.wasPressedThisFrame) result = "<Mouse>/middleButton";
                else if (mouse.backButton.wasPressedThisFrame) result = "<Mouse>/backButton";
                else if (mouse.forwardButton.wasPressedThisFrame) result = "<Mouse>/forwardButton";
            }
            if (result == null && !cancel) return;
            capture = null;
            try { c.done(cancel ? null : result); } catch (Exception ex) { LethalFlowPlugin.Log.LogWarning("[Modify Flow] Taste belegen: " + ex.Message); }
        }

        private static bool Has(string s, string f) => !string.IsNullOrEmpty(s) && s.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0;

        private bool PageMatches(MenuPage p)
        {
            if (p.Hidden) return false;
            if (filter.Length == 0 || Has(p.Title, filter)) return true;
            if (p.IsKeys) return KeysMatch();
            if (p.IsLook) return LookMatches();
            if (p.IsStats) return StatsMatch();
            try { return p.Rows().Any(r => Has(r.Label, filter) || Has(r.Section, filter)); } catch { return false; }
        }

        // ---------- linke Liste ----------
        private void RefreshList()
        {
            foreach (Transform c in listContent) Destroy(c.gameObject);
            pageButtons.Clear();
            string group = null; int gno = 0;
            foreach (var p in pages)
            {
                if (!PageMatches(p)) continue;
                if (p.Group != group)
                {
                    group = p.Group; gno++;
                    var g = group;
                    int n = pages.Count(x => x.Group == g && PageMatches(x));
                    NavHead(gno, g, n);
                }
                if (filter.Length == 0 && IsFolded("grp:" + p.Group, p.Group == MenuPages.GroupOther || p.Group == MenuPages.GroupRecommended) && p != current && !p.Missing) continue;   // fehlende empfohlene Mods bleiben sichtbar
                NavItem(p);
            }
            MarkSelected();
        }

        private void NavHead(int no, string group, int count)
        {
            var P = Theme.C;
            string key = "grp:" + group; bool def = group == MenuPages.GroupOther || group == MenuPages.GroupRecommended;
            bool canFold = filter.Length == 0;
            bool f = canFold && IsFolded(key, def);
            var r = W.Rect("Group", listContent);
            W.Img(r, P.Ink, canFold);
            W.Size(r, minH: 38, prefH: 38);
            var h = W.HRow(r, 10, 10, 10, 4, 4); h.childForceExpandHeight = false;
            var badge = W.Rect("No", r); W.Img(badge, P.Stamp, false); W.Size(badge, minW: 26, prefW: 26, minH: 26, prefH: 26);
            var bt = W.Text(badge, no.ToString(), 16, P.OnStamp, TextAlignmentOptions.Center, "NoText"); bt.fontStyle = FontStyles.Bold; W.Stretch(bt.rectTransform);
            var t = W.Text(r, MenuNames.Group(group).ToUpperInvariant() + (f ? $"  ({count})" : ""), 16, P.Paper, TextAlignmentOptions.MidlineLeft, "GroupText");
            t.fontStyle = FontStyles.Bold; W.Size(t, minH: 30, prefH: 30, flexW: 1);
            t.enableAutoSizing = true; t.fontSizeMin = 15; t.fontSizeMax = 18;   // 0.79.9: größer und kräftiger   // 0.74.1: „RECOMMENDED MODS (17)“ passt auch bei 32:9
            if (canFold)
            {
                var fold = W.Text(r, f ? "+" : "-", 18, P.Paper, TextAlignmentOptions.Center, "Fold"); fold.fontStyle = FontStyles.Bold;
                W.Size(fold, minW: 16, prefW: 16, minH: 22, prefH: 22);
                var b = r.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None;
                var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
                b.onClick.AddListener(() => { folded[key] = !IsFolded(key, def); var pos = listScroll.content.anchoredPosition; RefreshList(); KeepScroll(listScroll, pos); StartCoroutine(KeepScrollLater(listScroll, pos)); });
            }
            var gap = W.Rect("Gap", listContent); W.Size(gap, minH: 2, prefH: 2);
        }

        private void NavItem(MenuPage p)
        {
            var P = Theme.C;
            var page = p;
            var r = W.Rect("Button", listContent);
            var img = W.Img(r, new Color(0, 0, 0, 0));
            W.Size(r, minH: 34, prefH: 34);
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = img; b.transition = Selectable.Transition.None;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            var h = W.HRow(r, 12, 14, 8, 0, 0); h.childForceExpandHeight = false;
            var chk = W.Rect("Box", r); var ci = W.Img(chk, new Color(0, 0, 0, 0), false); W.Frame(chk, P.Ink, 2f);
            W.Size(chk, minW: 16, prefW: 16, minH: 16, prefH: 16);
            var t = W.Text(r, p.Title, 20, P.Ink, TextAlignmentOptions.MidlineLeft, "Text");
            W.Size(t, minH: 30, prefH: 30, flexW: 1);
            var look = r.gameObject.AddComponent<BtnLook>();
            look.Set(b, img, t, new Color(0, 0, 0, 0), P.Ink, P.Paper2, P.Ink);
            b.onClick.AddListener(() =>
            {
                if (page == current && !inSkill) return;
                RequestLeave(() => ShowPage(page, keepScroll: false));
            });
            pageButtons[p] = (b, ci, t);
        }

        private void MarkSelected()
        {
            var P = Theme.C;
            foreach (var kv in pageButtons)
            {
                bool sel = kv.Key == current && !inSkill;
                var look = kv.Value.btn.GetComponent<BtnLook>();
                var ink = kv.Key.Missing ? P.Red : P.Ink;   // 0.73.6: fehlende empfohlene Mod rot
                look.SetColors(sel ? P.Stamp : new Color(0, 0, 0, 0), sel ? P.OnStamp : ink);
                look.SetHover(sel ? P.Stamp : P.Paper2, sel ? P.OnStamp : ink);
                kv.Value.check.color = sel ? P.Ink : new Color(0, 0, 0, 0);
                kv.Value.text.fontStyle = sel ? FontStyles.Bold : FontStyles.Normal;
            }
        }

        // ---------- Seite ----------
        private static string DefaultStatus => L.T("Ändern, dann unten auf „Übernehmen“ klicken.", "Change things, then click \"Apply\" below.");
        private string pageStatus;   // Hinweis unten, der nur zur offenen Seite gehört (Skill-Tree, doppelte Tasten)
        private void SetPageStatus(string s) { if (statusText != null) statusText.text = pageStatus = s; }
        private void ShowPage(MenuPage p, bool keepScroll)
        {
            if (p.IsSkills) { current = current ?? pages.FirstOrDefault(x => !x.Hidden); OpenTree(); return; }
            bool fromTree = inSkill;
            inSkill = false; lastInSkill = false;
            current = p; lastPageId = p.Id;
            HideSkills();
            UpdateHead();
            if (fromTree) RefreshList();
            MarkSelected();
            var vis = pages.Where(x => !x.Hidden).ToList();
            int idx = vis.IndexOf(p) + 1;
            if (pageStatus != null && statusText.text == pageStatus) statusText.text = DefaultStatus;
            pageStatus = null;
            pageTitle.text = (p.IsLook ? "SKILL-TREE" : p.Title.ToUpperInvariant());
            pageNo.text = idx > 0 ? L.T($"Blatt {idx:00} / {vis.Count}", $"Sheet {idx:00} / {vis.Count}") : "";
            var (sub, rest) = SplitInfo(p.IsLook ? LookInfo : p.Info);
            // passt der erste Satz nicht neben die Überschrift, kommt er in den Kasten (dort bricht er um)
            float subFree = VW - NavW - 80f - 36f - 150f - pageTitle.GetPreferredValues(pageTitle.text).x;
            if (sub.Length > 0 && pageSub.GetPreferredValues(sub).x > subFree) { rest = (sub + " " + rest).Trim(); sub = ""; }
            pageSub.text = sub;
            descText.text = "";
            float scroll = rowsScroll.verticalNormalizedPosition;
            foreach (Transform c in rowsContent) Destroy(c.gameObject);
            rowLabels.Clear();
            secNo = 0;
            InfoBox(rest);

            if (p.IsKeys)
            {
                try { BuildKeys(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] Tasten: " + e); }
                Canvas.ForceUpdateCanvases();
                rowsScroll.verticalNormalizedPosition = keepScroll ? scroll : 1f;
                return;
            }
            if (p.IsLook)
            {
                try { BuildLook(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] Aussehen: " + e); }
                Canvas.ForceUpdateCanvases();
                rowsScroll.verticalNormalizedPosition = keepScroll ? scroll : 1f;
                return;
            }

            if (p.IsStats)
            {
                try { BuildStats(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] Statistiken: " + e); }
                Canvas.ForceUpdateCanvases();
                rowsScroll.verticalNormalizedPosition = keepScroll ? scroll : 1f;
                return;
            }

            List<MenuRow> rows;
            try { rows = p.Rows(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Modify Flow] Seite " + p.Title + ": " + e); rows = new List<MenuRow>(); }
            bool titleHit = filter.Length == 0 || Has(p.Title, filter);
            if (!titleHit) rows = rows.Where(r => Has(r.Label, filter) || Has(r.Section, filter)).ToList();

            // 0.44: Überschriften eingeklappt. Offen bleiben: Seiten mit nur einem Abschnitt, Mitspieler, Suche.
            var secs = rows.Select(r => r.Section).Distinct().ToList();
            bool openAll = filter.Length > 0 || secs.Count <= 1 || p.Id == "players";
            string section = null; bool hide = false, open = false;
            foreach (var r in rows)
            {
                if (r.Section != section)
                {
                    if (open) SectionEnd(!hide);
                    section = r.Section;
                    string key = p.Id + "/" + section;
                    bool def = !openAll && !(p.Id == "mods" && section == "Mods");
                    hide = !openAll && IsFolded(key, def);
                    var page = p;
                    int count = rows.Count(x => x.Section == section);
                    FoldHeader(rowsContent, string.IsNullOrEmpty(section) ? L.T("Allgemein", "General") : MenuNames.Section(section), openAll ? -1 : count, 20, 44, "Section", key, def,
                        () => ShowPage(page, keepScroll: true));
                    open = true;
                }
                if (hide) continue;
                try { BuildRow(r); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"[Modify Flow] Eintrag {r.Section}/{r.Label}: {e.Message}"); }
            }
            if (open) SectionEnd(!hide);
            if (rows.Count == 0)
            {
                var none = W.Text(rowsContent, filter.Length > 0 ? L.T("Nichts gefunden.", "Nothing found.") : L.T("Keine Einstellungen.", "No settings."), 20, Theme.C.Ink2, TextAlignmentOptions.Center);
                W.Size(none, minH: 60, prefH: 60);
            }
            Canvas.ForceUpdateCanvases();
            rowsScroll.verticalNormalizedPosition = keepScroll ? scroll : 1f;
        }

        /// <summary>Info-Text: erster Satz in die Kopfzeile, der Rest in den Kasten oben auf der Seite.</summary>
        private static (string sub, string rest) SplitInfo(string info)
        {
            info = (info ?? "").Replace("\n", " ").Trim();
            if (info.Length == 0) return ("", "");
            int i = info.IndexOf(". ", StringComparison.Ordinal);
            if (i < 0 || i > 110) return info.Length <= 110 ? (info, "") : ("", info);
            return (info.Substring(0, i + 1), info.Substring(i + 2).Trim());
        }

        /// <summary>Kasten oben auf der Seite: Ergebnis des letzten Übernehmens (rot = Neustart) und weitere Info.</summary>
        private void InfoBox(string rest)
        {
            string text = WithNote(rest ?? "").Trim();
            if (text.Length == 0) return;
            var P = Theme.C;
            var r = W.Rect("InfoBox", rowsContent);
            W.Img(r, P.Card, false); W.Frame(r, P.Ink, 2f);
            var h = W.HRow(r, 16, 20, 20, 16, 16); h.childForceExpandHeight = false; h.childAlignment = TextAnchor.UpperLeft;
            var badge = W.Rect("Badge", r); W.Img(badge, P.Ink, false); W.Size(badge, minW: 64, prefW: 64, minH: 26, prefH: 26);
            var bt = W.Text(badge, string.IsNullOrEmpty(applyNote) ? "INFO" : L.T("HINWEIS", "NOTE"), 16, P.Paper, TextAlignmentOptions.Center, "BadgeText"); bt.fontStyle = FontStyles.Bold; W.Stretch(bt.rectTransform);
            if (!string.IsNullOrEmpty(applyNote)) W.Size(badge, minW: 90, prefW: 90, minH: 26, prefH: 26);
            var t = W.Para(r, text, 20, P.Ink, "InfoText"); t.richText = true;
            W.Size(t, flexW: 1);
            Gap(28);
        }

        private void Gap(float h) { var g = W.Rect("Gap", rowsContent); W.Size(g, minH: h, prefH: h); }

        private void SectionEnd(bool withLine)
        {
            if (withLine) { var l = W.Rect("SectionEnd", rowsContent); W.Img(l, Theme.C.Ink, false); W.Size(l, minH: 2, prefH: 2); }
            Gap(26);
        }

        // ---------- Zeilen ----------
        private void BuildRow(MenuRow row)
        {
            var P = Theme.C;
            var r = W.Rect("Row", rowsContent);
            var bg = W.Img(r, P.Card);
            var h = W.HRow(r, 20, 16, 16, 12, 12); h.childForceExpandHeight = false;
            W.Edge(r, 2, P.Ink, 2f); W.Edge(r, 3, P.Ink, 2f); W.Edge(r, 1, P.RowLine, 1f);
            var hover = r.gameObject.AddComponent<RowHover>();
            hover.Bg = bg; hover.Normal = P.Card;
            hover.Enter = () => descText.text = Describe(row);
            hover.Exit = () => { };

            var col = W.Rect("LabelCol", r);
            W.VCol(col, 2);
            W.Size(col, minW: 300, prefW: 300, flexW: 1);   // feste Grundbreite: die Bedienfelder stehen in allen Zeilen untereinander
            var label = W.Text(col, row.Label, 20, P.Ink, TextAlignmentOptions.MidlineLeft, "Label");
            label.fontStyle = FontStyles.Bold; label.richText = true;
            label.enableWordWrapping = true; label.overflowMode = TextOverflowModes.Overflow;   // lange Namen brechen um statt „…“
            rowLabels[row] = label;
            string locked = row.LockedReason?.Invoke();
            string desc = (row.Desc ?? "").Trim();
            if (locked != null) desc = $"<color={Red}>{L.T("GESPERRT", "LOCKED")}: {locked}</color>" + (desc.Length > 0 ? "\n" + desc : "");
            if (desc.Length > 0)
            {
                var d = W.Para(col, desc, 18, P.Ink2, "Desc"); d.richText = locked != null;
                if (d.text.Length > 400) { d.text = d.text.Substring(0, 400) + " …"; }
            }
            var host = W.Rect("Control", r);
            W.Size(host, minW: 430, prefW: 430, minH: 44, prefH: 44, flexW: 0);
            W.HRow(host, -2);
            var reset = W.Btn(r, L.T("Std.", "Def."), 16, null, out _, BtnStyle.Ghost);
            W.Size(reset, minW: 92, prefW: 92, minH: 40, prefH: 40);
            FillControl(row, host, reset);
        }

        private static string Describe(MenuRow row)
        {
            var s = "";
            if (row.Entry != null)
            {
                s = L.T("Standard: ", "Default: ") + Show(row.Entry.DefaultValue);
                var av = row.Entry.Description?.AcceptableValues;
                if (av != null && row.Min == null) s += "   ·   " + av.ToDescriptionString().TrimStart('#', ' ');
                if (row.Section != null && row.Entry.Definition.Key != row.Label) s += "   ·   Config: [" + row.Entry.Definition.Section + "] " + row.Entry.Definition.Key;
            }
            if (!string.IsNullOrEmpty(row.AfterChange)) s += (s.Length > 0 ? "   ·   " : "") + row.AfterChange;
            return s.Replace("\n", " ");
        }

        /// <summary>Kästchen + Text als Knopf (Teil eines Umschalters AN | AUS oder einer Auswahl).</summary>
        private Button SegBtn(RectTransform host, string text, bool sel, bool can, Action onClick, float minW, bool box = true)
        {
            var P = Theme.C;
            var b = W.Btn(host, "", 18, onClick, out var t, sel ? BtnStyle.Primary : BtnStyle.Normal);
            b.interactable = can;
            t.text = text; t.fontStyle = sel ? FontStyles.Bold : FontStyles.Normal;
            if (box)
            {
                t.alignment = TextAlignmentOptions.MidlineLeft; t.margin = new Vector4(30, 0, 4, 0);
                var c = W.Rect("Box", b.transform); W.Place(c, 0, 0.5f, 12, 0, 18, 18);
                W.Img(c, new Color(0, 0, 0, 0), false); W.Frame(c, sel ? P.OnStamp : P.Ink, 2f);
                if (sel) { var x = W.Text(c, "X", 16, P.OnStamp, TextAlignmentOptions.Center, "X"); x.fontStyle = FontStyles.Bold; W.Stretch(x.rectTransform); }
            }
            float pw = t.GetPreferredValues(text).x + (box ? 44 : 32);
            W.Size(b, minW: Mathf.Max(minW, pw), prefW: Mathf.Max(minW, pw));
            return b;
        }

        private TextMeshProUGUI ValueBox(RectTransform host, string text, float w, bool flex)
        {
            var P = Theme.C;
            var box = W.Rect("ValueBox", host); W.Img(box, P.White, false); W.Frame(box, P.Ink, 2f);
            W.Size(box, minW: w, prefW: w, flexW: flex ? 1 : -1);
            var val = W.Text(box, text, 19, P.Ink, TextAlignmentOptions.Center, "Value"); val.fontStyle = FontStyles.Bold;
            W.Stretch(val.rectTransform, 6, 0, 6, 0);
            return val;
        }

        private void FillControl(MenuRow row, RectTransform host, Button reset)
        {
            foreach (Transform c in host) Destroy(c.gameObject);
            reset.onClick.RemoveAllListeners();
            var hl = host.GetComponent<HorizontalLayoutGroup>(); if (hl) hl.spacing = -2;

            if (row.Send != null)
            {
                if (hl) hl.spacing = 8;
                var field = W.Input(host, "", 18, row.Placeholder ?? "");
                field.characterLimit = 120;
                W.Size(field, minW: 200, flexW: 1);
                void Go() { var res = row.Send(field.text); statusText.text = res; if (res == Whisper.Sent || res.StartsWith("Notiz") || res.StartsWith("Keine Verbindung")) field.SetTextWithoutNotify(""); }
                field.onSubmit.AddListener(_ => Go());
                W.Size(W.Btn(host, row.ButtonText ?? "OK", 18, Go, filled: true), minW: 110, prefW: 110);
                reset.gameObject.SetActive(false);
                return;
            }
            if (row.Live != null)
            {
                var lbl = W.Text(host, row.Live() ?? "", 18, Theme.C.Ink, TextAlignmentOptions.MidlineLeft, "Live");
                W.Size(lbl, minW: 300, flexW: 1);
                var lt = lbl.gameObject.AddComponent<LiveText>();
                lt.Source = row.Live; lt.Target = lbl;
                reset.gameObject.SetActive(false);
                return;
            }
            if (row.Get != null)
            {
                if (hl) hl.spacing = 14;
                float lo = row.Min ?? 0f, hi = row.Max ?? 1f;
                var s = W.Slider(host, lo, hi, row.Get(), false);
                W.Size(s, minW: 240, flexW: 1);
                var lbl = ValueBox(host, row.Format != null ? row.Format(row.Get()) : row.Get().ToString("0.##"), 96, false);
                s.onValueChanged.AddListener(v => { row.Set(v); lbl.text = row.Format != null ? row.Format(v) : v.ToString("0.##"); });
                reset.gameObject.SetActive(false);
                return;
            }
            if (row.Button != null)
            {
                W.Size(W.Btn(host, row.ButtonText ?? "OK", 18, row.Button, BtnStyle.Dark), minW: 180, prefW: 180);
                Spacer(host);
                reset.gameObject.SetActive(false);
                return;
            }
            if (row.Entry == null) { Spacer(host); reset.gameObject.SetActive(false); return; }   // 0.87: reine Hinweiszeile (z. B. Warnung zum API-Schlüssel)
            var e = row.Entry;
            var type = e.SettingType;
            string locked = row.LockedReason?.Invoke();
            bool can = locked == null;
            reset.interactable = can;
            reset.onClick.AddListener(() => Commit(row, e.DefaultValue, host, reset));
            Action refresh = () => FillControl(row, host, reset);
            if (rowLabels.TryGetValue(row, out var lab) && lab != null)
                lab.text = pending.ContainsKey(e) ? row.Label + $"  <color={Theme.RichHex(Theme.C.StampInk)}>* {L.T("GEÄNDERT", "CHANGED")}</color>" : row.Label;

            if (type == typeof(bool))
            {
                bool v = (bool)Val(e);
                SegBtn(host, L.T("AN", "ON"), v, can, () => { if (!(bool)Val(e)) Commit(row, true, host, reset); }, 110).name = "On";
                SegBtn(host, L.T("AUS", "OFF"), !v, can, () => { if ((bool)Val(e)) Commit(row, false, host, reset); }, 110).name = "Off";
                Spacer(host);
                return;
            }

            var list = ListValues(e);
            if (list != null && list.Length > 0)
            {
                int idx = Array.FindIndex(list, x => Equals(x, Val(e)));
                // 0.73: wenige kurze Werte als Auswahl nebeneinander (wie im Entwurf), sonst < Wert >
                if (list.Length <= 4 && list.Sum(x => Show(x).Length) <= 26)
                {
                    foreach (var o in list)
                    {
                        var ov = o;
                        SegBtn(host, Show(o), Equals(o, Val(e)), can, () => { if (!Equals(ov, Val(e))) Commit(row, ov, host, reset); }, 60, false);
                    }
                    Spacer(host);
                    return;
                }
                var prev = W.Btn(host, "<", 20, () => Commit(row, list[(Math.Max(idx, 0) - 1 + list.Length) % list.Length], host, reset));
                W.Size(prev, minW: 44, prefW: 44); prev.interactable = can;
                ValueBox(host, Show(Val(e)), 200, true);
                var next = W.Btn(host, ">", 20, () => Commit(row, list[(idx + 1) % list.Length], host, reset));
                W.Size(next, minW: 44, prefW: 44); next.interactable = can;
                return;
            }

            if (IsNumber(type))
            {
                var range = Range(row);
                var field = W.Input(host, Show(Val(e)), 19);
                field.interactable = can;
                if (range != null)
                {
                    if (hl) hl.spacing = 14;
                    bool whole = type != typeof(float) && type != typeof(double) && type != typeof(decimal);
                    var s = W.Slider(host, range.Value.min, range.Value.max, Convert.ToSingle(Val(e), CultureInfo.InvariantCulture), whole);
                    s.transform.SetAsFirstSibling();
                    W.Size(s, minW: 240, flexW: 1); s.interactable = can;
                    W.Size(field, minW: 110, prefW: 110);
                    field.textComponent.alignment = TextAlignmentOptions.Center; field.textComponent.fontStyle = FontStyles.Bold;
                    s.onValueChanged.AddListener(x => field.SetTextWithoutNotify(Show(ToType(x, type))));
                    s.gameObject.AddComponent<SliderRelease>().Released = () => Commit(row, ToType(s.value, type), host, reset);
                }
                else W.Size(field, minW: 200, flexW: 1);
                field.onEndEdit.AddListener(txt =>
                {
                    if (TryParseNumber(txt, type, out var v)) Commit(row, v, host, reset);
                    else { statusText.text = L.T($"Ungültige Zahl für {row.Label}: „{txt}“", $"Invalid number for {row.Label}: \"{txt}\""); refresh(); }
                });
                return;
            }

            // 0.45: Farbwerte (#RRGGBB) als Farbfeld mit Namen statt Code
            if (type == typeof(string) && IsHexColor((string)Val(e)))
            {
                string cur = (string)Val(e);
                int idx = NearestColor(cur, out bool exact);
                var prev = W.Btn(host, "<", 20, () => Commit(row, Palette[(idx - (exact ? 1 : 0) + Palette.Length) % Palette.Length].hex, host, reset));
                W.Size(prev, minW: 44, prefW: 44); prev.interactable = can;
                var sw = W.Rect("Swatch", host);
                ColorUtility.TryParseHtmlString(cur, out var col); col.a = 1f;
                W.Img(sw, col, false); W.Frame(sw, Theme.C.Ink, 2f); W.Size(sw, minW: 44, prefW: 44);
                ValueBox(host, exact ? MenuEn.Word(Palette[idx].name) : L.T("Eigene Farbe (wie ", "Custom colour (like ") + MenuEn.Word(Palette[idx].name) + ")", 160, true);
                var next = W.Btn(host, ">", 20, () => Commit(row, Palette[(idx + 1) % Palette.Length].hex, host, reset));
                W.Size(next, minW: 44, prefW: 44); next.interactable = can;
                return;
            }

            // 0.61: Tasten per Druck belegen statt Text tippen (Test: getippte Taste ließ sich nicht übernehmen)
            if (type == typeof(string) && KeyFormat((string)Val(e), e) != 0)
            {
                int fmt = KeyFormat((string)Val(e), e);
                var val = ValueBox(host, KeyName((string)Val(e)), 200, true);
                var btn = W.Btn(host, L.T("Belegen", "Assign"), 18, null, BtnStyle.Dark);
                W.Size(btn, minW: 130, prefW: 130); btn.interactable = can;
                btn.onClick.AddListener(() =>
                {
                    val.text = L.T("Taste drücken … (Esc = abbrechen)", "Press a key … (Esc = cancel)");
                    statusText.text = L.T($"{row.Label}: jetzt die gewünschte Taste drücken.", $"{row.Label}: now press the key you want.");
                    capture = new Capture { fmt = fmt, done = v => { if (v == null) { val.text = KeyName((string)Val(e)); statusText.text = L.T("Belegen abgebrochen.", "Assigning cancelled."); } else Commit(row, v, host, reset); }, start = Time.unscaledTime };
                });
                return;
            }

            if (type == typeof(string) || TomlTypeConverter.CanConvert(type))
            {
                string cur = type == typeof(string) ? (string)Val(e) : TomlTypeConverter.ConvertToString(Val(e), type);
                var field = W.Input(host, cur, 19);
                field.interactable = can;
                W.Size(field, minW: 200, flexW: 1);
                field.onEndEdit.AddListener(txt =>
                {
                    object v;
                    try { v = type == typeof(string) ? txt : TomlTypeConverter.ConvertToValue(txt, type); }
                    catch { statusText.text = L.T($"Ungültiger Wert für {row.Label}: „{txt}“", $"Invalid value for {row.Label}: \"{txt}\""); refresh(); return; }
                    if (!Equals(v, Val(e))) Commit(row, v, host, reset);
                });
                return;
            }

            var ro = W.Text(host, Show(Val(e)) + L.T("  (im Mod-Manager ändern)", "  (change in the mod manager)"), 17, Theme.C.Ink2);
            W.Size(ro, minW: 200, flexW: 1);
            reset.interactable = false;
        }

        private static readonly (string name, string hex)[] Palette =
        {
            ("Grün", "#03E715"), ("Hellgrün", "#7CFC00"), ("Dunkelgrün", "#064F00"), ("Tannengrün", "#075200"),
            ("Mintgrün", "#00BC0F"), ("Blassgrün", "#DBFFBA"), ("Türkis", "#3FE0C5"), ("Hellblau", "#B1D2FF"),
            ("Blau", "#3F7FFF"), ("Lila", "#A050FF"), ("Pink", "#FF4FD8"), ("Rot", "#FF3030"),
            ("Orange", "#FF8C1A"), ("Gold", "#E6B800"), ("Gelb", "#FFE84F"), ("Weiß", "#FFFFFF"),
            ("Hellgrau", "#CFCFCF"), ("Grau", "#878787"), ("Dunkelgrau", "#3A3A3A"), ("Schwarz", "#101010"),
        };

        private static bool IsHexColor(string v) =>
            v != null && (v.Length == 7 || v.Length == 9) && v[0] == '#' && v.Skip(1).All(Uri.IsHexDigit);

        private static int NearestColor(string hex, out bool exact)
        {
            exact = false;
            ColorUtility.TryParseHtmlString(hex, out var c);
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < Palette.Length; i++)
            {
                if (string.Equals(Palette[i].hex, hex.Substring(0, 7), StringComparison.OrdinalIgnoreCase)) { exact = true; return i; }
                ColorUtility.TryParseHtmlString(Palette[i].hex, out var p);
                float d = (c.r - p.r) * (c.r - p.r) + (c.g - p.g) * (c.g - p.g) + (c.b - p.b) * (c.b - p.b);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static void Spacer(RectTransform host) => W.Size(W.Rect("Spacer", host), flexW: 1);

        private object Val(ConfigEntryBase e) => pending.TryGetValue(e, out var p) ? p.value : e.BoxedValue;

        /// <summary>0.44: Änderung nur vormerken. Geschrieben wird erst mit „Übernehmen“ (oder beim Schließen).</summary>
        private void Commit(MenuRow row, object value, RectTransform host, Button reset)
        {
            var e = row.Entry;
            if (row.LockedReason?.Invoke() != null) return;
            try { value = e.Description?.AcceptableValues != null ? e.Description.AcceptableValues.Clamp(value) : value; } catch { }
            if (Equals(value, e.BoxedValue)) pending.Remove(e); else pending[e] = (row, value);
            applyNote = ""; leaveWarned = false;
            statusText.text = PendingCount == 0 ? L.T("Keine offenen Änderungen.", "No open changes.")
                : L.T($"{row.Label} = {Show(value)}   ·   {PendingCount} Änderung(en) offen, unten auf „Übernehmen“ klicken.", $"{row.Label} = {Show(value)}   ·   {PendingCount} change(s) open, click \"Apply\" below.");
            UpdateApply();
            FillControl(row, host, reset);
        }

        private void UpdateApply()
        {
            if (applyBtn == null) return;
            applyBtn.interactable = true;   // 0.61: immer klickbar (Klick beendet erst das Textfeld, dann ist die Änderung vorgemerkt)
            var t = applyBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (t != null) t.text = PendingCount > 0 ? L.T("Übernehmen", "Apply") + $" ({PendingCount})" : L.T("Übernehmen", "Apply");
            if (pendBadge != null)
            {
                pendBadge.gameObject.SetActive(PendingCount > 0);
                if (pendText != null) pendText.text = PendingCount + L.T(" ungespeichert", " unsaved");
            }
        }

        /// <summary>Alle vorgemerkten Änderungen schreiben. Module mit Live-Übernahme reagieren sofort (SettingChanged),
        /// alles andere steht danach rot in der Info.</summary>
        private void ApplyAll()
        {
            if (PendingCount == 0) { statusText.text = WithNote(L.T("Keine offenen Änderungen.", "No open changes.")); return; }
            var now = new List<string>(); var round = new List<string>(); var restart = new List<string>(); var failed = new List<string>();
            // 0.68: Tasten (wirken sofort, auch im Spiel-Menü)
            if (keyPending.Count > 0)
            {
                int n = keyPending.Count;
                failed.AddRange(ApplyKeys());
                now.Add(n == 1 ? L.T("1 Taste", "1 key") : n + L.T(" Tasten", " keys"));
            }
            var files = new HashSet<ConfigFile>();
            foreach (var kv in pending.ToList())
            {
                var e = kv.Key; var row = kv.Value.row;
                try
                {
                    e.BoxedValue = kv.Value.value;
                    files.Add(e.ConfigFile);
                    var kind = row.Kind ?? Live.Of(e);
                    (kind == LiveKind.Now ? now : kind == LiveKind.NextRound ? round : restart).Add(row.Label);
                }
                catch (Exception ex)
                {
                    failed.Add(row.Label);
                    LethalFlowPlugin.Log.LogWarning($"[Modify Flow] {e.Definition}: {ex}");
                }
            }
            foreach (var f in files) try { if (!f.SaveOnConfigSet) f.Save(); } catch { }
            pending.Clear(); leaveWarned = false;

            var sb = new System.Text.StringBuilder();
            if (restart.Count > 0) sb.Append($"<color={Red}>{L.T("Erst nach einem Neustart", "Only after a restart")}: {string.Join(", ", restart)}.</color>\n");
            if (round.Count > 0) sb.Append(L.T("Ab der nächsten Runde: ", "From the next round: ")).Append(string.Join(", ", round)).Append(".\n");
            if (now.Count > 0) sb.Append(L.T("Sofort übernommen: ", "Applied now: ")).Append(string.Join(", ", now)).Append(".\n");
            if (failed.Count > 0) sb.Append($"<color={Red}>{L.T("Nicht gespeichert", "Not saved")}: {string.Join(", ", failed)}.</color>\n");
            applyNote = sb.ToString().TrimEnd('\n');
            statusText.text = restart.Count > 0 ? L.T($"Gespeichert. {restart.Count} Änderung(en) wirken erst nach einem Neustart.", $"Saved. {restart.Count} change(s) only take effect after a restart.") : L.T("Gespeichert und übernommen.", "Saved and applied.");
            LethalFlowPlugin.Log.LogInfo("[Modify Flow] Übernommen: " + System.Text.RegularExpressions.Regex.Replace(applyNote, "<.*?>", "").Replace("\n", " "));
            UpdateApply();
            if (gameObject.activeSelf && current != null && !inSkill) ShowPage(current, keepScroll: true);
        }

        private string WithNote(string s) => string.IsNullOrEmpty(applyNote) ? s : applyNote + (string.IsNullOrEmpty(s) ? "" : "\n" + s);

        // ---------- Einklappen ----------
        private static bool IsFolded(string key, bool def) => folded.TryGetValue(key, out var f) ? f : def;

        /// <summary>0.73: Abschnittskopf wie im Formular: Buchstabe, Name, rechts EINKLAPPEN / AUFKLAPPEN.</summary>
        private void FoldHeader(Transform parent, string text, int count, float size, float height, string name, string key, bool def, Action redraw)
        {
            var P = Theme.C;
            bool f = filter.Length == 0 && IsFolded(key, def);
            bool canFold = count >= 0 && filter.Length == 0;
            var h = W.Rect(name, parent);
            var img = W.Img(h, P.Paper2, canFold);
            W.Size(h, minH: height, prefH: height);
            W.Frame(h, P.Ink, 2f);
            var row = W.HRow(h, 12, 16, 16, 0, 0); row.childForceExpandHeight = false;
            var badge = W.Rect("Letter", h); W.Img(badge, P.Ink, false); W.Size(badge, minW: 26, prefW: 26, minH: 24, prefH: 24);
            var lt = W.Text(badge, ((char)('A' + Mathf.Min(secNo++, 25))).ToString(), 16, P.Paper, TextAlignmentOptions.Center, "LetterText"); lt.fontStyle = FontStyles.Bold; W.Stretch(lt.rectTransform);
            var t = W.Text(h, text.ToUpperInvariant() + (canFold && f ? $"   ({count})" : ""), size, P.Ink, TextAlignmentOptions.MidlineLeft, "HeaderText");
            t.fontStyle = FontStyles.Bold; W.Size(t, minH: 28, prefH: 28, flexW: 1);
            if (!canFold) return;
            var chev = W.Text(h, f ? L.T("+ AUFKLAPPEN", "+ EXPAND") : L.T("- EINKLAPPEN", "- COLLAPSE"), 16, P.Ink, TextAlignmentOptions.MidlineRight, "Chev"); chev.fontStyle = FontStyles.Bold;
            W.Size(chev, minW: 150, prefW: 150, minH: 28, prefH: 28);
            var b = h.gameObject.AddComponent<Button>();
            b.targetGraphic = img; b.transition = Selectable.Transition.None;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            var hov = h.gameObject.AddComponent<RowHover>(); hov.Bg = img; hov.Normal = P.Paper2;
            b.onClick.AddListener(() =>
            {
                // 0.72: beim Auf-/Zuklappen bleibt die Ansicht dort stehen, wo man geklickt hat (kein Springen)
                var sr = parent != null ? parent.GetComponentInParent<ScrollRect>() : null;
                var pos = sr != null && sr.content != null ? sr.content.anchoredPosition : Vector2.zero;
                folded[key] = !IsFolded(key, def);
                redraw();
                if (sr != null && sr.content != null) { KeepScroll(sr, pos); StartCoroutine(KeepScrollLater(sr, pos)); }
            });
        }

        private static void KeepScroll(ScrollRect sr, Vector2 pos)
        {
            if (sr == null || sr.content == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
            sr.StopMovement();
            float max = Mathf.Max(0f, sr.content.rect.height - ((RectTransform)sr.viewport ?? (RectTransform)sr.transform).rect.height);
            sr.content.anchoredPosition = new Vector2(pos.x, Mathf.Clamp(pos.y, 0f, max));
        }

        private IEnumerator KeepScrollLater(ScrollRect sr, Vector2 pos)
        {
            yield return null;   // Unity baut das Layout nach dem Zerstören der alten Zeilen erst im nächsten Bild fertig
            KeepScroll(sr, pos);
        }

        // ---------- Werte ----------
        private static object[] ListValues(ConfigEntryBase e)
        {
            var t = e.SettingType;
            if (t.IsEnum && !t.IsDefined(typeof(FlagsAttribute), false)) return Enum.GetValues(t).Cast<object>().ToArray();
            var av = e.Description?.AcceptableValues;
            var lt = av?.GetType();
            while (lt != null && !(lt.IsGenericType && lt.GetGenericTypeDefinition() == typeof(AcceptableValueList<>))) lt = lt.BaseType;   // auch Unterklassen (KI-Modell)
            if (lt != null)
                return ((Array)av.GetType().GetProperty("AcceptableValues").GetValue(av)).Cast<object>().ToArray();
            return null;
        }

        private static (float min, float max)? Range(MenuRow row)
        {
            if (row.Min != null && row.Max != null) return (row.Min.Value, row.Max.Value);
            var av = row.Entry.Description?.AcceptableValues;
            if (av != null && av.GetType().IsGenericType && av.GetType().GetGenericTypeDefinition() == typeof(AcceptableValueRange<>))
            {
                var min = Convert.ToSingle(av.GetType().GetProperty("MinValue").GetValue(av), CultureInfo.InvariantCulture);
                var max = Convert.ToSingle(av.GetType().GetProperty("MaxValue").GetValue(av), CultureInfo.InvariantCulture);
                if (max > min) return (min, max);
            }
            return null;
        }

        private static bool IsNumber(Type t) =>
            t == typeof(int) || t == typeof(float) || t == typeof(double) || t == typeof(long) || t == typeof(short) ||
            t == typeof(byte) || t == typeof(uint) || t == typeof(ushort) || t == typeof(ulong) || t == typeof(sbyte) || t == typeof(decimal);

        private static object ToType(float v, Type t)
        {
            if (t == typeof(float)) return (float)Math.Round(v, 3);
            if (t == typeof(double)) return Math.Round((double)v, 3);
            if (t == typeof(decimal)) return (decimal)Math.Round(v, 3);
            return Convert.ChangeType(Mathf.RoundToInt(v), t, CultureInfo.InvariantCulture);
        }

        private static bool TryParseNumber(string s, Type t, out object v)
        {
            v = null;
            if (!double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return false;
            try
            {
                v = t == typeof(float) ? (object)(float)d : t == typeof(double) ? d : t == typeof(decimal) ? (object)(decimal)d
                    : Convert.ChangeType(Math.Round(d), t, CultureInfo.InvariantCulture);
                return true;
            }
            catch { return false; }
        }

        internal static string Show(object v)
        {
            switch (v)
            {
                case null: return "";
                case bool b: return b ? L.T("AN", "ON") : L.T("AUS", "OFF");
                case float f: return f.ToString("0.###", CultureInfo.InvariantCulture);
                case double d: return d.ToString("0.###", CultureInfo.InvariantCulture);
                case string s: return L.T(s, Winter.WinterLook.TreesEn(s));
                case Gameplay.HealthShow h: return h == Gameplay.HealthShow.Immer ? L.T("Immer", "Always") : L.T("Nur bei Schaden", "Only on damage");
                case Jarvis.HudModel m: return m == Jarvis.HudModel.Aus ? L.T("Aus", "Off") : m == Jarvis.HudModel.Linse ? L.T("Linse + Maske", "Lens + mask") : m == Jarvis.HudModel.Visierrand ? L.T("Visierrand", "Visor edge") : L.T("Oszilloskop-Kasten", "Oscilloscope box");
                case Jarvis.MapLook m: return m == Jarvis.MapLook.Linien ? L.T("Linien", "Lines") : L.T("Schiffskarte", "Ship map");
                case Jarvis.JarvisOutput o: return o == Jarvis.JarvisOutput.NurStimme ? L.T("Nur Stimme", "Voice only") : o == Jarvis.JarvisOutput.NurChat ? L.T("Nur Chat", "Chat only") : L.T("Stimme + Chat", "Voice + chat");
            }
            try { if (TomlTypeConverter.CanConvert(v.GetType())) return TomlTypeConverter.ConvertToString(v, v.GetType()); } catch { }
            return v.ToString();
        }
    }
}

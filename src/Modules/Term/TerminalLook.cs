// Terminal-Aussehen (0.20.0): Farben wie bisher bei Terminal Stuff (bisherige Werte), Licht und Bildschirm im Schiff an,
// und ein eigener LethalFlow-Startbildschirm (EIGENE IDEE, ersetzt das "FORTUNE-9 OS PLUS"-Bild von Terminal Stuff).

using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Term
{
    internal static class TerminalLook
    {
        private static ConfigEntry<bool> customColors, screenInShip, lightOn, homeScreen;
        private static ConfigEntry<string> cBody, cButtons, cKeyboard, cText, cMoney, cMoneyBg, cCaret, cScroll, cScrollBg, cLight, cAccent, cGold;
        private static ConfigEntry<float> moneyBgAlpha;

        internal static void Bind(ConfigFile c)
        {
            const string S = "Terminal";
            homeScreen = c.Bind(S, "LethalFlow-Startbildschirm", true, "Eigener Startbildschirm mit Schiffsstatus statt des Vanilla-Textes.");
            screenInShip = c.Bind(S, "Bildschirm im Schiff an", true, "Der Terminal-Bildschirm bleibt an, solange du im Schiff bist (sonst nur bei Benutzung).");
            lightOn = c.Bind(S, "Licht immer an", true, "Das Terminal-Licht bleibt an, solange der Bildschirm an ist.");
            customColors = c.Bind(S, "Eigene Farben", true, "Farben unten benutzen. Aus = Vanilla-Farben.");
            const string F = "Terminal-Farben";
            cBody = c.Bind(F, "Gehäuse", "#CFCFCF", "");
            cButtons = c.Bind(F, "Tasten", "#B1D2FF", "");
            cKeyboard = c.Bind(F, "Tastatur", "#878787", "");
            cText = c.Bind(F, "Text", "#03E715", "");
            cMoney = c.Bind(F, "Credits", "#03E715", "");
            cMoneyBg = c.Bind(F, "Credits-Hintergrund", "#064F00", "");
            moneyBgAlpha = c.Bind(F, "Credits-Hintergrund Deckkraft", 0.1f, "");
            cCaret = c.Bind(F, "Cursor", "#00BC0F", "");
            cScroll = c.Bind(F, "Scrollbalken", "#075200", "");
            cScrollBg = c.Bind(F, "Scrollbalken-Hintergrund", "#075200", "");
            cLight = c.Bind(F, "Licht", "#DBFFBA", "");
            cAccent = c.Bind(F, "Akzent (LethalFlow)", "#3FE0C5", "Farbe für Überschriften und Befehle auf dem Startbildschirm.");
            cGold = c.Bind(F, "Akzent 2 (LethalFlow)", "#E6B800", "");
        }

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(Terminal), "Start"), postfix: new HarmonyMethod(typeof(TerminalLook), nameof(AfterStart)));
            h.Patch(AccessTools.Method(typeof(Terminal), "BeginUsingTerminal"), prefix: new HarmonyMethod(typeof(TerminalLook), nameof(BeforeBegin)), postfix: new HarmonyMethod(typeof(TerminalLook), nameof(AfterBegin)));
            // 0.44: Farben, Bildschirm und Licht wirken sofort
            Menu.Live.On("Terminal-Farben", Recolor);
            Menu.Live.On("Terminal", Recolor, "Eigene Farben", "Bildschirm im Schiff an", "Licht immer an");
        }

        private static Terminal current;
        // Vanilla-Farben merken, damit „Eigene Farben“ aus wieder auf Vanilla zurückstellt
        private static readonly System.Collections.Generic.List<(System.Action<Color> set, Color c)> vanilla = new System.Collections.Generic.List<(System.Action<Color>, Color)>();

        private static void Recolor()
        {
            if (current == null) return;
            if (customColors.Value) Colors(current);
            else foreach (var (set, c) in vanilla) set(c);
        }

        internal static string Accent(string s) => $"<color={cAccent.Value}>{s}</color>";
        internal static string Gold(string s) => $"<color={cGold.Value}>{s}</color>";
        internal static string Dim(string s) => $"<color=#6B7B86>{s}</color>";
        internal static string Title(string s) => Gold("// ") + Accent(s);

        private static Color Hex(string s, Color fallback) => ColorUtility.TryParseHtmlString(s.Trim(), out var c) ? c : fallback;

        private static void AfterStart(Terminal __instance)
        {
            try
            {
                current = __instance;
                vanilla.Clear();
                if (customColors.Value) Colors(__instance);
                // 0.44: immer anhängen, damit „Bildschirm im Schiff“/„Licht immer an“ auch nachträglich eingeschaltet wirken
                if (__instance.GetComponent<ScreenKeeper>() == null) __instance.gameObject.AddComponent<ScreenKeeper>().term = __instance;
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Terminal-Farben: " + e); }
        }

        private static void Colors(Terminal t)
        {
            bool first = vanilla.Count == 0;   // beim ersten Mal die Vanilla-Farben merken
            void P(Color old, System.Action<Color> set, string hex) { if (first) vanilla.Add((set, old)); set(Hex(hex, old)); }

            var body = GameObject.Find("Environment/HangarShip/Terminal");
            var mr = body != null ? body.GetComponent<MeshRenderer>() : null;
            if (mr != null)
            {
                var mats = mr.materials;
                if (mats.Length > 0) { var m0 = mats[0]; P(m0.color, c => m0.color = c, cBody.Value); }
                if (mats.Length > 1 && mats.Length <= 3) { var m1 = mats[1]; P(m1.color, c => m1.color = c, cButtons.Value); }
            }
            var kb = GameObject.Find("Environment/HangarShip/Terminal/Terminal.003");
            var kmr = kb != null ? kb.GetComponent<MeshRenderer>() : null;
            if (kmr != null) { var km = kmr.material; P(km.color, c => km.color = c, cKeyboard.Value); }

            P(t.screenText.textComponent.color, c => t.screenText.textComponent.color = c, cText.Value);
            P(t.topRightText.color, c => t.topRightText.color = c, cMoney.Value);
            P(t.screenText.caretColor, c => t.screenText.caretColor = c, cCaret.Value);
            if (t.scrollBarVertical != null)
            {
                var sb = t.scrollBarVertical.image;
                if (sb != null) P(sb.color, c => sb.color = c, cScroll.Value);
                var bg = t.scrollBarVertical.GetComponent<Image>();
                if (bg != null) P(bg.color, c => bg.color = c, cScrollBg.Value);
            }
            if (t.terminalLight != null) P(t.terminalLight.color, c => t.terminalLight.color = c, cLight.Value);
            var root = t.terminalUIScreen.transform.childCount > 0 ? t.terminalUIScreen.transform.GetChild(0) : null;
            var money = root != null && root.childCount >= 6 ? root.GetChild(5).GetComponent<Image>() : null;
            if (money != null)
            {
                if (first) { var old = money.color; vanilla.Add((c => money.color = c, old)); }
                var c2 = Hex(cMoneyBg.Value, money.color); c2.a = moneyBgAlpha.Value; money.color = c2;
            }
        }

        // Startbildschirm vor dem Öffnen frisch schreiben (Tag, Quote, Mond ändern sich)
        private static void BeforeBegin(Terminal __instance)
        {
            try
            {
                if (!homeScreen.Value) return;
                var nodes = __instance.terminalNodes != null ? __instance.terminalNodes.specialNodes : null;
                if (nodes == null || nodes.Count < 2) return;
                nodes[1].displayText = Home(__instance);
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Terminal-Startbildschirm: " + e); }
        }

        // 0.64: Vanilla zeigt ab dem zweiten Öffnen pro Sitzung nur einen leeren Knoten (specialNodes[13], nur die
        // Credits oben rechts). Mit dem LethalFlow-Startbildschirm kommt jetzt bei jedem Öffnen die Hauptansicht.
        private static void AfterBegin(Terminal __instance)
        {
            try
            {
                if (!homeScreen.Value) return;
                var nodes = __instance.terminalNodes != null ? __instance.terminalNodes.specialNodes : null;
                if (nodes == null || nodes.Count < 14 || __instance.currentNode != nodes[13]) return;
                __instance.LoadNewNode(nodes[1]);
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Terminal-Startbildschirm: " + e); }
        }

        private static void ShowIdleHome(Terminal t)
        {
            if (nextHomeFail) return;
            try
            {
                var nodes = t.terminalNodes != null ? t.terminalNodes.specialNodes : null;
                if (t.screenText == null || nodes == null || nodes.Count < 2) return;
                var cur = t.currentNode;
                bool idle = cur == null || cur == nodes[1] || (nodes.Count > 13 && cur == nodes[13]);
                if (!idle) return;
                string home = Home(t);
                if (t.screenText.text != home) t.screenText.text = home;
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Terminal-Startbildschirm (Ruhe): " + e.Message); nextHomeFail = true; }
        }
        private static bool nextHomeFail;

        private static string Home(Terminal t)
        {
            var sor = StartOfRound.Instance;
            var tod = TimeOfDay.Instance;
            var sb = new StringBuilder();
            // Kleines Bild: Schiff im Orbit vor dem Planeten (wie die Drohnen-Ansicht)
            sb.Append(Dim("   .        *          .        *     .") + "\n");
            sb.Append(Dim("        .        ") + Gold("_.--\"\"--._") + Dim("        .") + "\n");
            sb.Append(Dim("   *          ") + Gold(".'  ~  .   '.") + Dim("   *") + "\n");
            sb.Append("             " + Gold("/  .   ~~   . \\") + "   " + Accent("__/=\\__") + "\n");
            sb.Append("             " + Gold("|  ~~  .   ~  |") + "  " + Accent("|=[LF]=|>") + "\n");
            sb.Append(Dim("      .      ") + Gold("\\   .  ~~  . /") + "   " + Accent("\\_____/") + "\n");
            sb.Append(Dim("              ") + Gold("'._  ~   _.'") + Dim("      .       *") + "\n");
            sb.Append(Dim("   *             ") + Gold("'-....-'") + Dim("   .") + "\n\n");
            sb.Append(Gold("  L E T H A L ") + Accent("F L O W") + Dim(L.T("   //  SCHIFFS-OS ", "   //  SHIP OS ") + LethalFlowPlugin.PluginVersion) + "\n");
            sb.Append("  " + Accent(new string('~', 38)) + "\n\n");

            if (sor != null && tod != null)
            {
                int days = Mathf.Max(0, tod.daysUntilDeadline);
                sb.Append($"  {Dim(L.T("TAG", "DAY"))}    {sor.gameStats.daysSpent + 1}        {Dim(L.T("FRIST", "DEADLINE"))}  {days} {(days == 1 ? L.T("Tag", "day") : L.T("Tage", "days"))}\n");
                sb.Append($"  {Dim(L.T("QUOTE", "QUOTA"))}  {tod.quotaFulfilled} / {tod.profitQuota}\n");
                var lvl = sor.currentLevel;
                if (lvl != null)
                {
                    string weather = !Ship.AntennaWeather.Known ? L.T("Wetter: kein Signal", "weather: no signal") : lvl.currentWeather == LevelWeatherType.None ? L.T("klar", "clear") : Ship.AntennaWeather.Tag(lvl.currentWeather);   // 0.71 Antenne, 0.77.9 mit Bonus
                    sb.Append($"  {Dim(L.T("MOND", "MOON"))}   {lvl.PlanetName}  ({weather})\n");
                }
                if (t.numberOfItemsInDropship > 0)
                    sb.Append($"  {Dim(L.T("LIEFERUNG", "DELIVERY"))}  {t.numberOfItemsInDropship} {L.T("unterwegs", "on the way")}\n");
            }
            sb.Append("\n");
            sb.Append($"  >{Accent("FLOW")}   {L.T("LethalFlow-Befehle", "LethalFlow commands")}\n");
            sb.Append($"  >{Accent("HELP")}   {L.T("Spiel", "Game")}   >{Accent("MOONS")}  {L.T("Monde", "Moons")}   >{Accent("STORE")}  Shop\n\n");
            return sb.ToString();
        }

        // Hält Bildschirm und Licht an, solange man im Schiff ist (wie Terminal Stuff "inship" + "alwayson")
        internal class ScreenKeeper : MonoBehaviour
        {
            internal Terminal term;
            private bool wasKeeping;
            private void LateUpdate()
            {
                if (term == null || term.terminalUIScreen == null) return;
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                if (me == null) return;
                bool inShip = !me.isPlayerDead && me.isInHangarShipRoom;
                bool show = term.terminalInUse || (screenInShip.Value && inShip);
                var go = term.terminalUIScreen.gameObject;
                if (screenInShip.Value && go.activeSelf != show && !term.terminalInUse) go.SetActive(show);
                // 0.44: Einstellung im Menü ausgeschaltet -> Bildschirm wie Vanilla aus, wenn niemand tippt
                if (!screenInShip.Value && wasKeeping && go.activeSelf && !term.terminalInUse) go.SetActive(false);
                wasKeeping = screenInShip.Value;
                if (lightOn.Value && term.terminalLight != null && term.terminalLight.enabled != go.activeSelf) term.terminalLight.enabled = go.activeSelf;
                // 0.73.3: Vor dem ersten Benutzen stand auf dem angeschalteten Bildschirm nur das Geld (Vanilla
                // lädt den Text erst bei BeginUsingTerminal). Jetzt zeigt er schon vorher den LethalFlow-Startbildschirm und hält
                // ihn alle 2 s aktuell – nur solange niemand tippt und noch kein anderer Bildschirm (Shop, Monde ...) offen ist.
                if (homeScreen.Value && go.activeSelf && !term.terminalInUse && Time.time >= nextHome) { nextHome = Time.time + 2f; ShowIdleHome(term); }
            }
            private float nextHome;
        }
    }
}

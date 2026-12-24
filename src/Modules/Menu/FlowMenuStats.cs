// Modify Flow – Seite „Statistiken“ (M5). Im Hauptmenü: eigene Zahlen über alle Spielstände, eine Spalte.
// In der Lobby: Zahlen dieser Sitzung, eine Spalte je Spieler mit LethalFlow (man selbst zuerst).
// Die Zahlen laufen live mit; neu gebaut wird nur, wenn Spieler oder Todesursachen dazukommen.

using System;
using System.Collections.Generic;
using System.Linq;
using LethalFlow.Modules.Stats;
using TMPro;
using UnityEngine;

namespace LethalFlow.Modules.Menu
{
    internal sealed partial class FlowMenuUI
    {
        private const string StatsWords = "Statistiken Statistik Stats All-Time Rekorde Todesursachen causes of death";
        private bool StatsMatch() => Has(StatsWords, filter) || StatNames.Rows.Any(r => Has(r.label, filter));

        private static List<StatSet> StatPlayers() => StatBook.InLobby ? StatBook.Crew() : new List<StatSet> { StatBook.AllTime };

        private static List<string> StatCauses(List<StatSet> who) =>
            who.SelectMany(s => s.V).Where(kv => kv.Key.StartsWith(Stat.By, StringComparison.Ordinal))
               .GroupBy(kv => kv.Key).OrderByDescending(g => g.Sum(kv => kv.Value)).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).ToList();

        /// <summary>Was die Tabelle in Zeilen und Spalten ausmacht. Ändert sich das, wird die Seite neu gebaut.</summary>
        private static string StatShape(List<StatSet> who) =>
            string.Join("|", who.Select(s => s.Id + s.Name)) + "#" + string.Join("|", StatCauses(who).OrderBy(k => k, StringComparer.Ordinal));

        private void BuildStats()
        {
            bool lobby = StatBook.InLobby;
            var who = StatPlayers();
            LookHead(lobby ? L.T("DIESE LOBBY", "THIS LOBBY") : L.T("ALLE SPIELSTÄNDE", "ALL SAVES"), false);
            if (lobby) StatHeadRow(who);
            foreach (var (key, label) in StatNames.Rows) StatRow(label, key, who);
            SectionEnd(true);

            LookHead(L.T("TODESURSACHEN", "CAUSES OF DEATH"), false);
            var causes = StatCauses(who);
            if (causes.Count == 0) W.Para(LookBody(), L.T("Noch keine Tode.", "No deaths yet."), 20, Theme.C.Ink2, "NoDeaths");
            else
            {
                if (lobby) StatHeadRow(who);
                foreach (var key in causes) StatRow(StatNames.By(key.Substring(Stat.By.Length)), key, who);
            }
            SectionEnd(true);

            // verschwindet zusammen mit der Seite
            var watch = W.Rect("StatsWatch", rowsContent); W.Size(watch, minH: 0, prefH: 0);
            var shape = StatShape(who); var page = current;
            watch.gameObject.AddComponent<Every>().Do = () =>
            {
                if (inSkill || current != page || StatShape(StatPlayers()) == shape) return;
                ShowPage(page, keepScroll: true);
            };
        }

        /// <summary>Spaltenbreite: Zahlen brauchen Platz, die Beschriftung behält aber immer mindestens ein Drittel.</summary>
        private static float StatCol(int players) => Mathf.Clamp((ContentW - 36f) * 0.66f / players - 8f, 64f, 170f);

        private RectTransform StatLine(string name, Color bg, float height)
        {
            var P = Theme.C;
            var r = W.Rect(name, rowsContent);
            W.Img(r, bg, false);
            W.Size(r, minH: height, prefH: height);
            var h = W.HRow(r, 8, 20, 16, 0, 0); h.childForceExpandHeight = false;
            W.Edge(r, 2, P.Ink, 2f); W.Edge(r, 3, P.Ink, 2f); W.Edge(r, 1, P.RowLine, 1f);
            return r;
        }

        private TextMeshProUGUI StatCell(RectTransform row, string text, float w, Color col)
        {
            var t = W.Text(row, text, 20, col, TextAlignmentOptions.MidlineRight, "Cell");
            t.fontStyle = FontStyles.Bold; t.enableAutoSizing = true; t.fontSizeMin = 13; t.fontSizeMax = 20;
            W.Size(t, minW: w, prefW: w, minH: 30, prefH: 30);
            return t;
        }

        private void StatHeadRow(List<StatSet> who)
        {
            var P = Theme.C;
            var r = StatLine("StatHead", P.Paper2, 42);
            W.Size(W.Rect("Spacer", r), flexW: 1);
            for (int i = 0; i < who.Count; i++) StatCell(r, who[i].Name, StatCol(who.Count), i == 0 ? P.StampInk : P.Ink);
        }

        private void StatRow(string label, string key, List<StatSet> who)
        {
            var P = Theme.C;
            var r = StatLine("StatRow", P.Card, 42);
            var l = W.Text(r, label, 20, P.Ink, TextAlignmentOptions.MidlineLeft, "Label");
            l.enableAutoSizing = true; l.fontSizeMin = 14; l.fontSizeMax = 20;
            W.Size(l, minW: 200, prefW: 200, flexW: 1, minH: 30, prefH: 30);
            bool lobby = StatBook.InLobby;
            foreach (var s in who)
            {
                var id = s.Id;
                string Value() { var x = lobby ? StatBook.Of(id) : StatBook.AllTime; return StatNames.Format(key, x != null ? x[key] : 0f); }
                var t = StatCell(r, Value(), StatCol(who.Count), P.Ink);
                var live = t.gameObject.AddComponent<LiveText>(); live.Target = t; live.Source = Value;
            }
        }

        /// <summary>Ruft Do einmal pro Sekunde auf, solange das Element sichtbar ist.</summary>
        private sealed class Every : MonoBehaviour
        {
            internal Action Do;
            private float next;
            private void OnEnable() => next = Time.unscaledTime + 1f;
            private void Update()
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 1f;
                Do?.Invoke();
            }
        }
    }
}

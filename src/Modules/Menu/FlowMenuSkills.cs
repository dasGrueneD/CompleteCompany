// Modify Flow – Skill-Tree (eigener Code, 0.69 16.11.; 0.73 neu im Stil „Firmen-Formular“, Entwurf 08).
// Geöffnet über SKILL TREE > in der Kopfleiste (linke Liste ausgeblendet, Baum über die volle Breite).
// Oben Reiter Persönlich/Team + Punktekonten, Hinweiszeile (mit X wegklickbar), Sprung zu Abschnitten, Zoom.
// Der Baum als Formular: jede Gruppe des Editors = Abschnitt (Band) mit Buchstaben, Spalten/Zeilen aus den Editor-Positionen
// (wie buildLayout in p08.html). Knoten = Formular-Kästchen mit Ankreuzfeld pro Stufe, Zustand zusätzlich als Text
// (GEKAUFT / KAUFBAR / ZU TEUER / GESPERRT, gesperrt = gestrichelter Rahmen). Fäden rechtwinklig, gekauft = Stempelfarbe.
// Rechts „Antrag auf Freischaltung“ mit Kaufen (zweimal klicken = sicher). Kaufen geht über den Host (Skills.Buy).
// Ziehen = verschieben, Mausrad = Zoom (Mindest-Zoom so, dass Namen mind. 16 px groß bleiben).

using System;
using System.Collections.Generic;
using System.Linq;
using LethalFlow.Modules.Skills;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal sealed partial class FlowMenuUI
    {
        private const float NW = 248, NH = 122, COLP = 304, ROWP = 150, HEADH = 52, PADIN = 22, SECGAP = 40, LEFT = 40, TOP = 40;
        private const float MAXZ = 1.4f, DetailW = 476f;

        /// <summary>Kleinster Zoom: Namen (Größe 21) bleiben 16 echte Pixel groß.</summary>
        private static float MINZ => 16f / 21f * 100f / Theme.FontScale;

        private sealed class SkSec { public TreeGroup G; public List<TreeNode> Nodes = new List<TreeNode>(); public float Top, H; public char Letter; }
        private sealed class SkLayout { public List<SkSec> Secs = new List<SkSec>(); public Dictionary<string, Vector2> Pos = new Dictionary<string, Vector2>(); public float BandX, BandW, W, H; public List<TreeNode> Gutter = new List<TreeNode>(); }

        private RectTransform skView, skStage, skWorld, skDetail, skDetailBody, skBuyArea, skJumps;
        private TextMeshProUGUI skZoomText;
        private string skTree = "tP", skSel, skConfirm;
        private SkLayout skLay;
        private readonly Dictionary<string, (Vector2 pan, float zoom)> skCam = new Dictionary<string, (Vector2, float)>();
        private static bool skHintClosed;
        private bool skHooked;
        // 0.80: Punktekonten oben merken und bei jeder Änderung neu schreiben (vorher erst beim Reiterwechsel = „Anzeige hängt“)
        private TextMeshProUGUI skPtTeam, skPtPers, skPtQuota;
        private bool skBuiltActive, skBuiltState;
        private string skResetArm;
        private readonly HashSet<string> skPreds = new HashSet<string>(), skSuccs = new HashSet<string>();

        private static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
        private static string Clean(string s) => (s ?? "").Replace("→", "->").Replace("◆", "").Replace("⬢", "").Replace("✓", "").Replace("✗", "");

        private TreeDef SkTreeDef => SkillTreeData.Trees.FirstOrDefault(t => t.Id == skTree) ?? SkillTreeData.Trees[0];
        private static string Unit(TreeDef t) => t.Team ? "TP" : "PP";

        // ---------- Ein-/Ausblenden ----------
        private void ShowSkills()
        {
            if (!skHooked) { skHooked = true; Skills.Skills.Changed += () => { if (this != null && skView != null && skView.gameObject.activeInHierarchy) SkRedraw(); }; }
            inSkill = true; lastInSkill = true;
            UpdateHead();
            MarkSelected();
            if (skView == null) SkBuildFrame();
            skView.gameObject.SetActive(true);
            if (dialog != null) dialog.SetAsLastSibling();
            descText.text = "";
            SetPageStatus(L.T("Käufe im Skill-Tree gelten sofort, ohne „Übernehmen“.", "Skill tree purchases apply at once, without \"Apply\"."));
            Canvas.ForceUpdateCanvases();
            SkSetTree(skTree, keepCam: true);
        }

        private void HideSkills()
        {
            if (skView != null) skView.gameObject.SetActive(false);
        }

        // ---------- Rahmen ----------
        private void SkBuildFrame()
        {
            var P = Theme.C;
            skView = W.Stretch(W.Rect("SkillTree", right));
            W.Img(skView, P.Paper, false);

            // Kopf: Reiter + Punkte
            var top = W.TopBar(W.Rect("Top", skView), 0, 72);
            W.Img(top, P.Paper, false);
            W.Edge(top, 1, P.Ink, 3f);
            float x = 24;
            foreach (var t in SkillTreeData.Trees)
            {
                var tt = t; bool on = t.Id == skTree;
                string name = Clean(Skills.SkillEn.Word(t.Name)).ToUpperInvariant(), small = Compact ? (t.Team ? L.T("ganze Crew", "whole crew") : L.T("nur für dich", "only for you")) : t.Team ? L.T("Punkte TP · ganze Crew", "Points TP · whole crew") : L.T("Punkte PP · nur für dich", "Points PP · only for you");
                var tab = W.Rect("Tab_" + t.Id, top);
                var img = W.Img(tab, on ? P.Card : P.Paper2);
                float h = on ? 64 : 58;
                var nt = W.Text(tab, name, 22, P.Ink, TextAlignmentOptions.MidlineLeft, "Name"); nt.fontStyle = FontStyles.Bold;
                var st = W.Text(tab, small, 16, P.Ink2, TextAlignmentOptions.MidlineLeft, "Small");
                float nw = nt.GetPreferredValues(name).x, sw = st.GetPreferredValues(small).x;
                float w = 26 + 20 + 12 + nw + 12 + sw + 26;
                tab.anchorMin = tab.anchorMax = tab.pivot = new Vector2(0, 0);
                tab.anchoredPosition = new Vector2(x, on ? -3 : 0); tab.sizeDelta = new Vector2(w, on ? h + 3 : h);
                W.Edge(tab, 0, P.Ink, 3f); W.Edge(tab, 2, P.Ink, 3f); W.Edge(tab, 3, P.Ink, 3f);
                var cb = W.Check(tab, on, 20, P.Ink); W.Place(cb, 0, 0.5f, 26, on ? 2 : 0, 20, 20);
                W.Place(nt.rectTransform, 0, 0.5f, 58, on ? 2 : 0, nw + 4, 30);
                W.Place(st.rectTransform, 0, 0.5f, 58 + nw + 12, on ? 1 : -1, sw + 4, 24);
                var b = tab.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.transition = Selectable.Transition.None;
                var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
                b.onClick.AddListener(() => { if (skTree != tt.Id) SkSetTree(tt.Id, keepCam: true); });
                x += w + 8;
            }
            // Punktekonten rechts
            string me = Skills.Skills.LocalKey;
            float rx = -24;
            TextMeshProUGUI Pt(string label, string value, string unit, bool act, string name)
            {
                var r = W.Rect(name, top); W.Img(r, P.Card, false);
                var lt = W.Text(r, label, 16, P.Ink, TextAlignmentOptions.Center, "Label"); lt.fontStyle = FontStyles.Bold;
                var vt = W.Text(r, value, 28, act ? P.OnStamp : P.Ink, TextAlignmentOptions.Center, "Value"); vt.fontStyle = FontStyles.Bold;
                var ut = unit != null ? W.Text(r, unit, 16, P.Ink2, TextAlignmentOptions.Center, "Unit") : null;
                if (ut) ut.fontStyle = FontStyles.Bold;
                float lw = lt.GetPreferredValues(label).x + 24, vw = Mathf.Max(56, vt.GetPreferredValues(value).x + 16), uw = ut ? ut.GetPreferredValues(unit).x + 16 : 0;
                float w = lw + vw + uw;
                W.Place(r, 1, 0.5f, rx, 0, w, 50); rx -= w + 10;
                W.Place(lt.rectTransform, 0, 0.5f, 0, 0, lw, 44);
                var vb = W.Place(W.Rect("ValueBg", r), 0, 0.5f, lw, 0, vw, 50); W.Img(vb, act ? P.Stamp : P.White, false); W.Edge(vb, 2, P.Ink, 3f); vb.SetSiblingIndex(0);
                W.Place(vt.rectTransform, 0, 0.5f, lw, 0, vw, 44);
                if (ut) W.Place(ut.rectTransform, 0, 0.5f, lw + vw, 0, uw, 44);
                W.Frame(r, P.Ink, 3f);
                return vt;
            }
            skBuiltActive = Skills.Skills.Active; skBuiltState = Skills.Skills.HaveState;
            skPtTeam = skPtPers = skPtQuota = null;
            if (Skills.Skills.Active)
            {
                skPtQuota = Pt("QUOTE", Skills.Skills.QuotaNo.ToString(), null, false, "PtQuota");
                skPtTeam = Pt("TEAM", Skills.Skills.TP.ToString(), "TP", skTree == "tT", "PtTeam");
                skPtPers = Pt(L.T("PERSÖNLICH", "PERSONAL"), Skills.Skills.PP(me).ToString(), "PP", skTree != "tT", "PtPersonal");
                // 0.87 (Wunsch 22.11.: bei Mitspielern blieben die Konten nach dem Kauf stehen): zusätzlich alle 0,5 s selbst nachsehen
                void Live(TextMeshProUGUI t, Func<string> f) { var lt = t.gameObject.AddComponent<LiveText>(); lt.Source = f; lt.Target = t; }
                Live(skPtQuota, () => Skills.Skills.QuotaNo.ToString());
                Live(skPtTeam, () => Skills.Skills.TP.ToString());
                Live(skPtPers, () => Skills.Skills.PP(Skills.Skills.LocalKey).ToString());
                // 0.80: Zurücksetzen (Punkte neu verteilen) – links neben den Konten
                var rb = W.Btn(top, L.T("ZURÜCKSETZEN", "RESET"), 16, () => SkResetClick(), out var rbt, BtnStyle.Dark);
                rb.name = "ResetTree";
                float rbw = rbt.GetPreferredValues(rbt.text).x + 30;
                W.Place((RectTransform)rb.transform, 1, 0.5f, rx, 0, rbw, 44);
            }
            else
            {
                var kt = W.Text(top, Skills.Skills.HaveState || HostSync_IsHostless() ? L.T("KLASSIK-MODUS: alles frei (Host-Einstellung)", "CLASSIC MODE: everything unlocked (host setting)") : L.T("Nicht in einer Lobby: Punkte gibt es erst im Spiel.", "Not in a lobby: points only exist in the game."), 18, P.StampInk, TextAlignmentOptions.MidlineRight, "Classic");
                kt.fontStyle = FontStyles.Bold;
                W.Place(kt.rectTransform, 1, 0.5f, -24, 0, 640, 40);
            }

            // Detail rechts
            skDetail = W.Rect("Detail", skView);
            skDetail.anchorMin = new Vector2(1, 0); skDetail.anchorMax = new Vector2(1, 1); skDetail.pivot = new Vector2(1, 0.5f);
            skDetail.offsetMin = new Vector2(-DetailW, 0); skDetail.offsetMax = new Vector2(0, -72);
            W.Img(skDetail, P.Card, false);
            W.Edge(skDetail, 2, P.Ink, 3f);

            // Baum-Spalte
            var col = W.Rect("TreeCol", skView);
            col.anchorMin = Vector2.zero; col.anchorMax = Vector2.one; col.offsetMin = Vector2.zero; col.offsetMax = new Vector2(-DetailW, -72);
            float y = 0;
            if (!skHintClosed)
            {
                var ex = W.TopBar(W.Rect("Explain", col), y, 46);
                W.Img(ex, P.Card, false); W.Edge(ex, 1, P.Ink, 2f);
                var badge = W.Place(W.Rect("Badge", ex), 0, 0.5f, 20, 0, 92, 26); W.Img(badge, P.Ink, false);
                var bt = W.Text(badge, L.T("HINWEIS", "NOTE"), 16, P.Paper, TextAlignmentOptions.Center, "BadgeText"); bt.fontStyle = FontStyles.Bold; W.Stretch(bt.rectTransform);
                var et = W.Text(ex, L.T($"Quote an der Firma erreicht: +{SkillTreeData.PPQuote} Persönlich für jeden, +{SkillTreeData.TPQuote} Team.", $"Quota met at the company = +{SkillTreeData.PPQuote} Personal for everyone and +{SkillTreeData.TPQuote} Team."), 20, P.Ink, TextAlignmentOptions.MidlineLeft, "ExplainText");
                var er = et.rectTransform; er.anchorMin = Vector2.zero; er.anchorMax = Vector2.one; er.offsetMin = new Vector2(126, 0); er.offsetMax = new Vector2(-60, 0);
                var xb = W.Btn(ex, "X", 18, () => { skHintClosed = true; RebuildTree(); }, out _, BtnStyle.Ghost);
                xb.name = "ExplainX";
                W.Place((RectTransform)xb.transform, 1, 0.5f, -14, 0, 34, 34);
                y += 46;
            }
            var ctl = W.TopBar(W.Rect("Ctl", col), y, 54);
            W.Img(ctl, P.Paper2, false); W.Edge(ctl, 1, P.Ink, 2f);
            var ch = W.HRow(ctl, 8, 20, 14, 0, 0); ch.childForceExpandHeight = false;
            if (!Compact)
            {
                var cl = W.Text(ctl, L.T("ABSCHNITT:", "SECTION:"), 16, P.Ink, TextAlignmentOptions.MidlineLeft, "CtlLabel"); cl.fontStyle = FontStyles.Bold;
                W.Size(cl, minW: cl.GetPreferredValues(L.T("ABSCHNITT:", "SECTION:")).x + 4, prefW: cl.GetPreferredValues(L.T("ABSCHNITT:", "SECTION:")).x + 4, minH: 38, prefH: 38);
            }
            var jumps = W.Rect("Jumps", ctl); W.Size(jumps, minH: 38, prefH: 38, minW: 0, prefW: 0, flexW: 1);   // schrumpft zuerst, damit die Knöpfe rechts nie über den Rand rutschen
            var jh = W.HRow(jumps, 8); jh.childForceExpandHeight = true;
            jumps.gameObject.AddComponent<RectMask2D>();
            skJumps = jumps;
            var zm = W.Btn(ctl, "-", 22, () => SkZoomCenter(1f / 1.15f), out _, BtnStyle.Normal); zm.name = "ZoomOut"; W.Size(zm, minW: 38, prefW: 38, minH: 38, prefH: 38);
            skZoomText = W.Text(ctl, "", 16, P.Ink, TextAlignmentOptions.Center, "Zoom"); skZoomText.fontStyle = FontStyles.Bold; W.Size(skZoomText, minW: VW < 1500f ? 54 : 64, prefW: VW < 1500f ? 54 : 64, minH: 38, prefH: 38);
            var zp = W.Btn(ctl, "+", 22, () => SkZoomCenter(1.15f), out _, BtnStyle.Normal); zp.name = "ZoomIn"; W.Size(zp, minW: 38, prefW: 38, minH: 38, prefH: 38);
            var rs = W.Btn(ctl, Compact ? L.T("Startansicht", "Reset view") : L.T("Ansicht zurücksetzen", "Reset view"), 16, () => { SkResetView(); }, out var rst, BtnStyle.Dark); rs.name = "ResetView";
            W.Size(rs, minW: rst.GetPreferredValues(rst.text).x + 30, prefW: rst.GetPreferredValues(rst.text).x + 30, minH: 38, prefH: 38);
            y += 54;

            // Legende unten
            var lg = W.Rect("Legend", col);
            lg.anchorMin = Vector2.zero; lg.anchorMax = new Vector2(1, 0); lg.pivot = new Vector2(0.5f, 0); lg.offsetMin = Vector2.zero; lg.offsetMax = new Vector2(0, 44);
            W.Img(lg, P.Paper2, false); W.Edge(lg, 0, P.Ink, 2f);
            var lh = W.HRow(lg, 20, 20, 20, 0, 0); lh.childForceExpandHeight = false;
            void Sw(string text, int kind)
            {
                var g = W.Rect("Lg", lg); var gh = W.HRow(g, 7); gh.childForceExpandHeight = false;
                var s = W.Rect("Sw", g); W.Size(s, minW: 26, prefW: 26, minH: 18, prefH: 18);
                if (kind == 1) { W.Img(s, P.Ink, false); }
                else if (kind == 2) { var sh = W.Place(W.Rect("Sh", s), 0, 1, 3, -3, 26, 18); W.Img(sh, P.Stamp, false); var f = W.Stretch(W.Rect("F", s)); W.Img(f, P.Card, false); W.Frame(f, P.Ink, 3f); }
                else if (kind == 3) { W.Img(s, P.Card, false); var lgx = W.Stretch(W.Rect("D", s)).gameObject.AddComponent<LineGfx>(); lgx.raycastTarget = false; lgx.rectTransform.pivot = new Vector2(0, 1); lgx.DashRect(26, 18, P.Ink, 2f, 4, 3); }
                else { W.Img(s, P.Card, false); W.Frame(s, P.Ink, 2f); }
                var t = W.Text(g, text, 16, P.Ink, TextAlignmentOptions.MidlineLeft, "LgText");
                W.Size(t, minW: t.GetPreferredValues(text).x + 2, prefW: t.GetPreferredValues(text).x + 2, minH: 24, prefH: 24);
            }
            Sw(L.T("Gekauft (voll)", "Bought (full)"), 1); Sw(L.T("Kaufbar", "Buyable"), 2); Sw(L.T("Zu teuer", "Too expensive"), 0); Sw(L.T("Gesperrt", "Locked"), 3);
            var lst = W.Text(lg, L.T("XX = Stufen", "XX = levels"), 16, P.Ink, TextAlignmentOptions.MidlineLeft, "LgSteps"); W.Size(lst, minW: 110, prefW: 110, minH: 24, prefH: 24);
            var hint = W.Text(lg, VW - DetailW < 1040f ? "" : L.T("Ziehen = verschieben  ·  Mausrad = Zoom", "Drag = move  ·  Mouse wheel = zoom"), 16, P.Ink2, TextAlignmentOptions.MidlineRight, "LgHint");
            W.Size(hint, minW: 0, flexW: 1, minH: 24, prefH: 24);

            // Fläche (Rasterpapier)
            skStage = W.Rect("Stage", col);
            skStage.anchorMin = Vector2.zero; skStage.anchorMax = Vector2.one; skStage.pivot = new Vector2(0, 1);
            skStage.offsetMin = new Vector2(0, 44); skStage.offsetMax = new Vector2(0, -y);
            W.Img(skStage, P.Paper);
            skStage.gameObject.AddComponent<RectMask2D>();
            var gridR = W.Stretch(W.Rect("GridBg", skStage)).gameObject.AddComponent<RawImage>();
            gridR.texture = W.GridTex(24); gridR.color = P.Grid; gridR.raycastTarget = false;
            gridR.gameObject.AddComponent<TileUV>().Tile = 24;
            var pz = skStage.gameObject.AddComponent<SkillStage>();
            pz.Owner = this;
            skWorld = W.Rect("World", skStage);
            skWorld.anchorMin = skWorld.anchorMax = skWorld.pivot = new Vector2(0, 1);
        }

        private void RebuildTree()
        {
            if (skView != null) { skView.name = "Old"; skView.gameObject.SetActive(false); Destroy(skView.gameObject); skView = null; }
            if (inSkill) ShowSkills();
        }

        private void SkSetTree(string id, bool keepCam)
        {
            if (skTree != id) { skTree = id; skSel = null; skConfirm = null; skResetArm = null; RebuildTree(); return; }   // Reiter + Punkte neu
            skLay = SkBuildLayout(SkTreeDef);
            // Sprung-Knöpfe
            foreach (Transform c in skJumps) Destroy(c.gameObject);
            var P = Theme.C;
            foreach (var s in skLay.Secs)
            {
                var sec = s;
                string label = s.Letter + " · " + Clean(Skills.SkillEn.Word(s.G.Name));
                if (VW < 1500f) label = label.Split(new[] { " & " }, StringSplitOptions.None)[0];   // sehr große Schrift: nur das erste Wort
                var b = W.Btn(skJumps, label, 17, () => SkJumpTo(sec), out var bt, BtnStyle.Normal);
                b.name = "Jump_" + s.Letter;
                bt.fontStyle = FontStyles.Normal; bt.alignment = TextAlignmentOptions.MidlineLeft; bt.margin = new Vector4(28, 0, 6, 0);
                var sq = W.Place(W.Rect("Sq", b.transform), 0, 0.5f, 10, 0, 14, 14); W.Img(sq, Hex(s.G.Color), false); W.Frame(sq, P.Ink, 2f);
                W.Size(b, minW: bt.GetPreferredValues(label).x + 44, prefW: bt.GetPreferredValues(label).x + 44);
            }
            Canvas.ForceUpdateCanvases();
            if (!keepCam || !skCam.ContainsKey(skTree)) SkResetView(); else SkApplyCam();
            SkRedraw();
        }

        // ---------- Layout (wie buildLayout in p08.html) ----------
        private static SkLayout SkBuildLayout(TreeDef t)
        {
            var L = new SkLayout();
            var groups = t.Groups.OrderBy(g => g.Y).ToList();
            if (groups.Count == 0) groups.Add(new TreeGroup(t.Name, "#888888", -1e6f, -1e6f, 2e6f, 2e6f));
            float minGX = groups.Min(g => g.X);
            var xs = t.Nodes.Select(n => n.X).Distinct().OrderBy(v => v).ToList();
            int Col(float x) => xs.IndexOf(x);
            var secs = groups.Select(g => new SkSec { G = g }).ToList();
            foreach (var n in t.Nodes)
            {
                if (n.X < minGX) { L.Gutter.Add(n); continue; }
                var s = secs.FirstOrDefault(q => n.Y >= q.G.Y && n.Y < q.G.Y + q.G.H)
                        ?? secs.OrderBy(q => Mathf.Abs(q.G.Y + q.G.H / 2 - n.Y)).First();
                s.Nodes.Add(n);
            }
            float y = TOP; int firstCol = L.Gutter.Count > 0 ? 1 : 0;
            L.BandX = LEFT + firstCol * COLP - 24;
            L.BandW = (xs.Count - firstCol) * COLP - COLP + NW + 48;
            int si = 0;
            foreach (var s in secs)
            {
                var ys = s.Nodes.Select(n => n.Y).Distinct().OrderBy(v => v).ToList();
                var rows = new List<(float y0, HashSet<int> cols, List<TreeNode> ns)>();
                foreach (var yv in ys)
                {
                    var ns = s.Nodes.Where(n => n.Y == yv).ToList();
                    if (rows.Count > 0)
                    {
                        var cur = rows[rows.Count - 1];
                        if (yv - cur.y0 <= 70 && !ns.Any(n => cur.cols.Contains(Col(n.X))))
                        {
                            foreach (var n in ns) { cur.cols.Add(Col(n.X)); cur.ns.Add(n); }
                            continue;
                        }
                    }
                    rows.Add((yv, new HashSet<int>(ns.Select(n => Col(n.X))), new List<TreeNode>(ns)));
                }
                s.Top = y; s.Letter = (char)('A' + Mathf.Min(si++, 25));
                for (int ri = 0; ri < rows.Count; ri++)
                    foreach (var n in rows[ri].ns) L.Pos[n.Skill] = new Vector2(LEFT + Col(n.X) * COLP, y + HEADH + PADIN + ri * ROWP);
                s.H = HEADH + PADIN + Mathf.Max(1, rows.Count) * ROWP - ROWP + NH + PADIN;
                y += s.H + SECGAP;
            }
            float totalH = y - SECGAP;
            for (int i = 0; i < L.Gutter.Count; i++)
                L.Pos[L.Gutter[i].Skill] = new Vector2(LEFT + Col(L.Gutter[i].X) * COLP, TOP + HEADH + PADIN + i * ROWP);   // Startfeld oben neben Abschnitt A (Gerätetest 0.73.0: Mitte lag außerhalb)
            L.Secs = secs;
            L.W = LEFT + xs.Count * COLP - COLP + NW + LEFT; L.H = totalH + TOP;
            return L;
        }

        // ---------- Zeichnen ----------
        private static int Lv(string id) { var d = SkillTreeData.Get(id); return d == null ? 0 : Skills.Skills.ShownLevel(d, Skills.Skills.LocalKey); }

        private void SkRedraw()
        {
            if (skView == null || skLay == null) return;
            // 0.80: Modus/Host-Stand kam erst nach dem Öffnen -> Kopf neu bauen; sonst nur Zahlen neu schreiben
            if (skBuiltActive != Skills.Skills.Active || (!skBuiltState && Skills.Skills.HaveState && !Skills.Skills.Active)) { RebuildTree(); return; }
            SkPoints();
            var P = Theme.C;
            var t = SkTreeDef; string me = Skills.Skills.LocalKey;
            foreach (Transform c in skWorld) Destroy(c.gameObject);
            skWorld.sizeDelta = new Vector2(skLay.W, skLay.H);

            // Abschnitte
            foreach (var s in skLay.Secs)
            {
                int own = s.Nodes.Count(n => Lv(n.Skill) > 0);
                var b = WPos(W.Rect("Band", skWorld), skLay.BandX, s.Top, skLay.BandW, s.H);
                W.Img(b, P.Paper, false); W.Frame(b, P.Ink, 3f);
                var bh = W.TopBar(W.Rect("Head", b), 3, HEADH - 3, 3, 3);
                W.Img(bh, P.Paper2, false); W.Edge(bh, 1, P.Ink, 2f);
                var stripe = W.Rect("Stripe", bh); stripe.anchorMin = Vector2.zero; stripe.anchorMax = new Vector2(0, 1); stripe.offsetMin = Vector2.zero; stripe.offsetMax = new Vector2(18, 0);
                W.Img(stripe, Hex(s.G.Color), false); W.Edge(stripe, 3, P.Ink, 2f);
                var lt = W.Rect("Letter", bh); W.Img(lt, P.Ink, false);
                var ltt = W.Text(lt, L.T("ABSCHNITT ", "SECTION ") + s.Letter, 16, P.Paper, TextAlignmentOptions.Center, "LetterText"); ltt.fontStyle = FontStyles.Bold;
                float lw = ltt.GetPreferredValues(ltt.text).x + 18;
                W.Place(lt, 0, 0.5f, 32, 0, lw, 26); W.Stretch(ltt.rectTransform);
                var nm = W.Text(bh, Clean(Skills.SkillEn.Word(s.G.Name)).ToUpperInvariant(), 24, P.Ink, TextAlignmentOptions.MidlineLeft, "Name"); nm.fontStyle = FontStyles.Bold;
                W.Place(nm.rectTransform, 0, 0.5f, 32 + lw + 14, 0, 700, 34);
                var cnt = W.Text(bh, L.T($"{s.Nodes.Count} Felder · {own} angekreuzt", $"{s.Nodes.Count} fields · {own} ticked"), 18, P.Ink2, TextAlignmentOptions.MidlineRight, "Count");
                W.Place(cnt.rectTransform, 1, 0.5f, -16, 0, 360, 30);
            }

            // Fäden
            var lr = W.Rect("Links", skWorld);
            lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0, 1); lr.anchoredPosition = Vector2.zero; lr.sizeDelta = new Vector2(skLay.W, skLay.H);
            var lines = lr.gameObject.AddComponent<LineGfx>(); lines.raycastTarget = false;
            // 0.80: angeklicktes Feld – seine Fäden obenauf und dick (Voraussetzung = Tinte, schaltet frei = Stempel), Rest blass
            LineGfx hlLines = null;
            if (skSel != null)
            {
                var hr = W.Rect("LinksSel", skWorld);
                hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(0, 1); hr.anchoredPosition = Vector2.zero; hr.sizeDelta = new Vector2(skLay.W, skLay.H);
                hlLines = hr.gameObject.AddComponent<LineGfx>(); hlLines.raycastTarget = false;
            }
            var sw = new Dictionary<float, int>();
            foreach (var (a, b) in t.Links)
            {
                if (!skLay.Pos.TryGetValue(a, out var pa) || !skLay.Pos.TryGetValue(b, out var pb)) continue;
                bool own = Lv(a) > 0 && Lv(b) > 0, open = Lv(a) > 0 && !own;
                var pts = new List<Vector2>();
                float ay = pa.y + NH / 2, by = pb.y + NH / 2;
                if (pb.x > pa.x)
                {
                    float ax = pa.x + NW, bx = pb.x;
                    sw[bx] = (sw.TryGetValue(bx, out var k) ? k : 0) + 1;
                    float mx = bx - 26 + ((sw[bx] % 3) - 1) * 7;
                    // Startfeld links neben den Abschnitten: Stamm mittig in der Lücke, nicht auf dem dicken Rahmen (18.11.)
                    if (skLay.Gutter.Any(g => g.Skill == a) && bx > skLay.BandX) mx = (ax + skLay.BandX) / 2f;
                    if (Mathf.Abs(by - ay) < 0.5f) { pts.Add(new Vector2(ax, ay)); pts.Add(new Vector2(bx, by)); }
                    else { pts.Add(new Vector2(ax, ay)); pts.Add(new Vector2(mx, ay)); pts.Add(new Vector2(mx, by)); pts.Add(new Vector2(bx, by)); }
                }
                else if (Mathf.Abs(pb.x - pa.x) < 0.5f)
                {
                    bool up = pb.y < pa.y;
                    pts.Add(new Vector2(pa.x + NW / 2, up ? pa.y : pa.y + NH)); pts.Add(new Vector2(pa.x + NW / 2, up ? pb.y + NH : pb.y));
                }
                else
                {
                    float ax = pa.x, bx = pb.x + NW, mx = ax - 26;
                    pts.Add(new Vector2(ax, ay)); pts.Add(new Vector2(mx, ay)); pts.Add(new Vector2(mx, by)); pts.Add(new Vector2(bx, by));
                }
                Color c = own ? P.Stamp : open ? P.Ink2 : P.LinkDim;
                float w = own ? 4.5f : open ? 3f : 2.5f;
                bool rel = skSel != null && (a == skSel || b == skSel);
                var lg = lines;
                if (rel) { lg = hlLines; c = b == skSel ? P.Ink : P.StampInk; w = 6f; }
                else if (skSel != null) { c = new Color(c.r, c.g, c.b, c.a * 0.35f); w = Mathf.Min(w, 2.5f); }
                bool solid = own || open || rel;
                for (int i = 1; i < pts.Count; i++)
                    lg.Add(new Vector2(pts[i - 1].x, -pts[i - 1].y), new Vector2(pts[i].x, -pts[i].y), c, w, solid ? 0 : 7, solid ? 0 : 6);
                if (solid)
                {
                    float? ex = pb.x > pa.x ? pb.x : (Mathf.Abs(pb.x - pa.x) < 0.5f ? (float?)null : pb.x + NW);
                    float ah = rel ? 14 : 9, aw = rel ? 9 : 6;
                    if (ex != null)
                    {
                        float dir = pb.x > pa.x ? 1f : -1f;
                        lg.Add(new Vector2(ex.Value - dir * ah, -(by - aw)), new Vector2(ex.Value, -by), c, w);
                        lg.Add(new Vector2(ex.Value, -by), new Vector2(ex.Value - dir * ah, -(by + aw)), c, w);
                    }
                    else if (rel)
                    {
                        bool up = pb.y < pa.y; float ax2 = pa.x + NW / 2, ey = up ? pb.y + NH : pb.y, d2 = up ? -1f : 1f;
                        lg.Add(new Vector2(ax2 - aw, -(ey - d2 * ah)), new Vector2(ax2, -ey), c, w);
                        lg.Add(new Vector2(ax2, -ey), new Vector2(ax2 + aw, -(ey - d2 * ah)), c, w);
                    }
                }
            }
            if (hlLines != null) hlLines.transform.SetAsLastSibling();

            // Knoten (0.80: Vorgänger/Nachfolger des angeklickten Felds merken)
            skPreds.Clear(); skSuccs.Clear();
            if (skSel != null)
                foreach (var (a, b) in t.Links) { if (b == skSel) skPreds.Add(a); if (a == skSel) skSuccs.Add(b); }
            foreach (var n in t.Nodes)
                try { SkNode(t, n, me); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Skill-Tree] Knoten " + n.Skill + ": " + e.Message); }

            SkApplyCam();
            SkDrawDetail();
        }

        private static RectTransform WPos(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            return r;
        }

        private void SkNode(TreeDef t, TreeNode n, string me)
        {
            var P = Theme.C;
            var d = SkillTreeData.Get(n.Skill);
            if (d == null || !skLay.Pos.TryGetValue(n.Skill, out var pos)) return;
            var st = Skills.Skills.StateOf(t, n, me);
            int lv = Skills.Skills.ShownLevel(d, me), max = d.Max;
            bool hid = Skills.Skills.Hidden(t, n, me), sel = skSel == n.Skill;
            bool owned = st == Skills.Skills.State.Owned, buy = st == Skills.Skills.State.Buyable, lockd = st == Skills.Skills.State.Locked, exp = st == Skills.Skills.State.Expensive;
            bool part = lv > 0 && !owned && !lockd;
            bool hit = filter.Length > 0 && !hid && (Has(d.Name, filter) || Has(Skills.SkillEn.Name(d), filter) || Has(d.Id, filter));

            if (sel) { var o = WPos(W.Rect("Sel_" + n.Skill, skWorld), pos.x - 8, pos.y - 8, NW + 16, NH + 16); W.Frame(o, P.Ink, 4f); }
            // 0.80: Verbindungen des angeklickten Felds – Rahmen + Schild darüber
            bool isPred = skPreds.Contains(n.Skill), isSucc = skSuccs.Contains(n.Skill);
            if (!sel && (isPred || isSucc))
            {
                Color hc = isPred ? P.Ink : P.StampInk;
                var o = WPos(W.Rect("Rel_" + n.Skill, skWorld), pos.x - 7, pos.y - 7, NW + 14, NH + 14); W.Frame(o, hc, 4f);
                string lab = isPred ? L.T("VORAUSSETZUNG", "PREREQUISITE") : L.T("SCHALTET FREI", "UNLOCKS");
                var tgR = W.Rect("RelTag_" + n.Skill, skWorld);
                var tgT = W.Text(tgR, lab, 15, isPred ? P.Paper : P.OnStamp, TextAlignmentOptions.Center, "RelTagText"); tgT.fontStyle = FontStyles.Bold; tgT.raycastTarget = false;
                float tgw = tgT.GetPreferredValues(lab).x + 14;
                WPos(tgR, pos.x - 7, pos.y - 7 - 24, tgw, 24); W.Img(tgR, isPred ? P.Ink : P.Stamp, false); W.Stretch(tgT.rectTransform);
            }
            if (buy) { var sh = WPos(W.Rect("Shadow_" + n.Skill, skWorld), pos.x + 6, pos.y + 6, NW, NH); W.Img(sh, P.Stamp, false); }

            var r = WPos(W.Rect("Node_" + n.Skill, skWorld), pos.x, pos.y, NW, NH);
            var bg = W.Img(r, hit ? P.Hit : lockd ? P.LockBg : P.Card);
            if (lockd)
            {
                var dl = W.Stretch(W.Rect("Dash", r)).gameObject.AddComponent<LineGfx>(); dl.raycastTarget = false;
                dl.rectTransform.pivot = new Vector2(0, 1); dl.DashRect(NW, NH, P.Ink, 2f, 8, 5);
            }
            else W.Frame(r, P.Ink, owned || part || buy ? 3f : 2f);
            var btn = r.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg; btn.transition = Selectable.Transition.None;
            var nav = btn.navigation; nav.mode = Navigation.Mode.None; btn.navigation = nav;
            string id = n.Skill;
            btn.onClick.AddListener(() => { skSel = skSel == id ? null : id; skConfirm = null; skResetArm = null; SkRedraw(); });   // 0.80: nochmal klicken = abwählen

            Color tx = lockd ? P.Muted : P.Ink, tx2 = lockd ? P.Muted : P.Ink2;
            // Zeile 1: Nummer + Ankreuzfelder
            string idText = hid ? (n.Skill.Split('-')[0] + "-?") : n.Skill;
            var it = W.Text(r, idText, 16, tx2, TextAlignmentOptions.MidlineLeft, "Id"); it.fontStyle = FontStyles.Bold;
            WPos(it.rectTransform, 12, 7, 110, 22);
            for (int i = 0; i < max; i++)
            {
                bool on = i < lv;
                var c = W.Rect("Box", r);
                WPos(c, NW - 10 - (max - i) * 24 + 4, 8, 20, 20);
                W.Img(c, on ? P.Stamp : (lockd ? new Color(0, 0, 0, 0) : P.White), false);
                W.Frame(c, lockd ? P.Muted : P.Ink, 2f);
                if (on) { var xt = W.Text(c, "X", 14, P.OnStamp, TextAlignmentOptions.Center, "X"); xt.fontStyle = FontStyles.Bold; W.Stretch(xt.rectTransform); }
            }
            // Name
            var name = W.Text(r, hid ? "???" : Clean(Skills.SkillEn.Name(d)), 21, tx, TextAlignmentOptions.MidlineLeft, "Name");
            name.fontStyle = FontStyles.Bold; name.enableWordWrapping = true; name.overflowMode = TextOverflowModes.Ellipsis; name.lineSpacing = -8;
            WPos(name.rectTransform, 12, 32, NW - 22, 52);
            // lange Wörter („Hochleistungszellen“) etwas kleiner statt mitten im Wort umbrechen
            float ww = name.text.Split(' ', '-').Max(x => name.GetPreferredValues(x + "-").x);
            if (ww > NW - 22) name.fontSize = Mathf.Max(16f, 21f * (NW - 22) / ww);
            // Zeile 3: Zustand + Kosten
            string tag = owned ? L.T("GEKAUFT", "BOUGHT") : buy ? L.T("KAUFBAR", "BUYABLE") : exp ? L.T("ZU TEUER", "TOO EXPENSIVE") : L.T("GESPERRT", "LOCKED");
            var tg = W.Rect("Tag", r);
            var tt = W.Text(tg, tag, 16, owned ? P.Paper : buy ? P.OnStamp : lockd ? P.Muted : P.Ink, TextAlignmentOptions.Center, "TagText"); tt.fontStyle = FontStyles.Bold;
            float tw = tt.GetPreferredValues(tag).x + 14;
            tg.anchorMin = tg.anchorMax = tg.pivot = new Vector2(0, 0); tg.anchoredPosition = new Vector2(12, 8); tg.sizeDelta = new Vector2(tw, 26);
            W.Stretch(tt.rectTransform);
            if (owned) W.Img(tg, P.Ink, false);
            else if (buy) { W.Img(tg, P.Stamp, false); W.Frame(tg, P.Ink, 2f); }
            else
            {
                var tl = W.Stretch(W.Rect("TagDash", tg)).gameObject.AddComponent<LineGfx>(); tl.raycastTarget = false;
                tl.rectTransform.pivot = new Vector2(0, 1); tl.DashRect(tw, 26, lockd ? P.Muted : P.Ink, 2f, lockd ? 5 : 2, lockd ? 3 : 2);
            }
            int cost = lv < d.Costs.Length ? d.Costs[lv] : 0;
            string ct = hid ? "" : owned || lockd ? $"{lv}/{max}" : $"{lv}/{max} · {cost} {Unit(t)}";
            var cst = W.Text(r, ct, 16, exp ? P.Red : tx2, TextAlignmentOptions.MidlineRight, "Cost"); cst.fontStyle = FontStyles.Bold;
            cst.rectTransform.anchorMin = cst.rectTransform.anchorMax = cst.rectTransform.pivot = new Vector2(1, 0);
            cst.rectTransform.anchoredPosition = new Vector2(-10, 8); cst.rectTransform.sizeDelta = new Vector2(NW - tw - 30, 26);
            // START-Stempel
            if (n.Start)
            {
                var sp = W.Rect("Start", r);
                var spt = W.Text(sp, "START", 16, P.StampInk, TextAlignmentOptions.Center, "StartText"); spt.fontStyle = FontStyles.Bold;
                float sw = spt.GetPreferredValues("START").x + 14;
                sp.anchorMin = sp.anchorMax = sp.pivot = new Vector2(1, 1); sp.anchoredPosition = new Vector2(-70, 16); sp.sizeDelta = new Vector2(sw, 26);
                W.Img(sp, P.Card, false); W.Frame(sp, P.StampInk, 3f); W.Stretch(spt.rectTransform);
                sp.localRotation = Quaternion.Euler(0, 0, -6f);
            }
            // 0.80: nicht verbundene Felder blasser, solange ein Feld angeklickt ist
            if (skSel != null && !sel && !isPred && !isSucc)
            {
                var dim = W.Stretch(W.Rect("Dim", r)); W.Img(dim, new Color(P.Paper.r, P.Paper.g, P.Paper.b, 0.55f), false);
            }
        }

        // ---------- Antrag (rechts) ----------
        private RectTransform Field(Transform parent, string label)
        {
            var P = Theme.C;
            var f = W.Rect("Field", parent);
            W.Img(f, P.White, false); W.Frame(f, P.Ink, 2f);
            W.VCol(f, 4, 12, 12, 32, 10);
            var lb = W.Rect("FieldLabel", f); var le = lb.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
            var lt = W.Text(lb, label, 16, P.Ink, TextAlignmentOptions.Center, "LabelText"); lt.fontStyle = FontStyles.Bold;
            float w = lt.GetPreferredValues(label).x + 14;
            lb.anchorMin = lb.anchorMax = lb.pivot = new Vector2(0, 1); lb.anchoredPosition = Vector2.zero; lb.sizeDelta = new Vector2(w, 26);
            W.Img(lb, P.Paper2, false); W.Frame(lb, P.Ink, 2f); W.Stretch(lt.rectTransform);
            return f;
        }

        private TextMeshProUGUI DPara(Transform parent, string s, float size, Color c, bool bold = false)
        {
            var t = W.Para(parent, s, size, c, "DetailText");
            if (bold) t.fontStyle = FontStyles.Bold;
            t.richText = true;
            return t;
        }

        private void CheckLine(Transform parent, bool on, string text, string right, bool bold, Color col)
        {
            var P = Theme.C;
            var r = W.Rect("Line", parent); var h = W.HRow(r, 10); h.childForceExpandHeight = false;
            W.Size(r, minH: 28, prefH: 28);
            var c = W.Check(r, on, 22, P.Ink); W.Size(c, minW: 22, prefW: 22, minH: 22, prefH: 22);
            var t = W.Text(r, text, 20, col, TextAlignmentOptions.MidlineLeft, "LineText"); t.richText = true;
            if (bold) t.fontStyle = FontStyles.Bold;
            W.Size(t, minH: 28, prefH: 28, flexW: 1);
            if (right != null) { var rt = W.Text(r, right, 18, P.Ink, TextAlignmentOptions.MidlineRight, "LineRight"); rt.fontStyle = FontStyles.Bold; W.Size(rt, minW: 90, prefW: 90, minH: 28, prefH: 28); }
        }

        private void SkDrawDetail()
        {
            var P = Theme.C;
            foreach (Transform c in skDetail) if (c.name != "Edge") Destroy(c.gameObject);
            var t = SkTreeDef; string me = Skills.Skills.LocalKey;
            var n = skSel != null ? t.Node(skSel) : null;
            var d = n != null ? SkillTreeData.Get(n.Skill) : null;
            bool hid = n != null && Skills.Skills.Hidden(t, n, me);

            var dh = W.TopBar(W.Rect("DetailHead", skDetail), 0, 44, 3, 0);
            W.Img(dh, P.Ink, false);
            var h1 = W.Text(dh, L.T("ANTRAG AUF FREISCHALTUNG", "APPLICATION FOR UNLOCK"), 16, P.Paper, TextAlignmentOptions.MidlineLeft, "HeadText"); h1.fontStyle = FontStyles.Bold;
            W.Stretch(h1.rectTransform, 20, 0, 120, 0);
            var h2 = W.Text(dh, d == null ? "" : L.T("Nr. ", "No. ") + (hid ? n.Skill.Split('-')[0] + "-?" : d.Id), 16, P.Paper, TextAlignmentOptions.MidlineRight, "No"); h2.fontStyle = FontStyles.Bold;
            W.Stretch(h2.rectTransform, 240, 0, 20, 0);

            float buyH = d == null ? 0 : 150;
            var area = W.Rect("DetailBody", skDetail);
            area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one; area.offsetMin = new Vector2(3, buyH); area.offsetMax = new Vector2(0, -44);
            skDetailBody = W.Scroll(area, 14, out _, 22, 12, 18, 18);
            var body = skDetailBody;

            if (d == null)
            {
                DPara(body, Clean(Skills.SkillEn.Word(t.Name)).ToUpperInvariant(), 26, P.Ink, true);
                DPara(body, t.Team ? L.T("Gilt für die ganze Crew. Bezahlt wird mit <b>TP</b>. Was einer kauft, gilt für alle.", "Applies to the whole crew. Paid with <b>TP</b>. What one buys applies to all.") : L.T("Jeder Spieler schaltet das für sich frei. Bezahlt wird mit <b>PP</b>.", "Each player unlocks this for themselves. Paid with <b>PP</b>."), 20, P.Ink);
                DPara(body, L.T("Klicke ein Feld im Formular an, um den Antrag zu sehen.", "Click a field in the form to see the application."), 20, P.Ink);
                DPara(body, L.T("<b>So liest du ein Feld:</b>\nXX_ = Stufe 2 von 3 angekreuzt\nVolle Linie = kaufbar · gestrichelt = gesperrt\nStempelfarbe = Weg zu gekauften Feldern", "<b>How to read a field:</b>\nXX_ = level 2 of 3 ticked\nSolid line = buyable · dashed = locked\nStamp colour = path to bought fields"), 20, P.Ink);
                if (!string.IsNullOrEmpty(Skills.Skills.LastNote)) DPara(body, Skills.Skills.LastNote, 18, P.StampInk, true);
                return;
            }

            var st = Skills.Skills.StateOf(t, n, me);
            int lv = Skills.Skills.ShownLevel(d, me), max = d.Max;
            string u = Unit(t);
            int konto = t.Team ? Skills.Skills.TP : Skills.Skills.PP(me);

            // Bezeichnung + Stempel
            var f1 = Field(body, L.T("BEZEICHNUNG", "NAME"));
            f1.GetComponent<VerticalLayoutGroup>().padding.right = 150;
            DPara(f1, hid ? "???" : Clean(Skills.SkillEn.Name(d)), 30, P.Ink, true);
            if (st == Skills.Skills.State.Owned || lv > 0)
            {
                var sp = W.Rect("Stamp", f1); var le = sp.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true;
                string stxt = st == Skills.Skills.State.Owned ? L.T("GEKAUFT", "BOUGHT") : L.T("STUFE ", "LEVEL ") + lv;
                var spt = W.Text(sp, stxt, 22, P.StampInk, TextAlignmentOptions.Center, "StampText"); spt.fontStyle = FontStyles.Bold;
                float sw = spt.GetPreferredValues(stxt).x + 22;
                sp.anchorMin = sp.anchorMax = sp.pivot = new Vector2(1, 1); sp.anchoredPosition = new Vector2(-14, -14); sp.sizeDelta = new Vector2(sw, 38);
                W.Img(sp, new Color(P.Card.r, P.Card.g, P.Card.b, 0.6f), false); W.Frame(sp, P.StampInk, 4f); W.Stretch(spt.rectTransform);
                sp.localRotation = Quaternion.Euler(0, 0, 8f);
            }
            // Ast | Stufe | Konto
            var row = W.Rect("FieldRow", body); var rh = W.HRow(row, 12); rh.childForceExpandWidth = true; rh.childForceExpandHeight = true;
            var fa = Field(row, L.T("AST", "BRANCH")); DPara(fa, Clean(Skills.SkillEn.Word(d.Ast)), 20, P.Ink);
            var fs = Field(row, L.T("STUFE", "LEVEL")); DPara(fs, $"{lv} / {max}", 20, P.Ink, true);
            var fk = Field(row, L.T("KONTO", "ACCOUNT")); DPara(fk, Skills.Skills.Active ? $"{konto} {u}" : L.T("frei", "free"), 20, P.Ink);
            // Wirkung
            var fw = Field(body, L.T("WIRKUNG", "EFFECT"));
            DPara(fw, hid ? L.T("Noch unbekannt. Schalte zuerst die Skills davor frei.", "Still unknown. Unlock the skills before it first.") : string.IsNullOrEmpty(d.Effekt) ? L.T("Kein Effekt eingetragen.", "No effect entered.") : Clean(Skills.SkillEn.Effect(d)), 20, P.Ink);
            if (!hid && !string.IsNullOrEmpty(d.Notiz)) DPara(fw, L.T("Notiz: ", "Note: ") + Clean(Skills.SkillEn.Note(d)), 18, P.Ink2);
            if (!hid && !string.IsNullOrEmpty(SkillLogic.Status(d.Id))) DPara(fw, SkillLogic.Status(d.Id), 18, P.StampInk, true);
            // Kosten je Stufe
            var fc = Field(body, L.T("KOSTEN JE STUFE", "COST PER LEVEL"));
            for (int i = 0; i < d.Costs.Length; i++)
                CheckLine(fc, i < lv, L.T("Stufe ", "Level ") + (i + 1), d.Costs[i] == 0 ? L.T("gratis", "free") : d.Costs[i] + " " + u, i == lv, P.Ink);
            // Voraussetzung
            var fv = Field(body, L.T("VORAUSSETZUNG", "PREREQUISITE"));
            var preds = t.Preds(d.Id).ToList();
            if (preds.Count == 0) DPara(fv, n.Start ? L.T("Keine – Startfeld.", "None – start field.") : L.T("Keine – frei verfügbar.", "None – freely available."), 20, P.Ink);
            foreach (var p in preds)
            {
                var pd = SkillTreeData.Get(p); var pn = t.Node(p);
                bool ok = pd != null && Skills.Skills.ShownLevel(pd, me) > 0;
                bool ph = pn != null && Skills.Skills.Hidden(t, pn, me);
                CheckLine(fv, ok, $"<size=16><color={Theme.RichHex(P.Ink2)}>{(ph ? p.Split('-')[0] + "-?" : p)}</color></size>  {(ph ? "???" : Clean((pd != null ? Skills.SkillEn.Name(pd) : null) ?? p))}", null, false, P.Ink);
            }
            if (preds.Count > 1) DPara(fv, L.T("Eines davon genügt.", "One of them is enough."), 18, P.Ink2);
            // 0.80: was dieses Feld freischaltet
            var succs = t.Links.Where(x => x.a == d.Id).Select(x => x.b).Distinct().ToList();
            var ff = Field(body, L.T("SCHALTET FREI", "UNLOCKS"));
            if (succs.Count == 0) DPara(ff, L.T("Nichts – Ende dieses Astes.", "Nothing – end of this branch."), 20, P.Ink);
            foreach (var q in succs)
            {
                var qd = SkillTreeData.Get(q); var qn = t.Node(q);
                bool qh = qn != null && Skills.Skills.Hidden(t, qn, me);
                bool qok = qd != null && Skills.Skills.ShownLevel(qd, me) > 0;
                int qp = t.Preds(q).Count();
                string more = qp > 1 ? L.T($"  <size=16><color={Theme.RichHex(P.Ink2)}>(oder über {qp - 1} weitere)</color></size>", $"  <size=16><color={Theme.RichHex(P.Ink2)}>(or via {qp - 1} other)</color></size>") : "";
                CheckLine(ff, qok, $"<size=16><color={Theme.RichHex(P.Ink2)}>{(qh ? q.Split('-')[0] + "-?" : q)}</color></size>  {(qh ? "???" : Clean((qd != null ? Skills.SkillEn.Name(qd) : null) ?? q))}{more}", null, false, P.Ink);
            }

            // Kaufen (unten fest)
            skBuyArea = W.Rect("BuyArea", skDetail);
            skBuyArea.anchorMin = Vector2.zero; skBuyArea.anchorMax = new Vector2(1, 0); skBuyArea.pivot = new Vector2(0.5f, 0);
            skBuyArea.offsetMin = new Vector2(3, 0); skBuyArea.offsetMax = new Vector2(0, buyH);
            string label, why; bool can = false, red = false;
            int cost = lv < d.Costs.Length ? d.Costs[lv] : 0;
            bool confirm = skConfirm == d.Id;
            if (!Skills.Skills.Active) { label = L.T("KLASSIK-MODUS", "CLASSIC MODE"); why = L.T("Der Host hat den Skill-Tree aus: alles ist frei.", "The host has the skill tree off: everything is unlocked."); }
            else if (st == Skills.Skills.State.Owned) { label = n.Start ? L.T("START · GRATIS", "START · FREE") : L.T("VOLLSTÄNDIG GEKAUFT", "FULLY BOUGHT"); why = L.T("Alle Stufen angekreuzt.", "All levels ticked."); }
            else if (n.Start && cost == 0) { label = L.T("START · GRATIS", "START · FREE"); why = L.T("Startfeld, schon frei.", "Start field, already unlocked."); }
            else if (st == Skills.Skills.State.Locked) { label = L.T("GESPERRT", "LOCKED"); why = L.T("Zuerst eine Voraussetzung kaufen.", "Buy a prerequisite first."); }
            else if (st == Skills.Skills.State.Expensive) { label = L.T($"KAUFEN · {cost} {u}", $"BUY · {cost} {u}"); why = L.T($"Zu wenig Punkte: {konto} von {cost} {u}.", $"Not enough points: {konto} of {cost} {u}."); red = true; }
            else
            {
                can = true;
                label = confirm ? L.T($"SICHER? {cost} {u} – NOCHMAL", $"SURE? {cost} {u} – AGAIN") : (lv > 0 ? L.T($"STUFE {lv + 1} ", $"LEVEL {lv + 1} ") : "") + (cost == 0 ? L.T("KAUFEN · GRATIS", "BUY · FREE") : L.T($"KAUFEN · {cost} {u}", $"BUY · {cost} {u}"));
                why = confirm ? L.T("Zum Bestätigen nochmal klicken.", "Click again to confirm.") : L.T($"Danach: {konto - cost} {u} übrig.", $"Afterwards: {konto - cost} {u} left.");
            }
            if (!string.IsNullOrEmpty(Skills.Skills.LastNote)) why = Skills.Skills.LastNote;
            var wt = W.Text(skBuyArea, why, 18, red ? P.Red : P.Ink2, TextAlignmentOptions.Center, "Why");
            wt.enableWordWrapping = true; wt.overflowMode = TextOverflowModes.Ellipsis;
            var wr = wt.rectTransform; wr.anchorMin = new Vector2(0, 0); wr.anchorMax = new Vector2(1, 0); wr.pivot = new Vector2(0.5f, 0);
            wr.offsetMin = new Vector2(22, 22 + 72 + 6); wr.offsetMax = new Vector2(-22, 22 + 72 + 6 + 46);
            var b = W.Btn(skBuyArea, label, 24, null, out var bt, BtnStyle.Primary, 3f);
            b.name = "BuyButton";
            var br = (RectTransform)b.transform; br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(1, 0); br.pivot = new Vector2(0.5f, 0);
            br.offsetMin = new Vector2(22, 22); br.offsetMax = new Vector2(-22, 22 + 72);
            b.interactable = can;
            if (!can)
            {
                var bf = b.transform.Find("Frame"); if (bf) Destroy(bf.gameObject);
                var dl = W.Stretch(W.Rect("Dash", b.transform)).gameObject.AddComponent<LineGfx>(); dl.raycastTarget = false;
                dl.rectTransform.pivot = new Vector2(0, 1);
                dl.DashRect(DetailW - 3 - 44, 72, P.Muted, 3f, 9, 6);
            }
            string sid = d.Id;
            b.onClick.AddListener(() =>
            {
                if (skConfirm != sid) { skConfirm = sid; Skills.Skills.LastNote = ""; SkDrawDetail(); return; }
                skConfirm = null;
                Skills.Skills.Buy(sid);
                SkRedraw();
            });
        }

        // ---------- 0.80: Punkte + Zurücksetzen ----------
        private void SkPoints()
        {
            string me = Skills.Skills.LocalKey;
            if (skPtTeam) skPtTeam.text = Skills.Skills.TP.ToString();
            if (skPtPers) skPtPers.text = Skills.Skills.PP(me).ToString();
            if (skPtQuota) skPtQuota.text = Skills.Skills.QuotaNo.ToString();
        }

        private void SkResetClick()
        {
            var t = SkTreeDef;
            string why = Skills.Skills.ResetBlocked(t.Team);
            if (why != null) { skResetArm = null; Skills.Skills.LastNote = why; skSel = null; SkRedraw(); return; }
            if (skResetArm != t.Id)
            {
                skResetArm = t.Id; skSel = null;
                int back = Skills.Skills.ResetRefund(t.Team);
                Skills.Skills.LastNote = t.Team
                    ? L.T($"Team-Baum zurücksetzen? Alle Team-Skills gehen weg, {back} TP kommen zurück. Zum Bestätigen nochmal ZURÜCKSETZEN klicken.", $"Reset the team tree? All team skills are removed, {back} TP come back. Click RESET again to confirm.")
                    : L.T($"Deinen Baum zurücksetzen? Alle deine Skills gehen weg, {back} PP kommen zurück. Zum Bestätigen nochmal ZURÜCKSETZEN klicken.", $"Reset your tree? All your skills are removed, {back} PP come back. Click RESET again to confirm.");
                SkRedraw();
                return;
            }
            skResetArm = null;
            Skills.Skills.ResetTree(t.Team);
            SkRedraw();
        }

        // ---------- Kamera ----------
        private Vector2 StageSize => skStage != null && skStage.rect.width > 10 ? skStage.rect.size : new Vector2(1400, 700);

        private void SkResetView()
        {
            if (skLay == null) return;
            float z = 0.85f; Vector2 pan;
            if (skLay.Gutter.Count > 0 && skLay.Pos.TryGetValue(skLay.Gutter[0].Skill, out var p))
                pan = new Vector2(-(p.x - 24) * z, 12);   // Ansicht beginnt oben links (Startfeld + Abschnitt A)
            else pan = new Vector2(16, 12);
            skCam[skTree] = (pan, z);
            SkApplyCam();
        }

        private void SkJumpTo(SkSec s)
        {
            if (!skCam.TryGetValue(skTree, out var c)) return;
            float mx = s.Nodes.Count > 0 ? s.Nodes.Min(n => skLay.Pos[n.Skill].x) : skLay.BandX + 24;
            var pan = new Vector2(-(Mathf.Min(mx, skLay.BandX + 24) - 60) * c.zoom, -(s.Top - 12) * c.zoom + 12);
            skCam[skTree] = (pan, c.zoom);
            SkApplyCam();
        }

        private void SkApplyCam()
        {
            if (skWorld == null || !skCam.TryGetValue(skTree, out var c)) return;
            skWorld.anchoredPosition = new Vector2(c.pan.x, -c.pan.y);
            skWorld.localScale = new Vector3(c.zoom, c.zoom, 1);
            if (skZoomText) skZoomText.text = Mathf.RoundToInt(c.zoom * 100) + " %";
        }

        /// <summary>Zoomen um einen Punkt der Fläche (x nach rechts, y nach unten, ab der linken oberen Ecke).</summary>
        private void SkZoomAt(float z, float cx, float cy)
        {
            if (!skCam.TryGetValue(skTree, out var c)) return;
            z = Mathf.Clamp(z, MINZ, MAXZ);
            var pan = new Vector2(cx - (cx - c.pan.x) * z / c.zoom, cy - (cy - c.pan.y) * z / c.zoom);
            skCam[skTree] = (pan, z);
            SkApplyCam();
        }

        private void SkZoomCenter(float f)
        {
            if (!skCam.TryGetValue(skTree, out var c)) return;
            SkZoomAt(c.zoom * f, StageSize.x / 2, StageSize.y / 2);
        }

        internal void SkDeselect()
        {
            if (skSel == null) return;
            skSel = null; skConfirm = null; skResetArm = null;
            SkRedraw();
        }

        internal void SkPan(Vector2 delta)
        {
            if (!skCam.TryGetValue(skTree, out var c)) return;
            skCam[skTree] = (new Vector2(c.pan.x + delta.x, c.pan.y - delta.y), c.zoom);
            SkApplyCam();
        }

        /// <summary>stagePoint = lokaler Punkt der Fläche (Pivot links oben, y nach oben).</summary>
        internal void SkZoom(float factor, Vector2 stagePoint)
        {
            if (!skCam.TryGetValue(skTree, out var c)) return;
            SkZoomAt(c.zoom * factor, stagePoint.x, -stagePoint.y);
        }

        private static bool HostSync_IsHostless() => StartOfRound.Instance != null && StartOfRound.Instance.localPlayerController != null;

        /// <summary>Für AutoTest: Reiter wählen, Skill anklicken, kaufen (mit Bestätigung).</summary>
        internal void TestSkillTab(string treeId) { if (!inSkill) OpenTree(); SkSetTree(treeId, keepCam: true); }
        internal void TestSkillBuy(string id) { skSel = id; Skills.Skills.Buy(id); SkRedraw(); }
        internal void TestSkillSelect(string id) { skSel = id; skConfirm = null; SkRedraw(); }
        /// <summary>0.80 AutoTest: ZURÜCKSETZEN klicken (zweimal = ausführen). Rückgabe: Meldung.</summary>
        internal string TestSkillReset(bool confirm) { skResetArm = null; SkResetClick(); if (confirm) SkResetClick(); return Skills.Skills.LastNote; }
        internal string TestSkillPoints => $"top TP={skPtTeam?.text} PP={skPtPers?.text} real TP={Skills.Skills.TP} PP={Skills.Skills.PP(Skills.Skills.LocalKey)}";
        internal string TestSkillInfo => $"tree={skTree} nodes={skWorld?.childCount} secs={skLay?.Secs.Count} W={skLay?.W:0} H={skLay?.H:0} zoom={(skCam.TryGetValue(skTree, out var c) ? c.zoom : 0):0.00} inSkill={inSkill}";
    }

    /// <summary>Fläche des Baums: Ziehen = verschieben, Mausrad = Zoom.</summary>
    internal sealed class SkillStage : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        public FlowMenuUI Owner;
        private Vector2 last;

        private bool Local(PointerEventData e, out Vector2 p) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out p);

        public void OnBeginDrag(PointerEventData e) { Local(e, out last); }
        // 0.87.2 (Wunsch 22.11.): Klick auf eine freie Stelle hebt die Auswahl (Fäden) auf; Ziehen zählt nicht
        public void OnPointerClick(PointerEventData e) { if (!e.dragging && e.button == PointerEventData.InputButton.Left) Owner.SkDeselect(); }
        public void OnDrag(PointerEventData e)
        {
            if (!Local(e, out var p)) return;
            Owner.SkPan(p - last);
            last = p;
        }
        public void OnScroll(PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, null, out var p)) return;
            float d = e.scrollDelta.y;
            if (Mathf.Abs(d) < 0.0001f) return;
            Owner.SkZoom(d > 0 ? 1.1f : 1f / 1.1f, p);
        }
    }

    /// <summary>Kachel-Textur passend zur Größe wiederholen (Rasterpapier).</summary>
    internal sealed class TileUV : MonoBehaviour
    {
        public float Tile = 24;
        private RawImage ri;
        private void OnEnable() { ri = GetComponent<RawImage>(); Fit(); }
        private void OnRectTransformDimensionsChange() => Fit();
        private void Fit()
        {
            if (ri == null) ri = GetComponent<RawImage>();
            if (ri == null) return;
            var s = ((RectTransform)transform).rect.size;
            if (s.x > 1 && s.y > 1) ri.uvRect = new Rect(0, 0, s.x / Tile, s.y / Tile);
        }
    }
}

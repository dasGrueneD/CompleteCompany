// Modify Flow – Reiter „Tasten“ (eigener Code, 0.68 16.11.)
// Alle Tasten in Gruppen: Spiel (Bewegung, Gegenstände, Aktionen, Kommunikation, Schiff & Bauen), LethalFlow, andere Mods (InputUtils).
// Pro Aktion Taste + Alternativ, Klick auf ein Feld = neue Taste drücken. Doppelt belegt = rot, beim Belegen Frage „Tauschen?“.
// Änderungen sind erst vorgemerkt, „Übernehmen“ schreibt sie (Spiel-Tasten genau wie das Spiel-Menü, also dort auch sichtbar).

using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Menu
{
    internal sealed partial class FlowMenuUI
    {
        // (Zeilen-Id, 0 = Taste / 1 = Alternativ) → neuer Pfad ("" = keine)
        private readonly Dictionary<(string id, int slot), string> keyPending = new Dictionary<(string, int), string>();
        private List<KeyRow> keyRows = new List<KeyRow>();
        private static readonly Color RedCol = new Color(1f, 0.23f, 0.19f, 1f);

        private string KeyVal(KeyRow r, int slot) => keyPending.TryGetValue((r.Id, slot), out var v) ? v : r.Get(slot);

        private bool KeysMatch()
        {
            try { return FlowKeys.Rows().Any(r => Has(r.Label, filter) || Has(r.Group, filter)); } catch { return false; }
        }

        /// <summary>Alle (Zeile, Platz), die dieselbe Taste wie (r, slot) im selben Zusammenhang haben.</summary>
        private List<(KeyRow row, int slot)> Clashes(KeyRow r, int slot, string path)
        {
            var list = new List<(KeyRow, int)>();
            if (string.IsNullOrEmpty(path)) return list;
            foreach (var o in keyRows)
                for (int s = 0; s < 2; s++)
                {
                    if (o == r && s == slot) continue;
                    if (s == 1 && !o.AltPossible) continue;
                    if (!string.Equals(KeyVal(o, s), path, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!FlowKeys.Clash(r.Ctx, o.Ctx)) continue;
                    if (o == r) continue;   // Taste und Alternativ derselben Aktion gleich: harmlos
                    list.Add((o, s));
                }
            return list;
        }

        private void BuildKeys()
        {
            keyRows = FlowKeys.Rows();
            var shown = keyRows.Where(r => filter.Length == 0 || Has(current?.Title, filter) || Has(r.Label, filter) || Has(r.Group, filter)).ToList();

            // Kopf: Spalten + „Alle zurücksetzen“
            var head = W.Rect("KeysHead", rowsContent);
            W.HRow(head, 8, 10, 6, 2, 2);
            W.Size(head, minH: 40, prefH: 40);
            var hl = W.Text(head, L.T("Aktion", "Action"), 17, W.Dim, name: "HeadLabel"); W.Size(hl, minW: 200, prefW: 200, flexW: 1);
            var ha = W.Text(head, L.T("Taste", "Key"), 17, W.Dim, TextAlignmentOptions.Center, "HeadA"); W.Size(ha, minW: 220, prefW: 220);
            var hb = W.Text(head, L.T("Alternativ", "Alternative"), 17, W.Dim, TextAlignmentOptions.Center, "HeadB"); W.Size(hb, minW: 264, prefW: 264);
            var all = W.Btn(head, L.T("Alle Std.", "All def."), 16, AskResetAll); all.name = "ResetAllKeys";
            W.Size(all, minW: 108, prefW: 108);

            int clashes = 0;
            foreach (var grp in shown.GroupBy(r => r.Group).OrderBy(g => FlowKeys.Names.Rank(g.Key)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                string key = "keys/" + grp.Key;
                bool openAll = filter.Length > 0;
                bool hide = !openAll && IsFolded(key, false);
                FoldHeader(rowsContent, MenuNames.Section(grp.Key), openAll ? -1 : grp.Count(), 20, 34, "Section", key, false, () => ShowPage(current, keepScroll: true));
                if (hide) continue;
                foreach (var r in grp)
                    try { clashes += BuildKeyRow(r); }
                    catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"[Modify Flow] Taste {r.Id}: {e.Message}"); }
            }
            if (shown.Count == 0)
            {
                var none = W.Text(rowsContent, filter.Length > 0 ? L.T("Nichts gefunden.", "Nothing found.") : L.T("Keine Tasten gefunden.", "No keys found."), 19, W.Dim, TextAlignmentOptions.Center);
                W.Size(none, minH: 60, prefH: 60);
            }
            if (clashes > 0 && statusText != null && keyPending.Count == 0)
                SetPageStatus(L.T($"<color=#FF3B30>{clashes} Taste(n) doppelt belegt (rot).</color> Feld anklicken und neu belegen.", $"<color=#FF3B30>{clashes} key(s) used twice (red).</color> Click the field and assign again."));
            if (statusText != null) statusText.richText = true;
        }

        /// <summary>Baut eine Zeile, Rückgabe: Anzahl doppelt belegter Felder.</summary>
        private int BuildKeyRow(KeyRow r)
        {
            var rt = W.Rect("KeyRow", rowsContent);
            var bg = W.Img(rt, new Color(0, 0, 0, 0));
            W.HRow(rt, 8, 10, 6, 2, 2);
            W.Size(rt, minH: 38, prefH: 38);
            var hover = rt.gameObject.AddComponent<RowHover>();
            hover.Bg = bg;
            hover.Enter = () => descText.text = WithNote(KeyDescribe(r));
            hover.Exit = () => { };

            bool changed = keyPending.ContainsKey((r.Id, 0)) || keyPending.ContainsKey((r.Id, 1));
            var label = W.Text(rt, r.Label + (changed ? "  *" : ""), 19, W.Accent, name: "Label");
            W.Size(label, minW: 200, prefW: 200, flexW: 1);

            int bad = 0;
            if (r.ReadOnly != null)
            {
                var ro = W.Text(rt, FlowKeys.Display(r.Get(0)) + "  (" + r.ReadOnly + ")", 17, W.Dim, name: "ReadOnly");
                W.Size(ro, minW: 484, prefW: 484);
                Spacer(rt);
                return 0;
            }

            bad += KeyField(rt, r, 0, 220);
            if (r.AltPossible)
            {
                bad += KeyField(rt, r, 1, 220);
                var clr = W.Btn(rt, "×", 20, () => SetKey(r, 1, ""));
                clr.name = "ClearAlt";
                W.Size(clr, minW: 36, prefW: 36);
                clr.interactable = !string.IsNullOrEmpty(KeyVal(r, 1));
            }
            else
            {
                var na = W.Text(rt, "–", 19, W.Faint, TextAlignmentOptions.Center, "NoAlt");
                W.Size(na, minW: 264, prefW: 264);
            }
            var std = W.Btn(rt, L.T("Std.", "Def."), 16, () => { SetKey(r, 0, r.Def(0)); if (r.AltPossible) SetKey(r, 1, r.Def(1)); });
            W.Size(std, minW: 108, prefW: 108);
            if (bad > 0) label.color = RedCol;
            return bad;
        }

        private int KeyField(RectTransform parent, KeyRow r, int slot, float w)
        {
            string v = KeyVal(r, slot);
            bool clash = Clashes(r, slot, v).Count > 0;
            var b = W.Btn(parent, FlowKeys.Display(v), 19, null, out var t);
            b.name = slot == 0 ? "KeyA" : "KeyB";
            W.Size(b, minW: w, prefW: w);
            if (clash) t.color = RedCol;
            b.onClick.AddListener(() =>
            {
                t.text = L.T("Taste drücken …", "Press a key …");
                statusText.text = L.T($"{r.Label}: jetzt die gewünschte Taste oder Maustaste drücken (Esc = abbrechen).", $"{r.Label}: now press the key or mouse button you want (Esc = cancel).");
                capture = new Capture { fmt = 1, start = Time.unscaledTime, done = p =>
                {
                    if (p == null) { statusText.text = L.T("Belegen abgebrochen.", "Assigning cancelled."); ShowPage(current, keepScroll: true); return; }
                    PickKey(r, slot, p);
                } };
            });
            return clash ? 1 : 0;
        }

        private static string KeyDescribe(KeyRow r)
        {
            var s = L.T("Standard: ", "Default: ") + FlowKeys.Display(r.Def(0)) + (r.AltPossible ? " / " + FlowKeys.Display(r.Def(1)) : "");
            if (r.Ctx != "Spieler") s += L.T("   ·   Gilt nur: ", "   ·   Only: ") + Ctx(r.Ctx);
            if (!string.IsNullOrEmpty(r.Desc)) s += "   ·   " + r.Desc.Replace("\n", " ");   // eine Zeile, das Wichtige zuerst
            return s;
        }

        private static string Ctx(string c)
        {
            switch (c)
            {
                case "Tot": return L.T("als Toter beim Zuschauen", "while dead and spectating");
                case "Monitor": return L.T("beim Anschauen des Radar-Monitors", "while looking at the radar monitor");
                case "Sprühdose": return L.T("mit Sprühdose in der Hand", "with spray can in hand");
                case "Gewehr": return L.T("mit Gewehr in der Hand", "with shotgun in hand");
                case "Chat": return L.T("im offenen Chat", "in open chat");
                case "Bauen": return L.T("im Baumodus", "in build mode");
            }
            return c;
        }

        /// <summary>Neue Taste gewählt: ist sie schon belegt, „Tauschen?“ fragen.</summary>
        private void PickKey(KeyRow r, int slot, string path)
        {
            string old = KeyVal(r, slot);
            if (string.Equals(old, path, StringComparison.OrdinalIgnoreCase)) { ShowPage(current, keepScroll: true); return; }
            var cl = Clashes(r, slot, path);
            if (cl.Count == 0) { SetKey(r, slot, path); return; }
            string names = string.Join(", ", cl.Select(c => c.row.Label + (c.slot == 1 ? L.T(" (Alternativ)", " (alternative)") : "")).Distinct().Take(4));
            ShowDialog(L.T($"<color=#FF3B30>„{FlowKeys.Display(path)}“ ist schon belegt:</color>\n{names}\n\nTauschen?", $"<color=#FF3B30>\"{FlowKeys.Display(path)}\" is already used:</color>\n{names}\n\nSwap?"),
                (L.T("Tauschen", "Swap"), () =>
                {
                    foreach (var c in cl) if (c.row.ReadOnly == null) SetKey(c.row, c.slot, old, redraw: false);
                    SetKey(r, slot, path);
                }, true),
                (L.T("Doppelt lassen", "Keep both"), () => SetKey(r, slot, path), false),
                (L.T("Abbrechen", "Cancel"), () => ShowPage(current, keepScroll: true), false));
        }

        private void SetKey(KeyRow r, int slot, string path, bool redraw = true)
        {
            path = path ?? "";
            if (string.Equals(path, r.Get(slot), StringComparison.Ordinal)) keyPending.Remove((r.Id, slot));
            else keyPending[(r.Id, slot)] = path;
            applyNote = "";
            statusText.text = PendingCount == 0 ? L.T("Keine offenen Änderungen.", "No open changes.")
                : $"{r.Label}{(slot == 1 ? L.T(" (Alternativ)", " (alternative)") : "")} = {FlowKeys.Display(path)}   ·   " + L.T($"{PendingCount} Änderung(en) offen, unten auf „Übernehmen“ klicken.", $"{PendingCount} change(s) open, click \"Apply\" below.");
            UpdateApply();
            if (redraw && current != null && current.IsKeys) ShowPage(current, keepScroll: true);
        }

        private void AskResetAll()
        {
            ShowDialog(L.T("Alle Tasten auf Standard zurücksetzen?\n(Wird erst mit „Übernehmen“ gespeichert.)", "Reset all keys to default?\n(Only saved with \"Apply\".)"),
                (L.T("Zurücksetzen", "Reset"), () =>
                {
                    foreach (var r in keyRows)
                    {
                        if (r.ReadOnly != null) continue;
                        SetKey(r, 0, r.Def(0), redraw: false);
                        if (r.AltPossible) SetKey(r, 1, r.Def(1), redraw: false);
                    }
                    ShowPage(current, keepScroll: true);
                }, true),
                (L.T("Abbrechen", "Cancel"), null, false));
        }

        /// <summary>Vorgemerkte Tasten schreiben. Rückgabe: Namen, die nicht klappten.</summary>
        private List<string> ApplyKeys()
        {
            var rows = FlowKeys.Rows().ToDictionary(r => r.Id, r => r);
            var changes = new Dictionary<(KeyRow, int), string>();
            var failed = new List<string>();
            foreach (var kv in keyPending)
            {
                if (rows.TryGetValue(kv.Key.id, out var r)) changes[(r, kv.Key.slot)] = kv.Value;
                else failed.Add(kv.Key.id);
            }
            failed.AddRange(FlowKeys.Apply(changes));
            keyPending.Clear();
            return failed;
        }

        /// <summary>Für AutoTest: Taste vormerken wie per Klick (ohne Rückfrage).</summary>
        internal bool TestSetKey(string id, int slot, string path)
        {
            var r = FlowKeys.Rows().FirstOrDefault(x => x.Id == id);
            if (r == null) return false;
            if (current == null || !current.IsKeys) keyRows = FlowKeys.Rows();
            SetKey(r, slot, path);
            return true;
        }
        internal void TestApply() => ApplyAll();
    }
}

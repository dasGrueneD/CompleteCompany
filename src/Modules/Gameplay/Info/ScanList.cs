// Info-Modul: Scan-Liste (0.29, eigene einfache Fassung von BetterItemScan 3.0.2 von PopleZoo).
// Beim Scannen steht über der Gesamtsumme eine Liste der gescannten Beute, gleiche Dinge zusammengefasst
// ("2× Flasche  $84"), dazu der Beutewert im Schiff. Der Scan selbst bleibt Vanilla (gleiche Reichweite). Rein lokal.
// Nicht übernommen: größerer Scan-Kegel, Quoten-Kombinationen, eigene Zähler-Elemente.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Info
{
    internal static class ScanList
    {
        private static readonly AccessTools.FieldRef<HUDManager, Dictionary<RectTransform, ScanNodeProperties>> scanNodesRef =
            AccessTools.FieldRefAccess<HUDManager, Dictionary<RectTransform, ScanNodeProperties>>("scanNodes");
        private static BepInEx.Configuration.ConfigEntry<bool> showShip;
        private static BepInEx.Configuration.ConfigEntry<int> maxLines;
        private static TextMeshProUGUI list;
        private static float nextUpdate;
        private static readonly Dictionary<string, (int n, int sum)> groups = new Dictionary<string, (int, int)>();

        internal static void Install()
        {
            showShip = LethalFlowPlugin.Cfg.Bind("Scan-Liste", "Beute im Schiff zeigen", true, "Unter der Liste steht der Beutewert im Schiff.");
            maxLines = LethalFlowPlugin.Cfg.Bind("Scan-Liste", "Höchstens Zeilen", 8, "So viele verschiedene Dinge stehen höchstens in der Liste (die wertvollsten zuerst).");
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(ScanList), nameof(Tick)));
            LethalFlowPlugin.Log.LogInfo("Scan-Liste: aktiv.");
        }

        private static bool Ensure(HUDManager hud)
        {
            if (list != null) return true;
            var total = hud.totalValueText;
            if (total == null) return false;
            var go = Object.Instantiate(total.gameObject, total.transform.parent, false);
            go.name = "LethalFlow_ScanListe";
            foreach (Transform c in go.transform) Object.Destroy(c.gameObject);
            list = go.GetComponent<TextMeshProUGUI>();
            var rt = list.rectTransform;
            var src = total.rectTransform;
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(Mathf.Max(src.sizeDelta.x, 360f), 400f);
            rt.anchoredPosition = src.anchoredPosition + new Vector2(0f, src.rect.height * 0.5f + 6f);
            list.enableAutoSizing = false;
            list.fontSize = Mathf.Clamp(total.fontSize * 0.42f, 11f, 18f);
            list.alignment = TextAlignmentOptions.Bottom;
            list.enableWordWrapping = false;
            list.overflowMode = TextOverflowModes.Overflow;
            list.text = "";
            return true;
        }

        private static void Tick(HUDManager __instance)
        {
            if (Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + 0.2f;
            if (!Ensure(__instance)) return;
            if (Skills.Skills.Active && !Skills.Skills.Has("AUS-8.1")) { if (list.text.Length > 0) list.text = ""; return; }   // 0.69 Beutezettel
            var nodes = scanNodesRef(__instance);
            groups.Clear();
            int count = 0;
            if (nodes != null)
                foreach (var node in nodes.Values)
                {
                    if (node == null || node.nodeType != 2 || node.scrapValue <= 0) continue;
                    string name = string.IsNullOrEmpty(node.headerText) ? "?" : node.headerText;
                    groups.TryGetValue(name, out var g);
                    groups[name] = (g.n + 1, g.sum + node.scrapValue);
                    count++;
                }
            if (count == 0) { if (list.text.Length > 0) list.text = ""; return; }
            var sb = new StringBuilder();
            foreach (var kv in groups.OrderByDescending(x => x.Value.sum).Take(Mathf.Max(1, maxLines.Value)))
                sb.Append(kv.Value.n > 1 ? $"{kv.Value.n}× {kv.Key}  ${kv.Value.sum}\n" : $"{kv.Key}  ${kv.Value.sum}\n");
            if (groups.Count > maxLines.Value) sb.Append(L.T($"<size=80%>… und {groups.Count - maxLines.Value} weitere</size>\n", $"<size=80%>… and {groups.Count - maxLines.Value} more</size>\n"));
            if (showShip.Value) sb.Append(L.T($"<size=80%><color=#9fd4ff>Im Schiff: ${ShipValue()}</color></size>", $"<size=80%><color=#9fd4ff>In ship: ${ShipValue()}</color></size>"));
            var s = sb.ToString().TrimEnd('\n');
            if (list.text != s) list.text = s;
        }

        private static Transform ship;
        private static float shipAt = -10f;
        private static int shipVal;
        private static int ShipValue()
        {
            if (Time.unscaledTime - shipAt < 2f) return shipVal;
            shipAt = Time.unscaledTime;
            if (ship == null) { var go = GameObject.Find("/Environment/HangarShip"); if (go == null) return shipVal; ship = go.transform; }
            int sum = 0;
            foreach (var g in ship.GetComponentsInChildren<GrabbableObject>())
                if (g != null && g.itemProperties != null && g.itemProperties.isScrap) sum += g.scrapValue;
            return shipVal = sum;
        }
    }
}

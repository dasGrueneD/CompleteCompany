// Info-Modul: Schiffsmonitore (0.29, Idee von BetterShipScreens 0.9.0 von Swaggies; eigener Code, Vergleich 22.11.: 2 % gleiche Zeilen).
// Die zwei kleinen Monitore im Schiff zeigen mehr:
//   links:  Quote mit Tagen bis zur Abgabe (Farbe wird wärmer) und Beutewert im Schiff
//   rechts: im Orbit Gesamtbeute und Credits, auf einem Mond gesammelte und vorhandene Beute,
//           bei der Firma verkaufter Wert und erwartete Überstunden-Bonus. Rein lokal.

using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Info
{
    internal static class ShipScreens
    {
        private static int shipScrap, collected;
        private static float lastCount = -10f;
        private static Transform ship;
        private static Terminal term;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Update"), postfix: new HarmonyMethod(typeof(ShipScreens), nameof(Tick)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), "SetItemInElevator"),
                prefix: new HarmonyMethod(typeof(ShipScreens), nameof(ItemMoved)), postfix: new HarmonyMethod(typeof(ShipScreens), nameof(Recount)));
            Net.Messages.OnReset += () => { shipScrap = collected = 0; ship = null; term = null; fitted = false; ShipScreensExtra.Reset(); };
            LethalFlowPlugin.Log.LogInfo("Schiffsmonitore: aktiv.");
        }

        private static void Count()
        {
            lastCount = Time.realtimeSinceStartup;
            if (ship == null) { var go = GameObject.Find("/Environment/HangarShip"); if (go == null) return; ship = go.transform; }
            int sum = 0;
            foreach (var g in ship.GetComponentsInChildren<GrabbableObject>())
                if (g != null && g.itemProperties != null && g.itemProperties.isScrap) sum += g.scrapValue;
            shipScrap = sum;
        }

        private static void Recount() => Count();

        private static void ItemMoved(bool droppedInShipRoom, GrabbableObject gObject)
        {
            if (gObject == null || gObject.itemProperties == null || !gObject.itemProperties.isScrap || gObject.isInShipRoom == droppedInShipRoom) return;
            if (droppedInShipRoom) collected += gObject.scrapValue;
            else if (!gObject.scrapPersistedThroughRounds) collected -= gObject.scrapValue;
        }

        private static string Deadline(TimeOfDay t)
        {
            int d = t.daysUntilDeadline;
            string txt = t.timeUntilDeadline <= 0f ? L.T("JETZT", "NOW") : d + L.T("T", "D");
            string col = d <= 0 ? "#ff0000ff" : d == 1 ? "#ff6900ff" : d == 2 ? "#ffff00ff" : "#00ffffff";
            return $"<color={col}><size=70%>{txt}</size></color>";
        }

        // 0.69.8: lange Beträge nicht mehr in die nächste Zeile umbrechen, sondern kleiner schreiben; einmal Aufbau ins Log
        private static bool fitted;
        private static void Fit(StartOfRound sor)
        {
            fitted = true;
            foreach (var tx in new[] { sor.deadlineMonitorText, sor.profitQuotaMonitorText })
            {
                tx.enableWordWrapping = false;
                tx.overflowMode = TMPro.TextOverflowModes.Overflow;
                tx.enableAutoSizing = true;
                tx.fontSizeMax = tx.fontSize; tx.fontSizeMin = Mathf.Max(4f, tx.fontSize * 0.45f);
            }
            try { Dump(sor); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Schiffsmonitore DUMP: " + e.Message); }
        }

        private static string Path(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

        private static void Dump(StartOfRound sor)
        {
            var sb = new System.Text.StringBuilder("Schiffsmonitore DUMP:\n");
            var cv = sor.upperMonitorsCanvas;
            if (cv != null)
                foreach (var r in cv.GetComponentsInChildren<RectTransform>(true))
                {
                    var tmp = r.GetComponent<TMPro.TextMeshProUGUI>();
                    sb.Append($"  UI {Path(r)} pos={r.localPosition} size={r.sizeDelta} rot={r.localEulerAngles} scale={r.localScale} world={r.position}{(tmp != null ? $" font={tmp.fontSize} text='{tmp.text.Replace("\n", "|")}'" : "")}\n");
                }
            var wall = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall");
            if (wall != null)
                foreach (var mr in wall.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    sb.Append($"  MESH {Path(mr.transform)} pos={mr.transform.position} rot={mr.transform.eulerAngles} scale={mr.transform.lossyScale} bounds={mr.bounds.center}/{mr.bounds.size}\n");
                    var mats = mr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string sub = "";
                        if (mf != null && mf.sharedMesh != null && i < mf.sharedMesh.subMeshCount) { var b = mf.sharedMesh.GetSubMesh(i).bounds; sub = $" sub={mr.transform.TransformPoint(b.center)}/{b.size}"; }
                        sb.Append($"     mat[{i}] {(mats[i] != null ? mats[i].name : "null")}{sub}\n");
                    }
                }
            LethalFlowPlugin.Log.LogInfo(sb.ToString());
        }

        // 0.69.9: weitere kleine Monitore (ShipScreensExtra)
        private static float extraAt;
        private static void Extra(StartOfRound sor, TimeOfDay t)
        {
            ShipScreensExtra.Ensure(sor);
            if (ShipScreensExtra.Screens.Count == 0 || Time.realtimeSinceStartup < extraAt) return;
            extraAt = Time.realtimeSinceStartup + 0.5f;
            if (term == null) term = UnityEngine.Object.FindObjectOfType<Terminal>();
            int credits = term != null ? term.groupCredits : 0;
            var lvl = sor.currentLevel;
            string moon = lvl != null ? lvl.PlanetName : "?";
            int sp = moon.IndexOf(' '); if (sp > 0 && sp <= 4 && char.IsDigit(moon[0])) moon = moon.Substring(sp + 1);
            string time;
            if (sor.inShipPhase) time = L.T("IM ORBIT\n<size=80%>TAG ", "IN ORBIT\n<size=80%>DAY ") + $"{(sor.gameStats != null ? sor.gameStats.daysSpent + 1 : 1)}</size>";
            else if (lvl != null && !lvl.planetHasTime) time = L.T("FIRMA\n<size=80%>KEINE ZEIT</size>", "COMPANY\n<size=80%>NO TIME</size>");
            else time = L.T("UHRZEIT\n", "TIME\n") + (HUDManager.Instance != null && HUDManager.Instance.clockNumber != null ? HUDManager.Instance.clockNumber.text.Replace("\n", " ") : "--:--");
            var list = new List<string>
            {
                $"CREDITS:\n  ${credits}",
                $"<size=85%>{moon.ToUpperInvariant()}</size>\n<size=95%>{Weather(lvl)}</size>",
                time,
                L.T("QUOTE", "QUOTA") + $" {t.timesFulfilledQuota + 1}:\n<size=80%>${t.quotaFulfilled} / ${t.profitQuota}</size>",
                Skills.Skills.Active ? L.T($"PUNKTE\n<size=80%>TEAM {Skills.Skills.TP}\nDU {Skills.Skills.PP(Skills.Skills.LocalKey)}</size>", $"POINTS\n<size=80%>TEAM {Skills.Skills.TP}\nYOU {Skills.Skills.PP(Skills.Skills.LocalKey)}</size>") : L.T("<size=80%>ÜBERSTUNDEN:</size>", "<size=80%>OVERTIME:</size>") + $"\n  ${Overtime(t)}",
                L.T("<size=80%>ÜBERSTUNDEN:</size>", "<size=80%>OVERTIME:</size>") + $"\n  ${Overtime(t)}",
            };
            for (int i = 0; i < ShipScreensExtra.Screens.Count; i++) ShipScreensExtra.Set(i, i < list.Count ? list[i] : "");
        }

        private static string Weather(SelectableLevel l)
        {
            if (l == null) return "";
            if (!Ship.AntennaWeather.Known) return L.T("KEIN SIGNAL", "NO SIGNAL");   // 0.71 Antenne
            switch (l.currentWeather)
            {
                case LevelWeatherType.None: return L.T("KLAR", "CLEAR");
                case LevelWeatherType.DustClouds: return L.T("STAUB", "DUST");
                case LevelWeatherType.Rainy: return L.T("REGEN", "RAIN");
                case LevelWeatherType.Stormy: return L.T("GEWITTER", "STORM");
                case LevelWeatherType.Foggy: return L.T("NEBEL", "FOG");
                case LevelWeatherType.Flooded: return L.T("FLUT", "FLOOD");
                case LevelWeatherType.Eclipsed: return L.T("FINSTERNIS", "ECLIPSE");
                default: return l.currentWeather.ToString().ToUpperInvariant();
            }
        }

        private static int Overtime(TimeOfDay t) => Math.Max(0, (t.quotaFulfilled - t.profitQuota) / 5 + (t.daysUntilDeadline - 1) * 15);

        private static void Tick(StartOfRound __instance)
        {
            // 0.72.1: als Gast erst entscheiden, wenn der Host seine Einstellungen geschickt hat – vorher galt kurz der
            // Klassik-Modus und die Zusatz-Monitore wurden gebaut und blieben stehen (bei einem Mitspieler, 17.11.)
            if (!Net.HostSync.IsHost && !Net.HostSync.Synced) return;
            if (Skills.Skills.Active && !Skills.Skills.Has("SCH-8")) { ShipScreensExtra.SetVisible(false); return; }   // 0.69 Bordcomputer
            ShipScreensExtra.SetVisible(true);
            var t = TimeOfDay.Instance;
            if (t == null || __instance.deadlineMonitorText == null || __instance.profitQuotaMonitorText == null || __instance.currentLevel == null) return;
            if (Time.realtimeSinceStartup - lastCount > 3f) Count();

            string left = L.T("QUOTE", "QUOTA") + $" {Deadline(t)}:\n  ${t.profitQuota}\n" + L.T("<size=90%>IM SCHIFF:</size>", "<size=90%>IN SHIP:</size>") + $"\n  ${shipScrap}";
            string right;
            if (__instance.inShipPhase)
            {
                if (term == null) term = UnityEngine.Object.FindObjectOfType<Terminal>();
                int credits = term != null ? term.groupCredits : 0;
                right = L.T("GESAMT:", "TOTAL:") + $"\n  ${__instance.gameStats.scrapValueCollected + shipScrap}\nCREDITS:\n  ${credits}";
                collected = 0;
            }
            else if (!__instance.currentLevel.planetHasTime)
                right = L.T("VERKAUFT:", "SOLD:") + $"\n  ${t.quotaFulfilled}\n<size=80%>ÜBERSTUNDEN:</size>\n  ${Overtime(t)}";
            else
            {
                int avail = RoundManager.Instance != null ? (int)RoundManager.Instance.totalScrapValueInLevel : 0;
                right = L.T($"<size=80%>GESAMMELT:</size>\n  ${collected}\n<size=80%>AUF DEM MOND:</size>\n  ${avail}", $"<size=80%>COLLECTED:</size>\n  ${collected}\n<size=80%>ON THE MOON:</size>\n  ${avail}");
            }
            if (!fitted) Fit(__instance);
            Extra(__instance, t);
            if (__instance.deadlineMonitorText.text != left) __instance.deadlineMonitorText.text = left;
            if (__instance.profitQuotaMonitorText.text != right) __instance.profitQuotaMonitorText.text = right;
        }
    }
}

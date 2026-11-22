// 0.69.9: die übrigen kleinen Monitore an der Monitorwand mitbenutzen.
// Die freien Bildschirme sind im Modell "MonitorWall/Cube" ein gemeinsamer Teil mit dem Material "BlackScreen".
// Wir suchen dessen einzelne Flächen (zusammenhängende Dreiecke) und legen auf jede eine eigene kleine Anzeige
// im selben Stil wie die zwei Vanilla-Monitore (blauer Hintergrund, grüne Schrift). Rein lokal.

using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Gameplay.Info
{
    internal static class ShipScreensExtra
    {
        internal sealed class Screen { public Vector3 Center, Normal, Up, Right; public float W, H; public TextMeshProUGUI Text; }
        internal static readonly List<Screen> Screens = new List<Screen>();
        private static bool tried;

        internal static void Reset() { tried = false; Screens.Clear(); Roots.Clear(); shownState = true; }

        // 0.72.1 (bei einem Mitspieler als Gast): alle gebauten Zusatz-Anzeigen, damit sie ohne Bordcomputer (SCH-8) wieder verschwinden
        internal static readonly List<GameObject> Roots = new List<GameObject>();
        private static bool shownState = true;
        internal static void SetVisible(bool on)
        {
            if (shownState == on) return;
            shownState = on;
            foreach (var r in Roots) if (r != null) r.SetActive(on);
        }

        internal static void Ensure(StartOfRound sor)
        {
            if (tried) return;
            tried = true;
            try { Build(sor); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Schiffsmonitore: weitere Bildschirme nicht gefunden: " + e.Message); Screens.Clear(); }
        }

        internal static BepInEx.Configuration.ConfigEntry<float> rowGap, sideAngle, topTilt, topFwd;

        // 0.69.10: Das Monitor-Modell ist nicht lesbar (Test 0699). Darum werden die zwei Vanilla-Anzeigen (Canvas mit BG +
        // HeaderText) kopiert: obere Reihe = gleiche Ebene, um "rowGap" nach oben; rechte Gruppe = ganze Canvas um
        // "sideAngle" gedreht und auf den Außenkamera-Bildschirm (Material ShipScreen1Mat) gesetzt.
        private static void Build(StartOfRound sor)
        {
            if (rowGap == null)
            {
                var c = LethalFlowPlugin.Cfg;
                rowGap = c.Bind("Schiffsmonitore", "Obere Reihe Abstand", 430f, "Feinjustierung: wie weit die obere Monitorreihe über der unteren liegt (Canvas-Einheiten).");
                sideAngle = c.Bind("Schiffsmonitore", "Rechte Gruppe Winkel (Grad)", 30f, "Feinjustierung: Winkel der rechten Monitorgruppe gegenüber der linken (Grad). Test 06910: 30 passt.");
                topTilt = c.Bind("Schiffsmonitore", "Obere Reihe Neigung (Grad)", -20f, "Feinjustierung: zusätzliche Neigung der oberen Reihe (Grad, um die waagerechte Achse; Vorzeichen probieren).");
                topFwd = c.Bind("Schiffsmonitore", "Obere Reihe vor", 40f, "Feinjustierung: wie weit die obere Reihe Richtung Raum nach vorn kommt (Canvas-Einheiten).");
            }
            var cv = sor.upperMonitorsCanvas;
            var mc = cv != null ? cv.transform.Find("MainContainer") : null;
            if (mc == null) { LethalFlowPlugin.Log.LogWarning("Schiffsmonitore: Vanilla-Anzeige fehlt."); return; }
            var bg = mc.Find("BG"); var bg1 = mc.Find("BG (1)"); var ht = mc.Find("HeaderText"); var ht1 = mc.Find("HeaderText (1)");
            if (bg == null || bg1 == null || ht == null || ht1 == null) { LethalFlowPlugin.Log.LogWarning("Schiffsmonitore: BG/HeaderText fehlen."); return; }
            float dy = rowGap.Value;

            // rechte Gruppe: Außenkamera-Bildschirm suchen
            var cube = GameObject.Find("Environment/HangarShip/ShipModels2b/MonitorWall/Cube");
            var mr = cube != null ? cube.GetComponent<MeshRenderer>() : null; var mf = cube != null ? cube.GetComponent<MeshFilter>() : null;
            Vector3? cam = null;
            if (mr != null && mf != null && mf.sharedMesh != null)
            {
                var mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length && i < mf.sharedMesh.subMeshCount; i++)
                    if (mats[i] != null && mats[i].name.StartsWith("ShipScreen1Mat")) cam = cube.transform.TransformPoint(mf.sharedMesh.GetSubMesh(i).bounds.center);
            }
            if (cam.HasValue)
            {
                var clone = Object.Instantiate(cv, cv.transform.parent, true);
                clone.name = "LethalFlow Monitore rechts";
                Roots.Add(clone.gameObject);
                clone.transform.rotation = Quaternion.AngleAxis(sideAngle.Value, Vector3.up) * cv.transform.rotation;
                var cmc = clone.transform.Find("MainContainer");
                var cbg = cmc.Find("BG"); var cbg1 = cmc.Find("BG (1)"); var cht = cmc.Find("HeaderText"); var cht1 = cmc.Find("HeaderText (1)");
                Vector3 room = sor.shipInnerRoomBounds != null ? sor.shipInnerRoomBounds.bounds.center : sor.elevatorTransform.position;
                Vector3 toRoom = Vector3.ProjectOnPlane(room - cam.Value, Vector3.up).normalized;
                // Kopie so verschieben, dass ihr linker Platz genau vor dem Außenkamera-Bildschirm liegt
                Vector3 target = cam.Value + toRoom * 0.03f;
                clone.transform.position += target - cbg.position;
                cbg.gameObject.SetActive(false); cht.gameObject.SetActive(false);   // Außenkamera bleibt sichtbar
                Add(Copy(cbg, cht, cmc, dy, true));
                Add(Copy(cbg1, cht1, cmc, dy));
                Add(cht1.GetComponent<TextMeshProUGUI>());          // rechter Platz der mittleren Reihe
                LethalFlowPlugin.Log.LogInfo($"Schiffsmonitore: rechte Gruppe bei {cam.Value}, Winkel {sideAngle.Value}.");
            }
            else LethalFlowPlugin.Log.LogWarning("Schiffsmonitore: Außenkamera-Bildschirm nicht gefunden, nur obere linke Reihe.");
            // linke Gruppe, obere Reihe (erst nach dem Kopieren der Canvas, sonst wären sie doppelt drin); vorne in die Liste
            var right = new System.Collections.Generic.List<Screen>(Screens); Screens.Clear();
            Add(Copy(bg, ht, mc, dy));
            Add(Copy(bg1, ht1, mc, dy));
            Screens.AddRange(right);
            LethalFlowPlugin.Log.LogInfo($"Schiffsmonitore: {Screens.Count} weitere Bildschirme belegt (Abstand {dy}).");
        }

        private static TextMeshProUGUI Copy(Transform bg, Transform ht, Transform parent, float dy, bool activate = false)
        {
            var b = Object.Instantiate(bg.gameObject, parent, false); b.name = "LF " + bg.name;
            var h = Object.Instantiate(ht.gameObject, parent, false); h.name = "LF " + ht.name;
            if (parent.GetComponentInParent<Canvas>() == null || !parent.GetComponentInParent<Canvas>().name.StartsWith("LethalFlow")) { Roots.Add(b); Roots.Add(h); }
            // 0.69.11: obere Reihe ist oben stärker zum Raum geneigt (Test 06910) -> extra Neigung + nach vorn (lokal -z = zum Raum)
            float fwd = topFwd != null ? topFwd.Value : 0f, tilt = topTilt != null ? topTilt.Value : 0f;
            b.transform.localPosition = bg.localPosition + new Vector3(0f, dy, -fwd);
            h.transform.localPosition = ht.localPosition + new Vector3(0f, dy, -fwd);
            b.transform.localRotation = bg.localRotation * Quaternion.Euler(tilt, 0f, 0f);
            h.transform.localRotation = ht.localRotation * Quaternion.Euler(tilt, 0f, 0f);
            if (activate) { b.SetActive(true); h.SetActive(true); }
            return h.GetComponent<TextMeshProUGUI>();
        }

        private static void Add(TextMeshProUGUI tx)
        {
            if (tx == null) return;
            tx.enableWordWrapping = false; tx.overflowMode = TextOverflowModes.Overflow;
            tx.enableAutoSizing = true; tx.fontSizeMax = Mathf.Max(20f, tx.fontSize); tx.fontSizeMin = Mathf.Max(4f, tx.fontSizeMax * 0.45f);
            tx.text = "";
            Screens.Add(new Screen { Text = tx });
        }

        internal static void Set(int i, string text)
        {
            if (i < 0 || i >= Screens.Count || Screens[i].Text == null) return;
            if (Screens[i].Text.text != text) Screens[i].Text.text = text;
        }
    }
}

// Drohne auf der Radarkarte (09.11.2026)
//
// Die Drohne ist ein eigenes Ziel auf der Radarkarte im Schiff, genau wie ein Spieler: mit dem Knopf "Umschalten"
// (oder Terminal "switch Drohne") auswählbar, Name "Drohne" unter der Karte, Punkt + Richtungspfeil (Kopie des
// Spieler-Radarpunkts), Pfeil zum Schiff wie bei Spielern. Ist sie ausgewählt, zeigt der rechte Bildschirm ihre Sicht
// (DroneView, auch gelandet) und die kleine Kopf-Kamera der Karte schaut durch die Drohnenkamera.
//
// Technik:
//  - Vanilla AddTransformAsTargetToRadar verlangt ein NetworkObject → wir hängen den Eintrag direkt an radarTargets an
//    (isNonPlayer = true, wie der Radar-Booster; Flash/Ping prüfen auf RadarBoosterItem und tun dann nichts).
//  - Das Radarziel ist ein eigener Punkt am Boden unter der Drohne (Strahl nach unten), damit die Karte wie bei einem
//    Spieler den Boden zeigt und nicht 9 m Luft über dem Dach. Im All (kein Boden) auf Höhe des Schiffsbodens.
//  - SyncOrderOfRadarBoostersInList sortiert Vanilla nach NetworkObjectId → würde an unserem Eintrag abstürzen.
//    Ersatz: gleiche Sortierung, Drohne bekommt den Schlüssel ulong.MaxValue (immer hinten). Zwei Radarkarten
//    (TwoRadar) bekommt die sortierte Liste über seinen eigenen Weg (ApplySortedTargets).
//
// Mehrspieler: Ziel-Wechsel laufen im Spiel über die Ziel-NUMMER. Darum registriert jeder PC die Drohne gleich
// (unabhängig von der lokalen Einstellung "Sichtbar") und immer hinten in der Liste. Kein eigenes Netzwerk.

using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class DroneRadar
    {
        internal const string Name = "Drohne";
        private static Transform point;          // Radarziel (Boden unter der Drohne)
        private static ManualCameraRenderer map;  // wo es registriert ist
        private static bool dotBuilt, logged;
        private static float nextCheck;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            var t = typeof(DroneRadar);
            h.Patch(AccessTools.Method(typeof(ManualCameraRenderer), "SyncOrderOfRadarBoostersInList"), prefix: new HarmonyMethod(t, nameof(BeforeSyncOrder)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(ManualCameraRenderer), "LateUpdate"), postfix: new HarmonyMethod(t, nameof(AfterLateUpdate)));
        }

        internal static bool IsDrone(Transform t) => t != null && point != null && t == point;

        // Ist die Drohne auf der Schiffs-Radarkarte gerade ausgewählt?
        internal static bool Selected(StartOfRound sor)
        {
            var m = sor != null ? sor.mapScreen : null;
            if (m == null || point == null || m.radarTargets == null) return false;
            int i = m.targetTransformIndex;
            return i >= 0 && i < m.radarTargets.Count && m.radarTargets[i] != null && m.radarTargets[i].transform == point;
        }

        // Jedes Frame von DroneBodyRunner: Radarpunkt nachführen, bei Bedarf registrieren.
        internal static void Tick(StartOfRound sor, Vector3 dronePos, Quaternion droneLook)
        {
            var m = sor.mapScreen;
            if (m == null || m.radarTargets == null) return;
            if (point == null)
            {
                var go = new GameObject("LethalFlow Drohne Radar");
                Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                point = go.transform;
                dotBuilt = false;
            }
            if (!point.gameObject.activeSelf) point.gameObject.SetActive(true);

            // Boden unter der Drohne
            Transform ship = sor.elevatorTransform;
            Vector3 up = ship.up;
            Vector3 p = dronePos;
            // 0.44.1 (Testmeldung): Strahl traf oft das Schiffsdach → Punkt 7 m über dem Boden, außerhalb des Höhenbereichs
            // der Karte (Punkt unsichtbar bei Spielern am Schiff, mit Drohnenziel kein Schiff zu sehen). Schiffsteile überspringen.
            float best = float.MaxValue;
            // 0.44.2: Test 0.44.1: Boden unter dem Schiff liegt 1,6 m unter dem Schiffsboden → Punkt wurde vom Schiffsboden
            // auf der Karte verdeckt. Über dem Schiff (waagerecht innerhalb shipBounds) daher auf Schiffsboden-Höhe.
            var sb = sor.shipBounds != null ? sor.shipBounds.bounds : default;
            bool overShip = sor.shipBounds != null && sb.Contains(new Vector3(dronePos.x, sb.center.y, dronePos.z));
            if (overShip) best = 0f;
            if (!overShip) foreach (var h in Physics.RaycastAll(dronePos, -up, 80f, sor.collidersAndRoomMask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || h.collider.transform.IsChildOf(ship)) continue;
                if (sor.shipBounds != null && sor.shipBounds.bounds.Contains(h.point)) continue;   // Dach, Fenster-Mod, Laufsteg
                if (h.distance < best) { best = h.distance; p = h.point + up * 0.06f; }
            }
            if (overShip || best == float.MaxValue)
                p = dronePos - up * Vector3.Dot(dronePos - ship.position, up);   // Schiffsboden-Höhe
            Vector3 fwd = Vector3.ProjectOnPlane(droneLook * Vector3.forward, up);
            if (fwd.sqrMagnitude < 0.001f) fwd = ship.forward;
            point.SetPositionAndRotation(p, Quaternion.LookRotation(fwd, up));

            if (!dotBuilt) BuildDot(sor);
            KeepOrange();

            // Registrieren (neue Szene / neue Karte / jemand hat die Liste neu gebaut). Liste nur selten durchsuchen.
            if (map != m || Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + 1f;
                if (!m.radarTargets.Any(x => x != null && x.transform == point))
                {
                    m.radarTargets.Add(new TransformAndName(point, Name, true));
                    if (!logged) { logged = true; LethalFlowPlugin.Log.LogInfo($"Drohne: auf der Radarkarte als Ziel {m.radarTargets.Count - 1} ({m.radarTargets.Count} Ziele)."); }
                }
                map = m;
            }
        }

        // Keine Drohne (kein Skill, Hauptmenü, Laden): Ziel austragen und Punkt ausblenden.
        internal static void Untrack()
        {
            // Den Punkt selbst auch ausblenden: Er wird oft gebaut, bevor der Skill-Tree vom Host da ist, und blieb dann
            // ohne Drohnen-Skill als stehendes Symbol auf Schiffskarte und Jarvis-Karte.
            if (point != null && point.gameObject.activeSelf) point.gameObject.SetActive(false);
            if (map == null) return;
            var m = map;
            map = null;
            if (m != null && point != null && m.radarTargets != null && m.radarTargets.Any(x => x != null && x.transform == point))
                m.RemoveTargetFromRadar(point);
        }

        // Punkt + Richtungspfeil: Kopie vom Radarpunkt des ersten Spielers (gleiche Größe, Farbe, Ebene).
        private static void BuildDot(StartOfRound sor)
        {
            if (sor.allPlayerScripts == null || sor.allPlayerScripts.Length == 0 || sor.allPlayerScripts[0] == null) return;
            var pl = sor.allPlayerScripts[0];
            Transform pt = pl.transform;
            var parts = new List<Transform>();
            if (pl.mapRadarDotAnimator != null) parts.Add(pl.mapRadarDotAnimator.transform);
            if (pl.mapRadarDirectionIndicator != null)
            {
                var ind = pl.mapRadarDirectionIndicator.transform;
                if (parts.Count == 0 || !ind.IsChildOf(parts[0])) parts.Add(ind);
            }
            if (parts.Count == 0) { dotBuilt = true; LethalFlowPlugin.Log.LogWarning("Drohne: kein Spieler-Radarpunkt gefunden."); return; }

            foreach (var src in parts)
            {
                var copy = Object.Instantiate(src.gameObject, point, false);
                copy.name = "Drohne " + src.name;
                // Nur Optik behalten (keine Netzwerk- oder Spielskripte)
                foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
                foreach (var col in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
                copy.transform.localPosition = pt.InverseTransformPoint(src.position);
                copy.transform.localRotation = Quaternion.Inverse(pt.rotation) * src.rotation;
                copy.transform.localScale = src.lossyScale;
                copy.SetActive(true);
                // 0.44.2: Der Animator des Punkts setzt die Farbe jedes Frame zurück (Test 0.44.1: Punkt blieb blau) → aus.
                foreach (var an in copy.GetComponentsInChildren<Animator>(true)) an.enabled = false;
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) { r.enabled = true; Orange(r); dotRenderers.Add(r); }
            }
            dotBuilt = true;
            LethalFlowPlugin.Log.LogInfo($"Drohne: Radarpunkt gebaut ({string.Join(", ", parts.ConvertAll(x => x.name + " L" + x.gameObject.layer))}).");
        }

        // 0.44.1: Punkt und Pfeil orange statt blau, damit man sieht, dass es kein Spieler ist.
        // Eigene Material-Kopien, Helligkeit und Alpha bleiben wie beim Original.
        private static readonly Color OrangeCol = new Color(0.1f, 1f, 0.25f);   // 0.77.8: grün statt orange
        private static readonly List<Renderer> dotRenderers = new List<Renderer>();
        private static MaterialPropertyBlock orangeBlock;

        // Zusätzlich als PropertyBlock (falls doch etwas die Farbe überschreibt), einmal pro Frame nach den Animationen.
        private static void KeepOrange()
        {
            if (dotRenderers.Count == 0) return;
            if (orangeBlock == null)
            {
                orangeBlock = new MaterialPropertyBlock();
                foreach (var prop in new[] { "_UnlitColor", "_BaseColor", "_Color", "_TintColor" }) orangeBlock.SetColor(prop, OrangeCol);
            }
            foreach (var r in dotRenderers) if (r != null) r.SetPropertyBlock(orangeBlock);
        }
        private static void Orange(Renderer r)
        {
            var mats = r.materials;   // Kopien, nur für die Drohne
            foreach (var m in mats)
            {
                if (m == null) continue;
                foreach (var prop in new[] { "_UnlitColor", "_BaseColor", "_Color", "_EmissiveColor", "_TintColor" })
                {
                    if (!m.HasProperty(prop)) continue;
                    var c = m.GetColor(prop);
                    float lum = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    if (lum <= 0.0001f) continue;
                    m.SetColor(prop, new Color(OrangeCol.r * lum, OrangeCol.g * lum, OrangeCol.b * lum, c.a));
                }
            }
            r.materials = mats;
        }

        // ---------- Patches ----------

        // Vanilla: radarTargets.OrderBy(NetworkObjectId) → NullReference bei der Drohne. Nur eingreifen, wenn sie drin ist.
        private static bool BeforeSyncOrder(ManualCameraRenderer __instance)
        {
            var list = __instance.radarTargets;
            if (point == null || list == null || !list.Any(x => x != null && x.transform == point)) return true;
            var sorted = list.OrderBy(Key).ToList();
            if (TwoRadar.TwoRadar.TerminalMapRenderer != null)
            {
                TwoRadar.PatchManualCameraRenderer.ApplySortedTargets(__instance, sorted);
            }
            else
            {
                Transform cur = __instance.targetTransformIndex >= 0 && __instance.targetTransformIndex < list.Count && list[__instance.targetTransformIndex] != null
                    ? list[__instance.targetTransformIndex].transform : null;
                __instance.radarTargets = sorted;
                int idx = sorted.FindIndex(x => x != null && x.transform == cur);
                if (idx >= 0) __instance.targetTransformIndex = idx;
            }
            return false;
        }

        private static ulong Key(TransformAndName x)
        {
            if (x == null || x.transform == null) return ulong.MaxValue;
            var no = x.transform.GetComponent<NetworkObject>();
            return no != null ? no.NetworkObjectId : ulong.MaxValue;
        }

        // Kleine Kopf-Kamera der Karte: Vanilla setzt sie bei Nicht-Spielern wie beim Radar-Booster (1,5 m über dem Ziel).
        // Bei der Drohne: genau in die Drohnenkamera.
        private static void AfterLateUpdate(ManualCameraRenderer __instance)
        {
            var hc = __instance.headMountedCam;
            if (hc == null || !__instance.enableHeadMountedCam || !DroneBody.HasPose) return;
            int i = __instance.targetTransformIndex;
            var list = __instance.radarTargets;
            if (list == null || i < 0 || i >= list.Count || list[i] == null || list[i].transform != point) return;
            hc.transform.SetPositionAndRotation(DroneBody.Pos, DroneBody.Look);
            DroneBody.HideFrom.Add(hc);
        }
    }
}

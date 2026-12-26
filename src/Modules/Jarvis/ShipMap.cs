// Karte des Schiffsmonitors für die Jarvis-Anzeige: eine eigene kleine Kamera, die immer dem eigenen Spieler folgt.
// Sie übernimmt Blick, Ebenen und Einstellungen der Radarkamera, der Monitor im Schiff bleibt davon unberührt.
// Monster, Schrott, Schlüssel, Minen, Geschütze und die Punkte der Spieler sind nur für diese Kamera ausgeblendet
// (forceRenderingOff zwischen Beginn und Ende ihres Bildes). Was der Skill erlaubt, zeichnet SonarView darüber.

using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Modules.Ship;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LethalFlow.Modules.Jarvis
{
    internal enum MapLook { Schiffskarte, Linien }

    internal static class ShipMap
    {
        internal const float Slack = 1.6f;                 // so viele Meter ist das Bild größer als der Ausschnitt, damit man es dazwischen verschieben kann
        private const float Moved = 0.8f, MinStep = 1f / 15f, MaxStep = 0.5f;

        private static Camera cam, source;
        private static RenderTexture rt;
        private static float last = -999f, nextScan, nextFind, nextCave;
        private static bool hooked, hiding, caves, logged;
        private static Vector2 shownHalf;
        private static GameObject contour;

        // nur für diese Kamera unsichtbar
        private static readonly List<Renderer> hide = new List<Renderer>(), off = new List<Renderer>();
        private static readonly HashSet<EnemyAI> known = new HashSet<EnemyAI>();
        private static int icons = -1;

        internal static Texture Picture => rt;
        /// <summary>Mitte des letzten Bildes.</summary>
        internal static Vector3 Centre { get; private set; }

        /// <summary>Gibt es hier ein Bild? In den Höhlen der Mine zeigt auch der Monitor nur „Signal verloren“.</summary>
        internal static bool Usable(PlayerControllerB me, bool drone)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.mapScreen == null || sor.mapScreen.mapCamera == null || !(sor.shipHasLanded || sor.shipIsLeaving)) return false;
            return drone || !InCaves(me);
        }

        private static bool InCaves(PlayerControllerB me)
        {
            if (Time.unscaledTime < nextCave) return caves;
            nextCave = Time.unscaledTime + 0.5f;
            var rm = RoundManager.Instance; var p = me.transform.position;
            if (!me.isInsideFactory || rm == null || rm.currentDungeonType != 4 || rm.allCaveNodes == null) return caves = false;
            if (!caves && !(Physics.Raycast(p + Vector3.up * 0.25f, Vector3.down, out var hit, 4f, 256, QueryTriggerInteraction.Ignore) && hit.collider.CompareTag("Rock"))) return false;
            foreach (var n in rm.allCaveNodes) if (n != null && (n.transform.position - p).sqrMagnitude < 64f) return caves = true;
            return caves = false;
        }

        /// <summary>Kamera nachführen. Das Bild steht still, darum wird nur nach etwas Weg oder nach einer halben Sekunde neu gerendert.</summary>
        /// <param name="half">halbe Größe des Bildes in Metern, mit Rand</param>
        /// <param name="size">Größe der Textur</param>
        internal static void Tick(Vector3 centre, Vector2 half, Vector2Int size, bool shipRoom, bool outside)
        {
            var map = StartOfRound.Instance.mapScreen;
            if (cam == null || source != map.mapCamera) Build(map.mapCamera);
            if (rt == null || rt.width != size.x || rt.height != size.y)
            {
                if (rt != null) { cam.targetTexture = null; rt.Release(); Object.Destroy(rt); }
                rt = new RenderTexture(size.x, size.y, 24, map.mapCamera.targetTexture != null ? map.mapCamera.targetTexture.format : RenderTextureFormat.ARGB32) { name = "LethalFlow Minimap", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                rt.Create(); cam.targetTexture = rt; last = -999f;
            }
            float now = Time.unscaledTime, age = now - last;
            if (cam.enabled) cam.enabled = false;   // falls das letzte Bild nicht gerendert wurde
            float dx = centre.x - Centre.x, dz = centre.z - Centre.z;
            if (half == shownHalf && age < MaxStep && (age < MinStep || dx * dx + dz * dz < Moved * Moved && Mathf.Abs(centre.y - Centre.y) < 0.4f)) return;

            last = now; Centre = centre; shownHalf = half;
            // Schnittebenen wie ManualCameraRenderer.MapCameraFocusOnPosition
            cam.nearClipPlane = shipRoom ? -0.96f : outside ? map.cameraNearPlane - 18f : map.cameraNearPlane;
            cam.farClipPlane = shipRoom ? 7.52f : outside ? map.cameraFarPlane + 18f : map.cameraFarPlane;
            cam.orthographicSize = half.y;
            cam.aspect = half.x / half.y;
            cam.transform.SetPositionAndRotation(centre + Vector3.up * (3.636f + 0.06f), map.mapCamera.transform.rotation);
            // Höhenlinien: das Spiel führt sie nur nach, solange der Monitor im Schiff läuft
            if (outside && !map.mapCamera.enabled)
            {
                if (contour == null) contour = map.contourMap != null ? map.contourMap : GameObject.FindGameObjectWithTag("TerrainContourMap");
                if (contour != null)
                {
                    contour.SetActive(true);
                    var p = contour.transform.position; contour.transform.position = new Vector3(p.x, centre.y - 1.5f, p.z);
                }
            }
            Scan();
            cam.enabled = true;   // genau ein Bild, Ended schaltet wieder ab
        }

        /// <summary>Karte wird nicht mehr gebraucht (Orbit, andere Darstellung).</summary>
        internal static void Stop()
        {
            if (last < 0f) return;
            last = -999f; nextScan = nextFind = nextCave = 0f; caves = false; icons = -1;
            hide.Clear(); known.Clear();
            if (cam != null) cam.enabled = false;
        }

        private static void Build(Camera src)
        {
            if (cam != null) Object.Destroy(cam.gameObject);
            var go = new GameObject("LethalFlow Minimap-Kamera");
            cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.CopyFrom(src);
            cam.enabled = false;
            var data = go.AddComponent<HDAdditionalCameraData>();
            var srcData = src.GetComponent<HDAdditionalCameraData>();
            if (srcData != null) srcData.CopyTo(data);
            data.hasPersistentHistory = true;   // sonst fängt die Belichtung bei jedem Bild von vorn an
            data.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
            DroneRunner.Lean(data);
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.LensDistortion] = true;
            data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.LensDistortion, false);
            foreach (var layer in new[] { "Player", "Props", "Enemies", "EnemiesNotRendered" }) { int l = LayerMask.NameToLayer(layer); if (l >= 0) cam.cullingMask &= ~(1 << l); }
            cam.depth = -50f;                   // vor der Anzeige, damit Bild und Verschiebung zusammenpassen
            cam.targetTexture = rt;
            source = src; last = -999f;
            if (!hooked) { hooked = true; RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += Ended; }
            if (logged) return;
            logged = true;
            var seen = new List<string>(); for (int i = 0; i < 32; i++) if ((cam.cullingMask & 1 << i) != 0) seen.Add(LayerMask.LayerToName(i));
            LethalFlowPlugin.Log.LogInfo($"[Minimap] Kamera bereit: Ebenen {string.Join(", ", seen)}; Original Größe {src.orthographicSize:0.#}, Lichter an der Kamera {src.GetComponentsInChildren<Light>(true).Length}, Volumes {src.GetComponentsInChildren<Volume>(true).Length}.");
        }

        // ---------- Ausblenden ----------
        private static void Scan()
        {
            float now = Time.unscaledTime; var rm = RoundManager.Instance; var sor = StartOfRound.Instance;
            if (rm == null) return;
            var props = rm.mapPropsContainer != null ? rm.mapPropsContainer.transform : null;
            int count = props != null ? props.childCount : 0;
            bool fresh = count != icons;
            foreach (var e in rm.SpawnedEnemies) if (e != null && !known.Contains(e)) { fresh = true; break; }
            if (!fresh && now < nextScan) return;
            nextScan = now + 1f; icons = count;
            hide.Clear(); known.Clear();

            foreach (var e in rm.SpawnedEnemies) if (e != null && known.Add(e)) Add(e.gameObject);
            if (now >= nextFind) { nextFind = now + 1f; found = Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None); }   // auch Monster, die nicht in der Liste stehen
            foreach (var e in found) if (e != null && known.Add(e)) Add(e.gameObject);

            if (props != null)
            {
                string item = Name(sor.itemRadarIconPrefab), key = Name(sor.keyRadarIconPrefab);
                for (int i = 0; i < count; i++) { var c = props.GetChild(i); string n = c.name; if (n == item || n == key || n.StartsWith("SpikeRoofTrap")) Add(c.gameObject); }
            }
            foreach (var m in SonarLevel.Mines) if (m != null) Add(Whole(m));
            foreach (var t in SonarLevel.Turrets) if (t != null) Add(Whole(t));
            foreach (var p in sor.allPlayerScripts)
            {
                if (p == null) continue;
                if (p.mapRadarDotAnimator != null) Add(p.mapRadarDotAnimator.gameObject);
                if (p.mapRadarDirectionIndicator != null) Add(p.mapRadarDirectionIndicator.gameObject);
            }
            // „Zwei Radarkarten“ blendet die Linie zum Ausgang schon je Kamera aus
            if (!LethalFlow.Modules.Ship.TwoRadar.TwoRadar.Active && sor.mapScreen.lineFromRadarTargetToExit != null) hide.Add(sor.mapScreen.lineFromRadarTargetToExit);
        }

        private static EnemyAI[] found = new EnemyAI[0];
        private static readonly List<Renderer> part = new List<Renderer>();
        private static string Name(GameObject prefab) => prefab != null ? prefab.name + "(Clone)" : "-";

        /// <summary>Das ganze Gerät: das Skript sitzt oft nur auf einem Teil davon.</summary>
        private static GameObject Whole(Component c) { var no = c.GetComponentInParent<NetworkObject>(); return no != null ? no.gameObject : c.gameObject; }

        private static void Add(GameObject go)
        {
            go.GetComponentsInChildren(true, part);
            foreach (var r in part) if ((cam.cullingMask & 1 << r.gameObject.layer) != 0) hide.Add(r);
            part.Clear();
        }

        // HDRP sammelt erst alle Kameras ein und rendert danach. Darum muss vor jeder anderen Kamera wieder alles sichtbar sein.
        private static void Begin(ScriptableRenderContext ctx, Camera c)
        {
            if (c != cam) { if (hiding) Show(); return; }
            if (hiding) return;
            hiding = true;
            foreach (var r in hide) if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; off.Add(r); }
        }

        private static void Ended(ScriptableRenderContext ctx, Camera c)
        {
            if (hiding) Show();
            if (cam != null && c == cam) cam.enabled = false;
        }

        private static void Show()
        {
            hiding = false;
            foreach (var r in off) if (r != null) r.forceRenderingOff = false;
            off.Clear();
        }
    }
}

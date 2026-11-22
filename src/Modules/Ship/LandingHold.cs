// Kein verfrühter Mond (eigener Code, 0.66 15.11.).
// Befund: Nach dem Hebel lädt das Spiel die Mond-Szene, das Schiff wartet dann noch im "Orbit" (inShipPhase), bis alle
// geladen haben ("Waiting for crew..."). In dieser Zeit sind Gelände, Mond-Himmel, Mond-Nebel und Mond-Sonne schon da:
// Drohnenbild und Fenster sahen aus, als stünde das Schiff schon auf dem Boden. Erst openingDoorsSequence setzt
// inShipPhase = false und startet den Landeanflug (Animation "OpenShip").
// Lösung: Solange gewartet wird, sind die Renderer, Gelände, Lichter, Volumes und Nebel der Mond-Szene aus, der Weltraum-Himmel
// bleibt an und der Planet bleibt sichtbar. Beim Start des Landeanflugs wird genau das wieder eingeschaltet, was wir
// ausgeschaltet haben. Nur lokal (jeder PC für sich), kein Netzwerk.

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class LandingHold
    {
        private static ConfigEntry<bool> on, keepPlanet;
        private static readonly List<Renderer> rends = new List<Renderer>();
        private static readonly List<Light> lights = new List<Light>();
        private static readonly List<Behaviour> behaviours = new List<Behaviour>();   // Volume, LocalVolumetricFog
        private static readonly List<Terrain> terrains = new List<Terrain>();
        private static Scene hidden;
        private static bool planetForced;
        private static StartMatchLever lever;

        /// <summary>Schiff wartet nach dem Hebel noch im All (für Fenster-Himmel, Weltraum-Himmel usw.).</summary>
        internal static bool Active { get; private set; }

        internal static void Install()
        {
            const string S = "Landeanflug";
            var c = LethalFlowPlugin.Cfg;
            on = c.Bind(S, "Mond erst beim Landeanflug zeigen", true, "Solange nach dem Hebel noch auf die Crew gewartet wird, bleibt draußen das All (Fenster, Drohnenbild). Der Mond erscheint erst, wenn das Schiff wirklich landet.");
            keepPlanet = c.Bind(S, "Planet bis zum Landeanflug zeigen", true, "Der Planet bleibt beim Warten sichtbar (das Spiel blendet ihn sonst schon beim Laden aus).");
            LethalFlowPlugin.H.Patch(HarmonyLib.AccessTools.Method(typeof(StartOfRound), "LateUpdate"), postfix: new HarmonyLib.HarmonyMethod(typeof(LandingHold), nameof(AfterLateUpdate)));
            Net.Messages.OnReset += () => { Release("Verbindung beendet"); lever = null; };
        }

        public static void AfterLateUpdate(StartOfRound __instance)
        {
            try { Tick(__instance); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Landeanflug: " + e); Release("Fehler"); }
        }

        private static void Tick(StartOfRound sor)
        {
            if (lever == null) lever = Object.FindObjectOfType<StartMatchLever>();
            bool waiting = on.Value && sor.inShipPhase && !sor.shipDoorsEnabled && sor.currentLevel != null
                           && (sor.beganLoadingNewLevel || (lever != null && lever.leverHasBeenPulled));
            if (!waiting) { if (Active) Release("Landeanflug beginnt"); return; }
            if (!Active)
            {
                Active = true;
                LethalFlowPlugin.Log.LogInfo("Landeanflug: Hebel gezogen, draußen bleibt das All bis zum Landeanflug.");
                ShipWindows.RecheckSky();
            }
            // Planet sichtbar halten (Vanilla blendet ihn bei SceneManager_OnLoad aus)
            if (keepPlanet.Value && sor.currentPlanetPrefab != null && !sor.currentPlanetPrefab.activeSelf)
            {
                sor.currentPlanetPrefab.SetActive(true);
                planetForced = true;
            }
            // Mond-Szene ausblenden, sobald sie geladen ist (einmal pro Szene)
            var scene = SceneManager.GetSceneByName(sor.currentLevel.sceneName);
            if (scene.IsValid() && scene.isLoaded && scene != hidden) Hide(scene);
        }

        private static void Hide(Scene scene)
        {
            hidden = scene;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (r != null && r.enabled) { r.enabled = false; rends.Add(r); }
                foreach (var l in root.GetComponentsInChildren<Light>(true)) if (l != null && l.enabled) { l.enabled = false; lights.Add(l); }
                foreach (var v in root.GetComponentsInChildren<Volume>(true)) if (v != null && v.enabled) { v.enabled = false; behaviours.Add(v); }
                foreach (var f in root.GetComponentsInChildren<LocalVolumetricFog>(true)) if (f != null && f.enabled) { f.enabled = false; behaviours.Add(f); }
                foreach (var t in root.GetComponentsInChildren<Terrain>(true)) if (t != null && (t.drawHeightmap || t.drawTreesAndFoliage)) { t.drawHeightmap = false; t.drawTreesAndFoliage = false; terrains.Add(t); }
            }
            ShipWindows.RecheckSky();
            LethalFlowPlugin.Log.LogInfo($"Landeanflug: Mond-Szene {scene.name} ausgeblendet ({rends.Count} Renderer, {lights.Count} Lichter, {behaviours.Count} Volumes/Nebel, {terrains.Count} Gelände, {sw.ElapsedMilliseconds} ms).");
        }

        private static void Release(string why)
        {
            if (!Active && rends.Count == 0 && lights.Count == 0 && behaviours.Count == 0 && terrains.Count == 0) return;
            int n = rends.Count;
            foreach (var r in rends) if (r != null) r.enabled = true;
            foreach (var l in lights) if (l != null) l.enabled = true;
            foreach (var b in behaviours) if (b != null) b.enabled = true;
            foreach (var t in terrains) if (t != null) { t.drawHeightmap = true; t.drawTreesAndFoliage = true; }
            rends.Clear(); lights.Clear(); behaviours.Clear(); terrains.Clear();
            hidden = default;
            var sor = StartOfRound.Instance;
            if (planetForced && sor != null && sor.currentPlanetPrefab != null && !sor.inShipPhase) sor.currentPlanetPrefab.SetActive(false);
            planetForced = false;
            Active = false;
            ShipWindows.RecheckSky();
            LethalFlowPlugin.Log.LogInfo($"Landeanflug: Mond wieder sichtbar ({why}, {n} Renderer).");
        }
    }
}

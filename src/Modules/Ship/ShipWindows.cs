// Schiffsfenster (ersetzt ShipWindows 2.11.1 von TestAccount666, dazu fallen TestAccountCore und Interactive Terminal API weg)
//
// Gleich wie im Original: Fenster in Tür, Boden, linker/rechter Wand und Dach (Modelle, Glas, Rollläden aus den
// Original-Bundles), Rollladen-Schalter im Schiff, Weltraum-Himmel, Rollläden schließen bei Landung und Mondwechsel.
//
// Anders als im Original (eigene Änderungen, abgesprochen am 06.11.2026):
//  1. Keine Wesley-Stimme mehr. Die Sprachzeilen liefen über den Schiffslautsprecher (laut, überall hörbar, haben
//     Durchsagen abgebrochen). Stattdessen ein kurzer Ton aus dem Spiel selbst am Schalter, 3D und mit dem
//     Spiel-Lautstärkeregler (Original lief über einen eigenen Mixer aus dem Bundle). Auch die Verkaufs-Sprachzeile entfällt.
//  2. Kein Kaufen im Terminal: bei euch waren alle Fenster "immer freigeschaltet". Welche Fenster es gibt, stellt der
//     HOST ein und gilt für alle (Host-Sync). Dadurch fällt Interactive Terminal API weg, und nichts muss im Spielstand landen.
//  3. Der Schalter ist fest montiert statt verschiebbares Möbel: kein eigenes Netzwerk-Objekt, keine Unlockable-ID,
//     kein "NetworkConfig mismatch"-Risiko. Gleiche Stelle wie im Original (neben der Tür).
//  4. Netzwerk über LethalFlow-Nachrichten statt NetcodePatcher-RPCs. Der Host entscheidet, Clients fragen an.
//  5. Monster sind nur dann immer sichtbar, wenn wirklich Fenster offen sind. Das Original hat die Vanilla-Optimierung
//     (Monster im Gebäude unsichtbar, während man bei geschlossener Tür im Schiff ist) komplett entfernt.
//  6. WAV-Dateien werden nicht mehr beim Start mit Warteschleife geladen (Original: Thread.Sleep im Hauptthread).

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using LethalFlow.Ship.Bundle;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class ShipWindows
    {
        public enum GlassMaterial { NO_REFRACTION, NO_REFRACTION_IRIDESCENCE, REFRACTION, REFRACTION_IRIDESCENCE }
        public enum SkyType { HDRI, Sterne, Spiel }
        public enum ShutterSound { Magnet, Terminal, Original, Aus }

        private const string Prefix = "Assets/LethalCompany/Mods/plugins/ShipWindows/";
        private const string MsgState = "ship.shutter", MsgToggle = "ship.shutter.toggle", MsgRequest = "ship.shutter.request";

        // Fenster-Typen wie im Bundle (windowType), mit deutschem Config-Namen
        private static readonly (string type, string name, bool on, bool enemies)[] WindowDefs =
        {
            ("Door", "Tür", true, false), ("Floor", "Boden", true, false), ("SideLeft", "Links", true, true),
            ("SideRight", "Rechts", false, true), ("Roof", "Dach", true, true),
        };

        private static ConfigEntry<GlassMaterial> glass;
        private static ConfigEntry<SkyType> sky;
        private static ConfigEntry<float> skyRotation, soundVolume, soundMaxLength;
        private static ConfigEntry<bool> underlights, movePosters, scanNode, switchEnabled, hideLanding, hideTransitions, soundOnAuto;
        private static ConfigEntry<ShutterSound> soundType;

        private static AssetBundle windowBundle, switchBundle;
        private static readonly Dictionary<string, WindowInfo> infos = new Dictionary<string, WindowInfo>();
        private static readonly List<AbstractWindow> spawned = new List<AbstractWindow>();
        /// <summary>Anzahl der eingebauten Fenster.</summary>
        internal static int Count => spawned.Count;
        private static readonly Dictionary<GlassMaterial, Material> materials = new Dictionary<GlassMaterial, Material>();
        private static GameObject decapitatedShip, switchObject;
        private static ShutterSwitchBehavior shutterSwitch;
        private static AbstractSkyBox skyBox;
        private static string builtSignature;
        private static bool closed, locked, sceneHooked;
        private static Coroutine autoRoutine;
        private static AudioClip magnetOn, magnetOff, terminalIn, terminalOut;

        internal static float SkyRotationSpeed => skyRotation != null ? skyRotation.Value : 0f;
        // 0.39: für "Licht vom Himmel" – das aktive HDRI-Himmel-Override (nur im Orbit an)
        internal static UnityEngine.Rendering.HighDefinition.HDRISky ActiveHdri
        {
            get
            {
                if (!(skyBox is HdriSpaceSkybox h) || h.skyVolume == null || !h.skyVolume.isActiveAndEnabled || h.skyVolume.profile == null) return null;
                return h.skyVolume.profile.TryGet(out UnityEngine.Rendering.HighDefinition.HDRISky s) ? s : null;
            }
        }
        private static bool WindowsVisible => spawned.Count > 0 && !closed;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Schiffsfenster";
            foreach (var d in WindowDefs)
            {
                var type = d.type;
                var on = c.Bind(S, $"Fenster {d.name}", d.on, $"Fenster {d.name} einbauen. HOST-Einstellung, gilt für alle.");
                var en = c.Bind(S, $"Fenster {d.name} - Monster sehen durch", d.enemies, "Monster können Spieler durch dieses Fenster sehen/auslösen. HOST-Einstellung.");
                HostSync.Register("ship.window." + type, () => on.Value ? 1f : 0f, 0f);
                HostSync.Register("ship.enemies." + type, () => en.Value ? 1f : 0f, 1f);
            }
            switchEnabled = c.Bind(S, "Rollladen-Schalter", true, "Schalter zum Öffnen/Schließen der Rollläden im Schiff. HOST-Einstellung.");
            hideLanding = c.Bind(S, "Rollläden bei Landung schließen", true, "Schließt die Rollläden während der Landung (versteckt den Übergang). HOST-Einstellung.");
            hideTransitions = c.Bind(S, "Rollläden bei Mondwechsel schließen", true, "Schließt die Rollläden während der Reise zu einem anderen Mond. HOST-Einstellung.");
            HostSync.Register("ship.switch", () => switchEnabled.Value ? 1f : 0f, 0f);

            glass = c.Bind(S, "Glas", GlassMaterial.NO_REFRACTION_IRIDESCENCE, "Glas-Material. IRIDESCENCE = leichter Regenbogen-Schimmer. REFRACTION verzerrt das Bild dahinter (macht manche Effekte kaputt). Nur für dich.");
            sky = c.Bind(S, "Himmel", SkyType.HDRI, "HDRI = Weltraum-Bild aus der Original-Mod, Sterne = schwarzer Himmel mit Sternen, Spiel = Vanilla-Himmel. Nur für dich.");
            skyRotation = c.Bind(S, "Himmel-Drehung", 0.1f, new ConfigDescription("Langsame Drehung des Weltraum-Himmels (Grad pro Sekunde).", new AcceptableValueRange<float>(-1f, 1f)));
            underlights = c.Bind(S, "Lampen unter dem Boden", true, "Zusätzliche Strahler unter dem Schiff beim Bodenfenster. Nur für dich.");
            movePosters = c.Bind(S, "Poster verschieben", true, "Verschiebt das Poster, das sonst vor dem rechten Fenster hängt.");
            scanNode = c.Bind(S, "Schalter scannbar", true, "Der Rollladen-Schalter erscheint beim Scannen.");
            soundType = c.Bind(S, "Rollladen-Ton", ShutterSound.Magnet, "Ton beim Öffnen/Schließen: Magnet = Ein/Aus des Firmen-Magneten, Terminal = Piepser des Terminals, Original = Klick des Original-Schalters, Aus = kein Ton.");
            soundVolume = c.Bind(S, "Rollladen-Lautstärke", 0.5f, new ConfigDescription("Lautstärke des Rollladen-Tons (0 bis 1).", new AcceptableValueRange<float>(0f, 1f)));
            soundMaxLength = c.Bind(S, "Rollladen-Ton max. Sekunden", 1.2f, new ConfigDescription("Längere Töne werden nach dieser Zeit abgeschnitten.", new AcceptableValueRange<float>(0.2f, 5f)));
            soundOnAuto = c.Bind(S, "Ton bei automatischem Schließen", true, "Ton auch abspielen, wenn die Rollläden bei Landung/Mondwechsel von selbst schließen.");

            string dir = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets");
            string wPath = Path.Combine(dir, "shipwindows"), sPath = Path.Combine(dir, "shipwindows_shutter");
            if (!File.Exists(wPath)) { LethalFlowPlugin.Log.LogWarning("Schiffsfenster: assets/shipwindows fehlt – Modul aus."); return; }
            windowBundle = AssetBundle.LoadFromFile(wPath);
            if (windowBundle == null) { LethalFlowPlugin.Log.LogError("Schiffsfenster: Bundle nicht ladbar – Modul aus."); return; }
            foreach (var info in windowBundle.LoadAllAssets<WindowInfo>())
                if (info != null && info.windowPrefab != null) infos[info.windowType] = info;
            if (infos.Count == 0) { LethalFlowPlugin.Log.LogError("Schiffsfenster: keine Fensterdaten im Bundle (Skript-Verweise?) – Modul aus."); return; }
            if (File.Exists(sPath)) switchBundle = AssetBundle.LoadFromFile(sPath);

            var t = typeof(ShipWindows);
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(HUDManager), "Awake"), postfix: new HarmonyMethod(t, nameof(AfterHudAwake)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "Awake"), postfix: new HarmonyMethod(t, nameof(AfterRoundAwake)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "StartGame"), postfix: new HarmonyMethod(t, nameof(AfterStartGame)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "ChangeLevel"), postfix: new HarmonyMethod(t, nameof(AfterChangeLevel)));
            h.Patch(AccessTools.Method(typeof(StartOfRound), "SetPlayerSafeInShip"), prefix: new HarmonyMethod(t, nameof(BeforeSetPlayerSafeInShip)));
            h.Patch(AccessTools.DeclaredMethod(typeof(EnemyAI), "Start"), postfix: new HarmonyMethod(t, nameof(AfterEnemyStart)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MaskedPlayerEnemy), "Start"), postfix: new HarmonyMethod(t, nameof(AfterEnemyStart)));
            h.Patch(AccessTools.Method(typeof(ShipBuildModeManager), "Awake"), postfix: new HarmonyMethod(t, nameof(AfterBuildModeAwake)));

            HostSync.OnSynced += OnSynced;
            Messages.On(MsgState, OnStateMessage);
            Messages.OnHost(MsgToggle, OnToggleRequest);
            Messages.OnHost(MsgRequest, (sender, _) => SendState(sender, false));
            Messages.OnReset += ResetState;
            glass.SettingChanged += (_, __) => { foreach (var w in spawned) ApplyMaterial(w); };
            scanNode.SettingChanged += (_, __) => ApplyScanNode();
            LethalFlowPlugin.Log.LogInfo($"Schiffsfenster: aktiv, {infos.Count} Fenster-Modelle geladen.");
        }

        // ---------------- Aufbau ----------------

        public static void AfterRoundAwake() => ResetState();

        private static void ResetState()
        {
            closed = false; locked = false; builtSignature = null;
            spawned.Clear(); parts.Clear(); decapitatedShip = null; switchObject = null; shutterSwitch = null; autoRoutine = null;
        }

        // Himmel wie im Original beim HUD-Start (Szene des Schiffs ist dann geladen)
        public static void AfterHudAwake()
        {
            try { CreateSky(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("Schiffsfenster: Himmel: " + e); }
        }

        // Fenster erst bauen, wenn die Host-Werte da sind (Host: sofort, Client: nach der Antwort des Hosts)
        // 0.72.2 (17.11.): Ändert sich der Host-Wert (Skill Bullaugen/Panoramaglas gekauft oder Team-Baum beim Feuern
        // zurückgesetzt), werden die Fenster SOFORT ein- bzw. ausgebaut – vorher erst nach Neustart der Lobby.
        private static void OnSynced()
        {
            try
            {
                var sor = StartOfRound.Instance;
                if (sor == null) return;
                string sig = "";
                foreach (var d in WindowDefs) sig += (HostSync.GetBool("ship.window." + d.type) ? "1" : "0") + (HostSync.GetBool("ship.enemies." + d.type) ? "1" : "0");
                sig += HostSync.GetBool("ship.switch") ? "1" : "0";
                if (sig == builtSignature) return;
                bool first = builtSignature == null;
                Build(sor);
                builtSignature = sig;
                if (first && !Messages.IsHost) Messages.SendToHost(MsgRequest, 1, w => w.WriteByteSafe(1));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Schiffsfenster: Aufbau fehlgeschlagen: " + e); }
        }

        // Pro eingebautem Fenster: was zum Ausbauen zurückgesetzt werden muss
        private sealed class Part
        {
            public GameObject root; public AbstractWindow w;
            public readonly List<GameObject> disabled = new List<GameObject>();
            public readonly List<Action> undo = new List<Action>();
        }
        private static readonly Dictionary<string, Part> parts = new Dictionary<string, Part>();

        private static void Build(StartOfRound sor)
        {
            var hangar = sor.shipAnimator.transform;
            int added = 0, removed = 0;
            foreach (var d in WindowDefs)
            {
                bool want = HostSync.GetBool("ship.window." + d.type) && infos.ContainsKey(d.type);
                parts.TryGetValue(d.type, out var have);
                if (have != null && (have.root == null || have.w == null)) { parts.Remove(d.type); have = null; }
                if (want && have == null) { if (AddWindow(sor, hangar, d.type)) added++; }
                else if (!want && have != null) { RemoveWindow(d.type, have); removed++; }
                if (parts.TryGetValue(d.type, out var p) && p.w.colliders != null)
                {
                    int layer = LayerMask.NameToLayer(HostSync.GetBool("ship.enemies." + d.type) ? "Railing" : "Room");
                    foreach (var col in p.w.colliders) if (col != null) col.gameObject.layer = layer;
                }
            }
            if (parts.Count == 0 && decapitatedShip != null)
            {
                var inside = decapitatedShip.transform.parent;
                Object.Destroy(decapitatedShip); decapitatedShip = null;
                var mr = inside != null ? inside.GetComponent<MeshRenderer>() : null; if (mr != null) mr.enabled = true;
                var mc = inside != null ? inside.GetComponent<MeshCollider>() : null; if (mc != null) mc.enabled = true;
            }
            bool wantSwitch = parts.Count > 0 && HostSync.GetBool("ship.switch");
            if (wantSwitch && switchObject == null) CreateSwitch(sor);
            else if (!wantSwitch && switchObject != null) { Object.Destroy(switchObject); switchObject = null; shutterSwitch = null; }
            if (parts.Count == 0) { closed = false; locked = false; }
            ApplyShutters(false);
            LethalFlowPlugin.Log.LogInfo($"Schiffsfenster: {parts.Count} Fenster eingebaut (+{added}/-{removed}), Schalter: {(shutterSwitch != null ? "ja" : "nein")}.");
        }

        private static bool AddWindow(StartOfRound sor, Transform hangar, string type)
        {
            var info = infos[type];
            if (decapitatedShip == null) CreateDecapitatedShip(hangar);
            var go = Object.Instantiate(info.windowPrefab, decapitatedShip.transform);
            if (go.name.StartsWith("Prefab", StringComparison.OrdinalIgnoreCase)) go.name = go.name.Substring(6);
            go.name = go.name.Replace("(Clone)", "");
            var w = go.GetComponentInChildren<AbstractWindow>();
            if (w == null) { LethalFlowPlugin.Log.LogError($"Schiffsfenster: {info.windowName} ohne Fenster-Skript – übersprungen."); Object.Destroy(go); return false; }
            var part = new Part { root = go, w = w };
            InitWindow(w, sor, part);
            foreach (var path in info.objectsToDisable ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("Environment/HangarShip/")) continue;
                var tr = hangar.Find(path.Substring("Environment/HangarShip/".Length));
                if (tr != null) { if (tr.gameObject.activeSelf) part.disabled.Add(tr.gameObject); tr.gameObject.SetActive(false); }
                else LethalFlowPlugin.Log.LogWarning($"Schiffsfenster: '{path}' nicht gefunden.");
            }
            ApplyMaterial(w);
            parts[type] = part;
            spawned.Add(w);
            return true;
        }

        private static void RemoveWindow(string type, Part p)
        {
            parts.Remove(type);
            spawned.Remove(p.w);
            for (int i = p.undo.Count - 1; i >= 0; i--) try { p.undo[i](); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Schiffsfenster: Ausbau: " + e.Message); }
            foreach (var g in p.disabled) if (g != null) g.SetActive(true);
            if (p.root != null) Object.Destroy(p.root);
        }

        private static void CreateDecapitatedShip(Transform hangar)
        {
            var inside = hangar.Find("ShipInside");
            if (inside == null) throw new Exception("ShipInside nicht gefunden");
            var prefab = windowBundle.LoadAsset<GameObject>(Prefix + "PrefabDecapitatedShip.prefab");
            decapitatedShip = Object.Instantiate(prefab, inside);
            decapitatedShip.name = "DecapitatedShip";
            var mr = inside.GetComponent<MeshRenderer>(); if (mr != null) mr.enabled = false;
            var mc = inside.GetComponent<MeshCollider>(); if (mc != null) mc.enabled = false;
        }

        private static void InitWindow(AbstractWindow w, StartOfRound sor, Part part)
        {
            switch (w)
            {
                case DoorWindow door:
                {
                    var doors = sor.shipDoorsAnimator.transform;
                    var left = doors.Find("HangarDoorLeft (1)").gameObject;
                    var right = doors.Find("HangarDoorRight (1)").gameObject;
                    var rmr = right.GetComponent<MeshRenderer>();
                    var orig = rmr.sharedMaterials;
                    var mats = rmr.materials; Array.Reverse(mats); rmr.materials = mats;   // wie im Original
                    part.undo.Add(() => { if (rmr != null) rmr.sharedMaterials = orig; });
                    ReplaceDoorSide(left, door.leftDoorWindow.transform, door.leftDoorMesh, part);
                    ReplaceDoorSide(right, door.rightDoorWindow.transform, door.rightDoorMesh, part);
                    break;
                }
                case FloorWindow floor:
                    if (floor.underlights != null) floor.underlights.SetActive(underlights.Value);
                    break;
                case RightWindow rightWin:
                    if (movePosters.Value && rightWin.postersMesh != null)
                    {
                        var posters = sor.shipAnimator.transform.Find("Plane.001");
                        if (posters != null)
                        {
                            var mf = posters.GetComponent<MeshFilter>(); var old = mf.sharedMesh;
                            mf.mesh = rightWin.postersMesh;
                            part.undo.Add(() => { if (mf != null) mf.sharedMesh = old; });
                        }
                    }
                    break;
            }
        }

        private static void ReplaceDoorSide(GameObject doorSide, Transform windowPart, Mesh mesh, Part part)
        {
            var mfd = doorSide.GetComponent<MeshFilter>(); var oldMesh = mfd.sharedMesh;
            var oldBox = doorSide.GetComponent<BoxCollider>(); bool boxWas = oldBox != null && oldBox.enabled;
            windowPart.parent = doorSide.transform;
            windowPart.localScale = Vector3.one;
            windowPart.localPosition = Vector3.zero;
            windowPart.localRotation = Quaternion.identity;
            doorSide.GetComponent<MeshFilter>().mesh = mesh;
            var box = doorSide.GetComponent<BoxCollider>(); if (box != null) box.enabled = false;
            var mcol = doorSide.AddComponent<MeshCollider>(); mcol.sharedMesh = mesh;
            part.undo.Add(() =>
            {
                if (windowPart != null) Object.Destroy(windowPart.gameObject);
                if (mcol != null) Object.Destroy(mcol);
                if (oldBox != null) oldBox.enabled = boxWas;
                if (mfd != null) mfd.sharedMesh = oldMesh;
            });
        }

        private static void ApplyMaterial(AbstractWindow w)
        {
            if (w == null || w.meshRenderers == null) return;
            if (!materials.TryGetValue(glass.Value, out var mat))
            {
                string file = glass.Value switch
                {
                    GlassMaterial.NO_REFRACTION => "GlassNoRefraction",
                    GlassMaterial.REFRACTION => "GlassWithRefraction",
                    GlassMaterial.REFRACTION_IRIDESCENCE => "GlassWithRefractionIridescence",
                    _ => "GlassNoRefractionIridescence",
                };
                materials[glass.Value] = mat = windowBundle.LoadAsset<Material>(Prefix + "Windows/Shared/WindowMaterials/" + file + ".mat");
            }
            if (mat == null) return;
            foreach (var r in w.meshRenderers) if (r != null) r.sharedMaterial = mat;
        }

        private static void CreateSwitch(StartOfRound sor)
        {
            if (switchBundle == null) { LethalFlowPlugin.Log.LogWarning("Schiffsfenster: assets/shipwindows_shutter fehlt – kein Schalter."); return; }
            GameObject prefab = null;
            foreach (var u in switchBundle.LoadAllAssets<UnlockableWithPrice>()) if (u != null && u.spawnPrefab != null) prefab = u.spawnPrefab;
            if (prefab == null) { LethalFlowPlugin.Log.LogWarning("Schiffsfenster: Schalter-Prefab nicht gefunden."); return; }

            // Inaktiv kopieren, Möbel-/Netzwerk-Teile entfernen, dann fest ans Schiff hängen
            bool was = prefab.activeSelf;
            prefab.SetActive(false);
            var go = Object.Instantiate(prefab);
            prefab.SetActive(was);
            go.name = "LethalFlow ShutterSwitch";
            var parent = go.GetComponent<AutoParentToShip>();
            Vector3 pos = parent != null ? parent.positionOffset : new Vector3(-0.75f, 2.12f, -4.585f);
            Vector3 rot = parent != null ? parent.rotationOffset : new Vector3(0f, 180f, 0f);
            foreach (var p in go.GetComponentsInChildren<PlaceableShipObject>(true)) { if (p.placeObjectCollider != null) p.placeObjectCollider.gameObject.SetActive(false); Object.DestroyImmediate(p); }
            if (parent != null) Object.DestroyImmediate(parent);
            foreach (var no in go.GetComponentsInChildren<NetworkObject>(true)) Object.DestroyImmediate(no);
            go.transform.SetParent(sor.elevatorTransform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(rot);

            shutterSwitch = go.GetComponent<ShutterSwitchBehavior>();
            if (shutterSwitch == null) { LethalFlowPlugin.Log.LogError("Schiffsfenster: Schalter ohne Skript."); Object.Destroy(go); return; }
            // Klick-Ereignis selbst verdrahten (das gespeicherte zeigt noch auf die alte Assembly)
            if (shutterSwitch.interactTrigger != null)
            {
                shutterSwitch.interactTrigger.onInteract = new InteractEvent();
                shutterSwitch.interactTrigger.onInteract.AddListener(_ => OnSwitchPressed());
                shutterSwitch.interactTrigger.hoverTip = L.T("Rollläden umschalten : [LMB]", "Toggle shutters : [LMB]");
            }
            var audio = shutterSwitch.shutterSound;
            if (audio != null)
            {
                if (sor.ship3DAudio != null) audio.outputAudioMixerGroup = sor.ship3DAudio.outputAudioMixerGroup;
                audio.spatialBlend = 1f;
                audio.rolloffMode = AudioRolloffMode.Linear;
                audio.minDistance = 2f;
                audio.maxDistance = 16f;
            }
            var scan = go.GetComponentInChildren<ScanNodeProperties>(true);
            if (scan != null) { scan.headerText = L.T("Rollladen-Schalter", "Shutter switch"); scan.subText = L.T("Öffnet und schließt die Rollläden", "Opens and closes the shutters"); }
            switchObject = go;
            go.SetActive(true);
            ApplyScanNode();

            magnetOn = sor.magnetOnAudio; magnetOff = sor.magnetOffAudio;
            var term = Object.FindObjectOfType<Terminal>();
            if (term != null) { terminalIn = term.enterTerminalSFX; terminalOut = term.leaveTerminalSFX; }
            LethalFlowPlugin.Log.LogInfo($"Schiffsfenster: Töne – Magnet {Len(magnetOn)}/{Len(magnetOff)} s, Terminal {Len(terminalIn)}/{Len(terminalOut)} s, Original {Len(shutterSwitch.enableSound)}/{Len(shutterSwitch.disableSound)} s.");
        }

        private static string Len(AudioClip c) => c != null ? c.length.ToString("0.00") : "-";

        private static void ApplyScanNode()
        {
            if (shutterSwitch == null) return;
            if (shutterSwitch.scanNodeObject != null) shutterSwitch.scanNodeObject.SetActive(scanNode.Value);
            if (shutterSwitch.scanNodeCollider != null) shutterSwitch.scanNodeCollider.enabled = scanNode.Value;
        }

        // ---------------- Himmel ----------------

        /// <summary>0.72: HDRI-Weltraum-Himmel als Hintergrund im Hauptmenü (Szene-Objekt, verschwindet mit dem Menü).</summary>
        internal static GameObject MenuSkyVolume(Transform parent)
        {
            if (windowBundle == null) return null;
            var prefab = windowBundle.LoadAsset<GameObject>(Prefix + "SkyBox/HDRI/UniverseVolume.prefab");
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, parent);
            var sb = go.GetComponentInChildren<AbstractSkyBox>(true);
            if (sb != null) sb.ToggleSkyBox(true);
            foreach (var v in go.GetComponentsInChildren<UnityEngine.Rendering.Volume>(true)) { v.isGlobal = true; v.priority = 1000f; v.weight = 1f; v.enabled = true; v.gameObject.SetActive(true); }
            return go;
        }

        private static void CreateSky()
        {
            skyBox = null;
            var sor = StartOfRound.Instance;
            if (sor == null || windowBundle == null || sky.Value == SkyType.Spiel) return;
            GameObject go;
            if (sky.Value == SkyType.HDRI)
                go = Object.Instantiate(windowBundle.LoadAsset<GameObject>(Prefix + "SkyBox/HDRI/UniverseVolume.prefab"), sor.blackSkyVolume.transform.parent);
            else
                go = Object.Instantiate(windowBundle.LoadAsset<GameObject>(Prefix + "SkyBox/StarsSphereLarge.prefab"));
            skyBox = go.GetComponentInChildren<AbstractSkyBox>();
            if (!sceneHooked)
            {
                sceneHooked = true;
                SceneManager.sceneLoaded += (_, __) => CheckSceneLater();
                SceneManager.sceneUnloaded += _ => CheckSceneLater();
            }
            CheckSceneLater();
        }

        /// <summary>0.66: LandingHold hält das All bis zum Landeanflug.</summary>
        internal static void RecheckSky() => CheckSceneLater();

        private static void CheckSceneLater()
        {
            if (StartOfRound.Instance != null) StartOfRound.Instance.StartCoroutine(CheckScene());
        }

        // Wie im Original: Weltraum-Himmel nur, solange nur die Schiffs-Szene geladen ist (also im Orbit)
        private static IEnumerator CheckScene()
        {
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            if (skyBox == null) yield break;
            bool inOrbit = (SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().name == "SampleSceneRelay") || LandingHold.Active;
            skyBox.ToggleSkyBox(inOrbit);
        }

        // ---------------- Rollläden ----------------

        internal static void OnSwitchPressed()
        {
            if (locked) return;
            if (Messages.IsHost) SetShutters(!closed, false, true);
            else Messages.SendToHost(MsgToggle, 1, w => w.WriteValueSafe(!closed));
        }

        private static void OnToggleRequest(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out bool wantClosed);
            if (locked || spawned.Count == 0) { SendState(sender, false); return; }
            SetShutters(wantClosed, false, true);
        }

        // Nur Host: Zustand setzen und an alle schicken
        private static void SetShutters(bool close, bool lockIt, bool sound)
        {
            if (!Messages.IsHost) return;
            bool changed = close != closed;
            closed = close; locked = lockIt;
            LethalFlowPlugin.Log.LogInfo($"Schiffsfenster: Rollläden {(closed ? "zu" : "auf")}{(locked ? ", gesperrt" : "")}{(sound && changed ? ", mit Ton" : "")}.");
            ApplyShutters(sound && changed);
            Messages.SendToClients(MsgState, 4, w => { w.WriteValueSafe(closed); w.WriteValueSafe(locked); w.WriteValueSafe(sound && changed); });
        }

        private static void SendState(ulong client, bool sound) =>
            Messages.SendToClient(client, MsgState, 4, w => { w.WriteValueSafe(closed); w.WriteValueSafe(locked); w.WriteValueSafe(sound); });

        private static void OnStateMessage(FastBufferReader reader)
        {
            reader.ReadValueSafe(out bool c);
            reader.ReadValueSafe(out bool l);
            reader.ReadValueSafe(out bool sound);
            closed = c; locked = l;
            ApplyShutters(sound);
        }

        private static void ApplyShutters(bool sound)
        {
            foreach (var w in spawned)
            {
                if (w == null || w.shutterAnimator == null) continue;
                w.shutterAnimator.SetBool("CloseShutter", closed);
                w.shutterAnimator.SetBool("LockShutter", locked);
            }
            if (shutterSwitch != null)
            {
                if (shutterSwitch.animator != null) shutterSwitch.animator.SetBool("Enabled", closed);
                if (shutterSwitch.interactTrigger != null) shutterSwitch.interactTrigger.interactable = !locked;
                if (sound) PlaySound(closed);
            }
            var sor = StartOfRound.Instance;
            if (sor != null && GameNetworkManager.Instance != null && GameNetworkManager.Instance.localPlayerController != null) sor.SetPlayerSafeInShip();
        }

        private static void PlaySound(bool close)
        {
            var src = shutterSwitch.shutterSound;
            if (src == null || soundType.Value == ShutterSound.Aus) return;
            AudioClip clip = soundType.Value switch
            {
                ShutterSound.Magnet => close ? magnetOn : magnetOff,
                ShutterSound.Terminal => close ? terminalOut : terminalIn,
                _ => close ? shutterSwitch.enableSound : shutterSwitch.disableSound,
            };
            if (clip == null) return;
            src.Stop();
            src.clip = clip;
            src.volume = soundVolume.Value;
            src.Play();
            if (clip.length > soundMaxLength.Value) src.SetScheduledEndTime(AudioSettings.dspTime + soundMaxLength.Value);
        }

        // Landung: zu + gesperrt, bis das Schiff wirklich steht (0.11.1: shipHasLanded statt shipDoorsEnabled wie im
        // Original – Test 06.11.: shipDoorsEnabled wird schon ~4 s vor dem Aufsetzen wahr, die Rollläden gingen zu früh auf)
        public static void AfterStartGame(StartOfRound __instance)
        {
            if (!__instance.IsServer || !hideLanding.Value || spawned.Count == 0) return;
            if (autoRoutine != null) __instance.StopCoroutine(autoRoutine);
            autoRoutine = __instance.StartCoroutine(CloseUntil(() => __instance.shipHasLanded, 0f));
        }

        // Mondwechsel: zu + gesperrt für die Reisezeit (wie Original "Hide Moon Transitions").
        // 0.11.1: Der Aufruf beim Laden des Spielstands kommt, bevor die Fenster gebaut sind (spawned leer) und wird
        // damit schon übersprungen. Das Original übersprang zusätzlich den ersten echten Wechsel (Test 06.11.).
        public static void AfterChangeLevel(StartOfRound __instance)
        {
            if (!__instance.IsServer || !hideTransitions.Value || spawned.Count == 0) return;
            if (autoRoutine != null) __instance.StopCoroutine(autoRoutine);
            float time = __instance.currentLevel != null ? __instance.currentLevel.timeToArrive + 2.5f : 3f;
            autoRoutine = __instance.StartCoroutine(CloseUntil(null, time));
        }

        private static IEnumerator CloseUntil(Func<bool> until, float seconds)
        {
            bool before = closed;
            SetShutters(true, true, soundOnAuto.Value);
            if (until != null) yield return new WaitUntil(until);
            else yield return new WaitForSeconds(seconds);
            SetShutters(before, false, soundOnAuto.Value);
            autoRoutine = null;
        }

        // ---------------- Monster sichtbar durch die Fenster ----------------

        // Vanilla blendet Monster aus, wenn man bei geschlossener Tür im Schiff ist. Mit offenen Fenstern sieht man sie aber.
        public static bool BeforeSetPlayerSafeInShip()
        {
            if (!WindowsVisible) return true;
            foreach (var e in Object.FindObjectsOfType<EnemyAI>()) e.EnableEnemyMesh(true);
            return false;
        }

        public static void AfterEnemyStart(EnemyAI __instance)
        {
            if (WindowsVisible) __instance.EnableEnemyMesh(true);
        }

        // Wie Original: Möbel lassen sich auch an/auf den Fenstern platzieren (Layer 28)
        private static readonly AccessTools.FieldRef<ShipBuildModeManager, int> placementMask = AccessTools.FieldRefAccess<ShipBuildModeManager, int>("placementMask");
        private static readonly AccessTools.FieldRef<ShipBuildModeManager, int> placementMaskAndBlockers = AccessTools.FieldRefAccess<ShipBuildModeManager, int>("placementMaskAndBlockers");
        private static readonly AccessTools.FieldRef<ShipBuildModeManager, int> placeableMask = AccessTools.FieldRefAccess<ShipBuildModeManager, int>("placeableShipObjectsMask");

        public static void AfterBuildModeAwake(ShipBuildModeManager __instance)
        {
            placementMask(__instance) |= 1 << 28;
            placementMaskAndBlockers(__instance) |= 1 << 28;
            placeableMask(__instance) |= 1 << 28;
        }
    }
}

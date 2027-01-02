// Antenne auf dem Schiffsdach und Wetteranzeige (seit 0.71).
//  - Solange die Antenne kaputt ist (Skill-Tree-Modus), ist das Wetter NIRGENDS auf Bildschirmen oder im Terminal zu sehen:
//    Terminal (Mondliste "(Rainy)", Routen-Text "[currentPlanetTime]", LethalFlow-Startbildschirm, versteckte Monde),
//    großer Monitor ("Weather: ..."), LethalFlow-Schiffsmonitore. Stattdessen "kein Signal".
//  - Repariert wird sie am Mast mit dem Skill Sphere (SCH-3). Danach (oder im Klassik-Modus) zeigen alle wieder das Wetter,
//    und am Lampenmast blinkt die Wetter-LED. Leiter und Mast sind immer da (OrbitOutside, 1.7.4).
// Jarvis' gesprochene Wetteransage hängt an seinem eigenen Skill (Navigator JAR-14) und bleibt davon unberührt.
// Rein lokal (Anzeige), der Skill-Stand kommt vom Host.

using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LethalFlow.Modules.Ship
{
    internal static class AntennaWeather
    {
        internal static BepInEx.Configuration.ConfigEntry<bool> sign;
        internal const string Unknown = "kein Signal";

        /// <summary>Darf das Wetter angezeigt werden? (Klassik = ja, Skill-Tree = erst wenn die Antenne auf dem Dach repariert ist)</summary>
        /// 0.77.9 (20.11.): Reparatur mit [E] am Mast, braucht den Skill Raumanzug (SCH-3). Vorher kein Wetter auf Bildschirm,
        /// Terminal, Antenne und bei Jarvis. Gilt für den Spielstand (Host speichert), Feuern setzt zurück.
        internal static bool Known => !Skills.Skills.Active || Net.HostSync.GetBool(KeyFixed);
        internal const string KeyFixed = "antenna.ok";
        private static bool repaired; private static string loadedFor;
        private const string SaveKey = "LF_AntenneRepariert";

        private static bool HostRepaired()
        {
            var g = GameNetworkManager.Instance;
            string f = g != null ? g.currentSaveFileName : null;
            string session = Net.SaveSlot.Session;
            if (session != loadedFor)
            {
                loadedFor = session; repaired = false;
                try { if (!string.IsNullOrEmpty(f)) repaired = ES3.Load(SaveKey, f, false); } catch { }
            }
            return repaired;
        }

        private static void HostFix(int playerId)
        {
            var sor = StartOfRound.Instance;
            var p = sor != null && playerId >= 0 && playerId < sor.allPlayerScripts.Length ? sor.allPlayerScripts[playerId] : null;
            if (p == null || HostRepaired() || (Skills.Skills.Active && !Skills.Skills.Has("SCH-3", p))) return;
            repaired = true;
            try { var f = GameNetworkManager.Instance?.currentSaveFileName; if (!string.IsNullOrEmpty(f)) ES3.Save(SaveKey, true, f); } catch { }
            string who = p.playerUsername;
            Fixed(who);
            Net.Messages.SendToClients("antenna.fixed", 16 + who.Length * 4, w => w.WriteValueSafe(who));
            LethalFlowPlugin.Log.LogInfo($"Antenne: von {who} repariert.");
        }

        private static void Fixed(string who)
        {
            HUDManager.Instance?.DisplayTip(L.T("Antenne repariert", "Antenna repaired"), L.T($"{who} hat die Antenne repariert. Wetterdaten werden empfangen.", $"{who} repaired the antenna. Receiving weather data."));
            var sor = StartOfRound.Instance;
            if (sor != null && sor.currentLevel != null) { try { sor.SetMapScreenInfoToCurrentLevel(); } catch { } }
        }

        public static void FiredReset()
        {
            if (!Net.Messages.IsHost) return;
            repaired = false;
            try { var f = GameNetworkManager.Instance?.currentSaveFileName; if (!string.IsNullOrEmpty(f)) ES3.Save(SaveKey, false, f); } catch { }
        }

        /// <summary>"Rainy x2" (mit Wetter-Bonus) für Terminal-Zeilen.</summary>
        internal static string Tag(LevelWeatherType w)
        {
            float f = Gameplay.LateGame.WeatherBonus.Factor(w);
            return Mathf.Abs(f - 1f) < 0.01f ? w.ToString() : w + " x" + f.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static readonly Regex paren = new Regex(@"\s*\((DustClouds|Rainy|Stormy|Foggy|Flooded|Eclipsed)\)", RegexOptions.Compiled);
        private static readonly Regex mapLine = new Regex(@"\n?Weather: \w+", RegexOptions.Compiled);

        internal static void Install()
        {
            sign = LethalFlowPlugin.Cfg.Bind("Im All nach draußen", "Wetter-LED am Lampenmast", true,
                "Blinkende LED mitten am Lampenmast: grün normal, gelb Regen/Gewitter/Flut, rot Finsternis (nach der Reparatur der Antenne).");
            var h = LethalFlowPlugin.H;
            Net.HostSync.Register(KeyFixed, () => HostRepaired() ? 1f : 0f, 0f);
            Net.Messages.OnHost("antenna.fix", (sender, r) => { r.ReadValueSafe(out int id); HostFix(id); });
            Net.Messages.On("antenna.fixed", r => { r.ReadValueSafe(out string who); if (!Net.Messages.IsHost) Fixed(who); });
            Net.Messages.OnReset += () => { loadedFor = null; };
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "ResetSavedGameValues"), postfix: new HarmonyMethod(typeof(AntennaWeather), nameof(FiredReset)));
            h.Patch(AccessTools.Method(typeof(Terminal), "TextPostProcess"),
                prefix: new HarmonyMethod(typeof(AntennaWeather), nameof(TermPre)),
                postfix: new HarmonyMethod(typeof(AntennaWeather), nameof(TermPost)) { priority = Priority.Last });
            h.Patch(AccessTools.Method(typeof(StartOfRound), "SetMapScreenInfoToCurrentLevel"),
                postfix: new HarmonyMethod(typeof(AntennaWeather), nameof(MapScreen)));
            var go = new GameObject("LethalFlow.AntennaWeather") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            LethalFlowPlugin.Log.LogInfo("Antennen-Wetter: aktiv.");
        }

        public static void TermPre(ref string modifiedDisplayText)
        {
            if (Known || modifiedDisplayText == null) return;
            modifiedDisplayText = modifiedDisplayText.Replace("[planetTime]", "").Replace("[currentPlanetTime]", "unknown weather (no signal)");
        }

        public static void TermPost(ref string __result)
        {
            if (__result == null) return;
            if (!Known) { __result = paren.Replace(__result, ""); return; }
            // 0.77.9: hinter dem Mond das Wetter mit Bonus, z. B. "(Rainy x2)"
            if (Gameplay.LateGame.WeatherBonus.Active)
                __result = paren.Replace(__result, m => System.Enum.TryParse(m.Groups[1].Value, out LevelWeatherType w) ? m.Value.Replace("(" + m.Groups[1].Value + ")", "(" + Tag(w) + ")") : m.Value);
        }

        public static void MapScreen(StartOfRound __instance)
        {
            if (Known || __instance.screenLevelDescription == null) return;
            var t = __instance.screenLevelDescription.text ?? "";
            var n = mapLine.Replace(t, "").TrimEnd('\n', ' ') + L.T("\nWetter: kein Signal", "\nWeather: no signal");   // 0.77.12: englisch im EN-Modus   // immer, sonst verrät "keine Zeile" klares Wetter
            if (n != t) __instance.screenLevelDescription.text = n;
        }

        // 0.72 (17.11. abends): statt Leuchtschild eine blinkende LED mitten am Lampenmast (ShipLightsPost).
        // Grün = normales Wetter, Gelb = Regen/Gewitter/Flut, Rot = Finsternis. Solange die Antenne kaputt ist, bleibt sie aus.
        // Im Orbit nutzt die LED die Mast-Kopie von „Im All nach draußen“ (LF_OrbitLightsPost); sie leuchtet nur, solange ein Mast sichtbar ist.
        // Lage aus dem Dach-Dump (wunsch0720_dachdump.txt, Orbit, Welt): Mast Cube.002 Mitte (0,76 | 8,61 | -14,07), Tiefe 1,22.
        internal static Color LedColor(LevelWeatherType w)
        {
            switch (w)
            {
                case LevelWeatherType.Eclipsed: return new Color(1f, 0.08f, 0.05f);
                case LevelWeatherType.Rainy: case LevelWeatherType.Stormy: case LevelWeatherType.Flooded: return new Color(1f, 0.75f, 0.05f);
                default: return new Color(0.15f, 1f, 0.2f);
            }
        }

        private sealed class Runner : MonoBehaviour
        {
            private static readonly Vector3 MastCenter = new Vector3(0.76f, 8.61f, -14.07f);
            private Transform ship, holder, post;
            private Material[] ledMats;
            private Light ledLight;
            private float next;
            private bool lastKnown;
            private Vector3 poleLocal; private bool havePole;
            private float holdFor; private bool sent;
            private const float HoldTime = 2.5f;

            private void Update()
            {
                var sor = StartOfRound.Instance;
                if (sor == null || sor.elevatorTransform == null) return;
                if (holder == null || ship != sor.elevatorTransform)
                {
                    if (!sor.inShipPhase) return;   // Lage aus dem Orbit-Dump (Welt-Koordinaten), nur dort umrechnen
                    Build(sor);
                    if (holder == null) return;
                }
                bool known = Known;
                bool on = sign.Value && known;
                bool ledOn = on && MastVisible();
                if (holder.gameObject.activeSelf != ledOn) holder.gameObject.SetActive(ledOn);
                if (ledOn)
                {
                    var lvl = sor.currentLevel;
                    var c = LedColor(lvl != null ? lvl.currentWeather : LevelWeatherType.None);
                    float ph = Mathf.Repeat(Time.time, 1.2f);
                    float k = ph < 0.55f ? 1f : 0.06f;   // blinken: 0,55 s an, 0,65 s fast aus
                    foreach (var m in ledMats) if (m != null) m.SetColor("_UnlitColor", c * (4f * k));
                    if (ledLight != null) { ledLight.color = c; ledLight.intensity = 6f * k; }
                }
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.5f;
                    if (known != lastKnown && sor.inShipPhase && sor.currentLevel != null) { try { sor.SetMapScreenInfoToCurrentLevel(); } catch { } }
                    lastKnown = known;
                }
            }

            // ---------- 0.77.9 Antenne reparieren ([E] halten am Mast) ----------
            private void LateUpdate()
            {
                try { Repair(); } catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Antenne reparieren: " + e.Message); havePole = false; }
            }

            private void Repair()
            {
                var sor = StartOfRound.Instance;
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                if (!havePole || sor == null || me == null || ship == null || ship != sor.elevatorTransform || Known || !Skills.Skills.Active) { holdFor = 0f; if (Known) sent = false; return; }
                if (me.isPlayerDead || me.inTerminalMenu || me.isTypingChat || me.quickMenuManager.isMenuOpen || !MastVisible()) { holdFor = 0f; return; }
                var cam = me.gameplayCamera;
                if (cam == null) return;
                Vector3 pole = ship.TransformPoint(poleLocal);
                Vector3 d = pole - cam.transform.position;
                // nah dran (Stange in Reichweite) und ungefähr hingeschaut: Abstand Blickstrahl zur Stange
                if (d.magnitude > 2.8f) { holdFor = 0f; return; }
                float along = Vector3.Dot(d, cam.transform.forward);
                if (along < 0.2f || (d - cam.transform.forward * along).magnitude > 0.9f) { holdFor = 0f; return; }
                if (!Skills.Skills.Has("SCH-3"))
                {
                    me.cursorTip.text = L.T("Antenne kaputt (Skill Sphere nötig)", "Antenna broken (Sphere skill needed)");
                    holdFor = 0f; return;
                }
                if (sent) { me.cursorTip.text = L.T("Antenne wird repariert ...", "Repairing antenna ..."); return; }
                var acts = IngamePlayerSettings.Instance != null && IngamePlayerSettings.Instance.playerInput != null ? IngamePlayerSettings.Instance.playerInput.actions : UnityEngine.InputSystem.InputSystem.actions;
                var act = acts != null ? acts.FindAction("Interact") : null;
                bool held = act != null && act.IsPressed();
                holdFor = held ? holdFor + Time.deltaTime : 0f;
                string key = act != null ? UnityEngine.InputSystem.InputActionRebindingExtensions.GetBindingDisplayString(act, 0) : "E";
                me.cursorTip.text = holdFor > 0f
                    ? L.T($"Repariere Antenne ... {Mathf.FloorToInt(Mathf.Clamp01(holdFor / HoldTime) * 100f)} %", $"Repairing antenna ... {Mathf.FloorToInt(Mathf.Clamp01(holdFor / HoldTime) * 100f)} %")
                    : L.T($"Antenne reparieren : [{key}] halten", $"Repair antenna : hold [{key}]");
                if (holdFor < HoldTime) return;
                holdFor = 0f; sent = true;
                int id = (int)me.playerClientId;
                if (Net.Messages.IsHost) HostFix(id);
                else Net.Messages.SendToHost("antenna.fix", 8, w => w.WriteValueSafe(id));
            }

            private bool MastVisible()
            {
                // 1.7.4: "an" reicht nicht, es muss wirklich ein Modell zu sehen sein – sonst schweben die LEDs ohne Mast
                return post != null && (OrbitOutside.Shown(post.gameObject) || OrbitOutside.MastShown());
            }

            /// <summary>Punkt auf der Außenfläche (Welt-z-Richtung dir) eines Mast-Kastens, aus den Mesh-Grenzen (geht auch,
            /// wenn der Mast gerade ausgeblendet ist). LED-Kugel (Radius 0,065) steckt zur Hälfte drin.</summary>
            private static Vector3? OnBox(Transform post, string name, float dir)
            {
                try
                {
                    var t = post != null ? post.Find(name) : null;
                    var mf = t != null ? t.GetComponent<MeshFilter>() : null;
                    if (mf == null || mf.sharedMesh == null) return null;
                    var b = mf.sharedMesh.bounds;
                    Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                    for (int k = 0; k < 8; k++)
                    {
                        var c = t.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z));
                        min = Vector3.Min(min, c); max = Vector3.Max(max, c);
                    }
                    var mid = (min + max) * 0.5f;
                    // Fläche in Schiffs-Vorwärtsrichtung (im Orbit = Welt-z), Mitte der Kastenhöhe
                    var fwd = t.root != null ? t.root.forward : Vector3.forward;
                    float half = Mathf.Abs(Vector3.Dot((max - min) * 0.5f, new Vector3(Mathf.Abs(fwd.x), Mathf.Abs(fwd.y), Mathf.Abs(fwd.z))));
                    return mid + fwd * dir * (half + 0.01f);
                }
                catch { return null; }
            }

            /// <summary>0.77.5 (LEDs links und rechts mittig an den Mast, nicht außen an den Kästen):
            /// Punkt auf der Mast-Stange (Cube.002) in halber Höhe, seitlich in Schiffs-Vorwärtsrichtung.
            /// Die Stangen-Dicke kommt aus den Mesh-Punkten (schmalste Höhenscheibe nahe der Mitte, Sprossen/Scheibe zählen nicht);
            /// ist das Mesh nicht lesbar, gilt 0,08 m.</summary>
            private static Vector3? OnPole(Transform post, float dir)
            {
                try
                {
                    var t = post != null ? post.Find("Cube.002") : null;
                    var mf = t != null ? t.GetComponent<MeshFilter>() : null;
                    if (mf == null || mf.sharedMesh == null) return null;
                    var mesh = mf.sharedMesh;
                    var fwd = t.root != null ? t.root.forward : Vector3.forward;
                    var up = t.root != null ? t.root.up : Vector3.up;
                    var b = mesh.bounds;
                    Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                    for (int k = 0; k < 8; k++)
                    {
                        var c = t.TransformPoint(new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z));
                        min = Vector3.Min(min, c); max = Vector3.Max(max, c);
                    }
                    var mid = (min + max) * 0.5f;
                    float y0 = Vector3.Dot(min, up), y1 = Vector3.Dot(max, up);
                    if (y0 > y1) { var tmp = y0; y0 = y1; y1 = tmp; }
                    float radius = 0.08f, height = y0 + (y1 - y0) * 0.68f;   // 0.77.6: Kasten-Mitte (8,61) lag im unteren Drittel der sichtbaren Stange (Test 0775) -> knapp über dem Teller
                    float cz = Vector3.Dot(mid, fwd);
                    if (mesh.isReadable)
                    {
                        const int N = 40;
                        var ext = new float[N]; var any = new bool[N];
                        foreach (var v in mesh.vertices)
                        {
                            var w = t.TransformPoint(v);
                            int i = Mathf.Clamp((int)((Vector3.Dot(w, up) - y0) / Mathf.Max(0.001f, y1 - y0) * N), 0, N - 1);
                            float e = Mathf.Abs(Vector3.Dot(w, fwd) - cz);
                            if (!any[i] || e > ext[i]) { ext[i] = e; any[i] = true; }
                        }
                        float minExt = float.MaxValue;
                        for (int i = 0; i < N; i++) if (any[i] && ext[i] > 0.01f) minExt = Mathf.Min(minExt, ext[i]);
                        if (minExt < float.MaxValue)
                        {
                            radius = minExt;
                            // Scheibe nahe der Mitte nehmen, die nur Stange ist (höchstens 1,5x so breit wie die schmalste)
                            int best = -1; float bd = float.MaxValue;
                            for (int i = 0; i < N; i++)
                                if (any[i] && ext[i] <= minExt * 1.5f) { float c = y0 + (i + 0.5f) / N * (y1 - y0); float dd = Mathf.Abs(c - height); if (dd < bd) { bd = dd; best = i; } }
                            if (best >= 0) { height = y0 + (best + 0.5f) / N * (y1 - y0); radius = ext[best]; }
                            // 0.79.4 (Bild 21.11.): LEDs saßen über dem Teller -> direkt UNTER den Teller (breiteste Scheibe des Masts)
                            int plate = -1; float pw = 0f;
                            for (int i = 0; i < N; i++) if (any[i] && ext[i] > minExt * 2f && ext[i] > pw) { pw = ext[i]; plate = i; }
                            if (plate >= 0)
                            {
                                int lo = plate;
                                while (lo > 0 && any[lo - 1] && ext[lo - 1] > minExt * 2f) lo--;
                                float under = y0 + (float)lo / N * (y1 - y0) - 0.07f;
                                if (under < height + 0.6f && under > height - 2f) height = under;
                                LethalFlowPlugin.Log.LogInfo($"Antennen-Wetter: Teller bei Scheibe {lo}..{plate} (Breite {pw * 2f:0.00} m), LEDs darunter.");
                            }
                        }
                    }
                    else height -= 0.68f;   // 0.79.5: ohne lesbares Mesh: unter den Teller (0.79.4 mit -0.45 saßen sie noch auf Tellerhöhe)
                    var p = mid + up * (height - Vector3.Dot(mid, up)) + fwd * dir * (radius + 0.02f);   // 0.79.6: LED (Radius 0,05) steckt zur Hälfte in der Stange, kein Spalt
                    LethalFlowPlugin.Log.LogInfo($"Antennen-Wetter: LED an der Stange (lesbar={mesh.isReadable}, Dicke {radius * 2f:0.00} m, Höhe {height:0.00}).");
                    return p;
                }
                catch { return null; }
            }

            private void Build(StartOfRound sor)
            {
                ship = sor.elevatorTransform;
                havePole = false; sent = false; holdFor = 0f;   // 1.7.4: neue Lobby, nichts vom alten Schiff behalten
                if (holder != null) Destroy(holder.gameObject);
                post = ship.Find("ShipModels2b/ShipLightsPost");
                if (post == null) foreach (var t in ship.GetComponentsInChildren<Transform>(true)) if (t.name == "ShipLightsPost") { post = t; break; }

                // 0.72 Test 0722: Im Orbit zeigt „Im All nach draußen“ (OrbitOutside) schon eine Mast-Kopie (LF_OrbitLightsPost) –
                // keine eigene Kopie mehr, die LED leuchtet, solange einer der beiden Masten sichtbar ist.

                holder = new GameObject("LethalFlow Antennen-LED").transform;
                holder.SetParent(ship, false);
                holder.position = MastCenter;
                holder.rotation = ship.rotation;
                var sh = Shader.Find("HDRP/Unlit");
                ledMats = new Material[2];
                for (int i = 0; i < 2; i++)   // je eine LED vorn und hinten am Mast
                {
                    var led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    led.name = "LED " + (i + 1);
                    DestroyImmediate(led.GetComponent<Collider>());
                    led.transform.SetParent(holder, false);
                    // 0.73.3 (LEDs schwebten neben dem Mast): direkt auf die Außenseite der beiden Kästen am Mast
                    // (Cube.004 vorn, Cube.003 hinten), halb eingelassen. Ohne Kästen wie bisher.
                    led.transform.position = OnPole(post, i == 0 ? 1f : -1f)
                                             ?? OnBox(post, i == 0 ? "Cube.004" : "Cube.003", i == 0 ? 1f : -1f)
                                             ?? MastCenter + Vector3.forward * (i == 0 ? 0.64f : -0.64f);
                    led.transform.localScale = Vector3.one * 0.1f;
                    var m = sh != null ? new Material(sh) { name = "LethalFlow Antennen-LED" } : null;
                    var r = led.GetComponent<Renderer>();
                    if (m != null) { r.material = m; ledMats[i] = r.material; }
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                var lgo = new GameObject("LED Licht");
                lgo.transform.SetParent(holder, false);
                ledLight = lgo.AddComponent<Light>();
                ledLight.type = LightType.Point; ledLight.range = 2.5f; ledLight.shadows = LightShadows.None;
                // 0.77.9: Stelle für "Antenne reparieren" = Mitte zwischen den beiden LEDs (an der Stange)
                Vector3 sum = Vector3.zero; int n = 0;
                foreach (Transform c in holder) if (c.name.StartsWith("LED ")) { sum += c.position; n++; }
                if (n > 0) { poleLocal = ship.InverseTransformPoint(sum / n); havePole = true; }
                holder.gameObject.SetActive(false);
                LethalFlowPlugin.Log.LogInfo($"Antennen-Wetter: LED gebaut (Mast {(post != null ? "gefunden" : "FEHLT")}, lokal {holder.localPosition}).");
            }
        }
    }
}

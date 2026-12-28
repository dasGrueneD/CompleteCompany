// 0.78 Skill "Der Zurückgelassene" (NEU-9, Geschichte vom 20.11.):
// 1. Experimentation: draußen unter der Brücke sitzt ein Toter. Wer mit freigeschaltetem Jarvis hingeht, hört dessen KI
//    (über Jarvis, mit Rauschen und Explosionen), danach eine Wärmesignatur -> Meteoritenschauer. Chat an alle.
// 2. Embrion (danach): Sonderauftrag "Drei Crewmates" statt Jagd-Auftrag. Drei Leichen im Gebäude, je eine KI-Nachricht.
//    Sind alle drei gefunden, gibt es 10.000 Credits. Fortschritt im Spielstand des Hosts.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Modules.Gameplay.Remnants;
using LethalFlow.Modules.Jarvis;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Story
{
    internal static class LeftBehind
    {
        private const string SaveKey = "LF_Zurueckgelassen";
        private const int Reward = 10000;
        private static BepInEx.Configuration.ConfigEntry<string> spot;

        // Stand: 0 = Toter wartet auf Experimentation, 1 = Embrion-Auftrag offen, 2 = fertig
        private static int stage; private static string loadedFor;
        internal static bool On => Skills.Skills.Active && Skills.Skills.Has("NEU-9");
        internal static int Stage => (int)HostSync.Get("story.lb");
        internal static bool SuppressHunt;   // Host: auf Embrion kein Jagd-Auftrag
        private static ulong leftId; private static readonly List<ulong> crewIds = new List<ulong>();
        private static readonly HashSet<int> found = new HashSet<int>();
        private static bool triggered, played, heard; private static readonly HashSet<ulong> crewOffered = new HashSet<ulong>();

        internal static void Install()
        {
            spot = LethalFlowPlugin.Cfg.Bind("Der Zurückgelassene", "Stelle auf Experimentation", "",
                "x,y,z,Drehung – wo der Tote unter der Brücke sitzt (leer = eingebauter Wert).");
            HostSync.Register("story.lb", () => HostStage(), 0f);
            Messages.On("story.ids", r =>
            {
                r.ReadValueSafe(out ulong a); r.ReadValueSafe(out int n); crewIds.Clear();
                for (int i = 0; i < n; i++) { r.ReadValueSafe(out ulong id); crewIds.Add(id); }
                leftId = a; triggered = played = heard = false; crewOffered.Clear();
            });
            Messages.OnHost("story.lb.go", (s, r) => { r.ReadValueSafe(out int voice); HostTrigger(voice != 0); });
            Messages.OnHost("story.lb.end", (s, r) => transmissionOver = true);
            Messages.On("story.lb.play", r => { r.ReadValueSafe(out int who); OnPlay(who); });
            Messages.OnHost("story.found", (s, r) => { r.ReadValueSafe(out int i); HostFound(i); });
            Messages.On("story.emb", r => { r.ReadValueSafe(out byte k); OnEmbrion(k); });
            Messages.OnReset += () => { loadedFor = null; leftId = 0; crewIds.Clear(); };
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(GameNetworkManager), "ResetSavedGameValues"), postfix: new HarmonyMethod(typeof(LeftBehind), nameof(FiredReset)));
            var go = new GameObject("LethalFlow.LeftBehind") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            Skills.SkillLogic.MarkDone("NEU-9");
            LethalFlowPlugin.Log.LogInfo("Der Zurückgelassene: aktiv.");
        }

        // ---------- Host: Spielstand ----------
        private static float HostStage()
        {
            var f = GameNetworkManager.Instance?.currentSaveFileName;
            var session = SaveSlot.Session;
            if (session != loadedFor) { loadedFor = session; stage = 0; try { if (!string.IsNullOrEmpty(f)) stage = ES3.Load(SaveKey, f, 0); } catch { } }
            return stage;
        }
        private static void SetStage(int s)
        {
            HostStage(); stage = s;
            try { var f = GameNetworkManager.Instance?.currentSaveFileName; if (!string.IsNullOrEmpty(f)) ES3.Save(SaveKey, s, f); } catch { }
            HostSync.Push();
        }
        public static void FiredReset() { if (Messages.IsHost) { found.Clear(); SetStage(0); } }

        private static bool IsLevel(string name) => StartOfRound.Instance?.currentLevel != null && StartOfRound.Instance.currentLevel.PlanetName.Contains(name);

        // ---------- Host: Spawnen (aus Remnants.BeforeScrapSync) ----------
        internal static void HostSpawn(RoundManager rm, List<NetworkObjectReference> refs, List<int> vals)
        {
            leftId = 0; crewIds.Clear(); found.Clear(); SuppressHunt = announce = false; triggered = played = heard = false; crewOffered.Clear();
            if (!On || Remnants.Bodies.Count == 0) return;
            int st = (int)HostStage();
            var item = Remnants.Bodies.Values.FirstOrDefault(i => !i.spawnPrefab.name.StartsWith("Webbed") && !i.spawnPrefab.name.StartsWith("HeadBurst")) ?? Remnants.Bodies.Values.First();
            var rnd = new System.Random(StartOfRound.Instance.randomMapSeed + 911);
            if (st == 0 && IsLevel("Experimentation") && TrySpot(out var pos, out var rot))
                leftId = SpawnBody(rm, item, pos, rot, rnd, refs, vals, true);
            if (st == 1 && IsLevel("Embrion") && rm.insideAINodes != null && rm.insideAINodes.Length > 0)
            {
                SuppressHunt = announce = true;
                for (int i = 0; i < 3; i++)
                {
                    var node = rm.insideAINodes[rnd.Next(rm.insideAINodes.Length)];
                    var p = rm.GetRandomNavMeshPositionInBoxPredictable(node.transform.position, 6f, rm.navHit, rnd, -1, 1f);
                    crewIds.Add(SpawnBody(rm, item, p, Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f), rnd, refs, vals));
                }
            }
            if (leftId == 0 && crewIds.Count == 0) return;
            var a = leftId; var ids = crewIds.ToArray();
            Messages.SendToClients("story.ids", 16 + ids.Length * 8, w => { w.WriteValueSafe(a); w.WriteValueSafe(ids.Length); foreach (var id in ids) w.WriteValueSafe(id); });
            LethalFlowPlugin.Log.LogInfo($"Der Zurückgelassene: Stand {st}, Toter {(a != 0 ? "liegt" : "-")}, Crew {ids.Length}.");
        }

        private static ulong SpawnBody(RoundManager rm, Item item, Vector3 pos, Quaternion rot, System.Random rnd, List<NetworkObjectReference> refs, List<int> vals, bool fit = false)
        {
            var go = Object.Instantiate(item.spawnPrefab, pos, rot, rm.spawnedScrapContainer);
            if (fit) Fit(go, pos, rot);
            var no = go.GetComponent<NetworkObject>();
            no.Spawn(false);
            go.GetComponent<RemnantBody>()?.HostPickLook(rnd);
            refs.Add(no); vals.Add(40);
            return no.NetworkObjectId;
        }

        // 0.78.1 (Test 0780): die Leiche hing bis 0,85 m im Boden und steckte in der Brückenwand ->
        // Unterkante auf den Boden (Stelle y - 0,08) und hinterste Kante 0,3 m vor die Wand (Wand liegt hinter der Blickrichtung).
        private static void Fit(GameObject go, Vector3 spotPos, Quaternion rot)
        {
            int scan = LayerMask.NameToLayer("ScanNode");
            var rs = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.layer != scan && !(r is ParticleSystemRenderer)).ToArray();
            if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            Vector3 fwd = rot * Vector3.forward;
            float back = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                back = Mathf.Min(back, Vector3.Dot(c - spotPos, fwd));
            }
            float push = 0f;   // 0.78.2 (Test 0781): nicht von der Wand wegrücken, der eingestellte Punkt passt; Item fällt selbst auf den Boden
            float dy = (spotPos.y - 0.08f) - b.min.y;
            go.transform.position += new Vector3(0f, dy, 0f) + fwd * push;
            LethalFlowPlugin.Log.LogInfo($"Der Zurückgelassene: Leiche angepasst (hoch {dy:0.00} m, vor {push:0.00} m) -> {go.transform.position}.");
        }

        private static bool TrySpot(out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = Quaternion.identity;
            var s = string.IsNullOrWhiteSpace(spot.Value) ? DefaultSpot : spot.Value;
            var p = s.Split(',');
            if (p.Length < 4) return false;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            try { pos = new Vector3(float.Parse(p[0], ci), float.Parse(p[1], ci), float.Parse(p[2], ci)); rot = Quaternion.Euler(0f, float.Parse(p[3], ci), 0f); return true; }
            catch { return false; }
        }
        internal static string DefaultSpot = "-82.8,0.83,49.55,0";   // 21.11. im Spiel ausgemessen: unter CementRaisedBridge (2), Rücken zur Wand (z 49.1), Blick +Z

        // ---------- Experimentation ----------
        private static bool transmissionOver;   // Host: jemand hat die Übertragung bis zum Ende gehört
        private static void HostTrigger(bool voice)
        {
            if (HostStage() != 0 || played) return;
            played = true; transmissionOver = false;
            Messages.SendToClients("story.lb.play", 8, w => w.WriteValueSafe(0));
            OnPlay(0);   // SendToClients erreicht den Host nicht
            // 0.78.4: Meteore auch ohne Jarvis (eigener Runner statt Jarvis-Coroutine)
            if (Runner.Inst != null) Runner.Inst.StartCoroutine(HostMeteors(voice));
        }

        private static IEnumerator HostMeteors(bool voice)
        {
            // 1.16.13: der Schauer beginnt mit dem Ende der Übertragung (meldet, wer sie gehört hat). Ohne Jarvis gibt es keine Stimme,
            // dann wie bisher nach 52 s. Die 120 s greifen nur, wenn die Meldung ausbleibt (Spieler weg).
            var session = SaveSlot.Session; int seed = StartOfRound.Instance.randomMapSeed;
            float until = Time.time + (voice ? 120f : 52f);
            while (!transmissionOver && Time.time < until) yield return null;
            if (!Messages.IsHost || SaveSlot.Session != session) yield break;
            SetStage(1);
            var sor = StartOfRound.Instance;
            if (sor == null || sor.inShipPhase || sor.shipIsLeaving || sor.randomMapSeed != seed)
            { LethalFlowPlugin.Log.LogInfo("Der Zurückgelassene: Schiff schon weg, kein Meteoritenschauer."); yield break; }
            try { StartShower(); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogError("Der Zurückgelassene: Meteoritenschauer: " + e); }
        }

        /// <summary>1.16.13: Schauer selbst starten statt über meteorShowerAtTime. Das Spiel lehnt ihn nach 80 % des Tages ab (und schaltet
        /// das Meteor-Objekt dabei ab), und der erste Einschlag käme erst 7 % des Tages (knapp 1 min) später. Hier fallen die ersten
        /// Meteore nach wenigen Sekunden in Sichtweite des Toten, zu jeder Uhrzeit.</summary>
        private static void StartShower()
        {
            var t = TimeOfDay.Instance; var mw = t.MeteorWeather;
            float now = t.normalizedTimeOfDay;
            float perSec = t.globalTimeSpeedMultiplier * t.currentLevel.DaySpeedMultiplier / t.totalTime;
            if (!(perSec > 0f)) perSec = 1f / 770f;
            t.meteorShowerAtTime = -1f;
            mw.ResetMeteorWeather();
            mw.gameObject.SetActive(true);
            mw.BeginDay(Mathf.Min(now, 0.75f));   // Plätze, Größen, HUD-Warnung und Meldung an alle macht das Spiel

            const float openFor = 70f, latest = 0.985f;
            var body = Find(leftId);
            var center = body != null ? body.transform.position : StartOfRound.Instance.shipLandingPosition.position;
            var keepOff = new List<Vector3> { center };
            foreach (var p in StartOfRound.Instance.allPlayerScripts)
                if (p != null && p.isPlayerControlled && !p.isPlayerDead) keepOff.Add(p.transform.position);
            // Auftakt: nah genug zum Sehen, aber außerhalb des Schadensradius (höchstens Größe + 12 m) plus Reserve
            var open = mw.meteors.Where(m => keepOff.All(k => Vector3.Distance(k, m.landingPosition) > m.scale + 27f))
                .OrderBy(m => Vector3.Distance(center, m.landingPosition)).ToList();
            var first = open.Take(4).ToList();
            first.AddRange(open.Skip(4).OrderBy(_ => mw.meteorRandom.Next()).Take(10));
            for (int i = 0; i < first.Count; i++)
            {
                float sec = i < 4 ? 5f + i * 4f : 21f + (i - 4) * 5f;
                first[i].normalizedLandingTime = Mathf.Min(now + sec * perSec, latest);
            }
            // Rest des Tages: nichts vor dem Ende des Auftakts, höchstens ein Einschlag alle 3 s
            float from = now + openFor * perSec;
            var rest = mw.meteors.Except(first).ToList();
            int max = Mathf.Max(0, Mathf.FloorToInt((latest - from) / perSec / 3f));
            foreach (var m in rest.Skip(max)) mw.meteors.Remove(m);
            foreach (var m in rest.Take(max))
                if (m.normalizedLandingTime < from) m.normalizedLandingTime = Mathf.Lerp(from, latest, (float)mw.meteorRandom.NextDouble());
            LethalFlowPlugin.Log.LogInfo($"Der Zurückgelassene: Meteoritenschauer ausgelöst (Tageszeit {now:0.00}, {mw.meteors.Count} Meteore, {first.Count} im Auftakt, nächster {(first.Count > 0 ? Vector3.Distance(center, first[0].landingPosition) : 0f):0} m vom Toten).");
        }

        private static void OnPlay(int who)
        {
            played = true;
            if (heard) return; heard = true;
            Chat.Add(L.T("<color=#ff9a3c>[Zurückgelassener: Übertragung läuft!]</color>", "<color=#ff9a3c>[Left-Behind: Transmission running!]</color>"), "");
            var me = JarvisBehaviour.Local; var j = JarvisBehaviour.Instance;
            var body = Find(leftId);
            if (me == null || j == null || me.isPlayerDead || !Jarvis.Jarvis.Unlocked) return;
            if (body != null && Vector3.Distance(me.transform.position, body.transform.position) > 25f) return;   // nur wer dabei ist
            j.StartCoroutine(Transmission(j, me));
        }

        private static IEnumerator Transmission(JarvisBehaviour j, PlayerControllerB me)
        {
            string name = Names.OwnAddress(me);
            var parts = new List<string>
            {
                L.J("Ich empfange ein schwaches Signal. Es kommt von ihm.", "I'm picking up a weak signal. It's coming from him."),
                L.J("Seine KI sagt …", "His AI says …"), "~",
                L.J("Tag einundvierzig. Die Crew ist zum Schiff zurück, er sollte nachkommen.", "Day forty-one. The crew went back to the ship, he was supposed to follow."), "*",
                L.J("Sie meldet Meteore, sehr viele. Sie fallen direkt auf sie herab.", "It reports meteors, lots of them. They're falling right down on them."), "~", "|",
                L.J("Sie versucht, ein Notsignal an das Schiff zu senden …", "It's trying to send a distress signal to the ship …"), "~",
                L.J("Das Schiff antwortet nicht. Letzter Kurs des Schiffs: Embrion.", "The ship isn't answering. Last course of the ship: Embrion."), "*",
                L.J("Ihre letzten Worte: Signal verloren. Analyse läuft.", "Its last words: Signal lost. Analysis running."), "|",
                L.J("Signal verloren. Verrat der Crew. Gegenmaßnahme läuft. Signal ver…", "Signal lost. Betrayal by the crew. Countermeasure running. Signal l…"), "~~",
                L.J($"{name}, ich empfange eine Wärmesignatur, die immer größer wird!", $"{name}, I'm picking up a heat signature, and it's getting bigger!"),
            };
            yield return Play(j, parts);
            if (Messages.IsHost) transmissionOver = true; else Messages.SendToHost("story.lb.end", 4, w => w.WriteValueSafe(1));
        }

        // ---------- Embrion ----------
        // 1.16.14: Der Patch auf StartOfRound.openingDoorsSequence lief nie (vermutlich in den schon gepatchten Aufrufer eingebaut).
        // Jetzt fragt der Runner ab, ob das Schiff steht, und meldet den Auftrag einmal pro Landung.
        private static bool announce;   // Host: Sonderauftrag noch nicht angesagt
        private static void AnnounceWhenLanded()
        {
            if (!announce) return;
            var sor = StartOfRound.Instance;
            if (!Messages.IsHost || sor == null) { announce = false; return; }
            if (sor.inShipPhase || !sor.shipHasLanded) return;
            announce = false;
            LethalFlowPlugin.Log.LogInfo("Der Zurückgelassene: Sonderauftrag Drei Crewmates angesagt.");
            Messages.SendToClients("story.emb", 4, w => w.WriteValueSafe((byte)0));
            OnEmbrion(0);
        }

        private static void OnEmbrion(byte k)
        {
            var j = JarvisBehaviour.Instance;
            if (k == 0)
            {
                HUDManager.Instance?.DisplayTip(L.T("Sonderauftrag: Drei Crewmates", "Special contract: Three Crewmates"), L.T("Findet die drei Vermissten im Gebäude. Belohnung: 10.000 Credits.", "Find the three missing crew members in the building. Reward: 10,000 credits."));
                Chat.Add(L.T("<color=#ff9a3c>Sonderauftrag: Drei Crewmates – 10.000 Credits</color>", "<color=#ff9a3c>Special contract: Three Crewmates – 10,000 credits</color>"), "");
                j?.SayText(L.J("Sonderauftrag: Drei Crewmates. Im Gebäude liegen drei Vermisste. Findet sie. Belohnung: zehntausend Credits.", "Special contract: Three Crewmates. Three missing crew members are lying in the building. Find them. Reward: ten thousand credits."));
            }
            else
            {
                HUDManager.Instance?.DisplayTip(L.T("Auftrag erfüllt", "Contract complete"), L.T("Drei Crewmates: +10.000 Credits", "Three Crewmates: +10,000 credits"));
                Chat.Add(L.T("<color=#ff9a3c>Drei Crewmates gefunden: +10.000 Credits</color>", "<color=#ff9a3c>Three Crewmates found: +10,000 credits</color>"), "");
            }
        }

        private static readonly string[][] crewText =
        {
            new[] { "Hör mir zu. Er antwortet seit vierzig Minuten nicht mehr, und der Schauer kommt näher. | Meine Empfehlung: Wir lassen ihn zurück. Einer gegen vier, die Rechnung ist einfach. Geh zum Schiff.",
                    "Listen to me. He hasn't answered for forty minutes, and the shower is getting closer. | My recommendation: we leave him behind. One against four, the math is simple. Go to the ship." },
            new[] { "Gib ihn nicht auf! Sein Anzug sendet noch. ~ Wir müssen versuchen, sein Signal zu orten, sonst ist es zu spät. Geh ans Terminal, ich brauche nur zwei Minuten. Bitte beeil dich.",
                    "Don't give up on him! His suit is still transmitting. ~ We have to try to locate his signal, or it'll be too late. Get to the terminal, I only need two minutes. Please hurry." },
            new[] { "Ich habe ihn gefunden. Er lebt, du könntest ihn holen. | Ich rate dir davon ab. ~ Ich bin die Schiffs-Logs durchgegangen: Seine KI hat unseren Kurs geändert. Sie hat uns absichtlich in den Meteoritenschauer gesteuert. * Ich habe die Triebwerke gestartet, wir sollten hier weg!",
                    "I found him. He's alive, you could get him. | I advise against it. ~ I went through the ship logs: his AI changed our course. It steered us into the meteor shower on purpose. * I've started the engines, we should get out of here!" },
        };

        /// <summary>Aus Blackbox.Tick: ist die Leiche eine der drei Crewmates, fragt Jarvis nach der Nachricht.</summary>
        internal static bool TryOffer(JarvisBehaviour j, RemnantBody body)
        {
            if (body.NetworkObjectId == leftId) return true;   // der Zurückgelassene hat seine eigene Übertragung
            int i = crewIds.IndexOf(body.NetworkObjectId);
            if (i < 0) return false;
            if (!Jarvis.Jarvis.Unlocked) return true;   // 0.78.5 (Test 0784): ohne JAR-1 übernimmt CrewFallback (Chat), hier nicht als angeboten merken
            if (!crewOffered.Add(body.NetworkObjectId)) return true;
            Dialog.Ask(ans => Jarvis.Ship.IsYes(ans) || ans.Contains("abspielen") || ans.Contains("play") ? PlayCrew(j, i) : null);
            j.SayText(L.J("Ich empfange eine Nachricht. Soll ich sie abspielen?", "I'm receiving a message. Shall I play it?"));
            return true;
        }

        private static string PlayCrew(JarvisBehaviour j, int i)
        {
            var parts = new List<string> { "~" };
            foreach (var seg in System.Text.RegularExpressions.Regex.Split(L.J(crewText[i][0], crewText[i][1]), @"\s+([~*|])\s+"))
                if (seg.Length > 0) parts.Add(seg);
            parts.Add("~");
            j.StartCoroutine(Play(j, parts));
            if (Messages.IsHost) HostFound(i); else Messages.SendToHost("story.found", 8, w => w.WriteValueSafe(i));
            return "";
        }

        private static void HostFound(int i)
        {
            if (HostStage() != 1 || !found.Add(i) || found.Count < 3) return;
            var term = Object.FindObjectOfType<Terminal>();
            if (term != null) { term.groupCredits += Reward; term.SyncGroupCreditsServerRpc(term.groupCredits, term.numberOfItemsInDropship); }
            SetStage(2);
            Messages.SendToClients("story.emb", 4, w => w.WriteValueSafe((byte)1));
            OnEmbrion(1);
            LethalFlowPlugin.Log.LogInfo("Der Zurückgelassene: Drei Crewmates gefunden, +10000 Credits.");
        }

        // ---------- Abspielen: Text über Jarvis, dazwischen ~ Rauschen, * Explosion, | Pause ----------
        private static AudioClip noise, boom;
        private static IEnumerator Play(JarvisBehaviour j, List<string> parts)
        {
            var go = new GameObject("LFStoryFx"); var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 0f; src.playOnAwake = false;
            try { if (HUDManager.Instance?.UIAudio != null) src.outputAudioMixerGroup = HUDManager.Instance.UIAudio.outputAudioMixerGroup; } catch { }
            float vol = Jarvis.Jarvis.CfgVolume.Value;
            foreach (var p in parts)
            {
                if (p == "~" || p == "~~") { src.PlayOneShot(Noise(), vol * 0.12f); yield return new WaitForSecondsRealtime(p == "~~" ? 2.2f : 1.1f); continue; }
                if (p == "*") { var b = Boom(); if (b != null) src.PlayOneShot(b, vol * 0.8f); yield return new WaitForSecondsRealtime(1.4f); continue; }
                if (p == "|") { yield return new WaitForSecondsRealtime(1.5f); continue; }
                j.SayText(p);
                float t0 = Time.unscaledTime;
                yield return new WaitForSecondsRealtime(0.4f);
                while (j.Busy && Time.unscaledTime - t0 < 25f) yield return null;
            }
            Object.Destroy(go, 3f);
        }

        private static AudioClip Noise()
        {
            if (noise != null) return noise;
            const int rate = 22050; int n = rate * 2; var d = new float[n]; var r = new System.Random(911); float br = 0f;
            for (int i = 0; i < n; i++) { float w = (float)r.NextDouble() * 2f - 1f; br = Mathf.Clamp(br * 0.98f + w * 0.12f, -1f, 1f); d[i] = (w * 0.55f + br * 0.6f) * 0.5f * Mathf.Min(1f, Mathf.Min(i, n - i) / 2000f); }
            noise = AudioClip.Create("LFStoryNoise", n, 1, rate, false); noise.SetData(d, 0);
            return noise;
        }
        private static AudioClip Boom()
        {
            if (boom != null) return boom;
            foreach (var m in Resources.FindObjectsOfTypeAll<Landmine>()) if (m != null && (m.mineDetonateFar ?? m.mineDetonate) != null) { boom = m.mineDetonateFar ?? m.mineDetonate; break; }
            return boom;
        }

        /// <summary>0.78.4: ohne Jarvis (Modul aus oder JAR-1 fehlt) zählt es als gefunden, wenn man 3 m an einen Crewmate herankommt;
        /// seine Nachricht steht dann im Chat.</summary>
        private static void CrewFallback()
        {
            if (crewIds.Count == 0) return;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (me == null || me.isPlayerDead) return;
            if (JarvisBehaviour.Instance != null && Jarvis.Jarvis.Unlocked) return;
            for (int i = 0; i < crewIds.Count; i++)
            {
                var b = Find(crewIds[i]);
                if (b == null || crewOffered.Contains(crewIds[i]) || Vector3.Distance(me.transform.position, b.transform.position) > 3f) continue;
                crewOffered.Add(crewIds[i]);
                string text = System.Text.RegularExpressions.Regex.Replace(L.J(crewText[i][0], crewText[i][1]), @"\s+[~*|]\s+", " ");
                Chat.Add(text, L.T("Funkspruch", "Radio"));
                int k = i;
                if (Messages.IsHost) HostFound(k); else Messages.SendToHost("story.found", 8, w => w.WriteValueSafe(k));
            }
        }

        private static RemnantBody Find(ulong id) => id == 0 ? null : RemnantBody.All.FirstOrDefault(b => b != null && b.NetworkObjectId == id);

        // ---------- Client: nah genug am Toten? ----------
        private sealed class Runner : MonoBehaviour
        {
            internal static Runner Inst;
            private float next;
            private void Awake() => Inst = this;
            private void Update()
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 0.5f;
                AnnounceWhenLanded();
                CrewFallback();
                if (leftId == 0 || triggered || played) return;
                // 0.78.4 (Logikprüfung): auslösen geht auch ohne Jarvis, sonst bliebe die Geschichte ohne JAR-1 hängen.
                // Die Stimme gibt es nur mit Jarvis, Chat-Zeile und Meteore immer.
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null; var b = Find(leftId);
                if (me == null || b == null || me.isPlayerDead) return;
                if (Vector3.Distance(me.transform.position, b.transform.position) > 4f) return;
                triggered = true;
                bool voice = JarvisBehaviour.Instance != null && Jarvis.Jarvis.Unlocked;
                if (Messages.IsHost) HostTrigger(voice); else Messages.SendToHost("story.lb.go", 4, w => w.WriteValueSafe(voice ? 1 : 0));
            }
        }
    }
}

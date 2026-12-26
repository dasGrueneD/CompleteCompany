// Jarvis: KI-Begleiter ohne Internet (eigener Code, 0.14).
// Hört per Hotword ("Jarvis") und/oder Taste zu, versteht feste Befehle (Vosk) und antwortet mit Pavoque (Piper).
// Leitlinie: Das Spiel bleibt geheimnisvoll. Jarvis liest nur Werte, die man selbst sehen könnte, und alles über
// andere Spieler nur als vagen Hinweis mit Schiffsverbindung. Plan: analyse/jarvis-befehlskatalog.md.
//
// Ordner: plugins/LethalFlow/jarvis/{vosk,model,piper,voice}. Fehlt etwas, bleibt Jarvis aus.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dissonance.Audio.Capture;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal enum Trigger { Hotword, Taste, Beides }
    internal enum JarvisOutput { NurStimme, StimmeUndChat, NurChat }

    internal static class Jarvis
    {
        internal const string Section = "Jarvis";
        internal static ConfigEntry<Trigger> CfgTrigger;
        internal static ConfigEntry<string> CfgHotword, CfgKey, CfgNick, CfgAliases;
        internal static Menu.FlowKey KeyTalk;
        internal static ConfigEntry<float> CfgVolume, CfgSpeed, CfgHotwordConf, CfgListenSeconds;
        internal static ConfigEntry<bool> CfgMonsterWarn;
        internal static ConfigEntry<HudModel> CfgIndicator;
        internal static ConfigEntry<float> CfgChatHide, CfgSaleChance;
        internal static ConfigEntry<bool> CfgRadio, CfgWarnings, CfgLogHeard, CfgWalkieOnly, CfgBuyConfirm, CfgShipCmds, CfgLeverCmd;
        internal static ConfigEntry<JarvisOutput> CfgOutput;
        internal enum Address { Sir, Mam, Rufname }
        internal static ConfigEntry<Address> CfgAddress;
        internal static ConfigEntry<float> CfgShipRange;
        internal static ConfigEntry<bool> CfgShare, CfgHearOthers, CfgShareAllowed, CfgBlackboxRecord, CfgBlackboxOffer;

        internal static string Dir;
        internal static IntPtr Model;
        internal static Listener Ear;
        /// <summary>0.71 Skill "Funk-Grundmodul" (JAR-1): ohne ihn hört, spricht und zeigt Jarvis nichts. Klassik = immer an.</summary>
        internal static bool Unlocked => !Skills.Skills.Active || Skills.Skills.Has("JAR-1");
        internal static Speaker Voice;
        internal static readonly ConcurrentQueue<Action> MainThread = new ConcurrentQueue<Action>();

        /// <summary>Große Dateien werden in Teilen ausgeliefert (name.part01, name.part02 ...). Beim ersten Start zusammensetzen.</summary>
        private static void JoinParts(string root)
        {
            foreach (var first in Directory.GetFiles(root, "*.part01", SearchOption.AllDirectories))
            {
                var target = first.Substring(0, first.Length - ".part01".Length);
                try
                {
                    var parts = new System.Collections.Generic.List<string>();
                    for (int i = 1; ; i++)
                    {
                        var p = target + ".part" + i.ToString("00");
                        if (!File.Exists(p)) break;
                        parts.Add(p);
                    }
                    var tmp = target + ".joining";
                    using (var o = File.Create(tmp))
                        foreach (var p in parts) using (var s = File.OpenRead(p)) s.CopyTo(o);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(tmp, target);
                    foreach (var p in parts) File.Delete(p);
                    LethalFlowPlugin.Log.LogInfo($"[Jarvis] {Path.GetFileName(target)} aus {parts.Count} Teilen zusammengesetzt.");
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogError($"[Jarvis] Zusammensetzen von {Path.GetFileName(target)} fehlgeschlagen: {e.Message}"); }
            }
        }

        /// <summary>„Anzeige“ war bis 1.10 ein Schalter (true/false) und ist jetzt eine Auswahl. Der alte Wert wird übernommen: true = Oszilloskop, false = Aus.</summary>
        private static ConfigEntry<HudModel> BindModel(ConfigFile c)
        {
            var raw = c.Bind(Section, "Anzeige", "", "");   // Rohtext aus der Datei, leer = noch kein Eintrag
            string old = raw.Value.Trim();
            c.Remove(raw.Definition);
            var e = c.Bind(Section, "Anzeige", HudModel.Oszilloskop, "Jarvis-Anzeige oben links: zeigt, ob Jarvis still ist, zuhört, spricht oder auf Ja/Nein wartet. Aus = keine Anzeige, der Chat sitzt dann unten links wie im Spiel. Oszilloskop = Linie unter der Ausdauer mit dem Chat darunter. Linse = Kameraauge mit Leben und Ausdauer als Ring, beim Sprechen erscheint ein Pixel-Gesicht. Visierrand = Leben und Ausdauer als Linien in der Bildschirmecke.");
            if (old.Equals("false", StringComparison.OrdinalIgnoreCase)) e.Value = HudModel.Aus;
            else if (Enum.TryParse(old, true, out HudModel m) && Enum.IsDefined(typeof(HudModel), m)) e.Value = m;
            return e;
        }

        public static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            CfgTrigger = c.Bind(Section, "Auslöser", Trigger.Beides, "Wie Jarvis zuhört: Hotword (immer mithören, reagiert auf das Wort), Taste (nur solange die Taste gedrückt ist) oder Beides.");
            CfgHotword = c.Bind(Section, "Hotword", "jarvis", "Das Wort, auf das Jarvis hört (klein geschrieben, muss im deutschen Wörterbuch der Spracherkennung stehen; im Log steht, ob es erkannt wird).");
            CfgKey = c.Bind(Section, "Taste", "J", "Alt: steht jetzt im Modify-Flow-Reiter „Tasten“ ([Tasten] jarvis). Wird nur beim ersten Start mit 0.68 übernommen.");
            // 0.68: Taste zum Sprechen im Reiter „Tasten“, alter Wert (Unity-Key-Name) wird einmal übernommen
            KeyTalk = Menu.FlowKeys.Register("jarvis", L.T("Jarvis: Taste zum Sprechen", "Jarvis: push-to-talk key"), L.T("Gedrückt halten, sprechen, loslassen.", "Hold, speak, release."), "Spieler", "<Keyboard>/j", "",
                CfgKey.Value != "J" ? Menu.FlowKeys.FromKeyName(CfgKey.Value) : null);
            // 0.19.1: Rufname und Anrede sind persönlich. Sie liegen nicht im Profil (das wird per Profil-Code an Freunde weitergegeben,
            // dann hieß jeder wie der Ersteller des Profils), sondern in einer eigenen Datei neben den Spielständen dieses PCs.
            var personal = Mates.Personal;
            CfgNick = personal.Bind(Section, "Rufname", "", "Wie Jarvis dich nennt und wie die anderen dich in Befehlen nennen (leer = Steam-Name). Wird an die Mitspieler verteilt.");
            CfgAliases = c.Bind(Section, "Namen-Aliase", "", "Andere Wörter für Mitspieler-Namen, falls die Spracherkennung einen Namen nicht kennt. Form: Name=wort1,wort2; Name2=wort3 (z. B. [Mitspieler]=wort1,wort2).");
            CfgVolume = c.Bind(Section, "Lautstärke", 0.9f, new ConfigDescription("Lautstärke der Stimme.", new AcceptableValueRange<float>(0f, 1f)));
            CfgSpeed = c.Bind(Section, "Sprechtempo", 1.1f, new ConfigDescription("1 = normal, größer = schneller.", new AcceptableValueRange<float>(0.5f, 2f)));
            CfgRadio = c.Bind(Section, "Funk-Klang", true, "Stimme klingt wie über Funk (etwas blechern).");
            CfgOutput = c.Bind(Section, "Ausgabe", JarvisOutput.NurStimme, "Nur Stimme: wie bisher. StimmeUndChat: jeder Satz steht auch in deinem Chat. NurChat: nur Chat, keine Sprachausgabe auf diesem PC. Nur du siehst die Zeilen.");
            CfgWarnings = c.Bind(Section, "Warnungen", true, "Jarvis meldet sich von selbst (wenig Leben, schwache Batterie, spät, zu schwer, Quote voll).");
            CfgIndicator = BindModel(c);
            Sonar.Install(c, Section);
            CfgChatHide = c.Bind(Section, "Chat ausblenden nach (Sekunden)", 10f, new ConfigDescription("So lange bleibt der Chat nach einer neuen Nachricht sichtbar, dann blendet er ganz aus (nur mit Anzeige an).", new AcceptableValueRange<float>(2f, 60f)));
            CfgSaleChance = c.Bind(Section, "Sale von allein ansagen (%)", 33f, new ConfigDescription("Beim Landen sagt Jarvis mit dieser Wahrscheinlichkeit von selbst die Shop-Angebote an (nur wenn es welche gibt; 0 = nie, 100 = immer).", new AcceptableValueRange<float>(0f, 100f)));
            CfgMonsterWarn = c.Bind(Section, "Monster-Warnungen", true, "Jarvis warnt von selbst, wenn ein Monster nah ist (gescannte beim Namen).");
            CfgHotwordConf = c.Bind(Section, "Hotword-Sicherheit", 0.75f, new ConfigDescription("Wie sicher die Erkennung beim Hotword sein muss (höher = weniger Fehlalarme).", new AcceptableValueRange<float>(0.3f, 1f)));
            CfgListenSeconds = c.Bind(Section, "Zuhören nach Hotword (Sekunden)", 8f, new ConfigDescription("So lange wartet Jarvis nach dem Hotword auf einen Befehl.", new AcceptableValueRange<float>(2f, 15f)));
            CfgLogHeard = c.Bind(Section, "Erkanntes ins Log", true, "Schreibt jeden erkannten Satz ins BepInEx-Log (zum Testen).");
            CfgWalkieOnly = c.Bind(Section, "Nachrichten nur mit Walkie", true, "HOST-Einstellung: Nachrichten an Mitspieler gehen nur mit eingeschaltetem Walkie-Talkie oder im Schiff (Senden und Empfangen).");
            HostSync.Register("jarvis.walkie", () => CfgWalkieOnly.Value ? 1f : 0f, 1f);
            CfgAddress = personal.Bind(Section, "Anrede", Address.Sir, "Wie Jarvis dich nennt: Sir, Mam oder Rufname (dann der Rufname von oben bzw. der Steam-Name). Die anderen hören deinen Rufname, sonst ebenfalls Sir/Mam.");
            CfgBuyConfirm = c.Bind(Section, "Rückfrage beim Kaufen", true, "Jarvis nennt vor jeder Bestellung den Preis und wartet auf ein Ja.");
            CfgShipRange = c.Bind(Section, "Schiffsnähe (Meter)", 25f, new ConfigDescription("Bis zu dieser Entfernung vom Schiff gehen Schiffsbefehle und Bestellungen auch draußen (im Gebäude nie).", new AcceptableValueRange<float>(0f, 100f)));
            CfgShipCmds = c.Bind(Section, "Schiffsbefehle erlaubt", true, "HOST-Einstellung: Jarvis darf Licht, Tür, Teleporter, Anzüge und Bestellungen auslösen.");
            CfgLeverCmd = c.Bind(Section, "Hebel erlaubt", true, "HOST-Einstellung: Jarvis darf den Start-Hebel ziehen (immer mit Rückfrage).");
            Facility.Install(c); // 0.52: Gebäudetüren und Fallen
            CfgShare = c.Bind(Section, "Andere hören meinen Jarvis", true, "Die Antworten deines Jarvis hören Mitspieler in deiner Nähe (als Ton an deiner Spielfigur). Jeder PC erzeugt die Stimme selbst, übers Netz geht nur der Text.");
            CfgHearOthers = c.Bind(Section, "Jarvis der anderen hören", true, "Du hörst die Jarvis-Stimmen der Mitspieler in deiner Nähe.");
            CfgShareAllowed = c.Bind(Section, "Jarvis für andere hörbar erlaubt", true, "HOST-Einstellung: Dürfen Jarvis-Stimmen überhaupt bei anderen zu hören sein?");
            CfgBlackboxRecord = c.Bind(Section, "Blackbox: meine letzten Sekunden aufnehmen", true, "Dein PC hält die letzten 10 Sekunden deines Mikrofons im Speicher. Stirbst du, können Mitspieler sie an deiner Leiche abspielen. Nichts wird auf die Festplatte geschrieben.");
            CfgBlackboxOffer = c.Bind(Section, "Blackbox: Aufnahmen anderer anbieten", true, "Stehst du an der Leiche eines Mitspielers, fragt Jarvis, ob du seine letzte Aufnahme hören willst.");
            HostSync.Register("jarvis.share", () => CfgShareAllowed.Value ? 1f : 0f, 1f);
            HostSync.Register("jarvis.ship", () => CfgShipCmds.Value ? 1f : 0f, 1f);
            HostSync.Register("jarvis.lever", () => CfgLeverCmd.Value ? 1f : 0f, 1f);

            Dir = Path.Combine(Path.GetDirectoryName(typeof(LethalFlowPlugin).Assembly.Location), "jarvis");
            var voskDir = Path.Combine(Dir, "vosk");
            // 0.75 (Punkt 8): Sprache von Jarvis beim Start festlegen (englisch: model-en + Stimme bryce). Fehlen die englischen Daten, bleibt er deutsch.
            if (Directory.Exists(Dir)) JoinParts(Dir);   // 0.75: vor der Sprachwahl (englische Stimme kann in Teilen kommen)
            if (L.En && !L.JarvisEn) LethalFlowPlugin.Log.LogWarning("[Jarvis] Englische Sprachdaten fehlen (jarvis/model-en, voice/en_US-bryce-medium.onnx), Jarvis bleibt deutsch.");
            var modelDir = Path.Combine(Dir, L.JarvisEn ? "model-en" : "model");
            var piperDir = Path.Combine(Dir, "piper");
            var voicePath = Path.Combine(Dir, "voice", L.JarvisEn ? "en_US-bryce-medium.onnx" : "de_DE-pavoque-low.onnx");
            MaskJarvis.Install(c); // 0.54: Masken haben einen Jarvis
            Whisper.Install(c, Dir); // 0.63: genauere Erkennung (Mischbetrieb mit Vosk)
            Extras.Install(c); // 0.59: neue Befehle (Countdown/Blitz-Nachrichten auch ohne Sprachdaten)
            ShipPa.Install(); // 0.51: Schiffslautsprecher-Ansagen
            Music.Install(); // 0.50: auch ohne Sprachdaten, damit man die Jarvis-Musik der anderen hört
            if (!Directory.Exists(Dir) || !Directory.Exists(modelDir) || !File.Exists(Path.Combine(piperDir, "piper.exe")) || !File.Exists(voicePath))
            {
                LethalFlowPlugin.Log.LogWarning($"[Jarvis] Sprachdaten fehlen ({Dir}), Jarvis bleibt aus. Der Rest von LethalFlow läuft normal.");
                return;
            }
            if (!Vosk.Preload(voskDir, out var err)) { LethalFlowPlugin.Log.LogError("[Jarvis] Spracherkennung nicht ladbar: " + err); return; }

            JarvisNet.Install();
            ChatDirect.Install(); // 0.64: ![Name] Nachricht im Chat
            Blackbox.Install();
            Ki.Install(); // 0.49: KI über die Claude-API (Schlüssel nur beim Host)
            var go = new GameObject("LethalFlow.Jarvis") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<JarvisBehaviour>().Init(modelDir, piperDir, voicePath);
            JarvisHud.Create();
        }

        // ---------- Grammatik ----------
        internal static string BuildGrammar(out List<string> missing)
        {
            var words = new HashSet<string>(L.JarvisEn ? EnInput.Vocabulary() : Commands.Vocabulary());   // 0.75: englische Grammatik
            words.Add(Hotword);
            foreach (var n in Names.AllSpokenWords()) words.Add(n);
            missing = new List<string>();
            var ok = new List<string>();
            foreach (var w in words)
            {
                if (string.IsNullOrEmpty(w)) continue;
                if (Vosk.HasWord(Model, w)) ok.Add(w); else missing.Add(w);
            }
            ok.Add("[unk]");
            return Newtonsoft.Json.JsonConvert.SerializeObject(ok);
        }

        internal static string Hotword => (CfgHotword.Value ?? "jarvis").Trim().ToLowerInvariant();
        /// <summary>0.78.3: So nennt sich die KI selbst (Hotword mit großem Anfangsbuchstaben).</summary>
        internal static string Name { get { var h = Hotword; return h.Length == 0 ? "Jarvis" : char.ToUpperInvariant(h[0]) + h.Substring(1); } }
    }

    internal sealed class JarvisBehaviour : MonoBehaviour
    {
        private AudioSource source;
        private AudioHighPassFilter hp;
        private AudioLowPassFilter lp;
        private AudioDistortionFilter dist;
        private object comms;              // Dissonance.DissonanceComms, an dem wir hängen
        private float armedUntil = -1f;
        private float deafUntil;
        private bool wasDeaf;
        private Key key = Key.J;   // nur noch fürs Log; gedrückt wird über Jarvis.KeyTalk (0.68, Reiter „Tasten“)
        private float keyReleaseAt = -1f;
        private bool keyDown;
        private string grammarSig = "";
        private float nextGrammarCheck;
        private float nextTick;
        private float nextSubscribeTry;
        private float lastSpeech;
        private float nextDiag; private int diagCount;

        public void Init(string modelDir, string piperDir, string voicePath)
        {
            var t = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Vosk.vosk_set_log_level(-1);
                Jarvis.Model = Vosk.ModelNew(modelDir);
                if (Jarvis.Model == IntPtr.Zero) throw new Exception("Sprachmodell nicht lesbar: " + modelDir);
                var g = Jarvis.BuildGrammar(out var missing);
                if (!Vosk.HasWord(Jarvis.Model, Jarvis.Hotword))
                    LethalFlowPlugin.Log.LogWarning($"[Jarvis] Das Hotword '{Jarvis.Hotword}' kennt die Spracherkennung nicht. Nimm ein anderes Wort in der Config oder nutze die Taste.");
                if (missing.Count > 0) LethalFlowPlugin.Log.LogInfo("[Jarvis] Wörter, die die Spracherkennung nicht kennt (werden ignoriert): " + string.Join(", ", missing));
                Jarvis.Ear = new Listener(Jarvis.Model, g);
                grammarSig = g;
            }
            catch (Exception e)
            {
                LethalFlowPlugin.Log.LogError("[Jarvis] Spracherkennung startet nicht, Jarvis bleibt aus: " + e.Message);
                enabled = false;
                return;
            }
            // „Nur Chat“: Piper gar nicht starten; wird später umgestellt, startet die Stimme dann
            void StartVoice()
            {
                if (Jarvis.Voice != null || Jarvis.CfgOutput.Value == JarvisOutput.NurChat) return;
                try { Jarvis.Voice = new Speaker(piperDir, voicePath, Jarvis.CfgSpeed.Value); }
                catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Stimme startet nicht: " + e.Message); }
                // 0.49: Überbrückungssätze schon jetzt erzeugen, damit sie ohne Wartezeit loslaufen
                if (Jarvis.Voice != null) foreach (var group in KiBrain.Fillers) foreach (var f in group) Jarvis.Voice.Say(f, false, Speaker.Cache);
            }
            StartVoice();
            Jarvis.CfgOutput.SettingChanged += (s, e) => StartVoice();

            source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            source.bypassReverbZones = true;
            hp = gameObject.AddComponent<AudioHighPassFilter>();
            lp = gameObject.AddComponent<AudioLowPassFilter>();
            dist = gameObject.AddComponent<AudioDistortionFilter>();
            ParseKey();
            Jarvis.CfgKey.SettingChanged += (s, e) => ParseKey();
            Application.quitting += Shutdown;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] bereit in {t.ElapsedMilliseconds} ms. Auslöser: {Jarvis.CfgTrigger.Value}, Hotword '{Jarvis.Hotword}', Taste {Jarvis.KeyTalk?.Short ?? key.ToString()}.");
        }

        private void ParseKey()
        {
            if (Enum.TryParse(Jarvis.CfgKey.Value.Trim(), true, out Key k) && k != Key.None) key = k;
            else LethalFlowPlugin.Log.LogWarning($"[Jarvis] Taste '{Jarvis.CfgKey.Value}' unbekannt, nehme {key}.");
        }

        private void Shutdown()
        {
            try { Jarvis.Ear?.Stop(); } catch { }
            try { Jarvis.Voice?.Stop(); } catch { }
            try { Whisper.StopServer(); } catch { }
        }

        private void OnDestroy() => Shutdown();

        // ---------- Ausgabe ----------
        private static bool Mute => Jarvis.CfgOutput.Value == JarvisOutput.NurChat;

        /// <summary>Jarvis-Satz als Chatzeile nur für mich (wird nicht gesendet).</summary>
        private static void ToChat(string text)
        {
            if (Jarvis.CfgOutput.Value == JarvisOutput.NurStimme || string.IsNullOrWhiteSpace(text)) return;
            Chat.Add($"<color=#FF8000>{Jarvis.Name}:</color> <color=#FFFFFF>{text}</color>", "");
        }

        internal void Say(string text, bool radio = false)
        {
            if (!Jarvis.Unlocked) return;   // 0.71: ohne Funk-Grundmodul kein Jarvis
            if (!radio) text = Stutter(text);
            if (Jarvis.CfgLogHeard.Value) LethalFlowPlugin.Log.LogInfo("[Jarvis] sagt: " + text);
            if (!radio) JarvisNet.ShareSay(text); // Nachrichten von anderen (radio) werden nicht weitergegeben
            if (!radio) ToChat(text);              // empfangene Nachrichten stehen schon im Chat
            if (Mute || Jarvis.Voice == null || Jarvis.Voice.Broken) return;
            Jarvis.Voice.Say(text, radio);
        }

        // 0.72: Begrüßung, sobald das Funk-Grundmodul (JAR-1) im Skill-Tree freigeschaltet wird.
        // Nur beim echten Kauf: Beitreten, Laden des Spielstands oder Umschalten Klassik/Skill-Tree setzen nur den Ausgangswert.
        private float greetCheck;
        private int greetBase = -1;   // -1 = noch kein Ausgangswert
        private bool greetHad;
        private void Greeting()
        {
            float now = Time.unscaledTime;
            if (now < greetCheck) return;
            greetCheck = now + 0.5f;
            var sk = Skills.Skills.Active;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            int key = !sk || me == null || !Skills.Skills.HaveState ? 0 : 1;
            bool has = key == 1 && Skills.Skills.Has("JAR-1");
            if (key != greetBase) { greetBase = key; greetHad = has; return; }
            if (has && !greetHad)
                Say(L.J($"Hallo, ich bin dein Sprachassistent {Jarvis.Name}. Ich helfe dir, deine Quote zu erfüllen. Wenn du mich brauchst, sag einfach meinen Namen!", $"Hello, I'm your voice assistant {Jarvis.Name}. I help you meet your quota. When you need me, just say my name!"));
            else if (me != null && (!sk || has) && Winter.WinterLook.DailyGreeting() is string xmas) Say(xmas);
            greetHad = has;
        }

        /// <summary>0.71 Gefahrensinn (JAR-7): bei hoher Angst stottert Jarvis (erstes Wort und ein weiteres).</summary>
        private static readonly System.Random stutterRnd = new System.Random();
        internal static string Stutter(string text)
        {
            try
            {
                var sor = StartOfRound.Instance;
                if (string.IsNullOrEmpty(text) || sor == null || sor.fearLevel < 0.4f) return text;
                if (!Skills.Skills.Has("JAR-7")) return text;   // Klassik: Has = true
                var words = text.Split(' ');
                int second = words.Length > 3 ? 1 + stutterRnd.Next(words.Length - 1) : -1;
                for (int i = 0; i < words.Length; i++)
                {
                    if (i != 0 && i != second) continue;
                    var wd = words[i];
                    int n = 0; while (n < wd.Length && char.IsLetter(wd[n])) n++;
                    if (n < 3) continue;
                    int cut = "aeiouäöüAEIOUÄÖÜ".IndexOf(wd[0]) >= 0 ? 1 : 2;   // Vokal vorn: "I-ich", sonst "Mo-Monster"
                    string pre = wd.Substring(0, cut);
                    words[i] = pre + "-" + (i == 0 ? pre + "-" : "") + wd.Substring(0, 1).ToLowerInvariant() + wd.Substring(1);
                }
                return string.Join(" ", words);
            }
            catch { return text; }
        }

        /// <summary>Der Jarvis eines Mitspielers spricht: bei uns erzeugt und als 3D-Ton am Mitspieler abgespielt.</summary>
        internal void SayAt(PlayerControllerB speaker, string text)
        {
            if (Jarvis.Voice == null || Jarvis.Voice.Broken || speaker == null) return;
            Jarvis.Voice.Say(text, false, speaker.actualClientId);
        }

        private readonly Dictionary<ulong, AudioSource> others = new Dictionary<ulong, AudioSource>();

        private void PlayAt(Speaker.Clip c)
        {
            var p = Names.Players().FirstOrDefault(x => x.actualClientId == c.Owner);
            var me = Local;
            if (p == null || p.isPlayerDead || me == null || p == me) return;
            if (!others.TryGetValue(c.Owner, out var src) || src == null)
            {
                var go = new GameObject("LethalFlow.JarvisVoice");
                go.transform.SetParent(p.transform, false);
                go.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                src = go.AddComponent<AudioSource>();
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 2f;
                src.maxDistance = 22f;
                src.dopplerLevel = 0f;
                src.playOnAwake = false;
                var h = go.AddComponent<AudioHighPassFilter>(); h.cutoffFrequency = 300f;
                var l = go.AddComponent<AudioLowPassFilter>(); l.cutoffFrequency = 4200f;
                var d = go.AddComponent<AudioDistortionFilter>(); d.distortionLevel = 0.15f;
                others[c.Owner] = src;
            }
            try { if (HUDManager.Instance != null && HUDManager.Instance.UIAudio != null) src.outputAudioMixerGroup = HUDManager.Instance.UIAudio.outputAudioMixerGroup; } catch { }
            var clip = AudioClip.Create("JarvisOther", c.Samples.Length, 1, c.Rate, false);
            clip.SetData(c.Samples, 0);
            src.volume = Jarvis.CfgVolume.Value * Mates.JarvisVolume(p);
            src.Stop();
            src.clip = clip;
            src.Play();
        }

        private bool loggedAudio, loggedKey;

        private void PlayClip(Speaker.Clip c)
        {
            if (c.Owner == Speaker.Ship) { PlayShip(c); return; }
            if (MaskJarvis.IsMask(c.Owner)) { MaskJarvis.OnClip(c); return; } // 0.54: Masken-Jarvis
            if (c.Owner != Speaker.Self) { PlayAt(c); return; }
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] spiele Stimme ab ({c.Samples.Length / (float)c.Rate:0.0} s).");
            var clip = AudioClip.Create("Jarvis", c.Samples.Length, 1, c.Rate, false);
            clip.SetData(c.Samples, 0);
            Play(clip, c.Radio);
        }

        // 0.51: Ansage für alle über den echten Schiffslautsprecher (hört man im und am Schiff)
        private void PlayShip(Speaker.Clip c)
        {
            var clip = AudioClip.Create("JarvisShip", c.Samples.Length, 1, c.Rate, false);
            clip.SetData(c.Samples, 0);
            var sp = StartOfRound.Instance != null ? StartOfRound.Instance.speakerAudioSource : null;
            if (sp == null) { Play(clip, false); return; }
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Schiffslautsprecher spielt ({clip.length:0.0} s).");
            sp.PlayOneShot(clip, Mathf.Clamp01(Jarvis.CfgVolume.Value));
            deafUntil = Mathf.Max(deafUntil, Time.unscaledTime + clip.length + 0.35f); // nicht sich selbst zuhören
        }

        private void Play(AudioClip clip, bool strongRadio, float deafPad = 0.35f)
        {
            bool radio = Jarvis.CfgRadio.Value || strongRadio;
            hp.enabled = lp.enabled = dist.enabled = radio;
            hp.cutoffFrequency = strongRadio ? 600f : 300f;
            lp.cutoffFrequency = strongRadio ? 2800f : 4200f;
            dist.distortionLevel = strongRadio ? 0.45f : 0.15f;
            try { if (HUDManager.Instance != null && HUDManager.Instance.UIAudio != null) source.outputAudioMixerGroup = HUDManager.Instance.UIAudio.outputAudioMixerGroup; } catch { }
            source.volume = Jarvis.CfgVolume.Value * (World.DogNear(Local) ? 0.5f : 1f); // Hund in der Nähe: leiser
            source.Stop();
            source.clip = clip;
            source.Play();
            deafUntil = Time.unscaledTime + clip.length + deafPad;
        }

        private void Beep()
        {
            const int rate = 22050;
            int n = (int)(rate * 0.14f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float f = i < n / 2 ? 880f : 1320f;
                float env = Mathf.Min(1f, Mathf.Min(i, n - i) / 300f);
                d[i] = Mathf.Sin(2f * Mathf.PI * f * t) * 0.35f * env;
            }
            var clip = AudioClip.Create("JarvisBeep", n, 1, rate, false);
            clip.SetData(d, 0);
            Play(clip, false, 0.02f);
        }

        // ---------- Schleife ----------
        private void Update()
        {
            while (Jarvis.MainThread.TryDequeue(out var a)) { try { a(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] " + e); } }
            Greeting();
            if (Jarvis.Ear == null) return;
            float now = Time.unscaledTime;

            if (Jarvis.Voice != null)
                while (Jarvis.Voice.Ready.TryPeek(out var c))
                {
                    // 0.49: Antwort wartet, bis der Überbrückungssatz fertig ist
                    if (c.Owner == Speaker.Self && fillerPlaying && source != null && source.isPlaying) break;
                    if (c.Owner == Speaker.Self && c.Follow && source != null && source.isPlaying) break; // 0.62: nächster Satz erst, wenn der vorige fertig ist
                    if (!Jarvis.Voice.Ready.TryDequeue(out c)) break;
                    if (c.Owner == Speaker.Cache) { if (c.Text != null) fillerClips[c.Text] = c; continue; }
                    fillerPlaying = false;
                    if (c.Owner == Speaker.Self && c.Follow && Ki.ToneTiming) { Ki.ToneTiming = false; LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI-Zeit: Antwort ist zu hören nach {Ki.MsSinceAsk:0} ms (Stimme erzeugen {c.SynthMs} ms)."); }
                    PlayClip(c);
                }
            if (fillerPlaying && (source == null || !source.isPlaying)) fillerPlaying = false;
            if (!Dialog.Dictating && !dictBusy) dictFrom = -1;
            if (waitGo != null && (Jarvis.Ear.SecondsSinceVoice >= 0.5f || now >= waitUntil)) { var g = waitGo; waitGo = null; g(); }
            Ki.Tick();
            if (!loggedAudio && Jarvis.Ear.FirstAudio != null) { loggedAudio = true; LethalFlowPlugin.Log.LogInfo("[Jarvis] Mikrofon liefert Audio (" + Jarvis.Ear.FirstAudio + ")."); }

            if (Dialog.Active)
            {
                if (Dialog.Until < 0f) Dialog.Until = now + 10f; // Frage wird noch erzeugt
                Dialog.Until = Mathf.Max(Dialog.Until, deafUntil + ListenWindow + 4f); // 0.48: Rückfragen länger offen
                // Frage fertig gesprochen: kurzer Piep = "ich höre zu"
                if (!Dialog.Beeped && deafUntil > Dialog.AskedAt && now >= deafUntil - 0.3f && Jarvis.Voice != null && Jarvis.Voice.Ready.IsEmpty)
                { Dialog.Beeped = true; Beep(); }
                if (Dialog.Dictating) Dictation(now);
                else if (now > Dialog.Until) { Dialog.Clear(); LethalFlowPlugin.Log.LogInfo("[Jarvis] Rückfrage ohne Antwort abgelaufen."); }
            }
            bool deaf = now < deafUntil;
            // 0.18.2: Während Jarvis spricht, hört die Erkennung weiter mit, damit "Stopp" ankommt. Alles andere wird in Handle verworfen.
            // Ende der Ausgabe: Erkennung zurücksetzen, damit das eigene Echo nicht in den nächsten Befehl rutscht.
            if (wasDeaf && !deaf && !Jarvis.Ear.KeyHeld) Jarvis.Ear.RequestReset();
            wasDeaf = deaf;
            Jarvis.Ear.Deaf = false;

            var me = Local;
            var trig = Jarvis.CfgTrigger.Value;
            bool unlocked = Jarvis.Unlocked;   // 0.71 Funk-Grundmodul
            Jarvis.Ear.AlwaysListen = unlocked && me != null && trig != Trigger.Taste;

            // Taste
            bool pressed = false;
            if (trig != Trigger.Hotword && me != null && Keyboard.current != null && !me.inTerminalMenu && !me.isTypingChat)
            {
                try { pressed = Jarvis.KeyTalk != null ? Jarvis.KeyTalk.Pressed : Keyboard.current[key].isPressed; } catch { }
                if (pressed && !unlocked)
                {
                    if (!lockTipShown) { lockTipShown = true; HUDManager.Instance?.DisplayTip(Jarvis.Name, L.J("Erst im Skill-Tree freischalten: Funk-Grundmodul.", "Unlock it in the skill tree first: radio base module.")); }
                    pressed = false;
                }
                else if (!pressed) lockTipShown = false;
                if (pressed && !loggedKey) { loggedKey = true; LethalFlowPlugin.Log.LogInfo($"[Jarvis] Taste {Jarvis.KeyTalk?.Short ?? key.ToString()} gedrückt (erstes Mal)."); }
            }
            if (pressed && !keyDown) { keyDown = true; keyReleaseAt = -1f; Jarvis.Ear.KeyHeld = true; keyFrom = Math.Max(0, Jarvis.Ear.Now - 4800); }
            else if (!pressed && keyDown) { keyDown = false; keyReleaseAt = now + 0.35f; }
            if (keyReleaseAt > 0f && now >= keyReleaseAt) { keyReleaseAt = -1f; Jarvis.Ear.KeyHeld = false; }

            // Mikrofon anhängen (Dissonance gibt es erst in der Lobby)
            if (now >= nextSubscribeTry) { nextSubscribeTry = now + 2f; Subscribe(); }

            // Ergebnisse
            while (Jarvis.Ear.Results.TryDequeue(out var h)) if (unlocked) Handle(h, now);

            // Namen geändert -> Grammatik neu
            if (now >= nextGrammarCheck)
            {
                nextGrammarCheck = now + 3f;
                var g = Jarvis.BuildGrammar(out var missing);
                if (g != grammarSig)
                {
                    grammarSig = g;
                    Jarvis.Ear.SetGrammar(g);
                    if (missing.Count > 0) LethalFlowPlugin.Log.LogInfo("[Jarvis] Unbekannte Wörter/Namen: " + string.Join(", ", missing) + ". Für Namen bitte Aliase in der Config setzen.");
                }
            }

            if (Jarvis.Ear.UsingRaw != lastUsingRaw) { lastUsingRaw = Jarvis.Ear.UsingRaw; LethalFlowPlugin.Log.LogInfo(lastUsingRaw ? "[Jarvis] Gefiltertes Mikrofon ist stumm, nutze das rohe Mikrofon." : "[Jarvis] Gefiltertes Mikrofon liefert wieder Ton, nutze es."); }
            var dk = Jarvis.Ear.DiagLastKey;
            if (dk != null) { Jarvis.Ear.DiagLastKey = null; LethalFlowPlugin.Log.LogInfo("[Jarvis] Taste losgelassen: " + dk); }
            if (comms != null && now >= nextDiag && diagCount < 30)
            {
                nextDiag = now + 10f; diagCount++;
                var e = Jarvis.Ear;
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Diagnose 10 s: Roh-Mikro {System.Threading.Interlocked.Exchange(ref e.DiagRawPackets, 0)} Pakete, Spitzenpegel {e.DiagRawPeak:0.000}, nutze {(e.UsingRaw ? "Roh-Mikro" : "gefiltert")} | gefiltert: {System.Threading.Interlocked.Exchange(ref e.DiagPackets, 0)} Mikro-Pakete, {System.Threading.Interlocked.Exchange(ref e.DiagDropped, 0)} verworfen, {System.Threading.Interlocked.Exchange(ref e.DiagFed, 0) / 16000f:0.0} s an Erkennung, {System.Threading.Interlocked.Exchange(ref e.DiagResults, 0)} Ergebnisse, Spitzenpegel {e.DiagPeak:0.000}, taub={deaf}, immer={e.AlwaysListen}, Taste={e.KeyHeld}");
                e.DiagPeak = 0f; e.DiagRawPeak = 0f;
            }
            if (now >= nextTick)
            {
                nextTick = now + 0.5f;
                Tracker.Tick();
                if (Jarvis.CfgWarnings.Value && me != null && now > lastSpeech + 4f && !deaf) Warnings.Tick(this);
                Names.Tick();
                try { Blackbox.Tick(this); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Blackbox: " + e.Message); }
            }
        }

        private RawTap rawTap;
        private IMicrophoneCapture rawMic;
        private bool lastUsingRaw;

        private void AttachRaw(Dissonance.DissonanceComms dc)
        {
            try
            {
                var cap = HarmonyLib.AccessTools.Field(typeof(Dissonance.DissonanceComms), "_capture")?.GetValue(dc);
                var mic = cap == null ? null : HarmonyLib.AccessTools.Field(cap.GetType(), "_microphone")?.GetValue(cap) as IMicrophoneCapture;
                if (mic == rawMic) return;
                if (rawMic != null && rawTap != null) { try { rawMic.Unsubscribe(rawTap); } catch { } }
                rawMic = mic;
                if (mic == null) return;
                if (rawTap == null) rawTap = new RawTap(Jarvis.Ear);
                mic.Subscribe(rawTap);
                string devs = "";
                try { devs = string.Join(", ", Microphone.devices); } catch { }
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Roh-Mikrofon angehängt: Gerät '{mic.Device ?? "(Standard)"}', nimmt auf={mic.IsRecording}, stumm im Spiel={dc.IsMuted}. Geräte: {devs}");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Roh-Mikrofon nicht erreichbar: " + e.Message); }
        }

        private void Subscribe()
        {
            if (comms is Dissonance.DissonanceComms cur && cur != null) AttachRaw(cur);
            try
            {
                var sor = StartOfRound.Instance;
                var dc = sor != null ? sor.voiceChatModule : null;
                if ((object)dc == comms) return;
                if (comms is Dissonance.DissonanceComms old && old != null) { try { old.UnsubscribeFromRecordedAudio(Jarvis.Ear); } catch { } }
                comms = null;
                if (dc == null) return;
                dc.SubscribeToRecordedAudio(Jarvis.Ear);
                comms = dc;
                Jarvis.Ear.RequestReset();
                LethalFlowPlugin.Log.LogInfo("[Jarvis] hört jetzt über das Sprachchat-Mikrofon mit.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("[Jarvis] Mikrofon noch nicht bereit: " + e.Message); }
        }

        private bool lockTipShown;

        private void Handle(Heard h, float now)
        {
            if (Jarvis.CfgLogHeard.Value && h.Words.Count > 0)
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] gehört: '{h.Text}' ({string.Join(" ", h.Conf.Select(c => c.ToString("0.00")))}){(h.FromKey ? " [Taste]" : "")}");
            var me = Local;
            if (me == null) return;
            if (me.isPlayerDead) return; // Tote haben keinen Jarvis mehr
            // 0.75: englisch Gehörtes in deutsche Befehlswörter umsetzen (nicht beim Diktieren einer Nachricht)
            if (L.JarvisEn && !Dialog.Dictating && h.Words.Count > 0)
            {
                var mw = new List<string>(h.Words); var mc = new List<float>(h.Conf);
                EnInput.Map(mw, mc);
                h.Words = mw; h.Conf = mc;
                if (Jarvis.CfgLogHeard.Value) LethalFlowPlugin.Log.LogInfo($"[Jarvis] übersetzt: '{string.Join(" ", mw)}'");
            }

            var words = h.Words;
            // Jarvis redet gerade: nur "Stopp"/"Halt"/"Aus" zählt (auch ohne Hotword), alles andere ist vermutlich sein eigenes Echo
            if (!h.FromKey && Speaking(now))
            {
                if (IsStop(words)) StopTalking();
                return;
            }
            if (Dialog.Dictating && dictFrom < 0) dictFrom = h.Start; // 0.63: Diktat-Audio für Whisper
            if (h.FromKey)
            {
                // Taste: alles bis zum Loslassen sammeln, dann einmal auswerten
                keyWords.AddRange(words);
                for (int q = 0; q < words.Count; q++) if (words[q] != Jarvis.Hotword) keyConf.Add(q < h.Conf.Count ? h.Conf[q] : 1f);
                if (!h.EndOfKey) return;
                var all = keyWords.Where(x => x != Jarvis.Hotword).ToList();
                float kc = keyConf.Count > 0 ? keyConf.Average() : 0f;
                long from = keyFrom >= 0 ? keyFrom : h.Start;
                keyWords.Clear(); keyConf.Clear(); keyFrom = -1;
                if (IsStop(all) && (Speaking(now) || !Dialog.Active)) { StopTalking(); return; }
                if (Dialog.Dictating) { if (all.Count > 0) TryAnswer(all, now); return; }
                if (all.Count > 0 && TryAnswer(all, now)) return; // Ja/Nein: Vosk reicht und ist sofort da
                if (all.Count == 0 && !Whisper.Wants(all)) { if (!Speaking(now)) Say(L.J("Ich habe nichts gehört.", "I didn't hear anything.")); return; }
                Understand(all, from, false, w =>
                {
                    if (w.Count == 0) { Say(L.J("Ich habe nichts gehört.", "I didn't hear anything.")); return; }
                    if (TryAnswer(w, Time.unscaledTime)) return;
                    Dialog.Clear();
                    if (KiFirst(w)) return;
                    if (!RunEither(w, all, kc) && !Ki.Ask(w, this, Local)) NotUnderstood();
                });
                return;
            }

            // Hotword-Modus
            int hw = words.IndexOf(Jarvis.Hotword);
            if (hw < 0 && TryAnswer(words, now)) return; // Antwort auf eine Rückfrage braucht kein Hotword
            if (hw >= 0 && h.Conf[hw] >= Jarvis.CfgHotwordConf.Value)
            {
                var before = words.Take(hw).ToList();
                var rest = words.Skip(hw + 1).ToList();
                // 0.48: "Ja Jarvis" – Antwort steht vor dem Hotword
                if (before.Count > 0 && TryAnswer(before, now)) { armedUntil = -1f; return; }
                if (rest.Count > 0 && TryAnswer(rest, now)) { armedUntil = -1f; return; }
                // 0.48: "Jarvis" mitten im Gespräch oder ein langer Redeschwall danach = kein Befehl (Testrunde: Nachricht an alle, Zufallsanzug)
                if (before.Count > MaxBefore || rest.Count > MaxWords) { LethalFlowPlugin.Log.LogInfo("[Jarvis] Gerede, kein Befehl."); return; }
                if (rest.Count > 0) Dialog.Clear();
                // 0.63: Satz nach dem Hotword über Whisper (Vosk-Ergebnis bleibt Ersatz)
                if (rest.Count > 0 && Whisper.Wants(rest))
                {
                    armedUntil = -1f;
                    float rc = h.Conf.Skip(hw + 1).DefaultIfEmpty(0f).Average();
                    Understand(rest, h.Start, true, w =>
                    {
                        if (w.Count == 0) { armedUntil = Time.unscaledTime + ListenWindow; Beep(); return; }
                        if (KiFirst(w) || RunEither(w, rest, rc)) return;
                        if (w.Count >= 2 && Ki.Ask(w, this, Local)) return;
                        armedUntil = Time.unscaledTime + ListenWindow;
                        Beep();
                    }, true);
                    return;
                }
                if (rest.Count > 0 && KiFirst(rest)) { armedUntil = -1f; return; }
                if (rest.Count > 0 && Run(rest)) { armedUntil = -1f; return; }
                // 0.49: mehrere Wörter, aber kein fester Befehl → KI fragen statt nur zu piepen
                if (rest.Count >= 2 && Ki.Ask(rest, this, me)) { armedUntil = -1f; return; }
                armedUntil = now + ListenWindow;
                Beep();
                return;
            }
            if (armedUntil > now)
            {
                armedUntil = -1f;
                if (words.Count > MaxWords) { LethalFlowPlugin.Log.LogInfo("[Jarvis] Gerede, kein Befehl."); return; }
                float ac = h.Conf.DefaultIfEmpty(0f).Average();
                Understand(words, h.Start, true, w => // 0.63: Whisper, sonst Vosk
                {
                    if (w.Count == 0) return;
                    if (KiFirst(w)) return;
                    if (!RunEither(w, words, ac) && !Ki.Ask(w, this, Local)) NotUnderstood();
                }, true);
            }
        }

        private readonly List<string> keyWords = new List<string>();
        private readonly List<float> keyConf = new List<float>();
        private long keyFrom = -1, dictFrom = -1;

        /// <summary>0.63.6: Fester Befehl aus Whisper ODER Vosk. Im Spiel (Sprachchat-Mikrofon) verhört sich Whisper bei kurzen
        /// Befehlen manchmal ("affne die tür", "so fortlanden"), während Vosk sie sicher hat. Hat Whisper Wörter, die Jarvis
        /// gar nicht kennt, und ist Vosk sehr sicher (≥ 0,85), zählt zuerst Vosk. Sonst zuerst Whisper, dann Vosk (ab 0,6).</summary>
        private bool RunEither(List<string> w, List<string> vosk, float voskConf)
        {
            bool differ = vosk != null && vosk.Count > 0 && !w.SequenceEqual(vosk);
            if (!differ) return Run(w);
            var v = Vocab();
            int oov = w.Count(x => !v.Contains(x));
            if (oov > 0 && voskConf >= 0.85f)
            {
                if (Run(vosk)) { LethalFlowPlugin.Log.LogInfo($"[Jarvis] Befehl aus Vosk ({voskConf:0.00}), Whisper kannte {oov} Wort/Wörter nicht."); return true; }
                return Run(w);
            }
            if (Run(w)) return true;
            if (voskConf >= 0.6f && Run(vosk)) { LethalFlowPlugin.Log.LogInfo($"[Jarvis] Befehl aus Vosk ({voskConf:0.00}), Whisper ergab keinen."); return true; }
            return false;
        }
        private bool dictBusy;
        // 0.63: Whisper wartet, bis der Sprecher fertig ist (Vosk zerlegt Sätze mit Pausen manchmal in zwei Teile)
        private Action waitGo;
        private float waitUntil;

        /// <summary>0.63: Satz mit Whisper verstehen; ohne Whisper oder bei Fehler die Vosk-Wörter. go läuft im Spiel-Thread.
        /// waitSilence: erst starten, wenn 0,5 s Ruhe ist (höchstens 2 s warten).</summary>
        private void Understand(List<string> vosk, long from, bool waitSilence, Action<List<string>> go, bool cutHotword = false)
        {
            if (!Whisper.Wants(vosk)) { go(vosk); return; }
            if (waitSilence) { waitUntil = Time.unscaledTime + 2f; waitGo = () => Understand(vosk, from, false, go, cutHotword); return; }
            var audio = Jarvis.Ear.Slice(from);
            if (!Whisper.Enough(audio)) { go(vosk); return; }
            var hot = Jarvis.Hotword;
            Whisper.Transcribe(audio, Whisper.Prompt(), (text, ms) =>
            {
                var me = Local;
                if (me == null || me.isPlayerDead) return;
                var w = Whisper.Words(text, Vocab());
                if (w == null)
                {
                    LethalFlowPlugin.Log.LogInfo($"[Jarvis] Whisper ({ms} ms) unbrauchbar ('{text}'), nehme Vosk: '{string.Join(" ", vosk)}'");
                    go(vosk);
                    return;
                }
                int i = w.IndexOf(hot);
                if (cutHotword && i >= 0) w = w.Skip(i + 1).ToList();
                else if (cutHotword) w = CutHotwordLike(w, hot); // 0.65.1: Small schreibt z. B. Jaarvis oder Ja wiss
                w = w.Where(x => x != hot).ToList();
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Whisper ({ms} ms, {audio.Length / 16000f:0.0} s Audio): '{string.Join(" ", w)}' | Vosk: '{string.Join(" ", vosk)}'");
                go(w.Count > 0 ? w : vosk);
            });
        }

        private static readonly string[] HotTail = { "wiss", "wis", "wiß", "vis", "viss", "weis", "wiz", "fis", "rvis", "rwis", "rviss" };

        /// <summary>0.65.1: Der Satz beginnt mit dem Hotword (Vosk hat es dort gehört), Whisper hat es aber anders geschrieben.</summary>
        private static List<string> CutHotwordLike(List<string> w, string hot)
        {
            if (w.Count == 0 || hot.Length < 2) return w;
            var f = w[0];
            if (f == "ja" && w.Count > 1 && HotTail.Contains(w[1])) return w.Skip(2).ToList();
            if (f.Length >= 4 && f.StartsWith(hot.Substring(0, 2)) && Lev(f, hot) <= 2) return w.Skip(1).ToList();
            return w;
        }

        private static int Lev(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int x = 0; x <= a.Length; x++) d[x, 0] = x;
            for (int y = 0; y <= b.Length; y++) d[0, y] = y;
            for (int x = 1; x <= a.Length; x++)
                for (int y = 1; y <= b.Length; y++)
                    d[x, y] = Math.Min(Math.Min(d[x - 1, y] + 1, d[x, y - 1] + 1), d[x - 1, y - 1] + (a[x - 1] == b[y - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        private static HashSet<string> vocab;
        private static float vocabAt = -100f;
        private static HashSet<string> Vocab()
        {
            if (vocab == null || Time.unscaledTime - vocabAt > 10f)
            {
                vocab = new HashSet<string>(Commands.Vocabulary());
                foreach (var n in Names.AllSpokenWords()) vocab.Add(n);
                vocabAt = Time.unscaledTime;
            }
            return vocab;
        }

        // 0.48 (Auswertung einer Testrunde): mehr Zeit nach dem Hotword, Grenzen gegen Gerede
        private const int MaxBefore = 3, MaxWords = 14;
        internal static float ListenWindow => Mathf.Max(8f, Jarvis.CfgListenSeconds.Value);

        /// <summary>0.24: Diktat. Start nach der Frage (Piep), Ende nach 2 s Stille oder spätestens nach 10 s.</summary>
        private void Dictation(float now)
        {
            if (Dialog.DictStart < 0f)
            {
                if (Dialog.Beeped || (Dialog.Until > 0f && now >= deafUntil + 0.5f && !Speaking(now))) { Dialog.DictStart = now; if (dictFrom < 0) dictFrom = Jarvis.Ear.Now; }
                else return;
            }
            Dialog.Until = Dialog.DictStart + 12f;
            if (Jarvis.Ear.KeyHeld) return; // Taste gedrückt: weiter sammeln
            float since = Mathf.Min(now - Dialog.DictStart, Jarvis.Ear.SecondsSinceVoice);
            if (Dialog.LastHeard > 0f) since = Mathf.Min(since, now - Dialog.LastHeard);
            bool full = now - Dialog.DictStart >= 10f;
            bool quiet = since >= 2f && (Dialog.LastHeard < 0f || now - Dialog.LastHeard >= 0.8f);
            if (!full && !quiet) return;
            if (dictBusy) return;
            // 0.63: ganzes Diktat einmal über Whisper, dann erst auswerten
            var da = dictFrom >= 0 && Whisper.Wants(null) ? Jarvis.Ear.Slice(dictFrom) : null;
            dictFrom = -1;
            if (Whisper.Enough(da))
            {
                dictBusy = true;
                Whisper.Transcribe(da, Whisper.Prompt(), (text, ms) =>
                {
                    dictBusy = false;
                    if (!Dialog.Dictating) return;
                    var w = Whisper.Words(text, Vocab());
                    LethalFlowPlugin.Log.LogInfo($"[Jarvis] Whisper-Diktat ({ms} ms): '{text}' | Vosk: '{string.Join(" ", Dialog.Collected)}'");
                    if (w != null) { w = w.Where(x => x != Jarvis.Hotword).ToList(); if (w.Count > 0) { Dialog.Collected.Clear(); Dialog.Collected.AddRange(w); } }
                    FinishDictation(Time.unscaledTime);
                });
                return;
            }
            FinishDictation(now);
        }

        private void FinishDictation(float now)
        {
            var heard = string.Join(" ", Dialog.Collected);
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Diktat fertig nach {now - Dialog.DictStart:0.0} s: '{heard}'");
            string r;
            try { r = Dialog.FinishDictation(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Diktat fehlgeschlagen: " + e); Dialog.Clear(); r = "Da ist etwas schiefgelaufen."; }
            if (r == null) NotUnderstood();
            else if (r.Length > 0) { Say(r); lastSpeech = now; }
        }

        /// <summary>Offene Rückfrage beantworten. true = als Antwort verarbeitet.</summary>
        private bool TryAnswer(List<string> words, float now)
        {
            if (!Dialog.Active || words.Count == 0) return false;
            if (Dialog.Dictating)
            {
                Dialog.Collected.AddRange(words.Where(x => x != Jarvis.Hotword));
                Dialog.LastHeard = now;
                if (Dialog.DictStart < 0f) Dialog.DictStart = now;
                return true;
            }
            if (now > Dialog.Until) { Dialog.Clear(); return false; }
            string r;
            try { r = Dialog.Answer(words); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Rückfrage fehlgeschlagen: " + e); Dialog.Clear(); r = "Da ist etwas schiefgelaufen."; }
            if (r == null) return false;
            if (r.Length > 0) { Say(r); lastSpeech = now; }
            return true;
        }

        private void NotUnderstood()
        {
            var n = Names.SpokenName(Local);
            Say(string.IsNullOrEmpty(n) ? L.J("Das habe ich nicht verstanden.", "I didn't understand that.") : L.J($"Das habe ich nicht verstanden, {n}!", $"I didn't understand that, {n}!"));
        }

        // ---------- Stopp ----------
        private static readonly string[] StopWords = { "stopp", "halt", "aus" };
        private static readonly string[] StopFill = { "sofort", "bitte", "jetzt", "sei", "still", "ruhe" };

        /// <summary>"Stopp", "Halt", "Aus" (allein oder mit "sofort"/"bitte"). "Licht aus" ist kein Stopp.</summary>
        internal static bool IsStop(List<string> w)
        {
            var r = w.Where(x => x != Jarvis.Hotword).ToList();
            if (r.Count == 0) return false;
            if (r.Contains("stopp") && r.Count <= 4) return true; // Jarvis sagt nie "Stopp", auch im Echo-Gemisch sicher
            return r.Any(StopWords.Contains) && r.All(x => StopWords.Contains(x) || StopFill.Contains(x));
        }

        private bool Speaking(float now) =>
            now < deafUntil || (source != null && source.isPlaying) || (Jarvis.Voice != null && !Jarvis.Voice.Ready.IsEmpty);

        /// <summary>Sofort still: laufende Ausgabe, Warteschlange und offene Rückfrage weg.</summary>
        internal void StopTalking()
        {
            try { Jarvis.Voice?.Cancel(); } catch { }
            if (source != null) source.Stop();
            foreach (var o in others.Values) if (o != null) o.Stop();
            deafUntil = 0f;
            armedUntil = -1f;
            Dialog.Clear();
            Ki.Cancel();
            bool music = Music.StopOwn(); // 0.50: "Jarvis, Stopp" beendet auch die Musik
            fillerPlaying = false;
            lastSpeech = Time.unscaledTime;
            LethalFlowPlugin.Log.LogInfo(music ? "[Jarvis] Stopp: Ausgabe und Musik abgebrochen." : "[Jarvis] Stopp: Ausgabe abgebrochen.");
        }

        private float dogHintAt = -100f;

        // ---------- 0.49: KI ----------
        private bool fillerPlaying;
        private readonly Dictionary<string, Speaker.Clip> fillerClips = new Dictionary<string, Speaker.Clip>();
        private int lastFiller = -1;

        /// <summary>Modus "JederBefehl": zuerst die KI. "KI aus/an" bleibt immer lokal.</summary>
        private bool KiFirst(List<string> words)
        {
            if (Commands.IsKiToggle(words) || IsStop(words)) return false;
            if (Ki.CfgMode == null || Ki.CfgMode.Value != KiMode.JederBefehl) return false;
            return Ki.Ask(words, this, Local);
        }

        internal void PlayFiller(int kind)
        {
            if (Mute || kind < 0 || kind >= KiBrain.Fillers.Length) return;   // Füllsätze gehören nur zur Stimme
            if (Speaking(Time.unscaledTime)) { LethalFlowPlugin.Log.LogInfo("[Jarvis] Überbrückung übersprungen (Jarvis spricht gerade)."); return; }
            var group = KiBrain.Fillers[kind];
            int i = UnityEngine.Random.Range(0, group.Length);
            if (group.Length > 1 && kind * 10 + i == lastFiller) i = (i + 1) % group.Length;
            lastFiller = kind * 10 + i;
            if (fillerClips.TryGetValue(group[i], out var c))
            {
                var clip = AudioClip.Create("JarvisFiller", c.Samples.Length, 1, c.Rate, false);
                clip.SetData(c.Samples, 0);
                Play(clip, false, 0.1f);
                fillerPlaying = true;
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Überbrückung: '{group[i]}' nach {Ki.MsSinceAsk:0} ms ({clip.length:0.0} s)."); // 0.62.1
            }
            else Say(group[i]); // noch nicht vorbereitet: normal erzeugen
            lastSpeech = Time.unscaledTime;
        }

        /// <summary>Antwort der KI ausführen. Befehle laufen über die festen Jarvis-Befehle mit allen Regeln.</summary>
        internal void KiAnswer(KiBrain.Answer a, PlayerControllerB me)
        {
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI: {a.Art} | {a.Befehl} | {a.An} | {a.Text}");
            switch (a.Art)
            {
                case "befehl":
                    var words = a.Befehl.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    if (words.Count > 0 && !Commands.IsKiToggle(words) && Run(words)) return;
                    if (a.Text.Length > 0) SaySentences(a.Text); else NotUnderstood();
                    return;
                case "nachricht":
                    var r = Commands.KiMessage(a.An, a.Text, me);
                    if (!string.IsNullOrEmpty(r)) SayText(r);
                    return;
                case "antwort":
                    if (a.Text.Length > 0) SaySentences(a.Text); else NotUnderstood();
                    return;
                default:
                    NotUnderstood(); // 0.63.3: man hat Jarvis direkt angesprochen, also nie einfach schweigen
                    return;
            }
        }

        private bool Run(List<string> words)
        {
            if (IsStop(words)) { StopTalking(); return true; }
            Ki.Cancel(); // 0.49: ein neuer Befehl überholt eine noch wartende KI-Antwort
            string reply;
            try { reply = Commands.Execute(words, out _); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Befehl fehlgeschlagen: " + e); reply = "Da ist etwas schiefgelaufen."; }
            if (reply == null) return false;
            if (reply.Length > 0 && World.DogNear(Local) && Time.unscaledTime - dogHintAt > 60f) { dogHintAt = Time.unscaledTime; reply = L.J("Leise, ein Hund ist in der Nähe. ", "Quiet, a dog is nearby. ") + reply; }
            if (reply.Length > 0) { Say(reply); lastSpeech = Time.unscaledTime; }
            return true;
        }

        // 0.25: für die Jarvis-Anzeige
        internal bool IsSpeaking => Speaking(Time.unscaledTime) && (source != null && source.isPlaying);
        internal float ArmedLeft(float now) => armedUntil - now;
        private readonly float[] vbuf = new float[256];
        internal float VoiceLevel
        {
            get
            {
                if (source == null || !source.isPlaying) return 0f;
                source.GetOutputData(vbuf, 0);
                float sum = 0f; for (int i = 0; i < vbuf.Length; i++) sum += vbuf[i] * vbuf[i];
                return Mathf.Sqrt(sum / vbuf.Length);
            }
        }

        internal bool Busy => (source != null && source.isPlaying) || Time.unscaledTime < deafUntil || (Jarvis.Voice != null && !Jarvis.Voice.Ready.IsEmpty);

        internal void SayText(string text) { lastSpeech = Time.unscaledTime; Say(text); }

        /// <summary>0.62: ein Stück der KI-Antwort, wird nach dem laufenden Satz angehängt (nicht abgeschnitten).</summary>
        internal void SayChunk(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || !Jarvis.Unlocked) return;   // 0.73.3: JAR-1
            lastSpeech = Time.unscaledTime;
            if (Jarvis.CfgLogHeard.Value) LethalFlowPlugin.Log.LogInfo("[Jarvis] sagt: " + text);
            JarvisNet.ShareSay(text);
            ToChat(text);
            if (Mute || Jarvis.Voice == null || Jarvis.Voice.Broken) return;
            Jarvis.Voice.Say(text, false, Speaker.Self, true);
        }

        /// <summary>0.62: KI-Text Satz für Satz erzeugen – der erste ist zu hören, während der nächste noch entsteht.</summary>
        internal void SaySentences(string text)
        {
            foreach (var s in System.Text.RegularExpressions.Regex.Split(text ?? "", @"(?<=[.!?])\s+")) SayChunk(s.Trim());
        }

        internal void PlayRecording(float[] samples, int rate)
        {
            var clip = AudioClip.Create("JarvisBlackbox", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            lastSpeech = Time.unscaledTime + clip.length;
            Play(clip, true);
        }

        /// <summary>0.21: Jarvis schweigt und hört nicht hin, solange etwas anderes abgespielt wird (Blackbox früherer Crews).</summary>
        internal void Hold(float seconds)
        {
            lastSpeech = Time.unscaledTime + seconds;
            deafUntil = Time.unscaledTime + seconds;
        }

        /// <summary>0.75 Test-Hook (Gerätetest): Text wie gehört behandeln (englisch wird umgesetzt), dann als Befehl ausführen.</summary>
        internal bool TestText(string text)
        {
            var w = new string((text ?? "").ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) || ch == '\'' ? ch : ' ').ToArray()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var c = w.Select(_ => 1f).ToList();
            if (L.JarvisEn) EnInput.Map(w, c);
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Test-Text: '{text}' -> '{string.Join(" ", w)}'");
            if (TryAnswer(w, Time.unscaledTime)) return true;
            return Run(w);
        }

        internal void TestVoice()
        {
            var me = Local;
            Say(me != null ? L.J($"Ich bin bereit, {Names.SpokenName(me)}.", $"I'm ready, {Names.SpokenName(me)}.") : L.J("Ich bin bereit.", "I'm ready."));
        }

        internal void Warn(string text)
        {
            lastSpeech = Time.unscaledTime;
            Say(text);
        }

        /// <summary>0.51: Warnung, die alle gleichzeitig bekommen – nicht zusätzlich an Mitspieler weitergeben (sonst doppelt).</summary>
        internal void WarnShared(string text)
        {
            lastSpeech = Time.unscaledTime;
            if (!Jarvis.Unlocked) return;   // 0.71
            if (Jarvis.CfgLogHeard.Value) LethalFlowPlugin.Log.LogInfo("[Jarvis] sagt (für alle): " + text);
            ToChat(text);
            if (Mute || Jarvis.Voice == null || Jarvis.Voice.Broken) return;
            Jarvis.Voice.Say(text, false);
        }

        internal void Incoming(string text)
        {
            lastSpeech = Time.unscaledTime;
            Say(text, true);
        }

        internal static PlayerControllerB Local => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
        internal static JarvisBehaviour Instance => instance != null ? instance : (instance = Object.FindObjectOfType<JarvisBehaviour>());
        private static JarvisBehaviour instance;
        private void Awake() { instance = this; }
    }
}

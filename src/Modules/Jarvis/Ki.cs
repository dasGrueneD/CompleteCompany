// Jarvis 0.49 (eigener Code): KI über die Claude-API als Ergänzung.
//
// Sicherheit ("es ist wichtig, dass sich davon nichts im Code wiederfinden lässt"):
// - Kein Schlüssel im Code, in der Config, im Profil oder im ZIP. Der Schlüssel liegt nur auf dem PC des Hosts in
//   LocalLow\ZeekerssRBLX\Lethal Company\API-KEY.txt (bis 0.73.2: LethalFlow-KI-Schluessel.txt, wird umbenannt). Beim ersten
//   Start wird er mit dem Windows-Schutz (DPAPI, an das Windows-Konto gebunden) in API-KEY.dat verschlüsselt und die Klartext-Datei gelöscht.
// - Nur der Host benutzt seinen Schlüssel. Mitspieler schicken nur den gehörten Satz an den Host (Netcode),
//   der Host fragt die API und schickt die Antwort zurück. Der Schlüssel verlässt den Host-PC nie und steht nie im Log.
// - Die KI führt nichts selbst aus. Sie wählt einen festen Jarvis-Befehl (der dann mit allen Regeln läuft),
//   formuliert eine Nachricht an Mitspieler oder antwortet bei Small Talk. Spielwissen bekommt sie nicht.
// - Grenzen: Anfragen pro Runde (Host), 2 s Abstand pro Spieler, Textlänge. Abschaltbar im Menü und per "KI aus".
//
// APIs (0.49.1): Claude (api.anthropic.com/v1/messages), ChatGPT (api.openai.com/v1/responses), Gemini (generativelanguage.googleapis.com generateContent).
// Direkt per UnityWebRequest; die offiziellen SDKs laufen nicht im Unity-Mono der Mod.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace LethalFlow.Modules.Jarvis
{
    internal enum KiMode { NurWennUnverstanden, JederBefehl }
    internal enum KiProvider { Unbekannt, Claude, ChatGPT, Gemini }

    internal static class Ki
    {
        internal static ConfigEntry<bool> CfgUse, CfgHostAllow, CfgFiller;
        internal static ConfigEntry<KiMode> CfgMode;
        internal static ConfigEntry<string> CfgModel, CfgModelOther;

        // 0.49.1: Auswahl mit Pfeilen, Stand 24.12.2026, je Anbieter günstig → klug
        internal static readonly string[] Models =
        {
            "claude-haiku-5-5", "claude-sonnet-5-6", "claude-opus-5-6", "claude-fable-5-2",
            "gpt-6-luna", "gpt-6.1-terra", "gpt-6.2-sol", "gpt-6.3-astra",
            "gemini-3.5-flash-lite", "gemini-4-hydrogen", "gemini-4-argon", "gemini-4-neon",
            "Andere",
        };

        /// <summary>Schnelles Gemini-Modell, auf das ausgewichen wird, wenn ein anderes nicht antwortet.</summary>
        internal const string GeminiFallback = "gemini-3.5-flash-lite";

        /// <summary>Ersetzt beim Laden abgelöste Modelle durch den Nachfolger (sonst setzt BepInEx still auf das erste der Liste).</summary>
        private sealed class ModelList : AcceptableValueList<string>
        {
            private static readonly Dictionary<string, string> Successor = new Dictionary<string, string>
            {
                { "claude-sonnet-5-5", "claude-sonnet-5-6" }, { "claude-opus-5-5", "claude-opus-5-6" },
                { "gpt-6.1-sol", "gpt-6.2-sol" }, { "gpt-6-astra", "gpt-6.3-astra" }, { "gemini-3.1-pro-preview", "gemini-4-neon" },
                { "gemini-3.8-flash", GeminiFallback }, // lief im Gerätetest (12/2026) jedes Mal in die Zeitüberschreitung
            };
            public ModelList() : base(Models) { }
            public override object Clamp(object value) => value is string s && Successor.TryGetValue(s, out var n) ? n : base.Clamp(value);
            public override bool IsValid(object value) => !(value is string s && Successor.ContainsKey(s)) && base.IsValid(value);
        }

        internal static string Model
        {
            get
            {
                var m = (CfgModel?.Value ?? "claude-haiku-5-5").Trim();
                if (m == "Andere") m = (CfgModelOther?.Value ?? "").Trim();
                return m;
            }
        }

        internal static KiProvider ProviderOf(string model)
        {
            var m = (model ?? "").ToLowerInvariant();
            if (m.StartsWith("claude")) return KiProvider.Claude;
            if (m.StartsWith("gemini") || m.StartsWith("gemma")) return KiProvider.Gemini;
            if (m.StartsWith("gpt") || m.StartsWith("chatgpt") || (m.Length > 1 && m[0] == 'o' && char.IsDigit(m[1]))) return KiProvider.ChatGPT;
            return KiProvider.Unbekannt;
        }
        internal static ConfigEntry<int> CfgLimit;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string s = Jarvis.Section;
            CfgUse = c.Bind(s, "KI benutzen", true, "Jarvis fragt eine Online-KI, wenn er etwas nicht versteht. Geht nur, wenn der Host einen KI-Schlüssel hat. Per Sprache: „Jarvis, KI aus“ / „KI an“.");
            CfgMode = c.Bind(s, "KI wann fragen", KiMode.NurWennUnverstanden, "NurWennUnverstanden: feste Befehle antworten sofort, die KI nur bei Unverstandenem. JederBefehl: jeder Satz nach „Jarvis“ geht zuerst an die KI (langsamer).");
            CfgFiller = c.Bind(s, "KI Überbrückungssätze", true, "Während die KI nachdenkt, sagt Jarvis sofort einen kurzen Satz wie „Gute Frage …“ oder „Einen Moment …“.");
            CfgHostAllow = c.Bind(s, "KI für alle erlauben", true, "HOST-Einstellung: Mitspieler dürfen deinen KI-Schlüssel mitbenutzen (nur wenn du einen hast).");
            CfgModel = c.Bind(s, "KI-Modell", "claude-haiku-5-5", new ConfigDescription("HOST-Einstellung: welches KI-Modell antwortet. Claude (Anthropic), ChatGPT (OpenAI) oder Gemini (Google), jeweils von günstig/schnell bis klug/teuer. „Andere“ = eigenes Modell aus der Zeile darunter. Für jeden Anbieter braucht der Host einen eigenen Schlüssel.", new ModelList()));
            CfgModelOther = c.Bind(s, "KI-Modell (Andere)", "", "HOST-Einstellung: eigene Modell-ID, wenn oben „Andere“ gewählt ist (z. B. claude-sonnet-5, gpt-6.1-terra, gemini-3.6-flash). Der Anbieter wird am Namen erkannt: claude-…, gpt-… / o…, gemini-….");
            CfgLimit = c.Bind(s, "KI-Anfragen pro Runde", 200, new ConfigDescription("HOST-Einstellung: Höchstzahl KI-Anfragen pro Runde (ab Landung) für alle zusammen.", new AcceptableValueRange<int>(0, 2000)));
            HostSync.Register("jarvis.ki", () => CfgHostAllow.Value && KiKey.Has(ProviderOf(Model)) ? 1f : 0f, 0f);
            KiKey.Load();
            KiHost.Install();
        }

        /// <summary>Kann mein Jarvis gerade die KI fragen?</summary>
        internal static bool Available
        {
            get
            {
                if (CfgUse == null || !CfgUse.Value) return false;
                if (HostSync.IsHost || NetworkManager_IsOffline) return KiKey.Has(ProviderOf(Model));
                return HostSync.GetBool("jarvis.ki");
            }
        }

        private static bool NetworkManager_IsOffline => Unity.Netcode.NetworkManager.Singleton == null || !Unity.Netcode.NetworkManager.Singleton.IsListening;

        // ---------- Anfrage von meinem Jarvis ----------
        private static int lastId, waitingId = -1;
        private static float waitingSince;

        /// <summary>Satz an die KI geben. true = Anfrage läuft (Jarvis hat einen Überbrückungssatz gesagt).</summary>
        internal static bool Ask(List<string> words, JarvisBehaviour j, PlayerControllerB me)
        {
            if (!Available || words == null || me == null) return false;
            var heard = string.Join(" ", words.Where(x => x != Jarvis.Hotword)).Trim();
            if (heard.Length < 2) return false;
            int id = ++lastId;
            waitingId = id;
            waitingSince = Time.unscaledTime;
            var context = KiBrain.Context(me, heard);
            // 0.62: Überbrückung nicht sofort, sondern nach einer kurzen, gelernten Pause; dauert es lange, ein zweiter Satz
            askedAt = Time.realtimeSinceStartup; streamed = 0; firstSaid = false; ToneTiming = true;
            fillerKind = KiBrain.Kind(words);
            filler1At = Time.unscaledTime + FirstFillerDelay; filler2At = Time.unscaledTime + 5f; filler1Done = filler2Done = !CfgFiller.Value;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI gefragt: '{heard}' (Überbrückung nach {FirstFillerDelay:0.0} s, falls bis dahin keine Antwort)");
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.IsServer) KiHost.Request(nm != null && nm.IsListening ? nm.LocalClientId : 0UL, context, json => Result(id, json), raw => Partial(id, raw));
            else
            {
                Messages.SendToHost("jarvis.ki.q", 64 + context.Length * 4, w => { w.WriteValueSafe(id); w.WriteValueSafe(context); });
                KiHost.ClientWait(id, json => Result(id, json));
            }
            return true;
        }

        /// <summary>"Stopp": wartende Antwort verwerfen.</summary>
        internal static void Cancel() { waitingId = -1; ToneTiming = false; }

        // ---------- 0.62: Tempo ----------
        private static float askedAt, filler1At, filler2At;
        private static bool filler1Done, filler2Done, firstSaid;
        private static int fillerKind, streamed;
        internal static bool ToneTiming;                       // nächster eigener Ton = erste KI-Antwort → Zeit loggen
        private static readonly List<float> latencies = new List<float>();

        /// <summary>Wann der erste Überbrückungssatz kommt: so, dass er ungefähr dann endet, wenn die Antwort meist da ist.
        /// Antwortet die KI im Schnitt sehr schnell, kommt er praktisch nie (Antwort ist vorher da).</summary>
        private static float FirstFillerDelay
        {
            get
            {
                float exp = latencies.Count == 0 ? 1.8f : latencies.Average();
                if (exp < 1.0f) return exp + 0.4f;
                return Mathf.Clamp(exp - 0.9f, 0.35f, 1.0f);
            }
        }

        internal static float MsSinceAsk => (Time.realtimeSinceStartup - askedAt) * 1000f;

        private static void FirstWords(string how)
        {
            if (firstSaid) return;
            firstSaid = true;
            filler1Done = filler2Done = true; // jetzt kommt echte Antwort, keine Überbrückung mehr
            float s = Time.realtimeSinceStartup - askedAt;
            latencies.Add(s); if (latencies.Count > 6) latencies.RemoveAt(0);
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI-Zeit: Antworttext nach {s * 1000f:0} ms da ({how}).");
        }

        /// <summary>Streaming (nur beim Host): fertige Sätze der Antwort schon sprechen, während der Rest noch kommt.</summary>
        private static void Partial(int id, string raw)
        {
            if (id != waitingId || !KiBrain.PartialIsAnswer(raw)) return;
            var t = KiBrain.PartialText(raw);
            if (t == null) return;
            int cap = Math.Min(t.Length, 220);
            int end = -1;
            for (int i = cap - 2; i >= streamed; i--)
            {
                char ch = t[i];
                if ((ch == '.' || ch == '!' || ch == '?') && t[i + 1] == ' ') { end = i + 1; break; }
            }
            if (end <= streamed) return;
            var chunk = KiBrain.Clean(t.Substring(streamed, end - streamed));
            streamed = end;
            var j = JarvisBehaviour.Instance;
            if (chunk.Length == 0 || j == null) return;
            FirstWords("Streaming, erster Satz");
            j.SayChunk(chunk);
        }

        internal static void Tick()
        {
            if (waitingId >= 0)
            {
                float now = Time.unscaledTime;
                var jb = JarvisBehaviour.Instance;
                if (!filler1Done && now >= filler1At) { filler1Done = true; jb?.PlayFiller(fillerKind); }
                else if (!filler2Done && filler1Done && now >= filler2At) { filler2Done = true; jb?.PlayFiller(3); }
            }
            if (waitingId >= 0 && Time.unscaledTime - waitingSince > 25f)
            {
                waitingId = -1;
                JarvisBehaviour.Instance?.SayText(L.J("Die KI antwortet gerade nicht.", "The AI isn't answering right now."));
            }
            KiHost.Tick();
        }

        private static void Result(int id, string json)
        {
            if (id != waitingId) return; // abgebrochen oder überholt
            waitingId = -1;
            var j = JarvisBehaviour.Instance;
            var me = JarvisBehaviour.Local;
            if (j == null || me == null || me.isPlayerDead) return;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI-Zeit: komplette Antwort nach {MsSinceAsk:0} ms.");
            try
            {
                var a = KiBrain.Parse(json);
                if (streamed > 0 && a.Art == "antwort")
                {
                    // Anfang wurde schon gesprochen → nur den Rest
                    string raw = KiBrain.RawText(json);
                    string rest = raw.Length > streamed && streamed < 220 ? KiBrain.Clean(raw.Substring(streamed, Math.Min(raw.Length, 220) - streamed)) : "";
                    if (rest.Length > 0) j.SayChunk(rest);
                    LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI: antwort (gestreamt) | {KiBrain.Tidy(raw)}");
                    return;
                }
                if (a.Art != "nichts") FirstWords("ohne Streaming"); else ToneTiming = false;
                if (a.Art != "antwort") ToneTiming = false; // Ton-Zeit nur bei gesprochenen KI-Antworten messen
                j.KiAnswer(a, me);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] KI-Antwort: " + e.Message); j.SayText("Da ist etwas schiefgelaufen."); }
        }

        /// <summary>"KI aus" / "KI an" per Sprache.</summary>
        internal static string Toggle(List<string> w)
        {
            bool off = w.Contains("aus") || w.Contains("ausschalten") || w.Contains("abschalten");
            bool on = w.Contains("an") || w.Contains("ein") || w.Contains("einschalten") || w.Contains("anschalten");
            if (!off && !on) return Available ? L.J("Die KI ist an.", "The AI is on.") : CfgUse.Value ? L.J("Die KI ist an, aber der Host hat keinen KI-Schlüssel.", "The AI is on, but the host has no AI key.") : L.J("Die KI ist aus.", "The AI is off.");
            CfgUse.Value = on && !off;
            Cancel();
            if (!CfgUse.Value) return L.J("KI ist aus. Ich verstehe jetzt nur noch meine festen Befehle.", "AI is off. I now only understand my fixed commands.");
            return Available ? L.J("KI ist an.", "AI is on.") : L.J("KI ist an, aber der Host hat keinen KI-Schlüssel.", "AI is on, but the host has no AI key.");
        }
    }

    // ---------- Schlüssel: nur lokal, verschlüsselt mit dem Windows-Schutz ----------
    // Eine Datei, ein Schlüssel pro Zeile. Anbieter am Anfang erkannt: sk-ant- = Claude, AIza oder AQ. = Gemini, sk- = ChatGPT.
    internal static class KiKey
    {
        // 0.73.3: internationaler, schlichter Name
        private const string PlainName = "API-KEY.txt", SecureName = "API-KEY.dat";
        private const string OldPlain = "LethalFlow-KI-Schluessel.txt", OldSecure = "LethalFlow-KI-Schluessel.dat";
        internal const string FileName = PlainName;

        /// <summary>0.73.3: Dateien mit dem alten Namen einmal umbenennen.</summary>
        private static void Migrate()
        {
            foreach (var (o, n) in new[] { (OldSecure, SecureName), (OldPlain, PlainName) })
            {
                try
                {
                    var op = Path.Combine(Folder, o); var np = Path.Combine(Folder, n);
                    if (!File.Exists(op)) continue;
                    if (File.Exists(np)) { LethalFlowPlugin.Log.LogWarning($"[Jarvis] Alte Schlüssel-Datei {o} bleibt liegen, {n} gibt es schon."); continue; }
                    File.Move(op, np);
                    LethalFlowPlugin.Log.LogInfo($"[Jarvis] Schlüssel-Datei umbenannt: {o} → {n}.");
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Umbenennen der Schlüssel-Datei: " + e.GetType().Name); }
            }
        }
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LethalFlow.Jarvis.KI"); // kein Geheimnis, nur Zusatz für DPAPI
        private static readonly Dictionary<KiProvider, string> keys = new Dictionary<KiProvider, string>();

        internal static bool Has(KiProvider p) => keys.ContainsKey(p);
        internal static bool Any => keys.Count > 0;
        internal static string Folder => Application.persistentDataPath;
        internal static string Summary => keys.Count == 0 ? "keiner" : string.Join(", ", keys.Keys.OrderBy(k => k));

        private static KiProvider Detect(string k)
        {
            if (k.StartsWith("sk-ant-")) return KiProvider.Claude;
            if (k.StartsWith("AIza") || k.StartsWith("AQ.")) return KiProvider.Gemini;
            if (k.StartsWith("sk-")) return KiProvider.ChatGPT;
            return KiProvider.Unbekannt;
        }

        private static bool Plausible(string k) => k.Length > 30 && k.Length < 600 && k.All(ch => ch > 32 && ch < 127);

        /// <summary>Zeilen lesen, erkannte Schlüssel übernehmen (spätere Zeilen ersetzen frühere desselben Anbieters).</summary>
        private static int Take(string text)
        {
            int n = 0;
            foreach (var line in (text ?? "").Split('\n'))
            {
                var k = line.Trim();
                if (k.Length == 0 || k.StartsWith("#")) continue;
                var p = Detect(k);
                if (p == KiProvider.Unbekannt || !Plausible(k)) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Eine Zeile in der API-KEY-Datei ist kein bekannter Schlüssel (sk-ant-, sk-, AIza, AQ.) und wird ignoriert."); continue; }
                keys[p] = k;
                n++;
            }
            return n;
        }

        internal static void Load()
        {
            keys.Clear();
            Migrate();
            try
            {
                var plain = Path.Combine(Folder, PlainName);
                var secure = Path.Combine(Folder, SecureName);
                if (File.Exists(secure))
                {
                    var dec = Unprotect(File.ReadAllBytes(secure));
                    if (dec == null) LethalFlowPlugin.Log.LogWarning("[Jarvis] Gespeicherte KI-Schlüssel lassen sich auf diesem PC/Konto nicht entschlüsseln. Lege die Datei neu an.");
                    else { Take(Encoding.UTF8.GetString(dec)); Array.Clear(dec, 0, dec.Length); }
                }
                if (File.Exists(plain))
                {
                    // neue Schlüssel kommen dazu bzw. ersetzen den alten desselben Anbieters
                    if (Take(File.ReadAllText(plain)) > 0)
                    {
                        var all = string.Join("\n", keys.Values);
                        var enc = Protect(Encoding.UTF8.GetBytes(all));
                        if (enc != null)
                        {
                            File.WriteAllBytes(secure, enc);
                            File.Delete(plain);
                            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI-Schlüssel verschlüsselt gespeichert ({SecureName}: {Summary}), die Klartext-Datei ist gelöscht.");
                        }
                        else LethalFlowPlugin.Log.LogWarning("[Jarvis] Windows-Verschlüsselung nicht verfügbar. Die KI-Schlüssel bleiben in der Klartext-Datei, bitte nicht weitergeben.");
                    }
                }
                if (keys.Count == 0) LethalFlowPlugin.Log.LogInfo($"[Jarvis] Kein KI-Schlüssel ({Path.Combine(Folder, PlainName)} fehlt), KI nur über einen Host mit Schlüssel.");
                else LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI-Schlüssel vorhanden für: {Summary}.");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] KI-Schlüssel nicht lesbar: " + e.GetType().Name); keys.Clear(); }
        }

        /// <summary>Nur für die API-Anfrage. Nie loggen, nie übers Netz.</summary>
        internal static string Get(KiProvider p) => keys.TryGetValue(p, out var k) ? k : null;

        /// <summary>0.49.1: Ordner mit der Schlüssel-Datei im Explorer öffnen.</summary>
        internal static void OpenFolder()
        {
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Folder.Replace('/', '\\') + "\""); }
            catch { Application.OpenURL("file:///" + Folder); }
        }

        // DPAPI (crypt32), Windows-Konto gebunden
        [StructLayout(LayoutKind.Sequential)]
        private struct Blob { public int Size; public IntPtr Data; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref Blob data, string desc, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref Blob data, IntPtr desc, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr mem);

        private const int UiForbidden = 0x1;

        private static byte[] Protect(byte[] data) => Run(data, true);
        private static byte[] Unprotect(byte[] data) => Run(data, false);

        private static byte[] Run(byte[] data, bool protect)
        {
            var hIn = GCHandle.Alloc(data, GCHandleType.Pinned);
            var hEnt = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
            var output = new Blob();
            try
            {
                var input = new Blob { Size = data.Length, Data = hIn.AddrOfPinnedObject() };
                var ent = new Blob { Size = Entropy.Length, Data = hEnt.AddrOfPinnedObject() };
                bool ok = protect
                    ? CryptProtectData(ref input, "LethalFlow", ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref ent, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output);
                if (!ok || output.Data == IntPtr.Zero) return null;
                var r = new byte[output.Size];
                Marshal.Copy(output.Data, r, 0, output.Size);
                return r;
            }
            catch { return null; }
            finally
            {
                if (output.Data != IntPtr.Zero) LocalFree(output.Data);
                hIn.Free(); hEnt.Free();
            }
        }
    }

    // ---------- Host: nimmt Anfragen an, fragt die API, schickt Antworten zurück ----------
    internal static class KiHost
    {
        private const string Url = "https://api.anthropic.com/v1/messages";
        private static int used;                 // Anfragen in dieser Runde
        private static bool wasLanded;
        private static long tokensIn, tokensOut, tokensCached;
        private static readonly Dictionary<ulong, float> lastBy = new Dictionary<ulong, float>();
        private static readonly Dictionary<int, Action<string>> clientWaits = new Dictionary<int, Action<string>>();

        internal static void Install()
        {
            Messages.OnHost("jarvis.ki.q", (sender, r) =>
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out string context);
                Request(sender, context, json => Messages.SendToClient(sender, "jarvis.ki.a", 64 + json.Length * 4, w => { w.WriteValueSafe(id); w.WriteValueSafe(json); }));
            });
            Messages.On("jarvis.ki.a", r =>
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out string json);
                if (clientWaits.TryGetValue(id, out var cb)) { clientWaits.Remove(id); cb(json); }
            });
            Messages.OnReset += () => { lastBy.Clear(); clientWaits.Clear(); };
        }

        internal static void ClientWait(int id, Action<string> cb)
        {
            if (clientWaits.Count > 20) clientWaits.Clear();
            clientWaits[id] = cb;
        }

        internal static void Tick()
        {
            var sor = StartOfRound.Instance;
            if (sor == null) return;
            bool landed = sor.shipHasLanded;
            if (landed && !wasLanded) used = 0; // neue Runde ab Landung
            wasLanded = landed;
        }

        private static string Error(string art, string text) => JsonConvert.SerializeObject(new { art, befehl = "", an = "", text });

        /// <summary>Läuft nur beim Host (oder allein). context kommt evtl. von einem Mitspieler: nur Text, wird gekürzt.</summary>
        internal static void Request(ulong sender, string context, Action<string> done, Action<string> partial = null)
        {
            if (!Ki.CfgHostAllow.Value && sender != LocalId) { done(Error("antwort", L.J("Der Host hat die KI für Mitspieler ausgeschaltet.", "The host has switched off the AI for teammates."))); return; }
            var prov = Ki.ProviderOf(Ki.Model);
            if (prov == KiProvider.Unbekannt) { done(Error("antwort", L.J("Das eingestellte KI-Modell kenne ich nicht.", "I don't know the configured AI model."))); return; }
            if (!KiKey.Has(prov)) { done(Error("antwort", L.J($"Der Host hat keinen Schlüssel für {prov}.", $"The host has no key for {prov}."))); return; }
            float now = Time.unscaledTime;
            if (lastBy.TryGetValue(sender, out var t) && now - t < 2f) { done(Error("nichts", "")); return; }
            lastBy[sender] = now;
            if (used >= Ki.CfgLimit.Value) { done(Error("antwort", L.J("Meine KI-Verbindung ist für diese Runde aufgebraucht.", "My AI connection is used up for this round."))); return; }
            used++;
            context = context ?? "";
            if (context.Length > 1500) context = context.Substring(0, 1500);
            Gameplay.FlowRunner.I.StartCoroutine(Call(prov, Ki.Model, context, done, sender == LocalId ? partial : null));
        }

        private static ulong LocalId => Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0UL;

        private static IEnumerator Call(KiProvider prov, string model, string context, Action<string> done, Action<string> partial)
        {
            string url; JObject body;
            switch (prov)
            {
                case KiProvider.ChatGPT:
                    // OpenAI Responses API, Structured Outputs über text.format
                    url = "https://api.openai.com/v1/responses";
                    body = new JObject
                    {
                        ["model"] = model,
                        ["instructions"] = KiBrain.System,
                        ["input"] = context,
                        ["max_output_tokens"] = 1500,
                        ["text"] = new JObject { ["format"] = new JObject { ["type"] = "json_schema", ["name"] = "jarvis", ["schema"] = KiBrain.Schema(), ["strict"] = true } },
                    };
                    break;
                case KiProvider.Gemini:
                    // Google Gemini generateContent, JSON-Ausgabe über generationConfig.responseFormat
                    url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(model) + ":generateContent";
                    var gs = KiBrain.Schema();
                    gs.Remove("additionalProperties");
                    body = new JObject
                    {
                        ["systemInstruction"] = new JObject { ["parts"] = new JArray(new JObject { ["text"] = KiBrain.System }) },
                        ["contents"] = new JArray(new JObject { ["role"] = "user", ["parts"] = new JArray(new JObject { ["text"] = context }) }),
                        ["generationConfig"] = new JObject { ["responseFormat"] = new JObject { ["text"] = new JObject { ["mimeType"] = "APPLICATION_JSON", ["schema"] = gs } } },
                    };
                    // Ohne Angabe denken die großen Gemini-Modelle mit „medium“/„high“ und brauchen länger als das Zeitlimit von 20 s.
                    // Nur Gemini 3/4 kennt thinkingLevel; Flash-Lite steht von sich aus auf „minimal“.
                    if ((model.StartsWith("gemini-3") || model.StartsWith("gemini-4")) && !model.Contains("flash-lite"))
                        body["generationConfig"]["thinkingConfig"] = new JObject { ["thinkingLevel"] = "low" };
                    break;
                default:
                    // Anthropic Messages API, Structured Outputs über output_config.format
                    url = "https://api.anthropic.com/v1/messages";
                    body = new JObject
                    {
                        ["model"] = model,
                        ["max_tokens"] = 1500,
                        ["output_config"] = new JObject
                        {
                            ["effort"] = "low",
                            ["format"] = new JObject { ["type"] = "json_schema", ["schema"] = KiBrain.Schema() },
                        },
                        ["system"] = new JArray(new JObject { ["type"] = "text", ["text"] = KiBrain.System, ["cache_control"] = new JObject { ["type"] = "ephemeral" } }),
                        ["messages"] = new JArray(new JObject { ["role"] = "user", ["content"] = context }),
                    };
                    // 0.62.1: eigene Anfragen immer als Stream (auch Opus/Sonnet); das Ersatzmodell bei Ablehnung gibt es nur ohne Stream
                    if (partial != null) body["stream"] = true;
                    else if (UsesFallback(model)) body["fallbacks"] = "default"; // Ablehnung durch Sicherheitsfilter → Anthropic nimmt automatisch ein Ersatzmodell
                    break;
            }
            var bytes = Encoding.UTF8.GetBytes(body.ToString(Formatting.None));
            bool stream = body["stream"] != null;
            SseHandler sse = stream ? new SseHandler(partial) : null;
            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(bytes);
                req.downloadHandler = stream ? (DownloadHandler)sse : new DownloadHandlerBuffer();
                // Gemini mit Ausweichmodell bekommt weniger Zeit, damit beides in die 25 s passt, die Jarvis wartet
                bool canFallBack = prov == KiProvider.Gemini && model != Ki.GeminiFallback;
                req.timeout = canFallBack ? 12 : 20;
                req.SetRequestHeader("content-type", "application/json");
                var key = KiKey.Get(prov);
                if (prov == KiProvider.ChatGPT) req.SetRequestHeader("Authorization", "Bearer " + key);
                else if (prov == KiProvider.Gemini) req.SetRequestHeader("x-goog-api-key", key);
                else
                {
                    req.SetRequestHeader("x-api-key", key);
                    req.SetRequestHeader("anthropic-version", "2026-10-21");
                    if (body["fallbacks"] != null) req.SetRequestHeader("anthropic-beta", "server-side-fallback-2026-07-01");
                }
                key = null;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                yield return req.SendWebRequest();
                string text = stream ? sse.Raw : req.downloadHandler != null ? req.downloadHandler.text : "";
                if (req.result != UnityWebRequest.Result.Success)
                {
                    LethalFlowPlugin.Log.LogWarning($"[Jarvis] KI-Anfrage an {prov} ({model}) fehlgeschlagen: HTTP {req.responseCode} {ApiError(text) ?? req.error}");
                    bool timedOut = req.responseCode == 0 && req.error != null && req.error.Contains("timeout");
                    if (canFallBack && (timedOut || req.responseCode == 503))
                    {
                        LethalFlowPlugin.Log.LogInfo($"[Jarvis] Weiche auf {Ki.GeminiFallback} aus.");
                        yield return Call(prov, Ki.GeminiFallback, context, done, partial);
                        yield break;
                    }
                    done(Error("antwort", prov == KiProvider.Gemini && timedOut ? L.J("Google antwortet gerade nicht, versuch es später nochmal.", "Google isn't answering right now, try again later.") : prov == KiProvider.Gemini && req.responseCode == 429 ? L.J("Google lässt dieses Modell gerade nicht zu. Das Kontingent ist aufgebraucht, oder das Modell gibt es nur mit Abrechnung.", "Google won't allow this model right now. The quota is used up, or the model needs billing.") : prov == KiProvider.Gemini && GeminiKeyRejected(req.responseCode, text) ? L.J("Der Gemini-Schlüssel wird abgelehnt. Erstelle in AI Studio einen neuen und prüfe das Projekt.", "The Gemini key is rejected. Create a new one in AI Studio and check the project.") : req.responseCode == 401 || req.responseCode == 403 ? L.J($"Der Schlüssel für {prov} wird nicht angenommen.", $"The key for {prov} is not accepted.") : req.responseCode == 404 ? L.J("Dieses KI-Modell gibt es beim Anbieter nicht.", "This AI model doesn't exist at the provider.") : req.responseCode == 429 ? L.J("Die KI ist gerade überlastet, versuch es gleich nochmal.", "The AI is overloaded right now, try again in a moment.") : L.J("Ich erreiche die KI gerade nicht.", "I can't reach the AI right now.")));
                    yield break;
                }
                string result;
                try { result = stream ? FinishStream(model, sse, sw.ElapsedMilliseconds) : Extract(prov, model, text, sw.ElapsedMilliseconds); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] KI-Antwort nicht lesbar: " + e.Message); result = Error("antwort", "Da ist etwas schiefgelaufen."); }
                done(result);
            }
        }

        private static string FinishStream(string model, SseHandler s, long ms)
        {
            if (s.ErrorText != null) throw new Exception(s.ErrorText);
            if (s.StopReason == "refusal") return Error("antwort", L.J("Dazu sage ich lieber nichts.", "I'd rather not say anything about that."));
            if (s.StopReason == "max_tokens") return Error("antwort", L.J("Da muss ich passen.", "I'll have to pass on that."));
            tokensIn += s.In; tokensOut += s.Out; tokensCached += s.Cache;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI ({model}, Streaming) antwortet nach {ms} ms, erstes Stück nach {s.FirstMs} ms. Runde: {used}/{Ki.CfgLimit.Value} Anfragen. Tokens gesamt seit Start: {tokensIn} rein (+{tokensCached} aus Cache), {tokensOut} raus.");
            var txt = s.Json.ToString().Trim();
            if (txt.Length == 0) return Error("nichts", "");
            JObject.Parse(txt);
            return txt;
        }

        /// <summary>0.62: Server-Sent Events der Anthropic-API lesen (läuft im Spiel-Thread).</summary>
        private sealed class SseHandler : DownloadHandlerScript
        {
            private readonly Action<string> onJson;
            private readonly Decoder dec = Encoding.UTF8.GetDecoder();
            private readonly StringBuilder line = new StringBuilder(), raw = new StringBuilder();
            private readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            internal readonly StringBuilder Json = new StringBuilder();
            internal string StopReason, ErrorText;
            internal long In, Out, Cache, FirstMs = -1;
            internal string Raw => raw.ToString();

            public SseHandler(Action<string> onJson) : base(new byte[16384]) { this.onJson = onJson; }

            protected override bool ReceiveData(byte[] data, int len)
            {
                if (data == null || len <= 0) return true;
                var chars = new char[dec.GetCharCount(data, 0, len)];
                dec.GetChars(data, 0, len, chars, 0);
                if (raw.Length < 4000) raw.Append(chars);
                foreach (char ch in chars)
                {
                    if (ch == '\n') { Line(line.ToString()); line.Length = 0; }
                    else if (ch != '\r') line.Append(ch);
                }
                return true;
            }

            private void Line(string l)
            {
                if (!l.StartsWith("data:")) return;
                var d = l.Substring(5).Trim();
                if (d.Length == 0 || d[0] != '{') return;
                JObject o;
                try { o = JObject.Parse(d); } catch { return; }
                switch ((string)o["type"])
                {
                    case "message_start":
                        In = (long?)o["message"]?["usage"]?["input_tokens"] ?? 0;
                        Cache = (long?)o["message"]?["usage"]?["cache_read_input_tokens"] ?? 0;
                        break;
                    case "content_block_delta":
                        if ((string)o["delta"]?["type"] != "text_delta") break;
                        if (FirstMs < 0) FirstMs = sw.ElapsedMilliseconds;
                        Json.Append((string)o["delta"]["text"]);
                        try { onJson?.Invoke(Json.ToString()); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] KI-Streaming: " + e.Message); }
                        break;
                    case "message_delta":
                        StopReason = (string)o["delta"]?["stop_reason"] ?? StopReason;
                        Out = (long?)o["usage"]?["output_tokens"] ?? Out;
                        break;
                    case "error":
                        ErrorText = (string)o["error"]?["message"] ?? "Streaming-Fehler";
                        break;
                }
            }
        }

        private static bool UsesFallback(string m) => m.StartsWith("claude-opus-5") || m.StartsWith("claude-fable-5") || m.StartsWith("claude-sonnet-5-5") || m.StartsWith("claude-sonnet-5-6");

        private static bool GeminiKeyRejected(long code, string body) =>
            code == 401 || code == 403 || (body != null && body.Contains("API_KEY_INVALID"));

        private static string ApiError(string body)
        {
            try { var o = JObject.Parse(body); var e = o["error"]; return e == null ? null : $"{e["type"] ?? e["status"] ?? e["code"]}: {e["message"]}"; } catch { return null; }
        }

        private static string Extract(KiProvider prov, string model, string body, long ms)
        {
            var o = JObject.Parse(body);
            string txt = null;
            long tin = 0, tout = 0, tcache = 0;
            switch (prov)
            {
                case KiProvider.ChatGPT:
                    tin = (long?)o["usage"]?["input_tokens"] ?? 0;
                    tout = (long?)o["usage"]?["output_tokens"] ?? 0;
                    foreach (var item in o["output"] ?? new JArray())
                    {
                        if ((string)item["type"] != "message") continue;
                        foreach (var part in item["content"] ?? new JArray())
                        {
                            if ((string)part["type"] == "refusal") return Error("antwort", L.J("Dazu sage ich lieber nichts.", "I'd rather not say anything about that."));
                            if ((string)part["type"] == "output_text") txt = (string)part["text"];
                        }
                    }
                    if ((string)o["status"] == "incomplete" && txt == null) return Error("antwort", L.J("Da muss ich passen.", "I'll have to pass on that."));
                    break;
                case KiProvider.Gemini:
                    tin = (long?)o["usageMetadata"]?["promptTokenCount"] ?? 0;
                    tout = (long?)o["usageMetadata"]?["candidatesTokenCount"] ?? 0;
                    var cand = o["candidates"]?.FirstOrDefault();
                    var fr = (string)cand?["finishReason"];
                    if (fr == "SAFETY" || fr == "PROHIBITED_CONTENT" || fr == "BLOCKLIST") return Error("antwort", L.J("Dazu sage ich lieber nichts.", "I'd rather not say anything about that."));
                    var parts = cand?["content"]?["parts"];
                    if (parts != null) txt = string.Concat(parts.Where(pt => pt["text"] != null && !((bool?)pt["thought"] ?? false)).Select(pt => (string)pt["text"]));
                    break;
                default:
                    var u = o["usage"];
                    tin = (long?)u?["input_tokens"] ?? 0;
                    tout = (long?)u?["output_tokens"] ?? 0;
                    tcache = (long?)u?["cache_read_input_tokens"] ?? 0;
                    var stop = (string)o["stop_reason"];
                    if (stop == "refusal") return Error("antwort", L.J("Dazu sage ich lieber nichts.", "I'd rather not say anything about that."));
                    if (stop == "max_tokens") return Error("antwort", L.J("Da muss ich passen.", "I'll have to pass on that."));
                    txt = o["content"]?.FirstOrDefault(b => (string)b["type"] == "text")?["text"]?.ToString();
                    break;
            }
            tokensIn += tin; tokensOut += tout; tokensCached += tcache;
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] KI ({model}) antwortet nach {ms} ms. Runde: {used}/{Ki.CfgLimit.Value} Anfragen. Tokens gesamt seit Start: {tokensIn} rein (+{tokensCached} aus Cache), {tokensOut} raus.");
            if (string.IsNullOrEmpty(txt)) return Error("nichts", "");
            txt = txt.Trim();
            if (txt.StartsWith("```")) txt = txt.Trim('`').Replace("json\n", "").Trim(); // falls ein Anbieter Markdown drumherum schreibt
            JObject.Parse(txt); // muss gültiges JSON sein
            return txt;
        }
    }

    // ---------- Was die KI weiß und darf ----------
    internal static class KiBrain
    {
        internal sealed class Answer { public string Art = "nichts", Befehl = "", An = "", Text = ""; }

        /// <summary>0.75: Systemanweisung; bei englischem Jarvis mit Zusatz (Antworten englisch, Gehörtes ist englisch).</summary>
        internal static string System => L.JarvisEn ? SystemDe + EnNote : SystemDe;
        private const string EnNote = @"

WICHTIG (englischer Spieler): Der Spieler spricht ENGLISCH. Die Zeile ""Gehört"" ist eine grobe deutsche Wort-für-Wort-Umsetzung, die Zeile ""Original"" ist der englische Satz, der zählt. ""befehl"" schreibst du trotzdem als deutschen Befehl (so wie oben beschrieben). ""text"" (Nachricht und Antwort) schreibst du auf ENGLISCH, gleiche Regeln (1 bis 2 kurze Sätze, höchstens 180 Zeichen bzw. 100 bei Nachrichten).";
        internal const string SystemDe =
@"Du bist Jarvis, der Sprachbegleiter eines Spielers im Koop-Horrorspiel Lethal Company (Mitarbeiter einer Firma sammeln auf Monden Schrott, um eine Quote zu erfüllen).
Die Eingabe kommt aus einer einfachen deutschen Spracherkennung mit begrenztem Wortschatz. Sie ist oft fehlerhaft: Wörter fehlen oder sind ähnlich klingende Wörter. Rate, was gemeint war.

Antworte nur im vorgegebenen JSON. Wähle genau eine Art:

1. art = ""befehl"": Der Spieler will etwas, das einer dieser festen Befehle kann. Schreib in ""befehl"" genau eine Zeile in diesem Wortlaut (klein, ohne Satzzeichen, Platzhalter ersetzen):
status | leben | gewicht | inventar | akku | uhrzeit | quote | geld | beute | wetter | monster | sale | auftrag | status schiff | was sollen wir machen | hilfe
licht an | licht aus | tür auf | tür zu | teleporter | teleporter <name> | inverse | landen | abheben | sofort landen | sofort abheben
flieg nach <mond> | zufälliger mond | neuer anzug | zeig <name> auf dem terminal | zeig <name> auf dem bildschirm | drohne hol die beute | drohne sonar
bestelle <zahl als wort> <ware> | was kostet <ware> | belebe <name> wieder
info <name> | verbindung <name> | mannschaft | lebt <name> noch | zeig mir den rückweg | leuchtfackel
nachricht abspielen | todesnachricht abspielen | log abspielen | nachricht erneut | sei still | rede wieder
tür auf | tür zu | geschütz aus | mine aus | falle aus | alle fallen aus
musik | anderes lied | musik aus | wie viele credits brauchen wir noch
wo ist der ausgang | wo ist das schiff | was ist das wert | blende die monster | hupe | wie lange hält die tür | ist der strom an | was weißt du über <monster>
sind wir allein | bist du da | wer war vor uns hier | erzähl eine geschichte | ich habe angst | was hält die firma von uns | wie gefährlich ist es hier
Erfinde keine anderen Befehle. Jarvis prüft selbst, ob der Befehl gerade erlaubt ist, und stellt selbst Rückfragen.

2. art = ""nachricht"": Der Spieler will einem Mitspieler oder allen etwas ausrichten (""sag Sam, dass ..."", ""schreib allen ...""). ""an"" = genau ein Name aus der Spielerliste, oder ""alle"", oder ""mich"" (Notiz an sich selbst). ""text"" = die Nachricht, kurz, direkt an den Empfänger formuliert (du-Form), höchstens 100 Zeichen. Beispiel: ""sag Sam dass da etwas in seiner Nähe ist"" -> an ""Sam"", text ""Da ist etwas in deiner Nähe!"".

3. art = ""antwort"": Small Talk, Fragen an dich, Wortspiele, Witze, Langeweile, Angst. ""text"" = deine gesprochene Antwort: Deutsch, 1 bis 2 kurze Sätze, höchstens 180 Zeichen, trocken-humorvoll, etwas geheimnisvoll, weckt Neugier, leistet Gesellschaft. Keine Aufzählungen, kein Markdown, keine Emojis.
Du kennst den aktuellen Spielstand NICHT. Erfinde nie Fakten über Beute, Monster, Mitspieler, Zeit oder Orte. Sag nie, dass jemand tot ist oder lebt. Für Spielinfos verweise auf die festen Befehle (z. B. ""Frag mich nach dem Status."").
Behaupte nie, du hättest etwas getan. Wenn der Spieler etwas will, das Jarvis nicht kann, sag freundlich, dass du das nicht kannst.

4. art = ""nichts"": Der Satz ist offensichtlich nicht an dich gerichtet oder völlig unverständlich.

Felder, die du nicht brauchst, sind leere Zeichenketten.";

        internal static JObject Schema() => JObject.Parse(@"{
  ""type"": ""object"",
  ""properties"": {
    ""art"": { ""type"": ""string"", ""enum"": [""befehl"", ""nachricht"", ""antwort"", ""nichts""] },
    ""befehl"": { ""type"": ""string"" },
    ""an"": { ""type"": ""string"" },
    ""text"": { ""type"": ""string"" }
  },
  ""required"": [""art"", ""befehl"", ""an"", ""text""],
  ""additionalProperties"": false
}");

        /// <summary>Was der Host an die API gibt: Satz + Namen, Monde, Waren, grober eigener Ort. Keine Spielwerte.</summary>
        internal static string Context(PlayerControllerB me, string heard)
        {
            var sb = new StringBuilder();
            var names = Names.Others(me).Select(Names.SpokenName).Where(n => !string.IsNullOrWhiteSpace(n)).Take(12).ToList();
            sb.Append("Mitspieler: ").Append(names.Count > 0 ? string.Join(", ", names) : "(keine)").Append('\n');
            var sor = StartOfRound.Instance;
            if (sor != null && sor.levels != null)
                sb.Append("Monde: ").Append(string.Join(", ", sor.levels.Where(l => l != null).Select(World.MoonDisplay).Where(n => n.Length > 0).Take(30))).Append('\n');
            sb.Append("Waren: ").Append(string.Join(", ", Ship.WareNames())).Append('\n');
            string where = Commands.InOrbit ? "im Schiff im Orbit" : me.isInsideFactory ? "in einem Gebäude auf einem Mond" : Ship.NearShip(me) ? "am Schiff auf einem Mond" : "draußen auf einem Mond";
            sb.Append("Spieler ist gerade: ").Append(where).Append('\n');
            sb.Append("Gehört: \"").Append(heard.Length > 300 ? heard.Substring(0, 300) : heard).Append('"');
            if (L.JarvisEn && !string.IsNullOrEmpty(EnInput.LastOriginal)) sb.Append("\nOriginal: \"").Append(EnInput.LastOriginal.Length > 300 ? EnInput.LastOriginal.Substring(0, 300) : EnInput.LastOriginal).Append('"');
            return sb.ToString();
        }

        // ---------- 0.62: Teil-JSON beim Streaming ----------
        private static readonly System.Text.RegularExpressions.Regex ArtRx = new System.Text.RegularExpressions.Regex("\"art\"\\s*:\\s*\"(\\w+)\"");
        private static readonly System.Text.RegularExpressions.Regex TextRx = new System.Text.RegularExpressions.Regex("\"text\"\\s*:\\s*\"");

        internal static bool PartialIsAnswer(string raw) { var m = ArtRx.Match(raw ?? ""); return m.Success && m.Groups[1].Value == "antwort"; }

        /// <summary>Den bisher gelieferten Inhalt von "text" lesen (Escapes aufgelöst, unvollständiges Ende weggelassen). null = noch nicht angefangen.</summary>
        internal static string PartialText(string raw)
        {
            var m = TextRx.Match(raw ?? "");
            if (!m.Success) return null;
            var sb = new StringBuilder();
            for (int i = m.Index + m.Length; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (i + 1 >= raw.Length) break;
                char e = raw[++i];
                switch (e)
                {
                    case 'n': case 'r': case 't': sb.Append(' '); break;
                    case 'u':
                        if (i + 4 >= raw.Length) return sb.ToString();
                        try { sb.Append((char)Convert.ToInt32(raw.Substring(i + 1, 4), 16)); } catch { }
                        i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            return sb.ToString();
        }

        internal static string RawText(string json) { try { return JObject.Parse(json)["text"]?.ToString() ?? ""; } catch { return ""; } }

        internal static string Clean(string s) => Tidy((s ?? "").Replace('\n', ' '));

        /// <summary>0.63.3: Reste aus der KI-Ausgabe weg (HTML-Tags wie &lt;/br&gt;, JSON-Schwänze wie '" ,"x":', Klammern).</summary>
        internal static string Tidy(string s)
        {
            s = global::System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]*>", " ");
            s = global::System.Text.RegularExpressions.Regex.Replace(s, "\"\\s*[,}].*$", "");
            s = s.Replace("<", "").Replace(">", "").Replace("/br", " ");
            s = global::System.Text.RegularExpressions.Regex.Replace(s, "\\s+", " ");
            return s.Trim().TrimEnd('}', '{', '"', ',', ' ').TrimStart('{', '"', ' ');
        }

        internal static Answer Parse(string json)
        {
            var o = JObject.Parse(json);
            string S(string k, int max) { var v = Tidy((o[k]?.ToString() ?? "").Replace('\n', ' ')); return v.Length > max ? v.Substring(0, max) : v; }
            return new Answer { Art = S("art", 20).ToLowerInvariant(), Befehl = S("befehl", 80).ToLowerInvariant(), An = S("an", 40), Text = S("text", 220) };
        }

        private static readonly string[] QuestionStarts = { "was", "wie", "warum", "wieso", "weshalb", "wer", "wo", "wann", "welche", "welcher", "weißt", "glaubst", "meinst", "hast", "bist", "kannst", "magst", "denkst", "findest", "gibt", "ist" };
        private static readonly string[] CommandWords = { "mach", "mache", "hol", "hole", "bestell", "bestelle", "zeig", "zeige", "flieg", "fliege", "öffne", "schließ", "schick", "schicke", "sag", "sage", "schreib", "schreibe", "starte", "start", "lande", "landen", "abheben", "kauf", "kaufe", "licht", "tür", "drohne", "teleporter", "bitte" };

        /// <summary>0 = Frage, 1 = Befehl, 2 = Plaudern (für den passenden Überbrückungssatz).</summary>
        internal static int Kind(List<string> w)
        {
            var r = w.Where(x => x != Jarvis.Hotword).ToList();
            if (r.Any(CommandWords.Contains)) return 1;
            if (r.Count > 0 && QuestionStarts.Contains(r[0])) return 0;
            if (r.Any(x => x == "was" || x == "wie" || x == "warum")) return 0;
            return 2;
        }

        internal static readonly string[][] Fillers =
        {
            new[] { L.J("Gute Frage.", "Good question."), L.J("Hm, mal überlegen.", "Hm, let me think."), L.J("Interessant.", "Interesting.") },
            new[] { L.J("Einen Moment.", "One moment."), L.J("Verstanden.", "Understood."), L.J("Mal sehen.", "Let's see.") },
            new[] { L.J("Ach.", "Oh."), L.J("Na ja.", "Well."), L.J("Weißt du was?", "You know what?") },
            new[] { L.J("Gleich.", "Coming."), L.J("Moment noch.", "Just a moment."), L.J("Fast.", "Almost.") }, // 0.62.1: zweiter, kurzer Satz nach 5 s (kurz, damit er die Antwort kaum aufhält)
        };
    }
}

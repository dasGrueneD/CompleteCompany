// Jarvis: genauere Spracherkennung mit Whisper (whisper.cpp, MIT-Lizenz), 0.63.
// Mischbetrieb: Vosk hört weiter dauernd mit (Hotword "Jarvis", "Stopp", Ja/Nein-Antworten). Sobald jemand Jarvis
// wirklich etwas sagt (nach dem Hotword, mit Taste, beim Diktat), wird genau dieser Satz zusätzlich an Whisper gegeben.
// Whisper läuft als eigenes Programm (whisper-cli.exe) außerhalb des Spiels, das Spiel wartet nicht darauf.
// Klappt etwas nicht (Dateien fehlen, Fehler, zu langsam), nimmt Jarvis einfach wieder das Vosk-Ergebnis.
//
// Ordner: jarvis/whisper (Prozessor-Version + Modell ggml-*.bin), optional jarvis/whisper-cuda (Nvidia-Grafikkarte).
// Messung mit echter Stimme (12.11.): Vosk 34 % falsche Wörter, Whisper base mit Namens-Hinweis 11 % (0,26 s Grafikkarte, 1,7 s Prozessor).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx.Configuration;

namespace LethalFlow.Modules.Jarvis
{
    internal enum WhisperModel { Automatisch, Base, Small }

    internal static class Whisper
    {
        internal static ConfigEntry<bool> CfgOn, CfgGpu, CfgShort;
        internal static ConfigEntry<WhisperModel> CfgModel;
        private static string baseModel, smallModel;
        private static string serverModel;
        internal static ConfigEntry<int> CfgThreads;

        private static string cpuExe, gpuExe, model;
        private static volatile bool gpuBroken;
        private static readonly object runLock = new object();
        private static int counter;

        /// <summary>Für Tests und Log: was zuletzt passiert ist.</summary>
        internal static volatile string LastInfo = "";

        internal static void Install(ConfigFile c, string jarvisDir)
        {
            CfgOn = c.Bind(Jarvis.Section, "Whisper", true, "Genauere Spracherkennung mit Whisper für alles, was du Jarvis sagst (Vosk hört weiter auf das Hotword). Aus = nur Vosk wie früher.");
            CfgGpu = c.Bind(Jarvis.Section, "Whisper auf der Grafikkarte", true, "Nvidia-Grafikkarte benutzen, wenn der Ordner jarvis/whisper-cuda da ist (etwa 0,3 s statt 1,7 s). Klappt es nicht, nimmt Jarvis den Prozessor.");
            CfgShort = c.Bind(Jarvis.Section, "Whisper auch für kurze Befehle", true, "Auch kurze Befehle (bis 3 Wörter, z. B. „Licht aus“) gehen über Whisper. Aus = kurze Befehle nur mit Vosk (schneller, aber ungenauer).");
            CfgModel = c.Bind(Jarvis.Section, "Whisper-Modell", WhisperModel.Automatisch, "Base = schnell (Grafikkarte 0,3 s, Prozessor 2–3 s). Small = genauer, aber größer (Grafikkarte ca. 0,35 s, Prozessor 6 s und mehr). Automatisch = Small auf der Grafikkarte, Base auf dem Prozessor. Small braucht die Datei ggml-small-q5_1.bin im Ordner jarvis/whisper oder jarvis/whisper-cuda, sonst nimmt Jarvis Base.");
            CfgModel.SettingChanged += (s, e) => Restart();
            CfgGpu.SettingChanged += (s, e) => Restart();
            CfgThreads = c.Bind(Jarvis.Section, "Whisper Prozessor-Kerne", 4, new ConfigDescription("So viele Kerne nutzt Whisper ohne Grafikkarte.", new AcceptableValueRange<int>(1, 16)));

            var cpuDir = Path.Combine(jarvisDir, "whisper");
            var gpuDir = Path.Combine(jarvisDir, "whisper-cuda");
            cpuExe = Path.Combine(cpuDir, "whisper-cli.exe");
            gpuExe = Path.Combine(gpuDir, "whisper-cli.exe");
            if (!File.Exists(cpuExe)) cpuExe = null;
            if (!File.Exists(gpuExe)) gpuExe = null;
            baseModel = FindModel(cpuDir, "base") ?? FindModel(gpuDir, "base");
            smallModel = FindModel(cpuDir, "small") ?? FindModel(gpuDir, "small");
            var model = baseModel ?? smallModel;
            if (model == null || (cpuExe == null && gpuExe == null))
                LethalFlowPlugin.Log.LogInfo("[Jarvis] Whisper nicht vorhanden (Ordner jarvis/whisper mit whisper-cli.exe und ggml-*.bin fehlt), Jarvis nutzt nur Vosk.");
            else
            {
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Whisper bereit: Modelle {(baseModel != null ? "Base" : "")}{(baseModel != null && smallModel != null ? " + " : "")}{(smallModel != null ? "Small" : "")}, Einstellung {CfgModel.Value}, Prozessor {(cpuExe != null ? "ja" : "nein")}, Grafikkarte {(gpuExe != null ? "ja" : "nein")}.");
                KillLeftovers();
                if (CfgOn.Value) ThreadPool.QueueUserWorkItem(_ => { lock (runLock) EnsureServer(); });
                UnityEngine.Application.quitting += StopServer;
            }
        }

        // ---------- 0.63.2: whisper-server läuft dauerhaft (Modell nur einmal laden, spart ~1 s je Satz) ----------
        private static Process server;
        private static string serverUrl;
        private static bool serverGpu, serverFailed;

        /// <summary>0.65: welches Modell gerade gilt (Einstellung, Grafikkarte, vorhandene Dateien).</summary>
        private static string CurrentModel()
        {
            bool gpu = CfgGpu.Value && gpuExe != null && !gpuBroken;
            bool small = CfgModel.Value == WhisperModel.Small || (CfgModel.Value == WhisperModel.Automatisch && gpu);
            if (small && smallModel != null) return smallModel;
            return baseModel ?? smallModel;
        }

        /// <summary>Einstellung geändert: Server mit dem neuen Modell neu starten (im Hintergrund).</summary>
        private static void Restart()
        {
            if (!Available) return;
            ThreadPool.QueueUserWorkItem(_ => { lock (runLock) { serverFailed = false; EnsureServer(); } });
        }

        private static string ServerExe(string cli) => cli == null ? null : Path.Combine(Path.GetDirectoryName(cli), "whisper-server.exe");

        /// <summary>Nach einem Absturz des Spiels kann ein alter Server übrig sein: nur unsere eigenen beenden.</summary>
        private static void KillLeftovers()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("whisper-server"))
                {
                    try
                    {
                        var f = p.MainModule?.FileName ?? "";
                        if (f.IndexOf(Path.DirectorySeparatorChar + LethalFlowPlugin.Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 || f.IndexOf(Path.Combine("jarvis", "whisper"), StringComparison.OrdinalIgnoreCase) >= 0)
                        { p.Kill(); LethalFlowPlugin.Log.LogInfo("[Jarvis] Alten Whisper-Server beendet."); }
                    }
                    catch { }
                }
            }
            catch { }
        }

        internal static void StopServer()
        {
            try { if (server != null && !server.HasExited) server.Kill(); } catch { }
            server = null; serverUrl = null;
        }

        /// <summary>Startet den Server (Grafikkarte, sonst Prozessor). Nur unter runLock aufrufen. true = bereit.</summary>
        private static bool EnsureServer()
        {
            bool wantGpu = CfgGpu.Value && gpuExe != null && !gpuBroken;
            if (server != null && !server.HasExited && serverUrl != null && serverGpu == wantGpu && serverModel == CurrentModel()) return true;
            if (serverFailed) return false;
            StopServer();
            foreach (var gpu in wantGpu ? new[] { true, false } : new[] { false })
            {
                var exe = ServerExe(gpu ? gpuExe : cpuExe);
                if (exe == null || !File.Exists(exe)) continue;
                if (StartServer(exe, gpu)) return true;
                if (gpu) { gpuBroken = true; LethalFlowPlugin.Log.LogWarning("[Jarvis] Whisper-Server auf der Grafikkarte startet nicht, nehme den Prozessor."); }
            }
            serverFailed = true;
            LethalFlowPlugin.Log.LogInfo("[Jarvis] Whisper-Server nicht verfügbar, nutze whisper-cli je Satz.");
            return false;
        }

        private static bool StartServer(string exe, bool gpu)
        {
            var sw = Stopwatch.StartNew();
            int port;
            var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            l.Start(); port = ((System.Net.IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            var model = CurrentModel();
            var args = $"-m {Q(model)} -l {(L.JarvisEn ? "en" : "de")} -nt -t {(gpu ? 4 : Math.Max(1, CfgThreads.Value))} --host 127.0.0.1 --port {port}" + (gpu ? "" : " -ng");
            var errBuf = new StringBuilder();
            try
            {
                var p = new Process { StartInfo = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe), RedirectStandardOutput = true, RedirectStandardError = true } };
                p.OutputDataReceived += (s, e) => { };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null && errBuf.Length < 4000) lock (errBuf) errBuf.AppendLine(e.Data); };
                p.Start();
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                var url = $"http://127.0.0.1:{port}";
                while (sw.ElapsedMilliseconds < 30000)
                {
                    if (p.HasExited) break;
                    try
                    {
                        var rq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url + "/");
                        rq.Timeout = 1000; rq.Proxy = null;
                        using (var rs = (System.Net.HttpWebResponse)rq.GetResponse()) if ((int)rs.StatusCode < 500) { server = p; serverUrl = url; serverGpu = gpu; serverModel = model; break; }
                    }
                    catch (System.Net.WebException we) when (we.Response is System.Net.HttpWebResponse hr && (int)hr.StatusCode < 500) { server = p; serverUrl = url; serverGpu = gpu; serverModel = model; break; }
                    catch { }
                    Thread.Sleep(250);
                }
                if (server == p)
                {
                    LethalFlowPlugin.Log.LogInfo($"[Jarvis] Whisper-Server läuft ({(gpu ? "Grafikkarte" : "Prozessor")}, Modell {Path.GetFileName(model)}, Port {port}, Start {sw.ElapsedMilliseconds} ms).");
                    return true;
                }
                try { if (!p.HasExited) p.Kill(); } catch { }
                string tail; lock (errBuf) tail = string.Join(" | ", errBuf.ToString().Split('\n').Where(x => x.Trim().Length > 0).Reverse().Take(3).Reverse());
                LethalFlowPlugin.Log.LogWarning($"[Jarvis] Whisper-Server ({(gpu ? "Grafikkarte" : "Prozessor")}) nicht bereit: {tail}");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Whisper-Server startet nicht: " + e.Message); }
            return false;
        }

        private static string RunServer(short[] pcm, string prompt)
        {
            var boundary = "----LethalFlow" + DateTime.Now.Ticks.ToString("x");
            byte[] body;
            using (var ms = new MemoryStream())
            {
                void Field(string name, string value)
                {
                    var b = Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n");
                    ms.Write(b, 0, b.Length);
                }
                Field("response_format", "json");
                Field("temperature", "0.0");
                Field("language", L.JarvisEn ? "en" : "de");
                if (!string.IsNullOrEmpty(prompt)) Field("prompt", prompt);
                var h = Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"satz.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
                ms.Write(h, 0, h.Length);
                var wav = WavBytes(pcm);
                ms.Write(wav, 0, wav.Length);
                var e = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");
                ms.Write(e, 0, e.Length);
                body = ms.ToArray();
            }
            var rq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(serverUrl + "/inference");
            rq.Method = "POST"; rq.Proxy = null; rq.Timeout = 15000; rq.ReadWriteTimeout = 15000;
            rq.ContentType = "multipart/form-data; boundary=" + boundary;
            rq.ContentLength = body.Length;
            using (var st = rq.GetRequestStream()) st.Write(body, 0, body.Length);
            using (var rs = rq.GetResponse())
            using (var rd = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            {
                var json = rd.ReadToEnd();
                var t = Newtonsoft.Json.Linq.JObject.Parse(json)["text"]?.ToString();
                return t?.Replace("\r", " ").Replace("\n", " ").Trim();
            }
        }

        private static string FindModel(string dir, string kind)
        {
            if (!Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "ggml-" + kind + "*.bin").OrderBy(x => x.Length).FirstOrDefault();
        }

        internal static bool Available => CfgOn != null && CfgOn.Value && (baseModel != null || smallModel != null) && (cpuExe != null || gpuExe != null);

        /// <summary>Soll dieser Satz über Whisper laufen? (eingeschaltet; kurze Befehle je nach Einstellung)</summary>
        internal static bool Wants(List<string> voskWords)
        {
            if (!Available) return false;
            if (!CfgShort.Value && voskWords != null && voskWords.Count > 0 && voskWords.Count <= 3) return false;
            return true;
        }

        internal static bool Enough(short[] audio) => audio != null && audio.Length >= 16000 * 0.4f;

        // ---------- Hinweis (Prompt): Namen, die Whisper sonst falsch schreibt ----------
        private const string FixedHint = "Thumper, Jester, Bracken, Coil Head, Hoarding Bug, Snare Flea, Bunker Spider, Nutcracker, Masked, Artifice, Rend, Titan, Dine, March, Offense, Assurance, Vow, Experimentation, Adamance, Embrion, Credits, Quote, Schiff, Terminal, Taschenlampe, Walkie, Hebel.";

        private const string FixedHintEn = "Thumper, Jester, Bracken, Coil Head, Hoarding Bug, Snare Flea, Bunker Spider, Nutcracker, Masked, Artifice, Rend, Titan, Dine, March, Offense, Assurance, Vow, Experimentation, Adamance, Embrion, credits, quota, ship, terminal, flashlight, walkie, lever.";

        internal static string Prompt()
        {
            var sb = new StringBuilder("Jarvis, ");
            try
            {
                foreach (var p in Names.Players())
                {
                    var n = Names.SpokenName(p);
                    if (!string.IsNullOrWhiteSpace(n) && n != "Sör" && n != "Mäm") sb.Append(n).Append(", ");
                }
            }
            catch { }
            sb.Append(L.JarvisEn ? FixedHintEn : FixedHint);
            return sb.ToString().Replace("\"", "");
        }

        // ---------- Ausführen ----------
        /// <summary>Wandelt das Audio (16 kHz mono) im Hintergrund in Text um. done(text) läuft im Spiel-Thread; text = null bei Fehler.</summary>
        internal static void Transcribe(short[] pcm, string prompt, Action<string, long> done)
        {
            var copy = pcm;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var sw = Stopwatch.StartNew();
                string text = null;
                try { lock (runLock) text = Run(copy, prompt); }
                catch (Exception e) { LastInfo = "Fehler: " + e.Message; LethalFlowPlugin.Log.LogWarning("[Jarvis] Whisper fehlgeschlagen: " + e.Message); }
                long ms = sw.ElapsedMilliseconds;
                Jarvis.MainThread.Enqueue(() => done(text, ms));
            });
        }

        private static string Run(short[] pcm, string prompt)
        {
            if (EnsureServer())
            {
                try
                {
                    var st = RunServer(pcm, prompt);
                    if (st != null) { LastInfo = (serverGpu ? "Server Grafikkarte" : "Server Prozessor") + ": " + st; return st; }
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Whisper-Server-Anfrage fehlgeschlagen, nehme whisper-cli: " + e.Message); StopServer(); }
            }
            bool gpu = CfgGpu.Value && gpuExe != null && !gpuBroken;
            var text = RunOnce(gpu ? gpuExe : cpuExe ?? gpuExe, gpu, pcm, prompt, out var err);
            if (text == null && gpu && cpuExe != null)
            {
                // Grafikkarte geht nicht (keine Nvidia, Treiber zu alt ...): ab jetzt nur noch Prozessor
                gpuBroken = true;
                LethalFlowPlugin.Log.LogWarning("[Jarvis] Whisper auf der Grafikkarte klappt nicht, nehme ab jetzt den Prozessor. " + err);
                text = RunOnce(cpuExe, false, pcm, prompt, out err);
            }
            if (text == null) LethalFlowPlugin.Log.LogWarning("[Jarvis] Whisper lieferte nichts. " + err);
            return text;
        }

        private static string RunOnce(string exe, bool gpu, short[] pcm, string prompt, out string err)
        {
            err = "";
            if (exe == null) { err = "kein Programm"; return null; }
            var tmp = Path.Combine(Path.GetTempPath(), "LethalFlow-Jarvis-" + Interlocked.Increment(ref counter) % 4);
            var wav = tmp + ".wav";
            var txt = tmp + ".txt";
            try
            {
                WriteWav(wav, pcm);
                if (File.Exists(txt)) File.Delete(txt);
                var args = new StringBuilder();
                args.Append("-m ").Append(Q(CurrentModel())).Append(" -f ").Append(Q(wav)).Append(L.JarvisEn ? " -l en -nt -otxt -of " : " -l de -nt -otxt -of ").Append(Q(tmp));
                args.Append(" -t ").Append(gpu ? 4 : Math.Max(1, CfgThreads.Value));
                if (!gpu) args.Append(" -ng");
                if (!string.IsNullOrEmpty(prompt)) args.Append(" --prompt ").Append(Q(prompt));
                var psi = new ProcessStartInfo(exe, args.ToString())
                {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe),
                    RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using (var p = new Process { StartInfo = psi })
                {
                    var errBuf = new StringBuilder();
                    p.OutputDataReceived += (s, e) => { };
                    p.ErrorDataReceived += (s, e) => { if (e.Data != null && errBuf.Length < 4000) errBuf.AppendLine(e.Data); };
                    p.Start();
                    try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } err = "Zeitüberschreitung (15 s)"; return null; }
                    p.WaitForExit();
                    if (p.ExitCode != 0 || !File.Exists(txt))
                    {
                        var lines = errBuf.ToString().Split('\n').Where(l => l.Trim().Length > 0).ToList();
                        err = $"Ende {p.ExitCode}: " + string.Join(" | ", lines.Skip(Math.Max(0, lines.Count - 3)));
                        return null;
                    }
                }
                var t = File.ReadAllText(txt, Encoding.UTF8).Replace("\r", " ").Replace("\n", " ").Trim();
                LastInfo = (gpu ? "Grafikkarte" : "Prozessor") + ": " + t;
                return t;
            }
            finally
            {
                try { if (File.Exists(wav)) File.Delete(wav); } catch { }
                try { if (File.Exists(txt)) File.Delete(txt); } catch { }
            }
        }

        private static string Q(string s) => "\"" + s.Replace("\"", "") + "\"";

        private static void WriteWav(string path, short[] pcm) => File.WriteAllBytes(path, WavBytes(pcm));

        private static byte[] WavBytes(short[] pcm)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int bytes = pcm.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (var s in pcm) w.Write(s);
                w.Flush();
                return ms.ToArray();
            }
        }

        // ---------- Text → Wörter wie bei Vosk ----------
        // Whisper erfindet bei Stille gern Untertitel-Sätze
        private static readonly string[] Hallucinations = { "untertitel", "zdf", "amara", "vielen dank fürs zuschauen", "copyright", "swr" };
        private static readonly Dictionary<string, string> Fix = new Dictionary<string, string>
        {
            { "weist", "weißt" }, { "weiss", "weiß" }, { "weisst", "weißt" }, { "dumper", "thumper" }, { "tumper", "thumper" },
            { "chester", "jester" }, { "jarvis'", "jarvis" }, { "javis", "jarvis" }, { "jervis", "jarvis" },
        };

        /// <summary>Kleinbuchstaben, ohne Satzzeichen, Zahlen als Wörter, "sagt" → "sag" wenn nur "sag" ein Befehlswort ist. null = unbrauchbar.</summary>
        internal static List<string> Words(string text, HashSet<string> vocab)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var low = text.ToLowerInvariant();
            if (L.JarvisEn && !Dialog.Dictating) low = EnInput.MapText(low);   // 0.75: englisch -> deutsche Befehlswörter
            if (low.Contains("[") && Regex.Replace(low, @"\[[^\]]*\]|\([^)]*\)", "").Trim().Length == 0) return null; // nur "[Musik]" o. ä.
            if (Hallucinations.Any(low.Contains)) return null;
            low = Regex.Replace(low, @"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*", " ");
            low = Regex.Replace(low, @"\bart\s*-?\s*(fi|fis|fiss|fiß|ifiz|ifis|ifice|fice|i fis)\b", "artifice"); // "Art Fiss"
            // 0.63.6: typische Verhörer aus der ersten echten Runde (Sprachchat-Mikrofon)
            low = Regex.Replace(low, @"\bnach\s+(ich|ist|is|isch)\s+(dann|an|den|denn)\b", "nachricht an");
            low = Regex.Replace(low, @"\bnachricht\s+dann\b", "nachricht an");
            low = Regex.Replace(low, @"\bso\s+fort", "sofort ");
            low = Regex.Replace(low, @"\baffne\b", "öffne");
            low = Regex.Replace(low, @"\bschaibe(r|re)?ine\b", "schreibe eine");
            low = Regex.Replace(low, @"\bschaibe\b", "schreibe");
            low = Regex.Replace(low, @"\blieb\s+noch\s+(weer|wer|wär)\b", "lebt noch wer");
            low = Regex.Replace(low, @"\bwurst(los)?\s+", "wo ist ");
            low = Regex.Replace(low, @"(\d+)", m => " " + Num(m.Value) + " ");
            low = Regex.Replace(low, @"[^\p{L}\s]", " ");
            var list = new List<string>();
            foreach (var raw in low.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var w = raw;
                if (Fix.TryGetValue(w, out var f)) w = f;
                if (vocab != null && !vocab.Contains(w))
                {
                    // Befehlsform: Whisper schreibt oft "sagt Sam" / "fliegt nach" statt "sag" / "flieg"
                    if (w.Length > 3 && w.EndsWith("t") && vocab.Contains(w.Substring(0, w.Length - 1))) w = w.Substring(0, w.Length - 1);
                    else if (vocab.Contains(w + "t") && (w == "weiß")) w = w + "t";
                }
                list.Add(w);
            }
            return list;
        }

        private static readonly string[] Ones = { "null", "eins", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn", "elf", "zwölf", "dreizehn", "vierzehn", "fünfzehn", "sechzehn", "siebzehn", "achtzehn", "neunzehn" };
        private static readonly string[] Tens = { "", "", "zwanzig", "dreißig", "vierzig", "fünfzig", "sechzig", "siebzig", "achtzig", "neunzig" };

        /// <summary>Zahl als Wort(e): 3 → "drei", 25 → "fünfundzwanzig", 150 → "hundert fünfzig".</summary>
        internal static string Num(string digits)
        {
            if (!int.TryParse(digits, out int n) || n > 99999) return digits.Length > 0 ? string.Join(" ", digits.Select(d => Ones[d - '0'])) : "";
            if (n < 20) return Ones[n];
            if (n < 100) { int o = n % 10; return o == 0 ? Tens[n / 10] : (o == 1 ? "ein" : Ones[o]) + "und" + Tens[n / 10]; }
            if (n < 1000) { var h = n / 100; var rest = n % 100; return (h == 1 ? "hundert" : Ones[h] + "hundert") + (rest > 0 ? " " + Num(rest.ToString()) : ""); }
            var t = n / 1000; var r = n % 1000;
            return (t == 1 ? "tausend" : Num(t.ToString()) + "tausend") + (r > 0 ? " " + Num(r.ToString()) : "");
        }
    }
}

// Jarvis: Sprachausgabe mit Piper (eigener Code, 0.14).
// piper.exe läuft einmal im Hintergrund (Stimme bleibt geladen). Jede Zeile Text wird zu einer WAV-Datei,
// Piper meldet den Dateipfad auf stdout. Die Datei wird gelesen, gelöscht und im Spiel-Thread abgespielt.
// Gesprochen wird nur für den eigenen Spieler (2D-Ton, kein Netzwerk).

using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace LethalFlow.Modules.Jarvis
{
    internal sealed class Speaker
    {
        public struct Clip { public float[] Samples; public int Rate; public bool Radio; public ulong Owner; public string Text; public bool Follow; public long SynthMs; } // 0.62: Follow = nach dem laufenden Satz anhängen
        public const ulong Self = ulong.MaxValue;
        public const ulong Ship = ulong.MaxValue - 2; // 0.51: über den Schiffslautsprecher
        public const ulong Cache = ulong.MaxValue - 1; // 0.49: vorab erzeugt (Überbrückungssätze), nicht abspielen

        private Process proc;
        private readonly string exe, voice, voiceJson, outDir;
        private readonly float lengthScale;
        private readonly ConcurrentQueue<(string text, bool radio, ulong owner, bool follow)> pending = new ConcurrentQueue<(string, bool, ulong, bool)>();
        public readonly ConcurrentQueue<Clip> Ready = new ConcurrentQueue<Clip>();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private volatile bool running = true;
        public volatile bool Broken;
        private volatile string lastErr = "";

        public Speaker(string piperDir, string voicePath, float speed)
        {
            exe = Path.Combine(piperDir, "piper.exe");
            voice = voicePath;
            voiceJson = voicePath + ".json";
            lengthScale = speed > 0.1f ? 1f / speed : 1f;
            outDir = Path.Combine(Path.GetTempPath(), "LethalFlow-Jarvis");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.wav")) { try { File.Delete(f); } catch { } }
            new Thread(Loop) { IsBackground = true, Name = "Jarvis-Stimme" }.Start();
        }

        public void Say(string text, bool radio, ulong owner = Self, bool follow = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            pending.Enqueue((text.Replace('\n', ' ').Replace('\r', ' ').Trim(), radio, owner, follow));
            wake.Set();
        }

        private int generation;

        /// <summary>"Stopp": alles Wartende verwerfen, ein gerade erzeugter Satz wird danach weggeworfen.</summary>
        public void Cancel()
        {
            Interlocked.Increment(ref generation);
            while (pending.TryDequeue(out _)) { }
            while (Ready.TryDequeue(out _)) { }
        }

        public void Stop()
        {
            running = false;
            wake.Set();
            try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
        }

        private bool EnsureProcess()
        {
            if (proc != null && !proc.HasExited) return true;
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"-m \"{Vosk.SafePath(voice)}\" -c \"{Vosk.SafePath(voiceJson)}\" --length_scale {lengthScale.ToString(System.Globalization.CultureInfo.InvariantCulture)} --output_dir \"{Vosk.SafePath(outDir)}\"",
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            proc = Process.Start(psi);
            if (proc == null) return false;
            // stderr leeren (sonst blockiert Piper irgendwann), letzte Zeilen für Fehlermeldungen merken
            lastErr = "";
            proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) lastErr = e.Data.Trim(); };
            proc.BeginErrorReadLine();
            LethalFlowPlugin.Log.LogInfo("[Jarvis] Stimme gestartet (Piper).");
            return true;
        }

        private void Loop()
        {
            int failures = 0;
            // Selbsttest beim Start: einmal still synthetisieren, damit Fehler sofort im Log stehen
            try
            {
                var sw = Stopwatch.StartNew();
                var c = Synth("Test.");
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Stimme OK (Selbsttest {sw.ElapsedMilliseconds} ms, {c.Samples.Length} Samples, {c.Rate} Hz).");
            }
            catch (Exception e)
            {
                LethalFlowPlugin.Log.LogError($"[Jarvis] Stimme Selbsttest fehlgeschlagen: {e.Message}");
                try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
                proc = null;
            }
            while (running)
            {
                wake.WaitOne(500);
                while (running && pending.TryDequeue(out var item))
                {
                    try
                    {
                        int gen = generation;
                        var sw = Stopwatch.StartNew();
                        var clip = Synth(item.text);
                        clip.SynthMs = sw.ElapsedMilliseconds;
                        clip.Follow = item.follow;
                        if (gen != generation) continue; // während der Erzeugung abgebrochen
                        clip.Radio = item.radio;
                        clip.Owner = item.owner;
                        clip.Text = item.text;
                        Ready.Enqueue(clip);
                        failures = 0;
                    }
                    catch (Exception e)
                    {
                        failures++;
                        LethalFlowPlugin.Log.LogError($"[Jarvis] Sprachausgabe fehlgeschlagen: {e.Message}");
                        try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
                        proc = null;
                        if (failures >= 3) { Broken = true; LethalFlowPlugin.Log.LogError("[Jarvis] Stimme dreimal ausgefallen, Sprachausgabe bleibt aus."); return; }
                    }
                }
            }
        }

        private Clip Synth(string text)
        {
            if (!EnsureProcess()) throw new Exception("piper.exe startet nicht");
            var bytes = Encoding.UTF8.GetBytes(text + "\n");
            proc.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
            proc.StandardInput.BaseStream.Flush();
            var path = proc.StandardOutput.ReadLine();
            if (string.IsNullOrEmpty(path))
            {
                Thread.Sleep(300);
                string why = proc.HasExited ? $"Piper beendet (Code {proc.ExitCode} / 0x{proc.ExitCode:X8})" : "Piper hat nichts geliefert";
                throw new Exception(why + (lastErr.Length > 0 ? ": " + lastErr : " (keine Fehlermeldung von Piper)"));
            }
            path = path.Trim();
            LastPath = path;
            var clip = ReadWav(path);
            try { File.Delete(path); } catch { }
            return clip;
        }
        private string LastPath;

        private static Clip ReadWav(string path)
        {
            // kurz warten, falls Piper die Datei noch schließt
            byte[] d = null;
            for (int i = 0; i < 20; i++)
            {
                try { d = File.ReadAllBytes(path); break; }
                catch (IOException) { Thread.Sleep(25); }
            }
            if (d == null || d.Length < 44) throw new Exception("WAV unvollständig");
            int rate = BitConverter.ToInt32(d, 24);
            int bits = BitConverter.ToInt16(d, 34);
            int pos = 12, dataPos = -1, dataLen = 0;
            while (pos + 8 <= d.Length)
            {
                var id = Encoding.ASCII.GetString(d, pos, 4);
                int len = BitConverter.ToInt32(d, pos + 4);
                if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, d.Length - dataPos); break; }
                pos += 8 + len;
            }
            if (dataPos < 0 || bits != 16) throw new Exception("WAV-Format unbekannt");
            var s = new float[dataLen / 2];
            for (int i = 0; i < s.Length; i++) s[i] = BitConverter.ToInt16(d, dataPos + i * 2) / 32768f;
            return new Clip { Samples = s, Rate = rate };
        }
    }
}

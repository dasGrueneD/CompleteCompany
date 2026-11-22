// Jarvis: Spracherkennung (eigener Code, 0.14).
// Das Mikrofon-Audio kommt aus dem Sprachchat (Dissonance hängt uns hinter Rauschunterdrückung und Echo-Filter an).
// Dissonance liefert die Daten auch, wenn Push-to-Talk nicht gedrückt ist, gesendet wird dann aber nichts an die anderen.
// Erkannt wird in einem eigenen Thread, damit das Spiel nicht ruckelt. Ergebnisse landen in einer Warteschlange
// und werden im Spiel-Thread ausgewertet.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Dissonance.Audio.Capture;
using NAudio.Wave;
using Newtonsoft.Json.Linq;

namespace LethalFlow.Modules.Jarvis
{
    internal struct Heard
    {
        public string Text;
        public List<string> Words;
        public List<float> Conf;
        public bool FromKey;
        public bool EndOfKey;
        /// <summary>0.63: Lage dieses Satzes im Audio-Verlauf (Samples seit Start), für Whisper (Listener.Slice).</summary>
        public long Start, End;
    }

    internal sealed class Listener : IMicrophoneSubscriber
    {
        private const int Rate = 16000;
        private readonly IntPtr model;
        private IntPtr rec;
        private readonly Thread worker;
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly ConcurrentQueue<short[]> audio = new ConcurrentQueue<short[]>();
        public readonly ConcurrentQueue<Heard> Results = new ConcurrentQueue<Heard>();
        private volatile bool running = true;
        private volatile string pendingGrammar;

        /// <summary>Hotword-Modus: hört immer mit. Sonst nur, solange KeyHeld wahr ist.</summary>
        public volatile bool AlwaysListen;
        public volatile bool KeyHeld;
        /// <summary>Während Jarvis selbst spricht, wird das Mikrofon ignoriert (sonst hört er sich selbst).</summary>
        public volatile bool Deaf;
        /// <summary>0.24: Environment.TickCount, als zuletzt Sprache (Pegel über VoiceLevel) ankam.</summary>
        public volatile int LastVoiceTick = Environment.TickCount - 100000;
        private const int VoiceLevel = 700; // etwa 2 % Vollaussteuerung
        public volatile float Level;
        public float SecondsSinceVoice => unchecked(Environment.TickCount - LastVoiceTick) / 1000f;
        /// <summary>Für das Log: Format des ersten Mikrofon-Pakets (null = noch nichts gekommen).</summary>
        public volatile string FirstAudio;
        // Diagnose-Zähler (werden vom Spiel-Thread gelesen und zurückgesetzt)
        public int DiagPackets, DiagDropped, DiagFed, DiagResults;
        public float DiagPeak;
        public volatile string DiagLastKey;

        private bool keySession;   // nur im Worker-Thread
        private bool lastKey;      // nur im Worker-Thread
        private int keySamples;    // nur im Worker-Thread
        private int resetRequested;
        // 0.63: Verlauf der letzten 20 s (Ringpuffer), damit Whisper den ganzen Satz bekommt –
        // auch wenn Vosk ihn in zwei Ergebnisse zerlegt oder ein Teil ohne erkannte Wörter verworfen wurde.
        private const int RingMax = Rate * 20;
        private readonly short[] ring = new short[RingMax];
        private long total;        // so viele Samples gingen bisher an die Erkennung
        private long utterStart;   // Beginn des aktuellen Satzes (= Ende des vorigen Ergebnisses)
        private readonly object ringLock = new object();

        public long Now { get { lock (ringLock) return total; } }

        /// <summary>Audio ab Sample from bis jetzt (höchstens die letzten 20 s).</summary>
        public short[] Slice(long from)
        {
            lock (ringLock)
            {
                if (from < total - RingMax) from = total - RingMax;
                if (from < 0) from = 0;
                int n = (int)(total - from);
                if (n <= 0) return new short[0];
                var a = new short[n];
                for (int k = 0; k < n; k++) a[k] = ring[(from + k) % RingMax];
                return a;
            }
        }

        private void AddRing(short[] chunk)
        {
            lock (ringLock)
                foreach (var v in chunk) { ring[total % RingMax] = v; total++; }
        }

        /// <summary>0.63: Für AutoTests – Audio (16 kHz mono) so einspeisen, als käme es vom Mikrofon (in Echtzeit-Paketen).</summary>
        public static volatile bool Injecting;
        public static void InjectTest(short[] pcm)
        {
            var l = Jarvis.Ear;
            if (l == null || pcm == null) return;
            var t = new Thread(() =>
            {
                Injecting = true; // echtes Mikrofon solange stumm, sonst mischt es sich in die Erkennung
                l.RequestReset();
                Thread.Sleep(300);
                try {
                for (int i = 0; i < pcm.Length; i += 1600)
                {
                    var c = new short[Math.Min(1600, pcm.Length - i)];
                    Array.Copy(pcm, i, c, 0, c.Length);
                    int pk = 0;
                    foreach (var v in c) { int a = v < 0 ? -v : v; if (a > pk) pk = a; }
                    if (pk > VoiceLevel) l.LastVoiceTick = Environment.TickCount;
                    l.audio.Enqueue(c);
                    l.wake.Set();
                    Thread.Sleep(100);
                }
                // 1,5 s Stille hinterher, damit Vosk das Satzende erkennt
                for (int k = 0; k < 15; k++) { l.audio.Enqueue(new short[1600]); l.wake.Set(); Thread.Sleep(100); }
                } finally { Injecting = false; }
                LethalFlowPlugin.Log.LogInfo($"[Jarvis] Test-Audio eingespeist: {pcm.Length / (float)Rate:0.0} s bei {Rate} Hz.");
            }) { IsBackground = true, Name = "Jarvis-Testaudio" };
            t.Start();
        }

        // Umrechnung auf 16 kHz (im Dissonance-Thread)
        private float[] carry = new float[0];
        private double phase;

        public Listener(IntPtr model, string grammarJson)
        {
            this.model = model;
            rec = Vosk.RecognizerNew(model, Rate, grammarJson);
            if (rec == IntPtr.Zero) throw new Exception("Vosk-Erkenner konnte nicht angelegt werden");
            Vosk.vosk_recognizer_set_words(rec, 1);
            worker = new Thread(Loop) { IsBackground = true, Name = "Jarvis-Erkennung" };
            worker.Start();
        }

        public void SetGrammar(string json) { pendingGrammar = json; wake.Set(); }
        public void RequestReset() { Interlocked.Exchange(ref resetRequested, 1); wake.Set(); }

        public void Stop()
        {
            running = false;
            wake.Set();
        }

        // --- Dissonance (eigener Thread) ---
        // Rohes Mikrofon (vor Dissonance-Filtern) als Ersatz, falls die gefilterte Spur stumm ist
        public float DiagRawPeak;
        public int DiagRawPackets;
        public volatile bool UsingRaw;
        private int lastProcSignal = Environment.TickCount - 100000;
        private readonly object feedLock = new object();

        public void ReceiveRaw(ArraySegment<float> buffer, WaveFormat format)
        {
            Interlocked.Increment(ref DiagRawPackets);
            int ch = Math.Max(1, format.Channels);
            for (int q = 0; q < buffer.Count; q += ch) { float a = Math.Abs(buffer.Array[buffer.Offset + q]); if (a > DiagRawPeak) DiagRawPeak = a; }
            bool procSilent = unchecked(Environment.TickCount - lastProcSignal) > 3000;
            if (procSilent != UsingRaw) { UsingRaw = procSilent; lock (feedLock) phase = 0; }
            if (!procSilent) return;
            Feed(buffer, format);
        }

        public void ReceiveMicrophoneData(ArraySegment<float> buffer, WaveFormat format)
        {
            if (FirstAudio == null) FirstAudio = $"{format.SampleRate} Hz, {format.Channels} Kanal/Kanäle, {buffer.Count} Werte";
            Interlocked.Increment(ref DiagPackets);
            float pk = 0f;
            for (int q = 0; q < buffer.Count; q++) { float a = Math.Abs(buffer.Array[buffer.Offset + q]); if (a > pk) pk = a; }
            if (pk > DiagPeak) DiagPeak = pk;
            if (pk > 0.0005f) lastProcSignal = Environment.TickCount;
            if (UsingRaw) return;
            Feed(buffer, format);
        }

        private void Feed(ArraySegment<float> buffer, WaveFormat format)
        {
          lock (feedLock)
          {
            int inRate = format.SampleRate;
            int ch = Math.Max(1, format.Channels);
            int frames = buffer.Count / ch;
            if (frames <= 0) return;
            double step = (double)inRate / Rate;
            var outList = new short[(int)(frames / step) + 2];
            int n = 0;
            var arr = buffer.Array;
            int off = buffer.Offset;
            while (phase < frames && n < outList.Length)
            {
                int i = (int)phase;
                float s = 0f;
                // einfacher Mittelwert über das Fenster (wirkt als Tiefpass)
                int w = Math.Max(1, (int)step);
                int cnt = 0;
                for (int k = 0; k < w && i + k < frames; k++, cnt++) s += arr[off + (i + k) * ch];
                s = cnt > 0 ? s / cnt : 0f;
                if (s > 1f) s = 1f; else if (s < -1f) s = -1f;
                outList[n++] = (short)(s * 32767f);
                phase += step;
            }
            phase -= frames;
            if (phase < 0) phase = 0;
            if (n == 0) return;
            if (Injecting) return; // 0.63.1: AutoTest speist gerade ein
            Blackbox.Write(outList, n); // Blackbox nimmt immer mit (eigene Einstellung), auch wenn Jarvis gerade nicht zuhört
            if (Deaf || (!AlwaysListen && !KeyHeld)) { Interlocked.Increment(ref DiagDropped); if (audio.Count == 0) wake.Set(); return; }
            if (n != outList.Length) Array.Resize(ref outList, n);
            // 0.24: für das Diktat – wann zuletzt jemand ins Mikrofon gesprochen hat
            int pk = 0;
            for (int q = 0; q < n; q++) { int a = outList[q] < 0 ? -outList[q] : outList[q]; if (a > pk) pk = a; }
            if (pk > VoiceLevel) LastVoiceTick = Environment.TickCount;
            Level = Math.Max(Level * 0.6f, pk / 32767f); // 0.25: für die Jarvis-Anzeige
            audio.Enqueue(outList);
            wake.Set();
          }
        }

        public void Reset() { phase = 0; }

        // --- Worker ---
        private void Loop()
        {
            while (running)
            {
                wake.WaitOne(200);
                if (!running) break;
                try
                {
                    var g = pendingGrammar;
                    if (g != null)
                    {
                        pendingGrammar = null;
                        // 0.18.3: Vosk wirft einen nativen Fehler (Absturz!), wenn die Grammatik mitten in einer Erkennung geändert wird
                        // (z. B. neuer Mitspieler tritt bei → neue Namen). Vorher immer zurücksetzen.
                        while (audio.TryDequeue(out _)) { }
                        Vosk.vosk_recognizer_reset(rec);
                        keySession = false;
                        utterStart = Now;
                        Vosk.SetGrammar(rec, g);
                    }
                    if (Interlocked.Exchange(ref resetRequested, 0) == 1)
                    {
                        while (audio.TryDequeue(out _)) { }
                        Vosk.vosk_recognizer_reset(rec);
                        keySession = false;
                        utterStart = Now;
                    }

                    bool key = KeyHeld;
                    while (audio.TryDequeue(out var chunk))
                    {
                        if (key) { if (!keySession) keySamples = 0; keySession = true; keySamples += chunk.Length; }
                        Interlocked.Add(ref DiagFed, chunk.Length);
                        AddRing(chunk);
                        if (Vosk.vosk_recognizer_accept_waveform_s(rec, chunk, chunk.Length) != 0)
                            Push(Vosk.Result(rec), keySession, false);
                    }
                    // Taste losgelassen: Rest der Aufnahme auswerten und Sitzung beenden
                    if (keySession && !key && !lastKey)
                    {
                        var fin = Vosk.FinalResult(rec);
                        DiagLastKey = $"{keySamples / (float)Rate:0.0} s Audio an die Erkennung, Ergebnis: {fin?.Replace("\n", " ")}";
                        Push(fin, true, true);
                        keySession = false;
                    }
                    lastKey = key;
                }
                catch (Exception e)
                {
                    LethalFlowPlugin.Log.LogError("[Jarvis] Fehler in der Erkennung: " + e.Message);
                    Thread.Sleep(1000);
                }
            }
            try { if (rec != IntPtr.Zero) Vosk.vosk_recognizer_free(rec); } catch { }
            rec = IntPtr.Zero;
        }

        private void Push(string json, bool fromKey, bool endOfKey)
        {
            long st = utterStart, en = Now;
            utterStart = en;
            if (string.IsNullOrEmpty(json)) return;
            var o = JObject.Parse(json);
            var text = (string)o["text"] ?? "";
            var h = new Heard { Text = text.Trim(), Words = new List<string>(), Conf = new List<float>(), FromKey = fromKey, EndOfKey = endOfKey, Start = st, End = en };
            if (o["result"] is JArray arr)
                foreach (var t in arr)
                {
                    var w = (string)t["word"];
                    if (string.IsNullOrEmpty(w) || w == "[unk]") continue;
                    h.Words.Add(w);
                    h.Conf.Add(t["conf"] != null ? (float)t["conf"] : 1f);
                }
            Interlocked.Increment(ref DiagResults);
            if (h.Words.Count == 0 && !endOfKey) return;
            Results.Enqueue(h);
        }
    }

    /// <summary>Hängt direkt am Mikrofon (vor Rauschfilter/AGC) und gibt an den Listener weiter.</summary>
    internal sealed class RawTap : IMicrophoneSubscriber
    {
        private readonly Listener l;
        public RawTap(Listener l) { this.l = l; }
        public void ReceiveMicrophoneData(ArraySegment<float> buffer, WaveFormat format) => l.ReceiveRaw(buffer, format);
        public void Reset() { }
    }
}

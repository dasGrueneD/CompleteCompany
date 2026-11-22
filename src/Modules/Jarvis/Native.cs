// Jarvis: Anbindung an die mitgelieferten Programme (eigener Code, 0.14).
// - Vosk (Spracherkennung, libvosk.dll) per P/Invoke, ohne die Vosk-C#-DLL.
// - Pfade mit Umlauten (z. B. Windows-Benutzername) werden in kurze 8.3-Pfade umgewandelt,
//   weil Vosk und Piper Pfade nur als ANSI-Text lesen.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Vosk
    {
        private const string Lib = "libvosk";

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibraryW(string path);

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern uint GetShortPathNameW(string longPath, StringBuilder shortPath, uint size);

        [DllImport(Lib)] public static extern void vosk_set_log_level(int level);
        [DllImport(Lib)] private static extern IntPtr vosk_model_new(byte[] path);
        [DllImport(Lib)] public static extern void vosk_model_free(IntPtr model);
        [DllImport(Lib)] private static extern int vosk_model_find_word(IntPtr model, byte[] word);
        [DllImport(Lib)] private static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float sampleRate, byte[] grammar);
        [DllImport(Lib)] private static extern void vosk_recognizer_set_grm(IntPtr rec, byte[] grammar);
        [DllImport(Lib)] public static extern void vosk_recognizer_set_words(IntPtr rec, int words);
        [DllImport(Lib)] public static extern int vosk_recognizer_accept_waveform_s(IntPtr rec, short[] data, int length);
        [DllImport(Lib)] private static extern IntPtr vosk_recognizer_result(IntPtr rec);
        [DllImport(Lib)] private static extern IntPtr vosk_recognizer_final_result(IntPtr rec);
        [DllImport(Lib)] public static extern void vosk_recognizer_reset(IntPtr rec);
        [DllImport(Lib)] public static extern void vosk_recognizer_free(IntPtr rec);

        /// <summary>Lädt die Vosk-DLLs aus dem Jarvis-Ordner (in der richtigen Reihenfolge, damit Windows die Abhängigkeiten findet).</summary>
        public static bool Preload(string dir, out string error)
        {
            foreach (var name in new[] { "libwinpthread-1.dll", "libgcc_s_seh-1.dll", "libstdc++-6.dll", "libvosk.dll" })
            {
                var p = Path.Combine(dir, name);
                if (!File.Exists(p)) { error = "Datei fehlt: " + p; return false; }
                if (LoadLibraryW(p) == IntPtr.Zero) { error = $"{name} lässt sich nicht laden (Windows-Fehler {Marshal.GetLastWin32Error()})"; return false; }
            }
            error = null;
            return true;
        }

        public static IntPtr ModelNew(string path) => vosk_model_new(Z(SafePath(path)));
        public static bool HasWord(IntPtr model, string word) => vosk_model_find_word(model, Z(word)) >= 0;
        public static IntPtr RecognizerNew(IntPtr model, float rate, string grammarJson) => vosk_recognizer_new_grm(model, rate, Z(grammarJson));
        public static void SetGrammar(IntPtr rec, string grammarJson) => vosk_recognizer_set_grm(rec, Z(grammarJson));
        public static string Result(IntPtr rec) => FromUtf8(vosk_recognizer_result(rec));
        public static string FinalResult(IntPtr rec) => FromUtf8(vosk_recognizer_final_result(rec));

        private static byte[] Z(string s)
        {
            var b = Encoding.UTF8.GetBytes(s ?? "");
            Array.Resize(ref b, b.Length + 1);
            return b;
        }

        private static string FromUtf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(p, len) != 0) len++;
            var buf = new byte[len];
            Marshal.Copy(p, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        /// <summary>Pfad nur aus ASCII-Zeichen (bei Umlauten der kurze Windows-Pfad).</summary>
        public static string SafePath(string path)
        {
            foreach (var c in path)
                if (c > 127)
                {
                    try
                    {
                        var sb = new StringBuilder(1024);
                        if (GetShortPathNameW(path, sb, (uint)sb.Capacity) > 0) return sb.ToString();
                    }
                    catch { }
                    break;
                }
            return path;
        }
    }
}

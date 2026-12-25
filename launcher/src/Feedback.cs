// „Feedback/Report“: stellt zusammen, was an den Discord-Kanal geht.
// Gelesen werden nur zwei fest eingetragene Dateien (Spiel-Log, Launcher-Log) und die Versionsnummern.
// Einstellungen, Spielstände und die Schlüsseldateien von Jarvis (API-KEY.*, LethalFlow-KI-Schluessel.*) werden nie geöffnet.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LethalFlowLauncher
{
    public static class Feedback
    {
        public const int MaxText = 1700, MaxName = 32;   // Discord erlaubt 2000 Zeichen je Nachricht
        private const int Head = 512 * 1024, Tail = 6 * 1024 * 1024;   // längere Logs: Anfang (Mods laden) und Ende (Fehler) behalten

        public static string PreviewDir => Path.Combine(Paths.Root, "report-vorschau");

        /// <summary>Bereinigter Inhalt der ZIP, Dateiname → Text.</summary>
        public static Dictionary<string, string> Collect(LauncherSettings settings)
        {
            var d = new Dictionary<string, string>();
            string game = Path.Combine(Paths.BepInExLogDir, "LogOutput.log");
            d["versionen.txt"] = Clean(Info(settings, game));
            Add(d, "LogOutput.log", game);
            Add(d, "launcher.log", Paths.LauncherLog);
            return d;
        }

        private static void Add(Dictionary<string, string> d, string name, string path)
        {
            try { if (File.Exists(path)) d[name] = Clean(ReadLog(path)); }
            catch (Exception ex) { Log.Warn($"Feedback: {name} nicht lesbar: {ex.Message}"); }
        }

        private static string Info(LauncherSettings s, string gameLog)
        {
            var inst = Updater.LoadInstalled();
            var sb = new StringBuilder();
            sb.AppendLine("Launcher: " + Program.Version);
            sb.AppendLine("LethalFlow: " + (inst.version ?? "nicht installiert") + (string.IsNullOrWhiteSpace(s.pinnedTag) ? "" : " (festgehalten: " + s.pinnedTag + ")"));
            sb.AppendLine("Windows: " + Environment.OSVersion.Version);
            sb.AppendLine("Sprache: " + (L.En ? "en" : "de"));
            sb.AppendLine("Log-Datei eingeschaltet: " + (s.logFile ? "ja" : "nein"));
            sb.AppendLine("Spiel-Log zuletzt geschrieben: " + (File.Exists(gameLog) ? File.GetLastWriteTime(gameLog).ToString("yyyy-MM-dd HH:mm:ss") : "fehlt"));
            sb.AppendLine("Gesendet: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            foreach (var p in inst.packages.OrderBy(p => p.Key)) sb.AppendLine("Paket " + p.Key + ": " + p.Value.version);
            return sb.ToString();
        }

        private static string ReadLog(string path)
        {
            // Das Spiel darf das Log dabei weiter beschreiben
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                if (len <= Head + Tail) return Encoding.UTF8.GetString(Read(fs, (int)len));
                string start = Encoding.UTF8.GetString(Read(fs, Head));
                fs.Seek(len - Tail, SeekOrigin.Begin);
                return start + $"\r\n\r\n[... {(len - Head - Tail) / 1024} KB ausgelassen ...]\r\n\r\n" + Encoding.UTF8.GetString(Read(fs, Tail));
            }
        }

        private static byte[] Read(Stream s, int count)
        {
            var buf = new byte[count];
            int n = 0, k;
            while (n < count && (k = s.Read(buf, n, count - n)) > 0) n += k;
            if (n < count) Array.Resize(ref buf, n);
            return buf;
        }

        // ---------- Persönliches entfernen ----------

        private const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private static readonly Regex UserPath = new Regex(@"(?<=[A-Z]:[\\/]+Users[\\/]+)[^\\/\r\n""'<>|:*?]+", Opt);
        private static readonly Regex Secrets = new Regex(
            @"https?://[a-z.]*discord(?:app)?\.com/api/\S*webhooks/\S+|(?<![a-z0-9])(?:sk-[a-z0-9_-]{16,}|AIza[a-z0-9_-]{20,}|AQ\.[a-z0-9_-]{16,}|gh[pousr]_[a-z0-9]{20,}|github_pat_[a-z0-9_]{20,})", Opt);
        private static readonly Regex Mail = new Regex(@"[a-z0-9._%+-]+@[a-z0-9-]+(?:\.[a-z0-9-]+)*\.[a-z]{2,}", Opt);

        public static string Clean(string t) => Clean(t, new[] { Environment.UserName, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), Environment.MachineName });

        /// <summary>Entfernt Windows-Benutzernamen, PC-Namen, E-Mail-Adressen und alles, was wie ein Schlüssel aussieht.</summary>
        public static string Clean(string t, IEnumerable<string> names)
        {
            t = Secrets.Replace(t, "[Schlüssel entfernt]");
            t = Mail.Replace(t, "[E-Mail entfernt]");
            t = UserPath.Replace(t, "[Benutzer]");
            foreach (var n in names.Where(n => n != null && n.Trim().Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
                t = Regex.Replace(t, @"(?<![\p{L}\p{N}])" + Regex.Escape(n.Trim()) + @"(?![\p{L}\p{N}])", "[Benutzer]", Opt);
            return t;
        }

        // ---------- Verpacken ----------

        public static byte[] Zip(Dictionary<string, string> files)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var kv in files)
                        using (var s = z.CreateEntry(kv.Key, CompressionLevel.Optimal).Open())
                        {
                            var b = Encoding.UTF8.GetBytes(kv.Value);
                            s.Write(b, 0, b.Length);
                        }
                return ms.ToArray();
            }
        }

        /// <summary>Text der Discord-Nachricht.</summary>
        public static string Message(bool bug, string name, string text, LauncherSettings s)
        {
            name = (name ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            string head = (bug ? "**Fehler**" : "**Vorschlag**") + (name.Length > 0 ? " von " + name : "") +
                          $"\nLethalFlow {Updater.LoadInstalled().version ?? "–"} · Launcher {Program.Version}\n\n";
            return head + text.Replace("\r\n", "\n").Trim();
        }

        /// <summary>Schreibt genau das, was gesendet würde, in einen Ordner zum Ansehen.</summary>
        public static string WritePreview(Dictionary<string, string> files, string message)
        {
            DeletePreview();
            Directory.CreateDirectory(PreviewDir);
            File.WriteAllText(Path.Combine(PreviewDir, "nachricht.txt"), message.Replace("\n", "\r\n"), new UTF8Encoding(true));
            if (files != null)
                foreach (var kv in files) File.WriteAllText(Path.Combine(PreviewDir, kv.Key), kv.Value, new UTF8Encoding(true));
            return PreviewDir;
        }

        public static void DeletePreview()
        {
            try { if (Directory.Exists(PreviewDir)) Directory.Delete(PreviewDir, true); } catch (Exception ex) { Log.Warn("Feedback-Vorschau nicht gelöscht: " + ex.Message); }
        }
    }
}

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.Serialization.Json;

namespace LethalFlowLauncher
{
    public static class Paths
    {
        /// <summary>%AppData%\LethalFlow – BepInEx und alle Mods liegen hier, nicht im Spielordner.</summary>
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LethalFlow");
        public static string Temp => Path.Combine(Root, "temp");
        public static string Installed => Path.Combine(Root, "installed.json");
        public static string Settings => Path.Combine(Root, "launcher-settings.json");
        public static string LauncherLog => Path.Combine(Root, "launcher.log");
        public static string BepInExCfg => Path.Combine(Root, "BepInEx", "config", "BepInEx.cfg");
        public static string BepInExLogDir => Path.Combine(Root, "BepInEx");
        public static string Preloader => Path.Combine(Root, "BepInEx", "core", "BepInEx.Preloader.dll");

        /// <summary>Nur relative Pfade ohne "..", ohne Laufwerk, ohne führenden Schrägstrich.</summary>
        public static bool IsSafeRelative(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return false;
            if (p.StartsWith("/") || p.StartsWith("\\") || p.Contains(":")) return false;
            foreach (var part in p.Split('/', '\\'))
                if (part == ".." || part == "." || part.Length == 0) return false;
            return p.IndexOfAny(Path.GetInvalidPathChars()) < 0;
        }

        public static string Combine(string root, string rel) =>
            Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
    }

    public static class Hash
    {
        public static bool IsSha256(string s)
        {
            if (s == null || s.Length != 64) return false;
            foreach (char c in s) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        public static string OfFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16))
                return ToHex(sha.ComputeHash(fs));
        }

        public static bool Equal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string ToHex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (var x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
    }

    /// <summary>Launcher-eigenes Log (%AppData%\LethalFlow\launcher.log), damit Freunde es schicken können.</summary>
    public static class Log
    {
        private static readonly object Gate = new object();
        public static event Action<string> Line;
        public static string FilePath = Paths.LauncherLog;

        public static void Info(string msg) => Write("INFO ", msg);
        public static void Warn(string msg) => Write("WARN ", msg);
        public static void Error(string msg, Exception ex = null) => Write("FEHLER", ex == null ? msg : msg + " | " + ex);

        private static void Write(string level, string msg)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {msg}";
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(Paths.Root);
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 2 * 1024 * 1024)
                    {
                        File.Copy(FilePath, FilePath + ".old", true);
                        File.Delete(FilePath);
                    }
                    File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { /* Log darf den Launcher nie stoppen */ }
            }
            Line?.Invoke(line);
        }
    }

    /// <summary>Einstellungen des Launchers (nur auf diesem PC).</summary>
    public sealed class LauncherSettings
    {
        public string gamePath { get; set; }           // nur gesetzt, wenn der Spieler den Ordner selbst gewählt hat
        public bool jarvis { get; set; } = true;       // optionales Paket Jarvis (Sprachdateien) mitladen
        public bool logFile { get; set; } = true;      // BepInEx LogOutput.log
        public bool logConsole { get; set; } = false;  // BepInEx-Konsolenfenster
        public string manifestUrl { get; set; }        // nur für Tests: andere version.json (z. B. Test-Release)
        public string lang { get; set; }               // null = Windows-Sprache, "de" oder "en"
        public string pinnedTag { get; set; }          // null = immer neueste Version, sonst festgehaltene ältere Version (Release-Tag)
        public string reportKey { get; set; }          // zuletzt bekannter Feedback-Kanal aus version.json (Webhook.cs)
        public string reportName { get; set; }         // Name, den der Spieler bei Feedback/Report eingetragen hat

        public static LauncherSettings Load()
        {
            try
            {
                if (File.Exists(Paths.Settings))
                    return Json.Read<LauncherSettings>(File.ReadAllText(Paths.Settings)) ?? new LauncherSettings();
            }
            catch (Exception ex) { Log.Warn("Einstellungen nicht lesbar, nehme Standard: " + ex.Message); }
            return new LauncherSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Paths.Root);
            Files.WriteAtomic(Paths.Settings, Json.Write(this));
        }
    }

    /// <summary>JSON über DataContractJsonSerializer (in .NET Framework 4.8 eingebaut). Achtung: setzt keine Feld-Startwerte.</summary>
    public static class Json
    {
        private static readonly DataContractJsonSerializerSettings Cfg = new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };

        public static T Read<T>(string json) where T : class
        {
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return new DataContractJsonSerializer(typeof(T), Cfg).ReadObject(ms) as T;
        }

        public static string Write<T>(T obj)
        {
            using (var ms = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T), Cfg).WriteObject(ms, obj);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }

    public static class Files
    {
        public static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        public static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception ex) { Log.Warn($"Konnte {path} nicht löschen: {ex.Message}"); }
        }

        /// <summary>Leere Ordner unterhalb von root nach oben hin aufräumen.</summary>
        public static void PruneEmptyDirs(string startDir, string root)
        {
            try
            {
                var dir = new DirectoryInfo(startDir);
                string full = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
                while (dir != null && dir.FullName.TrimEnd(Path.DirectorySeparatorChar).Length > full.Length
                       && dir.FullName.StartsWith(full, StringComparison.OrdinalIgnoreCase)
                       && dir.Exists && dir.GetFileSystemInfos().Length == 0)
                {
                    dir.Delete();
                    dir = dir.Parent;
                }
            }
            catch { }
        }
    }
}

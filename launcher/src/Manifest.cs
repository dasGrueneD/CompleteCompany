// version.json: die Liste, die Darius' Upload-Werkzeug mit jedem Release erzeugt.
// Der Launcher lädt sie bei jedem Start von der festen Adresse "neuestes Release".
//
// Aufbau (schema 1):
// {
//   "schema": 1,
//   "version": "1.2.1",                     // LethalFlow-Version, wird oben im Launcher angezeigt
//   "notes": "Was ist neu ...",
//   "minLauncher": "0.1.0",                 // ältere Launcher müssen sich erst selbst aktualisieren
//   "images": [ { "url": "...", "sha256": "...", "size": 123 } ],   // bis zu 5 Bilder für den Launcher (16:9)
//   "imageText": "Text oben links auf den Bildern",                  // optional, ab Launcher 0.7.0
//   "configValues": [ { "file": "FlipMods.TooManyEmotes.cfg", "section": "Emote Settings", "key": "PersistentUnlocks", "value": "true" } ],   // ab 0.8.0
//   "reportKey": "...",                                            // Discord-Kanal für „Feedback/Report“, siehe Webhook.cs, ab 0.10.0
//   "launcher": { "version": "0.1.0", "url": "...", "sha256": "...", "size": 123 },
//   "packages": [
//     { "id": "bepinex", "name": "BepInEx", "version": "5.4.2305",
//       "url": "https://github.com/.../BepInEx-5.4.2305.zip", "sha256": "...", "size": 123,
//       "target": "mods",                    // "mods" = %AppData%\LethalFlow, "game" = Spielordner
//       "mode": "replace",                   // "replace" = immer wie im Release, "seed" = nur anlegen, wenn die Datei fehlt
//       "optional": false,                   // true = Haken im Launcher (z. B. Jarvis)
//       "files": { "BepInEx/core/BepInEx.dll": "<sha256>", ... } }
//   ]
// }

using System;
using System.Collections.Generic;
using System.Linq;

namespace LethalFlowLauncher
{
    public sealed class ReleaseManifest
    {
        public int schema { get; set; }
        public string version { get; set; }
        public string notes { get; set; }
        public string minLauncher { get; set; }
        public LauncherInfo launcher { get; set; }
        public List<PackageInfo> packages { get; set; } = new List<PackageInfo>();
        public List<ImageInfo> images { get; set; }      // Bilder für den Launcher (16:9), optional, ab Launcher 0.4.0
        public string imageText { get; set; }            // Text oben links auf den Bildern, optional, ab Launcher 0.7.0
        public List<ConfigValue> configValues { get; set; }   // feste Config-Werte für alle (z. B. TooManyEmotes), ab Launcher 0.8.0
        public string reportKey { get; set; }            // Discord-Kanal für „Feedback/Report“ (Webhook.Pack), ab Launcher 0.10.0

        public static ReleaseManifest Parse(string json)
        {
            var m = Json.Read<ReleaseManifest>(json) ?? throw new RepoException("version.json ist leer.");
            m.Validate();
            return m;
        }

        public string ToJson() => Json.Write(this);

        /// <summary>Wirft RepoException mit Klartext, wenn die Liste unbrauchbar ist.</summary>
        public void Validate()
        {
            if (schema != 1) throw new RepoException($"version.json hat ein unbekanntes Format (schema {schema}). Bitte den Launcher aktualisieren.");
            if (string.IsNullOrWhiteSpace(version)) throw new RepoException("version.json enthält keine Versionsnummer.");
            if (packages == null || packages.Count == 0) throw new RepoException("version.json enthält keine Pakete.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in packages)
            {
                p.target = p.target ?? "mods";
                p.mode = p.mode ?? "replace";
                if (string.IsNullOrWhiteSpace(p.id) || !ids.Add(p.id)) throw new RepoException($"version.json: Paket-ID fehlt oder doppelt ({p.id}).");
                if (string.IsNullOrWhiteSpace(p.url) || !Uri.TryCreate(p.url, UriKind.Absolute, out var u) || u.Scheme != "https")
                    throw new RepoException($"version.json: Paket {p.name} hat keine gültige https-Adresse.");
                if (!Hash.IsSha256(p.sha256)) throw new RepoException($"version.json: Paket {p.name} hat keine gültige Prüfsumme.");
                if (p.target != "mods" && p.target != "game") throw new RepoException($"version.json: Paket {p.name} hat ein unbekanntes Ziel ({p.target}).");
                if (p.mode != "replace" && p.mode != "seed") throw new RepoException($"version.json: Paket {p.name} hat einen unbekannten Modus ({p.mode}).");
                if (p.files == null || p.files.Count == 0) throw new RepoException($"version.json: Paket {p.name} hat keine Dateiliste.");
                foreach (var kv in p.files)
                {
                    if (!Paths.IsSafeRelative(kv.Key)) throw new RepoException($"version.json: unsicherer Dateipfad in {p.name}: {kv.Key}");
                    if (!Hash.IsSha256(kv.Value)) throw new RepoException($"version.json: Datei {kv.Key} hat keine gültige Prüfsumme.");
                }
            }
            if (configValues != null)
                foreach (var c in configValues)
                    if (c == null || string.IsNullOrWhiteSpace(c.file) || c.file != System.IO.Path.GetFileName(c.file) || !c.file.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)
                        || string.IsNullOrWhiteSpace(c.section) || string.IsNullOrWhiteSpace(c.key) || c.value == null
                        || (c.section + c.key + c.value).IndexOfAny(new[] { '\r', '\n' }) >= 0)
                        throw new RepoException("version.json: ungültiger Config-Wert (" + c?.file + " / " + c?.key + ").");
            if (images != null)
                foreach (var im in images)
                    if (im == null || !Hash.IsSha256(im.sha256) || !Uri.TryCreate(im.url, UriKind.Absolute, out var iu) || iu.Scheme != "https")
                        throw new RepoException("version.json: Angaben zu einem Launcher-Bild sind unvollständig.");
            if (launcher != null && (!Hash.IsSha256(launcher.sha256) || string.IsNullOrWhiteSpace(launcher.url)))
                throw new RepoException("version.json: Angaben zum Launcher sind unvollständig.");
        }
    }

    public sealed class LauncherInfo
    {
        public string version { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
    }

    /// <summary>Ein Wert, den der Launcher bei allen in eine BepInEx-Config schreibt (nur dieser Schlüssel, Rest bleibt).</summary>
    public sealed class ConfigValue
    {
        public string file { get; set; }      // Dateiname in BepInEx\config, z. B. FlipMods.TooManyEmotes.cfg
        public string section { get; set; }
        public string key { get; set; }
        public string value { get; set; }
    }

    public sealed class ImageInfo
    {
        public string url { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
    }

    public sealed class PackageInfo
    {
        public string id { get; set; }
        public string name { get; set; }
        public string version { get; set; }
        public string url { get; set; }
        public string sha256 { get; set; }
        public long size { get; set; }
        public string target { get; set; } = "mods";
        public string mode { get; set; } = "replace";
        public bool optional { get; set; }
        public Dictionary<string, string> files { get; set; } = new Dictionary<string, string>();
    }

    /// <summary>Was auf diesem PC installiert ist (%AppData%\LethalFlow\installed.json).</summary>
    public sealed class InstalledState
    {
        public string version { get; set; }
        public string gamePath { get; set; }
        public Dictionary<string, InstalledPackage> packages { get; set; } = new Dictionary<string, InstalledPackage>(StringComparer.OrdinalIgnoreCase);

        public string ToJson() => Json.Write(this);

        public static InstalledState Parse(string json)
        {
            var s = Json.Read<InstalledState>(json) ?? new InstalledState();
            var d = new Dictionary<string, InstalledPackage>(StringComparer.OrdinalIgnoreCase);
            if (s.packages != null) foreach (var kv in s.packages) { kv.Value.files = kv.Value.files ?? new List<string>(); d[kv.Key] = kv.Value; }
            s.packages = d;
            return s;
        }
    }

    public sealed class InstalledPackage
    {
        public string version { get; set; }
        public string sha256 { get; set; }
        public string target { get; set; }
        public string mode { get; set; }
        public List<string> files { get; set; } = new List<string>();
    }

    /// <summary>Fehler bei unserem Repo / Release (nicht: fehlendes Internet).</summary>
    public sealed class RepoException : Exception
    {
        public RepoException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>Keine Internetverbindung.</summary>
    public sealed class OfflineException : Exception
    {
        public OfflineException(Exception inner) : base(L.S("Keine Verbindung zum Internet.", "No internet connection."), inner) { }
    }

    public static class VersionUtil
    {
        /// <summary>Vergleicht "1.2.10" mit "1.2.9" numerisch. Unbekannte Teile zählen als 0.</summary>
        public static int Compare(string a, string b)
        {
            int[] pa = Parts(a), pb = Parts(b);
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int x = i < pa.Length ? pa[i] : 0, y = i < pb.Length ? pb[i] : 0;
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        private static int[] Parts(string v) =>
            (v ?? "0").Split('.', '-', '+').Select(s => int.TryParse(s, out var n) ? n : 0).ToArray();
    }
}

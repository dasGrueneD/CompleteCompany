// Baut aus der LethalFlow-ZIP und den Bibliotheks-ZIPs (Thunderstore-Pakete im Ordner "bibliotheken")
// die Release-Pakete und die neue version.json. Pakete, deren Dateien sich gegenüber dem letzten Release
// nicht geändert haben, werden nicht neu hochgeladen: version.json zeigt dann weiter auf die alte Datei.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LethalFlowLauncher
{
    public sealed class BuildResult
    {
        public ReleaseManifest Manifest;
        public List<string> Uploads = new List<string>();     // Dateien in outDir, die hochgeladen werden müssen
        public List<string> Warnings = new List<string>();
        public List<string> Summary = new List<string>();
    }

    public sealed class LibraryZip
    {
        public string Path, Author, Name, Version;
        public string Id => Name.ToLowerInvariant();
        public bool IsBepInEx => Name.Equals("BepInExPack", StringComparison.OrdinalIgnoreCase);
        public string Folder => Author + "-" + Name;
    }

    public static class PackageBuilder
    {
        // Der Ordner im Mod-Ordner, in dem LethalFlow liegt (Name ist fest, siehe ModLists.IsOwnFolder).
        public const string LethalFlowDir = "BepInEx/plugins/LethalFlow/";

        private static readonly Regex ThunderstoreName = new Regex(@"^(?<a>[^-]+)-(?<n>.+)-(?<v>\d+\.\d+\.\d+)\.zip$", RegexOptions.IgnoreCase);

        /// <summary>Thunderstore-Dateiname "Autor-Name-1.2.3.zip".</summary>
        public static LibraryZip ReadLibrary(string zip)
        {
            string fn = System.IO.Path.GetFileName(zip.TrimEnd('\\', '/'));
            if (Directory.Exists(zip)) fn += ".zip";   // entpackter Ordner "Autor-Name-1.2.3" (z. B. aus dem Mod-Manager-Cache kopiert)
            var m = ThunderstoreName.Match(fn);
            if (!m.Success) throw new InvalidDataException($"{fn}: Name muss wie bei Thunderstore „Autor-Name-1.2.3.zip“ (oder Ordner „Autor-Name-1.2.3“) lauten.");
            return new LibraryZip { Path = zip, Author = m.Groups["a"].Value, Name = m.Groups["n"].Value, Version = m.Groups["v"].Value };
        }

        public static BuildResult Build(string lethalFlowZip, string libsDir, ReleaseManifest previous, string outDir,
                                        string releaseBaseUrl, string notes, string launcherExe, string launcherUrl, string imagesDir = null, string imageText = null, List<ConfigValue> configValues = null, string reportKey = null)
        {
            var r = new BuildResult();
            Directory.CreateDirectory(outDir);
            var built = new List<(PackageInfo info, Dictionary<string, byte[]> content)>();

            // 1. LethalFlow (+ Jarvis als eigenes, abwählbares Paket)
            string lfVersion;
            using (var z = ZipFile.OpenRead(lethalFlowZip))
            {
                var dll = z.Entries.Where(e => e.Name.Equals("LethalFlow.dll", StringComparison.OrdinalIgnoreCase))
                                   .OrderBy(e => e.FullName.Length).FirstOrDefault()
                          ?? throw new InvalidDataException("In der ZIP liegt keine LethalFlow.dll.");
                string prefix = dll.FullName.Substring(0, dll.FullName.Length - dll.Name.Length);   // z. B. "LethalFlow/"
                lfVersion = ReadManifestVersion(z) ?? throw new InvalidDataException("manifest.json mit version_number fehlt in der LethalFlow-ZIP.");

                var core = new Dictionary<string, byte[]>();
                var jarvis = new Dictionary<string, byte[]>();
                foreach (var e in z.Entries)
                {
                    if (e.Name.Length == 0 || !e.FullName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string rel = e.FullName.Substring(prefix.Length).Replace('\\', '/');
                    bool isJarvis = rel.StartsWith("jarvis/", StringComparison.OrdinalIgnoreCase);
                    (isJarvis ? jarvis : core)[LethalFlowDir + rel] = Read(e);
                }
                // manifest.json mit in den Ordner, damit "Empfohlene Mods" die Version zeigt
                var man = z.GetEntry("manifest.json");
                if (man != null && prefix.Length > 0) core[LethalFlowDir + "manifest.json"] = Read(man);

                built.Add((Pkg("lethalflow", "LethalFlow", lfVersion, "mods", "replace", false), core));
                if (jarvis.Count > 0) built.Add((Pkg("jarvis", "Jarvis-Sprachdateien", lfVersion, "mods", "replace", true), jarvis));
                else r.Warnings.Add("Die LethalFlow-ZIP enthält keinen jarvis-Ordner. Jarvis-Paket bleibt wie im letzten Release.");
            }

            // 2. Bibliotheken
            var libs = ListLibraries(libsDir);
            var dup = libs.GroupBy(l => l.Id).FirstOrDefault(g => g.Count() > 1);
            if (dup != null) throw new InvalidDataException($"Im Bibliotheks-Ordner liegen mehrere Versionen von {dup.Key}. Bitte nur eine behalten.");
            if (!libs.Any(l => l.IsBepInEx)) throw new InvalidDataException("Im Bibliotheks-Ordner fehlt BepInEx-BepInExPack-x.y.z.zip.");
            foreach (var lib in libs)
            {
                var entries = Entries(lib.Path);
                if (lib.IsBepInEx)
                {
                    var (mods, game) = MapBepInEx(entries);
                    built.Add((Pkg("bepinex", "BepInEx", lib.Version, "mods", "replace", false), mods));
                    built.Add((Pkg("gamefiles", "BepInEx-Startdateien", lib.Version, "game", "replace", false), game));
                }
                else built.Add((Pkg(lib.Id, lib.Name, lib.Version, "mods", "replace", false), MapMod(entries, lib.Folder)));
                AddLicense(built[built.Count - (lib.IsBepInEx ? 2 : 1)].content, lib, entries, r);
            }

            // Jarvis fehlt in der ZIP? Dann altes Paket übernehmen.
            var manifest = new ReleaseManifest { schema = 1, version = lfVersion, notes = notes ?? "", minLauncher = previous?.minLauncher ?? "0.1.0" };
            if (!built.Any(b => b.info.id == "jarvis") && previous?.packages?.FirstOrDefault(p => p.id == "jarvis") is PackageInfo oldJ)
                manifest.packages.Add(oldJ);

            // 3. Hashen, mit letztem Release vergleichen, nur Geändertes packen
            foreach (var (info, content) in built)
            {
                info.files = content.ToDictionary(kv => kv.Key, kv => Sha(kv.Value));
                var old = previous?.packages?.FirstOrDefault(p => p.id == info.id);
                if (old != null && SameFiles(old, info))
                {
                    manifest.packages.Add(old);
                    r.Summary.Add($"{info.name} {old.version}: unverändert");
                    continue;
                }
                string asset = $"{info.id}-{info.version}.zip";
                string zipPath = System.IO.Path.Combine(outDir, asset);
                WriteZip(zipPath, content);
                info.sha256 = Hash.OfFile(zipPath);
                info.size = new FileInfo(zipPath).Length;
                info.url = releaseBaseUrl + asset;
                manifest.packages.Add(info);
                r.Uploads.Add(zipPath);
                r.Summary.Add($"{info.name} {info.version}: NEU ({info.size / 1048576.0:0.0} MB)");
            }

            // 4. Launcher selbst
            if (launcherExe != null && File.Exists(launcherExe))
            {
                string dst = System.IO.Path.Combine(outDir, "LethalFlowLauncher.exe");
                if (!string.Equals(System.IO.Path.GetFullPath(launcherExe), System.IO.Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
                    File.Copy(launcherExe, dst, true);
                manifest.launcher = new LauncherInfo
                {
                    version = System.Diagnostics.FileVersionInfo.GetVersionInfo(dst).ProductVersion?.Split('+')[0] ?? "0.0.0",
                    url = launcherUrl ?? releaseBaseUrl + "LethalFlowLauncher.exe",
                    sha256 = Hash.OfFile(dst),
                    size = new FileInfo(dst).Length
                };
                r.Uploads.Add(dst);
            }
            else if (previous?.launcher != null) manifest.launcher = previous.launcher;

            // 5. Bilder für den Launcher (Ordner "bilder", bis zu 5, werden auf 1280x720 zugeschnitten)
            manifest.images = BuildImages(imagesDir, previous, outDir, releaseBaseUrl, r);
            // 7. Feste Config-Werte für alle (Datei "einstellungen.txt" neben dem Upload-Werkzeug)
            manifest.configValues = configValues != null && configValues.Count > 0 ? configValues : null;
            r.Summary.Add($"Feste Config-Werte: {configValues?.Count ?? 0}");
            // 6. Text oben links auf den Bildern (leer = kein Text)
            manifest.imageText = string.IsNullOrWhiteSpace(imageText) ? null : imageText.Trim();
            r.Summary.Add(manifest.imageText == null ? "Bildtext: keiner" : "Bildtext: " + manifest.imageText.Replace("\r", "").Replace("\n", " / "));

            // 8. Discord-Kanal für „Feedback/Report“
            manifest.reportKey = reportKey;
            r.Summary.Add("Feedback-Kanal: " + (Webhook.Unpack(reportKey) != null ? "eingerichtet" : "keiner (Knopf „Feedback-Kanal ...“)"));

            manifest.Validate();
            string json = System.IO.Path.Combine(outDir, "version.json");
            File.WriteAllText(json, manifest.ToJson(), new UTF8Encoding(false));
            r.Uploads.Add(json);
            r.Manifest = manifest;
            return r;
        }

        public static readonly string[] ImageExts = { ".jpg", ".jpeg", ".png", ".bmp" };

        /// <summary>Bilder nach Dateiname sortiert, mittig auf 16:9 zugeschnitten, 1280x720 JPEG. Leerer Ordner = Bilder vom letzten Release behalten.</summary>
        private static List<ImageInfo> BuildImages(string dir, ReleaseManifest previous, string outDir, string releaseBaseUrl, BuildResult r)
        {
            var files = dir != null && Directory.Exists(dir)
                ? Directory.GetFiles(dir).Where(f => ImageExts.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string>();
            if (files.Count == 0)
            {
                if (previous?.images != null && previous.images.Count > 0) r.Summary.Add($"Launcher-Bilder: {previous.images.Count} vom letzten Release übernommen");
                return previous?.images;
            }
            if (files.Count > 5) { r.Warnings.Add($"Im Bilder-Ordner liegen {files.Count} Bilder, genommen werden nur die ersten 5 (nach Name)."); files = files.Take(5).ToList(); }
            var list = new List<ImageInfo>();
            int nNew = 0;
            foreach (var f in files)
            {
                byte[] jpg;
                using (var src = System.Drawing.Image.FromFile(f))
                {
                    double ratio = src.Width / (double)src.Height;
                    if (Math.Abs(ratio - 16 / 9.0) > 0.03) r.Warnings.Add($"{System.IO.Path.GetFileName(f)} ist nicht 16:9 ({src.Width}x{src.Height}), wird mittig zugeschnitten.");
                    jpg = ToJpeg1280(src);
                }
                string sha = Sha(jpg);
                var old = previous?.images?.FirstOrDefault(i => Hash.Equal(i.sha256, sha));
                if (old != null) { list.Add(old); continue; }
                string asset = "bild-" + sha.Substring(0, 12) + ".jpg";
                string path = System.IO.Path.Combine(outDir, asset);
                File.WriteAllBytes(path, jpg);
                list.Add(new ImageInfo { url = releaseBaseUrl + asset, sha256 = sha, size = jpg.Length });
                r.Uploads.Add(path);
                nNew++;
            }
            r.Summary.Add($"Launcher-Bilder: {list.Count} ({(nNew == 0 ? "unverändert" : nNew + " neu")})");
            return list;
        }

        private static byte[] ToJpeg1280(System.Drawing.Image src)
        {
            const int W = 1280, H = 720;
            using (var bmp = new System.Drawing.Bitmap(W, H))
            {
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    double sc = Math.Max(W / (double)src.Width, H / (double)src.Height);
                    int dw = (int)Math.Ceiling(src.Width * sc), dh = (int)Math.Ceiling(src.Height * sc);
                    g.DrawImage(src, (W - dw) / 2, (H - dh) / 2, dw, dh);
                }
                var codec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                using (var ep = new System.Drawing.Imaging.EncoderParameters(1))
                using (var ms = new MemoryStream())
                {
                    ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
                    bmp.Save(ms, codec, ep);
                    return ms.ToArray();
                }
            }
        }

        // ---------- Thunderstore-Layouts ----------

        /// <summary>BepInExPack: BepInExPack/BepInEx/** in den Mod-Ordner, winhttp.dll + .doorstop_version in den Spielordner, eigene doorstop_config.ini (aus).</summary>
        public static (Dictionary<string, byte[]> mods, Dictionary<string, byte[]> game) MapBepInEx(List<(string path, Func<byte[]> read)> entries)
        {
            var mods = new Dictionary<string, byte[]>();
            var game = new Dictionary<string, byte[]>();
            var win = entries.FirstOrDefault(e => FileName(e.path).Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase));
            if (win.path == null) throw new InvalidDataException("BepInExPack: winhttp.dll fehlt.");
            string root = win.path.Substring(0, win.path.Length - FileName(win.path).Length);   // "BepInExPack/"
            foreach (var e in entries)
            {
                if (!e.path.StartsWith(root, StringComparison.Ordinal)) continue;
                string rel = e.path.Substring(root.Length);
                if (rel.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase)) mods[rel] = e.read();
                else if (rel.Equals("winhttp.dll", StringComparison.OrdinalIgnoreCase) || rel.Equals(".doorstop_version", StringComparison.OrdinalIgnoreCase)) game[rel] = e.read();
            }
            foreach (var e in entries.Where(e => !e.path.Contains("/") && (e.path.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase) || e.path.Equals("manifest.json", StringComparison.OrdinalIgnoreCase))))
                mods["BepInEx/licenses/BepInEx/" + e.path] = e.read();
            game["doorstop_config.ini"] = Encoding.UTF8.GetBytes(DoorstopIni);
            if (!mods.ContainsKey("BepInEx/core/BepInEx.Preloader.dll")) throw new InvalidDataException("BepInExPack: BepInEx/core/BepInEx.Preloader.dll fehlt.");
            return (mods, game);
        }

        /// <summary>Wie r2modman: plugins/ patchers/ core/ config/ an ihre Stelle, alles andere nach BepInEx/plugins/Autor-Name/.</summary>
        public static Dictionary<string, byte[]> MapMod(List<(string path, Func<byte[]> read)> entries, string folder)
        {
            var d = new Dictionary<string, byte[]>();
            foreach (var e in entries)
            {
                string rel = e.path;
                if (rel.StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase)) rel = rel.Substring(8);
                string first = rel.Contains("/") ? rel.Substring(0, rel.IndexOf('/')).ToLowerInvariant() : "";
                string rest = first.Length > 0 ? rel.Substring(first.Length + 1) : rel;
                string dst;
                switch (first)
                {
                    case "plugins": dst = $"BepInEx/plugins/{folder}/{rest}"; break;
                    case "patchers": dst = $"BepInEx/patchers/{folder}/{rest}"; break;
                    case "core": dst = $"BepInEx/core/{folder}/{rest}"; break;
                    case "config": dst = $"BepInEx/config/{rest}"; break;
                    default: dst = $"BepInEx/plugins/{folder}/{rel}"; break;
                }
                d[dst] = e.read();
            }
            return d;
        }

        public const string DoorstopIni =
            "# LethalFlow Launcher: ausgeschaltet. Über Steam gestartet läuft das Spiel ohne Mods.\r\n" +
            "# Der Launcher schaltet BepInEx beim Start per Befehlszeile ein (--doorstop-enabled true).\r\n" +
            "[General]\r\nenabled = false\r\ntarget_assembly = BepInEx\\core\\BepInEx.Preloader.dll\r\n" +
            "redirect_output_log = false\r\nboot_config_override =\r\nignore_disable_switch = false\r\n\r\n" +
            "[UnityMono]\r\ndll_search_path_override =\r\ndebug_enabled = false\r\ndebug_address = 127.0.0.1:10000\r\ndebug_suspend = false\r\n";

        // ---------- Lizenzen ----------

        /// <summary>Quelle des Quellcodes je Bibliothek (Pflicht bei LGPL, Nennung bei MIT).</summary>
        public static readonly Dictionary<string, string> Sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "BepInExPack", "https://github.com/BepInEx/BepInEx" },
            { "LethalLib", "https://github.com/EvaisaDev/LethalLib" },
            { "MoreCompany", "https://github.com/notnotnotswipez/MoreCompany" },
            { "TooManyEmotes", "https://github.com/cmooref17/Lethal-Company-TooManyEmotes" },
            { "HookGenPatcher", "https://github.com/harbingerofme/Bepinex.Monomod.HookGenPatcher" },
            { "MonoDetour", "https://github.com/MonoDetour/MonoDetour" },
            { "MonoDetour_BepInEx_5", "https://github.com/MonoDetour/MonoDetour" },
            { "LethalCompany_InputUtils", "https://github.com/Rune580/LethalCompanyInputUtils" },
            { "FixPluginTypesSerialization", "https://github.com/xiaoxiao921/FixPluginTypesSerialization" },
        };

        /// <summary>
        /// Lizenztext + Quellenangabe ins Paket legen (neben die manifest.json der Bibliothek). Fehlt der Text im Original-Paket,
        /// nimmt das Werkzeug den eingebauten Text aus dem GitHub-Repo des Autors (Ordner lizenzen/ im Quellcode).
        /// </summary>
        private static void AddLicense(Dictionary<string, byte[]> content, LibraryZip lib, List<(string path, Func<byte[]> read)> entries, BuildResult r)
        {
            string dir = content.Keys.Where(k => FileName(k).Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
                                     .Select(k => k.Substring(0, k.Length - "manifest.json".Length)).OrderBy(k => k.Length).FirstOrDefault()
                         ?? (lib.IsBepInEx ? "BepInEx/licenses/BepInEx/" : $"BepInEx/plugins/{lib.Folder}/");
            if (lib.IsBepInEx) dir = "BepInEx/licenses/BepInEx/";
            bool has = content.Keys.Any(k => k.StartsWith(dir, StringComparison.OrdinalIgnoreCase) && FileName(k).StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase));
            if (!has)
            {
                using (var s = typeof(PackageBuilder).Assembly.GetManifestResourceStream($"lizenzen/{lib.Name}.txt"))
                {
                    if (s == null) r.Warnings.Add($"{lib.Name}: kein Lizenztext gefunden (weder im Paket noch eingebaut).");
                    else using (var ms = new MemoryStream()) { s.CopyTo(ms); content[dir + "LICENSE.txt"] = ms.ToArray(); }
                }
            }
            if (Sources.TryGetValue(lib.Name, out var url))
                content[dir + "SOURCE.txt"] = Encoding.UTF8.GetBytes($"{lib.Name} {lib.Version} by {lib.Author}\r\nSource code: {url}\r\nUnmodified copy of the Thunderstore package {lib.Folder}-{lib.Version}.\r\n");
            else r.Warnings.Add($"{lib.Name}: keine Quell-Adresse hinterlegt.");
        }

        // ---------- Hilfen ----------

        public static List<LibraryZip> ListLibraries(string libsDir)
        {
            if (!Directory.Exists(libsDir)) return new List<LibraryZip>();
            return Directory.GetFiles(libsDir, "*.zip").Concat(Directory.GetDirectories(libsDir)).Select(ReadLibrary).ToList();
        }

        /// <summary>Alle Dateien einer ZIP oder eines entpackten Ordners als (Pfad mit "/", Leser).</summary>
        public static List<(string path, Func<byte[]> read)> Entries(string zipOrDir)
        {
            var list = new List<(string, Func<byte[]>)>();
            if (Directory.Exists(zipOrDir))
            {
                string root = System.IO.Path.GetFullPath(zipOrDir).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string file = f;
                    list.Add((f.Substring(root.Length).Replace('\\', '/'), () => File.ReadAllBytes(file)));
                }
                return list;
            }
            var data = File.ReadAllBytes(zipOrDir);
            using (var z = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
                foreach (var e in z.Entries)
                    if (e.Name.Length > 0) list.Add((e.FullName.Replace('\\', '/'), (Func<byte[]>)(() => null)));
            // ZIP-Einträge erst beim Lesen öffnen (eigene Instanz, damit nichts offen bleibt)
            return list.Select(x => (x.Item1, (Func<byte[]>)(() =>
            {
                using (var z = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
                    return Read(z.GetEntry(x.Item1) ?? z.Entries.First(e => e.FullName.Replace('\\', '/') == x.Item1));
            }))).ToList();
        }

        private static string FileName(string path) => path.Substring(path.LastIndexOf('/') + 1);

        private static PackageInfo Pkg(string id, string name, string version, string target, string mode, bool optional) =>
            new PackageInfo { id = id, name = name, version = version, target = target, mode = mode, optional = optional };

        private static bool SameFiles(PackageInfo a, PackageInfo b) =>
            a.target == b.target && a.mode == b.mode && a.optional == b.optional && a.files != null &&
            a.files.Count == b.files.Count && b.files.All(kv => a.files.TryGetValue(kv.Key, out var h) && Hash.Equal(h, kv.Value));

        public static string ReadVersion(string lethalFlowZip)
        {
            using (var z = ZipFile.OpenRead(lethalFlowZip))
                return ReadManifestVersion(z) ?? throw new InvalidDataException("manifest.json mit version_number fehlt in der LethalFlow-ZIP.");
        }

        private static string ReadManifestVersion(ZipArchive z)
        {
            var e = z.GetEntry("manifest.json");
            if (e == null) return null;
            var m = Regex.Match(Encoding.UTF8.GetString(Read(e)), "\"version_number\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static byte[] Read(ZipArchiveEntry e)
        {
            // .NET Framework liefert bei leeren, aber "deflate"-gepackten Einträgen die 2 Rohbytes (03 00) statt nichts
            // (z. B. jarvis/model/ivector/online_cmvn.conf -> Jarvis-Spracherkennung startet nicht).
            if (e.Length == 0) return new byte[0];
            using (var s = e.Open())
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static string Sha(byte[] b)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return string.Concat(sha.ComputeHash(b).Select(x => x.ToString("x2")));
        }

        private static void WriteZip(string path, Dictionary<string, byte[]> content)
        {
            if (File.Exists(path)) File.Delete(path);
            using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
                foreach (var kv in content.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    var e = z.CreateEntry(kv.Key, CompressionLevel.Optimal);
                    using (var s = e.Open()) s.Write(kv.Value, 0, kv.Value.Length);
                }
        }
    }
}

namespace LethalFlowLauncher
{
    /// <summary>einstellungen.txt: je Zeile "Datei.cfg | Abschnitt | Schlüssel = Wert", # = Kommentar.</summary>
    public static class ConfigValueFile
    {
        public const string Template =
            "# Feste Einstellungen für alle Mitspieler. Der Launcher trägt sie bei jedem Start ein (nur diese Schlüssel, der Rest der Datei bleibt).\r\n" +
            "# Form: Datei.cfg | Abschnitt | Schlüssel = Wert      Zeilen mit # werden ignoriert.\r\n" +
            "FlipMods.TooManyEmotes.cfg | Emote Settings | PersistentUnlocks = true\r\n" +
            "FlipMods.TooManyEmotes.cfg | Emote Settings | PersistentUnlocksGlobal = true\r\n" +
            "FlipMods.TooManyEmotes.cfg | Emote Settings | PersistentEmoteCredits = true\r\n" +
            "FlipMods.TooManyEmotes.cfg | Emote Audio | DisableBoomboxRequirement = true\r\n" +
            "me.swipez.melonloader.morecompany.cfg | General | Player Count = 12\r\n";

        public static List<ConfigValue> Load(string path)
        {
            if (!File.Exists(path)) File.WriteAllText(path, Template, new UTF8Encoding(false));
            var list = new List<ConfigValue>();
            int n = 0;
            foreach (var raw in File.ReadAllLines(path))
            {
                n++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var parts = line.Split('|');
                int eq = parts.Length == 3 ? parts[2].IndexOf('=') : -1;
                if (eq < 0) throw new InvalidDataException($"einstellungen.txt Zeile {n}: Form muss „Datei.cfg | Abschnitt | Schlüssel = Wert“ sein.");
                list.Add(new ConfigValue { file = parts[0].Trim(), section = parts[1].Trim(), key = parts[2].Substring(0, eq).Trim(), value = parts[2].Substring(eq + 1).Trim() });
            }
            return list;
        }
    }
}

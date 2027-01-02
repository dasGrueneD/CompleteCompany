// Update-Prüfung und Installation.
// Regeln aus dem Bauplan: bei jedem Start prüfen; nur fehlende/geänderte Pakete laden; jede Datei mit der
// SHA-256-Prüfsumme vergleichen; erst nach erfolgreicher Prüfung alte Dateien ersetzen; Dateien, die nicht mehr
// in der Liste stehen, entfernen; persönliche Dateien (LocalLow) nie anfassen.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace LethalFlowLauncher
{
    public sealed class Progress
    {
        public string Text;
        public double Fraction;   // 0..1, -1 = unbestimmt
    }

    public sealed class UpdatePlan
    {
        public ReleaseManifest Manifest;
        public List<PackageInfo> Install = new List<PackageInfo>();     // laden + installieren
        public List<string> Remove = new List<string>();               // Paket-IDs, die weg müssen
        public bool UpToDate => Install.Count == 0 && Remove.Count == 0;
        public long DownloadBytes => Install.Sum(p => p.size);
    }

    public sealed class Updater
    {
        public const string DefaultManifestUrl = "https://github.com/dasGrueneD/CompleteCompany/releases/latest/download/version.json";

        internal static readonly HttpClient Http;
        private readonly LauncherSettings settings;
        private readonly string gamePath;

        static Updater()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Http = new HttpClient { Timeout = TimeSpan.FromMinutes(60) };
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("LethalFlowLauncher/" + Program.Version);
        }

        public Updater(LauncherSettings settings, string gamePath)
        {
            this.settings = settings;
            this.gamePath = gamePath;
        }

        public static InstalledState LoadInstalled()
        {
            try { if (File.Exists(Paths.Installed)) return InstalledState.Parse(File.ReadAllText(Paths.Installed)); }
            catch (Exception ex) { Log.Warn("installed.json nicht lesbar, alles wird neu geprüft: " + ex.Message); }
            return new InstalledState();
        }

        private static void SaveInstalled(InstalledState s)
        {
            Directory.CreateDirectory(Paths.Root);
            Files.WriteAtomic(Paths.Installed, s.ToJson());
        }

        // ---------- 1. version.json holen ----------

        public async Task<ReleaseManifest> FetchManifestAsync(CancellationToken ct)
        {
            string url = Program.ManifestOverride
                         ?? (!string.IsNullOrWhiteSpace(settings.manifestUrl) ? settings.manifestUrl
                         : !string.IsNullOrWhiteSpace(settings.pinnedTag) ? Releases.TagManifestUrl(settings.pinnedTag)
                         : DefaultManifestUrl);
            Log.Info("Prüfe Updates: " + url);
            HttpResponseMessage resp;
            try
            {
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(TimeSpan.FromSeconds(20));
                    resp = await Http.GetAsync(url, cts.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                throw await ClassifyAsync(ex, L.S("Update-Server antwortet nicht", "Update server does not respond")).ConfigureAwait(false);
            }

            using (resp)
            {
                if (resp.StatusCode == HttpStatusCode.NotFound && !string.IsNullOrWhiteSpace(settings.pinnedTag) && Program.ManifestOverride == null && string.IsNullOrWhiteSpace(settings.manifestUrl))
                    throw new RepoException(L.S($"Die gewählte Version ({settings.pinnedTag}) gibt es auf GitHub nicht mehr. Bitte über „Version ...“ eine andere wählen.",
                                                $"The chosen version ({settings.pinnedTag}) no longer exists on GitHub. Please pick another one with \"Version ...\"."));
                if (resp.StatusCode == HttpStatusCode.NotFound)
                    throw new RepoException(L.S("Auf GitHub gibt es kein Release mit version.json (404).", "There is no release with version.json on GitHub (404)."));
                if (!resp.IsSuccessStatusCode)
                    throw new RepoException(L.S($"Update-Server meldet einen Fehler ({(int)resp.StatusCode} {resp.ReasonPhrase}).", $"Update server reports an error ({(int)resp.StatusCode} {resp.ReasonPhrase})."));
                string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                try { return ReleaseManifest.Parse(json); }
                catch (RepoException) { throw; }
                catch (Exception ex) { throw new RepoException(L.S("version.json ist beschädigt und kann nicht gelesen werden.", "version.json is damaged and cannot be read."), ex); }
            }
        }

        /// <summary>Alle Releases für die Versionsauswahl (nur auf Knopfdruck, damit der Launcher sonst nichts abfragt).</summary>
        public static async Task<List<GhRelease>> ListReleasesAsync(CancellationToken ct)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(20));
                try { return await Releases.FetchAsync(Http, cts.Token).ConfigureAwait(false); }
                catch (Exception ex) when (!(ex is RepoException) && !ct.IsCancellationRequested)
                {
                    throw await ClassifyAsync(ex, L.S("GitHub antwortet nicht", "GitHub does not respond")).ConfigureAwait(false);
                }
            }
        }

        /// <summary>Kein Internet oder nur unser Server kaputt? Prüft eine zweite, unabhängige Adresse.</summary>
        private static async Task<Exception> ClassifyAsync(Exception ex, string repoText)
        {
            Log.Warn("Netzwerkfehler: " + ex.GetBaseException().Message);
            if (!NetworkInterface.GetIsNetworkAvailable()) return new OfflineException(ex);
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
                using (var r = await Http.GetAsync("http://www.msftconnecttest.com/connecttest.txt", cts.Token).ConfigureAwait(false))
                    if (!r.IsSuccessStatusCode) return new OfflineException(ex);
            }
            catch { return new OfflineException(ex); }
            return new RepoException(repoText + ".", ex);
        }

        // ---------- 2. Was ist zu tun? ----------

        public UpdatePlan MakePlan(ReleaseManifest m, InstalledState inst)
        {
            var plan = new UpdatePlan { Manifest = m };
            var wanted = m.packages.Where(p => !p.optional || settings.jarvis).ToList();
            foreach (var p in wanted)
            {
                inst.packages.TryGetValue(p.id, out var have);
                bool changed = have == null || !Hash.Equal(have.sha256, p.sha256);
                bool missing = !changed && p.mode == "replace" && p.files.Keys.Any(f => !File.Exists(Paths.Combine(RootOf(p.target), f)));
                if (changed || missing) plan.Install.Add(p);
            }
            foreach (var id in inst.packages.Keys)
                if (!wanted.Any(p => string.Equals(p.id, id, StringComparison.OrdinalIgnoreCase))) plan.Remove.Add(id);
            return plan;
        }

        private string RootOf(string target)
        {
            if (target == "game")
            {
                if (string.IsNullOrEmpty(gamePath)) throw new InvalidOperationException("Spielordner unbekannt.");
                return gamePath;
            }
            return Paths.Root;
        }

        // ---------- 3. Ausführen ----------

        public async Task ApplyAsync(UpdatePlan plan, IProgress<Progress> progress, CancellationToken ct)
        {
            var inst = LoadInstalled();
            Directory.CreateDirectory(Paths.Temp);
            long total = Math.Max(1, plan.DownloadBytes), done = 0;

            foreach (var p in plan.Install)
            {
                ct.ThrowIfCancellationRequested();
                string zip = Path.Combine(Paths.Temp, p.id + ".zip");
                string unpack = Path.Combine(Paths.Temp, p.id);
                try
                {
                    long before = done;
                    await DownloadAsync(p, zip, b => progress.Report(new Progress
                    {
                        Text = L.S($"Lade {p.name} {p.version} ({Mb(b)} / {Mb(p.size)})", $"Downloading {p.name} {p.version} ({Mb(b)} / {Mb(p.size)})"),
                        Fraction = (before + b) / (double)total
                    }), ct).ConfigureAwait(false);
                    done += p.size;

                    progress.Report(new Progress { Text = L.S($"Prüfe {p.name} ...", $"Checking {p.name} ..."), Fraction = done / (double)total });
                    string got = Hash.OfFile(zip);
                    if (!Hash.Equal(got, p.sha256))
                        throw new RepoException(L.S($"Datei {p.name} {p.version} beschädigt (Prüfsumme stimmt nicht). Alter Stand bleibt.", $"File {p.name} {p.version} is damaged (checksum mismatch). Keeping the installed version."));

                    if (Directory.Exists(unpack)) Directory.Delete(unpack, true);
                    ZipFile.ExtractToDirectory(zip, unpack);
                    foreach (var kv in p.files)
                    {
                        string f = Paths.Combine(unpack, kv.Key);
                        if (!File.Exists(f)) throw new RepoException(L.S($"Datei {Path.GetFileName(kv.Key)} fehlt im Paket {p.name}. Alter Stand bleibt.", $"File {Path.GetFileName(kv.Key)} is missing in package {p.name}. Keeping the installed version."));
                        if (!Hash.Equal(Hash.OfFile(f), kv.Value)) throw new RepoException(L.S($"Datei {Path.GetFileName(kv.Key)} beschädigt (Paket {p.name}). Alter Stand bleibt.", $"File {Path.GetFileName(kv.Key)} is damaged (package {p.name}). Keeping the installed version."));
                    }

                    progress.Report(new Progress { Text = L.S($"Installiere {p.name} ...", $"Installing {p.name} ..."), Fraction = done / (double)total });
                    inst.packages.TryGetValue(p.id, out var old);
                    Install(p, unpack, old);
                    inst.packages[p.id] = new InstalledPackage { version = p.version, sha256 = p.sha256, target = p.target, mode = p.mode, files = p.files.Keys.ToList() };
                    if (p.target == "game") inst.gamePath = gamePath;
                    SaveInstalled(inst);
                    Log.Info($"Installiert: {p.name} {p.version}");
                }
                finally
                {
                    Files.TryDelete(zip);
                    try { if (Directory.Exists(unpack)) Directory.Delete(unpack, true); } catch { }
                }
            }

            foreach (var id in plan.Remove)
            {
                if (!inst.packages.TryGetValue(id, out var old)) continue;
                progress.Report(new Progress { Text = L.S($"Entferne {id} ...", $"Removing {id} ..."), Fraction = 1 });
                if (old.mode != "seed") DeleteFiles(old.target == "game" ? (inst.gamePath ?? gamePath) : Paths.Root, old.files);
                inst.packages.Remove(id);
                SaveInstalled(inst);
                Log.Info("Entfernt: " + id);
            }

            inst.version = plan.Manifest.version;
            SaveInstalled(inst);
            progress.Report(new Progress { Text = L.S("Fertig", "Done"), Fraction = 1 });
        }

        private void Install(PackageInfo p, string unpack, InstalledPackage old)
        {
            string root = RootOf(p.target);
            if (p.target == "game") GameFiles.BackupForeign(root, p.files.Keys);
            foreach (var rel in p.files.Keys)
            {
                string dst = Paths.Combine(root, rel);
                if (p.mode == "seed" && File.Exists(dst)) continue;    // eigene Einstellungen des Spielers behalten
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                string tmp = dst + ".lfnew";
                File.Copy(Paths.Combine(unpack, rel), tmp, true);
                try
                {
                    if (File.Exists(dst)) File.Replace(tmp, dst, null);
                    else File.Move(tmp, dst);
                }
                catch (IOException ex)
                {
                    Files.TryDelete(tmp);
                    throw new IOException(L.S($"{Path.GetFileName(dst)} ist gesperrt. Läuft Lethal Company noch? Bitte das Spiel schließen und erneut versuchen.", $"{Path.GetFileName(dst)} is locked. Is Lethal Company still running? Please close the game and try again."), ex);
                }
            }
            if (old != null && p.mode == "replace")
                DeleteFiles(root, old.files.Where(f => !p.files.ContainsKey(f)));
        }

        private static void DeleteFiles(string root, IEnumerable<string> rels)
        {
            if (string.IsNullOrEmpty(root)) return;
            foreach (var rel in rels)
            {
                if (!Paths.IsSafeRelative(rel)) continue;
                string f = Paths.Combine(root, rel);
                Files.TryDelete(f);
                Files.PruneEmptyDirs(Path.GetDirectoryName(f), root);
            }
        }

        private static async Task DownloadAsync(PackageInfo p, string dest, Action<long> onBytes, CancellationToken ct)
        {
            HttpResponseMessage resp;
            try { resp = await Http.GetAsync(p.url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false); }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                throw await ClassifyAsync(ex, L.S($"Download von {p.name} fehlgeschlagen, Update-Server antwortet nicht", $"Download of {p.name} failed, update server does not respond")).ConfigureAwait(false);
            }
            using (resp)
            {
                if (!resp.IsSuccessStatusCode)
                    throw new RepoException(L.S($"Datei {p.name} {p.version} nicht auf GitHub gefunden ({(int)resp.StatusCode}). Alter Stand bleibt.", $"File {p.name} {p.version} not found on GitHub ({(int)resp.StatusCode}). Keeping the installed version."));
                try
                {
                    using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    {
                        var buf = new byte[1 << 16];
                        long got = 0, lastReport = 0;
                        int n;
                        while ((n = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                            got += n;
                            if (got - lastReport > 512 * 1024) { onBytes(got); lastReport = got; }
                        }
                        onBytes(got);
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && IsNetworkError(ex))
                {
                    throw await ClassifyAsync(ex, L.S($"Download von {p.name} abgebrochen", $"Download of {p.name} interrupted")).ConfigureAwait(false);
                }
            }
        }

        /// <summary>Netzwerk-Abbruch (nicht z. B. volle Festplatte, die soll als eigene Meldung durchkommen).</summary>
        private static bool IsNetworkError(Exception ex) =>
            ex is HttpRequestException || ex is WebException ||
            (ex is IOException && (ex.InnerException is System.Net.Sockets.SocketException || ex.InnerException is WebException));

        private static string Mb(long b) => (b / 1048576.0).ToString("0.0") + " MB";
    }
}

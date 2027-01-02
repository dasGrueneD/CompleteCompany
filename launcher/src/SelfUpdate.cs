// Selbst-Update: Steht in version.json ein neuerer Launcher, lädt er ihn, prüft die Prüfsumme, benennt sich selbst
// in LethalFlowLauncher.exe.old um (geht unter Windows auch, während er läuft), legt die neue Datei an seine Stelle
// und startet sie. Die .old-Datei räumt der neue Launcher beim nächsten Start weg.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    public static class SelfUpdate
    {
        private static string Exe => Application.ExecutablePath;
        public static void CleanupOld()
        {
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Exe), Path.GetFileName(Exe) + ".*.old"))
                try { File.Delete(f); } catch { /* alter Launcher läuft evtl. noch kurz */ }
        }

        public static bool IsNewer(LauncherInfo info) =>
            info != null && !string.IsNullOrEmpty(info.version) && VersionUtil.Compare(info.version, Program.Version) > 0;

        /// <summary>Lädt und ersetzt den Launcher. true = neuer Launcher gestartet, dieser muss sich beenden.</summary>
        public static async Task<bool> RunAsync(LauncherInfo info, IProgress<Progress> progress, CancellationToken ct)
        {
            Log.Info($"Neuer Launcher {info.version} gefunden (dieser: {Program.Version}).");
            string dir = Path.GetDirectoryName(Exe);
            string tmp = Path.Combine(dir, "LethalFlowLauncher.exe.new");
            try
            {
                progress.Report(new Progress { Text = L.S($"Lade neuen Launcher {info.version} ...", $"Downloading new launcher {info.version} ..."), Fraction = -1 });
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("LethalFlowLauncher/" + Program.Version);
                    using (var resp = await http.GetAsync(info.url, ct))
                    {
                        if (!resp.IsSuccessStatusCode) throw new RepoException(L.S($"Neuer Launcher nicht auf GitHub gefunden ({(int)resp.StatusCode}).", $"New launcher not found on GitHub ({(int)resp.StatusCode})."));
                        using (var fs = File.Create(tmp)) await resp.Content.CopyToAsync(fs);
                    }
                }
                if (!Hash.Equal(Hash.OfFile(tmp), info.sha256))
                    throw new RepoException(L.S("Neuer Launcher beschädigt (Prüfsumme stimmt nicht). Der alte bleibt.", "New launcher is damaged (checksum mismatch). Keeping the old one."));

                CleanupOld();
                string old = Exe + "." + DateTime.Now.Ticks + ".old";
                File.Move(Exe, old);
                try { File.Move(tmp, Exe); }
                catch { File.Move(old, Exe); throw; }

                string args = string.Join(" ", Environment.GetCommandLineArgs().Skip(1).Select(a => "\"" + a + "\""));
                Process.Start(new ProcessStartInfo(Exe, args) { UseShellExecute = false, WorkingDirectory = dir });
                Log.Info("Neuer Launcher gestartet, alter beendet sich.");
                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                Files.TryDelete(tmp);
                throw new RepoException(L.S($"Der Launcher darf sich in „{dir}“ nicht selbst ersetzen. Bitte den neuen Launcher {info.version} von GitHub laden oder den Launcher in einen eigenen Ordner (z. B. Dokumente) legen.", $"The launcher may not replace itself in \"{dir}\". Please download launcher {info.version} from GitHub or move the launcher to its own folder (e.g. Documents)."), ex);
            }
            catch
            {
                Files.TryDelete(tmp);
                throw;
            }
        }
    }
}

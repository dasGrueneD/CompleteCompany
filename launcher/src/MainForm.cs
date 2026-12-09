// Hauptfenster (Schritt 3: schlicht und funktional; Lethal-Company-Stil und Englisch folgen in Schritt 6).

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    public sealed class MainForm : Form
    {
        private readonly LauncherSettings settings = LauncherSettings.Load();
        private string gamePath;
        private CancellationTokenSource cts;
        private bool busy;

        private readonly Label lblVersion = new Label { AutoSize = false, Height = 24, Dock = DockStyle.Top, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
        private readonly Label lblGame = new Label { AutoSize = false, Height = 20, Dock = DockStyle.Top, ForeColor = Color.DimGray };
        private readonly Label lblStatus = new Label { AutoSize = false, Height = 22, Dock = DockStyle.Top };
        private readonly ProgressBar bar = new ProgressBar { Dock = DockStyle.Top, Height = 18, Maximum = 1000 };
        private readonly TextBox txtNotes = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        private readonly CheckBox chkJarvis = new CheckBox { Text = "Jarvis-Sprachdateien laden (mehrere hundert MB)", AutoSize = true };
        private readonly CheckBox chkLogFile = new CheckBox { Text = "Log-Datei (LogOutput.log)", AutoSize = true };
        private readonly CheckBox chkLogConsole = new CheckBox { Text = "Konsolenfenster beim Spielstart", AutoSize = true };
        private readonly Button btnPlay = new Button { Text = "Spielen", Width = 140, Height = 36, Enabled = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        private readonly Button btnCheck = new Button { Text = "Erneut prüfen", Width = 120, Height = 36 };
        private readonly Button btnLogs = new Button { Text = "Log-Ordner öffnen", Width = 130, Height = 36 };
        private readonly Button btnGame = new Button { Text = "Spielordner ...", Width = 110, Height = 36 };
        private readonly Button btnRemove = new Button { Text = "Mods entfernen", Width = 110, Height = 36 };

        public MainForm()
        {
            Text = "LethalFlow Launcher " + Program.Version;
            ClientSize = new Size(620, 440);
            MinimumSize = new Size(560, 400);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            Padding = new Padding(12);

            var options = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.TopDown, WrapContents = true };
            options.Controls.AddRange(new Control[] { chkJarvis, chkLogFile, chkLogConsole });
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft };
            buttons.Controls.AddRange(new Control[] { btnPlay, btnCheck, btnLogs, btnGame, btnRemove });
            var notesBox = new GroupBox { Text = "Was ist neu", Dock = DockStyle.Fill, Padding = new Padding(6) };
            notesBox.Controls.Add(txtNotes);
            var spacer = new Panel { Dock = DockStyle.Top, Height = 8 };

            Controls.Add(notesBox);
            Controls.Add(spacer);
            Controls.Add(bar);
            Controls.Add(lblStatus);
            Controls.Add(lblGame);
            Controls.Add(lblVersion);
            Controls.Add(options);
            Controls.Add(buttons);

            chkJarvis.Checked = settings.jarvis;
            chkLogFile.Checked = settings.logFile;
            chkLogConsole.Checked = settings.logConsole;

            chkJarvis.CheckedChanged += async (s, e) => { settings.jarvis = chkJarvis.Checked; settings.Save(); await CheckAsync(); };
            chkLogFile.CheckedChanged += (s, e) => { settings.logFile = chkLogFile.Checked; settings.Save(); };
            chkLogConsole.CheckedChanged += (s, e) => { settings.logConsole = chkLogConsole.Checked; settings.Save(); };
            btnCheck.Click += async (s, e) => await CheckAsync();
            btnPlay.Click += (s, e) => Play();
            btnLogs.Click += (s, e) => OpenLogFolder();
            btnGame.Click += async (s, e) => { if (AskGameFolder()) await CheckAsync(); };
            btnRemove.Click += (s, e) => RemoveMods();
            Shown += async (s, e) => await StartupAsync();
            FormClosing += (s, e) => cts?.Cancel();
        }

        private async Task StartupAsync()
        {
            ShowVersions(Updater.LoadInstalled().version, null);
            if (!ResolveGameFolder()) { SetStatus("Spielordner nicht gefunden. Bitte über „Spielordner ...“ auswählen."); return; }
            await CheckAsync();
        }

        // ---------- Spielordner ----------

        private bool ResolveGameFolder()
        {
            if (SteamLocator.IsGameDir(settings.gamePath)) gamePath = settings.gamePath;
            else gamePath = SteamLocator.FindGame();
            if (gamePath == null && !AskGameFolder()) return false;
            lblGame.Text = "Spielordner: " + gamePath;
            if (GameFiles.HasManualBepInEx(gamePath))
                Log.Warn("Im Spielordner liegt ein eigenes BepInEx. Über Steam gestartet lädt das Spiel dann trotzdem Mods.");
            return true;
        }

        private bool AskGameFolder()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Bitte den Ordner von Lethal Company wählen (dort liegt „Lethal Company.exe“).", ShowNewFolderButton = false })
            {
                while (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (SteamLocator.IsGameDir(dlg.SelectedPath))
                    {
                        gamePath = settings.gamePath = dlg.SelectedPath;
                        settings.Save();
                        lblGame.Text = "Spielordner: " + gamePath;
                        Log.Info("Spielordner von Hand gewählt: " + gamePath);
                        return true;
                    }
                    MessageBox.Show(this, "In diesem Ordner liegt keine „Lethal Company.exe“.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            return false;
        }

        // ---------- Prüfen und Aktualisieren ----------

        private async Task CheckAsync()
        {
            if (busy || gamePath == null) return;
            busy = true;
            SetButtons(false);
            cts = new CancellationTokenSource();
            var updater = new Updater(settings, gamePath);
            try
            {
                if (GameFiles.GameRunning())
                {
                    SetStatus("Lethal Company läuft noch. Bitte das Spiel schließen und „Erneut prüfen“ klicken.");
                    return;
                }
                SetStatus("Prüfe auf Updates ...");
                bar.Style = ProgressBarStyle.Marquee;
                var manifest = await updater.FetchManifestAsync(cts.Token);
                bar.Style = ProgressBarStyle.Continuous;
                ShowVersions(Updater.LoadInstalled().version, manifest.version);
                txtNotes.Text = (manifest.notes ?? "").Replace("\n", Environment.NewLine);

                bool tooOld = !string.IsNullOrEmpty(manifest.minLauncher) && VersionUtil.Compare(Program.Version, manifest.minLauncher) < 0;
                if (SelfUpdate.IsNewer(manifest.launcher))
                {
                    try
                    {
                        var p = new Progress<Progress>(x => SetStatus(x.Text));
                        if (await SelfUpdate.RunAsync(manifest.launcher, p, cts.Token)) { Application.Exit(); return; }
                    }
                    catch (Exception ex) when (!tooOld)
                    {
                        Log.Warn("Selbst-Update fehlgeschlagen, mache mit diesem Launcher weiter: " + ex.Message);
                    }
                }
                else if (tooOld)
                    throw new RepoException($"Dieser Launcher ({Program.Version}) ist zu alt für LethalFlow {manifest.version}, im Release liegt aber kein neuerer.");

                var plan = updater.MakePlan(manifest, Updater.LoadInstalled());
                if (!plan.UpToDate)
                {
                    Log.Info($"Update: {plan.Install.Count} Paket(e) laden ({plan.DownloadBytes / 1048576.0:0.0} MB), {plan.Remove.Count} entfernen.");
                    var progress = new Progress<Progress>(p =>
                    {
                        SetStatus(p.Text);
                        bar.Value = Math.Max(0, Math.Min(1000, (int)(p.Fraction * 1000)));
                    });
                    await updater.ApplyAsync(plan, progress, cts.Token);
                }
                ShowVersions(Updater.LoadInstalled().version, manifest.version);
                bar.Value = 1000;
                SetStatus("Alles aktuell. Viel Spaß!");
                btnPlay.Enabled = true;
            }
            catch (OperationCanceledException) { SetStatus("Abgebrochen."); }
            catch (OfflineException ex)
            {
                Log.Warn("Kein Internet: " + ex.InnerException?.GetBaseException().Message);
                OfferOffline("Keine Verbindung zum Internet. Update-Prüfung nicht möglich.");
            }
            catch (RepoException ex)
            {
                Log.Error("Repo-Fehler: " + ex.Message, ex.InnerException);
                OfferOffline("Fehler beim Update-Server:\n" + ex.Message);
            }
            catch (Exception ex)
            {
                Log.Error("Update fehlgeschlagen", ex);
                OfferOffline("Update fehlgeschlagen:\n" + ex.Message);
            }
            finally
            {
                bar.Style = ProgressBarStyle.Continuous;
                busy = false;
                SetButtons(true);
            }
        }

        /// <summary>Fehlerdialog mit „Erneut versuchen“ und „Mit vorhandenem Stand spielen“ (Darius 09.12.: offline spielen erlaubt).</summary>
        private void OfferOffline(string message)
        {
            bool canPlay = CanPlayOffline();
            SetStatus(canPlay ? "Update nicht möglich. Du kannst mit dem vorhandenen Stand spielen." : "Update nicht möglich, noch nichts installiert.");
            var choice = ChoiceDialog.Show(this, message + (canPlay ? "" : "\n\nEs ist noch kein Stand installiert, darum geht Spielen erst nach einem erfolgreichen Update."),
                "Erneut versuchen", canPlay ? "Mit vorhandenem Stand spielen" : null);
            if (choice == 1) BeginInvoke(new Action(async () => await CheckAsync()));
            else if (choice == 2) { btnPlay.Enabled = true; Play(); }
            else btnPlay.Enabled = canPlay;
        }

        private bool CanPlayOffline()
        {
            var inst = Updater.LoadInstalled();
            return inst.packages.Count > 0 && File.Exists(Paths.Preloader) && gamePath != null && File.Exists(Path.Combine(gamePath, "winhttp.dll"));
        }

        // ---------- Spielen ----------

        private void Play()
        {
            try
            {
                if (GameFiles.GameRunning()) { MessageBox.Show(this, "Lethal Company läuft schon.", Text); return; }
                GameFiles.Launch(gamePath, settings);
                SetStatus("Spiel wird über Steam gestartet ...");
            }
            catch (Exception ex)
            {
                Log.Error("Spielstart fehlgeschlagen", ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RemoveMods()
        {
            if (GameFiles.GameRunning()) { MessageBox.Show(this, "Bitte zuerst Lethal Company schließen.", Text); return; }
            var choice = ChoiceDialog.Show(this,
                "Mods entfernen?\n\nDie BepInEx-Startdateien werden aus dem Spielordner genommen (vorher dort liegende Dateien kommen zurück). " +
                "Spielstände und persönliche Einstellungen bleiben.\n\nSoll auch der Mod-Ordner %AppData%\\LethalFlow gelöscht werden?",
                "Nur Spielordner aufräumen", "Alles löschen");
            if (choice == 0) return;
            try
            {
                GameFiles.Uninstall(gamePath, deleteMods: choice == 2);
                ShowVersions(Updater.LoadInstalled().version, null);
                btnPlay.Enabled = false;
                SetStatus("Mods entfernt. Mit „Erneut prüfen“ wird alles wieder installiert.");
            }
            catch (Exception ex)
            {
                Log.Error("Mods entfernen fehlgeschlagen", ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenLogFolder()
        {
            Directory.CreateDirectory(Paths.Root);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Paths.Root + "\"") { UseShellExecute = true });
        }

        // ---------- Anzeige ----------

        private void ShowVersions(string installed, string latest) =>
            lblVersion.Text = $"Installiert: {installed ?? "–"}  ·  Neueste: {latest ?? "?"}";

        private void SetStatus(string text)
        {
            lblStatus.Text = text;
        }

        private void SetButtons(bool on)
        {
            btnCheck.Enabled = on;
            btnGame.Enabled = on;
            btnRemove.Enabled = on;
            chkJarvis.Enabled = on;
            if (!on) btnPlay.Enabled = false;
        }
    }

    /// <summary>Kleiner Dialog mit bis zu zwei eigenen Knöpfen. Rückgabe 1, 2 oder 0 (geschlossen).</summary>
    internal static class ChoiceDialog
    {
        public static int Show(IWin32Window owner, string message, string first, string second)
        {
            using (var f = new Form
            {
                Text = "LethalFlow Launcher", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(460, 170), Font = new Font("Segoe UI", 9f)
            })
            {
                var lbl = new Label { Text = message, Dock = DockStyle.Fill, Padding = new Padding(14) };
                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
                int result = 0;
                if (second != null)
                {
                    var b2 = new Button { Text = second, AutoSize = true, Height = 30 };
                    b2.Click += (s, e) => { result = 2; f.Close(); };
                    row.Controls.Add(b2);
                }
                var b1 = new Button { Text = first, AutoSize = true, Height = 30 };
                b1.Click += (s, e) => { result = 1; f.Close(); };
                row.Controls.Add(b1);
                f.Controls.Add(lbl);
                f.Controls.Add(row);
                f.AcceptButton = b1;
                f.ShowDialog(owner);
                return result;
            }
        }
    }
}

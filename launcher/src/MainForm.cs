// Hauptfenster im Lethal-Company-Stil (dunkel, orange Schrift wie im Spielmenü), Deutsch/Englisch.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(12, 11, 10);
        public static readonly Color Panel = Color.FromArgb(24, 21, 18);
        public static readonly Color Orange = Color.FromArgb(255, 106, 19);
        public static readonly Color OrangeDim = Color.FromArgb(150, 66, 18);
        public static readonly Color Text = Color.FromArgb(232, 226, 214);
        public static readonly Color Dim = Color.FromArgb(140, 133, 120);
        public static readonly Color Red = Color.FromArgb(224, 64, 47);
        public static readonly Color Green = Color.FromArgb(120, 200, 90);

        public static Font Mono(float size, FontStyle st = FontStyle.Regular) => new Font("Consolas", size, st);
        public static Font Ui(float size, FontStyle st = FontStyle.Regular) => new Font("Segoe UI", size, st);

        public static Button Btn(string text, int width, bool primary = false)
        {
            var b = new Button
            {
                Text = text, Width = width, Height = primary ? 44 : 34, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? Orange : Panel, ForeColor = primary ? Back : Orange,
                Font = primary ? Mono(13f, FontStyle.Bold) : Ui(9f), Margin = new Padding(6, 4, 0, 4), UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderColor = Orange;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 140, 60) : Color.FromArgb(52, 34, 20);
            b.FlatAppearance.MouseDownBackColor = OrangeDim;
            b.EnabledChanged += (s, e) =>
            {
                b.BackColor = primary ? (b.Enabled ? Orange : OrangeDim) : Panel;
                b.ForeColor = primary ? Back : (b.Enabled ? Orange : Dim);
            };
            return b;
        }

        public static CheckBox Check(string text) => new CheckBox
        {
            Text = text, AutoSize = true, ForeColor = Text, FlatStyle = FlatStyle.Flat, Font = Ui(9f), Margin = new Padding(0, 2, 18, 2)
        };
    }

    /// <summary>Orangefarbener Fortschrittsbalken (der Windows-Balken lässt sich nicht färben). Value -1 = Lauflicht.</summary>
    internal sealed class OrangeBar : Control
    {
        private double value;
        private int marquee;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 30 };

        public OrangeBar()
        {
            DoubleBuffered = true;
            Height = 10;
            timer.Tick += (s, e) => { marquee = (marquee + 6) % Math.Max(1, Width + 120); Invalidate(); };
        }

        public double Value
        {
            get => value;
            set { this.value = value; timer.Enabled = value < 0; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Panel);
            using (var b = new SolidBrush(Theme.Orange))
            {
                if (value < 0) e.Graphics.FillRectangle(b, marquee - 120, 0, 120, Height);
                else e.Graphics.FillRectangle(b, 0, 0, (int)(Width * Math.Min(1, value)), Height);
            }
            using (var p = new Pen(Theme.OrangeDim)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    public sealed class MainForm : Form
    {
        private readonly LauncherSettings settings = LauncherSettings.Load();
        private string gamePath;
        private string latestVersion;
        private CancellationTokenSource cts;
        private bool busy;

        private readonly Label lblTitle = new Label { Text = "LETHALFLOW", AutoSize = true, ForeColor = Theme.Orange, Font = Theme.Mono(26f, FontStyle.Bold) };
        private readonly Label lblSub = new Label { Text = "LAUNCHER", AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Mono(10f) };
        private readonly Label lblVersion = new Label { AutoSize = true, ForeColor = Theme.Text, Font = Theme.Mono(11f, FontStyle.Bold) };
        private readonly Label lblGame = new Label { AutoSize = false, Height = 18, Dock = DockStyle.Top, ForeColor = Theme.Dim, Font = Theme.Ui(8.5f) };
        private readonly Label lblStatus = new Label { AutoSize = false, Height = 24, Dock = DockStyle.Top, ForeColor = Theme.Text, Font = Theme.Ui(10f) };
        private readonly OrangeBar bar = new OrangeBar { Dock = DockStyle.Top };
        private readonly Label lblNotes = new Label { AutoSize = false, Height = 26, Dock = DockStyle.Top, ForeColor = Theme.Orange, Font = Theme.Mono(10f, FontStyle.Bold), Padding = new Padding(0, 8, 0, 0) };
        private readonly TextBox txtNotes = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
            BackColor = Theme.Panel, ForeColor = Theme.Text, Font = Theme.Ui(9.5f)
        };
        private readonly CheckBox chkJarvis = Theme.Check("");
        private readonly CheckBox chkLogFile = Theme.Check("");
        private readonly CheckBox chkLogConsole = Theme.Check("");
        private readonly Button btnPlay = Theme.Btn("", 170, primary: true);
        private readonly Button btnCheck = Theme.Btn("", 120);
        private readonly Button btnVersion = Theme.Btn("", 100);
        private readonly Button btnLogs = Theme.Btn("", 130);
        private readonly Button btnGame = Theme.Btn("", 110);
        private readonly Button btnRemove = Theme.Btn("", 120);
        private readonly Button btnLang = Theme.Btn("DE | EN", 70);

        public MainForm()
        {
            if (settings.lang == "de") L.En = false;
            else if (settings.lang == "en") L.En = true;

            Text = "LethalFlow Launcher " + Program.Version;
            ClientSize = new Size(780, 520);
            MinimumSize = new Size(780, 480);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Ui(9f);
            Padding = new Padding(18, 12, 18, 12);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var header = new Panel { Dock = DockStyle.Top, Height = 78 };
            lblTitle.Location = new Point(0, 0);
            lblSub.Location = new Point(4, 44);
            header.Controls.AddRange(new Control[] { lblTitle, lblSub, lblVersion, btnLang });
            header.Resize += (s, e) => LayoutHeader(header);
            lblVersion.TextChanged += (s, e) => LayoutHeader(header);

            var notesPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(10) };
            notesPanel.Controls.Add(txtNotes);

            var options = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(0, 8, 0, 0) };
            options.Controls.AddRange(new Control[] { chkJarvis, chkLogFile, chkLogConsole });
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
            buttons.Controls.AddRange(new Control[] { btnPlay, btnCheck, btnVersion, btnLogs, btnGame, btnRemove });

            Controls.Add(notesPanel);
            Controls.Add(lblNotes);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
            Controls.Add(bar);
            Controls.Add(lblStatus);
            Controls.Add(lblGame);
            Controls.Add(header);
            Controls.Add(options);
            Controls.Add(buttons);

            chkJarvis.Checked = settings.jarvis;
            chkLogFile.Checked = settings.logFile;
            chkLogConsole.Checked = settings.logConsole;
            btnPlay.Enabled = false;
            ApplyTexts();

            chkJarvis.CheckedChanged += async (s, e) => { settings.jarvis = chkJarvis.Checked; settings.Save(); await CheckAsync(); };
            chkLogFile.CheckedChanged += (s, e) => { settings.logFile = chkLogFile.Checked; settings.Save(); };
            chkLogConsole.CheckedChanged += (s, e) => { settings.logConsole = chkLogConsole.Checked; settings.Save(); };
            btnCheck.Click += async (s, e) => await CheckAsync();
            btnPlay.Click += (s, e) => Play();
            btnLogs.Click += (s, e) => OpenLogFolder();
            btnVersion.Click += async (s, e) => await ChooseVersionAsync();
            btnGame.Click += async (s, e) => { if (AskGameFolder()) await CheckAsync(); };
            btnRemove.Click += (s, e) => RemoveMods();
            btnLang.Click += (s, e) => { L.En = !L.En; settings.lang = L.En ? "en" : "de"; settings.Save(); ApplyTexts(); };
            Shown += async (s, e) => await StartupAsync();
            FormClosing += (s, e) => cts?.Cancel();
        }

        private void LayoutHeader(Panel header)
        {
            btnLang.Location = new Point(header.Width - btnLang.Width, 2);
            lblVersion.Location = new Point(header.Width - lblVersion.Width, 48);
        }

        private void ApplyTexts()
        {
            btnPlay.Text = L.S("SPIELEN", "PLAY");
            btnCheck.Text = L.S("Erneut prüfen", "Check again");
            btnLogs.Text = L.S("Log-Ordner öffnen", "Open log folder");
            btnVersion.Text = L.S("Version ...", "Version ...");
            btnGame.Text = L.S("Spielordner ...", "Game folder ...");
            btnRemove.Text = L.S("Mods entfernen", "Remove mods");
            chkJarvis.Text = L.S("Jarvis-Sprachdateien laden", "Download Jarvis voice files");
            chkLogFile.Text = L.S("Log-Datei", "Log file");
            chkLogConsole.Text = L.S("Konsolenfenster", "Console window");
            lblNotes.Text = L.S("WAS IST NEU", "WHAT'S NEW");
            if (gamePath != null) lblGame.Text = L.S("Spielordner: ", "Game folder: ") + gamePath;
            ShowVersions(Updater.LoadInstalled().version, latestVersion);
        }

        private async Task StartupAsync()
        {
            if (!ResolveGameFolder())
            {
                SetStatus(L.S("Spielordner nicht gefunden. Bitte über „Spielordner ...“ auswählen.", "Game folder not found. Please choose it with \"Game folder ...\"."), Theme.Red);
                return;
            }
            await CheckAsync();
        }

        // ---------- Spielordner ----------

        private bool ResolveGameFolder()
        {
            if (SteamLocator.IsGameDir(settings.gamePath)) gamePath = settings.gamePath;
            else gamePath = SteamLocator.FindGame();
            if (gamePath == null && !AskGameFolder()) return false;
            lblGame.Text = L.S("Spielordner: ", "Game folder: ") + gamePath;
            if (GameFiles.HasManualBepInEx(gamePath))
                Log.Warn("Im Spielordner liegt ein eigenes BepInEx. Über Steam gestartet lädt das Spiel dann trotzdem Mods.");
            return true;
        }

        private bool AskGameFolder()
        {
            using (var dlg = new FolderBrowserDialog
            {
                Description = L.S("Bitte den Ordner von Lethal Company wählen (dort liegt „Lethal Company.exe“).", "Please choose the Lethal Company folder (the one with \"Lethal Company.exe\")."),
                ShowNewFolderButton = false
            })
            {
                while (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (SteamLocator.IsGameDir(dlg.SelectedPath))
                    {
                        gamePath = settings.gamePath = dlg.SelectedPath;
                        settings.Save();
                        lblGame.Text = L.S("Spielordner: ", "Game folder: ") + gamePath;
                        Log.Info("Spielordner von Hand gewählt: " + gamePath);
                        return true;
                    }
                    MessageBox.Show(this, L.S("In diesem Ordner liegt keine „Lethal Company.exe“.", "There is no \"Lethal Company.exe\" in this folder."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    SetStatus(L.S("Lethal Company läuft noch. Bitte das Spiel schließen und „Erneut prüfen“ klicken.", "Lethal Company is still running. Please close the game and click \"Check again\"."), Theme.Red);
                    return;
                }
                SetStatus(L.S("Prüfe auf Updates ...", "Checking for updates ..."));
                bar.Value = -1;
                var manifest = await updater.FetchManifestAsync(cts.Token);
                latestVersion = manifest.version;
                bar.Value = 0;
                ShowVersions(Updater.LoadInstalled().version, manifest.version);
                txtNotes.Text = (manifest.notes ?? "").Replace("\r", "").Replace("\n", Environment.NewLine);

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
                    throw new RepoException(L.S($"Dieser Launcher ({Program.Version}) ist zu alt für LethalFlow {manifest.version}, im Release liegt aber kein neuerer.",
                                                $"This launcher ({Program.Version}) is too old for LethalFlow {manifest.version}, but the release has no newer one."));

                var plan = updater.MakePlan(manifest, Updater.LoadInstalled());
                if (!plan.UpToDate)
                {
                    Log.Info($"Update: {plan.Install.Count} Paket(e) laden ({plan.DownloadBytes / 1048576.0:0.0} MB), {plan.Remove.Count} entfernen.");
                    var progress = new Progress<Progress>(p =>
                    {
                        SetStatus(p.Text);
                        bar.Value = p.Fraction;
                    });
                    await updater.ApplyAsync(plan, progress, cts.Token);
                }
                ShowVersions(Updater.LoadInstalled().version, manifest.version);
                bar.Value = 1;
                if (Pinned)
                    SetStatus(L.S($"Ältere Version {manifest.version} festgehalten. Updates kommen erst wieder mit „Version ...“ → „Neueste“.",
                                  $"Older version {manifest.version} is pinned. Updates resume with \"Version ...\" → \"Latest\"."), Theme.Orange);
                else
                    SetStatus(L.S("Alles aktuell. Viel Spaß!", "Everything is up to date. Have fun!"), Theme.Green);
                btnPlay.Enabled = true;
            }
            catch (OperationCanceledException) { SetStatus(L.S("Abgebrochen.", "Cancelled.")); }
            catch (OfflineException ex)
            {
                Log.Warn("Kein Internet: " + ex.InnerException?.GetBaseException().Message);
                OfferOffline(L.S("Keine Verbindung zum Internet. Update-Prüfung nicht möglich.", "No internet connection. Cannot check for updates."));
            }
            catch (RepoException ex)
            {
                Log.Error("Repo-Fehler: " + ex.Message, ex.InnerException);
                OfferOffline(L.S("Fehler beim Update-Server:", "Error at the update server:") + "\n" + ex.Message);
            }
            catch (Exception ex)
            {
                Log.Error("Update fehlgeschlagen", ex);
                OfferOffline(L.S("Update fehlgeschlagen:", "Update failed:") + "\n" + ex.Message);
            }
            finally
            {
                if (bar.Value < 0) bar.Value = 0;
                busy = false;
                SetButtons(true);
            }
        }

        /// <summary>Fehlerdialog mit „Erneut versuchen“ und „Mit vorhandenem Stand spielen“ (offline spielen ist erlaubt).</summary>
        private void OfferOffline(string message)
        {
            bool canPlay = CanPlayOffline();
            SetStatus(canPlay ? L.S("Update nicht möglich. Du kannst mit dem vorhandenen Stand spielen.", "Update not possible. You can play with the installed version.")
                              : L.S("Update nicht möglich, noch nichts installiert.", "Update not possible, nothing installed yet."), Theme.Red);
            var choice = ChoiceDialog.Show(this,
                message + (canPlay ? "" : "\n\n" + L.S("Es ist noch kein Stand installiert, darum geht Spielen erst nach einem erfolgreichen Update.",
                                                       "Nothing is installed yet, so you can only play after a successful update.")),
                L.S("Erneut versuchen", "Try again"), canPlay ? L.S("Mit vorhandenem Stand spielen", "Play with installed version") : null);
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
                if (GameFiles.GameRunning()) { MessageBox.Show(this, L.S("Lethal Company läuft schon.", "Lethal Company is already running."), Text); return; }
                GameFiles.Launch(gamePath, settings);
                SetStatus(L.S("Spiel wird über Steam gestartet ...", "Starting the game through Steam ..."), Theme.Green);
                var t = new System.Windows.Forms.Timer { Interval = 15000 };
                t.Tick += (s, e) => { t.Dispose(); if (!busy) SetStatus(L.S("Bereit. Der Launcher kann offen bleiben oder geschlossen werden.", "Ready. You can keep the launcher open or close it.")); };
                t.Start();
            }
            catch (Exception ex)
            {
                Log.Error("Spielstart fehlgeschlagen", ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RemoveMods()
        {
            if (GameFiles.GameRunning()) { MessageBox.Show(this, L.S("Bitte zuerst Lethal Company schließen.", "Please close Lethal Company first."), Text); return; }
            var choice = ChoiceDialog.Show(this,
                L.S("Mods entfernen?\n\nDie BepInEx-Startdateien werden aus dem Spielordner genommen (vorher dort liegende Dateien kommen zurück). " +
                    "Spielstände und persönliche Einstellungen bleiben.\n\nSoll auch der Mod-Ordner %AppData%\\LethalFlow gelöscht werden?",
                    "Remove mods?\n\nThe BepInEx start files are removed from the game folder (files that were there before come back). " +
                    "Save games and personal settings stay.\n\nDelete the mod folder %AppData%\\LethalFlow too?"),
                L.S("Nur Spielordner aufräumen", "Only clean game folder"), L.S("Alles löschen", "Delete everything"));
            if (choice == 0) return;
            try
            {
                GameFiles.Uninstall(gamePath, deleteMods: choice == 2);
                ShowVersions(Updater.LoadInstalled().version, latestVersion);
                btnPlay.Enabled = false;
                SetStatus(L.S("Mods entfernt. Mit „Erneut prüfen“ wird alles wieder installiert.", "Mods removed. \"Check again\" installs everything again."), Theme.Red);
                if (choice == 1) lblVersion.Text += L.S("  (Startdateien entfernt)", "  (start files removed)");
            }
            catch (Exception ex)
            {
                Log.Error("Mods entfernen fehlgeschlagen", ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>Ältere Version festhalten oder zurück auf „Neueste“. Die Liste wird nur hier von GitHub geholt.</summary>
        private async Task ChooseVersionAsync()
        {
            if (busy) return;
            List<GhRelease> list;
            busy = true;
            SetButtons(false);
            SetStatus(L.S("Lade Versionsliste ...", "Loading version list ..."));
            try { list = (await Updater.ListReleasesAsync(CancellationToken.None)).Where(r => r.IsActive).ToList(); }
            catch (Exception ex)
            {
                Log.Warn("Versionsliste: " + ex.Message);
                SetStatus(L.S("Versionsliste nicht abrufbar.", "Cannot load the version list."), Theme.Red);
                MessageBox.Show(this, ex is OfflineException ? L.S("Keine Verbindung zum Internet.", "No internet connection.") : ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            finally { busy = false; SetButtons(true); }

            string chosen;
            if (!VersionDialog.Show(this, list, settings.pinnedTag, out chosen)) { SetStatus(""); return; }
            // Die neueste Version festzuhalten wäre dasselbe wie „Neueste“, nur ohne künftige Updates. Das ist Absicht erlaubt.
            if (string.Equals(chosen, settings.pinnedTag, StringComparison.Ordinal)) { SetStatus(""); return; }
            settings.pinnedTag = chosen;
            settings.Save();
            Log.Info(chosen == null ? "Version: wieder immer die neueste." : "Version festgehalten: " + chosen);
            await CheckAsync();
        }

        private void OpenLogFolder()
        {
            Directory.CreateDirectory(Paths.Root);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Paths.Root + "\"") { UseShellExecute = true });
        }

        // ---------- Anzeige ----------

        private bool Pinned => !string.IsNullOrWhiteSpace(settings.pinnedTag);

        private void ShowVersions(string installed, string latest) =>
            lblVersion.Text = $"{L.S("Installiert", "Installed")}: {installed ?? "–"}  ·  " +
                              (Pinned ? $"{L.S("Festgehalten", "Pinned")}: {latest ?? settings.pinnedTag}" : $"{L.S("Neueste", "Latest")}: {latest ?? "?"}");

        private void SetStatus(string text, Color? color = null)
        {
            lblStatus.Text = text;
            lblStatus.ForeColor = color ?? Theme.Text;
        }

        private void SetButtons(bool on)
        {
            btnCheck.Enabled = on;
            btnGame.Enabled = on;
            btnVersion.Enabled = on;
            btnRemove.Enabled = on && (Updater.LoadInstalled().packages.Count > 0 || Directory.Exists(GameFiles.BackupDir));
            chkJarvis.Enabled = on;
            if (!on) btnPlay.Enabled = false;
        }
    }

    /// <summary>Auswahl „Neueste“ oder eine ältere Version. Rückgabe false = abgebrochen; tag null = Neueste.</summary>
    internal static class VersionDialog
    {
        public static bool Show(IWin32Window owner, List<GhRelease> releases, string current, out string tag)
        {
            tag = current;
            using (var f = new Form
            {
                Text = "LethalFlow Launcher", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(500, 330), BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Ui(9.5f)
            })
            {
                var lbl = new Label
                {
                    Dock = DockStyle.Top, Height = 62, Padding = new Padding(14, 12, 14, 0), ForeColor = Theme.Text,
                    Text = L.S("Welche Version möchtest du spielen? Eine ältere Version bleibt fest, bis du wieder „Neueste“ wählst.\nIn einer Lobby brauchen alle dieselbe Version.",
                               "Which version do you want to play? An older version stays pinned until you choose \"Latest\" again.\nEveryone in a lobby needs the same version.")
                };
                var box = new ListBox
                {
                    Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Font = Theme.Mono(10f), IntegralHeight = false
                };
                var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 14, 6) };
                holder.Controls.Add(box);
                var tags = new List<string> { null };
                box.Items.Add(L.S("Neueste (automatisch, empfohlen)", "Latest (automatic, recommended)"));
                foreach (var r in releases)
                {
                    tags.Add(r.tag_name);
                    box.Items.Add($"{r.CleanName}  ·  {r.When:dd.MM.yyyy}  ({r.tag_name})");
                }
                int sel = tags.IndexOf(current);
                if (sel < 0 && current != null) { tags.Add(current); box.Items.Add(current + L.S("  (nicht mehr in der Liste)", "  (no longer listed)")); sel = tags.Count - 1; }
                box.SelectedIndex = Math.Max(0, sel);

                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 6, 10, 6) };
                var ok = Theme.Btn(L.S("Übernehmen", "Apply"), 130);
                var cancel = Theme.Btn(L.S("Abbrechen", "Cancel"), 110);
                bool result = false;
                ok.Click += (s, e) => { result = true; f.Close(); };
                cancel.Click += (s, e) => f.Close();
                box.DoubleClick += (s, e) => { result = true; f.Close(); };
                row.Controls.Add(ok);
                row.Controls.Add(cancel);
                f.Controls.Add(holder);
                f.Controls.Add(lbl);
                f.Controls.Add(row);
                f.AcceptButton = ok;
                f.ShowDialog(owner);
                if (result) tag = tags[Math.Max(0, box.SelectedIndex)];
                return result;
            }
        }
    }

    /// <summary>Dialog im Launcher-Stil mit bis zu zwei eigenen Knöpfen. Rückgabe 1, 2 oder 0 (geschlossen).</summary>
    internal static class ChoiceDialog
    {
        public static int Show(IWin32Window owner, string message, string first, string second)
        {
            using (var f = new Form
            {
                Text = "LethalFlow Launcher", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(500, 200), BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Ui(9.5f)
            })
            {
                var lbl = new Label { Text = message, Dock = DockStyle.Fill, Padding = new Padding(16), ForeColor = Theme.Text };
                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 6, 10, 6) };
                int result = 0;
                if (second != null)
                {
                    var b2 = Theme.Btn(second, 220);
                    b2.Click += (s, e) => { result = 2; f.Close(); };
                    row.Controls.Add(b2);
                }
                var b1 = Theme.Btn(first, 160);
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

// Hauptfenster im Lethal-Company-Stil: schwarze Titelleiste, Bilder (16:9) mit SPIELEN/STOPPEN, Versionen und
// Aktualisieren darüber, orange Leiste unten (Update- und Startfortschritt), Zahnrad = Einstellungen.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal sealed class MainForm : DarkForm
    {
        private const string ReadmeUrl = "https://raw.githubusercontent.com/dasGrueneD/CompleteCompany/main/README.md";
        private const string DiscordUrl = "https://discord.gg/KzxpquKMfF";
        private static string ReadmeCache => Path.Combine(Paths.Root, "readme.md");

        private readonly LauncherSettings settings = LauncherSettings.Load();
        private string gamePath;
        private string latestVersion;
        private CancellationTokenSource cts;
        private bool busy, canPlay, checkAfterGame;
        private List<GhRelease> releaseCache;
        private DateTime releaseCacheAt;

        // Kopf
        private readonly Label lblTitle = new Label { Text = "LETHALFLOW", AutoSize = true, ForeColor = Theme.Orange, Font = Theme.Mono(24f, FontStyle.Bold), Location = new Point(18, 44) };
        private readonly Label lblSub = new Label { Text = "LAUNCHER", AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Mono(10f) };
        private readonly IconButton btnGear = new IconButton(IconButton.Kind.Gear) { Size = new Size(36, 32) };
        private readonly IconButton btnLang = new IconButton(IconButton.Kind.Text) { Size = new Size(50, 32) };
        private readonly IconButton btnDiscord = new IconButton(IconButton.Kind.Discord) { Size = new Size(112, 32), AccessibleName = "Discord" };
        private readonly IconButton btnReport = new IconButton(IconButton.Kind.Label) { Size = new Size(144, 32), Text = "Feedback/Report" };

        // Seiten
        private readonly Stage stage = new Stage();
        private readonly Panel pageSettings = new Panel { BackColor = Theme.Panel, Visible = false };
        private readonly Panel pageReadme = new Panel { BackColor = Theme.Panel, Visible = false };
        private readonly Panel pageAdvanced = new Panel { BackColor = Theme.Panel, Visible = false };
        private readonly Panel pageReport = new Panel { BackColor = Theme.Panel, Visible = false };

        // Unten
        private readonly Label lblStatus = new Label { AutoSize = false, ForeColor = Theme.Text, Font = Theme.Ui(10f), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        private readonly OrangeBar bar = new OrangeBar();

        // Einstellungen
        private readonly Label lblBack = new Label { Text = "<", AutoSize = true, ForeColor = Theme.OrangeDim, Font = Theme.Mono(24f, FontStyle.Bold), Cursor = Cursors.Hand, Visible = false };
        private readonly Label lblVersions = new Label { AutoSize = false, ForeColor = Theme.Text, Font = Theme.Mono(12f, FontStyle.Bold), Cursor = Cursors.Hand, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0), BackColor = Theme.Back };
        private readonly DarkCheck chkConsole = new DarkCheck(), chkJarvis = new DarkCheck(), chkLogFile = new DarkCheck();
        private readonly Button btnLogs = Theme.Btn("", 170), btnPosters = Theme.Btn("", 170), btnGameOpen = Theme.Btn("", 170), btnGameChange = Theme.Btn("", 170);
        private readonly Button btnRemove = Theme.Btn("", 200, danger: true);
        private readonly Button btnAdvanced = Theme.Btn("Advanced Settings", 200);

        // Advanced Settings (Host-Einstellungen mit Neustart)
        private readonly Label lblAdvHint = new Label { AutoSize = false, ForeColor = Theme.Orange, Font = Theme.Ui(10f, FontStyle.Bold) };
        private readonly HostList advList = new HostList();
        private readonly Button btnAdvSave = Theme.Btn("", 160), btnAdvDefault = Theme.Btn("", 220);
        private readonly List<HostEntry> advRows = new List<HostEntry>();
        private HostExport advExport;

        // Feedback/Report
        private readonly Button btnRepBug = Theme.Btn("", 200), btnRepIdea = Theme.Btn("", 200), btnRepShow = Theme.Btn("", 240), btnRepSend = Theme.Btn("", 200);
        private readonly Label lblRepName = new Label { AutoSize = false, ForeColor = Theme.Text, Font = Theme.Ui(10f), TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label lblRepText = new Label { AutoSize = false, ForeColor = Theme.Text, Font = Theme.Ui(10f), TextAlign = ContentAlignment.MiddleLeft };
        private readonly Label lblRepHint = new Label { AutoSize = false, ForeColor = Theme.Dim, Font = Theme.Ui(9f) };
        private readonly TextBox txtRepName = new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Ui(10f), MaxLength = Feedback.MaxName };
        private readonly TextBox txtRepText = new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Back, ForeColor = Theme.Text, Font = Theme.Ui(10f), Multiline = true, AcceptsReturn = true, MaxLength = Feedback.MaxText };
        private readonly DarkCheck chkRepLog = new DarkCheck { Checked = true };
        private bool repBug = true, repSending;
        private DateTime repSentAt;

        // Unten auf den Seiten: Abstand nach unten = Abstand zur Seite. Der Ladebalken deckt die unteren 6 Pixel der Seite ab.
        private const int Side = 18, BarOverlap = 6, Bottom = Side + BarOverlap;
        private readonly Label lblGamePath = new Label { AutoSize = false, ForeColor = Theme.Dim, Font = Theme.Ui(8.5f), AutoEllipsis = true };
        private readonly Label lblLauncher = new Label { AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Ui(8.5f) };
        private readonly TextView readme = new TextView();

        // Spielstart beobachten
        private enum GameState { Idle, Starting, Running }
        private GameState game = GameState.Idle;
        private readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 250 };
        private DateTime launchAt, phaseAt;
        private int phase, watchTicks;

        public MainForm()
        {
            if (settings.lang == "de") L.En = false;
            else if (settings.lang == "en") L.En = true;   // sonst Windows-Sprache (Deutsch bei deutschem Windows, sonst Englisch)
            GameLanguage.Sync(L.En, true);   // LethalFlow startet in derselben Sprache, solange dort noch keine gewählt ist

            Text = "LethalFlow Launcher " + Program.Version;
#if NOSHADOW
            Text += "  [Test: ohne Schatten]";
#endif
#if NOGDI
            Text += "  [Test: ohne GDI-Skalierung]";
#endif
#if NOIMAGES
            Text += "  [Test: ohne Bilder]";
#endif
            ClientSize = new Size(962, 672);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var stageRect = new Rectangle(21, 100, 920, 518);   // 16:9
            btnGear.Location = new Point(stageRect.Right - btnGear.Width, 54);
            btnLang.Location = new Point(btnGear.Left - 8 - btnLang.Width, 54);
            btnDiscord.Location = new Point(btnLang.Left - 8 - btnDiscord.Width, 54);
            btnReport.Location = new Point(btnDiscord.Left - 8 - btnReport.Width, 54);
            lblSub.Visible = false;   // „LAUNCHER“ unter dem Titel entfällt
            // Überschrift und Zurück-Pfeil senkrecht mittig auf Höhe von Sprache und Zahnrad
            int headMid = btnGear.Top + btnGear.Height / 2;
            lblTitle.Top = headMid - lblTitle.PreferredHeight / 2;
            lblBack.Top = headMid - lblBack.PreferredHeight / 2;
            stage.Bounds = pageSettings.Bounds = pageReadme.Bounds = pageAdvanced.Bounds = pageReport.Bounds = stageRect;
            bar.Height = 12;
            bar.Bounds = new Rectangle(21, stageRect.Bottom - 6, 920, 12);   // mittig auf der Unterkante des Bildes
            lblStatus.Bounds = new Rectangle(21, stageRect.Bottom + 12, 920, 26);
            Controls.AddRange(new Control[] { lblTitle, lblBack, lblSub, btnReport, btnDiscord, btnLang, btnGear, stage, pageSettings, pageReadme, pageAdvanced, pageReport, lblStatus, bar });

            bar.BringToFront();
            BuildSettingsPage();
            BuildReadmePage();
            BuildAdvancedPage();
            BuildReportPage();

            chkJarvis.Checked = settings.jarvis;
            chkLogFile.Checked = settings.logFile;
            chkConsole.Checked = settings.logConsole;
            ApplyTexts();

            chkJarvis.CheckedChanged += async (s, e) => { settings.jarvis = chkJarvis.Checked; settings.Save(); await CheckAsync(); };
            chkLogFile.CheckedChanged += (s, e) => { settings.logFile = chkLogFile.Checked; settings.Save(); };
            chkConsole.CheckedChanged += (s, e) => { settings.logConsole = chkConsole.Checked; settings.Save(); };
            MovingChanged += moving => stage.Paused = moving;
            stage.PlayClicked += (s, e) => OnPlayButton();
            stage.RefreshClicked += async (s, e) => await CheckAsync();
            stage.VersionClicked += async (s, e) => await ShowVersionMenuAsync();
            btnGear.Click += (s, e) => ShowPage(pageSettings.Visible || pageReadme.Visible || pageAdvanced.Visible || pageReport.Visible ? null : pageSettings);
            btnLang.Click += (s, e) => ShowLangMenu();
            btnDiscord.Click += (s, e) => OpenDiscord();
            btnReport.Click += (s, e) => ShowPage(pageReport.Visible ? null : pageReport);
            btnRepBug.Click += (s, e) => { repBug = true; UpdateReport(); };
            btnRepIdea.Click += (s, e) => { repBug = false; UpdateReport(); };
            btnRepShow.Click += async (s, e) => await PreviewReportAsync();
            btnRepSend.Click += async (s, e) => await SendReportAsync();
            // Auf Unterseiten: Überschrift + Pfeil = zurück (Pfeil leuchtet beim Drüberfahren)
            foreach (var c in new Control[] { lblTitle, lblBack })
            {
                c.Click += (s, e) => GoBack();
                c.MouseEnter += (s, e) => { if (lblBack.Visible) lblBack.ForeColor = Theme.OrangeHot; };
                c.MouseLeave += (s, e) => lblBack.ForeColor = Theme.OrangeDim;
            }
            lblVersions.Paint += (s, e) =>
                TextRenderer.DrawText(e.Graphics, lblVersions.Tag as string ?? "", lblVersions.Font, new Rectangle(0, 0, lblVersions.Width - 12, lblVersions.Height),
                                      lblVersions.ForeColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            lblVersions.Click += async (s, e) => { ShowPage(pageReadme); await LoadReadmeAsync(); };
            lblVersions.MouseEnter += (s, e) => { lblVersions.ForeColor = Theme.OrangeHot; lblVersions.BackColor = Theme.Hover; };
            lblVersions.MouseLeave += (s, e) => { lblVersions.ForeColor = Theme.Text; lblVersions.BackColor = Theme.Back; };
            btnLogs.Click += (s, e) => OpenFolder(Paths.Root);
            btnPosters.Click += (s, e) => OpenPosterFolder();
            btnGameOpen.Click += (s, e) => { if (gamePath != null) OpenFolder(gamePath); };
            btnGameChange.Click += async (s, e) => { if (AskGameFolder()) await CheckAsync(); };
            btnRemove.Click += (s, e) => RemoveMods();
            btnAdvanced.Click += (s, e) => { ShowPage(pageAdvanced); LoadAdvanced(); };
            btnAdvSave.Click += (s, e) => SaveAdvanced();
            btnAdvDefault.Click += (s, e) => { advList.CommitEdit(); foreach (var r in advRows) advList.Set(r, r.@default); AdvStatus(L.S("Standardwerte eingetragen. Mit „Speichern“ übernehmen.", "Defaults filled in. Press \"Save\" to apply."), Theme.Dim); };
            watch.Tick += (s, e) => WatchTick();

            Shown += async (s, e) =>
            {
                stage.SetSlides(ImageCache.Cached());
                stage.Caption = ImageCache.CachedText();
                WarnIfProtectedFolder();
                if (GameFiles.GameRunning()) { game = GameState.Running; bar.Value = 1; watch.Start(); }
                UpdatePlay();
                await StartupAsync();
            };
        }

        // ---------- Aufbau ----------

        private void BuildSettingsPage()
        {
            int w = pageSettings.Width;
            lblVersions.Bounds = new Rectangle(18, 18, w - 36, 56);
            chkConsole.Bounds = new Rectangle(20, 100, 420, 32);
            chkJarvis.Bounds = new Rectangle(20, 138, 420, 32);
            chkLogFile.Bounds = new Rectangle(20, 176, 420, 32);
            // Knöpfe untereinander mit demselben Zwischenraum wie die Kästchen (Kästchen 18 hoch, alle 38 Pixel = 20 Pixel Luft)
            const int gap = 20;
            int y = 176 + (32 - 18) / 2 + 18 + gap;
            foreach (var b in new[] { btnLogs, btnPosters, btnGameOpen, btnGameChange }) { b.Bounds = new Rectangle(18, y, 220, 34); y += 34 + gap; }
            lblGamePath.Bounds = new Rectangle(20, y - gap + 6, w - 40, 20);
            btnRemove.Location = new Point(Side, pageSettings.Height - btnRemove.Height - Bottom);
            btnAdvanced.Location = new Point(w - Side - btnAdvanced.Width, btnRemove.Top);
            lblLauncher.Location = new Point(w / 2 - 40, btnRemove.Top + 10);
            pageSettings.Controls.AddRange(new Control[] { btnAdvanced, lblVersions, chkConsole, chkJarvis, chkLogFile, btnLogs, btnPosters, btnGameOpen, btnGameChange, lblGamePath, btnRemove, lblLauncher });
        }

        private void BuildReadmePage()
        {
            readme.Bounds = new Rectangle(0, 0, pageReadme.Width, pageReadme.Height);
            pageReadme.Controls.Add(readme);
        }

        private void BuildAdvancedPage()
        {
            int w = pageAdvanced.Width, h = pageAdvanced.Height;
            lblAdvHint.Bounds = new Rectangle(18, 14, w - 36, 44);
            advList.Bounds = new Rectangle(18, 62, w - 36, h - 62 - Bottom - 34 - 12);
            btnAdvSave.Location = new Point(Side, h - Bottom - btnAdvSave.Height);
            btnAdvDefault.Location = new Point(w - Side - btnAdvDefault.Width, btnAdvSave.Top);
            pageAdvanced.Controls.AddRange(new Control[] { lblAdvHint, advList, btnAdvSave, btnAdvDefault });
        }

        private void BuildReportPage()
        {
            int w = pageReport.Width, h = pageReport.Height, inner = w - Side * 2, foot = h - Bottom - 34;
            btnRepBug.Location = new Point(Side, 18);
            btnRepIdea.Location = new Point(btnRepBug.Right + 12, 18);
            lblRepName.Bounds = new Rectangle(Side, 68, 190, 26);
            txtRepName.Bounds = new Rectangle(Side + 194, 68, 260, 26);
            lblRepText.Bounds = new Rectangle(Side, 102, inner, 24);
            chkRepLog.Bounds = new Rectangle(Side, foot - 12 - 38 - 30, inner, 30);
            lblRepHint.Bounds = new Rectangle(Side, chkRepLog.Bottom + 2, inner, 38);
            txtRepText.Bounds = new Rectangle(Side, 130, inner, chkRepLog.Top - 10 - 130);
            btnRepShow.Location = new Point(Side, foot);
            btnRepSend.Location = new Point(w - Side - btnRepSend.Width, foot);
            txtRepName.Text = settings.reportName ?? "";
            pageReport.Controls.AddRange(new Control[] { btnRepBug, btnRepIdea, lblRepName, txtRepName, lblRepText, txtRepText, chkRepLog, lblRepHint, btnRepShow, btnRepSend });
        }

        /// <summary>Meldungen der Advanced-Seite stehen unten in der Statuszeile (leerer Text lässt die Zeile, wie sie ist).</summary>
        private void AdvStatus(string text, Color c) { if (!string.IsNullOrEmpty(text)) SetStatus(text, c); }

        /// <summary>Liste aus lethalflow.launcher.json, Werte aus lethalflow.cfg.</summary>
        /// <summary>Beim Verlassen der Seite nur das offene Eingabefeld schließen (die Liste ist ein einziges, gezeichnetes Element).</summary>
        private void ClearAdvanced() => advList.CommitEdit();

        /// <summary>Liste aus lethalflow.launcher.json, Werte aus lethalflow.cfg.</summary>
        private void LoadAdvanced()
        {
            advRows.Clear();
            AdvStatus("", Theme.Dim);
            advExport = HostExport.Load();
            if (advExport == null || advExport.entries.Count == 0)
            {
                advList.ShowMessage(L.S("Hier stehen noch keine Einstellungen. Starte das Spiel einmal mit LethalFlow 1.2.3 oder neuer bis ins Hauptmenü, danach erscheinen hier alle Host-Einstellungen.",
                                        "No settings here yet. Start the game once with LethalFlow 1.2.3 or newer until the main menu, then all host settings appear here."));
                btnAdvSave.Enabled = btnAdvDefault.Enabled = false;
                return;
            }
            var cfg = new BepCfg(advExport.CfgPath);
            advRows.AddRange(advExport.entries);
            advList.SetEntries(advExport.entries, e => cfg.Get(e.section, e.key) ?? e.@default, e =>
            {
                string info = (e.Desc ?? "").Trim();
                string range = e.RangeText();
                return info + (info.Length > 0 ? "  " : "") + L.S("Standard: ", "Default: ") + Show(e, e.@default) + (range != null ? "  ·  " + L.S("Bereich: ", "Range: ") + range : "");
            });
            btnAdvSave.Enabled = btnAdvDefault.Enabled = true;
            if (!cfg.Exists) AdvStatus(L.S("lethalflow.cfg fehlt noch, wird beim Speichern angelegt.", "lethalflow.cfg is missing, it will be created on save."), Theme.Dim);
        }

        private static string Show(HostEntry e, string v) => e.type == "bool" ? (v == "true" ? L.S("an", "on") : L.S("aus", "off")) : string.IsNullOrEmpty(v) ? "–" : v;

        private void SaveAdvanced()
        {
            if (advExport == null) return;
            if (GameFiles.GameRunning() || game != GameState.Idle)
            {
                AdvStatus(L.S("Bitte zuerst Lethal Company schließen, dann speichern.", "Please close Lethal Company first, then save."), Theme.Red);
                return;
            }
            advList.CommitEdit();
            var values = new List<(HostEntry e, string v)>();
            foreach (var r in advRows)
            {
                string v = r.Normalize(advList.Get(r));
                if (v == null)
                {
                    advList.MarkInvalid(r);
                    AdvStatus(L.S($"Ungültiger Wert bei „{r.Label}“.", $"Invalid value for \"{r.Label}\".") + (r.RangeText() != null ? L.S(" Erlaubt: ", " Allowed: ") + r.RangeText() : ""), Theme.Red);
                    return;
                }
                values.Add((r, v));
            }
            try
            {
                var cfg = new BepCfg(advExport.CfgPath);
                int changed = 0;
                foreach (var (e, v) in values)
                {
                    if ((cfg.Get(e.section, e.key) ?? e.@default) == v) continue;   // fehlt und Standard = nichts zu tun
                    cfg.Set(e.section, e.key, v, e.type);
                    changed++;
                }
                if (changed > 0) cfg.Save();
                foreach (var (e, v) in values) advList.Set(e, v);
                Log.Info($"Advanced Settings: {changed} Wert(e) gespeichert.");
                AdvStatus(changed == 0 ? L.S("Nichts geändert.", "Nothing changed.")
                                       : L.S($"Gespeichert ({changed}). Gilt beim nächsten Spielstart, wenn du Host bist.", $"Saved ({changed}). Applies at the next game start when you host."), Theme.Green);
            }
            catch (Exception ex)
            {
                Log.Error("Advanced Settings speichern fehlgeschlagen", ex);
                AdvStatus(L.S("Speichern fehlgeschlagen: ", "Saving failed: ") + ex.Message, Theme.Red);
            }
        }

        private void ShowPage(Panel p)
        {
            pageSettings.Visible = p == pageSettings;
            pageReadme.Visible = p == pageReadme;
            pageAdvanced.Visible = p == pageAdvanced;
            pageReport.Visible = p == pageReport;
            btnReport.Active = p == pageReport;
            btnReport.Invalidate();
            if (p != pageAdvanced) ClearAdvanced();
            if (p != pageReport) RestoreStatus();
            Log.Info("Seite: " + (p == pageSettings ? "Einstellungen" : p == pageReadme ? "Was ist neu" : p == pageAdvanced ? "Advanced" : p == pageReport ? "Feedback" : "Spielen") + " | " + Resources());
            stage.Visible = p == null;
            btnGear.Active = p != null && p != pageReport;
            btnGear.Invalidate();
            if (p == pageSettings) UpdateSettingsTexts();
            if (p == pageReport) { UpdateReport(); txtRepText.Focus(); }
            UpdateHeader();
        }

        private void GoBack()
        {
            if (pageReadme.Visible || pageAdvanced.Visible) ShowPage(pageSettings);
            else if (pageSettings.Visible || pageReport.Visible) ShowPage(null);
        }

        /// <summary>Oben links: „LETHALFLOW“ auf der Startseite, sonst der Seitenname mit Zurück-Pfeil daneben.</summary>
        private void UpdateHeader()
        {
            bool sub = pageSettings.Visible || pageReadme.Visible || pageAdvanced.Visible || pageReport.Visible;
            lblTitle.Text = pageReport.Visible ? "FEEDBACK/REPORT" : pageAdvanced.Visible ? "ADVANCED SETTINGS" : pageReadme.Visible ? L.S("WAS IST NEU", "WHAT'S NEW") : pageSettings.Visible ? L.S("EINSTELLUNGEN", "SETTINGS") : "LETHALFLOW";
            lblTitle.Cursor = sub ? Cursors.Hand : Cursors.Default;
            lblBack.Visible = sub;
            lblBack.ForeColor = Theme.OrangeDim;
            // Pfeil links neben der Überschrift, Überschrift rückt dafür nach rechts
            lblBack.Left = 14;
            lblTitle.Left = sub ? lblBack.Left + lblBack.PreferredWidth + 2 : 18;
        }

        private void ApplyTexts()
        {
            stage.SetTexts(L.S("SPIELEN", "PLAY"), L.S("STOPPEN", "STOP"));
            btnLang.Text = L.En ? "EN" : "DE";
            chkConsole.Text = L.S("Konsolenfenster", "Console window");
            chkJarvis.Text = L.S("Jarvis-Sprachdateien laden", "Download Jarvis voice files");
            chkLogFile.Text = L.S("Log-Datei", "Log file");
            btnLogs.Text = L.S("Log-Ordner öffnen", "Open log folder");
            btnPosters.Text = L.S("Poster-Ordner öffnen", "Open poster folder");
            btnGameOpen.Text = L.S("Spiel-Ordner öffnen", "Open game folder");
            btnGameChange.Text = L.S("Spiel-Ordner ändern", "Change game folder");
            btnRemove.Text = L.S("Mods entfernen", "Remove mods");
            lblAdvHint.Text = L.S("Diese Einstellungen gelten nur, wenn du der Lobby-Host bist. Sie wirken beim nächsten Spielstart.",
                                  "These settings only apply when you are the lobby host. They take effect at the next game start.");
            btnAdvSave.Text = L.S("Speichern", "Save");
            btnAdvDefault.Text = L.S("Alle auf Standard", "Reset all to default");
            if (pageAdvanced.Visible) LoadAdvanced();
            UpdateReport();
            lblLauncher.Text = "Launcher " + Program.Version;
            UpdateSettingsTexts();
            UpdateHeader();
        }

        private void UpdateSettingsTexts()
        {
            lblGamePath.Text = gamePath != null ? L.S("Spiel-Ordner: ", "Game folder: ") + gamePath : L.S("Spiel-Ordner nicht gefunden.", "Game folder not found.");
            UpdateVersionTexts();
        }

        private bool Pinned => !string.IsNullOrWhiteSpace(settings.pinnedTag);

        private void UpdateVersionTexts()
        {
            string installed = Updater.LoadInstalled().version;
            // Links „Was ist neu ›“, rechtsbündig die Versionen (siehe Paint-Handler)
            lblVersions.Text = L.S("Was ist neu  ›", "What's new  ›");
            lblVersions.Tag = $"{L.S("Installiert", "Installed")}: {installed ?? "–"}  ·  " +
                              (Pinned ? $"{L.S("Festgehalten", "Pinned")}: {latestVersion ?? settings.pinnedTag}" : $"{L.S("Neueste", "Latest")}: {latestVersion ?? "?"}");
            lblVersions.Invalidate();
            string v = latestVersion ?? installed ?? "?";
            stage.VersionText = Pinned ? $"Version {v}  ·  {L.S("fest", "pinned")}" : $"Version {v}  ·  {L.S("neueste", "latest")}";
        }

        // ---------- Start ----------

        private async Task StartupAsync()
        {
            if (!ResolveGameFolder())
            {
                SetStatus(L.S("Spiel-Ordner nicht gefunden. Bitte im Zahnrad unter „Spiel-Ordner ändern“ auswählen.", "Game folder not found. Please choose it in the settings (gear) with \"Change game folder\"."), Theme.Red);
                return;
            }
            await CheckAsync();
        }

        /// <summary>In geschützten Ordnern (z. B. C:\Programme) kann sich der Launcher nicht selbst aktualisieren.</summary>
        private void WarnIfProtectedFolder()
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            try
            {
                string probe = Path.Combine(dir, ".lethalflow-schreibtest");
                File.WriteAllText(probe, "");
                File.Delete(probe);
            }
            catch
            {
                Log.Warn("Launcher liegt in einem schreibgeschützten Ordner: " + dir);
                ChoiceDialog.Show(this,
                    L.S($"Der Launcher liegt in einem geschützten Ordner:\n{dir}\n\nDort kann er sich nicht selbst aktualisieren. Bitte die Datei LethalFlowLauncher.exe zum Beispiel auf den Desktop oder in den Ordner Downloads verschieben und von dort starten.",
                        $"The launcher is in a protected folder:\n{dir}\n\nIt cannot update itself there. Please move LethalFlowLauncher.exe to e.g. your Desktop or Downloads folder and start it from there."),
                    "OK", null);
            }
        }

        // ---------- Spiel-Ordner ----------

        private bool ResolveGameFolder()
        {
            if (SteamLocator.IsGameDir(settings.gamePath)) gamePath = settings.gamePath;
            else gamePath = SteamLocator.FindGame();
            if (gamePath == null && !AskGameFolder()) return false;
            UpdateSettingsTexts();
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
                        UpdateSettingsTexts();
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
            if (game != GameState.Idle || GameFiles.GameRunning())
            {
                checkAfterGame = true;
                SetStatus(L.S("Lethal Company läuft. Updates werden geprüft, sobald das Spiel beendet ist.", "Lethal Company is running. Updates are checked once the game is closed."));
                return;
            }
            busy = true;
            canPlay = false;
            SetButtons(false);
            cts = new CancellationTokenSource();
            var updater = new Updater(settings, gamePath);
            try
            {
                SetStatus(L.S("Prüfe auf Updates ...", "Checking for updates ..."));
                bar.Value = -1;
                string withdrawn = await CheckPinnedStillActiveAsync();
                var manifest = await updater.FetchManifestAsync(cts.Token);
                latestVersion = manifest.version;
                if (!Pinned) RememberReportKey(manifest.reportKey);   // festgehaltene ältere Versionen kennen nur einen alten oder keinen Kanal
                bar.Value = 0;
                UpdateVersionTexts();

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
                    var progress = new Progress<Progress>(p => { SetStatus(p.Text); bar.Value = p.Fraction; });
                    await updater.ApplyAsync(plan, progress, cts.Token);
                }
                UpdateVersionTexts();
                bar.Value = 0;
                if (Pinned)
                    SetStatus(L.S($"Ältere Version {manifest.version} festgehalten. Neue Updates kommen erst wieder mit „Version“ → „Neueste“.",
                                  $"Older version {manifest.version} is pinned. New updates resume with \"Version\" → \"Latest\"."), Theme.Orange);
                else
                    SetStatus(L.S("Alles aktuell. Viel Spaß!", "Everything is up to date. Have fun!"), Theme.Green);
                canPlay = true;
                ConfigValues.Apply(manifest.configValues);
                _ = SyncImagesAsync(manifest);
                if (withdrawn != null)
                {
                    SetStatus(L.S($"Die Version {withdrawn} wurde zurückgezogen. Du spielst jetzt wieder die neueste ({manifest.version}).",
                                  $"Version {withdrawn} was withdrawn. You are back on the latest ({manifest.version})."), Theme.Orange);
                    BeginInvoke(new Action(() => ChoiceDialog.Show(this,
                        L.S($"Die festgehaltene Version {withdrawn} wurde zurückgezogen.\n\nDer Launcher hat dich deshalb wieder auf die neueste Version ({manifest.version}) gestellt.",
                            $"The pinned version {withdrawn} was withdrawn.\n\nThe launcher has therefore switched you back to the latest version ({manifest.version})."), "OK", null)));
                }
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

        /// <summary>Festgehaltene Version zurückgezogen oder gelöscht? Dann zurück auf „Neueste“. Rückgabe: der alte Tag, sonst null.
        /// Ohne Internet oder bei GitHub-Fehlern bleibt alles, wie es ist.</summary>
        private async Task<string> CheckPinnedStillActiveAsync()
        {
            if (!Pinned || Program.ManifestOverride != null || !string.IsNullOrWhiteSpace(settings.manifestUrl)) return null;
            string tag = settings.pinnedTag;
            try
            {
                using (var c = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                {
                    var r = await Releases.GetByTagAsync(Updater.Http, tag, c.Token);
                    if (r != null && r.IsActive) return null;
                }
            }
            catch (Exception ex) { Log.Warn("Status der festgehaltenen Version nicht prüfbar: " + ex.Message); return null; }
            Log.Info($"Festgehaltene Version {tag} wurde zurückgezogen, stelle auf Neueste.");
            settings.pinnedTag = null;
            settings.Save();
            releaseCache = null;
            return tag;
        }

        private async Task SyncImagesAsync(ReleaseManifest m)
        {
            try
            {
                ImageCache.SaveText(m.imageText);
                var files = await ImageCache.SyncAsync(m.images, Updater.Http, CancellationToken.None);
                if (!IsDisposed) BeginInvoke(new Action(() => { stage.SetSlides(files); stage.Caption = m.imageText; }));
            }
            catch (Exception ex) { Log.Warn("Bilder: " + ex.Message); }
        }

        /// <summary>Fehlerdialog mit „Erneut versuchen“ und „Mit vorhandenem Stand spielen“ (offline spielen ist erlaubt).</summary>
        private void OfferOffline(string message)
        {
            bool offline = CanPlayOffline();
            SetStatus(offline ? L.S("Update nicht möglich. Du kannst mit dem vorhandenen Stand spielen.", "Update not possible. You can play with the installed version.")
                              : L.S("Update nicht möglich, noch nichts installiert.", "Update not possible, nothing installed yet."), Theme.Red);
            var choice = ChoiceDialog.Show(this,
                message + (offline ? "" : "\n\n" + L.S("Es ist noch kein Stand installiert, darum geht Spielen erst nach einem erfolgreichen Update.",
                                                       "Nothing is installed yet, so you can only play after a successful update.")),
                L.S("Erneut versuchen", "Try again"), offline ? L.S("Mit vorhandenem Stand spielen", "Play with installed version") : null);
            canPlay = offline;
            if (choice == 1) BeginInvoke(new Action(async () => await CheckAsync()));
            else if (choice == 2) BeginInvoke(new Action(Play));
        }

        private bool CanPlayOffline()
        {
            var inst = Updater.LoadInstalled();
            return inst.packages.Count > 0 && File.Exists(Paths.Preloader) && gamePath != null && File.Exists(Path.Combine(gamePath, "winhttp.dll"));
        }

        // ---------- Versionen ----------

        private async Task ShowVersionMenuAsync()
        {
            if (busy) return;
            if (releaseCache == null || DateTime.UtcNow - releaseCacheAt > TimeSpan.FromMinutes(5))
            {
                stage.VersionEnabled = false;
                SetStatus(L.S("Lade Versionen ...", "Loading versions ..."));
                try
                {
                    releaseCache = (await Updater.ListReleasesAsync(CancellationToken.None)).Where(r => r.IsActive).ToList();
                    releaseCacheAt = DateTime.UtcNow;
                    SetStatus("");
                }
                catch (Exception ex)
                {
                    Log.Warn("Versionsliste: " + ex.Message);
                    SetStatus(ex is OfflineException ? L.S("Keine Verbindung zum Internet.", "No internet connection.") : L.S("Versionsliste nicht abrufbar: ", "Cannot load the version list: ") + ex.Message, Theme.Red);
                    return;
                }
                finally { UpdatePlay(); }
            }

            var menu = DarkMenu.Create();
            var newest = new ToolStripMenuItem(L.S("Neueste (automatisch)", "Latest (automatic)")) { Checked = !Pinned };
            newest.Click += async (s, e) => await PinAsync(null);
            menu.Items.Add(newest);
            if (releaseCache.Count > 0) menu.Items.Add(new ToolStripSeparator());
            foreach (var r in releaseCache)
            {
                string tag = r.tag_name;
                var item = new ToolStripMenuItem($"{r.CleanName}   ·   " + (L.En ? r.When.ToString("MM/dd/yyyy h:mm tt", System.Globalization.CultureInfo.GetCultureInfo("en-US")) : r.When.ToString("dd.MM.yyyy HH:mm"))) { Checked = Pinned && tag == settings.pinnedTag };
                item.Click += async (s, e) => await PinAsync(tag);
                menu.Items.Add(item);
            }
            if (Pinned && !releaseCache.Any(r => r.tag_name == settings.pinnedTag))
                menu.Items.Add(new ToolStripMenuItem(settings.pinnedTag + L.S("  (nicht mehr in der Liste)", "  (no longer listed)")) { Checked = true, Enabled = false });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(L.S("In einer Lobby brauchen alle dieselbe Version.", "Everyone in a lobby needs the same version.")) { Enabled = false });
            var vr = stage.VersionRect;
            menu.Show(stage, new Point(vr.Right, vr.Top - 4), ToolStripDropDownDirection.AboveLeft);
        }

        private async Task PinAsync(string tag)
        {
            if (string.Equals(tag, settings.pinnedTag, StringComparison.Ordinal)) return;
            settings.pinnedTag = tag;
            settings.Save();
            Log.Info(tag == null ? "Version: wieder immer die neueste." : "Version festgehalten: " + tag);
            latestVersion = null;
            UpdateVersionTexts();
            await CheckAsync();
        }

        private void ShowLangMenu()
        {
            var menu = DarkMenu.Create();
            menu.ShowImageMargin = false;
            var other = new ToolStripMenuItem(L.En ? "DE   Deutsch" : "EN   English");
            other.Click += (s, e) => { L.En = !L.En; settings.lang = L.En ? "en" : "de"; settings.Save(); GameLanguage.Sync(L.En, false); ApplyTexts(); lblStatus.Text = L.En ? statusTexts.en : statusTexts.de; };
            menu.Items.Add(other);
            menu.Show(btnLang, new Point(0, btnLang.Height + 2));
        }

        // ---------- Spielen / Stoppen ----------

        private void OnPlayButton()
        {
            if (game == GameState.Idle) Play();
            else StopGame();
        }

        private void Play()
        {
            try
            {
                if (GameFiles.GameRunning()) { game = GameState.Running; watch.Start(); UpdatePlay(); return; }
                GameFiles.Launch(gamePath, settings);
                game = GameState.Starting;
                phase = 0;
                launchAt = phaseAt = DateTime.UtcNow;
                bar.Value = 0.02;
                SetStatus(L.S("Spiel wird über Steam gestartet ...", "Starting the game through Steam ..."));
                watch.Start();
                UpdatePlay();
            }
            catch (Exception ex)
            {
                Log.Error("Spielstart fehlgeschlagen", ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StopGame()
        {
            var choice = ChoiceDialog.Show(this,
                L.S("Lethal Company beenden?\n\nNicht gespeicherter Fortschritt der laufenden Runde geht dabei verloren.",
                    "Close Lethal Company?\n\nUnsaved progress of the current round will be lost."),
                L.S("Spiel beenden", "Close game"), L.S("Weiterspielen", "Keep playing"));
            if (choice != 1) return;
            SetStatus(L.S("Spiel wird beendet ...", "Closing the game ..."));
            Log.Info("Spiel wird über den Launcher beendet.");
            Task.Run(() =>
            {
                foreach (var p in Process.GetProcessesByName("Lethal Company"))
                    using (p)
                    {
                        try
                        {
                            p.CloseMainWindow();
                            if (!p.WaitForExit(5000)) p.Kill();
                        }
                        catch (Exception ex) { Log.Warn("Beenden: " + ex.Message); }
                    }
            });
        }

        /// <summary>Fortschritt beim Start: Steam → Spielprozess → Fenster → BepInEx fertig. Die Leiste kriecht in jeder Stufe weiter, damit man sieht, dass etwas passiert.</summary>
        private void WatchTick()
        {
            watchTicks++;
            if (game == GameState.Running && watchTicks % 8 != 0) return;   // im Spiel nur alle 2 s nachsehen

            bool running; IntPtr window = IntPtr.Zero;
            var procs = Process.GetProcessesByName("Lethal Company");
            running = procs.Length > 0;
            try { if (running) window = procs[0].MainWindowHandle; } catch { }
            foreach (var p in procs) p.Dispose();
            var now = DateTime.UtcNow;

            if (game == GameState.Starting)
            {
                if (phase == 0 && running) { phase = 1; phaseAt = now; SetStatus(L.S("Spiel startet ...", "Game is starting ...")); }
                if (phase == 1 && window != IntPtr.Zero) { phase = 2; phaseAt = now; SetStatus(L.S("Mods werden geladen ...", "Loading mods ...")); }
                if (phase == 0 && now - launchAt > TimeSpan.FromSeconds(90))
                {
                    GameEnded(L.S("Das Spiel ist nicht gestartet. Läuft Steam und bist du angemeldet?", "The game did not start. Is Steam running and are you logged in?"), Theme.Red);
                    return;
                }
                if (phase >= 1 && !running && now - phaseAt > TimeSpan.FromSeconds(3))
                {
                    GameEnded(L.S("Das Spiel wurde beim Start beendet. Details im Log-Ordner.", "The game closed while starting. Details are in the log folder."), Theme.Red);
                    return;
                }
                double dt = (now - phaseAt).TotalSeconds;
                bool done = phase == 2 && (ChainloaderDone() || (!settings.logFile && dt > 25) || dt > 90);
                if (done)
                {
                    game = GameState.Running;
                    bar.Value = 1;
                    SetStatus(L.S("Spiel läuft. Viel Spaß!", "Game is running. Have fun!"), Theme.Green);
                    UpdatePlay();
                    return;
                }
                double[] from = { 0.02, 0.25, 0.55 }, to = { 0.25, 0.55, 0.97 }, tau = { 6, 6, 14 };
                double v = from[phase] + (to[phase] - from[phase]) * (1 - Math.Exp(-dt / tau[phase]));
                if (v > bar.Value) bar.Value = v;
            }
            else if (game == GameState.Running && !running)
                GameEnded(L.S("Spiel beendet.", "Game closed."), Theme.Text);
        }

        private void GameEnded(string status, Color c)
        {
            game = GameState.Idle;
            watch.Stop();
            bar.Value = 0;
            SetStatus(status, c);
            UpdatePlay();
            if (checkAfterGame) { checkAfterGame = false; BeginInvoke(new Action(async () => await CheckAsync())); }
        }

        /// <summary>BepInEx schreibt „Chainloader startup complete“ ins LogOutput.log, wenn alle Mods geladen sind.</summary>
        private bool ChainloaderDone()
        {
            try
            {
                string log = Path.Combine(Paths.BepInExLogDir, "LogOutput.log");
                var fi = new FileInfo(log);
                if (!fi.Exists || fi.LastWriteTimeUtc < launchAt) return false;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, fs.Length - 256 * 1024);
                    fs.Seek(start, SeekOrigin.Begin);
                    var buf = new byte[fs.Length - start];
                    int n = fs.Read(buf, 0, buf.Length);
                    return Encoding.UTF8.GetString(buf, 0, n).Contains("Chainloader startup complete");
                }
            }
            catch { return false; }
        }

        // ---------- Einstellungen: Aktionen ----------

        private async Task LoadReadmeAsync()
        {
            try { if (File.Exists(ReadmeCache)) readme.Markdown = File.ReadAllText(ReadmeCache); } catch { }
            if (string.IsNullOrEmpty(readme.Markdown)) readme.Markdown = L.S("Lade ...", "Loading ...");
            try
            {
                using (var c = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                using (var r = await Updater.Http.GetAsync(ReadmeUrl, c.Token))
                {
                    r.EnsureSuccessStatusCode();
                    string text = await r.Content.ReadAsStringAsync();
                    if (text != readme.Markdown) readme.Markdown = text;
                    Directory.CreateDirectory(Paths.Root);
                    File.WriteAllText(ReadmeCache, text, new UTF8Encoding(false));
                }
            }
            catch (Exception ex)
            {
                Log.Warn("README nicht geladen: " + ex.Message);
                if (!File.Exists(ReadmeCache)) readme.Markdown = L.S("Konnte „Was ist neu“ nicht laden. Bitte später erneut versuchen.", "Could not load \"What's new\". Please try again later.");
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
                canPlay = false;
                UpdateSettingsTexts();
                UpdatePlay();
                SetStatus(L.S("Mods entfernt. Mit dem Aktualisieren-Knopf wird alles wieder installiert.", "Mods removed. The refresh button installs everything again."), Theme.Red);
            }
            catch (Exception ex)
            {
                Log.Error("Mods entfernen fehlgeschlagen", ex);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- Feedback/Report ----------

        private void UpdateReport()
        {
            foreach (var (b, on) in new[] { (btnRepBug, repBug), (btnRepIdea, !repBug) })
            {
                b.BackColor = on ? Theme.Orange : Theme.Panel;
                b.ForeColor = on ? Theme.Back : Theme.Orange;
                b.FlatAppearance.MouseOverBackColor = on ? Theme.OrangeHot : Theme.Hover;
            }
            btnRepBug.Text = L.S("Fehler melden", "Report a bug");
            btnRepIdea.Text = L.S("Vorschlag", "Suggestion");
            lblRepName.Text = L.S("Dein Name (freiwillig):", "Your name (optional):");
            lblRepText.Text = repBug ? L.S("Was ist passiert, und was hast du kurz davor gemacht?", "What happened, and what did you do right before?")
                                     : L.S("Was sollen wir besser machen oder einbauen?", "What should we improve or add?");
            chkRepLog.Visible = repBug;
            chkRepLog.Text = L.S("Spiel-Log, Launcher-Log und Versionen mitschicken", "Attach game log, launcher log and versions");
            lblRepHint.Text = repBug
                ? L.S("Geht direkt in unseren Discord-Kanal. Dein Windows-Name wird aus den Logs entfernt, Spielernamen können darin stehen. Am besten gleich nach dem Fehler senden, der nächste Spielstart überschreibt das Spiel-Log.",
                      "Goes straight to our Discord channel. Your Windows name is removed from the logs, player names may appear in them. Best sent right after the bug, the next game start overwrites the game log.")
                : L.S("Geht direkt in unseren Discord-Kanal. Es werden nur dein Text, dein Name und die Versionen gesendet.",
                      "Goes straight to our Discord channel. Only your text, your name and the versions are sent.");
            btnRepShow.Text = L.S("Ansehen, was gesendet wird", "See what will be sent");
            btnRepSend.Text = repSending ? L.S("Wird gesendet ...", "Sending ...") : L.S("Senden", "Send");
            btnRepSend.Enabled = btnRepShow.Enabled = !repSending;
        }

        private void RememberReportKey(string key)
        {
            if (settings.reportKey == key) return;
            settings.reportKey = key;
            settings.Save();
        }

        /// <summary>Kanal aus dem neuesten Release holen (wenn noch keiner bekannt ist oder der bekannte nicht mehr gilt).</summary>
        private async Task RefreshReportKeyAsync(CancellationToken ct)
        {
            using (var r = await Updater.Http.GetAsync(Program.ManifestOverride ?? Updater.DefaultManifestUrl, ct))
            {
                r.EnsureSuccessStatusCode();
                RememberReportKey(ReleaseManifest.Parse(await r.Content.ReadAsStringAsync()).reportKey);
            }
        }

        private async Task PreviewReportAsync()
        {
            if (repSending) return;
            bool logs = repBug && chkRepLog.Checked;
            string msg = Feedback.Message(repBug, txtRepName.Text, txtRepText.Text, settings);
            try
            {
                OpenFolder(await Task.Run(() => Feedback.WritePreview(logs ? Feedback.Collect(settings) : null, msg)));
                RepStatus(L.S("Im Ordner liegt genau das, was gesendet wird.", "The folder shows exactly what will be sent."));
            }
            catch (Exception ex)
            {
                Log.Error("Feedback-Vorschau fehlgeschlagen", ex);
                RepStatus(L.S("Vorschau nicht möglich: ", "Preview not possible: ") + ex.Message, Theme.Red);
            }
        }

        private async Task SendReportAsync()
        {
            if (repSending) return;
            if (txtRepText.Text.Trim().Length < 5)
            {
                RepStatus(L.S("Bitte zuerst kurz beschreiben, worum es geht.", "Please describe briefly what it is about first."), Theme.Red);
                txtRepText.Focus();
                return;
            }
            if (DateTime.UtcNow - repSentAt < TimeSpan.FromSeconds(30))
            {
                RepStatus(L.S("Gerade erst gesendet. Bitte kurz warten.", "Just sent one. Please wait a moment."), Theme.Orange);
                return;
            }
            repSending = true;
            UpdateReport();
            RepStatus(L.S("Wird gesendet ...", "Sending ..."));
            bool bug = repBug, logs = repBug && chkRepLog.Checked;
            try
            {
                string name = txtRepName.Text.Trim();
                if (name != (settings.reportName ?? "")) { settings.reportName = name; settings.Save(); }
                string msg = Feedback.Message(bug, name, txtRepText.Text, settings);
                byte[] zip = logs ? await Task.Run(() => Feedback.Zip(Feedback.Collect(settings))) : null;
                string file = "report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip";
                var result = SendResult.KeyInvalid;
                using (var c = new CancellationTokenSource(TimeSpan.FromSeconds(90)))
                {
                    var hook = Webhook.Unpack(settings.reportKey);
                    if (hook != null) result = await Webhook.SendAsync(Updater.Http, hook, msg, file, zip, c.Token);
                    if (result == SendResult.KeyInvalid)
                    {
                        await RefreshReportKeyAsync(c.Token);
                        var fresh = Webhook.Unpack(settings.reportKey);
                        if (fresh != null && fresh != hook) result = await Webhook.SendAsync(Updater.Http, fresh, msg, file, zip, c.Token);
                    }
                }
                Log.Info($"Feedback ({(bug ? "Fehler" : "Vorschlag")}, Anhang {(zip?.Length ?? 0) / 1024} KB): {result}");
                switch (result)
                {
                    case SendResult.Ok:
                        repSentAt = DateTime.UtcNow;
                        txtRepText.Clear();
                        Feedback.DeletePreview();
                        RepStatus(L.S("Danke! Deine Nachricht ist angekommen.", "Thank you! Your message has arrived."), Theme.Green);
                        break;
                    case SendResult.TooMany: RepStatus(L.S("Gerade kommen zu viele Meldungen an. Bitte in einer Minute noch einmal senden.", "Too many reports right now. Please try again in a minute."), Theme.Red); break;
                    case SendResult.TooLarge: RepStatus(L.S("Das Log ist zu groß. Bitte ohne Log senden und den Log-Ordner von Hand schicken.", "The log is too large. Please send without it and share the log folder manually."), Theme.Red); break;
                    case SendResult.KeyInvalid: RepStatus(L.S("Der Feedback-Kanal ist gerade nicht eingerichtet. Bitte melde dich direkt auf Discord.", "The feedback channel is not set up right now. Please tell us directly on Discord."), Theme.Red); break;
                    default: RepStatus(L.S("Discord hat die Nachricht nicht angenommen. Bitte später noch einmal senden.", "Discord did not accept the message. Please try again later."), Theme.Red); break;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Feedback nicht gesendet: " + ex.GetBaseException().Message);
                RepStatus(L.S("Nicht gesendet, dein Text bleibt stehen. Bitte Internet prüfen und noch einmal versuchen.", "Not sent, your text is kept. Please check your internet connection and try again."), Theme.Red);
            }
            finally { repSending = false; UpdateReport(); }
        }

        private void OpenDiscord()
        {
            try { Process.Start(new ProcessStartInfo(DiscordUrl) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                Log.Error("Browser für Discord nicht geöffnet", ex);
                SetStatus(L.S("Browser ließ sich nicht öffnen. Discord: ", "Could not open the browser. Discord: ") + DiscordUrl, Theme.Red);
            }
        }

        /// <summary>Bilder für die Schiffsposter. LethalFlow liest denselben Ordner (src/Modules/Gameplay/Posters.cs).</summary>
        private void OpenPosterFolder()
        {
            string dir = Path.Combine(Paths.Root, "poster");
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, L.S("ANLEITUNG.txt", "HOW-TO.txt")), L.S(
                    "Poster im Schiff\r\n\r\nLege hier Bilder als PNG oder JPG hinein. Bei jedem Spielstart hängt LethalFlow bis zu fünf davon zufällig im Schiff auf.\r\n\r\n" +
                    "- Es zählen immer die Bilder des Hosts. Alle in der Lobby sehen sie, auch Fremde. Lege also nur Bilder hinein, die jeder sehen darf.\r\n" +
                    "- Drei Plätze sind Hochformat, zwei etwas breiter als hoch. LethalFlow sucht passende Plätze und schneidet die Ränder etwas zu.\r\n" +
                    "- Beim ersten Spielstart legt LethalFlow ein paar Startposter dazu. Du kannst sie löschen.\r\n" +
                    "- Ist kein Bild im Ordner, bleiben die normalen Poster des Spiels.\r\n",
                    "Posters in the ship\r\n\r\nPut PNG or JPG images in here. At every game start LethalFlow randomly hangs up to five of them in the ship.\r\n\r\n" +
                    "- The host's images always count. Everyone in the lobby sees them, strangers too. Only add images that anyone may see.\r\n" +
                    "- Three places are portrait, two are slightly wider than tall. LethalFlow picks fitting places and trims the edges a little.\r\n" +
                    "- At the first game start LethalFlow adds a few starter posters. You can delete them.\r\n" +
                    "- With no image in the folder, the normal posters of the game stay.\r\n"), new UTF8Encoding(true));
                OpenFolder(dir);
                SetStatus(L.S("PNG oder JPG in den Ordner legen. Die Bilder des Hosts hängen beim nächsten Spielstart im Schiff.",
                              "Put PNG or JPG files into the folder. The host's images hang in the ship at the next game start."));
            }
            catch (Exception ex)
            {
                Log.Error("Poster-Ordner nicht geöffnet", ex);
                SetStatus(L.S("Poster-Ordner ließ sich nicht öffnen: ", "Could not open the poster folder: ") + ex.Message, Theme.Red);
            }
        }

        private static void OpenFolder(string dir)
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
        }

        // ---------- Anzeige ----------

        private (string de, string en) statusTexts = ("", "");
        private (string de, string en, Color color)? beforeReport;   // was vor einer Meldung der Feedback-Seite dort stand

        /// <summary>Meldung der Feedback-Seite: verschwindet beim Verlassen der Seite wieder.</summary>
        private void RepStatus(string text, Color? color = null)
        {
            var before = beforeReport ?? (statusTexts.de, statusTexts.en, lblStatus.ForeColor);
            SetStatus(text, color);
            if (pageReport.Visible) beforeReport = before;
        }

        private void RestoreStatus()
        {
            if (!(beforeReport is var (de, en, color))) return;
            beforeReport = null;
            statusTexts = (de, en);
            lblStatus.Text = L.En ? en : de;
            lblStatus.ForeColor = color;
        }

        private void SetStatus(string text, Color? color = null)
        {
            beforeReport = null;
            // Beide Sprachen merken, damit ein Sprachwechsel auch die stehende Meldung umstellt
            statusTexts = text != null && text == (L.En ? L.Last.en : L.Last.de) ? L.Last : (text, text);
            lblStatus.Text = text;
            lblStatus.ForeColor = color ?? Theme.Text;
        }

        private void UpdatePlay()
        {
            stage.Play = game == GameState.Running ? Stage.PlayState.Running
                       : game == GameState.Starting ? Stage.PlayState.Starting
                       : canPlay && !busy ? Stage.PlayState.Play : Stage.PlayState.Disabled;
            bool idle = !busy && game == GameState.Idle;
            stage.VersionEnabled = idle;
            stage.RefreshEnabled = idle;
            chkJarvis.Enabled = idle;
            btnGameChange.Enabled = idle;
            btnRemove.Enabled = idle && (Updater.LoadInstalled().packages.Count > 0 || Directory.Exists(GameFiles.BackupDir));
        }

        private void SetButtons(bool on)
        {
            stage.RefreshBusy = !on;
            UpdatePlay();
        }

        protected override void Dispose(bool disposing) { if (disposing) watch.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Dialog im Launcher-Stil mit bis zu zwei eigenen Knöpfen. Rückgabe 1, 2 oder 0 (geschlossen).</summary>
    internal static class ChoiceDialog
    {
        public static int Show(IWin32Window owner, string message, string first, string second)
        {
            using (var f = new DarkForm { Text = "LethalFlow Launcher", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(540, 250), ShowInTaskbar = false })
            {
                var lbl = new Label { Text = message, Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 8), ForeColor = Theme.Text, Font = Theme.Ui(10f) };
                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10, 8, 10, 8) };
                int result = 0;
                if (second != null)
                {
                    var b2 = Theme.Btn(second, 230);
                    b2.Click += (s, e) => { result = 2; f.Close(); };
                    row.Controls.Add(b2);
                }
                var b1 = Theme.Btn(first, 170);
                b1.Click += (s, e) => { result = 1; f.Close(); };
                row.Controls.Add(b1);
                f.Controls.Add(lbl);
                f.Controls.Add(row);
                lbl.BringToFront();
                f.AcceptButton = b1;
                f.ShowDialog(owner);
                return result;
            }
        }
    }
}

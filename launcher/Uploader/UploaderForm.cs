// Upload-Werkzeug für den Mod-Verantwortlichen: neue LethalFlow-ZIP reinziehen, "Veröffentlichen" klicken.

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
    internal static class UploaderProgram
    {
        [STAThread]
        private static void Main()
        {
            Log.FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LethalFlow-Upload", "upload.log");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new UploaderForm());
        }
    }

    public sealed class UploaderForm : Form
    {
        private static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        private string LibsDir => Path.Combine(Home, "bibliotheken");
        private string ImagesDir => Path.Combine(Home, "bilder");
        private string ImageTextFile => Path.Combine(Home, "bildtext.txt");

        private readonly TextBox txtZip = new TextBox { Dock = DockStyle.Fill, AllowDrop = true };
        private readonly TextBox txtImageText = new TextBox { Dock = DockStyle.Fill };
        private readonly TextBox txtNotes = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox chkTest = new CheckBox { Text = "Test-Release (Freunde bekommen es nicht, nur Launcher mit Test-Adresse)", AutoSize = true, Checked = true };
        private readonly TextBox txtLog = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f) };
        private readonly Button btnPublish = new Button { Text = "Veröffentlichen", Width = 140, Height = 34, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        private readonly Button btnToken = new Button { Text = "GitHub-Schlüssel ...", Width = 140, Height = 34 };
        private readonly Button btnLibs = new Button { Text = "Bibliotheken-Ordner", Width = 140, Height = 34 };
        private readonly Button btnWithdraw = new Button { Text = "Zurückziehen ...", Width = 140, Height = 34 };
        private readonly Button btnStats = new Button { Text = "Statistik", Width = 100, Height = 34 };
        private readonly Button btnImages = new Button { Text = "Bilder-Ordner", Width = 120, Height = 34 };
        private readonly Button btnHook = new Button { Text = "Feedback-Kanal ...", Width = 140, Height = 34 };
        private bool busy;

        public UploaderForm()
        {
            Text = "LethalFlow Upload-Werkzeug";
            ClientSize = new Size(1000, 590);
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, Padding = new Padding(10) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(new Label { Text = "LethalFlow-ZIP:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            grid.Controls.Add(txtZip, 1, 0);
            grid.Controls.Add(new Label { Text = "Was ist neu:", AutoSize = true }, 0, 1);
            grid.Controls.Add(txtNotes, 1, 1);
            grid.Controls.Add(new Label { Text = "Text auf Bildern:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
            grid.Controls.Add(txtImageText, 1, 2);
            grid.Controls.Add(chkTest, 1, 3);
            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            row.Controls.AddRange(new Control[] { btnPublish, btnWithdraw, btnStats, btnToken, btnHook, btnLibs, btnImages });
            grid.Controls.Add(row, 0, 4);
            grid.SetColumnSpan(row, 2);
            grid.Controls.Add(txtLog, 0, 5);
            grid.SetColumnSpan(txtLog, 2);
            Controls.Add(grid);
            // Bildtext bleibt gespeichert, bis er geändert wird (leer = kein Text im Launcher)
            try { if (File.Exists(ImageTextFile)) txtImageText.Text = File.ReadAllText(ImageTextFile).Trim(); } catch { }
            txtImageText.TextChanged += (s, e) => { try { File.WriteAllText(ImageTextFile, txtImageText.Text); } catch { } };

            DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => txtZip.Text = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ?? txtZip.Text;
            txtZip.DragEnter += (s, e) => e.Effect = DragDropEffects.Copy;
            txtZip.DragDrop += (s, e) => txtZip.Text = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault() ?? txtZip.Text;
            Log.Line += line => { if (IsHandleCreated) BeginInvoke(new Action(() => txtLog.AppendText(line + Environment.NewLine))); };

            btnToken.Click += (s, e) => AskToken();
            btnHook.Click += async (s, e) => await AskHookAsync();
            btnLibs.Click += (s, e) => { Directory.CreateDirectory(LibsDir); Process.Start("explorer.exe", "\"" + LibsDir + "\""); };
            btnImages.Click += (s, e) => { Directory.CreateDirectory(ImagesDir); Process.Start("explorer.exe", "\"" + ImagesDir + "\""); };
            btnPublish.Click += async (s, e) => await PublishAsync();
            btnWithdraw.Click += async (s, e) => await WithdrawAsync();
            btnStats.Click += async (s, e) => await StatsAsync();
            Shown += async (s, e) => await CheckLibrariesAsync();
        }

        /// <summary>Wie oft wurde was heruntergeladen? GitHub zählt jeden Download mit, ein eigener Server ist dafür nicht nötig.</summary>
        private async Task StatsAsync()
        {
            if (busy) return;
            busy = true;
            btnStats.Enabled = false;
            try
            {
                string token = GitHub.LoadToken();
                var list = token != null ? await new GitHub(token).ListReleasesAsync(CancellationToken.None)
                                         : await Releases.FetchAsync(new System.Net.Http.HttpClient(), CancellationToken.None);
                Log.Info("");
                Log.Info("STATISTIK (Downloads laut GitHub, neueste zuerst)");
                Log.Info("  Starts = Launcher-Abfragen von version.json (jeder Start und jedes Aktualisieren, solange diese Version die neueste oder festgehaltene war)");
                Log.Info("  Installiert = Downloads des LethalFlow-Pakets (Update auf genau diese Version; unverändertes Paket zählt beim älteren Release)");
                Log.Info("  Launcher = Downloads der Launcher-exe (Selbst-Update)");
                long sumStarts = 0, sumInst = 0;
                foreach (var r in list.Where(x => !x.draft))
                {
                    var a = r.assets ?? new List<GhAsset>();
                    long starts = a.Where(x => x.name == "version.json").Sum(x => x.download_count);
                    long inst = a.Where(x => x.name.StartsWith("lethalflow-", StringComparison.OrdinalIgnoreCase)).Sum(x => x.download_count);
                    long launcher = a.Where(x => x.name == "LethalFlowLauncher.exe").Sum(x => x.download_count);
                    string kind = r.IsTest ? "  [Test]" : r.IsWithdrawn ? "  [zurückgezogen]" : "";
                    Log.Info($"  {r.tag_name,-22} {r.When:dd.MM. HH:mm}   Starts {starts,5}   Installiert {inst,4}   Launcher {launcher,4}{kind}");
                    if (!r.IsTest) { sumStarts += starts; sumInst += inst; }
                }
                Log.Info($"  Summe ohne Test-Releases: Starts {sumStarts}, Installationen {sumInst}. Deine eigenen Starts sind mitgezählt.");
            }
            catch (Exception ex) { Log.Warn("Statistik nicht abrufbar: " + ex.Message); }
            finally { busy = false; btnStats.Enabled = true; }
        }

        private void AskToken()
        {
            string t = Prompt.Show(this, "GitHub-Schlüssel (Fine-grained Token) einfügen.\nNur Repo CompleteCompany, Recht „Contents: Read and write“.\nWird verschlüsselt nur auf diesem PC gespeichert.");
            if (string.IsNullOrWhiteSpace(t)) return;
            GitHub.SaveToken(t);
            Log.Info("GitHub-Schlüssel gespeichert.");
        }

        /// <summary>Webhook-Adresse eintragen und mit einer Testnachricht samt Anhang prüfen. Gespeichert wird nur, was funktioniert.</summary>
        private async Task AskHookAsync()
        {
            string t = Prompt.Show(this, "Webhook-Adresse des Discord-Kanals für „Feedback/Report“ einfügen.\nLeer lassen und speichern = Feedback ausschalten.\nGeht mit dem nächsten Veröffentlichen an alle Launcher.", "Feedback-Kanal");
            if (t == null) return;
            t = t.Trim();
            if (t.Length == 0) { GitHub.SaveHook(""); Log.Info("Feedback-Kanal ausgeschaltet. Gilt ab dem nächsten Veröffentlichen."); return; }
            if (!Webhook.IsValid(t)) { MessageBox.Show(this, "Das ist keine Webhook-Adresse. Sie beginnt mit https://discord.com/api/webhooks/", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            btnHook.Enabled = false;
            try
            {
                byte[] zip;
                using (var ms = new MemoryStream())
                {
                    using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                    using (var w = new StreamWriter(z.CreateEntry("test.txt").Open())) w.Write("Test");
                    zip = ms.ToArray();
                }
                SendResult r;
                using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) })
                    r = await Webhook.SendAsync(http, new Uri(t), "**Test:** Der Feedback-Kanal ist eingerichtet.", "test.zip", zip, CancellationToken.None);
                if (r != SendResult.Ok) { Log.Warn("Feedback-Kanal nicht gespeichert, Discord hat die Testnachricht abgelehnt (" + r + ")."); return; }
                GitHub.SaveHook(t);
                Log.Info("Feedback-Kanal gespeichert, Testnachricht mit Anhang ist im Kanal. Gilt für alle ab dem nächsten Veröffentlichen.");
            }
            catch (Exception ex) { Log.Warn("Feedback-Kanal nicht gespeichert: " + ex.GetBaseException().Message); }
            finally { btnHook.Enabled = true; }
        }

        /// <summary>Hinweis, wenn Ersteller neue Versionen der mitgelieferten Bibliotheken veröffentlicht haben.</summary>
        private async Task CheckLibrariesAsync()
        {
            Directory.CreateDirectory(LibsDir);
            var libs = Directory.GetFiles(LibsDir, "*.zip").Concat(Directory.GetDirectories(LibsDir))
                                .Select(f => { try { return PackageBuilder.ReadLibrary(f); } catch (Exception ex) { Log.Warn(ex.Message); return null; } })
                                .Where(l => l != null).ToList();
            if (libs.Count == 0) { Log.Warn($"Bibliotheken-Ordner ist leer: {LibsDir}. Dort die Thunderstore-ZIPs (oder entpackte Ordner „Autor-Name-1.2.3“) der Bibliotheken ablegen."); return; }
            foreach (var l in libs)
            {
                string latest = await LibraryCheck.LatestAsync(l.Author, l.Name, CancellationToken.None);
                if (latest == null) Log.Warn($"{l.Name}: neueste Version nicht abrufbar.");
                else if (VersionUtil.Compare(latest, l.Version) > 0) Log.Warn($"NEU: {l.Name} {latest} ist erschienen (wir haben {l.Version}). Erst testen, dann im Bibliotheken-Ordner ersetzen.");
                else Log.Info($"{l.Name} {l.Version} ist aktuell.");
            }
        }

        private async Task PublishAsync()
        {
            if (busy) return;
            if (!File.Exists(txtZip.Text)) { MessageBox.Show(this, "Bitte zuerst die LethalFlow-ZIP hineinziehen.", Text); return; }
            string token = GitHub.LoadToken();
            if (token == null) { AskToken(); token = GitHub.LoadToken(); if (token == null) return; }
            busy = true;
            btnPublish.Enabled = false;
            string outDir = Path.Combine(Path.GetTempPath(), "LethalFlow-Release-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            try
            {
                var gh = new GitHub(token);
                Log.Info("Prüfe GitHub-Schlüssel ...");
                await gh.CheckTokenAsync(CancellationToken.None);
                Log.Info("Lese letztes Release ...");
                var previous = await gh.LatestManifestAsync(CancellationToken.None);
                Log.Info(previous == null ? "Noch kein Release vorhanden, alles wird hochgeladen." : $"Letztes Release: {previous.version}");

                bool test = chkTest.Checked;
                string version = null;
                BuildResult result = null;
                string notes = txtNotes.Text;
                string imageText = txtImageText.Text;
                var configValues = ConfigValueFile.Load(Path.Combine(Home, "einstellungen.txt"));
                string hook = GitHub.LoadHook();
                string reportKey = hook == null ? previous?.reportKey : Webhook.Pack(hook);   // hier nie eingetragen = wie im letzten Release
                string zip = txtZip.Text;
                string launcherExe = Path.Combine(Home, "LethalFlowLauncher.exe");
                version = PackageBuilder.ReadVersion(zip);
                string tag = test ? $"test-{version}-{DateTime.Now:MMddHHmm}" : "v" + version;
                // Gleiche LethalFlow-Version noch einmal (z. B. nur neuer Launcher): v1.2.2-2, v1.2.2-3, ...
                for (int n = 2; await gh.TagExistsAsync(tag, CancellationToken.None); n++) tag = $"v{version}-{n}";
                Log.Info($"Baue Pakete für {tag} ...");
                await Task.Run(() => result = PackageBuilder.Build(zip, LibsDir, previous, outDir, GitHub.ReleaseDownloadBase(tag), notes,
                                                                   File.Exists(launcherExe) ? launcherExe : null, null, ImagesDir, imageText, configValues, reportKey));
                foreach (var s in result.Summary) Log.Info("  " + s);
                foreach (var w in result.Warnings) Log.Warn("  " + w);
                if (!File.Exists(launcherExe)) Log.Warn("LethalFlowLauncher.exe liegt nicht neben dem Upload-Werkzeug, Launcher-Datei wird nicht mitveröffentlicht.");

                string title = test ? $"TEST LethalFlow {version}" : $"LethalFlow {version}" + (tag.Contains("-") ? $" ({tag.Substring(tag.LastIndexOf('-') + 1)})" : "");
                if (MessageBox.Show(this, $"{title} veröffentlichen?\n\n{string.Join("\n", result.Summary)}", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                { Log.Info("Abgebrochen."); return; }

                long id = await gh.CreateReleaseAsync(tag, title, notes, test, CancellationToken.None);
                var prog = new Progress<string>(Log.Info);
                foreach (var f in result.Uploads) await gh.UploadAssetAsync(id, f, prog, CancellationToken.None);
                await gh.PublishReleaseAsync(id, CancellationToken.None);
                Log.Info($"Fertig: {title} ist online.");
                if (test)
                {
                    string url = GitHub.ReleaseDownloadBase(tag) + "version.json";
                    Log.Info("Test-Adresse für den Launcher (in launcher-settings.json bei manifestUrl eintragen oder Launcher mit --manifest starten):");
                    Log.Info(url);
                    try { Clipboard.SetText(url); } catch (Exception cex) { Log.Warn("Zwischenablage belegt, Adresse bitte aus dem Log kopieren: " + cex.Message); }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Veröffentlichen fehlgeschlagen: " + ex.Message);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                try { if (Directory.Exists(outDir)) Directory.Delete(outDir, true); } catch { }
                busy = false;
                btnPublish.Enabled = true;
            }
        }

        private async Task WithdrawAsync()
        {
            if (busy) return;
            string token = GitHub.LoadToken();
            if (token == null) { AskToken(); token = GitHub.LoadToken(); if (token == null) return; }
            busy = true;
            btnPublish.Enabled = btnWithdraw.Enabled = false;
            try
            {
                var gh = new GitHub(token);
                var list = (await gh.ListReleasesAsync(CancellationToken.None)).Where(r => !r.draft && !r.IsTest).ToList();
                if (list.Count == 0) { MessageBox.Show(this, "Es gibt noch kein normales Release.", Text); return; }
                bool withdraw;
                var pick = WithdrawDialog.Show(this, list, out withdraw);
                if (pick == null) return;
                if (withdraw && list.Count(r => r.IsActive) <= 1)
                {
                    MessageBox.Show(this, "Das ist das einzige aktive Release. Ohne aktives Release finden die Launcher nichts mehr. Bitte zuerst ein anderes wiederherstellen oder ein neues hochladen.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string q = withdraw
                    ? $"„{pick.CleanName}“ ({pick.tag_name}) zurückziehen?\n\nAlle Launcher gehen beim nächsten Start auf das neueste übrige Release."
                    : $"„{pick.CleanName}“ ({pick.tag_name}) wiederherstellen?\n\nIst es das neueste aktive Release, bekommen es alle Launcher beim nächsten Start.";
                if (MessageBox.Show(this, q, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                await gh.SetWithdrawnAsync(pick, withdraw, CancellationToken.None);
                var latest = await gh.FixLatestAsync(CancellationToken.None);
                Log.Info("Launcher bekommen jetzt: " + (latest == null ? "nichts" : $"{latest.CleanName} ({latest.tag_name})"));
            }
            catch (Exception ex)
            {
                Log.Error("Zurückziehen fehlgeschlagen: " + ex.Message);
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                busy = false;
                btnPublish.Enabled = btnWithdraw.Enabled = true;
            }
        }
    }

    internal static class WithdrawDialog
    {
        /// <summary>Liste der normalen Releases mit Status. Rückgabe: gewähltes Release + true = zurückziehen, false = wiederherstellen.</summary>
        public static GhRelease Show(IWin32Window owner, List<GhRelease> list, out bool withdraw)
        {
            withdraw = false;
            using (var f = new Form { Text = "Update zurückziehen oder wiederherstellen", ClientSize = new Size(560, 340), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false })
            {
                var lbl = new Label
                {
                    Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 10, 10, 0),
                    Text = "Zurückgezogene Updates bekommen die Launcher nicht mehr. Alle gehen beim nächsten Start auf das neueste aktive Release. " +
                           "Die Dateien bleiben auf GitHub, darum lässt sich alles wiederherstellen."
                };
                var box = new ListBox { Dock = DockStyle.Fill, Font = new Font("Consolas", 9.5f), IntegralHeight = false };
                var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4) };
                holder.Controls.Add(box);
                foreach (var r in list)
                    box.Items.Add($"{(r.IsWithdrawn ? "ZURÜCKGEZOGEN" : "aktiv        ")}  {r.CleanName}  ·  {r.When:dd.MM.yyyy HH:mm}  ({r.tag_name})");
                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 6, 8, 6) };
                var btnW = new Button { Text = "Zurückziehen", Width = 130, Height = 30 };
                var btnR = new Button { Text = "Wiederherstellen", Width = 130, Height = 30 };
                var btnC = new Button { Text = "Schließen", Width = 100, Height = 30 };
                int result = 0;
                btnW.Click += (s, e) => { result = 1; f.Close(); };
                btnR.Click += (s, e) => { result = 2; f.Close(); };
                btnC.Click += (s, e) => f.Close();
                box.SelectedIndexChanged += (s, e) =>
                {
                    var r = box.SelectedIndex >= 0 ? list[box.SelectedIndex] : null;
                    btnW.Enabled = r != null && r.IsActive;
                    btnR.Enabled = r != null && r.IsWithdrawn;
                };
                btnW.Enabled = btnR.Enabled = false;
                if (list.Count > 0) box.SelectedIndex = 0;
                row.Controls.AddRange(new Control[] { btnC, btnR, btnW });
                f.Controls.Add(holder);
                f.Controls.Add(lbl);
                f.Controls.Add(row);
                f.ShowDialog(owner);
                if (result == 0 || box.SelectedIndex < 0) return null;
                withdraw = result == 1;
                return list[box.SelectedIndex];
            }
        }
    }

    internal static class Prompt
    {
        public static string Show(IWin32Window owner, string text, string title = "GitHub-Schlüssel")
        {
            using (var f = new Form { Text = title, ClientSize = new Size(480, 150), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false })
            {
                var lbl = new Label { Text = text, Left = 12, Top = 10, Width = 456, Height = 56 };
                var box = new TextBox { Left = 12, Top = 72, Width = 456, UseSystemPasswordChar = true };
                var ok = new Button { Text = "Speichern", Left = 368, Top = 108, Width = 100, DialogResult = DialogResult.OK };
                f.Controls.AddRange(new Control[] { lbl, box, ok });
                f.AcceptButton = ok;
                return f.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
            }
        }
    }
}

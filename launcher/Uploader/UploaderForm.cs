// Upload-Werkzeug für den Mod-Verantwortlichen: neue LethalFlow-ZIP reinziehen, "Veröffentlichen" klicken.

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

        private readonly TextBox txtZip = new TextBox { Dock = DockStyle.Fill, AllowDrop = true };
        private readonly TextBox txtNotes = new TextBox { Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox chkTest = new CheckBox { Text = "Test-Release (Freunde bekommen es nicht, nur Launcher mit Test-Adresse)", AutoSize = true, Checked = true };
        private readonly TextBox txtLog = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f) };
        private readonly Button btnPublish = new Button { Text = "Veröffentlichen", Width = 140, Height = 34, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        private readonly Button btnToken = new Button { Text = "GitHub-Schlüssel ...", Width = 140, Height = 34 };
        private readonly Button btnLibs = new Button { Text = "Bibliotheken-Ordner", Width = 140, Height = 34 };
        private bool busy;

        public UploaderForm()
        {
            Text = "LethalFlow Upload-Werkzeug";
            ClientSize = new Size(720, 560);
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            AllowDrop = true;

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Padding = new Padding(10) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(new Label { Text = "LethalFlow-ZIP:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            grid.Controls.Add(txtZip, 1, 0);
            grid.Controls.Add(new Label { Text = "Was ist neu:", AutoSize = true }, 0, 1);
            grid.Controls.Add(txtNotes, 1, 1);
            grid.Controls.Add(chkTest, 1, 2);
            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            row.Controls.AddRange(new Control[] { btnPublish, btnToken, btnLibs });
            grid.Controls.Add(row, 0, 3);
            grid.SetColumnSpan(row, 2);
            grid.Controls.Add(txtLog, 0, 4);
            grid.SetColumnSpan(txtLog, 2);
            Controls.Add(grid);

            DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => txtZip.Text = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) ?? txtZip.Text;
            txtZip.DragEnter += (s, e) => e.Effect = DragDropEffects.Copy;
            txtZip.DragDrop += (s, e) => txtZip.Text = ((string[])e.Data.GetData(DataFormats.FileDrop)).FirstOrDefault() ?? txtZip.Text;
            Log.Line += line => { if (IsHandleCreated) BeginInvoke(new Action(() => txtLog.AppendText(line + Environment.NewLine))); };

            btnToken.Click += (s, e) => AskToken();
            btnLibs.Click += (s, e) => { Directory.CreateDirectory(LibsDir); Process.Start("explorer.exe", "\"" + LibsDir + "\""); };
            btnPublish.Click += async (s, e) => await PublishAsync();
            Shown += async (s, e) => await CheckLibrariesAsync();
        }

        private void AskToken()
        {
            string t = Prompt.Show(this, "GitHub-Schlüssel (Fine-grained Token) einfügen.\nNur Repo CompleteCompany, Recht „Contents: Read and write“.\nWird verschlüsselt nur auf diesem PC gespeichert.");
            if (string.IsNullOrWhiteSpace(t)) return;
            GitHub.SaveToken(t);
            Log.Info("GitHub-Schlüssel gespeichert.");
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
                string zip = txtZip.Text;
                string launcherExe = Path.Combine(Home, "LethalFlowLauncher.exe");
                version = PackageBuilder.ReadVersion(zip);
                string tag = test ? $"test-{version}-{DateTime.Now:MMddHHmm}" : "v" + version;
                // Gleiche LethalFlow-Version noch einmal (z. B. nur neuer Launcher): v1.2.2-2, v1.2.2-3, ...
                for (int n = 2; await gh.TagExistsAsync(tag, CancellationToken.None); n++) tag = $"v{version}-{n}";
                Log.Info($"Baue Pakete für {tag} ...");
                await Task.Run(() => result = PackageBuilder.Build(zip, LibsDir, previous, outDir, GitHub.ReleaseDownloadBase(tag), notes,
                                                                   File.Exists(launcherExe) ? launcherExe : null, null));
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
                    Clipboard.SetText(url);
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
    }

    internal static class Prompt
    {
        public static string Show(IWin32Window owner, string text)
        {
            using (var f = new Form { Text = "GitHub-Schlüssel", ClientSize = new Size(480, 150), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false })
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

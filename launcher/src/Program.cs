using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal static class Program
    {
        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        /// <summary>Nur für Tests: --manifest &lt;Adresse&gt; liest eine andere version.json (z. B. ein Test-Release).</summary>
        public static string ManifestOverride;

        [STAThread]
        private static void Main(string[] args)
        {
            int i = Array.IndexOf(args, "--manifest");
            if (i >= 0 && i + 1 < args.Length) ManifestOverride = args[i + 1];
            // Nur ein Launcher gleichzeitig, sonst schreiben zwei in denselben Mod-Ordner.
            using (var mutex = new Mutex(true, "LethalFlowLauncher.Single", out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("Der LethalFlow Launcher läuft schon.", "LethalFlow Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Fatal(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Fatal(e.ExceptionObject as Exception);
                Log.Info($"LethalFlow Launcher {Version} gestartet.");
                SelfUpdate.CleanupOld();
                Application.Run(new MainForm());
            }
        }

        private static void Fatal(Exception ex)
        {
            Log.Error("Unerwarteter Fehler", ex);
            MessageBox.Show("Unerwarteter Fehler:\n" + ex?.Message + "\n\nDetails stehen in launcher.log (Knopf „Log-Ordner öffnen“).",
                "LethalFlow Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

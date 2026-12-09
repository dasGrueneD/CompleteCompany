using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace LethalFlowLauncher
{
    internal static class Program
    {
        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        [STAThread]
        private static void Main()
        {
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

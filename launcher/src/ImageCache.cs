// Bilder für den Launcher: kommen mit jedem Release (version.json "images"), werden in %AppData%\LethalFlow\bilder
// zwischengespeichert und nur neu geladen, wenn sich ein Bild geändert hat. Ohne Internet zeigt der Launcher die letzten.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LethalFlowLauncher
{
    public static class ImageCache
    {
        public static string Dir => Path.Combine(Paths.Root, "bilder");
        private static string OrderFile => Path.Combine(Dir, "reihenfolge.txt");

        private static string TextFile => Path.Combine(Paths.Root, "bildtext.txt");

        /// <summary>Zuletzt bekannter Bildtext (oben links auf den Bildern), null = keiner.</summary>
        public static string CachedText()
        {
            try { return File.Exists(TextFile) ? File.ReadAllText(TextFile).Trim() : null; } catch { return null; }
        }

        /// <summary>Bildtext aus dem Release merken (null/leer = keiner).</summary>
        public static void SaveText(string text)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) { if (File.Exists(TextFile)) File.Delete(TextFile); }
                else Files.WriteAtomic(TextFile, text.Trim());
            }
            catch (Exception ex) { Log.Warn("Bildtext nicht gespeichert: " + ex.Message); }
        }

        /// <summary>Zuletzt bekannte Bilder (für den Start ohne Warten aufs Internet).</summary>
        public static List<string> Cached()
        {
            try
            {
                if (!File.Exists(OrderFile)) return new List<string>();
                return File.ReadAllLines(OrderFile).Where(l => l.Length > 0).Select(l => Path.Combine(Dir, l)).Where(File.Exists).ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>Lädt fehlende Bilder, entfernt alte. images == null (älteres Release) = alles lassen, wie es ist.</summary>
        public static async Task<List<string>> SyncAsync(List<ImageInfo> images, HttpClient http, CancellationToken ct)
        {
            if (images == null) return Cached();
            Directory.CreateDirectory(Dir);
            var names = new List<string>();
            foreach (var im in images.Take(5))
            {
                string name = im.sha256.ToLowerInvariant().Substring(0, 16) + Ext(im.url);
                string file = Path.Combine(Dir, name);
                if (!File.Exists(file) || !Hash.Equal(Hash.OfFile(file), im.sha256))
                {
                    try
                    {
                        using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            cts.CancelAfter(TimeSpan.FromSeconds(60));
                            using (var r = await http.GetAsync(im.url, cts.Token).ConfigureAwait(false))
                            {
                                r.EnsureSuccessStatusCode();
                                File.WriteAllBytes(file + ".tmp", await r.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
                            }
                        }
                        if (!Hash.Equal(Hash.OfFile(file + ".tmp"), im.sha256)) { Files.TryDelete(file + ".tmp"); Log.Warn("Bild beschädigt: " + im.url); continue; }
                        if (File.Exists(file)) File.Delete(file);
                        File.Move(file + ".tmp", file);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested) { Log.Warn("Bild nicht geladen: " + im.url + " (" + ex.Message + ")"); continue; }
                }
                names.Add(name);
            }
            File.WriteAllLines(OrderFile, names);
            foreach (var f in Directory.GetFiles(Dir))
            {
                string n = Path.GetFileName(f);
                if (n != "reihenfolge.txt" && !names.Contains(n, StringComparer.OrdinalIgnoreCase)) Files.TryDelete(f);
            }
            return names.Select(n => Path.Combine(Dir, n)).ToList();
        }

        private static string Ext(string url)
        {
            string e = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" ? e : ".jpg";
        }
    }
}

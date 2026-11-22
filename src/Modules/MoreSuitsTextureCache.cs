// Modul 5: More Suits – Anzug-Texturen aus einem Cache laden
//
// Problem (gemessen mit LagProbe, Messung #4): Der More-Suits-Prefix auf StartOfRound.Start braucht ~1,4 s,
// in einem einzigen Frame beim Laden des Schiffs. Im Code: Für jede Anzug-PNG (bei euch 10 Stück, bis 2,9 MB)
// wird die Datei gelesen, auf dem Hauptthread per ImageConversion.LoadImage dekodiert und dann werden
// Mipmaps auf der CPU erzeugt. PNG-Dekodieren ist langsam und passiert bei JEDEM Spielstart neu.
//
// Lösung: Beim ersten Start läuft alles wie bisher, danach wird die fertige Textur (mit Mipmaps,
// GPU-Format DXT wie bei den normalen Spieltexturen) unter BepInEx/cache/LethalFlow/suits/ gespeichert.
// Ab dem zweiten Start wird nur noch dieser Cache gelesen und direkt hochgeladen, ohne Dekodieren.
// Schlüssel ist ein Hash des PNG-Inhalts: Ändert sich eine PNG, wird automatisch neu gebaut.
// Nebeneffekt: DXT-Texturen brauchen ~4× weniger Grafikspeicher als die bisherigen unkomprimierten.
// Bei jedem Fehler fällt das Modul auf den Original-Weg zurück.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules
{
    internal static class MoreSuitsTextureCache
    {
        private static readonly MethodInfo LoadImage = AccessTools.Method(typeof(ImageConversion), nameof(ImageConversion.LoadImage), new[] { typeof(Texture2D), typeof(byte[]) });
        private static readonly MethodInfo Apply = AccessTools.Method(typeof(Texture2D), nameof(Texture2D.Apply), new[] { typeof(bool), typeof(bool) });
        private static readonly MethodInfo GetDirs = AccessTools.Method(typeof(Directory), nameof(Directory.GetDirectories), new[] { typeof(string), typeof(string), typeof(SearchOption) });

        private static readonly HashSet<Texture2D> handled = new HashSet<Texture2D>();
        private static string cacheDir;
        private static int replaced, hits, misses;
        private static readonly Stopwatch texTime = new Stopwatch();
        private static long scanMs;

        internal static void Install()
        {
            var patchType = AccessTools.TypeByName("MoreSuits.MoreSuitsMod+StartOfRoundPatch");
            if (patchType == null) { LethalFlowPlugin.Log.LogInfo("More Suits nicht installiert – Modul übersprungen."); return; }
            if (!LethalFlowPlugin.Enabled("More Suits Textur-Cache", "Speichert die Anzug-Texturen von More Suits nach dem ersten Start fertig aufbereitet und lädt sie danach ohne PNG-Dekodieren (spart ~1 s beim Schiff-Laden).")) return;
            var target = AccessTools.Method(patchType, "StartPatch");
            if (target == null) { LethalFlowPlugin.Log.LogWarning("More Suits: StartPatch nicht gefunden (andere Version?) – Modul aus."); return; }

            cacheDir = Path.Combine(Paths.CachePath, "LethalFlow", "suits");
            LethalFlowPlugin.H.Patch(target,
                prefix: new HarmonyMethod(typeof(MoreSuitsTextureCache), nameof(Begin)),
                postfix: new HarmonyMethod(typeof(MoreSuitsTextureCache), nameof(End)),
                transpiler: new HarmonyMethod(typeof(MoreSuitsTextureCache), nameof(Transpiler)));
            if (replaced < 2) LethalFlowPlugin.Log.LogWarning($"More Suits: nur {replaced} Aufrufe umgestellt (andere Version?).");
            else LethalFlowPlugin.Log.LogInfo($"More Suits: Textur-Cache aktiv ({replaced} Aufrufe umgestellt).");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var ins in instructions)
            {
                if (ins.operand is MethodInfo m)
                {
                    if (m == LoadImage) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(MoreSuitsTextureCache), nameof(CachedLoadImage)); replaced++; }
                    else if (m == Apply) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(MoreSuitsTextureCache), nameof(ApplyIfNeeded)); replaced++; }
                    else if (m == GetDirs) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(MoreSuitsTextureCache), nameof(TimedGetDirectories)); }
                }
                yield return ins;
            }
        }

        public static void Begin() { hits = misses = 0; texTime.Reset(); scanMs = 0; }

        /// <summary>Für das eingebaute Anzüge-Modul (ohne More-Suits-DLL): Cache-Ordner setzen.</summary>
        internal static void InitStandalone() { cacheDir = Path.Combine(Paths.CachePath, "LethalFlow", "suits"); }

        public static void End()
        {
            if (hits + misses > 0)
                LethalFlowPlugin.Log.LogInfo($"More Suits: {hits + misses} Texturen in {texTime.ElapsedMilliseconds} ms ({hits} aus Cache, {misses} neu dekodiert), Ordnersuche {scanMs} ms.");
            handled.Clear();
        }

        public static string[] TimedGetDirectories(string path, string pattern, SearchOption option)
        {
            var sw = Stopwatch.StartNew();
            try { return Directory.GetDirectories(path, pattern, option); }
            finally { scanMs += sw.ElapsedMilliseconds; }
        }

        // Ersetzt ImageConversion.LoadImage(tex, bytes)
        public static bool CachedLoadImage(Texture2D tex, byte[] data)
        {
            texTime.Start();
            try
            {
                string file = null;
                try
                {
                    file = Path.Combine(cacheDir, Hash(data) + ".lftex");
                    if (File.Exists(file) && TryLoad(tex, file)) { handled.Add(tex); hits++; return true; }
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("More Suits: Cache nicht lesbar, dekodiere neu: " + e.Message); }

                // Original-Weg + Cache anlegen
                bool ok = ImageConversion.LoadImage(tex, data);
                misses++;
                if (!ok || file == null) return ok;
                try
                {
                    tex.Apply(true, false);          // Mipmaps wie im Original (Apply(true, …))
                    tex.Compress(true);              // GPU-Format wie bei normalen Spieltexturen
                    Save(tex, file);
                    tex.Apply(false, true);          // hochladen + CPU-Kopie freigeben wie im Original
                    handled.Add(tex);
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("More Suits: Cache konnte nicht geschrieben werden: " + e.Message); }
                return ok;
            }
            finally { texTime.Stop(); }
        }

        // Ersetzt tex.Apply(updateMipmaps, makeNoLongerReadable)
        public static void ApplyIfNeeded(Texture2D tex, bool updateMipmaps, bool makeNoLongerReadable)
        {
            if (tex != null && handled.Contains(tex)) return; // schon fertig hochgeladen
            tex.Apply(updateMipmaps, makeNoLongerReadable);
        }

        private static string Hash(byte[] data)
        {
            using (var md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "");
        }

        private static bool TryLoad(Texture2D tex, string file)
        {
            byte[] raw;
            int w, h, fmt, mips;
            using (var r = new BinaryReader(File.OpenRead(file)))
            {
                if (r.ReadInt32() != 0x3154464C) return false; // "LFT1"
                w = r.ReadInt32(); h = r.ReadInt32(); fmt = r.ReadInt32(); mips = r.ReadInt32();
                int len = r.ReadInt32();
                raw = r.ReadBytes(len);
                if (raw.Length != len) return false;
            }
            try
            {
                tex.Reinitialize(w, h, (TextureFormat)fmt, mips > 1);
                tex.LoadRawTextureData(raw);
                tex.Apply(false, true);
                return true;
            }
            catch (Exception e)
            {
                LethalFlowPlugin.Log.LogWarning("More Suits: Cache-Datei ungültig, baue neu: " + e.Message);
                try { File.Delete(file); } catch { }
                return false;
            }
        }

        private static void Save(Texture2D tex, string file)
        {
            Directory.CreateDirectory(cacheDir);
            var raw = tex.GetRawTextureData();
            string tmp = file + ".tmp";
            using (var w = new BinaryWriter(File.Create(tmp)))
            {
                w.Write(0x3154464C);
                w.Write(tex.width); w.Write(tex.height); w.Write((int)tex.format); w.Write(tex.mipmapCount);
                w.Write(raw.Length); w.Write(raw);
            }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
        }
    }
}

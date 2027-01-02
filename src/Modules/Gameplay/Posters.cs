// Gameplay-Modul: Wechselnde Poster im Schiff
// Bei jedem Spielstart (Schiff geladen) sucht der HOST zufällig Bilder aus %AppData%\LethalFlow\poster aus (PNG/JPG),
// schneidet sie auf die fünf Poster-Plätze zu und schickt sie an alle. So sehen alle dieselben Poster, auch Nachzügler.
// Liegt beim Host kein Bild im Ordner, bleiben die Poster des Spiels. Beim ersten Start legt das Modul ein paar eigene
// Startposter in den Ordner (assets/poster), die man dort löschen oder ergänzen kann.
//
// Technik: Alle fünf Poster hängen an EINEM Mesh (Plane.001) und teilen sich eine Textur. Die Plätze darin sind unten als
// UV-Rechtecke festgehalten (aus dem Poster-Mesh von ShipWindows gelesen). Wir kopieren die Spieltextur und
// überschreiben nur die belegten Plätze.
//
// Außerdem (ersetzt LethalPosters 1.0.0, femboytv): Poster-Pakete in "BepInEx/plugins/**/LethalPosters/posters" bzw. "tips"
// funktionieren weiter (gleicher Zufall über den Seed des Levels). Eigene Poster des Hosts gehen vor.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Posters
    {
        internal static void Install()
        {
            var t = typeof(Posters);
            foreach (var dir in Directory.GetDirectories(Paths.PluginPath, "LethalPosters", SearchOption.AllDirectories))
            {
                Collect(Path.Combine(dir, "posters"), packPosters);
                Collect(Path.Combine(dir, "tips"), packTips);
            }
            if (packPosters.Count > 0 || packTips.Count > 0)
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(RoundManager), "GenerateNewLevelClientRpc"), postfix: new HarmonyMethod(t, nameof(OnNewLevel)));

            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "Start"), postfix: new HarmonyMethod(t, nameof(OnShipStart)));
            Messages.OnHost(MsgGet, (sender, _) => OnRequest(sender));
            Messages.On(MsgData, OnData);
            Messages.OnReset += Reset;
            HostSync.OnSynced += AskHost;

            try { CopyStarters(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Poster: Startposter nicht kopiert: " + e.Message); }
            LethalFlowPlugin.Log.LogInfo($"Poster: aktiv ({UserImages().Count} Bilder in {UserDir}, Pakete: {packPosters.Count} Poster, {packTips.Count} Tipps).");
        }

        // ---------- Ordner ----------

        /// <summary>Derselbe Ordner, den der Launcher mit „Poster-Ordner öffnen“ zeigt.</summary>
        internal static string UserDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LethalFlow", "poster");

        private const string StarterKey = "LethalFlow_Startposter";   // PlayerPrefs: Startposter nur einmal, gelöschte bleiben gelöscht
        private const long MaxFile = 30L * 1024 * 1024;

        private static bool IsImage(string file)
        {
            string e = Path.GetExtension(file).ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg";
        }

        private static List<string> UserImages()
        {
            try { return Directory.Exists(UserDir) ? Directory.GetFiles(UserDir).Where(IsImage).ToList() : new List<string>(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Poster: Ordner nicht lesbar: " + e.Message); return new List<string>(); }
        }

        private static void CopyStarters()
        {
            if (Directory.Exists(UserDir) && PlayerPrefs.GetInt(StarterKey, 0) != 0) return;
            string src = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "poster");
            if (!Directory.Exists(src)) return;
            Directory.CreateDirectory(UserDir);
            foreach (var f in Directory.GetFiles(src).Where(IsImage))
            {
                string dst = Path.Combine(UserDir, Path.GetFileName(f));
                if (!File.Exists(dst)) File.Copy(f, dst);
            }
            PlayerPrefs.SetInt(StarterKey, 1);
        }

        // ---------- Poster-Plätze ----------

        private struct Slot
        {
            public Rect uv;          // Platz in der Textur, (0,0) = unten links
            public float w, h;       // Größe im Mesh (ohne Skalierung des Objekts)
            public Slot(float u0, float v0, float u1, float v1, float w, float h) { uv = Rect.MinMaxRect(u0, v0, u1, v1); this.w = w; this.h = h; }
        }

        private static readonly Slot[] Slots =
        {
            new Slot(0.0011f, 0.4575f, 0.3305f, 0.9980f, 1.58f, 1.49f),
            new Slot(0.3393f, 0.4556f, 0.6129f, 0.9980f, 1.13f, 1.05f),
            new Slot(0.6266f, 0.7068f, 0.8925f, 0.9423f, 1.34f, 0.69f),   // hängt schräg, die Breite ist entlang der Wand gemessen
            new Slot(0.6188f, 0.0323f, 0.9795f, 0.6862f, 1.45f, 1.38f),
            new Slot(0.1799f, 0.0372f, 0.5797f, 0.3930f, 1.55f, 0.69f),
        };

        private const int BaseSize = 1024;   // Bilder werden für diese Texturgröße verschickt (längste Seite rund 670 Pixel)
        private const int Bleed = 3;         // etwas über den Rand malen, sonst scheint aus der Ferne die alte Textur durch

        private static RectInt PixelRect(int slot, int size)
        {
            var uv = Slots[slot].uv;
            int b = Bleed * size / BaseSize;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(uv.xMin * size) - b), y0 = Mathf.Max(0, Mathf.FloorToInt(uv.yMin * size) - b);
            int x1 = Mathf.Min(size, Mathf.CeilToInt(uv.xMax * size) + b), y1 = Mathf.Min(size, Mathf.CeilToInt(uv.yMax * size) + b);
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }

        private static Transform Plane()
        {
            var sor = StartOfRound.Instance;
            var t = sor != null && sor.shipAnimator != null ? sor.shipAnimator.transform.Find("Plane.001") : null;
            return t != null ? t : GameObject.Find("HangarShip/Plane.001")?.transform;
        }

        private static Material[] Materials()
        {
            var plane = Plane();
            var mats = plane != null ? plane.GetComponent<MeshRenderer>()?.materials : null;
            return mats != null && mats.Length >= 2 ? mats : null;
        }

        /// <summary>Seitenverhältnis (Breite/Höhe), in dem der Platz an der Wand hängt.</summary>
        private static float Aspect(int slot, Transform plane)
        {
            var s = Slots[slot];
            float scale = plane != null ? Mathf.Abs(plane.localScale.x / plane.localScale.y) : 0f;
            // Unplausible Skalierung (Schiff umgebaut): die Textur gilt dann als unverzerrt
            if (!(scale > 0.35f && scale < 0.8f)) return s.uv.width / s.uv.height;
            return s.w * scale / s.h;
        }

        // ---------- Host: aussuchen und zuschneiden ----------

        private const string MsgGet = "poster.get", MsgData = "poster.data";
        private const int Chunk = 4000, MaxJpg = 400 * 1024;

        private static byte[][] jpgs;             // je Platz ein JPG oder null
        private static bool ready;                // Host: Auswahl fertig
        private static int generation;            // steigt bei jedem Schiff und beim Verlassen, beendet alte Coroutinen
        private static Texture2D atlas;
        private static readonly HashSet<ulong> sending = new HashSet<ulong>();

        public static void OnShipStart()
        {
            Reset();
            DropAtlas();
            lastSeed = int.MinValue;
            ApplyPack(0);
            if (HostSync.IsHost) FlowRunner.I.StartCoroutine(Prepare(generation));
        }

        private static IEnumerator Prepare(int gen)
        {
            var files = UserImages();
            var rand = new System.Random();
            for (int i = files.Count - 1; i > 0; i--) { int k = rand.Next(i + 1); (files[i], files[k]) = (files[k], files[i]); }

            // Zufällige Bilder laden (eins je Frame), kaputte überspringen
            var picks = new List<(Texture2D tex, int turn, string name)>();
            foreach (var file in files)
            {
                if (picks.Count == Slots.Length) break;
                yield return null;
                if (gen != generation) { foreach (var p in picks) Object.Destroy(p.tex); yield break; }
                var tex = Load(file, out int turn);
                if (tex != null) picks.Add((tex, turn, Path.GetFileName(file)));
            }

            var plane = Plane();
            var free = Enumerable.Range(0, Slots.Length).OrderBy(_ => rand.Next()).ToList();
            var result = new byte[Slots.Length][];
            var log = new List<string>();
            while (picks.Count > 0)
            {
                // Das am besten passende Paar aus Bild und Platz zuerst, dann muss wenig abgeschnitten werden
                int bp = 0, bs = free[0]; float best = float.MaxValue;
                for (int p = 0; p < picks.Count; p++)
                    foreach (int s in free)
                    {
                        float d = Mathf.Abs(Mathf.Log(ImageAspect(picks[p].tex, picks[p].turn) / Aspect(s, plane)));
                        if (d < best) { best = d; bp = p; bs = s; }
                    }
                var pick = picks[bp];
                picks.RemoveAt(bp);
                free.Remove(bs);
                try
                {
                    var r = PixelRect(bs, BaseSize);
                    var img = new Texture2D(r.width, r.height, TextureFormat.RGB24, false);
                    img.SetPixels32(Fit(pick.tex, pick.turn, r.width, r.height, Aspect(bs, plane)));
                    img.Apply(false);
                    var jpg = ImageConversion.EncodeToJPG(img, 80);
                    Object.Destroy(img);
                    if (jpg != null && jpg.Length <= MaxJpg) { result[bs] = jpg; log.Add($"Platz {bs + 1} = {pick.name} ({jpg.Length / 1024} KB)"); }
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"Poster: {pick.name} nicht verwendbar: {e.Message}"); }
                Object.Destroy(pick.tex);
                yield return null;
                if (gen != generation) { foreach (var p in picks) Object.Destroy(p.tex); yield break; }
            }
            jpgs = result;
            ready = true;
            LethalFlowPlugin.Log.LogInfo(log.Count == 0 ? "Poster: keine eigenen Bilder, die Poster des Spiels bleiben."
                : $"Poster: {string.Join(", ", log)}. Skalierung {(plane != null ? plane.localScale.ToString("F2") : "?")}.");
            if (log.Count > 0) Show(result);
        }

        private static Texture2D Load(string file, out int turn)
        {
            turn = 0;
            Texture2D tex = null;
            try
            {
                if (new FileInfo(file).Length > MaxFile) { LethalFlowPlugin.Log.LogWarning("Poster: Datei zu groß (höchstens 30 MB): " + Path.GetFileName(file)); return null; }
                var bytes = File.ReadAllBytes(file);
                if (!Complete(bytes)) throw new InvalidDataException("Datei ist beschädigt oder unvollständig");
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
                if (!ImageConversion.LoadImage(tex, bytes, true) || tex.width < 8 || tex.height < 8) throw new InvalidDataException("kein lesbares PNG/JPG");
                turn = ExifTurn(bytes);
                return tex;
            }
            catch (Exception e)
            {
                if (tex != null) Object.Destroy(tex);
                LethalFlowPlugin.Log.LogWarning($"Poster: {Path.GetFileName(file)} übersprungen: {e.Message}");
                return null;
            }
        }

        /// <summary>Unity lädt abgebrochene JPGs ohne Fehler und füllt den Rest grau. Darum hier die Datei bis zu ihrem Ende abgehen.
        /// Alles, was nicht wie JPG oder PNG anfängt, entscheidet Unity selbst.</summary>
        internal static bool Complete(byte[] b)
        {
            if (b.Length > 8 && b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G')
            {
                for (long p = 8; p + 12 <= b.Length;)
                {
                    int i = (int)p;
                    if (b[i + 4] == 'I' && b[i + 5] == 'E' && b[i + 6] == 'N' && b[i + 7] == 'D') return true;
                    p += 12 + ((uint)b[i] << 24 | (uint)b[i + 1] << 16 | (uint)b[i + 2] << 8 | b[i + 3]);
                }
                return false;
            }
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return true;
            bool scan = false;   // true: mitten in den Bilddaten
            for (int p = 2; p + 1 < b.Length;)
            {
                if (b[p] != 0xFF) { if (!scan) return false; p++; continue; }
                byte m = b[p + 1];
                if (m == 0xFF) { p++; continue; }                                    // Füllbyte
                if (scan && (m == 0x00 || m >= 0xD0 && m <= 0xD7)) { p += 2; continue; }   // FF in den Daten, Neustart-Marke
                if (m == 0xD9) return scan;                                          // Ende des Bildes
                if (m < 0xC0 || m >= 0xD0 && m <= 0xD8 || p + 3 >= b.Length) return false;
                scan = m == 0xDA;
                p += 2 + Math.Max(2, b[p + 2] << 8 | b[p + 3]);
            }
            return false;
        }

        /// <summary>Handyfotos liegen oft gedreht in der Datei (EXIF-Ausrichtung), Unity beachtet das nicht. Rückgabe: Grad im Uhrzeigersinn.</summary>
        internal static int ExifTurn(byte[] b)
        {
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return 0;
            int p = 2;
            while (p + 4 <= b.Length && b[p] == 0xFF && b[p + 1] != 0xDA)
            {
                int len = b[p + 2] << 8 | b[p + 3], t = p + 10;   // t = Anfang des TIFF-Teils
                if (b[p + 1] == 0xE1 && t + 8 <= b.Length && b[p + 4] == 'E' && b[p + 5] == 'x' && b[p + 6] == 'i' && b[p + 7] == 'f')
                {
                    bool le = b[t] == 'I';
                    int U16(int o) => o + 2 > b.Length || o < 0 ? 0 : le ? b[o] | b[o + 1] << 8 : b[o] << 8 | b[o + 1];
                    int U32(int o) => le ? U16(o) | U16(o + 2) << 16 : U16(o) << 16 | U16(o + 2);
                    int ifd = t + U32(t + 4), n = U16(ifd);
                    for (int i = 0; i < n; i++)
                        if (U16(ifd + 2 + i * 12) == 0x0112)
                            switch (U16(ifd + 2 + i * 12 + 8)) { case 3: return 180; case 6: return 90; case 8: return 270; default: return 0; }
                    return 0;
                }
                p += 2 + Math.Max(2, len);
            }
            return 0;
        }

        private static float ImageAspect(Texture2D t, int turn) => turn % 180 == 0 ? (float)t.width / t.height : (float)t.height / t.width;

        /// <summary>Bild auf w x h Pixel bringen, sodass es in einem Rahmen mit dem Seitenverhältnis aspect unverzerrt aussieht.
        /// Es ist fast immer ganz zu sehen: Nur bis MaxCrop wird der Rand abgeschnitten (Schrift steht oft nah am Rand), sonst
        /// füllt seine eigene unscharfe Vergrößerung die freien Streifen.</summary>
        private const float MaxCrop = 0.08f;   // zusammen für beide Seiten, also höchstens 4 % je Rand

        private static Color32[] Fit(Texture2D src, int turn, int w, int h, float aspect)
        {
            float rel = ImageAspect(src, turn) / aspect;   // > 1: Bild breiter als der Platz
            float cx = rel > 1f ? 1f / rel : 1f, cy = rel > 1f ? 1f : rel;
            if (Mathf.Min(cx, cy) >= 1f - MaxCrop) return Scale(src, turn, w, h, cx, cy);

            var small = new Texture2D(8, 8, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            small.SetPixels32(Scale(src, turn, 8, 8, cx, cy));
            small.Apply(false);
            var px = Scale(small, 0, w, h, 1f, 1f);
            Object.Destroy(small);
            for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)(px[i].r / 2), (byte)(px[i].g / 2), (byte)(px[i].b / 2), 255);

            int fw = Mathf.Max(1, Mathf.RoundToInt(w * cy)), fh = Mathf.Max(1, Mathf.RoundToInt(h * cx));
            var front = Scale(src, turn, fw, fh, 1f, 1f);
            int ox = (w - fw) / 2, oy = (h - fh) / 2;
            for (int y = 0; y < fh; y++) Array.Copy(front, y * fw, px, (y + oy) * w + ox, fw);
            return px;
        }

        /// <summary>Mittigen Ausschnitt (cx, cy = Anteil von Breite und Höhe des aufrecht stehenden Bildes) auf w x h Pixel rechnen.</summary>
        private static Color32[] Scale(Texture src, int turn, int w, int h, float cx, float cy)
        {
            bool side = turn % 180 != 0;
            int rw = side ? h : w, rh = side ? w : h;
            float sx = side ? cy : cx, sy = side ? cx : cy;
            var raw = ReadBack(src, rw, rh, new Vector2(sx, sy), new Vector2((1f - sx) / 2f, (1f - sy) / 2f));
            // Durchsichtige Stellen (PNG) bekommen Papierfarbe
            for (int i = 0; i < raw.Length; i++)
            {
                var c = raw[i];
                if (c.a == 255) continue;
                raw[i] = Color32.Lerp(new Color32(214, 204, 182, 255), new Color32(c.r, c.g, c.b, 255), c.a / 255f);
            }
            if (turn == 0) return raw;
            if (turn == 180) { Array.Reverse(raw); return raw; }
            var res = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    res[y * w + x] = turn == 90 ? raw[x * rw + rw - 1 - y] : raw[(rh - 1 - x) * rw + y];
            return res;
        }

        private static Color32[] ReadBack(Texture src, int w, int h, Vector2 scale, Vector2 offset)
        {
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = RenderTexture.active;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(src, rt, scale, offset);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                return tex.GetPixels32();
            }
            finally
            {
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(tex);
            }
        }

        // ---------- Alle: an die Wand hängen ----------

        private static void Show(byte[][] images)
        {
            var mats = Materials();
            var vanilla = mats != null ? mats[0].mainTexture : null;
            if (vanilla == null) { LethalFlowPlugin.Log.LogWarning("Poster: Poster-Fläche im Schiff nicht gefunden."); return; }
            int size = Mathf.Clamp(vanilla.width, BaseSize, 2048), shown = 0;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, true)
                { name = "LethalFlow Poster", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            tex.SetPixels32(ReadBack(vanilla, size, size, Vector2.one, Vector2.zero));
            for (int s = 0; s < Slots.Length; s++)
            {
                if (images[s] == null) continue;
                var img = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var want = PixelRect(s, BaseSize);
                if (ImageConversion.LoadImage(img, images[s], false) && img.width == want.width && img.height == want.height)
                {
                    var r = PixelRect(s, size);
                    tex.SetPixels32(r.x, r.y, r.width, r.height, size == BaseSize ? img.GetPixels32() : ReadBack(img, r.width, r.height, Vector2.one, Vector2.zero));
                    shown++;
                }
                else LethalFlowPlugin.Log.LogWarning($"Poster: Bild für Platz {s + 1} nicht lesbar.");
                Object.Destroy(img);
            }
            tex.Apply(true, false);   // erst die Verkleinerungsstufen rechnen, komprimiert geht das nicht mehr
            tex.Compress(true);
            tex.Apply(false, true);
            DropAtlas();
            atlas = tex;
            mats[0].mainTexture = tex;
            LethalFlowPlugin.Log.LogInfo($"Poster: {shown} Bilder aufgehängt (Textur {size}, Material {mats[0].name}).");
        }

        private static void DropAtlas()
        {
            if (atlas != null) Object.Destroy(atlas);
            atlas = null;
        }

        // ---------- Netzwerk ----------

        private static void OnRequest(ulong client)
        {
            if (sending.Add(client)) FlowRunner.I.StartCoroutine(Send(client, generation));
        }

        /// <summary>In kleinen Stücken mit Pause (rund 80 KB/s), damit Stimmen und Spiel nicht stocken.</summary>
        private static IEnumerator Send(ulong client, int gen)
        {
            while (gen == generation && !ready) yield return null;
            var set = jpgs;
            if (gen != generation || set == null) yield break;
            byte count = (byte)set.Count(j => j != null);
            var wait = new WaitForSecondsRealtime(0.05f);
            for (byte s = 0; s < set.Length; s++)
            {
                var jpg = set[s];
                if (jpg == null) continue;
                for (int off = 0; off < jpg.Length; off += Chunk)
                {
                    var nm = NetworkManager.Singleton;
                    if (gen != generation) yield break;
                    if (nm == null || !nm.IsServer || !nm.ConnectedClients.ContainsKey(client)) { sending.Remove(client); yield break; }
                    int o = off, n = Math.Min(Chunk, jpg.Length - off);
                    byte slot = s;
                    Messages.SendToClient(client, MsgData, n + 32, w =>
                    {
                        w.WriteValueSafe(count); w.WriteValueSafe(slot); w.WriteValueSafe(jpg.Length); w.WriteValueSafe(o); w.WriteValueSafe(n);
                        w.WriteBytesSafe(jpg, n, o);
                    });
                    yield return wait;
                }
            }
            sending.Remove(client);
            if (count > 0) LethalFlowPlugin.Log.LogInfo($"Poster: {count} Bilder an Mitspieler {client} geschickt.");
        }

        private static bool asked;
        private static readonly byte[][] incoming = new byte[Slots.Length][];
        private static readonly int[] got = new int[Slots.Length];

        private static void AskHost()   // OnSynced kommt auch bei jeder Live-Änderung, gefragt wird nur einmal je Lobby
        {
            if (HostSync.IsHost || asked) return;
            asked = true;
            Messages.SendToHost(MsgGet, 4, w => w.WriteValueSafe((byte)1));
        }

        private static void OnData(FastBufferReader r)
        {
            r.ReadValueSafe(out byte count); r.ReadValueSafe(out byte slot); r.ReadValueSafe(out int total); r.ReadValueSafe(out int off); r.ReadValueSafe(out int n);
            // Stücke kommen der Reihe nach, alles andere wird verworfen
            if (slot >= Slots.Length || total <= 0 || total > MaxJpg || n <= 0 || n > Chunk || off < 0 || off + n > total) return;
            if (off == 0) { incoming[slot] = new byte[total]; got[slot] = 0; }
            if (incoming[slot] == null || incoming[slot].Length != total || got[slot] != off) return;
            r.ReadBytesSafe(ref incoming[slot], n, off);
            got[slot] += n;
            if (incoming.Where((b, i) => b != null && got[i] == b.Length).Count() < count) return;
            var images = (byte[][])incoming.Clone();
            ClearIncoming();
            Show(images);
        }

        private static void ClearIncoming() { Array.Clear(incoming, 0, incoming.Length); Array.Clear(got, 0, got.Length); }

        private static void Reset()
        {
            generation++;
            asked = ready = false;
            jpgs = null;
            sending.Clear();
            ClearIncoming();
        }

        // ---------- Pakete für LethalPosters ----------

        private static readonly List<string> packPosters = new List<string>(), packTips = new List<string>();
        private static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();   // jedes Bild nur einmal laden
        private static int lastSeed = int.MinValue;

        private static void Collect(string dir, List<string> list)
        {
            if (Directory.Exists(dir)) list.AddRange(Directory.GetFiles(dir).Where(f => Path.GetExtension(f) != ".old").OrderBy(f => f));
        }

        public static void OnNewLevel(int randomSeed) => ApplyPack(randomSeed);

        private static void ApplyPack(int seed)
        {
            if (packPosters.Count == 0 && packTips.Count == 0) return;
            if (seed == lastSeed) return;   // ClientRpc-Postfix läuft beim Host zweimal
            lastSeed = seed;
            var mats = Materials();
            if (mats == null) return;
            var rand = new System.Random(seed);   // gleiche Reihenfolge wie im Original: erst Poster, dann Tipp
            SetPack(packPosters, atlas == null ? mats[0] : null, rand);
            SetPack(packTips, mats[1], rand);
        }

        private static void SetPack(List<string> files, Material mat, System.Random rand)
        {
            if (files.Count == 0) return;
            string file = files[rand.Next(files.Count)];
            if (mat == null) return;
            if (!cache.TryGetValue(file, out var tex) || tex == null)
            {
                tex = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(file), true)) { LethalFlowPlugin.Log.LogWarning("Poster: Bild nicht lesbar: " + file); return; }
                tex.name = Path.GetFileName(file);
                Object.DontDestroyOnLoad(tex);
                cache[file] = tex;
            }
            mat.mainTexture = tex;
        }
    }
}

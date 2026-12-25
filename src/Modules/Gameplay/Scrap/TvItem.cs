// Röhrenfernseher (M9): Solange ihn jemand trägt, läuft der Bildschirm und zeigt alle 6 Sekunden einen Satz über die Crew
// (TvLines.cs), dazwischen rauscht es kurz. Abgelegt ist er dunkel und still. Das Bild (96x81 Pixel, eigene Pixelschrift,
// Zeilen, dunkler Rand) wird hier gezeichnet und liegt als Leuchtbild auf dem undurchsichtigen Modell-Teil „bildschirm“:
// durchsichtige Schrift davor würde beim Tragen verschmieren.

using System;
using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal sealed class TvItem : MonoBehaviour
    {
        private const float LineSeconds = 6f, NoiseSeconds = 0.45f, FrameSeconds = 0.08f, Glow = 5f;

        private GrabbableObject item;
        private MeshRenderer screen;
        private Material mat;
        private Texture2D tex;
        private AudioSource hiss;
        private GameObject lamp;
        private bool[] text = new bool[TvPicture.W * TvPicture.H];
        private Color32[] pixels;
        private bool on;
        private long slot = -1;
        private float noiseUntil, nextFrame;
        internal readonly TvHands hands = new TvHands();

        private void Start()
        {
            item = GetComponent<GrabbableObject>();
            var part = transform.Find("Modell/Teil_bildschirm");
            screen = part != null ? part.GetComponent<MeshRenderer>() : null;
            if (item == null || screen == null) { enabled = false; return; }

            mat = screen.material;   // eigene Kopie: jeder Fernseher schaltet für sich
            tex = new Texture2D(TvPicture.W, TvPicture.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "LFFernseherBild" };
            pixels = new Color32[TvPicture.W * TvPicture.H];
            if (mat.HasProperty("_EmissiveColorMap")) mat.SetTexture("_EmissiveColorMap", tex);
            if (mat.HasProperty("_UseEmissiveIntensity")) mat.SetFloat("_UseEmissiveIntensity", 0f);
            mat.EnableKeyword("_EMISSION"); mat.EnableKeyword("_EMISSIVE_COLOR_MAP");

            hiss = gameObject.AddComponent<AudioSource>();
            hiss.playOnAwake = false; hiss.loop = true; hiss.clip = Hiss; hiss.spatialBlend = 1f; hiss.dopplerLevel = 0f;
            hiss.rolloffMode = AudioRolloffMode.Linear; hiss.minDistance = 1f; hiss.maxDistance = 9f;
            var own = GetComponent<AudioSource>();
            if (own != null) hiss.outputAudioMixerGroup = own.outputAudioMixerGroup;

            // schwacher Schein vor dem Bildschirm; ohne Glanzlicht, sonst spiegelt er sich in der Scheibe und überstrahlt die Schrift
            lamp = new GameObject("Schein");
            lamp.transform.SetParent(part, false);
            lamp.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            ScrapEffects.AddLight(lamp, new Color(0.65f, 0.9f, 1f), 12f, 2f);
            lamp.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>().affectSpecular = false;
            Switch(false);
        }

        private void OnDestroy()
        {
            hands.End();
            if (mat != null) Destroy(mat);
            if (tex != null) Destroy(tex);
        }

        private void Switch(bool to)
        {
            on = to;
            slot = -1;
            if (to) hands.Begin(); else hands.End();
            lamp.SetActive(to);
            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", to ? Color.white * Glow : Color.black);
            if (to) { hiss.volume = 0f; hiss.time = Random.Range(0f, 1f); hiss.Play(); } else hiss.Stop();
        }

        private void LateUpdate()
        {
            bool want = item.isHeld && item.playerHeldBy != null && !item.isPocketed;
            if (want != on) Switch(want);
            if (!on) return;

            var nm = NetworkManager.Singleton;
            long now = (long)((nm != null ? nm.ServerTime.Time : Time.timeAsDouble) / LineSeconds);
            if (now != slot)
            {
                slot = now;
                noiseUntil = Time.time + NoiseSeconds;
                try { text = TvPicture.Draw(TvLines.Pick(slot)); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Fernseher: " + e.Message); }
            }
            float noise = Mathf.Clamp01((noiseUntil - Time.time) / NoiseSeconds);
            hiss.volume = Mathf.MoveTowards(hiss.volume, noise > 0f ? 0.4f : 0.1f, Time.deltaTime * 3f);

            if (Time.time < nextFrame || !screen.isVisible) return;
            nextFrame = Time.time + FrameSeconds;
            TvPicture.Render(text, noise, pixels);
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        private static AudioClip hissClip;
        /// <summary>Weiches Röhren-Rauschen mit etwas Netzbrummen, 2 s Schleife.</summary>
        private static AudioClip Hiss
        {
            get
            {
                if (hissClip != null) return hissClip;
                const int rate = 22050;
                var data = new float[rate * 2];
                var rnd = new System.Random(4096);
                float low = 0f;
                for (int i = 0; i < data.Length; i++)
                {
                    low += ((float)rnd.NextDouble() * 2f - 1f - low) * 0.55f;
                    data[i] = low * 0.5f + 0.06f * Mathf.Sin(2f * Mathf.PI * 100f * i / rate);
                }
                hissClip = AudioClip.Create("LFFernseherRauschen", data.Length, 1, rate, false);
                hissClip.SetData(data, 0);
                DontDestroyOnLoad(hissClip);
                return hissClip;
            }
        }
    }

    /// <summary>Zeichnet Text als Röhrenbild. Reine Rechnung ohne Spielobjekte.</summary>
    internal static class TvPicture
    {
        internal const int W = 96, H = 81;
        private const int Cols = 14, CharW = 6, LineH = 13, MaxLines = 6;

        // Pixelschrift 5x7: je Zeichen 5 Spalten, unterstes Bit = oberste Zeile, Zeichen 32 bis 95 (nur Großbuchstaben)
        private const string FontHex =
            "000000000000005f00000007000700147f147f14242a7f2a12231308646236495522500005030000001c2241000041221c0014083e081408083e08080050300000080808080800606000002010080402" +
            "3e5149453e00427f400042615149462141454b311814127f1027454545393c4a49493001710905033649494936064949291e003636000000563600000814224100141414141400412214080201510906" +
            "324979413e7e1111117e7f494949363e414141227f4141221c7f494949417f090909013e4149497a7f0808087f00417f41002040413f017f081422417f404040407f020c027f7f0408107f3e4141413e" +
            "7f090909063e4151215e7f09192946464949493101017f01013f4040403f1f2040201f3f4038403f631408146307087008076151494543007f41410002040810200041417f0004020102044040404040";
        private static readonly byte[] font = Decode(FontHex);
        private static readonly Color32[] shade = Shade();   // fertige Helligkeit je Pixel: Rand dunkler, jede zweite Zeile dunkler

        private static byte[] Decode(string hex)
        {
            var b = new byte[hex.Length / 2];
            for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return b;
        }

        private static Color32[] Shade()
        {
            var s = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = (x + 0.5f) / W * 2f - 1f, v = (y + 0.5f) / H * 2f - 1f;
                    float k = Mathf.Clamp01(1.08f - 0.42f * (u * u * 0.8f + v * v) - 0.25f * u * u * v * v) * (y % 2 == 0 ? 1f : 0.72f);
                    s[y * W + x] = new Color(0.72f * k, 0.95f * k, k);
                }
            return s;
        }

        internal static List<string> Wrap(string s)
        {
            var lines = new List<string> { "" };
            foreach (var word in s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string w = word;
                if (lines[lines.Count - 1].Length > 0 && lines[lines.Count - 1].Length + 1 + w.Length > Cols) lines.Add("");
                else if (lines[lines.Count - 1].Length > 0) lines[lines.Count - 1] += " ";
                for (; w.Length > Cols; w = w.Substring(Cols)) { lines[lines.Count - 1] = w.Substring(0, Cols); lines.Add(""); }   // zu langes Wort: hart trennen
                lines[lines.Count - 1] += w;
            }
            if (lines.Count > MaxLines) lines.RemoveRange(MaxLines, lines.Count - MaxLines);
            return lines;
        }

        /// <summary>Text mittig setzen. Ergebnis: ein Wahr/Falsch je Pixel, Zeile 0 oben.</summary>
        internal static bool[] Draw(string s)
        {
            var m = new bool[W * H];
            var lines = Wrap(s.ToUpperInvariant().Replace("ß", "SS"));
            int y = (H - lines.Count * LineH + 5) / 2;
            foreach (var line in lines)
            {
                int x = (W - line.Length * CharW + 1) / 2;
                foreach (char c in line) { Glyph(m, c, x, y); x += CharW; }
                y += LineH;
            }
            return m;
        }

        private static void Glyph(bool[] m, char c, int x, int y)
        {
            // Umlaute und Akzente: Grundbuchstabe, bei Umlauten zwei Punkte darüber
            var parts = c < 128 ? null : c.ToString().Normalize(NormalizationForm.FormD);
            char b = parts != null ? parts[0] : c;
            if (b < 32 || b > 95) b = '?';
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 7; j++)
                    if ((font[(b - 32) * 5 + i] >> j & 1) != 0) Set(m, x + i, y + j);
            if (parts != null && parts.IndexOf('\u0308') > 0) { Set(m, x + 1, y - 2); Set(m, x + 3, y - 2); }
        }

        private static void Set(bool[] m, int x, int y) { if (x >= 0 && x < W && y >= 0 && y < H) m[y * W + x] = true; }

        private static uint rnd = 2463534242;
        /// <summary>Bild mit Rauschen (0 = nur leichtes Flimmern, 1 = nur Rauschen). Texturen beginnen unten, der Text oben.</summary>
        internal static void Render(bool[] text, float noise, Color32[] into)
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    rnd ^= rnd << 13; rnd ^= rnd >> 17; rnd ^= rnd << 5;
                    float snow = (rnd & 255) / 255f;
                    float lum = 0.05f + 0.04f * snow;
                    if (text[i]) lum += 0.95f;
                    else
                    {
                        int near = (x > 0 && text[i - 1] ? 1 : 0) + (x < W - 1 && text[i + 1] ? 1 : 0) + (y > 0 && text[i - W] ? 1 : 0) + (y < H - 1 && text[i + W] ? 1 : 0);
                        lum += 0.08f * Mathf.Min(near, 2);   // Leuchten um die Schrift
                    }
                    lum = Mathf.Min(1f, Mathf.Lerp(lum, snow * 0.8f, noise));
                    var c = shade[i];
                    into[(H - 1 - y) * W + x] = new Color32((byte)(c.r * lum), (byte)(c.g * lum), (byte)(c.b * lum), 255);
                }
        }
    }
}

// Ein kompletter Himmel (16.11.2026, Lösung C): Statt der Spiegel-Kuppel unten (0.64–0.66, eigenes Objekt mit
// eigener Drehung → drehte sich gegen den Himmel und sprang alle 10 s zurück) bauen wir EINMAL einen vollständigen Würfel-Himmel:
// oben das Original-HDRI, unten sein Spiegelbild (Spiegel-Linie wie bei der Kuppel bei +9°, weil das Spiel-HDRI direkt über dem
// Horizont nur sternlosen Dunst hat). Dieser Würfel wird dem Spiel als HDRI gegeben – danach gibt es nur noch EINEN Himmel, der
// sich als Ganzes dreht. Keine Naht, keine Gegendrehung, kein Springen.
//
// Ablauf (einmal pro Spielsitzung, im Orbit, nur lokal):
//  1. Hilfskamera (nur Himmel, feste Belichtung 1, ohne Nachbearbeitung) fotografiert 5 Richtungen (4 Seiten + oben, je 90°),
//     während die Himmelsdrehung für diese Bilder auf 0 gehalten wird (so passt der Würfel zur Drehung 0 des Originals).
//  2. Ein Hintergrund-Thread rechnet daraus die 6 Würfelseiten (unten gespiegelt) – kein Ruckeln.
//  3. Würfel ans HDRI hängen, Helligkeit per Nachmessung angleichen (Multiplikator), Spiegel-Kuppel aus.
// Schlägt etwas fehl, bleibt die alte Kuppel (Fallback).

using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship
{
    internal static class SkyCube
    {
        private const int N = 1024;            // Seitenlänge Aufnahme und Würfel
        private const float MirrorEl = 9f;     // Spiegel-Linie (Grad über dem Horizont)

        // Aufnahme-Richtungen (wie die Kuppel): +X, -X, +Z, -Z, oben
        private static readonly (Vector3 f, Vector3 u)[] shots =
        {
            (Vector3.right, Vector3.up), (Vector3.left, Vector3.up), (Vector3.forward, Vector3.up), (Vector3.back, Vector3.up), (Vector3.up, Vector3.forward)
        };
        // Würfelseiten in Unity-Reihenfolge (+X, -X, +Y, -Y, +Z, -Z): Blickrichtung, Bild-rechts, Bild-oben (von innen gesehen)
        private static readonly (Vector3 f, Vector3 r, Vector3 u)[] cubeFaces =
        {
            (Vector3.right,   Vector3.back,    Vector3.up),
            (Vector3.left,    Vector3.forward, Vector3.up),
            (Vector3.up,      Vector3.right,   Vector3.back),
            (Vector3.down,    Vector3.right,   Vector3.forward),
            (Vector3.forward, Vector3.right,   Vector3.up),
            (Vector3.back,    Vector3.left,    Vector3.up),
        };

        // 0 = Zeile 0 unten, 1 = Zeile 0 oben (Standard, Unity-Würfel liegen "auf dem Kopf"), 2/3 zusätzlich waagrecht gespiegelt.
        internal static int Flip = 1;
        internal static bool Active => cube != null && hdri != null && hdri.hdriSky.value == cube;
        internal static bool Failed;

        private enum St { Idle, Wait, Capture, Readback, Compute, Calibrate, Done }
        private static St st = St.Idle;
        private static HDRISky hdri;
        private static Texture original;
        private static float origMult = 1f, waitUntil, holdRot = float.NaN;
        private static SkyIntensityMode origMode;
        private static float cubeMult = 1f;
        private static bool origModeOverride;
        private static int step, calRounds;
        private static Camera cam;
        private static readonly RenderTexture[] rt = new RenderTexture[5];
        private static Color[][] src;
        private static ushort[][] outFaces;
        private static Task job;
        private static Cubemap cube;
        private static double topBefore;

        /// <summary>Jedes Bild aus SpaceSky.Tick. Gibt true zurück, wenn der Würfel-Himmel aktiv ist (Kuppel dann aus).</summary>
        internal static bool Tick(HDRISky h, Camera player)
        {
            if (Failed || h == null || player == null) return false;
            try
            {
                if (h != hdri) { hdri = h; if (st == St.Done && h.hdriSky.value != cube) st = St.Idle; }
                // Himmelsdrehung für die Aufnahme festhalten (läuft nach AbstractSkyBox.Update, gilt also für dieses Bild)
                if (!float.IsNaN(holdRot)) { h.rotation.overrideState = true; h.rotation.value = holdRot; }
                switch (st)
                {
                    case St.Idle:
                        if (cube != null && h.hdriSky.value == cube) { st = St.Done; break; }
                        if (cube != null)
                        {
                            // gleiches HDRI-Objekt neu geladen (z. B. nach Szenenwechsel): fertigen Würfel wieder einhängen
                            if (original == null || h.hdriSky.value == original) { Attach(h, keepMult: true); st = St.Done; break; }
                        }
                        st = St.Wait; waitUntil = Time.time + 4f;   // Himmel/Belichtung im Orbit erst ankommen lassen
                        break;
                    case St.Wait:
                        if (Time.time < waitUntil) break;
                        original = h.hdriSky.value; origMult = h.multiplier.value; origMode = h.skyIntensityMode.value; origModeOverride = h.skyIntensityMode.overrideState;
                        LethalFlowPlugin.Log.LogInfo($"Ein Himmel: Original-Himmel {original?.name}, Helligkeits-Art {origMode}, Multiplikator {origMult:0.000}, Belichtung {h.exposure.value:0.00}, Lux {h.desiredLuxValue.value:0.000}/{h.upperHemisphereLuxValue.value:0.0000}.");
                        MakeCam(player);
                        holdRot = 0f; h.rotation.overrideState = true; h.rotation.value = 0f;
                        step = 0; st = St.Capture;
                        break;
                    case St.Capture:
                        if (step < 5)
                        {
                            Shoot(rt[step], shots[step].f, shots[step].u, player);
                            step++;
                            break;
                        }
                        // 0.73.3: Bilder per AsyncGPUReadback holen (vorher 5× ReadPixels + GetPixels im selben Bild = 1,5-s-Ruckler
                        // und 80 MB Müll, LagProbe 0.73.3). Umrechnen + Mittelwert + Würfel laufen danach im Hintergrund.
                        cam.enabled = false;
                        holdRot = float.NaN;   // Drehung wieder freigeben
                        raw = new ushort[5][]; rbLeft = 5; rbFail = false;
                        for (int i = 0; i < 5; i++) RequestRaw(rt[i], i);
                        st = St.Readback;
                        break;
                    case St.Readback:
                        if (rbFail) throw new Exception("GPU-Auslesen fehlgeschlagen");
                        if (rbLeft > 0) break;
                        {
                            var r5 = raw; raw = null; int flip = Flip;
                            job = Task.Run(() =>
                            {
                                var cs = new Color[5][];
                                for (int i = 0; i < 5; i++) cs[i] = ToColors(r5[i]);
                                topBefore = Mean(cs[4]);
                                outFaces = Compute(cs, flip);
                            });
                        }
                        st = St.Compute;
                        break;
                    case St.Compute:
                        if (!job.IsCompleted) break;
                        if (job.IsFaulted) throw job.Exception ?? new Exception("Rechnen fehlgeschlagen");
                        BuildCube();
                        src = null;
                        Attach(h, keepMult: false);
                        calRounds = 0; step = 0; st = St.Calibrate; waitUntil = Time.time + 0.5f;
                        break;
                    case St.Calibrate:
                        // Helligkeit nachmessen: gleiche Kamera, gleiche Richtung (oben), Drehung 0 → muss wie vorher aussehen
                        if (Time.time < waitUntil) break;
                        if (step == 0) { holdRot = 0f; h.rotation.value = 0f; step = 1; break; }   // ein Bild mit Drehung 0 abwarten
                        if (step == 1) { Shoot(rt[4], shots[4].f, shots[4].u, player); step = 2; break; }
                        if (step == 2) { cam.enabled = false; holdRot = float.NaN; raw = new ushort[5][]; rbLeft = 1; rbFail = false; RequestRaw(rt[4], 4); step = 3; break; }
                        if (rbFail) throw new Exception("GPU-Auslesen fehlgeschlagen");
                        if (rbLeft > 0) break;
                        double after = Mean(ToColors(raw[4])); raw = null;
                        double ratio = topBefore > 1e-6 ? after / topBefore : 1.0;
                        LethalFlowPlugin.Log.LogInfo($"Ein Himmel: Helligkeit vorher {topBefore:0.00000}, mit Würfel {after:0.00000} (×{ratio:0.000}), Multiplikator {h.multiplier.value:0.000}.");
                        if (ratio > 0.0001 && Math.Abs(ratio - 1.0) > 0.03 && calRounds < 3)
                        {
                            h.multiplier.overrideState = true;
                            h.multiplier.value = (float)(h.multiplier.value / ratio);
                            calRounds++; step = 0; waitUntil = Time.time + 0.5f;
                            break;
                        }
                        st = St.Done; cubeMult = h.multiplier.value;
                        LethalFlowPlugin.Log.LogInfo($"Ein Himmel: fertig – ein kompletter Würfel-Himmel ({N} px, unten gespiegelt ab {MirrorEl}°, Ausrichtung {Flip}), Multiplikator {h.multiplier.value:0.000} (vorher {origMult:0.000}).");
                        break;
                }
                return st == St.Done || st == St.Calibrate;
            }
            catch (Exception e)
            {
                Failed = true; holdRot = float.NaN;
                if (cam != null) cam.enabled = false;
                try { if (original != null && h.hdriSky.value == cube) Restore(h); } catch { }
                LethalFlowPlugin.Log.LogError("Ein Himmel: fehlgeschlagen, bleibt bei der Spiegel-Kuppel: " + e);
                return false;
            }
        }

        /// <summary>0.73.3: Spiel verlassen, während der Würfel noch entsteht – Aufnahme abbrechen, Drehung freigeben,
        /// beim nächsten Orbit neu anfangen (sonst bleibt die Himmelsdrehung festgehalten und die Kuppel an).</summary>
        internal static void Reset()
        {
            holdRot = float.NaN; raw = null;
            if (cam != null) { cam.enabled = false; cam.gameObject.SetActive(false); }   // im Menü nicht aktiv lassen
            if (st != St.Done && st != St.Idle) st = St.Idle;
            hdri = null;
        }

        /// <summary>AutoTest: Original-Himmel zurück (zum Vergleich).</summary>
        internal static void TestRestore()
        {
            if (hdri == null || original == null) return;
            Restore(hdri);
        }

        /// <summary>AutoTest: mit anderer Ausrichtung neu bauen.</summary>
        internal static void TestRebuild(int flip)
        {
            Flip = flip; Failed = false;
            if (hdri != null && original != null) Restore(hdri);
            if (cube != null) { Object.Destroy(cube); cube = null; }
            st = St.Idle;
        }

        // 0.70.1: Der Würfel enthält die Himmels-Helligkeit schon fertig (so wie sie gezeichnet wurde). Das Original-HDRI nutzt
        // aber eine eigene Helligkeits-Art (Lux bzw. Belichtung, Test 0.70.0: ×3,3 zu hell, Multiplikator wirkte nicht).
        // Darum für den Würfel: Art "Multiplikator" mit 1 = Bild 1:1.
        private static void Attach(HDRISky h, bool keepMult)
        {
            h.hdriSky.overrideState = true;
            h.hdriSky.value = cube;
            h.skyIntensityMode.overrideState = true;
            h.skyIntensityMode.value = SkyIntensityMode.Multiplier;
            h.multiplier.overrideState = true;
            h.multiplier.value = keepMult ? cubeMult : 1f;
        }

        private static void Restore(HDRISky h)
        {
            h.hdriSky.value = original;
            h.multiplier.value = origMult;
            h.skyIntensityMode.value = origMode;
            h.skyIntensityMode.overrideState = origModeOverride;
        }

        // ---------- Aufnahme ----------
        private static void MakeCam(Camera player)
        {
            for (int i = 0; i < 5; i++)
                if (rt[i] == null) { rt[i] = new RenderTexture(N, N, 16, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { name = "LF Ein Himmel " + i, wrapMode = TextureWrapMode.Clamp }; rt[i].Create(); }
            if (cam != null) return;
            var go = new GameObject("LethalFlow_EinHimmel_Kamera");
            Object.DontDestroyOnLoad(go);
            cam = go.AddComponent<Camera>();
            cam.CopyFrom(player);
            var data = go.AddComponent<HDAdditionalCameraData>();
            var srcData = player.GetComponent<HDAdditionalCameraData>();
            if (srcData != null) srcData.CopyTo(data);
            data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
            data.customRenderingSettings = true;
            // ohne Nachbearbeitung und mit fester Belichtung: die Bilder enthalten dann genau die Himmels-Helligkeit
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.Postprocess] = true;
            data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.Postprocess, false);
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.ExposureControl] = true;
            data.renderingPathCustomFrameSettings.SetEnabled(FrameSettingsField.ExposureControl, false);
            cam.cullingMask = 0;
            cam.fieldOfView = 90f;
            cam.aspect = 1f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 2000f;
            cam.enabled = false;
        }

        private static void Shoot(RenderTexture target, Vector3 f, Vector3 u, Camera player)
        {
            var sor = StartOfRound.Instance;
            cam.targetTexture = target;
            cam.transform.position = sor != null && sor.elevatorTransform != null ? sor.elevatorTransform.position + Vector3.up * 3f : player.transform.position;
            cam.transform.rotation = Quaternion.LookRotation(f, u);
            cam.cullingMask = 0;
            if (!cam.gameObject.activeSelf) cam.gameObject.SetActive(true);
            cam.enabled = true;
        }

        // 0.73.3: asynchrones Auslesen (kein Warten auf die Grafikkarte im Hauptthread)
        private static ushort[][] raw;
        private static int rbLeft;
        private static bool rbFail;

        private static void RequestRaw(RenderTexture r, int idx)
        {
            AsyncGPUReadback.Request(r, 0, TextureFormat.RGBAHalf, req =>
            {
                try
                {
                    if (req.hasError || raw == null) { rbFail = true; return; }
                    raw[idx] = req.GetData<ushort>().ToArray();
                }
                catch { rbFail = true; }
                finally { rbLeft--; }
            });
        }

        /// <summary>RGBAHalf-Rohdaten → Color[] (Hintergrund-Thread, eigene Halb-Float-Umrechnung ohne Unity-Aufrufe).</summary>
        private static Color[] ToColors(ushort[] d)
        {
            if (halfTable == null) { var t = new float[65536]; for (int k = 0; k < 65536; k++) t[k] = Half((ushort)k); halfTable = t; }
            var ht = halfTable;
            int n = d.Length / 4;
            var px = new Color[n];
            for (int i = 0; i < n; i++) px[i] = new Color(ht[d[i * 4]], ht[d[i * 4 + 1]], ht[d[i * 4 + 2]], ht[d[i * 4 + 3]]);
            return px;
        }

        private static float[] halfTable;
        private static float Half(ushort h)
        {
            int sign = (h >> 15) & 1, exp = (h >> 10) & 0x1F, man = h & 0x3FF;
            float v;
            if (exp == 0) v = man * (1f / 16777216f);                 // subnormal: man · 2^-24
            else if (exp == 31) v = man == 0 ? float.PositiveInfinity : float.NaN;
            else v = (1f + man / 1024f) * (float)Math.Pow(2, exp - 15);
            return sign == 1 ? -v : v;
        }

        private static double Mean(Color[] px)
        {
            double s = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 7) { var c = px[i]; s += c.r * 0.3 + c.g * 0.59 + c.b * 0.11; n++; }
            return n > 0 ? s / n : 0;
        }

        // ---------- Würfel rechnen (Hintergrund-Thread, keine Unity-Objekte) ----------
        private static ushort[][] Compute(Color[][] s, int flip)
        {
            var res = new ushort[6][];
            float m = MirrorEl * Mathf.Deg2Rad;
            for (int f = 0; f < 6; f++)
            {
                var (fw, r, u) = cubeFaces[f];
                var px = new ushort[N * N * 4];
                for (int y = 0; y < N; y++)
                {
                    float v = (y + 0.5f) / N * 2f - 1f;
                    if (flip == 1 || flip == 3) v = -v;           // Zeile 0 = oben
                    for (int x = 0; x < N; x++)
                    {
                        float h = (x + 0.5f) / N * 2f - 1f;
                        if (flip >= 2) h = -h;
                        Vector3 d = (fw + r * h + u * v).normalized;
                        // unter der Spiegel-Linie: Himmel bei Höhe 2·M − el (gleiche Himmelsrichtung)
                        float el = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f));
                        if (el < m)
                        {
                            float em = 2f * m - el;
                            float hl = Mathf.Sqrt(d.x * d.x + d.z * d.z);
                            Vector3 hz = hl > 1e-6f ? new Vector3(d.x / hl, 0f, d.z / hl) : Vector3.forward;
                            d = hz * Mathf.Cos(em) + Vector3.up * Mathf.Sin(em);
                        }
                        Color c = Sample(s, d);
                        int o = (y * N + x) * 4;
                        px[o] = Half(c.r); px[o + 1] = Half(c.g); px[o + 2] = Half(c.b); px[o + 3] = 0x3C00;   // 1.0
                    }
                }
                res[f] = px;
            }
            return res;
        }

        // float → half (eigene Umrechnung, Mathf.FloatToHalf ist ein Engine-Aufruf und gehört nicht in den Thread)
        private static ushort Half(float f)
        {
            if (!(f > 0f)) return 0;            // negativ/NaN → 0 (Himmel ist nie negativ)
            if (f > 65000f) f = 65000f;
            int bits = BitConverter.ToInt32(BitConverter.GetBytes(f), 0);
            int exp = ((bits >> 23) & 0xFF) - 127 + 15;
            int man = bits & 0x7FFFFF;
            if (exp <= 0)
            {
                if (exp < -10) return 0;
                man |= 0x800000;
                return (ushort)(man >> (14 - exp));
            }
            return (ushort)((exp << 10) | (man >> 13));
        }

        private static Color Sample(Color[][] s, Vector3 p)
        {
            int f = Face(p);
            var (fw, up) = shots[f];
            Vector3 right = Vector3.Cross(up, fw);
            float z = Mathf.Max(1e-4f, Vector3.Dot(p, fw));
            float u = 0.5f + 0.5f * Vector3.Dot(p, right) / z, v = 0.5f + 0.5f * Vector3.Dot(p, up) / z;
            // bilinear
            float fx = Mathf.Clamp(u * N - 0.5f, 0f, N - 1.001f), fy = Mathf.Clamp(v * N - 0.5f, 0f, N - 1.001f);
            int x0 = (int)fx, y0 = (int)fy; float tx = fx - x0, ty = fy - y0;
            var a = s[f];
            Color c00 = a[y0 * N + x0], c10 = a[y0 * N + x0 + 1], c01 = a[(y0 + 1) * N + x0], c11 = a[(y0 + 1) * N + x0 + 1];
            return Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), ty);
        }

        private static int Face(Vector3 p)
        {
            float ax = Mathf.Abs(p.x), ay = p.y, az = Mathf.Abs(p.z);
            if (ay >= ax && ay >= az) return 4;
            if (ax >= az) return p.x > 0 ? 0 : 1;
            return p.z > 0 ? 2 : 3;
        }

        private static void BuildCube()
        {
            if (cube != null) Object.Destroy(cube);
            cube = new Cubemap(N, TextureFormat.RGBAHalf, true) { name = "LethalFlow Ein Himmel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            for (int f = 0; f < 6; f++) cube.SetPixelData(outFaces[f], 0, (CubemapFace)f);
            cube.Apply(true, false);
            outFaces = null;
        }
    }
}

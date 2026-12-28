// Gameplay-Modul: Leuchtspuren (0.31; Idee von Glow Steps (NicholaScott), eigener Code; 0.84: eigene Fußspur-Bilder)
// Original: Fußspuren leuchten im Gebäude, eigene nur beim Sprinten, alle immer sichtbar (20 m), 60 s lang.
// LethalFlow-Fassung (Gruppe 6):
//  - eigene Schritte im Gebäude werden IMMER gemerkt (auch Gehen/Schleichen) und halten länger ("Eigene Spuren (s)", 600),
//    damit es einen Weg zurück zum Eingang gibt; Mitspieler-Spuren wie im Original (60 s, Farbe aus der Steam-ID),
//  - sichtbar nur, wenn "Immer sichtbar" an ist ODER Jarvis sie zeigt ("zeig mir den Rückweg", "wir sind verloren",
//    "wir müssen hier raus") – dann eine Minute lang ("Jarvis-Dauer (s)"), am Ende sanft ausgeblendet.
// Rein lokal: jeder PC sieht die Schritte, die er selbst hört (PlayFootstepSound läuft für alle Spieler). Kein Netzwerk.

using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class GlowTrails
    {
        internal static bool Active;
        internal static ConfigEntry<bool> always, others;
        internal static ConfigEntry<float> ownLife, otherLife, distance, revealTime;
        internal static ConfigEntry<string> ownColor;
        internal static float RevealUntil;
        internal static readonly Dictionary<string, Texture2D> Tex = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<ulong, float> leftFoot = new Dictionary<ulong, float>();
        private static int mask;
        private static float lastOwn;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            always = c.Bind("Leuchtspuren", "Immer sichtbar", false, "An: Spuren im Gebäude leuchten immer (wie das Original). Aus: nur, wenn Jarvis den Rückweg zeigt.");
            others = c.Bind("Leuchtspuren", "Mitspieler-Spuren", true, "Auch die Schritte der Mitspieler leuchten (jeder in seiner Farbe).");
            ownLife = c.Bind("Leuchtspuren", "Eigene Spuren (s)", 600f, new ConfigDescription("So lange bleiben deine eigenen Schritte gemerkt.", new AcceptableValueRange<float>(30f, 1800f)));
            otherLife = c.Bind("Leuchtspuren", "Mitspieler-Spuren (s)", 60f, new ConfigDescription("So lange bleiben Schritte der Mitspieler gemerkt.", new AcceptableValueRange<float>(10f, 600f)));
            distance = c.Bind("Leuchtspuren", "Sichtweite (m)", 20f, new ConfigDescription("Bis zu dieser Entfernung leuchten die Spuren.", new AcceptableValueRange<float>(5f, 60f)));
            revealTime = c.Bind("Leuchtspuren", "Jarvis-Dauer (s)", 60f, new ConfigDescription("So lange zeigt Jarvis die Spuren auf Zuruf.", new AcceptableValueRange<float>(10f, 300f)));
            ownColor = c.Bind("Leuchtspuren", "Eigene Farbe", "1AFF1A", "Farbe deiner eigenen Spuren als Hex (RRGGBB).");

            var dir = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "glowsteps");
            foreach (var k in new[] { "LHeavy", "LMedium", "LLight", "RHeavy", "RMedium", "RLight" })
            {
                var p = Path.Combine(dir, k + ".png");
                if (!File.Exists(p)) throw new FileNotFoundException("Textur fehlt: assets/glowsteps/" + k + ".png");
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                ImageConversion.LoadImage(t, File.ReadAllBytes(p));
                t.name = "LFGlow" + k;
                Object.DontDestroyOnLoad(t);
                Tex[k] = t;
            }
            mask = LayerMask.GetMask("Room", "Railing", "Default");
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(PlayerControllerB), "PlayFootstepSound"),
                prefix: new HarmonyMethod(typeof(GlowTrails), nameof(Footstep)));
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Leuchtspuren: aktiv.");
        }

        /// <summary>Jarvis: Spuren für die eingestellte Zeit zeigen.</summary>
        internal static void Reveal() { RevealUntil = Time.time + RevealSeconds; TrailManager.Ensure(); }

        // 0.69 Skill-Tree: Brotkrumen (AUS-9.1) = eigene Spuren auf Jarvis-Zuruf, Spurenleser (AUS-9.2) = + Mitspieler, 120 s,
        // Pfadfinder (AUS-9.3) = eigene Spuren immer sichtbar, 10 m weit.
        internal static float RevealSeconds => Skills.Skills.Active ? (Skills.Skills.Has("AUS-9.2") ? 120f : 60f) : revealTime.Value;
        internal static bool OthersOn => Skills.Skills.Active ? Skills.Skills.Has("AUS-9.2") : others.Value;
        internal static bool AlwaysOn => Skills.Skills.Active ? Skills.Skills.Has("AUS-9.3") : always.Value;

        internal static Color OwnColor()
        {
            var s = (ownColor.Value ?? "").Trim().TrimStart('#');
            return ColorUtility.TryParseHtmlString("#" + s, out var col) ? col : new Color(0.1f, 1f, 0.1f);
        }

        public static void Footstep(PlayerControllerB __instance)
        {
            try
            {
                if (__instance == null || !__instance.isInsideFactory || !__instance.isPlayerControlled) return;
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                bool own = __instance == me;
                if (!own && !OthersOn) return;
                if (own) { if (Time.time - lastOwn < 0.12f) return; lastOwn = Time.time; }   // doppelte Aufrufe pro Schritt abfangen
                int strength = !own ? 2 : __instance.isSprinting ? 3 : (__instance.isCrouching || __instance.isExhausted || __instance.isMovementHindered != 0) ? 1 : 2;
                ulong id = __instance.playerSteamId != 0 ? __instance.playerSteamId : __instance.playerClientId + 1;
                if (!leftFoot.TryGetValue(id, out float side)) side = -1f;
                var tr = __instance.transform;
                if (!Physics.Raycast(new Ray(tr.position + tr.right * 0.2f * side + Vector3.up * 0.3f, Vector3.down), out var hit, 10f, mask, QueryTriggerInteraction.Ignore)) return;
                if (Green.GreenBuilding.InLift(tr.position) || Green.GreenBuilding.InLift(hit.point + Vector3.up * 0.1f)) return;   // blieben beim Fahren in der Luft stehen
                Color col = own ? (Signature.Mine() ?? OwnColor()) : (Signature.Of(__instance) ?? new Color(((id >> 16) & 0xFF) / 255f, ((id >> 8) & 0xFF) / 255f, (id & 0xFF) / 255f));   // 0.71 KOS-9
                if (!own && col.maxColorComponent < 0.35f) col = Color.Lerp(col, Color.white, 0.5f);   // zu dunkle Steam-Farben aufhellen
                TrailManager.Ensure().Add(new Step
                {
                    pos = hit.point + hit.normal * 0.002f,
                    rot = Quaternion.LookRotation(-tr.forward, hit.normal),
                    dieAt = Time.time + (own ? ownLife.Value : otherLife.Value),
                    tex = (side <= 0f ? "L" : "R") + (strength >= 3 ? "Heavy" : strength >= 2 ? "Medium" : "Light"),
                    color = col,
                    own = own,
                });
                leftFoot[id] = -side;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Leuchtspuren: " + e.Message); }
        }

        internal class Step
        {
            public Vector3 pos; public Quaternion rot; public float dieAt; public string tex; public Color color;
            public bool own; public GameObject shown; public Material mat;
        }
    }

    internal sealed class TrailManager : MonoBehaviour
    {
        private static TrailManager inst;
        private readonly List<GlowTrails.Step> steps = new List<GlowTrails.Step>();
        private readonly Stack<GameObject> pool = new Stack<GameObject>();
        private Material baseMat;
        private float next;
        private static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseColorMap");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        internal static TrailManager Ensure()
        {
            if (inst != null) return inst;
            var go = new GameObject("LFLeuchtspuren");
            DontDestroyOnLoad(go);
            return inst = go.AddComponent<TrailManager>();
        }

        internal void Add(GlowTrails.Step s) { if (steps.Count < 6000) steps.Add(s); }

        private Material Base()
        {
            if (baseMat != null) return baseMat;
            var cat = GameObject.Find("Environment/HangarShip/CatwalkShip");
            var r = cat != null ? cat.GetComponent<Renderer>() : null;
            if (r == null || r.sharedMaterial == null) return null;
            baseMat = new Material(r.sharedMaterial);
            baseMat.SetTexture("_NormalMap", null);
            baseMat.SetFloat("_EmissiveColorMode", 1f);
            baseMat.SetFloat("_EmissiveExposureWeight", 1f);
            baseMat.mainTextureScale = Vector2.one;
            baseMat.color = Color.white;
            return baseMat;
        }

        private void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.1f;
            var sor = StartOfRound.Instance;
            if (sor == null || sor.inShipPhase) { if (steps.Count > 0) Clear(); return; }
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            Transform eye = me == null ? null : me.isPlayerDead && me.spectatedPlayerScript != null ? me.spectatedPlayerScript.playerEye : me.playerEye;
            float now = Time.time;
            bool revealing = now < GlowTrails.RevealUntil, always = GlowTrails.AlwaysOn;
            bool visible = eye != null && (always || revealing);
            float reveal = always ? 1f : Mathf.Clamp01((GlowTrails.RevealUntil - now) / 5f);
            float fall = GlowTrails.distance.Value;
            bool onlyOwn = false;
            if (Skills.Skills.Active && always && !revealing) { fall = 10f; onlyOwn = true; reveal = 1f; }   // Pfadfinder: nur eigene, 10 m
            var bm = visible ? Base() : null;
            for (int i = steps.Count - 1; i >= 0; i--)
            {
                var s = steps[i];
                float left = s.dieAt - now;
                if (left <= 0f) { Hide(s); steps.RemoveAt(i); continue; }
                if (bm == null) { Hide(s); continue; }
                if (onlyOwn && !s.own) { Hide(s); continue; }
                float d = Vector3.Distance(s.pos, eye.position);
                if (d > fall) { Hide(s); continue; }
                float k = Mathf.Min(Mathf.Clamp01(left / 30f), Mathf.Pow(Mathf.Clamp01(2f - d / fall), 4f)) * reveal;
                if (s.shown == null) Show(s, bm);
                s.mat.SetVector(Emissive, new Vector4(s.color.r, s.color.g, s.color.b, 1f) * k);
            }
        }

        private void Show(GlowTrails.Step s, Material bm)
        {
            var go = pool.Count > 0 ? pool.Pop() : null;
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Plane);   // wie Original (PrimitiveType 4 = Plane, 10 m, liegt in XZ)
                go.name = "LFSpur";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                go.GetComponent<Renderer>().material = new Material(bm);
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            go.SetActive(true);
            go.transform.SetPositionAndRotation(s.pos, s.rot);   // y = Boden-Normale, z = gegen Laufrichtung (wie Original)
            go.transform.localScale = Vector3.one / 15f;
            var m = go.GetComponent<Renderer>().material;
            if (GlowTrails.Tex.TryGetValue(s.tex, out var t)) { m.SetTexture(MainTex, t); m.SetTexture(BaseMap, t); }
            s.shown = go; s.mat = m;
        }

        private void Hide(GlowTrails.Step s)
        {
            if (s.shown == null) return;
            s.shown.SetActive(false);
            if (pool.Count < 400) pool.Push(s.shown); else Destroy(s.shown);
            s.shown = null; s.mat = null;
        }

        private void Clear()
        {
            foreach (var s in steps) Hide(s);
            steps.Clear();
        }
    }
}

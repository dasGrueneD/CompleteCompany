// Winterlook: Schnee auf Häusern, Felsen und Bäumen. Ein einziger großer HDRP-Decal-Projektor schaut senkrecht auf den Mond
// und legt das Schneebild auf alles, was nach oben zeigt (AngleFade). Welche Objekte er trifft, steuert die Decal-Ebene 3:
// Das Spiel nutzt sie nicht, nur feste Teile des Mondes bekommen sie. Spieler, Monster, Items und Schiff bleiben frei.
// Rahmenbedingungen im Spiel geprüft (Asset): Decal-Ebenen an, Reichweite 1000 m, in der Spielerkamera eingeschaltet.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class SnowCover
    {
        private const uint Bit = (uint)DecalLayerEnum.DecalLayer3 << 8;   // Decal-Ebenen liegen in Bit 8 bis 15 der Rendering-Ebenen
        private static readonly HashSet<Renderer> seen = new HashSet<Renderer>();
        private static readonly List<Renderer> marked = new List<Renderer>();
        private static readonly List<Terrain> terrains = new List<Terrain>();
        private static int sceneDone = -1;
        private static bool afterLanding, warned;
        private static int roofed;   // über beide Durchgänge gezählt
        private static DecalProjector projector;
        private static Material mat;

        internal static void Refresh(StartOfRound sor, bool run)
        {
            run &= sor != null && WinterLook.cover.Value;
            var scene = run ? SnowGround.Moon(sor) : default;
            if (sceneDone != -1 && (!run || !scene.IsValid() || scene.handle != sceneDone)) Restore();
            if (!run || !scene.IsValid() || !scene.isLoaded) return;
            if (sceneDone == -1) { sceneDone = scene.handle; afterLanding = sor.shipHasLanded; Apply(scene); }
            // Kürbisse, Felsbrocken und Ähnliches verteilt das Spiel erst nach dem Laden
            else if (!afterLanding && sor.shipHasLanded) { afterLanding = true; Apply(scene); }
        }

        private static void Apply(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var all = new List<MeshRenderer>();
            foreach (var root in roots) all.AddRange(root.GetComponentsInChildren<MeshRenderer>(true));
            foreach (var r in all)
                if (r.gameObject.layer == 8 && r.CompareTag("Snow") && r.bounds.size.x > 50f && r.bounds.size.z > 50f) return;   // Schneemonde bleiben wie sie sind

            if (projector == null && !MakeProjector()) return;
            foreach (var r in all)
            {
                if (!r.gameObject.activeInHierarchy || !r.enabled || !seen.Add(r) || r.bounds.center.y < -90f || SnowGround.IsGround(r) || Moves(r) || InShip(r.bounds.center)) continue;
                if (Covered(r.bounds)) { roofed++; continue; }
                r.renderingLayerMask |= Bit;
                marked.Add(r);
            }
            foreach (var root in roots)
                foreach (var t in root.GetComponentsInChildren<Terrain>(true))
                    if (!terrains.Contains(t)) { t.renderingLayerMask |= Bit; terrains.Add(t); }   // gilt auch für die Bäume des Terrains
            Place();
            LethalFlowPlugin.Log.LogInfo($"Winterlook: Schnee auf {marked.Count} Objekten von {scene.name}, {roofed} unter Dach ausgelassen.");
        }

        // Türen, Lieferrakete, Aufzüge (Animator), Fahrzeuge (Rigidbody), Items und Monster. Ein NetworkObject sagt nichts aus:
        // „Environment“ und „Map“, unter denen fast alles hängt, haben selbst eins.
        private static bool Moves(Renderer r) =>
            r.GetComponentInParent<Animator>() != null || r.GetComponentInParent<Rigidbody>() != null
            || r.GetComponentInParent<GrabbableObject>() != null || r.GetComponentInParent<EnemyAI>() != null;

        // Auf den Monden liegen flache Teile genau dort, wo später der Schiffsboden ist (Koordinaten des gelandeten Schiffs)
        private static bool InShip(Vector3 p) => p.x > -6f && p.x < 12f && p.z > -19f && p.z < -9f && p.y > -0.3f && p.y < 5f;

        /// <summary>Liegt das Objekt größtenteils unter einem Dach oder Felsen? Neun Strahlen von oben.</summary>
        private static bool Covered(Bounds b)
        {
            const int mask = 1 << 8 | 1 << 0 | 1 << 11;   // Room, Default, Colliders
            int hits = 0;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    var from = new Vector3(b.center.x + b.extents.x * 0.6f * x, b.max.y + 60f, b.center.z + b.extents.z * 0.6f * z);
                    if (Physics.Raycast(from, Vector3.down, 59.7f, mask, QueryTriggerInteraction.Ignore)) hits++;
                }
            return hits >= 6;
        }

        private static void Place()
        {
            if (marked.Count == 0) { projector.gameObject.SetActive(false); return; }
            var b = marked[0].bounds;
            foreach (var r in marked) if (r != null) b.Encapsulate(r.bounds);
            // Himmelskulissen in weiter Ferne sollen den Kasten nicht sprengen (Reichweite 1000 m)
            float top = Mathf.Min(b.max.y, 250f) + 5f, bottom = Mathf.Max(b.min.y, -90f);
            float w = Mathf.Min(b.size.x + 10f, 1200f), d = Mathf.Min(b.size.z + 10f, 1200f);
            projector.transform.SetPositionAndRotation(new Vector3(Mathf.Clamp(b.center.x, -300f, 300f), (top + bottom) / 2f, Mathf.Clamp(b.center.z, -300f, 300f)), Quaternion.Euler(90f, 0f, 0f));
            projector.pivot = Vector3.zero;
            projector.size = new Vector3(w, d, top - bottom);
            projector.uvScale = new Vector2(w / 3f, d / 3f);   // Schneebild alle 3 m
            projector.gameObject.SetActive(true);
        }

        private static bool MakeProjector()
        {
            // Vorlage ist der Treibsand: er überschreibt Farbe, Normale, Metall und Glanz. Diese Shader-Variante ist also im Spiel enthalten.
            var prefab = RoundManager.Instance != null ? RoundManager.Instance.quicksandPrefab : null;
            var src = prefab != null ? prefab.GetComponentInChildren<DecalProjector>(true) : null;
            if (src == null || src.material == null)
            {
                if (!warned) LethalFlowPlugin.Log.LogWarning("Winterlook: keine Decal-Vorlage gefunden, Häuser und Felsen bleiben ohne Schnee.");
                warned = true;
                return false;
            }
            if (mat == null)
            {
                mat = new Material(src.material) { name = "LFWinterDecke" };
                mat.SetTexture("_BaseColorMap", WinterAssets.Snow);
                mat.SetTexture("_NormalMap", null);
                var mask = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { name = "LFWinterDecalMaske" };
                var c = new Color(0f, 1f, 1f, 0.15f);   // Metall, Umgebung, Deckkraft, Glanz
                mask.SetPixels(new[] { c, c, c, c }); mask.Apply();
                Object.DontDestroyOnLoad(mask);
                mat.SetTexture("_MaskMap", mask);
                mat.SetColor("_BaseColor", Color.white);
                foreach (var (k, v) in new[] { ("_DecalBlend", 1f), ("_DecalMaskMapBlueScale", 1f), ("_MetallicRemapMin", 0f), ("_MetallicRemapMax", 1f), ("_SmoothnessRemapMin", 0f), ("_SmoothnessRemapMax", 1f), ("_DrawOrder", -5f) })
                    if (mat.HasProperty(k)) mat.SetFloat(k, v);   // DrawOrder: Blut und Sprühfarbe bleiben über dem Schnee
                Object.DontDestroyOnLoad(mat);
            }
            var go = new GameObject("LFWinterDecke");
            go.SetActive(false);
            Object.DontDestroyOnLoad(go);
            projector = go.AddComponent<DecalProjector>();
            projector.material = mat;
            projector.decalLayerMask = DecalLayerEnum.DecalLayer3;
            projector.scaleMode = DecalScaleMode.ScaleInvariant;
            projector.drawDistance = 1000f;
            projector.fadeScale = 1f;
            projector.startAngleFade = 40f;   // bis 40° geneigt voll, ab 62° nichts mehr
            projector.endAngleFade = 62f;
            projector.affectsTransparency = false;
            return true;
        }

        private static void Restore()
        {
            foreach (var r in marked) if (r != null) r.renderingLayerMask &= ~Bit;
            foreach (var t in terrains) if (t != null) t.renderingLayerMask &= ~Bit;
            marked.Clear(); seen.Clear(); terrains.Clear();
            sceneDone = -1; roofed = 0;
            if (projector != null) projector.gameObject.SetActive(false);
        }
    }
}

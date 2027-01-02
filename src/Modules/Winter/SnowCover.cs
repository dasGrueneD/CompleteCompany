// Winterlook: Schnee auf Häusern, Felsen und Bäumen. Ein einziger großer HDRP-Decal-Projektor schaut senkrecht auf den Mond
// und legt Weiß auf alles, was nach oben zeigt (AngleFade). Welche Objekte er trifft, steuert die Decal-Ebene 3:
// Das Spiel nutzt sie nicht, nur feste Teile des Mondes bekommen sie. Spieler, Monster, Items und Schiff bleiben frei.
// Rahmenbedingungen im Spiel geprüft (Asset): Decal-Ebenen an, Reichweite 1000 m, in der Spielerkamera eingeschaltet.
// HDRP zeichnet ein Decal über die Rückseiten seines Kastens. Was davon hinter der Sichtweite der Kamera liegt (Spieler: 400 m),
// fällt weg, und mit ihm der Schnee auf allem davor. Deshalb dreht sich der Kasten mit der Kamera und endet vorn kurz vor der Sichtweite.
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
            if (marked.Count + terrains.Count == 0) KeepClear();
            FixShaders();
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
            LethalFlowPlugin.Log.LogInfo($"Winterlook: Schnee auf {marked.Count} Objekten von {scene.name}, {roofed} unter Dach ausgelassen.");
        }

        /// <summary>Teile anderer Mods, die alle Ebenen tragen, bekämen sonst Schnee. Gilt auch für Vorlagen, also für später Erzeugtes.</summary>
        private static void KeepClear()
        {
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>())
                if ((r.renderingLayerMask & Bit) != 0) r.renderingLayerMask &= ~Bit;
        }

        private const string Lit = "HDRP/Lit";
        // Schalter, für die der HDRP/Lit des Spiels Varianten enthält (aus den Spieldateien, GBuffer). Materialien mit anderen bleiben, wie sie sind.
        private static readonly HashSet<string> known = new HashSet<string>
        {
            "_ALPHATEST_ON", "_DETAIL_MAP", "_DISABLE_DECALS", "_DISABLE_SSR", "_DISABLE_SSR_TRANSPARENT", "_DISPLACEMENT_LOCK_TILING_SCALE", "_DOUBLESIDED_ON",
            "_EMISSIVE_COLOR_MAP", "_HEIGHTMAP", "_MAPPING_TRIPLANAR", "_MASKMAP", "_MATERIAL_FEATURE_IRIDESCENCE", "_MATERIAL_FEATURE_TRANSMISSION", "_NORMALMAP",
            "_NORMALMAP_TANGENT_SPACE", "_PIXEL_DISPLACEMENT", "_PIXEL_DISPLACEMENT_LOCK_OBJECT_SCALE", "_THICKNESSMAP", "_TRANSMISSION_MASK_MAP", "_VERTEX_DISPLACEMENT",
        };
        private static readonly List<(Material mat, Shader old)> swapped = new List<(Material, Shader)>();

        /// <summary>
        /// Jedes Objekt schreibt vor dem Zeichnen seine Decal-Ebenen ins Bild. Mods bringen aber oft einen eigenen HDRP/Lit mit, dem diese
        /// Variante fehlt (MoreCompany: Mützen, Halfter, Uhr). An ihren Bildpunkten bleibt dann der Wert des Bodens dahinter stehen, und sie werden weiß.
        /// Von außen ist das nicht zu erkennen: die Schlüsselwörter sind auch ohne Variante aufgeführt. Deshalb bekommt, solange Schnee liegt,
        /// jedes Material mit fremdem HDRP/Lit den des Spiels.
        /// </summary>
        private static void FixShaders()
        {
            var byShader = new Dictionary<Shader, List<Material>>();   // null = kein HDRP/Lit
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                var s = m.shader;
                if (s == null) continue;
                if (!byShader.TryGetValue(s, out var list)) byShader[s] = list = s.name == Lit ? new List<Material>() : null;
                list?.Add(m);
            }
            // Der des Spiels ist vollständig und wird mit Abstand am meisten benutzt
            Shader game = null;
            foreach (var kv in byShader)
                if (kv.Value != null && (game == null || kv.Value.Count > byShader[game].Count) && kv.Value[0].FindPass("Forward") >= 0 && kv.Value[0].FindPass("MotionVectors") >= 0)
                    game = kv.Key;
            if (game == null) { LethalFlowPlugin.Log.LogWarning("Winterlook: HDRP/Lit des Spiels nicht gefunden, Teile anderer Mods können weiß werden."); return; }

            var done = new SortedSet<string>();
            var left = new SortedSet<string>();
            int n = 0;
            foreach (var kv in byShader)
            {
                if (kv.Value == null || kv.Key == game) continue;
                foreach (var m in kv.Value)
                {
                    if (!System.Array.TrueForAll(m.shaderKeywords, known.Contains)) { left.Add(m.name); continue; }
                    swapped.Add((m, kv.Key));
                    SetShader(m, game);
                    done.Add(m.name);
                    n++;
                }
            }
            if (n + left.Count > 0)
                LethalFlowPlugin.Log.LogInfo($"Winterlook: {n} Materialien anderer Mods gegen Schnee geschützt: {string.Join(", ", done)}. Unverändert: {(left.Count > 0 ? string.Join(", ", left) : "keine")}. HDRP/Lit des Spiels: {byShader[game].Count} Materialien.");
        }

        private static void SetShader(Material m, Shader s)
        {
            int queue = m.renderQueue;   // der Wechsel kann beides zurücksetzen
            var words = m.shaderKeywords;
            m.shader = s;
            m.shaderKeywords = words;
            m.renderQueue = queue;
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

        private const float Side = 900f, Height = 150f, Deepest = -90f;   // darunter liegt das Gebäude

        /// <summary>In jedem Bild nach der Kamera ausrichten. Der Schnee selbst ist einfarbig, deshalb sieht man das Mitdrehen nicht.</summary>
        internal static void Follow(StartOfRound sor)
        {
            if (projector == null) return;
            var pilot = Ship.DronePilot.PilotCam;
            var cam = pilot != null ? pilot : sor != null ? sor.activeCamera : null;
            bool show = sceneDone != -1 && marked.Count + terrains.Count > 0 && cam != null && cam.transform.position.y > Deepest;
            if (projector.gameObject.activeSelf != show) projector.gameObject.SetActive(show);
            if (!show) return;

            var eye = cam.transform.position;
            var ahead = Vector3.Cross(cam.transform.right, Vector3.up).normalized;   // Blickrichtung ohne Neigung, auch senkrecht nach unten gültig
            if (ahead == Vector3.zero) return;
            // Die vorderen Ecken liegen bei jeder Neigung vor der Sichtweite: vor² + hoch² < weit²
            float far = Mathf.Min(cam.farClipPlane, 900f) - 5f;
            float front = Mathf.Sqrt(Mathf.Max(100f, far * far - Height * Height));
            float y = Mathf.Round(eye.y / 10f) * 10f;   // in Stufen, damit sich die Größe selten ändert
            float top = y + Height - 5f, bottom = Mathf.Max(y - Height + 5f, Deepest);
            projector.transform.SetPositionAndRotation(new Vector3(eye.x, (top + bottom) / 2f, eye.z) + ahead * ((front - Side) / 2f), Quaternion.LookRotation(Vector3.down, ahead));
            var size = new Vector3(Side * 2f, front + Side, top - bottom);
            if (projector.size != size) projector.size = size;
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
                mat.SetTexture("_BaseColorMap", Texture2D.whiteTexture);
                mat.SetTexture("_NormalMap", null);
                var mask = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { name = "LFWinterDecalMaske" };
                var c = new Color(0f, 1f, 1f, 0.15f);   // Metall, Umgebung, Deckkraft, Glanz
                mask.SetPixels(new[] { c, c, c, c }); mask.Apply();
                Object.DontDestroyOnLoad(mask);
                mat.SetTexture("_MaskMap", mask);
                mat.SetColor("_BaseColor", new Color32(228, 231, 238, 255));   // Mittelwert von schnee.png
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
            projector.pivot = Vector3.zero;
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
            foreach (var (m, old) in swapped) if (m != null && old != null) SetShader(m, old);
            marked.Clear(); seen.Clear(); terrains.Clear(); swapped.Clear();
            sceneDone = -1; roofed = 0;
            if (projector != null) projector.gameObject.SetActive(false);
        }
    }
}

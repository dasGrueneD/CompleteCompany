// Winterlook: weißer Boden. Die Monde teilen sich wenige Boden-Materialien (Tags Gravel und Grass auf Ebene Room).
// Jedes davon bekommt eine Kopie mit Schneebild, die Objekte zeigen auf die Kopie. Schritte, Tags und Kollision bleiben gleich.
using System.Collections.Generic;
using System.Linq;
using LethalFlow.Modules.Gameplay.Shadow;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class SnowGround
    {
        private static readonly List<(Renderer r, Material[] old)> swapped = new List<(Renderer, Material[])>();
        private static readonly List<(TerrainData data, TerrainLayer[] old)> layers = new List<(TerrainData, TerrainLayer[])>();
        private static readonly List<Object> made = new List<Object>();
        private static int sceneDone = -1;   // Szene, deren Boden gerade weiß ist
        private static Volume cold;

        internal static void Refresh(StartOfRound sor, bool run)
        {
            run &= sor != null && WinterLook.ground.Value;
            var scene = run ? Moon(sor) : default;
            if (sceneDone != -1 && (!run || !scene.IsValid() || scene.handle != sceneDone)) Restore();
            if (run && scene.IsValid() && scene.isLoaded && sceneDone == -1) Apply(scene);

            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            var seen = me != null && me.isPlayerDead && me.spectatedPlayerScript != null ? me.spectatedPlayerScript : me;
            bool tint = sceneDone != -1 && swapped.Count > 0 && seen != null && !seen.isInsideFactory && !seen.isInHangarShipRoom && !sor.inShipPhase && !ShadowWorld.InShadow(me);
            if (tint && cold == null) MakeCold();
            if (cold != null) cold.weight = tint ? 1f : 0f;
        }

        internal static Scene Moon(StartOfRound sor)
        {
            if (sor.inShipPhase || sor.currentLevel == null) return default;
            return SceneManager.GetSceneByName(sor.currentLevel.sceneName);
        }

        internal static bool IsGround(Renderer r) =>
            r.gameObject.layer == 8 && (r.CompareTag("Gravel") || r.CompareTag("Grass"))
            && r.bounds.center.y > -100f;   // darunter liegt das Gebäude (Mine)

        private static void Apply(Scene scene)
        {
            sceneDone = scene.handle;
            var copies = new Dictionary<Material, Material>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!IsGround(r)) continue;
                    var old = r.sharedMaterials;
                    r.sharedMaterials = old.Select(m => m == null ? null : copies.TryGetValue(m, out var c) ? c : copies[m] = Whiten(m)).ToArray();
                    swapped.Add((r, old));
                }
                foreach (var t in root.GetComponentsInChildren<Terrain>(true))
                {
                    if (!t.enabled || t.terrainData == null || layers.Any(x => x.data == t.terrainData)) continue;
                    var old = t.terrainData.terrainLayers;
                    t.terrainData.terrainLayers = old.Select(Whiten).ToArray();
                    layers.Add((t.terrainData, old));
                }
            }
            LethalFlowPlugin.Log.LogInfo($"Winterlook: Boden von {scene.name} weiß, {swapped.Count} Flächen, {layers.Count} Terrains, Materialien: {string.Join(", ", copies.Keys.Select(m => m.name))}");
        }

        // Schalter der Shader (Keywords) bleiben wie sie sind: andere Varianten sind im Spiel vielleicht nicht enthalten.
        private static Material Whiten(Material src)
        {
            var m = new Material(src) { name = src.name + " LFSchnee" };
            made.Add(m);
            foreach (var i in new[] { "", "0", "1", "2", "3" })
            {
                if (m.HasProperty("_BaseColorMap" + i)) m.SetTexture("_BaseColorMap" + i, WinterAssets.Snow);
                if (m.HasProperty("_BaseColor" + i)) m.SetColor("_BaseColor" + i, Color.white);
                if (m.HasProperty("_MaskMap" + i) && m.GetTexture("_MaskMap" + i) != null) m.SetTexture("_MaskMap" + i, WinterAssets.Mask);
                if (m.HasProperty("_Metallic" + i)) m.SetFloat("_Metallic" + i, 0f);
                if (m.HasProperty("_Smoothness" + i)) m.SetFloat("_Smoothness" + i, 0.15f);
                // Schnee füllt Rillen: Relief fast weg, sonst zeichnet der Comic-Filter des Spiels überall dunkle Linien
                if (m.HasProperty("_NormalScale" + i)) m.SetFloat("_NormalScale" + i, 0.15f);
                if (m.HasProperty("_DetailAlbedoScale" + i)) m.SetFloat("_DetailAlbedoScale" + i, 0f);
                if (m.HasProperty("_DetailNormalScale" + i)) m.SetFloat("_DetailNormalScale" + i, 0f);
                if (m.HasProperty("_DetailSmoothnessScale" + i)) m.SetFloat("_DetailSmoothnessScale" + i, 0f);
            }
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            return m;
        }

        private static TerrainLayer Whiten(TerrainLayer src)
        {
            if (src == null) return null;
            var l = Object.Instantiate(src);
            made.Add(l);
            l.diffuseTexture = WinterAssets.Snow;
            l.maskMapTexture = null;
            l.normalScale = 0.15f;
            l.metallic = 0f; l.smoothness = 0.15f;
            l.diffuseRemapMin = Vector4.zero; l.diffuseRemapMax = Vector4.one;
            return l;
        }

        private static void Restore()
        {
            foreach (var (r, old) in swapped) if (r != null) r.sharedMaterials = old;
            foreach (var (d, old) in layers) if (d != null) d.terrainLayers = old;
            foreach (var o in made) if (o != null) Object.Destroy(o);
            swapped.Clear(); layers.Clear(); made.Clear();
            sceneDone = -1;
        }

        // Draußen etwas kühlere Farben, sonst leuchtet der Schnee im Licht der Wüstenmonde orange
        private static void MakeCold()
        {
            var go = new GameObject("LFWinterKalt");
            Object.DontDestroyOnLoad(go);
            var other = Object.FindObjectsOfType<Volume>().FirstOrDefault(v => v != null && v.isGlobal);
            if (other != null) go.layer = other.gameObject.layer;
            cold = go.AddComponent<Volume>();
            cold.isGlobal = true; cold.priority = 50f; cold.weight = 0f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            var wb = p.Add<WhiteBalance>(false);
            wb.temperature.Override(-22f);
            cold.sharedProfile = p;
        }
    }
}

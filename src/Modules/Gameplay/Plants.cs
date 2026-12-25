// Pflanzen von beiden Seiten sichtbar. Im Originalspiel zeigen Gräser, Blätter und flache Bäume nur ihre Vorderseite.
// Alle teilen sich wenige HDRP-Materialien: Dort wird nur _CullMode umgestellt (reiner Render-Zustand, braucht keine andere Shader-Variante).
// Nur Optik, nur auf dem eigenen PC. Monster sehen durch Büsche wie bisher.
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Plants
    {
        internal const string Section = "Pflanzen";
        private static ConfigEntry<bool> on;
        private static readonly List<(Material mat, float cull, float forward)> changed = new List<(Material, float, float)>();
        // Leaves1, ForestTexture, SwampForestTexture, TreeFlat, SwampTreeAFlat, MapleLeaf, BigMapleBillboardMat, flowersMat, WavingGrassMat, Weed2 ...
        private static readonly string[] Names = { "leaves", "foresttexture", "treeflat", "swamptree", "maple", "flowersmat", "grass", "weed" };

        internal static void Install()
        {
            on = LethalFlowPlugin.Cfg.Bind(Section, "Beidseitig sichtbar", true, "Gräser, Blätter und Büsche verschwinden nicht mehr, wenn man sie von der anderen Seite ansieht. Büsche verdecken dadurch etwas mehr Sicht.");
            Menu.Live.On(Section, Apply);
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                // Beim Szenenwechsel entlädt Unity Materialien; neue Monde bringen ihre eigenen mit
                try { Apply(); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Pflanzen beidseitig: " + e.Message); }
            };
        }

        private static void Apply()
        {
            if (!on.Value)
            {
                foreach (var (mat, cull, forward) in changed)
                    if (mat != null) { mat.SetFloat("_CullMode", cull); if (mat.HasProperty("_CullModeForward")) mat.SetFloat("_CullModeForward", forward); }
                changed.Clear();
                return;
            }
            changed.RemoveAll(c => c.mat == null);
            int before = changed.Count;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (!IsPlant(m)) continue;
                changed.Add((m, m.GetFloat("_CullMode"), m.HasProperty("_CullModeForward") ? m.GetFloat("_CullModeForward") : 2f));
                m.SetFloat("_CullMode", 0f);
                if (m.HasProperty("_CullModeForward")) m.SetFloat("_CullModeForward", 0f);
            }
            if (changed.Count != before)
                LethalFlowPlugin.Log.LogInfo($"Pflanzen beidseitig: {changed.Count} Materialien ({string.Join(", ", changed.Select(c => c.mat.name).Distinct())}).");
        }

        private static bool IsPlant(Material m)
        {
            string name = m.name;
            if (!Names.Any(n => name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            if (name.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Flowerman", StringComparison.OrdinalIgnoreCase) >= 0) return false;   // Bracken
            return m.HasProperty("_CullMode") && m.HasProperty("_AlphaCutoffEnable") && m.GetFloat("_AlphaCutoffEnable") > 0.5f && m.GetFloat("_CullMode") > 0.5f;
        }
    }
}

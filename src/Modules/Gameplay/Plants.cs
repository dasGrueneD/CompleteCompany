// Pflanzen von beiden Seiten sichtbar. Im Originalspiel zeigen Gräser, Blätter und flache Bäume nur ihre Vorderseite.
// Alle teilen sich wenige HDRP-Materialien: Dort wird nur _CullMode umgestellt (reiner Render-Zustand, braucht keine andere Shader-Variante).
// Viele flache Bäume und Blüten (TreeFlat, SwampTree..., SwampForestTexture, flowersMat, BigMapleBillboardMat, ForestTextureSnowy) haben schon eine
// eigene, deckungsgleiche Rückseite. Sie bleiben unverändert, sonst streiten zwei Flächen und der Schnee springt auf die falsche Seite (Test 1.15.3).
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
        // Nur Materialien ohne eigene Rückseite im Modell (nachgemessen, ForestTexture höchstens 3 %)
        private static readonly string[] Names = { "Leaves1", "WavingGrass", "MapleLeaf", "SmallMapleBillboardMat" };

        internal static void Install()
        {
            on = LethalFlowPlugin.Cfg.Bind(Section, "Beidseitig sichtbar", true, "Gräser, Blätter und Büsche verschwinden nicht mehr, wenn man sie von der anderen Seite ansieht. Büsche verdecken dadurch etwas mehr Sicht.");
            Menu.Live.On(Section, Apply);
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                // Neue Monde bringen ihre eigenen Materialien mit
                try { Apply(); }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Pflanzen beidseitig: " + e.Message); }
            };
        }

        private static void Apply()
        {
            float cull = on.Value ? 0f : 2f;   // im Original zeigen alle nur die Vorderseite (2 = Rückseiten weglassen)
            var names = new SortedSet<string>();
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (!IsPlant(m.name) || !m.HasProperty("_CullMode") || m.GetFloat("_CullMode") == cull) continue;
                m.SetFloat("_CullMode", cull);
                if (m.HasProperty("_CullModeForward")) m.SetFloat("_CullModeForward", cull);
                // Das Spiel legt bei Büschen laufend Kopien an ("(Instance)"). Neue erben den Wert, vorhandene bekommen ihn hier mit.
                if (!m.name.EndsWith("(Instance)", StringComparison.Ordinal)) names.Add(m.name);
            }
            if (names.Count > 0) LethalFlowPlugin.Log.LogInfo($"Pflanzen beidseitig {(on.Value ? "an" : "aus")}: {string.Join(", ", names)}.");
        }

        private static bool IsPlant(string name) =>
            name == "ForestTexture" || name.StartsWith("ForestTexture (", StringComparison.Ordinal) || Names.Any(n => name.StartsWith(n, StringComparison.Ordinal));
    }
}

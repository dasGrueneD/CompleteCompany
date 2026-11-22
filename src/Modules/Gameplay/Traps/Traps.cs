// Gameplay-Modul "Fallen treffen Monster" (ersetzt FairAI von GoldenKitten, schlank nachgebaut).
// Geschütze, Minen und Treibsand wirken auch auf Monster. Nur der Host entscheidet.
// Bewusst weggelassen: Zusätze für LethalThings (Boomba), Surfaced (Seamine/Bertha), LGU, CodeRebirth,
// TurretSettings und LethalConfig sowie die Einzel-Einträge pro Monster (ersetzt durch Klassen, siehe TrapRules).

namespace LethalFlow.Modules.Gameplay.Traps
{
    internal static class Traps
    {
        internal static void Install()
        {
            TrapRules.Bind();
            TurretTargets.Install();
            TrapHazards.Install();
            LethalFlowPlugin.Log.LogInfo("Fallen treffen Monster: aktiv (Geschütze, Minen, Treibsand).");
        }
    }
}

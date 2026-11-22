// LethalFixes 1.3.3 (Dev1A3) in LethalFlow 0.32 (Gruppe 7). Ersatz für die Plugin-Klasse des Originals.
// Original-Code dekompiliert und fast unverändert übernommen (Namespace LethalFlow.Ext.LethalFixes), Config in [Vanilla-Fixes].
using BepInEx.Configuration;
using BepInEx.Logging;
using Dissonance;

namespace LethalFlow.Ext.LethalFixes;

internal static class PluginLoader
{
    internal static ManualLogSource logSource => LethalFlow.LethalFlowPlugin.Log;

    internal static void BindConfig<T>(ref ConfigEntry<T> config, string section, string key, T defaultValue, string description = "")
    {
        config = LethalFlow.LethalFlowPlugin.Cfg.Bind(section, key, defaultValue, description);
    }

    internal static void Install()
    {
        FixesConfig.InitConfig();
        int num = FixesConfig.LogLevelDissonance.Value;
        if (num < 0 || num > 4)
        {
            if (num != -1) { FixesConfig.LogLevelDissonance.Value = -1; LethalFlow.LethalFlowPlugin.Cfg.Save(); }
            num = 4;
        }
        Logs.SetLogLevel((LogCategory)1, (Dissonance.LogLevel)num);
        Logs.SetLogLevel((LogCategory)3, (Dissonance.LogLevel)num);
        Logs.SetLogLevel((LogCategory)2, (Dissonance.LogLevel)num);
        var h = LethalFlow.LethalFlowPlugin.H;
        h.PatchAll(typeof(Patches_General));
        h.PatchAll(typeof(Patches_Enemy));
        h.PatchAll(typeof(Patches_Hazards));
        h.PatchAll(typeof(Patches_UI));
        logSource.LogInfo("Vanilla-Fixes (LethalFixes): aktiv.");
    }
}

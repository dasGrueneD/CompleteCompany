// EnemySoundFixes 1.9.3 (ButteryStancakes) in LethalFlow 0.32 (Gruppe 7). Ersatz für die Plugin-Klasse des Originals.
// Original-Code dekompiliert und fast unverändert übernommen (Namespace LethalFlow.Ext.EnemySoundFixes),
// Asset-Bundle liegt jetzt in LethalFlow/assets/enemysoundfixes, Config in [Monster-Sounds].
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace LethalFlow.Ext.EnemySoundFixes;

internal static class Plugin
{
    internal static ManualLogSource Logger => LethalFlow.LethalFlowPlugin.Log;
    internal static ConfigEntry<bool> configThumperNoThunder, configBetterMimicSteps, configFixDoorSounds, configShootTheDog, configEclipsesBlockMusic;
    internal static ConfigEntry<CruiserMute> configSpaceMutesCruiser;
    internal static ConfigEntry<float> configMusicDopplerLevel;
    internal static bool INSTALLED_SOUND_API, INSTALLED_UPTURNED_VARIETY;

    internal static void Install()
    {
        INSTALLED_SOUND_API = Chainloader.PluginInfos.ContainsKey("me.loaforc.soundapi");
        INSTALLED_UPTURNED_VARIETY = Chainloader.PluginInfos.ContainsKey("butterystancakes.lethalcompany.upturnedvariety");
        var c = LethalFlow.LethalFlowPlugin.Cfg;
        const string S = "Monster-Sounds";
        configBetterMimicSteps = c.Bind(S, "Masked-Schritte wie Spieler", true, "Schritte der Masked klingen so laut und weit wie echte Spieler.");
        configThumperNoThunder = c.Bind(S, "Thumper ohne Donner", true, "Thumper spielen keinen Donner-Sound mehr, wenn sie die Verfolgung abbrechen.");
        configShootTheDog = c.Bind(S, "Hund mit Todesgeräusch", true, "Blinde Hunde machen beim Sterben ihr Betäubungs-Geräusch statt lautlos umzufallen.");
        configSpaceMutesCruiser = c.Bind(S, "Cruiser im All stumm", CruiserMute.NotRadio, "Welche Cruiser-Geräusche im Orbit stumm sind (Motor, Hupe, Radio ...). NotRadio = alles außer Radio.");
        configFixDoorSounds = c.Bind(S, "Tür-Sounds richtig", true, "Sicherungskasten und Spinde: Auf/Zu-Geräusche nicht mehr vertauscht; Hütten auf Rend/Adamance mit Holztür-Ton.");
        configEclipsesBlockMusic = c.Bind(S, "Keine Tagesmusik bei Eclipse", true, "Bei Eclipsed-Wetter spielt keine Morgen-/Nachmittagsmusik (das Wetter hat eigene Musik).");
        configMusicDopplerLevel = c.Bind(S, "Doppler-Effekt Musik", 0.333f, new ConfigDescription("Wie stark sich die Tonhöhe von Musik (Dropship, Boombox, Cruiser-Radio) beim Bewegen verzieht. 1 = wie im Spiel, 0 = gar nicht.", new AcceptableValueRange<float>(0f, 1f)));
        LethalFlow.LethalFlowPlugin.H.PatchAll(typeof(Plugin).Assembly.GetType("LethalFlow.Ext.EnemySoundFixes.GeneralPatches"));
        foreach (var t in typeof(Plugin).Assembly.GetTypes())
            if (t.Namespace == "LethalFlow.Ext.EnemySoundFixes" && t.Name.EndsWith("Patches") && t.Name != "GeneralPatches")
            {
                try { LethalFlow.LethalFlowPlugin.H.PatchAll(t); }
                catch (System.Exception e) { Logger.LogError("Monster-Sounds: " + t.Name + " nicht aktiv: " + e.Message); }
            }
        Logger.LogInfo("Monster-Sounds (EnemySoundFixes): aktiv.");
    }
}

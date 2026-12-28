// LethalFlow (Arbeitstitel) – Performance-Fixes für unser Modpack.
// Phase 1: repariert gemessene Ruckler-Ursachen, ohne die Original-Mods zu ersetzen.
// Jedes Modul lässt sich in BepInEx/config/lethalflow.cfg einzeln abschalten.

using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LethalFlow.Modules;

namespace LethalFlow
{
    [BepInPlugin(Guid, PluginName, PluginVersion)]
    // Weiche Abhängigkeiten: sorgen nur dafür, dass wir NACH diesen Mods geladen werden.
    [BepInDependency("GoldenKitten.FairAI", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Piggy.PiggyVarietyMod", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("HDLCPatch", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.ctnoriginals.crosshair", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("x753.More_Suits", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Zaggy1024.PathfindingLib", BepInDependency.DependencyFlags.SoftDependency)]
    // Originale der zusammengeführten Mods: nur damit sie (falls noch aktiv) vorher laden und erkannt werden
    [BepInDependency("UnstableJester", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("RugbugRedfern.SkinwalkerMod", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Blink.DimmingFlashlights", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Emil.UsualScrap", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("FlipMods.BetterStamina", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Toskan4134.LethalRegeneration", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("evaisa.lethallib", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("MegaPiggy.BuyableShotgun", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("MegaPiggy.BuyableShotgunShells", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("IyeQ.BuyableKnives", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("LethalPosters", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("FlipMods.TooManyEmotes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("luvsya.aloneemotes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("dev.davesco.TooManyEmotesAddonFix", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("me.eladnlg.customhud", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("TestAccount666.ShipWindows", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("KawaiiBone.Remnants", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("me.swipez.melonloader.morecompany", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("MrHydralisk.SaveOurLoot", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("viviko.BunkbedRevive", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("3650.FairGiants", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("dev.alexanderdiaz.biggerbattery", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("PersistentPurchases", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("butterystancakes.lethalcompany.meleefixes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("butterystancakes.lethalcompany.weedkillerfixes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(".LCMaxSoundsFix", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("fandovec03.SpiderPositionFix", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("HoldScanButton", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("PopleZoo.BetterItemScan", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("discount.alert", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("La_Chips.MoonVisitedCount", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Swaggies.BetterShipScreens", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("me.pm.TheDeadSnake", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Zaggy1024.TwoRadarMaps", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("SpectateEnemy", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("egeadam.MoreScreams", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("NicholaScott.LethalCompany.GlowSteps", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.github.zehsteam.Hitmarker", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("taffyko.NameplateTweaks", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("FlipMods.HotbarPlus", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("taffyko.BetterSprayPaint", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("uk.1a3.lethalfixes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("butterystancakes.lethalcompany.enemysoundfixes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("oe.tweaks.qol.possessedmasks", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("SlapitNow.LethalHands", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("Kittenji.LaserPointerDetonator", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("MaskedEnemyRework", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("doggosuki.Huntdown", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("mattymatty.MattyFixes", BepInDependency.DependencyFlags.SoftDependency)]
    public class LethalFlowPlugin : BaseUnityPlugin
    {
        public const string Guid = "lethalflow";
        internal const string Folder = "LethalFlow";
        /// <summary>0.87.6: eigener Paketordner, auch wie ihn der Thunderstore Mod Manager anlegt ("Team-LethalFlow").</summary>
        internal static bool IsOwnFolder(string folder) =>
            !string.IsNullOrEmpty(folder) && (folder.Equals(Folder, System.StringComparison.OrdinalIgnoreCase) || folder.EndsWith("-" + Folder, System.StringComparison.OrdinalIgnoreCase));
        public const string PluginName = "LethalFlow";
        public const string PluginVersion = "1.16.14";

        internal static ManualLogSource Log;
        internal static Harmony H;
        internal static ConfigFile Cfg;
        internal static LethalFlowPlugin Instance;

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            Cfg = Config;
            H = new Harmony(Guid);

            Run("Außen-NavMesh asynchron", OutsideNavMeshAsync.Install);
            Run("FairAI Config-Cache", FairAIConfigCache.Install);
            Run("HDLCPatch Einmal-Anwendung", HDLCSettingsFix.Install);
            Run("CrossHair ohne Reflection", CrossHairFix.Install);
            Run("More Suits Textur-Cache", MoreSuitsTextureCache.Install);
            Run("UsualScrap Gasflaschen-Fix", Modules.Gameplay.UsualScrapFix.Install);

            // --- Zusammengeführte Gameplay-Mods (ersetzen die Originale) ---
            Merged("Taschenlampen dimmen", "Taschenlampen werden mit leerer Batterie dunkler (ersetzt DimmingFlashlights).",
                Modules.Gameplay.DimmingFlashlights.Install, "Blink.DimmingFlashlights");
            Merged("Fadenkreuz", "Fadenkreuz in der Bildmitte, blendet bei Bewegung aus (ersetzt CrossHair).",
                Modules.Gameplay.CrossHair.Install, "com.ctnoriginals.crosshair");
            Merged("Ausdauer", "Ausdauer, Tempo und Tragegewicht nach Host-Regeln (ersetzt BetterStamina).",
                Modules.Gameplay.Stamina.Install, "FlipMods.BetterStamina");
            Merged("Regeneration", "Lebens-Regeneration im Schiff nach Host-Regeln (ersetzt LethalRegeneration).",
                Modules.Gameplay.Regeneration.Install, "Toskan4134.LethalRegeneration");
            Merged("Shop", "Schrotflinte, Munition und Messer im Shop, mit festen Netzwerk-IDs (ersetzt Buyable Shotgun, Buyable Shotgun Shells, Buyable Knives).",
                Modules.Gameplay.Shop.Install, "MegaPiggy.BuyableShotgun", "MegaPiggy.BuyableShotgunShells", "IyeQ.BuyableKnives");
            Merged("Sturmgewehr", "M4A1-Sturmgewehr und Magazine im Laden und als Fundstück, Netz über LethalFlow (aus Piggys Variety Mod, ohne Elektrotür, v81-tauglich gemacht).",
                Modules.Gameplay.Rifle.Install, "Piggy.PiggyVarietyMod");
            Merged("Poster", "Bei jedem Spielstart andere Poster im Schiff. Der Host legt Bilder (PNG/JPG) in %AppData%\\LethalFlow\\poster, alle sehen dieselben (ersetzt LethalPosters).",
                Modules.Gameplay.Posters.Install, "LethalPosters");
            Merged("Alones Emotes", "64 zusätzliche Emotes mit Musik für TooManyEmotes (ersetzt Alones_TooManyEmotes).",
                Modules.Gameplay.EmoteFix.AloneEmotes.Install, "luvsya.aloneemotes");
            Merged("Emote-Fix", "Repariert die Emote-Liste von TooManyEmotes mit Addon-Emotes (ersetzt TooManyEmotesAddonFix).",
                Modules.Gameplay.EmoteFix.EmoteFixModule.Install, "dev.davesco.TooManyEmotesAddonFix");
            Merged("HD-Grafik", "Höhere Render-Auflösung, Nebel/LOD/Textur-Qualität wie HDLCPatch, einmal pro Durchgang angewendet (ersetzt HDLCPatch).",
                Modules.Gameplay.HDGraphics.Install, "HDLCPatch");
            Merged("HUD", "Lebens-, Ausdauer- und Akku-Anzeige wie Elads HUD (ersetzt Elads HUD).",
                Modules.Gameplay.Hud.Install, "me.eladnlg.customhud");
            Merged("Fallen treffen Monster", "Geschütze, Minen und Treibsand wirken auch auf Monster, eingestellt nach Klassen (ersetzt FairAI).",
                Modules.Gameplay.Traps.Traps.Install, "GoldenKitten.FairAI");
            Merged("Schiffsfenster", "Fenster im Schiff mit Rollläden und Weltraum-Himmel, leiser Spiel-Ton statt Wesley-Stimme (ersetzt ShipWindows, TestAccountCore, Interactive Terminal API).",
                Modules.Ship.ShipWindows.Install, "TestAccount666.ShipWindows");
            Merged("Terminal", "Terminal-Befehle door, lights, tp, itp, lever, loot, refund, route random, restart u. a., Farben, Licht und eigener Startbildschirm (ersetzt darmuhs Terminal Stuff, OpenLib).",
                Modules.Term.TerminalPlus.Install, "darmuh.TerminalStuff");
            Merged("Fundstücke", "Shop-Items als Scrap auf den Monden, Leichen früherer Crews mit Anzügen und Cosmetics (ersetzt Remnants).",
                Modules.Gameplay.Remnants.Remnants.Install, "KawaiiBone.Remnants");
            // 0.27 Gruppe 2 "Late Game fairer" (alte Cache-Mods)
            Merged("Beute retten", "Stirbt die ganze Crew, bleibt ein Teil der Beute im Schiff (ersetzt SaveOurLoot).",
                Modules.Gameplay.LateGame.SaveOurLoot.Install, "MrHydralisk.SaveOurLoot");
            Merged("Wiederbeleben am Bett", "Tote Mitspieler am Etagenbett gegen Credits wiederbeleben, auch per Jarvis (ersetzt BunkbedRevive).",
                Modules.Gameplay.LateGame.BedRevive.Install, "viviko.BunkbedRevive");
            Merged("Fairere Riesen", "Riesen sehen bei Nebel und Schnee weniger weit und campen nicht am Schiff (ersetzt FairGiants).",
                Modules.Gameplay.LateGame.FairGiants.Install, "3650.FairGiants");
            Merged("Größere Akkus", "Taschenlampen, Walkie-Talkies, Jetpack, Zap-Gun und Boombox halten länger (ersetzt BiggeryBattery).",
                Modules.Gameplay.LateGame.Batteries.Install, "dev.alexanderdiaz.biggerbattery");
            Merged("Käufe behalten", "Anzüge und Möbel bleiben, wenn die Crew gefeuert wird (ersetzt PersistentPurchases).",
                Modules.Gameplay.LateGame.KeepPurchases.Install, "PersistentPurchases");
            // 0.28 Gruppe 1 "Kleine Fixes" (alte Cache-Mods)
            Merged("Nahkampf-Fixes", "Schaufel hängt nicht mehr, Treffer-Effekte nur bei Treffern, weniger Ruckler, Schrotflinte fairer (ersetzt MeleeFixes).",
                Modules.Gameplay.Fixes.MeleeFixes.Install, "butterystancakes.lethalcompany.meleefixes");
            Merged("Unkrautvernichter-Fixes", "Cruiser-Tanken mit Spray klappt, kein Lag beim Sprühen (ersetzt WeedKillerFixes).",
                Modules.Gameplay.Fixes.WeedKillerFixes.Install, "butterystancakes.lethalcompany.weedkillerfixes");
            Merged("Mehr Sounds", "Bis zu 128 Sounds gleichzeitig hörbar statt 40, keine verschluckten Schritte (ersetzt LCMaxSoundsFix).",
                Modules.Gameplay.Fixes.MaxSounds.Install, ".LCMaxSoundsFix");
            Merged("Bunkerspinne-Fix", "Bunkerspinne läuft nicht mehr neben ihrem Modell, klettert zuverlässiger (ersetzt SpiderPositionFix).",
                Modules.Gameplay.Fixes.SpiderFix.Install, "fandovec03.SpiderPositionFix");
            // 0.29 Gruppe 3 "Scannen und Infos" (alte Cache-Mods)
            Merged("Scan halten", "Scan-Taste gedrückt halten scannt immer wieder (ersetzt HoldScanButton).",
                Modules.Gameplay.Info.HoldScan.Install, "HoldScanButton");
            Merged("Scan-Liste", "Beim Scannen eine Liste der gescannten Beute mit Werten und dem Beutewert im Schiff (ersetzt BetterItemScan, eigene einfache Fassung).",
                Modules.Gameplay.Info.ScanList.Install, "PopleZoo.BetterItemScan");
            Merged("Angebote beim Landen", "Nach dem Hebel zum Landen zeigt ein Hinweis die heutigen Shop-Angebote (ersetzt DiscountAlert).",
                Modules.Gameplay.Info.SaleTip.Install, "discount.alert");
            Merged("Mond-Besuche", "Zählt pro Spielstand die Landungen pro Mond, zeigt sie im Terminal und Jarvis nennt sie (ersetzt MoonVisitedCount, jetzt für alle Mitspieler).",
                Modules.Gameplay.Info.MoonVisits.Install, "La_Chips.MoonVisitedCount");
            Merged("Schiffsmonitore", "Die kleinen Schiffsmonitore zeigen Quote mit Tagen, Beute im Schiff, gesammelte und vorhandene Beute, Credits (ersetzt BetterShipScreens).",
                Modules.Gameplay.Info.ShipScreens.Install, "Swaggies.BetterShipScreens");
            // 0.30 Gruppe 5 "Schiff, Monitore und Tod" (alte Cache-Mods)
            Merged("Touchscreen", "Den großen Radar-Monitor direkt anschauen und mit [E] bedienen: Geschütze, Minen, Türen, Spieler wählen (ersetzt Touchscreen).",
                Modules.Ship.TouchScreen.Install, "me.pm.TheDeadSnake");
            Merged("Zwei Radarkarten", "Das Terminal hat eine eigene Radarkarte, der große Monitor bleibt bei seinem Spieler (ersetzt TwoRadarMaps). Alle brauchen dieselbe Einstellung.",
                Modules.Ship.TwoRadar.TwoRadar.Install, "Zaggy1024.TwoRadarMaps");
            Run("Umlaute in Hinweisen", Modules.Gameplay.Fixes.TipUmlauts.Install);
            Run("Früher losfliegen", Modules.Gameplay.Death.EarlyLeave.Install);
            Merged("Monstern zuschauen", "Als Toter mit [E] Monstern statt Mitspielern zuschauen, mit Zoom und Lampe (ersetzt SpectateEnemies).",
                Modules.Gameplay.Death.WatchMonsters.Install, "SpectateEnemy");
            Merged("Letzter Schrei", "Gerade gestorbene Mitspieler hört man noch 2 Sekunden an ihrer Leiche (ersetzt MoreScreams). Die Blackbox nimmt den Schrei mit auf.",
                Modules.Gameplay.Death.LastScream.Install, "egeadam.MoreScreams");
            // 0.31 Gruppe 6 "Spielgefühl und Kosmetik" (alte Cache-Mods)
            Merged("Leuchtspuren", "Fußspuren leuchten im Gebäude: deine eigenen 10 Minuten lang als Weg zurück, Mitspieler in ihrer Farbe. Sichtbar auf Zuruf an Jarvis („zeig mir den Rückweg“) oder immer (ersetzt Glow Steps).",
                Modules.Gameplay.Feel.GlowTrails.Install, "NicholaScott.LethalCompany.GlowSteps");
            Merged("Trefferanzeige", "Kreuz und Ton bei Treffern an Monstern, Schaden und „erledigt“ neben dem Fadenkreuz (ersetzt Hitmarker).",
                Modules.Gameplay.Feel.Hitmarker.Install, "com.github.zehsteam.Hitmarker");
            Merged("Namensschilder", "Größere Namen über Mitspielern, in Sichtweite immer lesbar, Mikrofon-Symbol beim Sprechen (ersetzt NameplateTweaks).",
                Modules.Gameplay.Feel.Nameplates.Install, "taffyko.NameplateTweaks");
            Merged("Inventar-Plus", "Mehr Inventar-Plätze nach Host-Regel, Zahlentasten, schnelles Ablegen, Akku-Balken und Blitz-Warnung; Tab-Platz rückt mit (ersetzt HotbarPlus). Alle brauchen LethalFlow.",
                Modules.Gameplay.Feel.InventoryPlus.Install, "FlipMods.HotbarPlus");
            Merged("Sprühdose", "Farbe [T] und Größe [+/-] wechseln, mit [E] radieren, Dose wird nie leer, leiser; alle sehen dasselbe (ersetzt BetterSprayPaint, eigene einfachere Fassung).",
                Modules.Gameplay.Feel.SprayPaint.Install, "taffyko.BetterSprayPaint");
            Run("Leuchtfackel", Modules.Gameplay.Feel.Flare.Install);
            Run("Signaturfarbe", Modules.Gameplay.Feel.Signature.Install);
            Merged("Ping", "Mittlere Maustaste markiert die Stelle, auf die du schaust, für alle Mitspieler (Monster = rote Warnung). Alle brauchen LethalFlow.",
                Modules.Gameplay.Feel.Ping.Install);   // 0.80   // 0.71 Skill KOS-9
            if (Enabled("Winterlook", "Winterlicher Look: Schneefall, weißer Boden, Lichterkette, Weihnachtsbaum, Fußstapfen, Glöckchen und Jarvis-Sprüche."))
                Run("Winterlook", Modules.Winter.WinterLook.Install);
            Run("Pflanzen", Modules.Gameplay.Plants.Install);
            // 0.32 Gruppe 7 "Große Fix-Sammlungen" (alte Cache-Mods, Original-Code übernommen)
            Merged("Vanilla-Fixes", "Viele kleine Spielfehler behoben: Gewitter, Hebel am Abgabetag, Scan-Befehl, Stachelfallen, Old Birds, Cruiser-Sitz u. a. (ersetzt LethalFixes).",
                Ext.LethalFixes.PluginLoader.Install, "uk.1a3.lethalfixes");
            Run("Hortkäfer-Fix", Modules.Gameplay.Fixes.HoarderBugFix.Install);   // 1.7.4
            Run("Schwebende Teile", Modules.Gameplay.Fixes.HeldItemFix.Install);   // 1.7.4
            Run("Platz-Abgleich", Modules.Gameplay.Fixes.SlotSync.Install);
            Merged("Monster-Sounds", "Fehlende oder falsche Monster- und Geräusch-Sounds repariert, z. B. Todesgeräusche, Türen, Cruiser (ersetzt EnemySoundFixes).",
                Ext.EnemySoundFixes.Plugin.Install, "butterystancakes.lethalcompany.enemysoundfixes");
            Merged("Gegenstände-Fixes", "Gegenstände liegen richtig: kein Durchfallen durch Boden/Schrank, richtige Lage im Regal, gerade Ausrichtung, Funken beim Gewitter (ersetzt Matty's Fixes).",
                Ext.Matty.MattyFixes.Install, "mattymatty.MattyFixes");
            // 0.34 Gruppe 9 "Neue Spielideen" Teil 1
            Merged("Laserpointer-Minen", "Eine Sekunde mit dem Laserpointer auf eine Landmine leuchten zündet sie aus der Ferne (ersetzt LaserPointerDetonator).",
                Modules.Gameplay.Ideas.LaserMines.Install, "Kittenji.LaserPointerDetonator");
            Merged("Masked-Crew", "Masked ohne Maske im Anzug eines Crew-Mitglieds, auf allen Monden, lösen Minen aus. Jarvis hält sie für Mitspieler (ersetzt MaskedEnemyOverhaulFork).",
                Modules.Gameplay.Ideas.MaskedCrew.Install, "MaskedEnemyRework");
            Merged("Jagd-Auftrag", "Pro Landung ein Jagd-Auftrag auf ein bestimmtes Monster mit Belohnung; Jarvis sagt ihn mit Wetter und Gefahrenstufe an. Einstellungen in LethalFlow.Jagd.cfg (ersetzt Huntdown).",
                Modules.Gameplay.Ideas.HuntBridge.Install, "doggosuki.Huntdown");
            // 0.35 Gruppe 9 Teil 2
            Merged("Besessene Masken", "Besessene Masken drängen sich in die Hand und setzen sich von selbst auf; Masken auf allen Monden und mehr wert (ersetzt Possessed Masks).",
                Modules.Gameplay.Ideas.PossessedMasks.Install, "oe.tweaks.qol.possessedmasks");
            Merged("Faustkampf", "Taste F: Fäuste hoch (Teile bleiben im Inventar), Links-/Rechtsklick schlägt (halber Schaufelschlag). Ohne LethalEmotesAPI (ersetzt LethalHands).",
                Modules.Gameplay.Ideas.Fists.Install, "SlapitNow.LethalHands");
            if (Enabled("Alles fallen lassen", "Taste Q legt alle Teile ab, der Tab-Platz bleibt (0.61)."))
                Run("Alles fallen lassen", Modules.Gameplay.Feel.DropAll.Install);
            // 0.82: Meme-Sounds, Sound-Pack und Trump-Butler raus (Thunderstore). Geblieben: Jester-Zeit und Butler-Musik.
            Merged("Jester springt früher auf", "Der Jester springt nach einer eigenen Zeit auf statt nach 35-40 s (ersetzt UnstableJester, nur die Zeit).",
                Modules.Gameplay.JesterEarly.Install, "UnstableJester");
            Merged("Butler-Musik", "Musik, wenn der Butler angreift: aus oder die Musik des Spiels.",
                Modules.Gameplay.ButlerMusic.Install);
            // 0.37 Skinwalkers (Inhalts-Mod 60)
            Merged("Monster-Stimmen", "Monster sprechen ab und zu mit Stimmfetzen eurer Mitspieler. Nur im Speicher, nichts geht übers Netz; welche Monster und wie oft, bestimmt der Host (ersetzt Skinwalkers).",
                Modules.Gameplay.Ideas.MonsterVoices.Install, "RugbugRedfern.SkinwalkerMod");
            if (Enabled("Versteckte Monde", "Embrion steht unten in der MOONS-Liste des Terminals (Artifice optional). Anfliegen mit route embrion."))
                Run("Versteckte Monde", Modules.Term.HiddenMoons.Install);
            if (Enabled("Wetter-Bonus", "Schrott ist bei gefährlichem Wetter mehr wert: Nebel x1,5, Sturm x2, Flut x3, Finsternis x5 (Host entscheidet)."))
                Run("Wetter-Bonus", Modules.Gameplay.LateGame.WeatherBonus.Install);
            if (Enabled("Planeten-Look", "Glatte, erkennbare Planeten im All: eigene Farbe pro Mond, Wolken/Stürme, Tagseite zum Schiff (eigene Idee)."))
                Run("Planeten-Look", Modules.Ship.PlanetLook.Install);
            if (Enabled("Drohnen-Ansicht", "Im Orbit zeigt der Außenkamera-Monitor ein Live-Bild von einer Drohne hinter dem Schiff, mit dem Planeten dahinter (eigene Idee)."))
                Run("Drohnen-Ansicht", Modules.Ship.DroneView.Install);
            Merged("Bodycam", "Gelandet zeigt der rechte Schiffsmonitor die Kopf-Kamera des auf der Radarkarte gewählten Spielers, tot = KEIN SIGNAL. Ersetzt OpenBodyCams (bitte bei allen deaktivieren). Im Skill-Tree erst mit dem Skill Bodycams.",
                Modules.Ship.BodyCam.Install, "Zaggy1024.OpenBodyCams");
            if (Enabled("Drohne", "Die Drohne ist als Modell zu sehen: im All hinter dem Schiff (wo die Monitor-Kamera sitzt), auf dem Mond über dem Dach. Alle sehen sie am selben Platz, kein Netzwerk."))
                Run("Drohne", Modules.Ship.DroneBody.Install);
            if (Enabled("Im All nach draußen", "Im Orbit durch die Tür auf den Laufsteg und über die Dachleiter aufs Dach, unsichtbare Wände am Geländer, Tür bleibt offen solange jemand draußen ist. Alle brauchen LethalFlow."))
                Run("Im All nach draußen", Modules.Ship.OrbitOutside.Install);
            Run("Lampen unter dem Schiff", Modules.Ship.BellyLights.Install);   // 0.71 Skill Panoramaglas (SCH-2)
            Run("Antennen-Wetter", Modules.Ship.AntennaWeather.Install);   // 0.71 Wetter erst mit reparierter Antenne
            Run("Original-Logo", Modules.Menu.VanillaLogo.Install);
            Run("Später beitreten", Modules.Ship.LateJoin.Install);   // 0.72.2: Nachzügler im Orbit   // 0.72: Lethal-Company-Logo statt More-Company-Schriftzug
            if (Enabled("Licht vom Himmel", "Im Orbit färben die rote und die lila Milchstraße das Schiff und die Spieler von außen ein. Nur lokal, braucht den HDRI-Himmel der Schiffsfenster."))
                Run("Licht vom Himmel", Modules.Ship.SkyGlow.Install);
            if (Enabled("Landeanflug", "Nach dem Hebel bleibt draußen das All (Fenster, Drohnenbild), bis das Schiff wirklich zur Landung ansetzt. Vorher sah es beim Warten auf die Crew schon nach Boden aus. Nur lokal."))
                Run("Landeanflug", Modules.Ship.LandingHold.Install);
            if (Enabled("Weltraum-Himmel", "Im Orbit funkelnde Sterne (auch unten), eine grüne Galaxie und eine ferne Sonne hinter dem Planeten, bei Eclipsed als Sonnenfinsternis. Nur lokal."))
                Run("Weltraum-Himmel", Modules.Ship.SpaceSky.Install);
            if (Enabled("Masken-Schiffstür", "Eine geschlossene Schiffstür hält Masken auf: Sie laufen nicht mehr hindurch, weder hinein noch hinaus (0.55)."))
                Run("Masken-Schiffstür", Modules.Gameplay.Ideas.MaskedDoor.Install);
            if (Enabled("Jarvis", "KI-Begleiter ohne Internet: hört auf Hotword oder Taste, versteht feste Befehle und antwortet mit Stimme. Braucht den Ordner jarvis."))
            {
                Run("Jarvis", Modules.Jarvis.Jarvis.Install);
                Modules.Term.JarvisHelp.Register(); // 0.45: Terminal-Befehl "jarvis"
            }
            if (Enabled("Emotes global ohne Deckel", "TooManyEmotes: Im Modus PersistentUnlocksGlobal trotzdem die eigenen Shop-/Credit-Werte nutzen (eigene Idee)."))
                Run("Emotes global ohne Deckel", Modules.Gameplay.EmoteFix.GlobalUnlocksNoCap.Install);
            Run("Emote-Ansicht", Modules.Gameplay.EmoteFix.EmoteView.Install);

            if (Enabled("Chat im Rahmen", "Der Chat bleibt in seinem Rahmen (älteste Zeilen fallen weg). Bei offenem Chat blättern Pfeil hoch/runter durch die letzten 60 Nachrichten."))
                Run("Chat im Rahmen", Modules.Gameplay.ChatFit.Install);

            if (Enabled("Tab-Platz sichtbar", "Der Werkzeug-Platz (Taste TAB) wird als eigener, etwas schmalerer Platz rechts neben den Inventar-Plätzen angezeigt, mit Taste darunter; leer halb durchsichtig."))
                Run("Tab-Platz sichtbar", Modules.Gameplay.UtilitySlot.Install);

            // 0.69: Skill-Tree. Aus = Klassik-Modus (alles wie vorher).
            if (Enabled("Skill-Tree", "Fähigkeiten freischalten statt alles sofort: Persönlich (jeder für sich) und Team (ganze Crew). Quote an der Firma erreicht = +3 Punkte für beide Bäume. Baum im Menü Modify Flow → Skill-Tree."))
                Run("Skill-Tree", Modules.Skills.Skills.Install);
            Run("Der Zurückgelassene", Modules.Story.LeftBehind.Install);   // 0.78 Skill NEU-9 (wirkt nur mit Skill-Tree)

            // 1.3.15: Alles verkaufen (Shop-Items 50 %, Rest 10 Credits)
            if (Enabled("Alles verkaufen", "An der Firma bringt jeder Gegenstand Credits: Shop-Items die Hälfte ihres Kaufpreises, alles ohne Preis 10 Credits. Zählt zur Quote."))
                Run("Alles verkaufen", Modules.Gameplay.SellAll.Install);

            // 1.3.0: Eigener Schrott (immer angemeldet, damit die Netzwerk-Prefabs bei allen gleich sind; Spawn entscheidet der Host)
            Run("Eigener Schrott", Modules.Gameplay.Scrap.OwnScrap.Install);
            Run("Statistik", Modules.Stats.StatTracker.Install);   // 1.11: Seite „Statistik“ in Modify Flow

            if (Enabled("Mod-Menü", "Eigenes Einstellungsmenü „Modify Flow“ im Haupt- und Pausenmenü: LethalFlow, Jarvis, Mods an/aus und alle anderen Mods (ersetzt LethalConfig)."))
                Run("Mod-Menü", Modules.Menu.FlowMenu.Install);
            Run("Host-Einstellungen", Modules.Menu.HostConfig.Install);   // 0.87: Werte der Host-Einstellungen gelten für alle
            Run("Launcher-Export", Modules.Menu.LauncherExport.Install);   // 1.2.3: Host-Einstellungen mit Neustart für „Advanced Settings“ im Launcher

            Log.LogInfo($"{PluginName} {PluginVersion} geladen.");
        }

        private static void Run(string name, System.Action install)
        {
            try { install(); }
            catch (System.Exception e) { Log.LogError($"Modul '{name}' konnte nicht installiert werden und bleibt aus: {e}"); }
        }

        // Zusammengeführtes Modul: läuft nur, wenn die Original-Mod NICHT mehr installiert ist (sonst doppelt)
        private static void Merged(string name, string description, System.Action install, params string[] originalGuids)
        {
            // 0.9.1: Ein Fehler beim Config-Eintrag darf nicht alle folgenden Module mitreißen
            try { if (!Enabled(name, description)) return; }
            catch (System.Exception e) { Log.LogError($"Modul '{name}': Config-Eintrag fehlerhaft, Modul bleibt aus: {e.Message}"); return; }
            foreach (var guid in originalGuids)
                if (BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(guid))
                {
                    Log.LogWarning($"Modul '{name}' übersprungen: Original-Mod '{guid}' ist noch aktiv. Bitte im Mod-Manager deaktivieren.");
                    return;
                }
            Run(name, install);
        }

        internal static bool Enabled(string module, string description) =>
            Cfg.Bind("Module", module, true, description).Value;
    }
}

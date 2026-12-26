// Modify Flow – Seiten und Einträge (eigener Code, 0.22). Ersetzt LethalConfig.
// Hier steht nur, WAS angezeigt wird (ohne UI). Gebaut wird es in FlowMenu.cs / MenuWidgets.cs.
// Seiten: LethalFlow (Module + Einstellungen), Jarvis (geordnet, deutsch), Mods an/aus,
// und automatisch jede andere Mod mit Einstellungen (Namen bleiben englisch, wie in der Config-Datei).

using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace LethalFlow.Modules.Menu
{
    internal sealed class MenuRow
    {
        public string Section = "", Label = "", Desc = "";
        public ConfigEntryBase Entry;            // null bei Knopf
        public float? Min, Max;                  // eigener Bereich für Regler
        public string ButtonText; public Action Button;
        public Func<string> LockedReason;        // != null und liefert Text → gesperrt
        public string AfterChange;               // Hinweis nach dem Ändern
        // 0.23: Regler ohne Config-Eintrag (z. B. Stimme eines Spielers)
        public Func<float> Get; public Action<float> Set; public Func<float, string> Format;
        // 0.23: Textfeld + Knopf (z. B. Flüstern). Rückgabe = Text für die Statuszeile
        public Func<string, string> Send; public string Placeholder;
        // 0.24: nur Anzeige, aktualisiert sich selbst (z. B. Status eines Spielers)
        public Func<string> Live;
        // 0.44: Wann wirkt die Änderung? null = automatisch (Live.Of)
        public LiveKind? Kind;
    }

    internal sealed class MenuPage
    {
        public string Id, Title, Group, Info;
        public Func<List<MenuRow>> Rows;
        public bool IsKeys;                      // 0.68: Reiter „Tasten“ (eigene Darstellung in FlowMenuKeys.cs)
        public bool IsSkills;                    // 0.69: Skill-Tree (eigene Darstellung in FlowMenuSkills.cs). 0.73: nur über den Kopf-Knopf
        public bool IsLook;                      // 0.73: Menüpunkt „Skill-Tree“ = Aussehen (White/Dark Mode, Overlay), FlowMenuLook.cs
        public bool IsStats;                     // Statistiken (eigene Darstellung in FlowMenuStats.cs)
        public bool Hidden;                      // 0.73: nicht in der linken Liste
        public bool Missing;                     // 0.73.6: empfohlene Mod fehlt/aus → links rot
    }

    internal static class MenuPages
    {
        internal const string GroupFlow = "LethalFlow", GroupRecommended = "Empfohlene Mods", GroupOther = "Andere Mods", GroupKeys = "Steuerung";
        private static string Restart => L.T("wirkt evtl. erst nach einem Neustart", "may only take effect after a restart");

        internal static List<MenuPage> All()
        {
            // 0.44: LethalFlow in Themen aufgeteilt (links), statt einer langen Seite
            var list = new List<MenuPage>
            {
                // 0.68: alle Tasten an einer Stelle, abgeglichen mit den Spiel-Einstellungen
                new MenuPage { Id = "keys", Title = L.T("Tasten", "Keys"), Group = GroupKeys, IsKeys = true, Rows = () => new List<MenuRow>(),
                    Info = L.T("Alle Tasten: Spiel, LethalFlow und andere Mods. Feld anklicken, dann die neue Taste oder Maustaste drücken. Rot = doppelt belegt. Spiel-Tasten stehen genauso in den normalen Einstellungen von Lethal Company. Gilt nur auf deinem PC.", "All keys: game, LethalFlow and other mods. Click a field, then press the new key or mouse button. Red = used twice. Game keys are the same as in the normal Lethal Company settings. Only on your PC.") },
                // 0.73 (18.11.): Menüpunkt „Skill-Tree“ = Aussehen von Skill-Tree und Menü (White/Dark Mode, Terminal-Overlay).
                new MenuPage { Id = "look", Title = "Skill-Tree", Group = GroupFlow, IsLook = true, Rows = () => new List<MenuRow>() },
                // 0.69: Skill-Tree 1:1 aus dem Skill-Editor. 0.73: nur noch über SKILL TREE > oben im Menü.
                new MenuPage { Id = "skills", Title = "Skill-Tree", Group = GroupFlow, IsSkills = true, Hidden = true, Rows = () => new List<MenuRow>(),
                    Info = L.T("Fähigkeiten freischalten. Persönlich = nur für dich, Team = für die ganze Crew.", "Unlock skills. Personal = just for you, Team = for the whole crew.") },
                new MenuPage { Id = "stats", Title = L.T("Statistiken", "Stats"), Group = GroupFlow, IsStats = true, Rows = () => new List<MenuRow>(),
                    Info = Stats.StatBook.InLobby
                        ? L.T("Diese Lobby, du selbst zuerst. Deine Zahlen über alle Spielstände stehen im Hauptmenü auf derselben Seite.", "This lobby, you first. Your numbers across all saves are on the same page in the main menu.")
                        : L.T("Deine Zahlen über alle Spielstände. In einer Lobby stehen hier die Zahlen der aktuellen Runde mit denen deiner Mitspieler.", "Your numbers across all saves. In a lobby this page shows the current session together with your teammates.") },
                new MenuPage { Id = "lf", Title = L.T("Module an/aus", "Modules on/off"), Group = GroupFlow, Rows = () => LangRows().Concat(TopicRows(new[] { "Module" })).ToList(),
                    Info = L.T($"LethalFlow {LethalFlowPlugin.PluginVersion}: das zusammengeführte Modpack. Module an/aus wirken nach einem Neustart. Einstellungen mit HOST gelten, wenn du hostest, für alle.", $"LethalFlow {LethalFlowPlugin.PluginVersion}: the merged modpack. Modules on/off take effect after a restart. Settings marked HOST apply to everyone when you host.") },
            };
            var used = new HashSet<string>(StringComparer.Ordinal) { "Module", Jarvis.Jarvis.Section, "Mods", "Mitspieler", FlowKeys.Section, FlowKeys.AltSection };
            var present = new HashSet<string>(LethalFlowPlugin.Cfg.Select(kv => kv.Key.Section), StringComparer.Ordinal);
            foreach (var (id, title, info, secs) in Topics)
            {
                foreach (var x in secs) used.Add(x);
                var have = secs.Where(present.Contains).Where(SectionVisible).ToArray();
                if (have.Length == 0) continue;
                list.Add(new MenuPage { Id = id, Title = title, Group = id == "lf-beta" ? GroupKeys : GroupFlow, Info = info, Rows = () => TopicRows(have) });   // Beta-Werkzeuge unter „Steuerung“
            }
            if (id_Hunt())
                list.Add(new MenuPage { Id = "jagd", Title = L.T("Jagd-Auftrag", "Hunt contract"), Group = GroupFlow, Rows = () => AutoRows(Ext.Huntdown.Huntdown.Config, null, Restart),
                    Info = L.T("Jagd-Auftrag: Monster jagen gegen Belohnung. Eigene Datei LethalFlow.Jagd.cfg.", "Hunt contract: hunt monsters for a reward. Own file LethalFlow.Jagd.cfg.") });
            var rest = present.Where(x => !used.Contains(x)).Where(SectionVisible).ToArray();
            if (rest.Length > 0)
                list.Add(new MenuPage { Id = "lf-rest", Title = L.T("Sonstiges", "Other"), Group = GroupFlow, Rows = () => TopicRows(rest),
                    Info = L.T("Alle übrigen LethalFlow-Einstellungen.", "All remaining LethalFlow settings.") });
            if (Jarvis.Jarvis.CfgTrigger != null && Jarvis.Jarvis.Unlocked)   // 0.71: Jarvis-Seite erst mit Funk-Grundmodul
                list.Add(new MenuPage { Id = "jarvis", Title = "Jarvis", Group = GroupFlow, Rows = JarvisRows,
                    Info = L.T("Dein KI-Begleiter. Hotword „Jarvis“ oder Taste gedrückt halten, dann sprechen. Beispiele: Status, Uhrzeit, Quote, Beute, Licht aus, Tür zu, bestell zwei Taschenlampen.", "Your AI companion. Say the hotword \"Jarvis\" or hold the key, then speak.") });
            if (StartOfRound.Instance != null && StartOfRound.Instance.localPlayerController != null)
                list.Add(new MenuPage { Id = "players", Title = L.T("Mitspieler", "Teammates"), Group = GroupFlow, Rows = PlayerRows,
                    Info = L.T("Alle Spieler in der Lobby, du selbst zuerst. Namen und Lautstärken gelten nur auf deinem PC. Flüstern erscheint nur beim Empfänger im Chat. Ohne Walkie-Talkie geht es nur am Schiff.", "All players in the lobby, you first. Names and volumes only apply on your PC. Whispers only show up in the receiver's chat. Without a walkie-talkie it only works at the ship.") });
            list.Add(new MenuPage { Id = "mods", Title = L.T("Mods an/aus", "Mods on/off"), Group = GroupFlow, Rows = ModsRows,
                Info = L.T("Alle Pakete in diesem Profil. Haken weg = Mod aus (wie im Thunderstore Mod Manager). Wirkt nach einem Neustart. Zum Mitspielen brauchen alle die gleichen Mods.", "All packages in this profile. Untick = mod off (like in the Thunderstore Mod Manager). Takes effect after a restart. To play together everyone needs the same mods.") });

            // 0.71: oben auf der Seite die Befehlsliste (nur freigeschaltete Befehle)
            foreach (var pg in list)
            {
                if (pg.IsKeys || pg.IsSkills || pg.IsLook || pg.IsStats || !CommandCatalog.All.Any(c => c.Page == pg.Id)) continue;
                var orig = pg.Rows; var id = pg.Id;
                pg.Rows = () => CommandCatalog.Rows(id).Concat(orig()).ToList();
            }

            // 0.73.6: „Empfohlene Mods“ (unser Paket, fehlende rot) und „Andere Mods“ (zusätzlich im Profil)
            ModPages(list);
            return list;
        }

        private static void ModPages(List<MenuPage> list)
        {
            Dictionary<string, ModLists.Pack> packs;
            try { packs = ModLists.Scan(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Modify Flow] Mod-Liste: " + e.Message); packs = new Dictionary<string, ModLists.Pack>(); }
            var used = new HashSet<PluginInfo>();

            foreach (var (folder, name) in ModLists.Recommended)
            {
                packs.TryGetValue(folder, out var pk);
                bool ok = pk != null && pk.Enabled;
                if (pk != null) foreach (var pi in pk.Plugins) used.Add(pi);
                string state = pk == null || !pk.Present ? L.T("FEHLT", "MISSING") : !pk.Enabled ? L.T("AUSGESCHALTET", "SWITCHED OFF") : L.T("installiert", "installed");
                list.Add(ModPage("rec:" + folder, name, GroupRecommended, pk, !ok,
                    ok ? null : (pk == null || !pk.Present
                        ? L.T($"Diese Mod fehlt in deinem Profil. Bitte im Thunderstore Mod Manager installieren: {folder.Replace('-', ' ')}. Ohne sie passt dein Mod-Satz nicht zu den anderen (Beitreten scheitert).", $"This mod is missing in your profile. Please install it in the Thunderstore Mod Manager: {folder.Replace('-', ' ')}. Without it your mod set does not match the others (joining fails).")
                        : L.T("Diese Mod ist im Profil ausgeschaltet. Unter „Mods an/aus“ oder im Mod Manager wieder einschalten.", "This mod is switched off in your profile. Switch it back on under \"Mods on/off\" or in the mod manager.")), state));
            }

            foreach (var pk in packs.Values.Where(p => p.Enabled && !ModLists.IsOwn(p.Folder) && !ModLists.IsRecommended(p.Folder)
                                                      && !ModToggle.MergedFolders.Contains(p.Folder) && !p.Folder.Equals("MMHOOK", StringComparison.OrdinalIgnoreCase))
                                           .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var pi in pk.Plugins) used.Add(pi);
                // Ordner ohne manifest.json und ohne Plugin (z. B. Ausgabe-Ordner wie MoreCompanyCosmetics) nicht anzeigen
                if (string.IsNullOrEmpty(pk.Version) && pk.Plugins.Count == 0) continue;
                list.Add(ModPage("mod:" + pk.Folder, pk.Name, GroupOther, pk, false, null, L.T("installiert", "installed")));
            }

            // lose Plugin-DLLs mit Einstellungen (ohne Paket-Ordner)
            foreach (var p in Chainloader.PluginInfos.Values
                         .Where(p => p != null && !ReferenceEquals(p.Instance, null) && p.Metadata.GUID != LethalFlowPlugin.Guid && !used.Contains(p) && ModLists.FolderOf(p) == null)
                         .OrderBy(p => p.Metadata.Name, StringComparer.OrdinalIgnoreCase))
            {
                ConfigFile cfg;
                try { cfg = p.Instance.Config; } catch { continue; }
                if (cfg == null || cfg.Count == 0) continue;
                var info = p;
                list.Add(new MenuPage
                {
                    Id = "mod:" + info.Metadata.GUID, Title = info.Metadata.Name, Group = GroupOther,
                    Info = $"{info.Metadata.Name} {info.Metadata.Version}  ({info.Metadata.GUID})" + L.T("\nÄnderungen werden sofort gespeichert, viele Mods übernehmen sie aber erst nach einem Neustart.", "\nChanges are saved right away, but many mods only use them after a restart."),
                    Rows = () => AutoRows(info.Instance.Config, null, Restart),
                });
            }
        }

        private static MenuPage ModPage(string id, string title, string group, ModLists.Pack pk, bool missing, string problem, string state)
        {
            var cfgs = new List<(PluginInfo info, ConfigFile cfg)>();
            if (pk != null)
                foreach (var pi in pk.Plugins.Where(p => !ReferenceEquals(p.Instance, null) && p.Metadata.GUID != LethalFlowPlugin.Guid))
                {
                    try { var c = pi.Instance.Config; if (c != null && c.Count > 0 && !cfgs.Any(x => x.cfg == c)) cfgs.Add((pi, c)); } catch { }
                }
            string ver = pk != null && !string.IsNullOrEmpty(pk.Version) ? " " + pk.Version : "";
            string info = (problem ?? $"{title}{ver} – {state}.") +
                          (pk != null && !string.IsNullOrEmpty(pk.Desc) ? "\n" + pk.Desc : "") +
                          (cfgs.Count > 0 ? L.T("\nÄnderungen gelten nach „Übernehmen“, viele Mods übernehmen sie aber erst nach einem Neustart.", "\nChanges apply after \"Apply\", but many mods only use them after a restart.") : "");
            return new MenuPage
            {
                Id = id, Title = title, Group = group, Missing = missing, Info = info,
                Rows = () =>
                {
                    var rows = new List<MenuRow>();
                    if (cfgs.Count == 0)
                    {
                        string txt = problem ?? (pk != null && pk.Plugins.Count == 0
                            ? L.T("Diese Mod hat keine eigenen Einstellungen (reiner Inhalt, z. B. ein neuer Mond).", "This mod has no settings of its own (pure content, e.g. a new moon).")
                            : L.T("Diese Mod hat keine Einstellungen.", "This mod has no settings."));
                        rows.Add(new MenuRow { Section = "Status", Label = missing ? L.T("Fehlt", "Missing") : L.T("Installiert", "Installed"), Live = () => txt });
                        return rows;
                    }
                    foreach (var (pi, c) in cfgs)
                    {
                        var part = AutoRows(c, null, Restart);
                        if (cfgs.Count > 1) foreach (var r in part) r.Section = pi.Metadata.Name + " · " + r.Section;
                        rows.AddRange(part);
                    }
                    return rows;
                },
            };
        }

        // ---------- automatisch aus einer ConfigFile ----------
        internal static List<MenuRow> AutoRows(ConfigFile cfg, Func<ConfigEntryBase, bool> skip, string after)
        {
            var rows = new List<MenuRow>();
            List<ConfigEntryBase> entries;
            try { entries = cfg.Select(kv => kv.Value).ToList(); } catch { return rows; }
            // Abschnitte in der Reihenfolge ihres ersten Auftretens, Einträge darin in Original-Reihenfolge
            var order = new List<string>();
            foreach (var e in entries) if (!order.Contains(e.Definition.Section)) order.Add(e.Definition.Section);
            bool tr = cfg == LethalFlowPlugin.Cfg || cfg == Ext.Huntdown.Huntdown.Config; // 0.76: LethalFlow-Einstellungen auf Englisch anzeigen
            foreach (var sec in order)
                foreach (var e in entries.Where(x => x.Definition.Section == sec))
                {
                    if (skip != null && skip(e)) continue;
                    var kind = Live.Of(e);
                    var row = new MenuRow { Section = sec, Label = tr ? MenuEn.Label(e.Definition.Key) : e.Definition.Key, Desc = tr ? MenuEn.Desc(e.Description?.Description ?? "") : e.Description?.Description ?? "", Entry = e,
                        AfterChange = kind == LiveKind.Restart ? after : Live.Text(kind) };
                    if (HostRules.IsHostEntry(cfg, e)) HostRules.Mark(row);   // 0.87: HOST-Einstellungen nur für den Host
                    rows.Add(row);
                }
            return rows;
        }

        // ---------- LethalFlow (0.44: nach Themen) ----------
        // Abschnitte der Config je Thema. Unbekannte (neue Module) landen automatisch unter „Sonstiges“.
        private static (string id, string title, string info, string[] sections)[] Topics => new (string id, string title, string info, string[] sections)[]
        {
            ("lf-hud", L.T("Anzeige & HUD", "Display & HUD"), L.T("Fadenkreuz, HUD, Tab-Platz, Scan-Liste und alles, was auf deinem Bildschirm liegt. Nur auf deinem PC.", "Crosshair, HUD, utility slot, scan list and everything on your screen. Only on your PC."),
                new[] { "Fadenkreuz", "HUD", "Tab-Platz", "Scan-Liste", "Angebote beim Landen", "Namensschilder", "Trefferanzeige", "Leuchtspuren", "Signaturfarbe", "Inventar-Plus", "Chat im Rahmen" }),
            ("lf-grafik", L.T("Grafik & Himmel", "Graphics & sky"), L.T("Bildqualität, Planeten im All und Himmel.", "Image quality, planets in space and sky."),
                new[] { "HD-Grafik", "Planeten-Look", "Weltraum-Himmel", "Licht vom Himmel", "Pflanzen", "NavMesh" }),
            ("lf-winter", L.T("Winterlook", "Winter look"), L.T("Schnee, Lichterkette, Weihnachtsbäume und Glöckchen, jedes Jahr vom 15. November bis 31. Januar. Nur auf deinem PC, über die Bäume bestimmt der Host.", "Snow, fairy lights, Christmas trees and bells, every year from November 15 to January 31. Only on your PC, the host decides about the trees."),
                new[] { "Winterlook" }),
            ("lf-schiff", L.T("Schiff", "Ship"), L.T("Fenster, Monitore, Radar und das Schiff im All.", "Windows, monitors, radar and the ship in space."),
                new[] { "Schiffsfenster", "Im All nach draußen", "Touchscreen", "Zwei Radarkarten" }),
            ("lf-drohne", L.T("Drohne", "Drone"), L.T("Die Drohne: Aussehen, Kamera auf dem Schiffsmonitor und Beute holen.", "The drone: look, camera on the ship monitor and fetching loot."),
                new[] { "Drohne", "Drohnen-Ansicht" }),
            ("lf-terminal", "Terminal", L.T("Terminal-Befehle, Startbildschirm und Farben.", "Terminal commands, start screen and colours."),
                new[] { "Terminal", "Terminal-Farben" }),
            ("lf-spiel", L.T("Spieler & Ausrüstung", "Player & gear"), L.T("Ausdauer, Heilung, Akkus, Taschenlampen, Werkzeuge, Anzüge und Shop.", "Stamina, healing, batteries, flashlights, tools, suits and shop."),
                new[] { "Ausdauer", "Regeneration", "Akkus", "Taschenlampen", "Sprühdose", "Faustkampf", "Alles fallen lassen", "Leuchtfackel", "Shop", "Mond-Besuche" }),
            ("lf-fair", "Late Game & Fairness", L.T("Damit späte Quoten fair bleiben: Beute retten, Wiederbeleben, Käufe behalten, Wetter-Bonus, Fundstücke.", "Keeps late quotas fair: save loot, revive, keep purchases, weather bonus, remnants."),
                new[] { "Beute retten", "Wiederbeleben am Bett", "Riesen", "Käufe behalten", "Wetter-Bonus", "Fundstücke", "Leichen", "Alles verkaufen" }),
            ("lf-monster", L.T("Monster & Fallen", "Monsters & traps"), L.T("Neue Monster-Ideen, Fallen gegen Monster und was nach dem Tod passiert.", "New monster ideas, traps against monsters and what happens after death."),
                new[] { "Masked-Crew", "Besessene Masken", "Monster-Stimmen", "Jester", "Butler", "Fallen treffen Monster", "Bunkerspinne", "Monstern zuschauen", "Letzter Schrei" }),
            ("lf-beta", L.T("Beta-Werkzeuge", "Beta tools"), L.T("Tasten für Test-Werkzeuge: Haltungs-Editor für eigene Schrott-Items und Items ins Schiff legen. Feld anklicken, dann Taste drücken. Gilt nur auf deinem PC.", "Keys for test tools: hold pose editor for own scrap items and spawning items in the ship. Only on your PC."),
                new[] { "Beta-Tasten" }),
            ("lf-sound", "Sounds & Fixes", L.T("Sounds und Fehlerbehebungen aus anderen Mods.", "Sounds and fixes from other mods."),
                new[] { "Sounds", "Monster-Sounds", "Vanilla-Fixes" }),
        };

        private static bool id_Hunt() { try { return Ext.Huntdown.Huntdown.Config != null && Ext.Huntdown.Huntdown.Config.Count > 0; } catch { return false; } }

        // 0.71 Skill-Tree: Einstellungen gesperrter Module stehen nicht im Menü (Klassik und Hauptmenü: alles sichtbar)
        private static readonly Dictionary<string, string> sectionSkill = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Tab-Platz", "AUS-0" }, { "Scan-Liste", "AUS-8.1" }, { "Trefferanzeige", "CRW-12" }, { "Leuchtspuren", "AUS-9.1,AUS-9.2,AUS-9.3" },
            { "Schiffsfenster", "SCH-1,SCH-2" }, { "Im All nach draußen", "SCH-3" }, { "Touchscreen", "SCH-12" }, { "Zwei Radarkarten", "SCH-11" },
            { "Drohne", "SCH-6,SCH-7" }, { "Drohnen-Ansicht", "SCH-6" }, { "Bodycam", "NEU-8" },
            { "Sprühdose", "AUS-10.1" }, { "Faustkampf", "KOE-0" }, { "Alles fallen lassen", "AUS-00" }, { "Leuchtfackel", "AUS-11" },
            { "Wiederbeleben am Bett", "CRW-6" }, { "Riesen", "CRW-9" }, { "Fundstücke", "CRW-2" }, { "Leichen", "CRW-2" },
            { "Fallen treffen Monster", "CRW-10" }, { "Monstern zuschauen", "CRW-13" }, { "Beute retten", "WIR-9" }, { "Käufe behalten", "WIR-10" },
        };
        internal static bool SectionVisible(string section) => (section != Gameplay.Scrap.HoldEditor.KeySection || Gameplay.Scrap.TestTools.Unlocked) && (!sectionSkill.TryGetValue(section ?? "", out var sk) || Skills.Skills.Visible(sk));

        private static List<MenuRow> TopicRows(string[] sections)
        {
            sections = sections.Where(SectionVisible).ToArray();
            var set = new HashSet<string>(sections, StringComparer.Ordinal);
            var rows = AutoRows(LethalFlowPlugin.Cfg, e => !set.Contains(e.Definition.Section), Live.Text(LiveKind.Restart));
            foreach (var r in rows) if (r.Section == "Module") { r.AfterChange = L.T("wirkt nach einem Neustart", "takes effect after a restart"); r.Kind = LiveKind.Restart; }
            // Abschnitte in der Reihenfolge des Themas
            return rows.OrderBy(r => Array.IndexOf(sections, r.Section)).ToList();
        }

        // 0.74 (Punkt 8): Sprache ganz oben auf der LethalFlow-Seite (nur dieser PC)
        private static List<MenuRow> LangRows() => new List<MenuRow>
        {
            new MenuRow { Section = "Sprache", Label = L.T("Sprache", "Language"), Entry = L.Entry, Kind = LiveKind.Now, AfterChange = L.T("wirkt sofort", "takes effect now"),
                Desc = L.T("Sprache von LethalFlow auf diesem PC. Menü und Anzeigen wechseln sofort, Jarvis (Stimme, Erkennung, Antworten) nach einem Neustart. Gilt nur für dich, Mitspieler können eine andere Sprache haben.",
                           "Language of LethalFlow on this PC. Menu and displays switch now, Jarvis (voice, recognition, replies) after a restart. Only for you, teammates can use a different language.") },
        };

        // ---------- Jarvis (geordnet, wie bisher im LethalConfig-Eintrag) ----------
        private static List<MenuRow> JarvisRows()
        {
            var rows = new List<MenuRow>();
            var shown = new HashSet<ConfigEntryBase>();
            void E(string sec, ConfigEntryBase e, string label, float? min = null, float? max = null, string after = null)
            {
                if (e == null) return;
                shown.Add(e);
                var kind = after != null ? LiveKind.Restart : Live.Of(e);
                var row = new MenuRow { Section = sec, Label = label, Desc = MenuEn.Desc(e.Description?.Description ?? ""), Entry = e, Min = min, Max = max, Kind = kind,
                    AfterChange = after ?? Live.Text(kind) };
                if (label.StartsWith("HOST", StringComparison.Ordinal) || HostRules.IsHostEntry(LethalFlowPlugin.Cfg, e)) HostRules.Mark(row);   // 0.87
                rows.Add(row);
            }
            const string sName = "1 · Anrede", sAct = "2 · Aktivierung", sVoice = "3 · Stimme", sMates = "4 · Mitspieler", sShip = "5 · Schiff, Türen & Fallen", sBox = "6 · Blackbox", sRec = "7 · Erkennung";
            E(sName, Jarvis.Jarvis.CfgAddress, L.T("Wie soll Jarvis dich nennen?", "What should Jarvis call you?"));
            E(sName, Jarvis.Jarvis.CfgNick, L.T("Rufname", "Call name"));
            E(sName, Jarvis.Jarvis.CfgAliases, L.T("Namen-Aliase", "Name aliases"));
            E(sAct, Jarvis.Jarvis.CfgTrigger, L.T("Auslöser", "Trigger"));
            E(sAct, Jarvis.Jarvis.CfgHotword, "Hotword");
            // 0.68: die Taste steht jetzt im Reiter „Tasten“
            if (Jarvis.Jarvis.CfgKey != null) shown.Add(Jarvis.Jarvis.CfgKey);
            rows.Add(new MenuRow { Section = sAct, Label = L.T("Taste zum Sprechen", "Push-to-talk key"), Desc = L.T("Wird jetzt im Reiter „Tasten“ (Gruppe LethalFlow) eingestellt, zusammen mit allen anderen Tasten.", "Now set in the \"Keys\" tab (group LethalFlow), together with all other keys."),
                ButtonText = L.T("Zu den Tasten", "Go to keys"), Button = () => FlowMenu.GoTo("keys") });
            E(sVoice, Jarvis.Jarvis.CfgOutput, L.T("Jarvis-Ausgabe", "Jarvis output"));
            E(sVoice, Jarvis.Jarvis.CfgVolume, L.T("Lautstärke", "Volume"), 0f, 1f);
            E(sVoice, Jarvis.Jarvis.CfgSpeed, L.T("Sprechtempo", "Speaking speed"), 0.5f, 2f, L.T("wirkt nach einem Neustart", "takes effect after a restart"));
            E(sVoice, Jarvis.Jarvis.CfgRadio, L.T("Funk-Klang", "Radio sound"));
            E(sVoice, Jarvis.Jarvis.CfgWarnings, L.T("Warnungen von selbst", "Warnings on its own"));
            E(sVoice, Jarvis.Jarvis.CfgMonsterWarn, L.T("Monster-Warnungen von selbst", "Monster warnings on its own"));
            E(sVoice, Jarvis.Extras.CfgWhisper, L.T("Flüstern (selten, allein im Gebäude)", "Whispers (rare, alone in the building)"));
            E(sVoice, Jarvis.Jarvis.CfgSaleChance, L.T("Sale beim Landen ansagen (%)", "Announce sale at landing (%)"), 0f, 100f);
            E(sVoice, Jarvis.Jarvis.CfgIndicator, L.T("Jarvis-Anzeige", "Jarvis display"));
            E(sVoice, Gameplay.Hud.healthShow, L.T("Leben anzeigen", "Show health"));
            E(sVoice, Jarvis.Sonar.CfgLook, L.T("Kartenbild", "Map look"));
            E(sVoice, Jarvis.Sonar.CfgPulse, L.T("Sonar-Puls alle (Sekunden)", "Sonar pulse every (seconds)"), 2f, 8f);
            E(sVoice, Jarvis.Sonar.CfgFilm, L.T("Drohnenbild im Orbit", "Drone picture in orbit"));
            E(sVoice, Jarvis.Jarvis.CfgChatHide, L.T("Chat ausblenden nach (Sekunden)", "Hide chat after (seconds)"), 2f, 60f);
            rows.Add(new MenuRow { Section = sVoice, Label = L.T("Stimme testen", "Test voice"), Desc = L.T("Jarvis sagt einen kurzen Satz (nur im Spiel, nicht im Hauptmenü).", "Jarvis says a short sentence (only in game, not in the main menu)."), ButtonText = L.T("Testen", "Test"),
                Button = () => { var b = Jarvis.JarvisBehaviour.Instance; if (b != null) b.TestVoice(); } });
            E(sMates, Jarvis.Jarvis.CfgShare, L.T("Andere hören meinen Jarvis", "Others hear my Jarvis"));
            E(sMates, Jarvis.Jarvis.CfgHearOthers, L.T("Jarvis der anderen hören", "Hear the others' Jarvis"));
            E(sMates, Jarvis.Jarvis.CfgShareAllowed, L.T("HOST: Jarvis für andere hörbar erlaubt", "HOST: allow Jarvis audible to others"));
            E(sMates, Jarvis.Jarvis.CfgWalkieOnly, L.T("HOST: Nachrichten nur mit Walkie", "HOST: messages only with walkie"));
            E(sShip, Jarvis.Jarvis.CfgBuyConfirm, L.T("Rückfrage beim Kaufen", "Confirm when buying"));
            E(sShip, Jarvis.Jarvis.CfgShipRange, L.T("Schiffsnähe (Meter)", "Ship range (metres)"), 0f, 100f);
            E(sShip, Jarvis.Jarvis.CfgShipCmds, L.T("HOST: Schiffsbefehle erlaubt", "HOST: ship commands allowed"));
            E(sShip, Jarvis.Jarvis.CfgLeverCmd, L.T("HOST: Hebel erlaubt", "HOST: lever allowed"));
            E(sShip, Jarvis.Extras.CfgCountdown, L.T("Countdown beim Abheben", "Countdown at takeoff"));
            E(sShip, Jarvis.Facility.CfgDoors, L.T("HOST: Gebäudetüren erlaubt", "HOST: facility doors allowed"));
            E(sShip, Jarvis.Facility.CfgHazards, L.T("HOST: Fallen abschalten erlaubt", "HOST: disabling traps allowed"));
            E(sShip, Jarvis.Facility.CfgWalkie, L.T("HOST: Türen und Fallen nur mit Walkie", "HOST: doors and traps only with walkie"));
            E(sShip, Jarvis.Facility.CfgRange, L.T("HOST: Reichweite Türen und Fallen (m)", "HOST: range doors and traps (m)"), 3f, 50f);
            E(sBox, Jarvis.Jarvis.CfgBlackboxRecord, L.T("Meine letzten Sekunden aufnehmen", "Record my last seconds"));
            E(sBox, Jarvis.Jarvis.CfgBlackboxOffer, L.T("Aufnahmen anderer anbieten", "Offer others' recordings"));
            E(sRec, Jarvis.Jarvis.CfgHotwordConf, L.T("Hotword-Sicherheit", "Hotword confidence"), 0.3f, 1f);
            E(sRec, Jarvis.Jarvis.CfgListenSeconds, L.T("Zuhören nach Hotword (Sekunden)", "Listening after hotword (seconds)"), 2f, 15f);
            E(sRec, Jarvis.Jarvis.CfgLogHeard, L.T("Erkanntes ins Log", "Log what was heard"));
            E(sRec, Jarvis.Whisper.CfgOn, L.T("Whisper (genauere Erkennung)", "Whisper (more accurate recognition)"));
            E(sRec, Jarvis.Whisper.CfgGpu, L.T("Whisper auf der Grafikkarte", "Whisper on the graphics card"));
            E(sRec, Jarvis.Whisper.CfgModel, L.T("Whisper-Modell", "Whisper model"));
            E(sRec, Jarvis.Whisper.CfgShort, L.T("Whisper auch für kurze Befehle", "Whisper also for short commands"));
            E(sRec, Jarvis.Whisper.CfgThreads, L.T("Whisper Prozessor-Kerne", "Whisper CPU cores"), 1f, 16f);
            // 0.49: KI über die Claude-API
            const string sKi = "8 · KI (online)";   // 0.87: ohne festen Anbieternamen
            E(sKi, Jarvis.Ki.CfgUse, L.T("KI benutzen", "Use AI"));
            E(sKi, Jarvis.Ki.CfgMode, L.T("KI wann fragen", "When to ask AI"));
            E(sKi, Jarvis.Ki.CfgFiller, L.T("Überbrückungssätze", "Filler sentences"));
            E(sKi, Jarvis.Ki.CfgHostAllow, L.T("HOST: KI für alle erlauben", "HOST: allow AI for everyone"));
            E(sKi, Jarvis.Ki.CfgModel, L.T("HOST: KI-Modell", "HOST: AI model"));
            E(sKi, Jarvis.Ki.CfgLimit, L.T("HOST: KI-Anfragen pro Runde", "HOST: AI requests per round"), 0f, 2000f);
            E(sKi, Jarvis.Ki.CfgModelOther, L.T("HOST: Eigenes Modell (bei „Andere“)", "HOST: custom model (for \"Other\")"));
            rows.Add(new MenuRow { Section = sKi, Label = L.T("KI-Schlüssel", "AI key"),
                Desc = (Jarvis.KiKey.Any ? L.T("Vorhanden für: ", "Present for: ") + Jarvis.KiKey.Summary + L.T(" (verschlüsselt, nur auf diesem PC). ", " (encrypted, only on this PC). ") : L.T("Kein Schlüssel auf diesem PC. ", "No key on this PC. ")) +
                       L.T("Nur der Host braucht welche: Datei API-KEY.txt in diesen Ordner legen, ein Schlüssel pro Zeile (Claude sk-ant-…, ChatGPT sk-…, Gemini AIza… oder AQ.…), dann „Neu laden“. Jarvis verschlüsselt sie und löscht die Klartext-Datei.", "Only the host needs them: put a file API-KEY.txt into this folder, one key per line (Claude sk-ant-…, ChatGPT sk-…, Gemini AIza… or AQ.…), then \"Reload\". Jarvis encrypts them and deletes the plain text file."),
                ButtonText = L.T("Neu laden", "Reload"), Button = () => Jarvis.KiKey.Load() });
            // 0.87 (Wunsch 22.11.): Warnhinweis über dem Schlüssel-Ordner
            rows.Add(new MenuRow { Section = sKi, Label = "<color=" + Theme.RichHex(Theme.C.Red) + ">" + L.T("ACHTUNG: Schlüssel geheim halten", "WARNING: keep your key secret") + "</color>",
                Desc = L.T("Ein API-Schlüssel ist wie ein Passwort mit deinem Guthaben dahinter: Gib ihn nie weiter, auch nicht in Screenshots, Chats oder Mod-Paketen. LethalFlow speichert ihn verschlüsselt mit deinem Windows-Konto, löscht die Textdatei und schickt ihn nur direkt an den gewählten Anbieter. Mitspieler sehen ihn nie, ihre Fragen laufen über deinen PC.",
                           "An API key is like a password with your credit behind it: never share it, not even in screenshots, chats or mod packs. LethalFlow stores it encrypted with your Windows account, deletes the text file and only sends it directly to the provider you chose. Teammates never see it, their questions go through your PC.") });
            rows.Add(new MenuRow { Section = sKi, Label = L.T("Schlüssel-Ordner", "Key folder"), Desc = Jarvis.KiKey.Folder,
                ButtonText = L.T("Ordner öffnen", "Open folder"), Button = () => Jarvis.KiKey.OpenFolder() });
            // 0.54: Masken-Jarvis
            const string sMask = "9 · Masken-Jarvis";
            E(sMask, Jarvis.MaskJarvis.CfgOn, L.T("HOST: Masken haben einen Jarvis", "HOST: masks have a Jarvis"));
            E(sMask, Jarvis.MaskJarvis.CfgMin, L.T("HOST: Abstand min (Sekunden)", "HOST: interval min (seconds)"), 10f, 600f);
            E(sMask, Jarvis.MaskJarvis.CfgMax, L.T("HOST: Abstand max (Sekunden)", "HOST: interval max (seconds)"), 10f, 600f);
            E(sMask, Jarvis.MaskJarvis.CfgRange, L.T("HOST: Reichweite (Meter)", "HOST: range (metres)"), 5f, 60f);
            E(sMask, Jarvis.MaskJarvis.CfgEcho, L.T("HOST: Echo", "HOST: echo"));
            E(sMask, Jarvis.MaskJarvis.CfgEchoPct, L.T("HOST: Echo-Anteil (%)", "HOST: echo share (%)"), 0f, 100f);
            E(sMask, Jarvis.MaskJarvis.CfgPitch, L.T("Stimm-Abweichung (%)", "Voice deviation (%)"), 0f, 30f);
            // Alles Übrige aus [Jarvis] automatisch darunter
            foreach (var r in AutoRows(LethalFlowPlugin.Cfg, e => e.Definition.Section != Jarvis.Jarvis.Section || shown.Contains(e), Restart))
            { r.Section = "10 · Weitere"; rows.Add(r); }
            return rows;
        }

        // ---------- Mitspieler (0.23) ----------
        private static List<MenuRow> PlayerRows()
        {
            var rows = new List<MenuRow>();
            var sor = StartOfRound.Instance;
            var me = sor?.localPlayerController;
            if (me == null) return rows;
            var qm = me.quickMenuManager != null ? me.quickMenuManager : UnityEngine.Object.FindObjectOfType<QuickMenuManager>();
            bool jarvis = Jarvis.Jarvis.CfgVolume != null;
            var players = Jarvis.Names.Players().OrderBy(p => p == me ? 0 : 1).ThenBy(p => p.playerClientId).ToList();
            foreach (var p in players)
            {
                var pl = p;
                bool self = p == me;
                string sec = self ? "Du · " + (jarvis ? Jarvis.Names.OwnNick(p) : p.playerUsername) : Jarvis.Mates.Display(p) + (Jarvis.Mates.LocalName(p) != null ? "  (" + p.playerUsername + ")" : "");
                if (self)
                {
                    if (jarvis)
                    {
                        rows.Add(new MenuRow { Section = sec, Label = L.T("Dein Rufname (für alle)", "Your call name (for everyone)"), Entry = Jarvis.Jarvis.CfgNick, Desc = L.T("So nennen dich die Jarvis-Stimmen der anderen. Leer = Steam-Name.", "What the other players' Jarvis voices call you. Empty = Steam name.") });
                        rows.Add(new MenuRow { Section = sec, Label = L.T("Dein Jarvis", "Your Jarvis"), Entry = Jarvis.Jarvis.CfgVolume, Min = 0f, Max = 1f, Desc = L.T("Lautstärke deines eigenen Jarvis.", "Volume of your own Jarvis.") });
                    }
                }
                else
                {
                    rows.Add(new MenuRow { Section = sec, Label = L.T("Name (nur bei dir)", "Name (only for you)"), Entry = Jarvis.Mates.NameEntry(p), Desc = L.T("Eigener Name für diesen Spieler. Jarvis hört darauf (z. B. „Info Tom“) und nennt ihn so. Muss ein Wort sein, das die Spracherkennung kennt.", "Your own name for this player. Jarvis listens to it (e.g. \"Info Tom\") and uses it. Must be a word the speech recognition knows.") });
                    var slot = qm != null && qm.playerListSlots != null && (int)p.playerClientId < qm.playerListSlots.Length ? qm.playerListSlots[(int)p.playerClientId] : null;
                    if (slot != null && slot.volumeSlider != null)
                    {
                        var s = slot.volumeSlider;
                        rows.Add(new MenuRow { Section = sec, Label = L.T("Stimme", "Voice"), Desc = L.T("Wie laut du diesen Spieler hörst. Derselbe Regler wie in der Spielerliste des Pausenmenüs.", "How loud you hear this player. Same slider as in the pause menu player list."),
                            Min = s.minValue, Max = s.maxValue, Get = () => s.value, Set = v => s.value = v,
                            Format = v => Mathf.RoundToInt((v - s.minValue) / Mathf.Max(0.0001f, s.maxValue - s.minValue) * 100f) + " %" });
                    }
                    if (jarvis)
                        rows.Add(new MenuRow { Section = sec, Label = L.T("Sein Jarvis", "Their Jarvis"), Entry = Jarvis.Mates.JarvisEntry(p), Desc = L.T("Wie laut du den Jarvis dieses Spielers hörst (1 = normal).", "How loud you hear this player's Jarvis (1 = normal).") });
                }
                if (!self || me.isPlayerDead)
                    rows.Add(new MenuRow { Section = sec, Label = "Status", Live = () => Jarvis.ShipLog.MenuLine(pl, StartOfRound.Instance != null ? StartOfRound.Instance.localPlayerController : null),
                        Desc = me.isPlayerDead ? L.T("Als Toter siehst du live, wer gestorben ist und ob das Schiff davon weiß.", "While dead you see live who died and whether the ship knows.") :
                               L.T("Nur was dein PC weiß: ob du ihn tot gefunden hast, was das Schiff dir übertragen hat und wann er zuletzt am Schiff war (wird nur am Schiff aktualisiert).", "Only what your PC knows: whether you found them dead, what the ship sent you and when they were last at the ship (only updated at the ship).") });
                if (me.isPlayerDead) continue; // Tote können nicht schreiben
                rows.Add(new MenuRow { Section = sec, Label = self ? L.T("Notiz an dich", "Note to self") : L.T("Flüstern", "Whisper"), Placeholder = L.T("Nachricht …", "Message …"), ButtonText = L.T("Senden", "Send"),
                    Desc = (self ? L.T("Schreibt eine Notiz in deinen eigenen Chat.", "Writes a note into your own chat.") : L.T("Erscheint nur bei diesem Spieler im Chat (max. 120 Zeichen).", "Only shows up in this player's chat (max. 120 characters).")) +
                           L.T(" Senden geht am Schiff oder mit eingeschaltetem Walkie-Talkie, sonst wird die Nachricht gespeichert und am Schiff abgeschickt.", " Sending works at the ship or with a switched-on walkie-talkie, otherwise the message is stored and sent at the ship."),
                    Send = txt => Whisper.Send(pl, txt) });
            }
            return rows;
        }

        // ---------- Mods an/aus ----------
        private static List<MenuRow> ModsRows()
        {
            var rows = new List<MenuRow>();
            var packs = ModToggle.Scan();
            foreach (var p in packs.OrderBy(p => p.IsLibrary).ThenBy(p => p.Display, StringComparer.OrdinalIgnoreCase))
            {
                var entry = ModToggle.EntryFor(p);
                var desc = new System.Text.StringBuilder();
                if (p.Merged) desc.Append(L.T("Steckt schon in LethalFlow. Einschalten würde das LethalFlow-Modul abschalten und wieder das alte Original laden.\n\n", "Already built into LethalFlow. Switching it on would turn the LethalFlow module off and load the old original again.\n\n"));
                if (!string.IsNullOrEmpty(p.Description)) desc.Append(p.Description).Append("\n");
                desc.Append(L.T("Paket: ", "Package: ")).Append(p.Folder);
                if (p.NeededBy.Count > 0) desc.Append(L.T("\nWird gebraucht von: ", "\nNeeded by: ")).Append(string.Join(", ", p.NeededBy));
                var pack = p;
                rows.Add(new MenuRow
                {
                    Section = pack.Merged ? "Steckt in LethalFlow" : pack.IsLibrary ? "Bibliotheken (Vorsicht)" : "Mods",
                    Label = pack.Display, Desc = desc.ToString(), Entry = entry, AfterChange = L.T("wirkt nach einem Neustart", "takes effect after a restart"), Kind = LiveKind.Restart,
                    LockedReason = () =>
                        pack.Locked ? L.T("Wird für LethalFlow selbst gebraucht.", "Needed by LethalFlow itself.")
                        : pack.Merged && !entry.Value ? L.T("Steckt schon in LethalFlow und bleibt aus.", "Already built into LethalFlow and stays off.")
                        : null,
                });
            }
            // Reihenfolge der Abschnitte: Mods, Bibliotheken, Steckt in LethalFlow
            int Rank(string s) => s == "Mods" ? 0 : s.StartsWith("Bibliotheken") ? 1 : 2;
            return rows.OrderBy(r => Rank(r.Section)).ToList();
        }
    }
}

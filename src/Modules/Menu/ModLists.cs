// 0.73.6 (19.11.): Modify Flow links „Empfohlene Mods“ (unser Paket für die Gruppe, fehlende/ausgeschaltete rot)
// und darunter „Andere Mods“ (alles, was zusätzlich im Profil eingeschaltet ist – auch reine Inhalts-Mods ohne DLL und ohne
// Einstellungen, z. B. Monde wie 618-Eventide über DawnLib). Erkennung über die Paket-Ordner in BepInEx/plugins (manifest.json)
// plus Chainloader.PluginInfos (welche Plugin-DLL in welchem Ordner liegt, für die Einstellungs-Seite).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;

namespace LethalFlow.Modules.Menu
{
    internal static class ModLists
    {
        /// <summary>Unser Mod-Paket (Stand Profil NATE v80, 19.11.2026): Bibliotheken + große Mods, die neben LethalFlow laufen.</summary>
        internal static readonly (string folder, string name)[] Recommended =
        {
            ("notnotnotswipez-MoreCompany", "MoreCompany"),
            ("FlipMods-TooManyEmotes", "TooManyEmotes"),
            ("etherealemil-UsualScrap", "UsualScrap"),
            ("DiFFoZ-LethalPerformance", "LethalPerformance"),
            ("TeamXiaolan-DawnLib", "DawnLib"),
            ("Evaisa-LethalLib", "LethalLib"),
            ("Rune580-LethalCompany_InputUtils", "InputUtils"),
            ("Sigurd-CSync", "CSync"),
            ("Zaggy1024-PathfindingLib", "PathfindingLib"),
            ("mattymatty-MonkeyInjectionLibrary", "MonkeyInjectionLibrary"),
            ("DiFFoZ-HarmonyXTranspilerFix", "HarmonyXTranspilerFix"),
            ("Hamunii-DetourContext_Dispose_Fix", "DetourContext Dispose Fix"),
            ("Hamunii-AutoHookGenPatcher", "AutoHookGenPatcher"),
            ("Evaisa-HookGenPatcher", "HookGenPatcher"),
            ("Evaisa-FixPluginTypesSerialization", "FixPluginTypesSerialization"),
            ("MonoDetour-MonoDetour", "MonoDetour"),
            ("MonoDetour-MonoDetour_BepInEx_5", "MonoDetour BepInEx 5"),
        };

        internal sealed class Pack
        {
            public string Folder, Name, Version = "", Desc = "";
            public bool Present, Enabled, HasCode;
            public List<PluginInfo> Plugins = new List<PluginInfo>();
        }

        private static readonly HashSet<string> DocFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "manifest.json", "readme.md", "changelog.md", "icon.png", "license", "license.txt", "license.md" };

        private static IEnumerable<string> Roots()
        {
            yield return Paths.PluginPath;
            if (!string.IsNullOrEmpty(Paths.PatcherPluginPath)) yield return Paths.PatcherPluginPath;
            // 0.73.6b: manche Pakete (z. B. MonoDetour) legen ihre DLLs nach BepInEx/core/<Paket>
            if (!string.IsNullOrEmpty(Paths.BepInExAssemblyDirectory)) yield return Paths.BepInExAssemblyDirectory;
        }

        /// <summary>Alle Paket-Ordner (mit manifest.json) aus plugins/patchers, zusammengeführt nach Ordnername.</summary>
        internal static Dictionary<string, Pack> Scan()
        {
            var map = new Dictionary<string, Pack>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in Roots())
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var dir in Directory.GetDirectories(root))
                    {
                        var folder = Path.GetFileName(dir);
                        string[] files;
                        try { files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories); } catch { continue; }
                        bool manifest = files.Any(f => Path.GetFileName(f).Equals("manifest.json", StringComparison.OrdinalIgnoreCase));
                        if (!map.TryGetValue(folder, out var p)) { p = new Pack { Folder = folder }; map[folder] = p; }
                        p.Present |= manifest || files.Length > 0;
                        // eingeschaltet: Pakete mit Code = mindestens eine .dll ohne .old (Thunderstore hängt beim Ausschalten .old an);
                        // reine Inhalts-Pakete = mindestens eine echte Datei ohne .old (Doku zählt nicht)
                        bool hasCode = files.Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".dll.old", StringComparison.OrdinalIgnoreCase));
                        if (hasCode) p.HasCode = true;
                        p.Enabled |= hasCode
                            ? files.Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                            : files.Any(f => !f.EndsWith(".old", StringComparison.OrdinalIgnoreCase) && !DocFiles.Contains(Path.GetFileName(f)));
                        if (manifest && string.IsNullOrEmpty(p.Name))
                        {
                            try
                            {
                                var j = File.ReadAllText(Path.Combine(dir, "manifest.json"));
                                p.Name = Field(j, "name")?.Replace('_', ' ');
                                p.Version = Field(j, "version_number") ?? "";
                                p.Desc = Field(j, "description") ?? "";
                            }
                            catch { }
                        }
                        if (!manifest && !p.Plugins.Any()) p.Name = p.Name ?? folder;
                    }
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Modify Flow] Mod-Ordner lesen: " + e.Message); }
            }
            foreach (var p in map.Values) if (string.IsNullOrEmpty(p.Name)) { int i = p.Folder.IndexOf('-'); p.Name = i > 0 ? p.Folder.Substring(i + 1).Replace('_', ' ') : p.Folder; }
            // Plugin-DLLs ihrem Paket-Ordner zuordnen
            foreach (var info in Chainloader.PluginInfos.Values)
            {
                var f = FolderOf(info);
                if (f != null && map.TryGetValue(f, out var p)) p.Plugins.Add(info);
            }
            return map;
        }

        /// <summary>Erster Ordner unter BepInEx/plugins, in dem die Plugin-DLL liegt (null = lose DLL).</summary>
        internal static string FolderOf(PluginInfo info)
        {
            try
            {
                var loc = info?.Location;
                if (string.IsNullOrEmpty(loc)) return null;
                var root = Path.GetFullPath(Paths.PluginPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(loc);
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
                var rest = full.Substring(root.Length);
                int i = rest.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar });
                return i > 0 ? rest.Substring(0, i) : null;
            }
            catch { return null; }
        }

        private static string Field(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : null;
        }

        internal static bool IsOwn(string folder) => LethalFlowPlugin.IsOwnFolder(folder);
        internal static bool IsRecommended(string folder) => Recommended.Any(r => r.folder.Equals(folder, StringComparison.OrdinalIgnoreCase));
    }
}

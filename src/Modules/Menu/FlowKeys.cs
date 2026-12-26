// Modify Flow – Tastenbelegung (eigener Code, 0.68 16.11.)
// Eine Stelle für ALLE Tasten: Vanilla (InputSystem.actions, gespeichert wie im Spiel unter "Bindings" in LCGeneralSaveData),
// Mods mit InputUtils (deren eigene Dateien in BepInEx/config/controls bzw. global) und LethalFlow selbst ([Tasten] in der LethalFlow-Config).
// Jede Aktion hat eine Taste und eine Zweittaste („Alternativ“).
// Vanilla-Zweittaste: hat die Aktion schon eine zweite Tastatur-Belegung, wird die benutzt. Sonst hängt LethalFlow eine Belegung
// namens "LF_alt" an die Aktion an (Pfad steht in [Tasten (Spiel-Zweittaste)]); die Vanilla-Indizes verschieben sich dadurch nicht.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LethalFlow.Modules.Menu
{
    /// <summary>Eine LethalFlow-Taste (Aktion mit zwei Belegungen, Werte in [Tasten]).</summary>
    internal sealed class FlowKey
    {
        public string Id, Label, Desc, Ctx;
        public string DefA, DefB;
        public ConfigEntry<string> A, B;
        public InputAction Action;

        public bool Pressed => Action != null && Action.enabled && Action.IsPressed();
        public string Path => A != null && !string.IsNullOrEmpty(A.Value) ? A.Value : (B != null ? B.Value : "");

        /// <summary>Kurzer Anzeigename der Haupttaste, z. B. "F" oder "LMB" (für Hinweise im HUD).</summary>
        public string Short => FlowKeys.ShortName(Path);

        /// <summary>true, wenn path eine der beiden Belegungen ist.</summary>
        public bool Uses(string path) => !string.IsNullOrEmpty(path) &&
            (string.Equals(A?.Value, path, StringComparison.OrdinalIgnoreCase) || string.Equals(B?.Value, path, StringComparison.OrdinalIgnoreCase));

        internal void Apply()
        {
            if (Action == null) return;
            bool en = Action.enabled;
            try
            {
                Action.Disable();
                Action.ApplyBindingOverride(0, A.Value ?? "");
                Action.ApplyBindingOverride(1, B.Value ?? "");
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"[Tasten] {Id}: {e.Message}"); }
            if (en) Action.Enable();
        }
    }

    internal enum KeySource { Vanilla, Flow, InputUtils }

    /// <summary>Eine Zeile im Reiter „Tasten“.</summary>
    internal sealed class KeyRow
    {
        public string Id, Group, Label, Desc = "", Ctx = "Spieler";
        public KeySource Source;
        public InputAction Action;
        public int IdxA = -1, IdxB = -1;       // Vanilla/InputUtils: Belegungs-Index
        public bool AltAppend;                 // Vanilla: Zweittaste = angehängte LF_alt-Belegung (Wert in AltEntry)
        public ConfigEntry<string> AltEntry;
        public bool AltPossible = true;
        public string ReadOnly;                // != null: nicht änderbar (Text = Grund)
        public FlowKey Flow;
        public object IuOwner;                 // LcInputActions

        public string Def(int slot)
        {
            try
            {
                if (Source == KeySource.Flow) return slot == 0 ? Flow.DefA : Flow.DefB;
                if (slot == 0) return IdxA >= 0 ? FlowKeys.Clean(Action.bindings[IdxA].path) : "";
                if (AltAppend) return "";
                return IdxB >= 0 ? FlowKeys.Clean(Action.bindings[IdxB].path) : "";
            }
            catch { return ""; }
        }

        public string Get(int slot)
        {
            try
            {
                if (Source == KeySource.Flow) return (slot == 0 ? Flow.A.Value : Flow.B.Value) ?? "";
                if (slot == 0) return IdxA >= 0 ? FlowKeys.Clean(Action.bindings[IdxA].effectivePath) : "";
                if (AltAppend) return AltEntry != null ? AltEntry.Value ?? "" : "";
                return IdxB >= 0 ? FlowKeys.Clean(Action.bindings[IdxB].effectivePath) : "";
            }
            catch { return ""; }
        }
    }

    internal static class FlowKeys
    {
        internal const string Section = "Tasten", AltSection = "Tasten (Spiel-Zweittaste)", AltName = "LF_alt";
        internal const string GroupFlow = "LethalFlow";
        private static readonly List<FlowKey> flow = new List<FlowKey>();
        private static readonly Dictionary<string, ConfigEntry<string>> vanillaAlt = new Dictionary<string, ConfigEntry<string>>(StringComparer.Ordinal);
        private static bool installed;

        internal static IReadOnlyList<FlowKey> Flow => flow;

        // ---------- LethalFlow-Tasten anmelden ----------

        /// <summary>LethalFlow-Taste anmelden. seedA/seedB = alter Wert (aus einer früheren Config-Zeile), wird nur beim ersten Mal übernommen.</summary>
        internal static FlowKey Register(string id, string label, string desc, string ctx, string defA, string defB = "", string seedA = null, string seedB = null)
        {
            var c = LethalFlowPlugin.Cfg;
            var k = new FlowKey { Id = id, Label = label, Desc = desc, Ctx = ctx ?? "Spieler", DefA = defA ?? "", DefB = defB ?? "" };
            k.A = c.Bind(Section, id, seedA ?? k.DefA, label + ": Taste. " + desc + " Ändern im Modify-Flow-Reiter „Tasten“.");
            k.B = c.Bind(Section, id + " (Alternativ)", seedB ?? k.DefB, label + ": Zweittaste (leer = keine).");
            k.Action = new InputAction("LF_" + id, InputActionType.Button);
            string baseA = string.IsNullOrEmpty(k.DefA) ? "<Keyboard>/f24" : k.DefA;
            k.Action.AddBinding(baseA);
            k.Action.AddBinding(string.IsNullOrEmpty(k.DefB) ? baseA : k.DefB);
            k.Apply();
            k.A.SettingChanged += (_, __) => k.Apply();
            k.B.SettingChanged += (_, __) => k.Apply();
            k.Action.Enable();
            flow.Add(k);
            return k;
        }

        /// <summary>Alte Tasten-Zeile eines Moduls lesen und aus der Config (und damit aus dem Menü) nehmen. Rückgabe: alter Wert oder null, wenn Standard.</summary>
        internal static string Adopt(ConfigEntry<string> legacy, bool remove = true)
        {
            if (legacy == null) return null;
            string v = legacy.Value;
            string def = legacy.DefaultValue as string;
            if (remove) try { legacy.ConfigFile.Remove(legacy.Definition); } catch { }
            return string.IsNullOrEmpty(v) || v == def ? null : v;
        }

        /// <summary>Tastenname im Unity-Key-Format (Jarvis alt: "J", "F4", "Backquote") → Pfad "&lt;Keyboard&gt;/j".</summary>
        internal static string FromKeyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            name = name.Trim();
            if (name.StartsWith("<")) return name;
            if (!Enum.TryParse(name, true, out Key k) || k == Key.None) return null;
            try { var kb = Keyboard.current; if (kb != null && kb[k] != null) return "<Keyboard>/" + kb[k].name; } catch { }
            var s = k.ToString();
            if (s.StartsWith("Digit")) return "<Keyboard>/" + s.Substring(5);
            return "<Keyboard>/" + char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        // ---------- Start ----------

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(IngamePlayerSettings), "UpdateGameToMatchSettings"), postfix: new HarmonyMethod(typeof(FlowKeys), nameof(AfterVanillaLoad)));
            h.Patch(AccessTools.Method(typeof(IngamePlayerSettings), "DiscardChangedSettings"), postfix: new HarmonyMethod(typeof(FlowKeys), nameof(AfterVanillaLoad)));
            h.Patch(AccessTools.Method(typeof(IngamePlayerSettings), "ResetSettingsToDefault"), postfix: new HarmonyMethod(typeof(FlowKeys), nameof(AfterVanillaLoad)));
            // Spiel-Zweittasten aus der Config sofort anhängen (Aktionen gibt es ab Spielstart)
            AfterVanillaLoad();
            LethalFlowPlugin.Log.LogInfo($"[Tasten] aktiv, {flow.Count} LethalFlow-Tasten.");
        }

        private static void AfterVanillaLoad() { try { ApplyVanillaAlts(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] Zweittasten: " + e.Message); } }

        private static InputActionAsset Asset { get { try { return InputSystem.actions; } catch { return null; } } }

        private static ConfigEntry<string> AltEntryFor(InputAction a)
        {
            if (vanillaAlt.TryGetValue(a.name, out var e)) return e;
            e = LethalFlowPlugin.Cfg.Bind(AltSection, a.name, "", "Zweittaste für die Spiel-Aktion " + a.name + " (leer = keine). Ändern im Modify-Flow-Reiter „Tasten“.");
            vanillaAlt[a.name] = e;
            return e;
        }

        /// <summary>Hängt bzw. setzt die LF_alt-Belegungen an den Spiel-Aktionen nach der Config.</summary>
        internal static void ApplyVanillaAlts()
        {
            var asset = Asset;
            if (asset == null) return;
            foreach (var map in asset.actionMaps)
                foreach (var a in map.actions)
                {
                    // nur Aktionen, für die schon eine Zweittaste in der Datei steht (oder die im Menü offen waren)
                    if (!vanillaAlt.ContainsKey(a.name) && !HasOrphan(new ConfigDefinition(AltSection, a.name))) continue;
                    SetAppendedAltAll(a.name, AltEntryFor(a).Value);
                }
        }

        private static PropertyInfo orphanProp;
        private static bool HasOrphan(ConfigDefinition d)
        {
            try
            {
                if (orphanProp == null) orphanProp = AccessTools.Property(typeof(ConfigFile), "OrphanedEntries");
                var dict = orphanProp?.GetValue(LethalFlowPlugin.Cfg) as IDictionary;
                return dict != null && dict.Contains(d);
            }
            catch { return false; }
        }

        private static int FindAppended(InputAction a)
        {
            var bs = a.bindings;
            for (int i = 0; i < bs.Count; i++) if (bs[i].name == AltName) return i;
            return -1;
        }

        /// <summary>0.68.1: alle Eingabe-Sammlungen des Spiels (InputSystem.actions und, falls eine eigene Kopie, die von PlayerInput).</summary>
        private static List<InputActionAsset> Assets()
        {
            var list = new List<InputActionAsset>();
            var a = Asset; if (a != null) list.Add(a);
            InputActionAsset p = null;
            try { var s = IngamePlayerSettings.Instance; p = s != null && s.playerInput != null ? s.playerInput.actions : null; } catch { }
            if (p != null && !ReferenceEquals(p, a)) list.Add(p);
            return list;
        }

        private static void SetAppendedAltAll(string action, string path)
        {
            foreach (var asset in Assets())
            {
                var a = asset.FindAction(action, false);
                if (a != null) SetAppendedAlt(asset, a, path);
            }
        }

        /// <summary>Setzt die angehängte Zweittaste einer Spiel-Aktion (leer = Belegung bleibt, aber ohne Taste).
        /// 0.68.1: wie das Spiel beim Umbelegen die ganze Sammlung aus- und wieder einschalten (Test 0.68.0: Zweittaste wirkte erst nach Neustart).</summary>
        private static void SetAppendedAlt(InputActionAsset asset, InputAction a, string path)
        {
            path = path ?? "";
            int idx = FindAppended(a);
            if (idx < 0 && path.Length == 0) return;
            if (idx >= 0 && a.bindings[idx].path == path) return;
            bool was = asset.actionMaps.Any(m => m.enabled);
            try
            {
                asset.Disable();
                if (idx < 0) a.AddBinding(path).WithName(AltName);
                else a.ChangeBinding(idx).WithPath(path);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"[Tasten] Zweittaste {a.name}: {e.Message}"); }
            finally { if (was) asset.Enable(); }
        }

        // ---------- Zeilen sammeln ----------

        internal static List<KeyRow> Rows()
        {
            var rows = new List<KeyRow>();
            try { VanillaRows(rows); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] Spiel-Tasten: " + e); }
            foreach (var k in flow)
                if (Skills.Skills.Visible(SkillFor(k.Id)))   // 0.71: Tasten gesperrter Skills nicht zeigen
                rows.Add(new KeyRow { Id = "lf:" + k.Id, Group = GroupFlow, Label = MenuEn.Label(k.Label), Desc = MenuEn.Desc(k.Desc), Ctx = k.Ctx, Source = KeySource.Flow, Flow = k, Action = k.Action });
            try { InputUtilsRows(rows); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] InputUtils-Tasten: " + e); }
            return rows;
        }

        /// <summary>0.71 Skill-Tree: welche LethalFlow-Taste zu welchem Skill gehört (null = immer).</summary>
        internal static string SkillFor(string id)
        {
            switch (id)
            {
                case "faeuste": return "KOE-0";
                case "leuchtfackel": return Gameplay.Feel.Flare.Skill;
                case "alles-ablegen": return "AUS-00";
                case "platz-5": return "AUS-1.1";
                case "platz-6": return "AUS-1.2";
                case "platz-7": return "AUS-1.3";
                case "platz-8": case "platz-9": return "!";
                case "jarvis": return "JAR-1";
                case "drohne-schuss": return "NEU-2";
            }
            if (id.StartsWith("spray-")) return "AUS-10.1";
            if (id.StartsWith("zuschauen-")) return "CRW-13";
            if (id.StartsWith("drohne-")) return "SCH-7";
            if (id.StartsWith("touch-")) return "SCH-12";
            return null;
        }

        private static readonly HashSet<string> skipActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Look", "SpeedCheat", "SetFreeCamera" };

        private static bool IsKbm(string path) =>
            !string.IsNullOrEmpty(path) && (path.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase) || path.StartsWith("<Mouse>", StringComparison.OrdinalIgnoreCase));

        private static bool IsAxis(string path) =>
            (path.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) >= 0 && !path.EndsWith("/up") && !path.EndsWith("/down"))
            || path.IndexOf("delta", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf("position", StringComparison.OrdinalIgnoreCase) >= 0;

        private static void VanillaRows(List<KeyRow> rows)
        {
            var asset = Asset;
            if (asset == null) return;
            foreach (var map in asset.actionMaps)
            {
                if (string.Equals(map.name, "UI", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var a in map.actions)
                {
                    if (skipActions.Contains(a.name)) continue;
                    var bs = a.bindings;
                    var singles = new List<int>(); int appended = -1;
                    var parts = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                    var partOrder = new List<string>();
                    for (int i = 0; i < bs.Count; i++)
                    {
                        var b = bs[i];
                        if (b.isComposite)
                        {
                            int j = i + 1;
                            for (; j < bs.Count && bs[j].isPartOfComposite; j++)
                            {
                                if (!IsKbm(bs[j].path)) continue;
                                string pn = bs[j].name ?? "";
                                if (!parts.TryGetValue(pn, out var l)) { parts[pn] = l = new List<int>(); partOrder.Add(pn); }
                                l.Add(j);
                            }
                            i = j - 1;
                            continue;
                        }
                        if (b.isPartOfComposite || !IsKbm(b.path)) continue;
                        if (b.name == AltName) { appended = i; continue; }
                        singles.Add(i);
                    }
                    var (group, ctx) = Names.GroupOf(a.name);
                    foreach (var pn in partOrder)
                    {
                        var l = parts[pn];
                        rows.Add(new KeyRow
                        {
                            Id = "v:" + a.name + "/" + pn, Group = group, Ctx = ctx, Label = Names.Label(a.name, pn), Source = KeySource.Vanilla, Action = a,
                            IdxA = l[0], IdxB = l.Count > 1 ? l[1] : -1, AltPossible = l.Count > 1,
                            Desc = L.T("Spiel-Aktion " + a.name + " (" + pn + "). Auch in den normalen Spiel-Einstellungen." + (l.Count > 1 ? "" : " Eine Zweittaste geht bei Richtungstasten nicht."), "Game action " + a.name + " (" + pn + "). Also in the normal game settings." + (l.Count > 1 ? "" : " Direction keys cannot have a second key.")),
                        });
                    }
                    if (singles.Count == 0) continue;
                    var row = new KeyRow
                    {
                        Id = "v:" + a.name, Group = group, Ctx = ctx, Label = Names.Label(a.name, null), Source = KeySource.Vanilla, Action = a,
                        IdxA = singles[0], Desc = "Spiel-Aktion " + a.name + ". Auch in den normalen Spiel-Einstellungen.",
                    };
                    if (singles.Count > 1) row.IdxB = singles[1];
                    else { row.AltAppend = true; row.AltEntry = AltEntryFor(a); row.IdxB = appended; }
                    if (IsAxis(bs[singles[0]].path)) { row.ReadOnly = "Mausrad/Mausbewegung, fest."; row.AltPossible = false; }
                    rows.Add(row);
                }
            }
        }

        // ---------- InputUtils (per Reflection, damit LethalFlow nicht davon abhängt) ----------

        private static Type iuApi, iuActions, iuOverrideType;
        private static bool iuLooked;

        private static bool IuReady()
        {
            if (!iuLooked)
            {
                iuLooked = true;
                try
                {
                    var info = Chainloader.PluginInfos.Values.FirstOrDefault(p => p?.Instance != null && p.Instance.GetType().Assembly.GetType("LethalCompanyInputUtils.LcInputActionApi") != null);
                    if (info == null) return false;
                    var asm = info.Instance.GetType().Assembly;
                    iuApi = asm.GetType("LethalCompanyInputUtils.LcInputActionApi");
                    iuActions = asm.GetType("LethalCompanyInputUtils.Api.LcInputActions");
                    iuOverrideType = asm.GetType("LethalCompanyInputUtils.Config.BindingOverrideType");
                }
                catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] InputUtils nicht lesbar: " + e.Message); }
            }
            return iuApi != null && iuActions != null;
        }

        private static IEnumerable<object> IuAll()
        {
            if (!IuReady()) return Enumerable.Empty<object>();
            var p = AccessTools.Property(iuApi, "InputActions");
            return (p?.GetValue(null) as IEnumerable)?.Cast<object>().ToList() ?? (IEnumerable<object>)Enumerable.Empty<object>();
        }

        private static void InputUtilsRows(List<KeyRow> rows)
        {
            foreach (var o in IuAll())
            {
                var asset = AccessTools.Property(iuActions, "Asset")?.GetValue(o) as InputActionAsset;
                var plugin = AccessTools.Property(iuActions, "Plugin")?.GetValue(o) as BepInEx.BepInPlugin;
                if (asset == null) continue;
                string modName = plugin != null ? plugin.Name : "Mod";
                foreach (var map in asset.actionMaps)
                    foreach (var a in map.actions)
                    {
                        var bs = a.bindings;
                        var kbm = new List<int>();
                        for (int i = 0; i < bs.Count; i++)
                        {
                            var p = bs[i].path ?? "";
                            if (bs[i].isComposite || bs[i].isPartOfComposite) continue;
                            if (IsKbm(p) || p == "<InputUtils-Kbm-Not-Bound>") kbm.Add(i);
                        }
                        if (kbm.Count == 0) continue;
                        string label = !string.IsNullOrEmpty(bs[kbm[0]].name) ? bs[kbm[0]].name : a.name;
                        rows.Add(new KeyRow
                        {
                            Id = "iu:" + modName + "/" + a.name, Group = "Andere Mods · " + modName, Label = label, Source = KeySource.InputUtils, Action = a, IuOwner = o,
                            IdxA = kbm[0], IdxB = kbm.Count > 1 ? kbm[1] : -1, AltPossible = kbm.Count > 1,
                            Desc = modName + ": " + a.name + L.T(". Gespeichert in den InputUtils-Dateien der Mod." + (kbm.Count > 1 ? "" : " Diese Mod hat keine Zweittaste vorgesehen."), ". Saved in the mod's InputUtils files." + (kbm.Count > 1 ? "" : " This mod has no second key.")),
                        });
                    }
            }
        }

        private static void IuSave(object owner)
        {
            try
            {
                var save = AccessTools.Method(iuActions, "Save");
                if (save == null || iuOverrideType == null) return;
                foreach (var name in new[] { "Global", "Local" })
                    try { save.Invoke(owner, new[] { Enum.Parse(iuOverrideType, name) }); }
                    catch (Exception e) { LethalFlowPlugin.Log.LogWarning($"[Tasten] InputUtils {name}: {e.InnerException?.Message ?? e.Message}"); }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] InputUtils speichern: " + e.Message); }
        }

        /// <summary>InputUtils hält eigene Profil-Overrides für die Spiel-Tasten (controls/LethalCompanyOverrides.json).
        /// Stand dort etwas Altes, überschrieb es je nach Einstellung die Spiel-Tasten → mit dem aktuellen Stand gleichziehen.</summary>
        private static void IuWriteVanillaLocal(InputActionAsset asset)
        {
            if (!IuReady() || iuOverrideType == null) return;
            try
            {
                var asm = iuApi.Assembly;
                var ovType = asm.GetType("LethalCompanyInputUtils.Data.BindingOverrides");
                var ext = asm.GetType("LethalCompanyInputUtils.Config.BindingOverrideTypeExtensions");
                if (ovType == null || ext == null) return;
                var bindings = new List<InputBinding>();
                foreach (var m in asset.actionMaps) foreach (var b in m.bindings) if (b.name != AltName) bindings.Add(b);
                var ov = Activator.CreateInstance(ovType, new object[] { bindings });
                string json = (string)AccessTools.Method(ovType, "AsJson").Invoke(ov, null);
                string file = (string)AccessTools.Method(ext, "GetJsonPath").Invoke(null, new[] { Enum.Parse(iuOverrideType, "Local"), "LethalCompanyOverrides" });
                var dir = System.IO.Path.GetDirectoryName(file);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;   // InputUtils hat noch nie etwas gespeichert → nichts zu überschreiben
                File.WriteAllText(file, json);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] InputUtils Spiel-Tasten-Datei: " + (e.InnerException?.Message ?? e.Message)); }
        }

        // ---------- Schreiben ----------

        /// <summary>Schreibt geänderte Tasten. changes: (Zeile, 0 = Taste / 1 = Alternativ) → neuer Pfad ("" = keine). Rückgabe: Namen, die nicht klappten.</summary>
        internal static List<string> Apply(Dictionary<(KeyRow row, int slot), string> changes)
        {
            var failed = new List<string>();
            bool vanilla = false, cfg = false; var iu = new HashSet<object>();
            foreach (var kv in changes)
            {
                var r = kv.Key.row; int slot = kv.Key.slot; string path = kv.Value ?? "";
                try
                {
                    switch (r.Source)
                    {
                        case KeySource.Flow:
                            (slot == 0 ? r.Flow.A : r.Flow.B).Value = path; cfg = true; break;
                        case KeySource.Vanilla:
                            if (slot == 1 && r.AltAppend) { r.AltEntry.Value = path; cfg = true; SetAppendedAltAll(r.Action.name, path); r.IdxB = FindAppended(r.Action); }
                            else SetOverride(r.Action, slot == 0 ? r.IdxA : r.IdxB, path);
                            vanilla = true; break;
                        case KeySource.InputUtils:
                            SetOverride(r.Action, slot == 0 ? r.IdxA : r.IdxB, path.Length == 0 ? "<InputUtils-Kbm-Not-Bound>" : path);
                            iu.Add(r.IuOwner); break;
                    }
                }
                catch (Exception e) { failed.Add(r.Label); LethalFlowPlugin.Log.LogWarning($"[Tasten] {r.Id}: {e}"); }
            }
            if (cfg) try { LethalFlowPlugin.Cfg.Save(); } catch { }
            if (vanilla) SaveVanilla();
            foreach (var o in iu) IuSave(o);
            LethalFlowPlugin.Log.LogInfo($"[Tasten] {changes.Count} Änderung(en) gespeichert" + (failed.Count > 0 ? ", Fehler: " + string.Join(", ", failed) : "."));
            return failed;
        }

        private static void SetOverride(InputAction a, int idx, string path)
        {
            if (idx < 0) return;
            var b = a.bindings[idx];
            if (string.Equals(b.path, path, StringComparison.Ordinal)) a.RemoveBindingOverride(idx);
            else a.ApplyBindingOverride(idx, path);
        }

        /// <summary>Wie das Spiel selbst: Overrides als JSON in settings + unsavedSettings und in LCGeneralSaveData "Bindings".</summary>
        private static void SaveVanilla()
        {
            var asset = Asset;
            if (asset == null) return;
            var s = IngamePlayerSettings.Instance;
            // wie das Spiel nach dem Umbelegen: Sammlung neu einschalten, damit alles neu aufgelöst wird
            try { bool en = asset.actionMaps.Any(m => m.enabled); asset.Disable(); if (en) asset.Enable(); } catch { }
            string json = asset.SaveBindingOverridesAsJson();
            if (s != null)
            {
                if (s.settings != null) s.settings.keyBindings = json;
                if (s.unsavedSettings != null) s.unsavedSettings.keyBindings = json;
            }
            // 0.68.1: dieselben Overrides auch in eine evtl. eigene PlayerInput-Kopie, damit sie sofort wirken (wie nach dem Laden)
            foreach (var other in Assets())
                if (!ReferenceEquals(other, asset))
                    try { bool en = other.actionMaps.Any(m => m.enabled); other.Disable(); other.LoadBindingOverridesFromJson(json, true); if (en) other.Enable(); }
                    catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] PlayerInput-Kopie: " + e.Message); }
            try { ES3.Save("Bindings", json, "LCGeneralSaveData"); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Tasten] Spiel-Tasten nicht gespeichert: " + e.Message); }
            IuWriteVanillaLocal(asset);
        }

        // ---------- Namen ----------

        internal static string Clean(string p) => p == null || p == "<InputUtils-Kbm-Not-Bound>" ? "" : p;

        internal static string Display(string v)
        {
            if (string.IsNullOrEmpty(v)) return "–";
            string n = v.Contains("/") ? v.Substring(v.LastIndexOf('/') + 1) : v.Trim();
            if (v.StartsWith("<Mouse>/", StringComparison.OrdinalIgnoreCase))
                switch (v.Substring(8))
                {
                    case "leftButton": return "Maus links";
                    case "rightButton": return "Maus rechts";
                    case "middleButton": return "Mausrad-Klick";
                    case "backButton": return "Maus-Taste 4";
                    case "forwardButton": return "Maus-Taste 5";
                    case "scroll/up": return "Mausrad hoch";
                    case "scroll/down": return "Mausrad runter";
                    case "scroll": case "scroll/y": return "Mausrad";
                }
            try
            {
                var kb = Keyboard.current;
                if (kb != null && v.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase))
                {
                    var c = kb.TryGetChildControl(v.Substring(11));
                    if (c != null && !string.IsNullOrEmpty(c.displayName)) return Pretty(c.displayName);
                }
            }
            catch { }
            return Pretty(n);
        }

        private static string Pretty(string s)
        {
            switch (s.ToLowerInvariant())
            {
                case "space": return L.T("Leertaste", "Space");
                case "left shift": case "leftshift": case "shift": return L.T("Shift links", "Left Shift");
                case "right shift": case "rightshift": return L.T("Shift rechts", "Right Shift");
                case "left ctrl": case "leftctrl": case "left control": case "ctrl": return L.T("Strg links", "Left Ctrl");
                case "right ctrl": case "rightctrl": case "right control": return L.T("Strg rechts", "Right Ctrl");
                case "left alt": case "leftalt": case "alt": return L.T("Alt links", "Left Alt");
                case "right alt": case "rightalt": case "alt gr": return "AltGr";
                case "enter": return "Enter";
                case "escape": return "Esc";
                case "tab": return "Tab";
                case "backspace": return L.T("Rücktaste", "Backspace");
                case "delete": return L.T("Entf", "Delete");
                case "insert": return L.T("Einfg", "Insert");
            }
            return s.Length <= 1 ? s.ToUpperInvariant() : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        internal static string ShortName(string path)
        {
            if (path == "<Mouse>/leftButton") return "LMB";
            if (path == "<Mouse>/rightButton") return "RMB";
            if (string.IsNullOrEmpty(path)) return "-";
            var n = Display(path).ToUpperInvariant();
            if (L.En)   // 0.77.6: Tastennamen kommen vom Windows-Layout (deutsch); im englischen Modus die üblichen übersetzen
                switch (n)
                {
                    case "LEER": case "LEERTASTE": return "SPACE";
                    case "STRG": case "STRG LINKS": return "CTRL";
                    case "UMSCHALT": case "UMSCHALT LINKS": case "UMSCHALTTASTE": return "SHIFT";
                    case "EINGABE": return "ENTER";
                    case "ENTF": return "DEL";
                    case "EINFG": return "INS";
                    case "POS1": return "HOME";
                    case "ENDE": return "END";
                    case "BILD AUF": return "PAGE UP";
                    case "BILD AB": return "PAGE DOWN";
                    case "MAUS LINKS": return "LMB";
                    case "MAUS RECHTS": return "RMB";
                }
            return n;
        }

        /// <summary>Deutsche Namen und Gruppen für die Spiel-Aktionen. Unbekannte behalten ihren Namen.</summary>
        internal static class Names
        {
            internal const string Move = "Bewegung", Items = "Gegenstände", Talk = "Kommunikation", Act = "Aktionen", Ship = "Schiff & Bauen", Other = "Spiel (sonstige)";

            internal static int Rank(string group)
            {
                int i = Array.IndexOf(new[] { Move, Items, Act, Talk, Ship, Other, GroupFlow }, group);
                return i >= 0 ? i : 100;
            }

            internal static (string group, string ctx) GroupOf(string action)
            {
                switch (action)
                {
                    case "Move": case "Jump": case "Crouch": case "Sprint": return (Move, "Spieler");
                    case "ActivateItem": case "ItemSecondaryUse": case "ItemTertiaryUse": case "QEItemInteract": case "Discard": case "SwitchItem":
                    case "InspectItem": case "UseUtilitySlot": case "ReloadBatteries": return (Items, "Spieler");
                    case "Interact": case "PingScan": case "Emote1": case "Emote2": case "OpenMenu": return (Act, "Spieler");
                    case "VoiceButton": case "EnableChat": return (Talk, "Spieler");
                    case "SubmitChat": return (Talk, "Chat");
                    case "BuildMode": return (Ship, "Spieler");
                    case "ConfirmBuildMode": case "Delete": case "Use": return (Ship, "Bauen");
                }
                return (Other, "Spieler");
            }

            internal static string Label(string action, string part)
            {
                if (part != null)
                {
                    if (action == "Move")
                        switch (part.ToLowerInvariant()) { case "up": return L.T("Vorwärts", "Forward"); case "down": return L.T("Rückwärts", "Backward"); case "left": return L.T("Links", "Left"); case "right": return L.T("Rechts", "Right"); }
                    switch (part.ToLowerInvariant()) { case "negative": return Label(action, null) + " (−)"; case "positive": return Label(action, null) + " (+)"; }
                    return Label(action, null) + " (" + part + ")";
                }
                switch (action)
                {
                    case "Jump": return L.T("Springen", "Jump");
                    case "Crouch": return L.T("Ducken", "Crouch");
                    case "Sprint": return L.T("Sprinten", "Sprint");
                    case "Interact": return L.T("Benutzen / Aufheben", "Use / pick up");
                    case "ActivateItem": return L.T("Gegenstand benutzen", "Use item");
                    case "ItemSecondaryUse": return L.T("Gegenstand: Zweitfunktion", "Item: secondary use");
                    case "ItemTertiaryUse": return L.T("Gegenstand: Drittfunktion", "Item: tertiary use");
                    case "QEItemInteract": return L.T("Gegenstand: Q/E", "Item: Q/E");
                    case "Discard": return L.T("Ablegen", "Drop");
                    case "SwitchItem": return L.T("Gegenstand wechseln", "Switch item");
                    case "InspectItem": return L.T("Gegenstand ansehen", "Inspect item");
                    case "UseUtilitySlot": return L.T("Tab-Platz", "Utility slot");
                    case "ReloadBatteries": return L.T("Akkus laden", "Charge batteries");
                    case "PingScan": return L.T("Scannen", "Scan");
                    case "Emote1": return L.T("Emote 1 (Tanzen)", "Emote 1 (dance)");
                    case "Emote2": return L.T("Emote 2 (Zeigen)", "Emote 2 (point)");
                    case "OpenMenu": return L.T("Pausenmenü", "Pause menu");
                    case "VoiceButton": return L.T("Sprechen (Push-to-Talk)", "Talk (push-to-talk)");
                    case "EnableChat": return L.T("Chat öffnen", "Open chat");
                    case "SubmitChat": return L.T("Chat senden", "Send chat");
                    case "BuildMode": return L.T("Baumodus", "Build mode");
                    case "ConfirmBuildMode": return L.T("Möbel platzieren", "Place furniture");
                    case "Delete": return L.T("Möbel einlagern", "Store furniture");
                }
                return action;
            }
        }

        /// <summary>Zählt zwei Belegungen als Konflikt? Gleicher Zusammenhang, oder Spieler gegen „Gegenstand in der Hand“.</summary>
        internal static bool Clash(string a, string b)
        {
            if (a == b) return true;
            bool itemA = a == "Sprühdose" || a == "Gewehr", itemB = b == "Sprühdose" || b == "Gewehr";
            return (a == "Spieler" && itemB) || (b == "Spieler" && itemA);
        }
    }
}

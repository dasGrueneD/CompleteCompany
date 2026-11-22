// 0.69.13/14: Haken "Skill-Tree" im Host-Fenster vor Spielstart, auf der anderen Seite von MoreCompanys "Crew Size".
// Gesetzt = mit Skill-Tree spielen (Fähigkeiten freischalten). Leer = Klassik: alles schon frei außer "Der Zurückgelassene" (NEU-9).
// Schaltet die Host-Einstellung Skills.CfgOn (wird per HostSync an alle verteilt).
// 0.73.3: nur bei einem NEUEN Spielstand änderbar; bestehende Spielstände zeigen ihren festen Wert ausgegraut.
// Darunter steht eine kurze Beschreibung.

using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Skills
{
    internal static class SkillToggle
    {
        private const string Name = "LF_SkillTreeToggle";
        private static TextMeshProUGUI mark, label, desc;
        private static Image boxImg;
        private static float descW = 300f;
        private static Color col;

        internal static void Install()
        {
            var m = new HarmonyMethod(typeof(SkillToggle), nameof(Host)) { priority = Priority.Last - 1, after = new[] { "me.swipez.melonloader.morecompany" } };
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(MenuManager), "ClickHostButton"), postfix: m);
            // 0.73.3: anderer Spielstand gewählt → Haken frei oder fest
            var slot = AccessTools.Method(typeof(SaveFileUISlot), "SetFileToThis");
            if (slot != null) LethalFlowPlugin.H.Patch(slot, postfix: new HarmonyMethod(typeof(SkillToggle), nameof(SlotChanged)));
        }

        public static void SlotChanged()
        {
            try { Refresh(); } catch { }
        }

        public static void Host(MenuManager __instance)
        {
            try { Build(__instance); }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Skill-Tree Haken: " + e.Message); }
        }

        private static void Build(MenuManager mm)
        {
            var opts = mm.HostSettingsScreen != null ? mm.HostSettingsScreen.transform.Find("HostSettingsContainer/LobbyHostOptions") : null;
            if (opts == null) return;
            var parent = opts.Find(mm.HostSettingsOptionsLAN != null && mm.HostSettingsOptionsLAN.activeSelf ? "LANOptions" : "OptionsNormal");
            if (parent == null) return;
            var old = parent.Find(Name);
            if (old != null)
            {
                mark = old.Find("Box/Mark")?.GetComponent<TextMeshProUGUI>(); label = old.Find("Label")?.GetComponent<TextMeshProUGUI>();
                desc = old.Find("Desc")?.GetComponent<TextMeshProUGUI>(); boxImg = old.Find("Box")?.GetComponent<Image>();
                Refresh(); return;
            }

            // Vorbild: MoreCompanys Crew-Feld (Schrift, Farbe, Höhe); ohne MoreCompany Vanilla-Werte
            var crew = parent.Find("MC_CrewCount") as RectTransform;
            // 0.69.14: Farbe/Schrift von der Beschriftung "Crew Size:" (nicht vom Eingabefeld, das ist dunkelrot)
            TextMeshProUGUI refText = null;
            if (crew != null)
                foreach (var t in crew.GetComponentsInChildren<TextMeshProUGUI>(true))
                    if (t.text != null && t.text.ToLowerInvariant().Contains("crew")) { refText = t; break; }
            if (refText == null) refText = crew != null ? crew.GetComponentInChildren<TextMeshProUGUI>(true) : null;
            col = refText != null && refText.text.ToLowerInvariant().Contains("crew") ? refText.color : new Color(1f, 0.33f, 0.05f);
            col.a = 1f;
            float size = refText != null ? Mathf.Clamp(refText.fontSize, 12f, 14f) : 13f;

            var root = new GameObject(Name, typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(150f, 24f);
            root.transform.SetAsLastSibling();
            rt.pivot = new Vector2(0f, 0.5f);
            // 0.69.14: innen links unten im Host-Fenster, auf Höhe des Crew-Feldes (Test 06913: Spiegeln an x=0 lag außerhalb)
            var frame = mm.HostSettingsScreen.transform.Find("HostSettingsContainer") as RectTransform;
            Vector3 world;
            if (frame != null)
            {
                var c = new Vector3[4]; frame.GetWorldCorners(c);   // 0 = unten links
                // 0.73.3 (Gerätetest: im LAN-Fenster lag der Haken auf „[ Back ]“, Beschreibung ragte raus): jetzt UNTER dem
                // Host-Fenster, links bündig – dort ist in beiden Fenstern (Online/LAN) Platz.
                world = new Vector3(c[0].x + 4f * parent.lossyScale.x, c[0].y - 22f * parent.lossyScale.y, c[0].z);
                descW = Mathf.Max(300f, (c[3].x - c[0].x) / Mathf.Max(1e-4f, parent.lossyScale.x) - 8f);
            }
            else world = crew != null ? crew.position : parent.position;
            rt.position = world;
            if (crew != null) { rt.localRotation = crew.localRotation; rt.localScale = crew.localScale; }
            if (frame != null) rt.rotation = frame.rotation;

            // Kästchen
            var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
            var brt = (RectTransform)box.transform; brt.SetParent(rt, false);
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 0.5f); brt.pivot = new Vector2(0f, 0.5f);
            brt.sizeDelta = new Vector2(18f, 18f); brt.anchoredPosition = Vector2.zero;
            var img = box.GetComponent<Image>(); img.color = col; boxImg = img;
            var inner = new GameObject("Inner", typeof(RectTransform), typeof(Image));
            var irt = (RectTransform)inner.transform; irt.SetParent(brt, false);
            irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one; irt.offsetMin = new Vector2(2f, 2f); irt.offsetMax = new Vector2(-2f, -2f);
            inner.GetComponent<Image>().color = new Color(0.12f, 0.02f, 0f, 1f);
            mark = MakeText(brt, "Mark", "X", refText, col, size, TextAlignmentOptions.Center);
            var mrt = mark.rectTransform; mrt.anchorMin = Vector2.zero; mrt.anchorMax = Vector2.one; mrt.offsetMin = mrt.offsetMax = Vector2.zero;

            // Beschriftung
            label = MakeText(rt, "Label", "Skill-Tree", refText, col, size, TextAlignmentOptions.Left);
            var lrt = label.rectTransform; lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 1f);
            lrt.offsetMin = new Vector2(24f, 0f); lrt.offsetMax = Vector2.zero;

            var btn = box.AddComponent<Button>(); btn.targetGraphic = img;
            btn.onClick.AddListener(Click);
            var lbtn = label.gameObject.AddComponent<Button>(); lbtn.transition = Selectable.Transition.None;
            lbtn.onClick.AddListener(Click);
            label.raycastTarget = true;

            // 0.73.3: kurze Beschreibung unter dem Haken
            desc = MakeText(rt, "Desc", "", refText, col, Mathf.Max(9f, size - 3f), TextAlignmentOptions.TopLeft);
            desc.enableWordWrapping = true;
            var drt = desc.rectTransform; drt.anchorMin = drt.anchorMax = new Vector2(0f, 0f); drt.pivot = new Vector2(0f, 1f);
            drt.anchoredPosition = new Vector2(0f, -3f); drt.sizeDelta = new Vector2(descW, 18f);
            desc.enableWordWrapping = false; desc.overflowMode = TextOverflowModes.Ellipsis;
            Refresh();
            LethalFlowPlugin.Log.LogInfo($"Skill-Tree Haken: bei {rt.localPosition} (Crew-Feld {(crew != null ? crew.localPosition.ToString() : "fehlt")}).");
        }

        private static TextMeshProUGUI MakeText(Transform parent, string name, string text, TextMeshProUGUI like, Color col, float size, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (like != null) { t.font = like.font; t.fontSharedMaterial = like.fontSharedMaterial; }
            t.text = text; t.color = col; t.fontSize = size; t.alignment = align;
            t.enableWordWrapping = false; t.raycastTarget = false;
            return t;
        }

        private static bool? Fixed => Skills.SavedMode(GameNetworkManager.Instance != null ? GameNetworkManager.Instance.currentSaveFileName : null);

        private static void Click()
        {
            if (Skills.CfgOn == null || Fixed.HasValue) return;   // 0.73.3: bestehender Spielstand – fest
            Skills.CfgOn.Value = !Skills.CfgOn.Value;
            try { LethalFlowPlugin.Cfg.Save(); } catch { }
            Refresh();
        }

        private static void Refresh()
        {
            if (Skills.CfgOn == null) return;
            var fx = Fixed;
            bool on = fx ?? Skills.CfgOn.Value;
            var c = fx.HasValue ? new Color(col.r, col.g, col.b, 0.45f) : col;
            if (mark != null) { mark.text = on ? "X" : ""; mark.color = c; }
            if (label != null) { label.text = fx.HasValue ? L.T("Skill-Tree (fest)", "Skill tree (fixed)") : L.T("Skill-Tree", "Skill tree"); label.color = c; }
            if (boxImg != null) boxImg.color = c;
            if (desc != null)
            {
                desc.color = c;
                // 0.73.6b: eine Zeile (Online-Fenster: zweite Zeile lag auf dem Vanilla-Hinweis „PRIVATE means …“)
                desc.text = (on ? L.T("An: Skills freischalten.", "On: unlock skills.") : L.T("Aus: alles frei.", "Off: all unlocked."))
                          + (fx.HasValue ? L.T(" Fest für diesen Spielstand.", " Fixed for this save.") : L.T(" Nur jetzt wählbar.", " Only selectable now."));
            }
        }
    }
}

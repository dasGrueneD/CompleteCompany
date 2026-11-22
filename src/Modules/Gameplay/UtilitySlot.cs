// Gameplay-Modul: Tab-Platz sichtbar (0.26.0)
// Seit v80 hat das Spiel einen Werkzeug-/Gürtelplatz (Slot 50, Taste TAB, nur Einhand-Werkzeug, kein Scrap).
// Vanilla zeigt ihn kaum erkennbar an. Dieses Modul setzt den Vanilla-Rahmen (HUDManager.itemOnlySlotIconFrame)
// samt Icon und Tasten-Text direkt rechts neben die blauen Inventar-Plätze:
//  - sieht aus wie die anderen Plätze (gleiches Bild, gleiche Farbe, gleicher Auswahl-Animator),
//  - ist "Breite" (Standard 80 %) so breit, gleicher Abstand wie zwischen den anderen Plätzen,
//  - Item-Icon ist "Item-Größe" (Standard 80 %) so groß wie in den anderen Plätzen,
//  - darunter steht die Taste ([TAB] bzw. eure Belegung, Text pflegt das Spiel selbst: SetUtilitySlotKeyText),
//  - leer = halb durchsichtig ("Leer-Deckkraft").
// Rein lokal (nur Anzeige), keine Netzwerk-Daten. Vanilla-Logik (Icon an/aus, Sprite, Auswahl) bleibt unangetastet,
// weil wir dieselben Objekte nur umhängen.

using System;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LethalFlow.Modules.Gameplay
{
    internal static class UtilitySlot
    {
        internal static ConfigEntry<float> width, itemSize, emptyAlpha, keyTextSize;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            width = c.Bind("Tab-Platz", "Breite", 0.8f, new ConfigDescription("Größe (Kantenlänge, quadratisch) des Tab-Platzes im Verhältnis zu den anderen Plätzen.", new AcceptableValueRange<float>(0.5f, 1f)));
            itemSize = c.Bind("Tab-Platz", "Item-Größe", 0.8f, new ConfigDescription("Größe des Items im Tab-Platz im Verhältnis zu den anderen Plätzen.", new AcceptableValueRange<float>(0.5f, 1f)));
            emptyAlpha = c.Bind("Tab-Platz", "Leer-Deckkraft", 0.45f, new ConfigDescription("Deckkraft des Tab-Platzes, wenn nichts darin ist (1 = voll sichtbar).", new AcceptableValueRange<float>(0.1f, 1f)));
            keyTextSize = c.Bind("Tab-Platz", "Tasten-Schrift", 0.28f, new ConfigDescription("Schriftgröße der Taste unter dem Platz im Verhältnis zur Platz-Höhe.", new AcceptableValueRange<float>(0.1f, 0.6f)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Start"), postfix: new HarmonyMethod(typeof(UtilitySlot), nameof(HudStart)));
            // 0.77.8: Aufnehmen ins Tab-Feld zeigt dieselbe "Rahmen wird größer und verblasst"-Animation wie die anderen Plätze
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(GameNetcodeStuff.PlayerControllerB), "SwitchToItemSlot"), postfix: new HarmonyMethod(typeof(UtilitySlot), nameof(AfterSwitch)));
            // 0.44: Änderungen im Menü wirken sofort (Platz wird im nächsten Frame neu aufgebaut)
            Menu.Live.On("Tab-Platz", () => View.Dirty = true);
            LethalFlowPlugin.Log.LogInfo("Tab-Platz: aktiv.");
        }

        public static void AfterSwitch(GameNetcodeStuff.PlayerControllerB __instance, int slot, GrabbableObject fillSlotWithItem)
        {
            if (slot == 50 && fillSlotWithItem != null && __instance != null && __instance.IsOwner) View.PulseAt = Time.unscaledTime;
        }

        public static void HudStart(HUDManager __instance)
        {
            try { if (__instance.GetComponent<View>() == null) __instance.gameObject.AddComponent<View>(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Tab-Platz: " + e); }
        }

        internal class View : MonoBehaviour
        {
            internal static bool Dirty;
            internal static float PulseAt = -10f;
            private const float PulseTime = 0.45f;
            private RectTransform ghost; private Image ghostImg;
            private static readonly Color Yellow = new Color(1f, 0.82f, 0.1f);
            private Image frameImg;
            private CanvasGroup group;
            private RectTransform frame;
            private RectTransform lastSlot;
            private Vector3 lastSlotPos;
            private Vector3 wantPos; private Vector2 wantSize, baseSize;
            private RectTransform tabIcon, refIcon;
            private bool built, failed, diag;
            private int tries;
            private float builtAt;

            private void LateUpdate()
            {
                if (failed) return;
                if (!built)
                {
                    // ein paar Frames warten, bis HUD (auch das LethalFlow-HUD) fertig aufgebaut ist
                    if (++tries < 5) return;
                    try { built = Build(); if (!built) failed = true; else builtAt = Time.realtimeSinceStartup; }
                    catch (Exception e) { failed = true; LethalFlowPlugin.Log.LogError("Tab-Platz: Aufbau fehlgeschlagen, Vanilla-Anzeige bleibt: " + e); }
                    return;
                }
                if (frame == null) { failed = true; return; }
                if (Dirty)
                {
                    Dirty = false;
                    try { Build(); }
                    catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Tab-Platz: Neuaufbau: " + e.Message); }
                }
                // 0.26.2: Ein Screenshot zeigte den Platz tiefer/weiter rechts als berechnet -> irgendwer (Animator?) verschiebt ihn.
                // Einmal nach 3 s protokollieren, danach Position/Größe jeden Frame festhalten (nach den Animatoren).
                if (!diag && Time.realtimeSinceStartup - builtAt > 3f)
                {
                    diag = true;
                    var a = new Vector3[4]; var b = new Vector3[4];
                    frame.GetWorldCorners(a); if (lastSlot != null) lastSlot.GetWorldCorners(b);
                    LethalFlowPlugin.Log.LogInfo($"Tab-Platz DUMP 3s: pos={frame.anchoredPosition3D} (soll {wantPos}) size={frame.sizeDelta} (soll {wantSize}) scale={frame.localScale} rot={frame.localEulerAngles} " +
                        $"welt tab={a[0]}..{a[2]} letzter={b[0]}..{b[2]} animator={(frame.GetComponent<Animator>()?.runtimeAnimatorController?.name ?? "-")}");
                }
                // 0.31: Inventar-Plus kann die Zahl der Plätze ändern und zentriert sie neu -> Tab-Platz wieder rechts daneben setzen
                var hudNow = HUDManager.Instance;
                if (hudNow != null && hudNow.itemSlotIconFrames != null && hudNow.itemSlotIconFrames.Length >= 2)
                {
                    var l = hudNow.itemSlotIconFrames[LastShown(hudNow.itemSlotIconFrames)];
                    if (l != null && (l.rectTransform != lastSlot || l.rectTransform.anchoredPosition3D != lastSlotPos))
                        Place(hudNow.itemSlotIconFrames);
                }
                if (frame.anchoredPosition3D != wantPos) frame.anchoredPosition3D = wantPos;
                if (frame.sizeDelta != wantSize) frame.sizeDelta = wantSize;
                // 0.77.21: Gegenstand lag kopfüber -> Icon in der Welt genauso drehen wie im letzten Platz
                if (tabIcon != null && refIcon != null && tabIcon.rotation != refIcon.rotation) tabIcon.rotation = refIcon.rotation;
                Pulse();
                // 0.77.4: Rahmen gelb statt blau. Nach dem Animator jeden Frame umfärben, Helligkeit/Deckkraft bleiben
                // (so wirkt die Auswahl-Animation weiter). Gelb hat max. Kanal 1 -> wiederholtes Färben ändert nichts.
                if (frameImg != null)
                {
                    var c = frameImg.color;
                    float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    var want = new Color(Yellow.r * v, Yellow.g * v, Yellow.b * v, c.a);
                    if (c != want) frameImg.color = want;
                }
                var p = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                bool used = p != null && p.ItemOnlySlot != null;
                float target = used ? 1f : emptyAlpha.Value;
                // 0.71 Skill "Gürtel" (AUS-0, 1 Punkt): ohne Skill ist der Tab-Platz unsichtbar (die Taste TAB geht weiter wie in Vanilla)
                if (Skills.Skills.Active && !Skills.Skills.Has("AUS-0")) { if (group != null) group.alpha = 0f; return; }
                if (group != null && !Mathf.Approximately(group.alpha, target))
                    group.alpha = Mathf.MoveTowards(group.alpha, target, Time.deltaTime * 4f);
            }

            /// <summary>Kopie des Rahmens, die kurz wächst und dabei verblasst (der Rahmen selbst bleibt fest, weil wir Größe/Lage halten).</summary>
            private void Pulse()
            {
                float t = (Time.unscaledTime - PulseAt) / PulseTime;
                bool on = t >= 0f && t < 1f && frameImg != null && (group == null || group.alpha > 0.01f);
                if (!on) { if (ghost != null && ghost.gameObject.activeSelf) ghost.gameObject.SetActive(false); return; }
                if (ghost == null)
                {
                    ghost = new GameObject("LF Tab-Puls", typeof(RectTransform)).GetComponent<RectTransform>();
                    ghostImg = ghost.gameObject.AddComponent<Image>(); ghostImg.raycastTarget = false;
                }
                if (ghost.parent != frame.parent) ghost.SetParent(frame.parent, false);
                ghost.SetSiblingIndex(frame.GetSiblingIndex());
                ghost.anchorMin = frame.anchorMin; ghost.anchorMax = frame.anchorMax; ghost.pivot = frame.pivot;
                ghost.localRotation = frame.localRotation; ghost.localScale = frame.localScale;
                ghost.anchoredPosition3D = frame.anchoredPosition3D;
                float e = 1f - (1f - t) * (1f - t);   // schnell raus, langsam aus
                ghost.sizeDelta = frame.sizeDelta * (1f + 0.35f * e);
                ghostImg.sprite = frameImg.sprite; ghostImg.type = frameImg.type; ghostImg.pixelsPerUnitMultiplier = frameImg.pixelsPerUnitMultiplier;
                ghostImg.color = new Color(Yellow.r, Yellow.g, Yellow.b, 0.9f * (1f - t));
                if (!ghost.gameObject.activeSelf) ghost.gameObject.SetActive(true);
            }

            private static string PathOf(Transform t)
            {
                var sb = new StringBuilder(t.name);
                for (var p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
                return sb.ToString();
            }

            private static string Describe(RectTransform r) => r == null ? "null" :
                $"{PathOf(r)} pos={r.anchoredPosition} size={r.sizeDelta} rect={r.rect.size} amin={r.anchorMin} amax={r.anchorMax} pivot={r.pivot} rot={r.localEulerAngles} scale={r.localScale}";

            private bool Build()
            {
                var hud = HUDManager.Instance;
                if (hud == null || hud.itemSlotIconFrames == null || hud.itemSlotIconFrames.Length < 2 || hud.itemOnlySlotIconFrame == null)
                { LethalFlowPlugin.Log.LogWarning("Tab-Platz: HUD-Teile fehlen, Modul aus."); return false; }

                var frames = hud.itemSlotIconFrames;
                int li = LastShown(frames);
                var last = frames[li].rectTransform;
                var prev = frames[li - 1].rectTransform;
                var lastIcon = hud.itemSlotIcons[li].rectTransform;
                frame = hud.itemOnlySlotIconFrame.rectTransform;
                var icon = hud.itemOnlySlotIcon != null ? hud.itemOnlySlotIcon.rectTransform : null;
                var key = hud.utilitySlotKeyText != null ? hud.utilitySlotKeyText.rectTransform : null;

                // Einmalige Diagnose ins Log (für spätere Feinarbeit / AutoTest)
                LethalFlowPlugin.Log.LogInfo("Tab-Platz DUMP vorher:\n  letzter=" + Describe(last) + "\n  vorletzter=" + Describe(prev) +
                    "\n  icon=" + Describe(lastIcon) + "\n  tabRahmen=" + Describe(frame) + " z=" + frame.anchoredPosition3D.z + " (letzter z=" + last.anchoredPosition3D.z + ")\n  tabIcon=" + Describe(icon) + "\n  tabTaste=" + Describe(key) +
                    "\n  tabRahmen-Kinder=" + frame.childCount + (frame.parent != null ? " alteEltern=" + PathOf(frame.parent) + " (" + frame.parent.childCount + " Kinder)" : ""));

                var oldParent = frame.parent;
                var parent = last.parent;

                // 1) Rahmen neben den letzten Platz hängen, gleiche Anker/Drehung wie der letzte Platz
                frame.SetParent(parent, false);
                frame.SetSiblingIndex(last.GetSiblingIndex() + 1);
                frame.anchorMin = last.anchorMin;
                frame.anchorMax = last.anchorMax;
                frame.pivot = last.pivot;
                frame.localRotation = Upright;   // 0.69.4: fest z=90, die Plätze haben je nach Herkunft 90 oder 270
                frame.localScale = last.localScale;
                var lg = parent.GetComponent<LayoutGroup>();
                if (lg != null) { var le = frame.GetComponent<LayoutElement>() ?? frame.gameObject.AddComponent<LayoutElement>(); le.ignoreLayout = true; }

                float w = last.rect.width, h = last.rect.height;
                float sx = Mathf.Abs(last.localScale.x) < 0.0001f ? 1f : last.localScale.x;   // Positionen sind in Eltern-Einheiten
                // 0.26.1: Die Inventar-Plätze sind um 90° gedreht (Dump: rot z=90) -> lokale Höhe = sichtbare Breite.
                bool turned = Mathf.Abs(Mathf.Sin(last.localEulerAngles.z * Mathf.Deg2Rad)) > 0.7f;
                float visW = (turned ? h : w) * sx;                                    // sichtbare Breite eines Platzes
                float nw = visW * width.Value;                                         // sichtbare Breite Tab-Platz
                float step = last.anchoredPosition.x - prev.anchoredPosition.x;      // Mitte zu Mitte
                float gap = Mathf.Abs(step) - visW;                                    // Abstand Kante zu Kante
                float dir = step >= 0 ? 1f : -1f;
                float x = last.anchoredPosition.x + dir * (visW * 0.5f + gap + nw * 0.5f);   // Pivot ist die Mitte (Dump)
                frame.pivot = new Vector2(0.5f, 0.5f);
                // 0.26.3: Quadrat, Kantenlänge "Breite" (80 %) in BEIDE Richtungen, mittig auf Höhe der anderen Plätze
                frame.sizeDelta = last.sizeDelta * width.Value;
                baseSize = frame.sizeDelta;   // 0.77.21: fest merken (der Animator der Plätze lässt deren Größe pulsieren)
                // 0.26.2: auch die Tiefe (z) vom letzten Platz übernehmen. Der alte Rahmen hatte ein anderes z; die HUD-Kamera
                // ist perspektivisch, dadurch wirkte der Platz größer und nach rechts unten verschoben (Screenshot).
                frame.anchoredPosition3D = new Vector3(x, last.anchoredPosition.y, last.anchoredPosition3D.z);
                lastSlot = last; lastSlotPos = last.anchoredPosition3D; wantPos = frame.anchoredPosition3D; wantSize = frame.sizeDelta;

                // 2) Aussehen wie die anderen Plätze
                var src = frames[frames.Length - 1];
                var dst = hud.itemOnlySlotIconFrame;
                frameImg = dst;
                dst.sprite = src.sprite; dst.type = src.type; dst.color = src.color; dst.material = src.material;
                dst.pixelsPerUnitMultiplier = src.pixelsPerUnitMultiplier; dst.preserveAspect = src.preserveAspect;
                var srcAnim = src.GetComponent<Animator>();
                var dstAnim = dst.GetComponent<Animator>();
                if (srcAnim != null && dstAnim != null && srcAnim.runtimeAnimatorController != null)
                {
                    bool sel = dstAnim.isActiveAndEnabled && HasBool(dstAnim, "selectedSlot") && dstAnim.GetBool("selectedSlot");
                    dstAnim.runtimeAnimatorController = srcAnim.runtimeAnimatorController;
                    if (dstAnim.isActiveAndEnabled) dstAnim.SetBool("selectedSlot", sel);
                }
                // weitere Bilder im alten Rahmen (z. B. Gürtel-Grafik) ausblenden, außer Icon und Tasten-Text
                foreach (var img in frame.GetComponentsInChildren<Image>(true))
                    if (img != dst && img != hud.itemOnlySlotIcon) img.enabled = false;

                // 3) Icon: wie im letzten Platz, aber kleiner
                if (icon != null)
                {
                    icon.SetParent(frame, false);
                    bool iconIsChild = lastIcon.parent == last;
                    icon.anchorMin = iconIsChild ? lastIcon.anchorMin : new Vector2(0.5f, 0.5f);
                    icon.anchorMax = iconIsChild ? lastIcon.anchorMax : new Vector2(0.5f, 0.5f);
                    icon.pivot = lastIcon.pivot;
                    icon.localRotation = iconIsChild ? lastIcon.localRotation : Quaternion.identity;
                    icon.localScale = lastIcon.localScale;
                    var isz = lastIcon.rect.size * itemSize.Value;
                    icon.sizeDelta = iconIsChild && lastIcon.anchorMin != lastIcon.anchorMax ? lastIcon.sizeDelta * itemSize.Value : isz;
                    icon.anchoredPosition = iconIsChild ? lastIcon.anchoredPosition * width.Value : Vector2.zero;
                    icon.anchoredPosition3D = new Vector3(icon.anchoredPosition.x, icon.anchoredPosition.y, iconIsChild ? lastIcon.anchoredPosition3D.z : 0f);
                    icon.SetAsLastSibling();
                    tabIcon = icon; refIcon = lastIcon;
                }

                // 4) Taste darunter (Text setzt das Spiel selbst: "[TAB]" bzw. eigene Belegung)
                if (key != null)
                {
                    key.SetParent(frame, false);
                    // 0.26.2: Taste wieder quer rechts neben dem Feld, wie in 0.26.0.
                    // Der Rahmen ist um 90° gedreht, darum liegt seine lokale Unterkante sichtbar rechts.
                    float visH = (turned ? w : h) * sx;
                    key.anchorMin = new Vector2(0.5f, 0f);
                    key.anchorMax = new Vector2(0.5f, 0f);
                    key.pivot = new Vector2(0.5f, 1f);
                    key.localRotation = Quaternion.identity;
                    key.localScale = Vector3.one;
                    key.sizeDelta = new Vector2(visH * 1.6f, visH * 0.45f);
                    key.anchoredPosition3D = new Vector3(0f, -visH * 0.06f, 0f);
                    var t = hud.utilitySlotKeyText;
                    t.enableAutoSizing = false;
                    t.fontSize = Mathf.Max(6f, visH * keyTextSize.Value);
                    t.alignment = TextAlignmentOptions.Top;
                    t.enableWordWrapping = false;
                    t.overflowMode = TextOverflowModes.Overflow;
                    t.gameObject.SetActive(true);
                    t.enabled = true;
                    try { hud.SetUtilitySlotKeyText(); } catch { }
                }

                // 5) Durchsichtig, wenn leer
                group = frame.GetComponent<CanvasGroup>() ?? frame.gameObject.AddComponent<CanvasGroup>();
                group.ignoreParentGroups = false;
                group.alpha = emptyAlpha.Value;
                frame.gameObject.SetActive(true);
                dst.enabled = true;

                // alter Behälter leer? dann ausblenden (z. B. eigene Gürtel-Gruppe von Vanilla)
                if (oldParent != null && oldParent != parent && oldParent.childCount == 0 && oldParent != hud.transform)
                    oldParent.gameObject.SetActive(false);

                LethalFlowPlugin.Log.LogInfo("Tab-Platz DUMP nachher:\n  tabRahmen=" + Describe(frame) + "\n  tabIcon=" + Describe(icon) + "\n  tabTaste=" + Describe(key) +
                    $"\n  Abstand={gap:0.0} Breite={nw:0.0}/{w:0.0}");
                return true;
            }

            /// <summary>0.69: letzter SICHTBARER Platz (Skill-Tree blendet nicht erlaubte Plätze aus), mindestens 1.</summary>
            private static readonly Quaternion Upright = Quaternion.Euler(0f, 0f, 90f);

            private static int LastShown(Image[] frames)
            {
                for (int i = frames.Length - 1; i >= 1; i--) if (frames[i] != null && frames[i].gameObject.activeSelf) return i;
                return 1;
            }

            // 0.31: nur die Position neu berechnen (gleiche Rechnung wie in Build)
            private void Place(Image[] frames)
            {
                int li = LastShown(frames);
                var last = frames[li].rectTransform;
                var prev = frames[li - 1].rectTransform;
                if (last.parent != frame.parent) { frame.SetParent(last.parent, false); }
                frame.SetSiblingIndex(last.GetSiblingIndex() + 1);
                frame.localRotation = Upright; frame.localScale = last.localScale;   // 0.69.4: fest z=90 (so stand der Platz bis 0.68, TAB rechts)
                float w = last.rect.width, h = last.rect.height;
                float sx = Mathf.Abs(last.localScale.x) < 0.0001f ? 1f : last.localScale.x;
                bool turned = Mathf.Abs(Mathf.Sin(last.localEulerAngles.z * Mathf.Deg2Rad)) > 0.7f;
                float visW = (turned ? h : w) * sx;
                float nw = visW * width.Value;
                float step = last.anchoredPosition.x - prev.anchoredPosition.x;
                float gap = Mathf.Abs(step) - visW;
                float dir = step >= 0 ? 1f : -1f;
                float x = last.anchoredPosition.x + dir * (visW * 0.5f + gap + nw * 0.5f);
                frame.sizeDelta = baseSize;
                refIcon = HUDManager.Instance.itemSlotIcons[li].rectTransform;
                frame.anchoredPosition3D = new Vector3(x, last.anchoredPosition.y, last.anchoredPosition3D.z);
                lastSlot = last; lastSlotPos = last.anchoredPosition3D; wantPos = frame.anchoredPosition3D; wantSize = frame.sizeDelta;
                LethalFlowPlugin.Log.LogInfo($"Tab-Platz: neu gesetzt neben Platz {li + 1} (x={x:0.0}, rot={frame.localEulerAngles.z:0}).");
            }

            private static bool HasBool(Animator a, string name)
            {
                foreach (var p in a.parameters) if (p.type == AnimatorControllerParameterType.Bool && p.name == name) return true;
                return false;
            }
        }
    }
}

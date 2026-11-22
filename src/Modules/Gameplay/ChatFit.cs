// Gameplay-Modul: Chat bleibt im Rahmen (eigener Code, 0.24.1).
// Das Spiel zeigt die letzten 4 Chat-Zeilen. Lange Zeilen brechen um und wachsen dann oben aus dem Rahmen.
// Nach jeder neuen Zeile werden die ältesten entfernt, bis der Text in den Rahmen passt.
// 0.24.2: LethalFlow merkt sich die letzten 60 Nachrichten. Bei offenem Chat blättern Pfeil hoch/runter durch ältere.

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LethalFlow.Modules.Gameplay
{
    internal static class ChatFit
    {
        private const int Keep = 60;
        private static bool logged;
        private static readonly List<string> all = new List<string>();
        private static string lastAdded;
        private static int offset;           // 0 = neueste unten, >0 = so viele Nachrichten zurückgeblättert
        private static bool wasTyping;

        internal static void Install()
        {
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "AddChatMessage"),
                postfix: new HarmonyMethod(typeof(ChatFit), nameof(After)));
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Update"),
                postfix: new HarmonyMethod(typeof(ChatFit), nameof(Tick)));
            Net.Messages.OnReset += () => { all.Clear(); lastAdded = null; offset = 0; };
            // 0.64: Chat ist nach jedem Start leer (neues HUD = neue Lobby/Runde)
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(HUDManager), "Start"),
                postfix: new HarmonyMethod(typeof(ChatFit), nameof(Clear)));
        }

        public static void Clear(HUDManager __instance)
        {
            try
            {
                all.Clear(); lastAdded = null; offset = 0;
                if (__instance == null) return;
                __instance.ChatMessageHistory?.Clear();
                __instance.lastChatMessage = "";
                if (__instance.chatText != null) __instance.chatText.text = "";
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Chat] Leeren: " + e.Message); }
        }

        /// <summary>Sichtbare Höhe = Höhe des Textfelds (0.25: die Jarvis-Anzeige legt das Feld genau in ihren Chat-Kasten).</summary>
        private static float Room(TMP_Text t)
        {
            float room = t.rectTransform.rect.height;
            if (!logged)
            {
                logged = true;
                LethalFlowPlugin.Log.LogInfo($"[Chat] Textfeld {t.name} {t.rectTransform.rect.size}, Ausrichtung {t.alignment}");
            }
            return room;
        }

        private static void After(HUDManager __instance)
        {
            try
            {
                var hist = __instance.ChatMessageHistory;
                if (__instance.chatText == null || hist == null || hist.Count == 0) return;
                var last = hist[hist.Count - 1];
                if (!ReferenceEquals(last, lastAdded)) // wirklich neu (das Spiel lässt Wiederholungen manchmal weg)
                {
                    lastAdded = last;
                    all.Add(last);
                    if (all.Count > Keep) all.RemoveAt(0);
                }
                offset = 0;
                Render(__instance, true);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Chat] " + e.Message); }
        }

        /// <summary>Zeigt so viele Nachrichten, wie in den Rahmen passen, endend bei (neueste − offset).</summary>
        private static void Render(HUDManager hud, bool trimGameHistory)
        {
            var t = hud.chatText;
            float room = Room(t), width = t.rectTransform.rect.width;
            if (room < 10f || width < 10f || all.Count == 0) return;
            int end = all.Count - offset; // exklusiv
            var shown = new List<string>();
            for (int i = end - 1; i >= 0; i--)
            {
                shown.Insert(0, all[i]);
                if (shown.Count > 1 && t.GetPreferredValues(Join(shown, offset > 0), width, 0f).y > room) { shown.RemoveAt(0); break; }
                // 0.26.6: keine Grenze von 4 Nachrichten mehr, es passen so viele rein wie Platz ist
            }
            t.text = Join(shown, offset > 0 && end - shown.Count > 0);
            // Verlauf des Spiels auf das Sichtbare kürzen, damit es beim nächsten Neuaufbau ebenfalls passt
            if (trimGameHistory) { var h = hud.ChatMessageHistory; while (h.Count > shown.Count && h.Count > 1) h.RemoveAt(0); }
            t.ForceMeshUpdate();
        }

        /// <summary>Neu einpassen, wenn sich die Feldhöhe ändert (Jarvis-Kasten: beim Tippen Platz für die Eingabezeile).</summary>
        internal static void Refresh(HUDManager hud)
        {
            try { if (hud != null && hud.chatText != null && all.Count > 0) Render(hud, false); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Chat] " + e.Message); }
        }

        // 0.26.5: ohne führenden Zeilenumbruch, sonst bleibt bei Ausrichtung oben die erste Zeile leer
        private static string Join(List<string> lines, bool more) =>
            ((more ? L.T("\n<color=#888888>[ ältere ]</color>", "\n<color=#888888>[ older ]</color>") : "") + string.Concat(lines.Select(l => "\n" + l))).TrimStart('\n');

        private static void Tick(HUDManager __instance)
        {
            try
            {
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                bool typing = me != null && me.isTypingChat;
                if (!typing)
                {
                    if (wasTyping && offset != 0) { offset = 0; Render(__instance, false); }
                    wasTyping = false;
                    return;
                }
                wasTyping = true;
                var kb = Keyboard.current;
                if (kb == null || all.Count == 0) return;
                int o = offset;
                if (kb.upArrowKey.wasPressedThisFrame) o++;
                if (kb.downArrowKey.wasPressedThisFrame) o--;
                if (kb.pageUpKey.wasPressedThisFrame) o += 4;
                if (kb.pageDownKey.wasPressedThisFrame) o -= 4;
                o = Mathf.Clamp(o, 0, Mathf.Max(0, all.Count - 1));
                if (o == offset) return;
                offset = o;
                Render(__instance, false);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Chat] " + e.Message); }
        }
    }
}

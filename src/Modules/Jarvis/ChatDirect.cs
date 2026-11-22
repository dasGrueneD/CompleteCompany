// Chat-Nachricht an einen Spieler (eigener Code, 0.64). 0.86: "!Befehl" für Jarvis-Befehle, siehe ChatCommands.cs.
// Im Chat:  ![Sam] Komm zum Schiff   oder   !Sam Komm zum Schiff   (auch ![alle] … und ![ich] … als Notiz).
// Läuft über dasselbe System wie "Jarvis, sende eine Nachricht an Sam" (JarvisNet.Send über den Host) und dieselbe
// Walkie-Regel (Link.Has, ShipLog.cs): im Schiff/an Schiff immer, draußen nur mit eingeschaltetem Walkie-Talkie.
// Ohne Verbindung wird die Nachricht gespeichert und geht raus, sobald man Verbindung hat (wie bei Jarvis).

using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace LethalFlow.Modules.Jarvis
{
    internal static class ChatDirect
    {
        private const int Limit = 130;   // "![Name] " + bis zu 120 Zeichen Text
        private static int vanillaLimit = -1;

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(HUDManager), "SubmitChat_performed"), prefix: new HarmonyMethod(typeof(ChatDirect), nameof(BeforeSubmit)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(HUDManager), "Update"), postfix: new HarmonyMethod(typeof(ChatDirect), nameof(AfterUpdate)));
        }

        // Für "!…" mehr Zeichen erlauben (Vanilla-Chat schickt nur unter 50 Zeichen)
        public static void AfterUpdate(HUDManager __instance)
        {
            try
            {
                var f = __instance.chatTextField;
                if (f == null) return;
                if (vanillaLimit < 0) vanillaLimit = f.characterLimit;
                int want = f.text != null && f.text.StartsWith("!") ? Limit : vanillaLimit;
                if (f.characterLimit != want) f.characterLimit = want;
            }
            catch { }
        }

        public static bool BeforeSubmit(HUDManager __instance, InputAction.CallbackContext context)
        {
            try
            {
                if (!context.performed) return true;
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                var field = __instance.chatTextField;
                if (me == null || field == null || !me.isTypingChat || me.isPlayerDead) return true;
                var text = (field.text ?? "").Trim();
                if (!text.StartsWith("!") || text.Length < 2) return true;

                var rest = text.Substring(1).TrimStart();
                // 0.86: "!quote", "!licht aus" usw. = Jarvis-Befehl; Spielername am Anfang = Nachricht
                if (rest.StartsWith("[") || !ChatCommands.Try(rest, FirstIsPlayer(rest, me))) Handle(rest, me);

                // Chat schließen wie Vanilla, ohne die Zeile öffentlich zu senden
                me.isTypingChat = false;
                field.text = "";
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                __instance.PingHUDElement(__instance.Chat);
                if (__instance.typingIndicator != null) __instance.typingIndicator.enabled = false;
                return false;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Chat-Nachricht] " + e.Message); return true; }
        }

        private static void Handle(string rest, PlayerControllerB me)
        {
            string name, msg;
            if (rest.StartsWith("["))
            {
                int e = rest.IndexOf(']');
                if (e < 0) { Chat.Add(L.J("So geht's: ![Name] Nachricht", "How it works: ![Name] message"), "LethalFlow"); return; }
                name = rest.Substring(1, e - 1).Trim();
                msg = rest.Substring(e + 1).Trim();
            }
            else Split(rest, me, out name, out msg);

            if (!Resolve(name, me, out var target, out bool all))
            {
                Chat.Add(L.J($"Spieler \"{name}\" nicht gefunden. So geht's: ![Name] Nachricht", $"Player \"{name}\" not found. How it works: ![Name] message"), "LethalFlow");
                return;
            }
            if (msg.Length == 0) { Chat.Add(L.J("Die Nachricht fehlt. So geht's: ![Name] Nachricht", "The message is missing. How it works: ![Name] message"), "LethalFlow"); return; }
            if (all) target = null;

            LethalFlowPlugin.Log.LogInfo($"[Chat-Nachricht] an {(target == null ? "alle" : target.playerUsername)}: {msg}");
            if (Link.Has(me))
            {
                if (!JarvisNet.Send(target, msg)) Chat.Add(L.J("Warte kurz, die letzte Nachricht ist noch unterwegs.", "Wait a moment, the last message is still on its way."), Jarvis.Name);
                return;
            }
            Link.Queue(() => JarvisNet.Send(target, msg), true);
            Chat.Add(L.J("Keine Verbindung zum Schiff. Nachricht gespeichert, sie geht raus, sobald du am Schiff bist oder dein Walkie an ist.", "No connection to the ship. Message saved, it goes out as soon as you are at the ship or your walkie is on."), Jarvis.Name);
        }

        private static bool FirstIsPlayer(string rest, PlayerControllerB me)
        {
            Split(rest, me, out var name, out _);
            if (string.IsNullOrEmpty(name)) return false;
            if (AllWords.Concat(SelfWords).Any(w => string.Equals(w, name, StringComparison.OrdinalIgnoreCase))) return true;
            return Names.Players().Any(p => NamesOf(p).Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
        }

        private static IEnumerable<string> NamesOf(PlayerControllerB p)
        {
            yield return Mates.Display(p);
            if (!string.IsNullOrEmpty(p.playerUsername)) yield return p.playerUsername;
            if (Names.Nicks.TryGetValue(p.actualClientId, out var n) && !string.IsNullOrWhiteSpace(n)) yield return n;
            var s = Names.SpokenName(p);
            if (!string.IsNullOrWhiteSpace(s)) yield return s;
        }

        private static readonly string[] AllWords = { "alle", "allen", "all", "everyone" };
        private static readonly string[] SelfWords = { "ich", "mich", "mir", "me" };

        // Ohne Klammern: längster Spielername am Anfang, sonst das erste Wort
        private static void Split(string rest, PlayerControllerB me, out string name, out string msg)
        {
            string best = null;
            var cands = Names.Players().SelectMany(NamesOf).Concat(AllWords).Concat(SelfWords);
            foreach (var c in cands)
            {
                if (string.IsNullOrEmpty(c) || c.Length > rest.Length) continue;
                if (!rest.StartsWith(c, StringComparison.OrdinalIgnoreCase)) continue;
                if (rest.Length > c.Length && char.IsLetterOrDigit(rest[c.Length])) continue;
                if (best == null || c.Length > best.Length) best = c;
            }
            if (best == null)
            {
                int sp = rest.IndexOf(' ');
                best = sp < 0 ? rest : rest.Substring(0, sp);
            }
            name = best.Trim();
            msg = rest.Substring(best.Length).TrimStart(' ', ':', ',').Trim();
        }

        private static bool Resolve(string name, PlayerControllerB me, out PlayerControllerB target, out bool all)
        {
            target = null; all = false;
            if (string.IsNullOrEmpty(name)) return false;
            if (AllWords.Any(w => string.Equals(w, name, StringComparison.OrdinalIgnoreCase))) { all = true; return true; }
            if (SelfWords.Any(w => string.Equals(w, name, StringComparison.OrdinalIgnoreCase))) { target = me; return true; }
            var players = Names.Players().ToList();
            target = players.FirstOrDefault(p => NamesOf(p).Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
            if (target != null) return true;
            var starts = players.Where(p => NamesOf(p).Any(n => n.StartsWith(name, StringComparison.OrdinalIgnoreCase))).ToList();
            if (starts.Count == 1) { target = starts[0]; return true; }
            return false;
        }
    }
}

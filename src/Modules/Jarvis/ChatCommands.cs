// 0.86: Die wichtigsten Jarvis-Befehle auch als "!"-Chatbefehl (eigener Code).
// Beispiele: !quote  !wetter  !licht aus  !tür zu  !tele Sam  !abheben  !ja  !hilfe
// Ein Spielername am Anfang hat Vorrang: "!Sam komm her" bleibt eine Nachricht (ChatDirect).
// Der Befehl läuft durch dieselben Jarvis-Befehle mit allen Regeln (Skill-Sperren, Schiffsnähe, Walkie, Rückfragen).
// Die Antwort steht im Chat und Jarvis spricht sie wie sonst auch.

using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;

namespace LethalFlow.Modules.Jarvis
{
    internal static class ChatCommands
    {
        // Erstes Wort -> Befehl in Jarvis-Wörtern. Deutsch und Englisch, unabhängig von der Spracheinstellung.
        private static readonly Dictionary<string, string> First = new Dictionary<string, string>
        {
            { "status", "status" }, { "leben", "leben" }, { "health", "leben" }, { "hp", "leben" },
            { "akku", "akku" }, { "batterie", "akku" }, { "battery", "akku" },
            { "inventar", "inventar" }, { "inventory", "inventar" }, { "gewicht", "gewicht" }, { "weight", "gewicht" },
            { "zeit", "uhrzeit" }, { "uhrzeit", "uhrzeit" }, { "uhr", "uhrzeit" }, { "time", "uhrzeit" },
            { "quote", "quote" }, { "quota", "quote" }, { "geld", "geld" }, { "credits", "geld" }, { "money", "geld" },
            { "beute", "beute" }, { "loot", "beute" },
            { "wetter", "wetter" }, { "weather", "wetter" }, { "mond", "wetter" },
            { "sale", "sale" }, { "angebote", "sale" }, { "rabatt", "sale" },
            { "monster", "monster" }, { "monsters", "monster" }, { "gefahr", "monster" }, { "danger", "monster" },
            { "auftrag", "auftrag" }, { "contract", "auftrag" }, { "schiff", "schiffsstatus" }, { "ship", "schiffsstatus" },
            { "licht", "licht" }, { "light", "licht" }, { "lights", "licht" },
            { "tür", "tür" }, { "tuer", "tür" }, { "door", "tür" },
            { "tele", "teleporter" }, { "tp", "teleporter" }, { "teleporter", "teleporter" }, { "teleport", "teleporter" },
            { "inverse", "inverse" }, { "landen", "landen" }, { "land", "landen" },
            { "abheben", "abheben" }, { "start", "abheben" }, { "takeoff", "abheben" }, { "launch", "abheben" },
            { "hupe", "hupe" }, { "horn", "hupe" },
            { "rückweg", "zeig mir den rückweg" }, { "rueckweg", "zeig mir den rückweg" }, { "weg", "zeig mir den rückweg" }, { "wayback", "zeig mir den rückweg" },
            { "leuchtfackel", "leuchtfackel" }, { "fackel", "leuchtfackel" }, { "flare", "leuchtfackel" },
            { "sonar", "drohne sonar" },
            { "drohne", "drohne hol die beute" }, { "drone", "drohne hol die beute" },
            { "mannschaft", "mannschaft" }, { "crew", "mannschaft" }, { "info", "info" },
            { "musik", "musik" }, { "music", "musik" }, { "witz", "erzähl einen witz" }, { "joke", "erzähl einen witz" },
            { "stopp", "stopp" }, { "stop", "stopp" },
        };

        // Restliche Wörter: englische Kurzformen
        private static readonly Dictionary<string, string> Rest = new Dictionary<string, string>
        {
            { "on", "an" }, { "off", "aus" }, { "open", "auf" }, { "close", "zu" }, { "now", "sofort" },
        };

        private static readonly string[] HelpWords = { "hilfe", "help", "befehle", "commands", "?" };
        private static readonly string[] AnswerWords = { "ja", "nein", "yes", "no", "okay", "ok", "abbrechen", "cancel", "jo", "nö", "klar", "bitte" };

        /// <summary>true = als Befehl erledigt (nicht als Nachricht senden).</summary>
        internal static bool Try(string rest, bool firstIsPlayer)
        {
            var w = Tokens(rest);
            if (w.Count == 0) return false;
            string f = w[0];

            if (HelpWords.Contains(f) && w.Count == 1) { ShowHelp(); return true; }
            if (firstIsPlayer) return false;

            var me = JarvisBehaviour.Local;
            if (me == null) return false;

            // Offene Jarvis-Rückfrage ("Wirklich abheben?", "Wie viele?") per Chat beantworten
            if (Dialog.Active && !Dialog.Dictating && (AnswerWords.Contains(f) || (!First.ContainsKey(f) && w.Count <= 3)))
            {
                var aw = w.Select(x => x == "yes" || x == "ok" ? "ja" : x == "no" || x == "cancel" ? "nein" : x).ToList();
                string r;
                try { r = Dialog.Answer(aw); }
                catch (Exception e) { LethalFlowPlugin.Log.LogError("[Chat-Befehl] Rückfrage: " + e); Dialog.Clear(); r = L.J("Da ist etwas schiefgelaufen.", "Something went wrong."); }
                if (r != null) { Reply(r); return true; }
                if (!First.ContainsKey(f)) { Chat.Add(L.J("Jarvis wartet auf eine Antwort, z. B. !ja oder !nein", "Jarvis is waiting for an answer, e.g. !yes or !no"), "LethalFlow"); return true; }
            }
            if (AnswerWords.Contains(f) && w.Count == 1)
            {
                Chat.Add(L.J("Jarvis hat gerade nichts gefragt.", "Jarvis hasn't asked anything."), "LethalFlow");
                return true;
            }

            if (!First.TryGetValue(f, out var cmd)) return false;

            if (cmd == "stopp") { JarvisBehaviour.Instance?.StopTalking(); Chat.Add(L.J("Jarvis ist still.", "Jarvis is quiet."), "LethalFlow"); return true; }
            if (!Jarvis.Unlocked) { Chat.Add(L.J("Jarvis ist noch nicht freigeschaltet (Skill-Tree).", "Jarvis is not unlocked yet (skill tree)."), "LethalFlow"); return true; }

            var words = cmd.Split(' ').Concat(w.Skip(1).Select(x => Rest.TryGetValue(x, out var d) ? d : x)).ToList();
            LethalFlowPlugin.Log.LogInfo("[Chat-Befehl] !" + rest + " -> " + string.Join(" ", words));
            string reply;
            try { Ki.Cancel(); reply = Commands.Execute(words, out _); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Chat-Befehl] fehlgeschlagen: " + e); reply = L.J("Da ist etwas schiefgelaufen.", "Something went wrong."); }
            if (reply == null) Chat.Add(L.J("Das kenne ich so nicht. !hilfe zeigt die Chat-Befehle.", "I don't know that one. !help shows the chat commands."), "LethalFlow");
            else Reply(reply);
            return true;
        }

        private static void Reply(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Chat.Add(text, Jarvis.Name);
            JarvisBehaviour.Instance?.SayText(text);
        }

        private static List<string> Tokens(string s) =>
            (s ?? "").ToLowerInvariant().Split(new[] { ' ', '\t', ',', '.', '!', ';', ':', '"' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        private static void ShowHelp()
        {
            Chat.Add(L.J(
                "Chat-Befehle: !status !leben !akku !inventar !zeit !quote !geld !beute !wetter !sale !monster !auftrag !schiff " +
                "!licht (an/aus) !tür (auf/zu) !tele [Name] !inverse !landen !abheben !hupe !rückweg !drohne !mannschaft !info [Name] !witz !stopp. " +
                "Rückfrage: !ja / !nein. Nachricht: !Name Text",
                "Chat commands: !status !health !battery !inventory !time !quota !money !loot !weather !sale !monsters !contract !ship " +
                "!lights (on/off) !door (open/close) !tp [name] !inverse !land !takeoff !horn !wayback !drone !crew !info [name] !joke !stop. " +
                "Question: !yes / !no. Message: !Name text"), "LethalFlow");
        }
    }
}

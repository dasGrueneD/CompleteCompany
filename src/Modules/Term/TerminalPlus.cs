// Terminal-Befehle (ersetzt darmuhs Terminal Stuff + OpenLib, 0.20.0)
//
// Nur die Befehle, die wir nutzen (Liste analyse/terminalstuff-befehle.md):
//   lever, door, lights, tp, itp, quit, clear, loot, loot detail, show items, refund, randomsuit, route random, restart
// dazu Terminal-Farben, Licht immer an, Bildschirm im Schiff an und ein eigener LethalFlow-Startbildschirm (TerminalLook.cs).
// 12 Gegenstände pro Bestellung ist bereits Vanilla, dafür braucht es nichts.
//
// Technik: Ein Prefix auf Terminal.ParsePlayerSentence erkennt unsere Wörter und gibt einen eigenen TerminalNode zurück.
// Alles andere geht unverändert an Vanilla. Schiffsaktionen kommen aus LethalFlow.Common.ShipActions (wie bei Jarvis).
// Netzwerk: Licht, Tür, Teleporter, Hebel, Anzug und Route nutzen die Vanilla-RPCs. Nur Erstattung und Neustart
// brauchen den Host und laufen über Net/Messages.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Common;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Term
{
    internal static class TerminalPlus
    {
        internal static ConfigEntry<int> randomCost;
        internal static ConfigEntry<string> randomBannedWeather;
        internal static ConfigEntry<bool> confirmLever, allowRestart;

        private static TerminalNode node;
        private static Action pending;           // wartet auf CONFIRM
        private static string pendingCancel;

        private class Cmd
        {
            public string[] words; public string help; public Func<Terminal, string> run; public bool hidden;
            public string skill;   // 0.71: nur mit diesem Skill in der Liste (mehrere mit Komma = einer reicht)
            public Cmd(string help, Func<Terminal, string> run, params string[] words) { this.words = words; this.help = help; this.run = run; }
        }
        private static List<Cmd> cmds;
        private static readonly List<Cmd> extraCmds = new List<Cmd>();

        /// <summary>0.71 Skill-Tree: Befehl (über sein erstes Wort) erst mit Skill in der Liste zeigen.</summary>
        internal static void SkillOf(string word, string skill)
        {
            foreach (var c in (cmds ?? new List<Cmd>()).Concat(extraCmds))
                if (c.words.Length > 0 && c.words[0] == word) c.skill = skill;
        }

        /// <summary>0.71: Skill frei? (Klassik = alles frei; "a,b" = einer reicht)</summary>
        internal static bool Unlocked(string skill) => Skills.Skills.Visible(skill);

        /// <summary>0.43: andere Module hängen eigene Befehle an (vor "Diese Liste").</summary>
        internal static void AddCommand(string help, Func<Terminal, string> run, params string[] words)
        {
            var c = new Cmd(help, run, words);
            if (cmds != null) cmds.Insert(Math.Max(0, cmds.Count - 1), c); else extraCmds.Add(c);
        }

        /// <summary>0.45: Befehl, der nicht in der LethalFlow-Liste steht (z. B. Unterseiten "jarvis schiff").</summary>
        internal static void AddHiddenCommand(Func<Terminal, string> run, params string[] words)
        {
            var c = new Cmd("", run, words) { hidden = true };
            if (cmds != null) cmds.Insert(Math.Max(0, cmds.Count - 1), c); else extraCmds.Add(c);
        }

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Terminal";
            randomCost = c.Bind(S, "Zufalls-Mond Preis", 100, "Was 'route random' kostet (Credits).");
            randomBannedWeather = c.Bind(S, "Zufalls-Mond ohne Wetter", "Eclipsed;Flooded;Foggy", "Monde mit diesem Wetter wählt 'route random' nie (mit ; trennen).");
            confirmLever = c.Bind(S, "Hebel bestätigen", true, "'lever' fragt erst nach (CONFIRM/DENY).");
            allowRestart = c.Bind(S, "Neustart erlaubt", true, "'restart' setzt das Spiel neu auf wie nach dem Feuern (nur Host, nur im Orbit, mit Nachfrage).");
            TerminalLook.Bind(c);

            cmds = new List<Cmd>
            {
                new Cmd("Schiffstür auf/zu", t => Gate("SCH-9") ?? Door(), "door", "toggle door") { skill = "SCH-9" },
                new Cmd("Schiffslicht an/aus", t => Gate("SCH-9") ?? Lights(), "lights", "toggle lights") { skill = "SCH-9" },
                new Cmd("Teleporter auslösen", t => Gate("SCH-9") ?? Teleport(t, false), "tp", "teleport", "use teleporter") { skill = "SCH-9" },
                new Cmd("Inversen Teleporter auslösen", t => Gate("SCH-9") ?? Teleport(t, true), "itp", "inverse", "use inverse") { skill = "SCH-9" },
                new Cmd("Hebel ziehen (landen/abheben)", t => Gate("SCH-9") ?? Lever(t), "lever") { skill = "SCH-9" },
                new Cmd("Beute im Schiff (Summe)", t => Gate("SCH-10") ?? Loot(), "loot", "shiploot") { skill = "SCH-10" },
                new Cmd("Beute im Schiff (Liste)", t => Gate("SCH-10") ?? LootDetail(), "loot detail", "loot list") { skill = "SCH-10" },
                new Cmd("Ausrüstung im Schiff", t => Gate("SCH-10") ?? Items(), "show items", "get items", "list items") { skill = "SCH-10" },
                new Cmd("Bestellung stornieren", Refund, "refund", "cancel"),
                new Cmd("Alle Drohnen-Befehle", t => DroneOverview(), "drone", "drohne", "drone help", "drohne befehle") { skill = "SCH-6,SCH-7" },
                new Cmd("Drohne selbst fliegen", t => "\n\n" + (Ship.DronePilot.Installed ? Ship.DronePilot.TerminalCmd() : L.T("Drohne ist aus.", "Drone is off.")) + "\n\n", "drohne fliegen", "fly drone", "pilot") { skill = "SCH-7" },
                new Cmd("Jagd-Auftrag neu würfeln", t => "\n\n" + (Gameplay.Ideas.HuntBridge.Active ? Gameplay.Ideas.HuntBridge.RequestReroll() : L.T("Jagd-Aufträge sind aus.", "Hunt contracts are off.")) + "\n\n", "auftrag neu", "reroll") { skill = "WIR-8" },
                new Cmd("Zufälliger Anzug", t => Suit(), "randomsuit", "random suit"),
                new Cmd("Zufälliger Mond", RouteRandom, "route random", "random moon"),
                new Cmd("Spiel neu starten (Host)", Restart, "restart", "reset"),
                new Cmd("Bildschirm leeren", t => "\n", "clear", "wipe"),
                new Cmd("Terminal verlassen", Quit, "quit", "exit", "leave"),
                new Cmd("Diese Liste", t => Overview(), "flow", "more", "lf"),
            };

            cmds.InsertRange(cmds.Count - 1, extraCmds);
            extraCmds.Clear();

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(Terminal), "ParsePlayerSentence"), prefix: new HarmonyMethod(typeof(TerminalPlus), nameof(ParsePrefix)));
            h.Patch(AccessTools.Method(typeof(Terminal), "QuitTerminal"), postfix: new HarmonyMethod(typeof(TerminalPlus), nameof(OnQuit)));
            TerminalLook.Install();

            Messages.OnHost("term.refund", (sender, r) => SendResult(sender, DoRefund()));
            Messages.On("term.refund.result", r => { r.ReadValueSafe(out string text); ShowLater(text); });
            Messages.On("term.refunded", r => { var t = ShipActions.Term; if (t != null) t.ClearBoughtItems(); });
            Messages.On("term.restart", r => DoRestart());
            Messages.OnReset += () => { pending = null; };
        }

        // ---------- Eingabe ----------
        private static bool ParsePrefix(Terminal __instance, ref TerminalNode __result)
        {
            try
            {
                if (__instance.textAdded <= 0) return true;
                string raw = __instance.screenText.text.Substring(__instance.screenText.text.Length - __instance.textAdded);
                string s = Normalize(raw);

                if (pending != null)
                {
                    var act = pending; var cancel = pendingCancel;
                    pending = null;
                    if (s == "confirm" || s == "c" || s == "ja" || s == "yes" || s == "y") { __result = Node(Safe(() => { act(); return null; }) ?? lastConfirmText); return false; }
                    if (s == "deny" || s == "d" || s == "nein" || s == "no" || s == "n") { __result = Node(cancel); return false; }
                    // anderes Wort: Nachfrage verworfen, normal weiter
                }

                if (__instance.currentNode != null && __instance.currentNode.overrideOptions) return true; // Vanilla-Nachfrage läuft
                var cmd = cmds.FirstOrDefault(x => x.words.Contains(s));
                if (cmd == null) return true;
                string text = Safe(() => cmd.run(__instance));
                __result = Node(text ?? "");
                return false;
            }
            catch (Exception e)
            {
                LethalFlowPlugin.Log.LogError("Terminal: " + e);
                return true;
            }
        }

        private static string Safe(Func<string> f)
        {
            try { return f(); }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("Terminal-Befehl: " + e); return "Fehler, siehe Log.\n\n"; }
        }

        private static string Normalize(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
            return string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private static TerminalNode Node(string text)
        {
            if (node == null)
            {
                node = ScriptableObject.CreateInstance<TerminalNode>();
                node.name = "LethalFlowNode";
                node.clearPreviousText = true;
                node.maxCharactersToType = 35;
                node.terminalEvent = "";
            }
            node.displayText = text.EndsWith("\n") ? text : text + "\n\n";
            return node;
        }

        private static string lastConfirmText = "OK.\n\n";

        private static string Ask(string question, Action onConfirm, string confirmed, string cancelled)
        {
            pending = onConfirm;
            pendingCancel = cancelled;
            lastConfirmText = confirmed;
            return question + L.T("\n\nBitte ", "\n\nPlease enter ") + TerminalLook.Accent("CONFIRM") + L.T(" oder ", " or ") + TerminalLook.Accent("DENY") + L.T(" eingeben.\n\n", ".\n\n");
        }

        // Antwort, die später kommt (vom Host): an den Bildschirm anhängen, falls das Terminal noch offen ist.
        private static void ShowLater(string text)
        {
            var t = ShipActions.Term;
            if (t == null || !t.terminalInUse) return;
            var n = ScriptableObject.CreateInstance<TerminalNode>();
            n.displayText = text; n.clearPreviousText = true; n.maxCharactersToType = 35; n.terminalEvent = "";
            t.LoadNewNode(n);
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        // ---------- Befehle ----------
        private static string Door()
        {
            var sor = StartOfRound.Instance;
            bool close = !sor.hangarDoorsClosed;
            switch (ShipActions.Door(close, Me))
            {
                case ShipActions.DoorResult.NotLanded: return L.T("Die Tür lässt sich nur nach der Landung bedienen.", "The door only works after landing.");
                case ShipActions.DoorResult.NoButton: return L.T("Türknopf nicht gefunden.", "Door button not found.");
            }
            return close ? L.T("Tür schließt.", "Door closing.") : L.T("Tür öffnet.", "Door opening.");
        }

        private static string Lights()
        {
            var l = ShipActions.Lights;
            if (l == null) return L.T("Lichtschalter nicht gefunden.", "Light switch not found.");
            bool on = !l.areLightsOn;
            ShipActions.SetLights(on);
            return on ? L.T("Licht an.", "Lights on.") : L.T("Licht aus.", "Lights off.");
        }

        private static string Teleport(Terminal t, bool inverse)
        {
            var tp = ShipActions.Teleporter(inverse);
            if (tp == null) return inverse ? L.T("Kein inverser Teleporter an Bord.", "No inverse teleporter on board.") : L.T("Kein Teleporter an Bord.", "No teleporter on board.");
            if (ShipActions.Charging(tp)) return L.T("Der Teleporter lädt noch.", "The teleporter is still charging.");
            if (inverse && !ShipActions.InverseAllowed) return L.T("Der inverse Teleporter geht nur nach der Landung.", "The inverse teleporter only works after landing.");
            if (inverse) tp.PressTeleportButtonOnLocalClient();
            else ShipActions.PressTeleport(t, tp);
            return inverse ? L.T("Inverser Teleporter ausgelöst.", "Inverse teleporter activated.") : L.T("Teleporter ausgelöst.", "Teleporter activated.");
        }

        /// <summary>0.69 Skill-Tree: Terminal-Befehl erst nach Team-Skill (Fernsteuerung SCH-9, Inventur SCH-10).</summary>
        private static string Gate(string id)
        {
            if (!Skills.Skills.Active || Skills.Skills.Has(id)) return null;
            var d = Skills.SkillTreeData.Get(id);
            return L.T($"\n\nGESPERRT: Erst im Skill-Tree freischalten (Team: {(d != null ? d.Name : id)}).\n\n", $"\n\nLOCKED: unlock it in the skill tree first (Team: {(d != null ? d.Name : id)}).\n\n");
        }

        private static string Lever(Terminal t)
        {
            switch (ShipActions.CanPullLever())
            {
                case ShipActions.LeverResult.Missing: return L.T("Hebel nicht gefunden.", "Lever not found.");
                case ShipActions.LeverResult.Travelling: return L.T("Das Schiff ist noch unterwegs.", "The ship is still travelling.");
                case ShipActions.LeverResult.Leaving: return L.T("Das Schiff hebt schon ab.", "The ship is already taking off.");
                case ShipActions.LeverResult.HostFirst: return L.T("Die erste Landung kann nur der Host starten.", "Only the host can start the first landing.");
            }
            var sor = StartOfRound.Instance;
            string done = sor.inShipPhase ? L.T("Hebel gezogen. Landeanflug!", "Lever pulled. Landing approach!") : L.T("Hebel gezogen. Wir heben ab!", "Lever pulled. Taking off!");
            if (!confirmLever.Value) { ShipActions.PullLever(t); return done; }
            string q = sor.inShipPhase ? L.T($"Auf {sor.currentLevel.PlanetName} landen?", $"Land on {sor.currentLevel.PlanetName}?") : L.T("Abheben? Wer nicht an Bord ist, bleibt zurück.", "Take off? Anyone not on board stays behind.");
            return Ask(q, () => ShipActions.PullLever(t), done, L.T("Hebel bleibt, wo er ist.", "Lever stays where it is."));
        }

        private static string Loot()
        {
            int sum = ShipActions.ShipScrap();
            var sb = new StringBuilder();
            sb.Append($"{L.T("Beute im Schiff", "Loot in ship")}: {TerminalLook.Accent("■" + sum)}\n");
            var t = TimeOfDay.Instance;
            if (t != null && t.profitQuota > 0)
            {
                int missing = t.profitQuota - t.quotaFulfilled - sum;
                sb.Append($"{L.T("Quote", "Quota")}: {t.quotaFulfilled} / {t.profitQuota}");
                sb.Append(missing > 0 ? L.T($"  (es fehlen noch {missing})\n", $"  ({missing} still missing)\n") : L.T("  (reicht für die Quote)\n", "  (enough for the quota)\n"));
            }
            return sb.ToString();
        }

        private static IEnumerable<GrabbableObject> ShipObjects() =>
            Object.FindObjectsOfType<GrabbableObject>().Where(g => g != null && g.isInShipRoom && g.itemProperties != null);

        private static string LootDetail()
        {
            var groups = ShipObjects().Where(g => g.itemProperties.isScrap)
                .GroupBy(g => (g.itemProperties.itemName, g.scrapValue))
                .OrderByDescending(g => g.Key.scrapValue * g.Count()).ToList();
            if (groups.Count == 0) return L.T("Keine Beute im Schiff.", "No loot in the ship.");
            var sb = new StringBuilder(L.T("Beute im Schiff:\n\n", "Loot in ship:\n\n"));
            int total = 0;
            foreach (var g in groups)
            {
                total += g.Key.scrapValue * g.Count();
                sb.Append($"{g.Key.itemName} ({g.Key.scrapValue})" + (g.Count() > 1 ? $" x{g.Count()}" : "") + "\n");
            }
            sb.Append($"\n{L.T("Gesamt", "Total")}: {TerminalLook.Accent("■" + total)}\n");
            return sb.ToString();
        }

        private static string Items()
        {
            var groups = ShipObjects().Where(g => !g.itemProperties.isScrap && !g.isHeld)
                .GroupBy(g => g.itemProperties.itemName).OrderBy(g => g.Key).ToList();
            if (groups.Count == 0) return L.T("Keine Ausrüstung im Schiff.", "No gear in the ship.");
            var sb = new StringBuilder(L.T("Ausrüstung im Schiff:\n\n", "Gear in ship:\n\n"));
            foreach (var g in groups) sb.Append(g.Key + (g.Count() > 1 ? $" x{g.Count()}" : "") + "\n");
            return sb.ToString();
        }

        private static string Suit()
        {
            var me = Me;
            if (me == null) return "";
            string name = ShipActions.RandomSuit(me);
            if (name == null) return L.T("Kein anderer Anzug am Ständer.", "No other suit on the rack.");
            return name.Length > 0 ? L.T($"Neuer Anzug: {name}.", $"New suit: {name}.") : L.T("Neuer Anzug.", "New suit.");
        }

        private static string RouteRandom(Terminal t)
        {
            switch (ShipActions.CanRoute())
            {
                case ShipActions.RouteResult.NotInOrbit: return L.T("Den Kurs kann man nur im Orbit ändern.", "The route can only be changed in orbit.");
                case ShipActions.RouteResult.Travelling: return L.T("Das Schiff ist schon unterwegs.", "The ship is already travelling.");
                case ShipActions.RouteResult.Challenge: return L.T("Bei der Herausforderung ist der Kurs fest.", "The route is fixed in the challenge.");
                case ShipActions.RouteResult.NoTerminal: return "";
            }
            int cost = randomCost.Value;
            if (t.groupCredits < cost) return L.T($"'route random' kostet {cost} Credits, ihr habt {t.groupCredits}.", $"'route random' costs {cost} credits, you have {t.groupCredits}.");
            var banned = randomBannedWeather.Value.Split(';').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToList();
            var sor = StartOfRound.Instance;
            var list = t.moonsCatalogueList.Where(l => l != null && l != sor.currentLevel && l.planetHasTime
                && !banned.Contains(l.currentWeather.ToString().ToLowerInvariant())).ToList();
            if (list.Count == 0) return L.T("Kein passender Mond gefunden, nichts berechnet.", "No suitable moon found, nothing charged.");
            return Ask(L.T($"Zufälliger Mond für {cost} Credits?", $"Random moon for {cost} credits?"), () =>
            {
                var lvl = list[UnityEngine.Random.Range(0, list.Count)];
                if (ShipActions.Route(lvl, cost) == ShipActions.RouteResult.Ok)
                    lastConfirmText = $"{L.T("Kurs gesetzt", "Route set")}: {TerminalLook.Accent(lvl.PlanetName)}\n{L.T("Noch", "Left")} ■{t.groupCredits} Credits.\n\n";
                else lastConfirmText = L.T("Das geht gerade nicht mehr.\n\n", "That is not possible right now.\n\n");
            }, "", L.T("Kein Zufallsflug.", "No random flight."));
        }

        // ---------- Erstattung (Host) ----------
        private static string Refund(Terminal t)
        {
            if (Messages.IsHost) return DoRefund();
            Messages.SendToHost("term.refund", 8, w => w.WriteValueSafe(0));
            return L.T("Frage den Host nach der Erstattung …", "Asking the host for the refund …");
        }

        private static void SendResult(ulong client, string text) =>
            Messages.SendToClient(client, "term.refund.result", 4096, w => w.WriteValueSafe(text));

        // Läuft nur beim Host: Bestellung, die noch nicht im Dropship ist, zurücknehmen (wie Terminal Stuff).
        private static string DoRefund()
        {
            var t = ShipActions.Term;
            if (t == null) return "";
            if (t.orderedItemsFromTerminal.Count == 0) return L.T("Keine Bestellung offen (oder sie ist schon unterwegs).", "No open order (or it is already on the way).");
            var sb = new StringBuilder(L.T("Bestellung storniert:\n\n", "Order cancelled:\n\n"));
            int total = 0;
            foreach (var g in t.orderedItemsFromTerminal.GroupBy(i => i))
            {
                int idx = g.Key;
                if (idx < 0 || idx >= t.buyableItemsList.Length) continue;
                var item = t.buyableItemsList[idx];
                int price = (int)(item.creditsWorth * (t.itemSalesPercentages[idx] / 100f));
                total += price * g.Count();
                sb.Append($"{item.itemName} x{g.Count()}  ■{price * g.Count()}\n");
            }
            t.groupCredits += total;
            t.ClearBoughtItems();
            t.SyncGroupCreditsClientRpc(t.groupCredits, 0);
            Messages.SendToClients("term.refunded", 8, w => w.WriteValueSafe(0));
            LethalFlowPlugin.Log.LogInfo($"Terminal: Erstattung {total} Credits.");
            sb.Append($"\n{L.T("Zurück", "Refunded")}: {TerminalLook.Accent("■" + total)} Credits.\n");
            return sb.ToString();
        }

        // ---------- Neustart (Host) ----------
        private static string Restart(Terminal t)
        {
            if (!allowRestart.Value) return L.T("Neustart ist in der Config abgeschaltet.", "Restart is switched off in the config.");
            if (!Messages.IsHost) return L.T("Das kann nur der Host.", "Only the host can do that.");
            if (!StartOfRound.Instance.inShipPhase) return L.T("Neustart geht nur im Orbit.", "Restart only works in orbit.");
            return Ask(L.T("Spiel neu starten? Credits, Quote, Tage und gekaufte Möbel werden zurückgesetzt, wie nach dem Feuern.", "Restart the game? Credits, quota, days and bought furniture are reset, like after being fired."),
                () => { Messages.SendToClients("term.restart", 8, w => w.WriteValueSafe(0)); DoRestart(); },
                L.T("Neustart. Neues Schiff, neues Glück.", "Restart. New ship, new luck."), L.T("Kein Neustart.", "No restart."));
        }

        private static void DoRestart()
        {
            var me = Me;
            var t = ShipActions.Term;
            var sor = StartOfRound.Instance;
            if (me == null || sor == null) return;
            me.DropAllHeldItems();
            if (t != null)
            {
                if (t.terminalInUse) t.QuitTerminal();
                t.ClearBoughtItems();
            }
            if (sor.IsServer) GameNetworkManager.Instance.ResetSavedGameValues();
            sor.gameStats.daysSpent = 0;
            sor.gameStats.scrapValueCollected = 0;
            sor.gameStats.deaths = 0;
            sor.gameStats.allStepsTaken = 0;
            sor.ResetShip();
            LethalFlowPlugin.Log.LogInfo("Terminal: Spiel neu gestartet.");
        }

        // ---------- Sonstiges ----------
        private static string Quit(Terminal t)
        {
            t.StartCoroutine(QuitSoon(t));
            return L.T("Bis später.", "See you later.");
        }

        private static IEnumerator QuitSoon(Terminal t)
        {
            yield return new WaitForSeconds(0.4f);
            if (t.terminalInUse) t.QuitTerminal();
        }

        private static void OnQuit() { pending = null; }

        /// <summary>0.71: "drone" = alle freigeschalteten Drohnen-Befehle auf einer Seite.</summary>
        internal static string DroneOverview()
        {
            if (!Unlocked("SCH-6,SCH-7")) return L.T("\n\nGESPERRT: Erst im Skill-Tree freischalten (Team: Lastendrohne oder Drohnenpilot).\n\n", "\n\nLOCKED: unlock it in the skill tree first (Team: cargo drone or drone pilot).\n\n");
            var sb = new StringBuilder();
            sb.Append(TerminalLook.Title(L.T("DROHNEN-BEFEHLE", "DRONE COMMANDS")) + "\n\n");
            void Row(string word, string text) => sb.Append($">{TerminalLook.Accent(word.ToUpperInvariant().PadRight(14))} {text}\n");
            Row(L.T("switch drohne", "switch drone"), L.T("Radarkarte auf die Drohne", "radar map on the drone"));
            if (Unlocked("SCH-6")) sb.Append(L.T("  Rechter Monitor zeigt ihr Live-Bild.\n", "  Right monitor shows its live view.\n"));
            if (Unlocked("SCH-6")) Row("drone loot", L.T("holt Beute von draußen", "fetches loot from outside"));
            if (Unlocked("SCH-7"))
            {
                Row(L.T("drohne fliegen", "fly drone"), L.T("selbst fliegen (nur gelandet)", "fly it yourself (landed only)"));
                sb.Append(L.T("  Tasten: Modify Flow > Tasten > Drohne\n", "  Keys: Modify Flow > Keys > Drone\n"));
                if (Unlocked("NEU-1")) sb.Append(L.T("  Lastenpilot: trägt auch Leichen, Nester,\n  Eier und Werkzeug.\n", "  Cargo pilot: also carries bodies, nests,\n  eggs and tools.\n"));
                if (Unlocked("NEU-2")) sb.Append(L.T("  Kampfpilot: 10 Schuss pro Mond.\n", "  Combat pilot: 10 shots per moon.\n"));
            }
            if (Unlocked("SCH-6") && (!Skills.Skills.Active || Unlocked("JAR-1"))) sb.Append(L.T("\nJarvis: \"Drohne, hol die Beute\"\n", "\nJarvis: \"Drone, get the loot\"\n"));
            return sb.ToString();
        }

        // 0.74 (Punkt 8): englische Hilfetexte zur Befehlsliste (Schlüssel = deutscher Text)
        private static readonly Dictionary<string, string> EnHelp = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Schiffstür auf/zu", "Ship door open/close" },
            { "Schiffslicht an/aus", "Ship lights on/off" },
            { "Teleporter auslösen", "Use teleporter" },
            { "Inversen Teleporter auslösen", "Use inverse teleporter" },
            { "Hebel ziehen (landen/abheben)", "Pull lever (land/take off)" },
            { "Beute im Schiff (Summe)", "Loot in ship (total)" },
            { "Beute im Schiff (Liste)", "Loot in ship (list)" },
            { "Ausrüstung im Schiff", "Gear in ship" },
            { "Bestellung stornieren", "Cancel order" },
            { "Alle Drohnen-Befehle", "All drone commands" },
            { "Drohne selbst fliegen", "Fly the drone yourself" },
            { "Jagd-Auftrag neu würfeln", "Reroll hunt contract" },
            { "Zufälliger Anzug", "Random suit" },
            { "Zufälliger Mond", "Random moon" },
            { "Spiel neu starten (Host)", "Restart game (host)" },
            { "Bildschirm leeren", "Clear screen" },
            { "Terminal verlassen", "Leave terminal" },
            { "Diese Liste", "This list" },
            { "Drohne holt Beute von draußen", "Drone fetches loot from outside" },
            { "Alle Jarvis-Befehle", "All Jarvis commands" }
        };
        private static string Help(Cmd c) => L.En && EnHelp.TryGetValue(c.help, out var e) ? e : c.help;

        internal static string Overview()
        {
            var sb = new StringBuilder();
            sb.Append(TerminalLook.Title(L.T("LETHALFLOW-BEFEHLE", "LETHALFLOW COMMANDS")) + "\n\n");
            foreach (var c in cmds)
                if (!c.hidden && Unlocked(c.skill)) sb.Append($">{TerminalLook.Accent(c.words[0].ToUpperInvariant().PadRight(12))} {Help(c)}\n");
            return sb.ToString();
        }
    }
}

// Gameplay-Modul: Jagd-Auftrag (0.34, ersetzt Huntdown 1.6.5 von doggosuki, AGPL; Code in Ext/Huntdown fast unverändert)
// Diese Datei ist die eigene Brücke zu LethalFlow:
// - deutsche Namen der Aufträge (Chat, Terminal "target", Jarvis)
// - Host schickt Start/Ende über Messages an alle, damit jeder Jarvis den Auftrag kennt
// - Jarvis: sagt nach der Landung den Auftrag mit Wetter und Gefahrenstufe an, danach erst den Sale;
//   erinnert einmal um 15 Uhr; "Jarvis, Auftrag?" fragt nach.

using System.Collections.Generic;
using UnityEngine;
using LethalFlow.Net;

namespace LethalFlow.Modules.Gameplay.Ideas
{
    internal static class HuntBridge
    {
        internal static bool Active;

        // Englischer Missionsname → (Chat-Name, gesprochen nach "Jagt …")
        private static readonly Dictionary<string, (string chat, string spoken)> Names = new Dictionary<string, (string, string)>
        {
            { "Snare Flea", ("Schlingfloh", "einen Schlingfloh") },
            { "Bunker Spider", ("Bunkerspinne", "eine Bunkerspinne") },
            { "Hoarding Bug", ("Plünderkäfer", "einen Plünderkäfer") },
            { "Bracken", ("Bracken", "einen Bracken") },
            { "Thumper", ("Thumper", "einen Thumper") },
            { "Nutcracker", ("Nussknacker", "einen Nussknacker") },
            { "Masked", ("Maskierter", "einen Maskierten") },
            { "A Good Boy", ("Ein braver Hund", "einen braven Hund im Gebäude") },
            { "Bug Mafia", ("Käfer-Mafia", "die Käfer-Mafia") },
            { "Blunderbug", ("Flinten-Käfer", "den Flinten-Käfer") },
            { "Infestation", ("Befall", "einen ganzen Käferbefall") },
            { "Last Month's Interns", ("Praktikanten vom letzten Monat", "die Praktikanten vom letzten Monat") },
            { "Butler", ("Butler", "einen Butler") },
            { "Maneater", ("Menschenfresser", "einen Menschenfresser") },
            { "Stabbin' Bros", ("Messer-Brüder", "die Messer-Brüder") },
            { "Giant Size: Upgraded", ("Riesenwuchs", "ein riesiges Monster") },
            { "Big Trouble Little Enemies", ("Kleine Biester", "fünfzehn winzige Monster") },
            { "Who let the puppies out?", ("Welpen", "zwölf blinde Welpen") },
            { "Baboon Gang", ("Pavianfalken-Bande", "eine Pavianfalken-Bande") },
            { "Facility Keeper", ("Kleiner Riese", "einen kleinen Riesen im Gebäude") },
            { "Lone Baboon Hawk", ("Einsamer Pavianfalke", "einen einsamen Pavianfalken") },
            { "Dynamic Duo", ("Dynamisches Duo", "ein dynamisches Duo") },
            { "Monstrous Den", ("Monster-Höhle", "eine Monster-Höhle") },
            { "Mask Outbreak", ("Masken-Ausbruch", "einen Masken-Ausbruch") },
            { "Left 4 Mask 2", ("Fünfzehn Maskierte", "fünfzehn Maskierte") },
        };


        // gesprochener deutscher Name (kommt vom Host) → englisch für Jarvis
        private static readonly Dictionary<string, string> SpokenEn = new Dictionary<string, string>
        {
            { "einen Schlingfloh", "a snare flea" },
            { "eine Bunkerspinne", "a bunker spider" },
            { "einen Plünderkäfer", "a hoarding bug" },
            { "einen Bracken", "a Bracken" },
            { "einen Thumper", "a Thumper" },
            { "einen Nussknacker", "a nutcracker" },
            { "einen Maskierten", "a masked" },
            { "einen braven Hund im Gebäude", "a good boy inside the building" },
            { "die Käfer-Mafia", "the bug mafia" },
            { "den Flinten-Käfer", "the blunderbug" },
            { "einen ganzen Käferbefall", "a whole bug infestation" },
            { "die Praktikanten vom letzten Monat", "last month's interns" },
            { "einen Butler", "a butler" },
            { "einen Menschenfresser", "a maneater" },
            { "die Messer-Brüder", "the stabbin' bros" },
            { "ein riesiges Monster", "a giant monster" },
            { "fünfzehn winzige Monster", "fifteen tiny monsters" },
            { "zwölf blinde Welpen", "twelve blind puppies" },
            { "eine Pavianfalken-Bande", "a baboon hawk gang" },
            { "einen kleinen Riesen im Gebäude", "a small giant inside the building" },
            { "einen einsamen Pavianfalken", "a lone baboon hawk" },
            { "ein dynamisches Duo", "a dynamic duo" },
            { "eine Monster-Höhle", "a monster den" },
            { "einen Masken-Ausbruch", "a mask outbreak" },
            { "fünfzehn Maskierte", "fifteen masked" }
        };
        /// <summary>Current in Jarvis-Sprache.</summary>
        internal static string CurrentSay => Current == null || !L.JarvisEn ? Current
            : SpokenEn.TryGetValue(Current, out var e) ? e : Current.StartsWith("das Ziel ") ? "the target " + Current.Substring(9) : Current;

        internal static string ChatName(string mission) => mission != null && !L.En && Names.TryGetValue(mission, out var n) ? n.chat : mission;
        private static string Spoken(string mission) => mission != null && Names.TryGetValue(mission, out var n) ? n.spoken : "das Ziel " + mission;

        // ---------- Zustand bei jedem Spieler ----------
        internal static string Current;      // gesprochener Name, null = kein Auftrag
        internal static bool Hidden;         // Host-Einstellung "???"
        internal static bool Done;
        internal static int Version;         // zählt bei jeder neuen Nachricht hoch (Jarvis merkt sich, was er schon gesagt hat)
        internal static bool Known;          // Host hat sich für diese Landung gemeldet (Auftrag oder keiner)
        internal static bool Fresh;          // neue Meldung für diese Landung, die Jarvis noch nicht angesagt hat

        internal static void Install()
        {
            Messages.On("hunt.state", r =>
            {
                r.ReadValueSafe(out byte kind);
                r.ReadValueSafe(out string spoken);
                Apply(kind, spoken);
            });
            Messages.OnReset += () => Apply(0, null);
            Messages.On("hunt.note", r => { r.ReadValueSafe(out string t); HUDManager.Instance?.DisplayTip(L.T("Auftragsbörse", "Contract exchange"), t); });
            Messages.OnHost("hunt.reroll", (sender, r) => { string t = HostReroll(); if (t != null) Messages.SendToClients("hunt.note", 16 + t.Length * 4, w => w.WriteValueSafe(t)); });
            Ext.Huntdown.Huntdown.Install();
            // 0.42.7: Vanilla-Fehler im Maneater-Baby: beobachtet es Schrott, den jemand anderes (z. B. der zweite Maneater
            // eines Jagd-Auftrags) schon gefressen hat, wirft BabyUpdate jeden Frame eine NullReferenceException.
            LethalFlowPlugin.H.Patch(HarmonyLib.AccessTools.Method(typeof(CaveDwellerAI), "BabyUpdate"),
                prefix: new HarmonyLib.HarmonyMethod(typeof(HuntBridge), nameof(BabyGuard)));
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Jagd-Auftrag (Huntdown): aktiv.");
        }

        public static void BabyGuard(CaveDwellerAI __instance)
        {
            if (__instance == null || !__instance.IsServer || __instance.babyState != BabyState.Observing || __instance.observingObject != null) return;
            __instance.observingObject = null; __instance.observingScrap = null; __instance.observingPlayer = null;
            __instance.babyState = BabyState.Roaming;
        }

        // kind: 0 = kein Auftrag, 1 = Auftrag, 2 = Auftrag (geheim), 3 = erfüllt, 4 = gescheitert
        private static void Apply(byte kind, string spoken)
        {
            switch (kind)
            {
                case 1: Current = spoken; Hidden = false; Done = false; break;
                case 2: Current = spoken; Hidden = true; Done = false; break;
                case 3: Done = true; break;
                case 4: Current = null; Done = false; break;
                default: Current = null; Done = false; break;
            }
            Known = kind <= 2;
            if (kind <= 2) Fresh = true; else Fresh = false;
            Version++;
        }

        private static void Send(byte kind, string spoken)
        {
            Apply(kind, spoken);
            try
            {
                Messages.SendToClients("hunt.state", 16 + (spoken?.Length ?? 0) * 4, w =>
                {
                    w.WriteValueSafe(kind);
                    w.WriteValueSafe(spoken ?? "");
                });
            }
            catch (System.Exception e) { LethalFlowPlugin.Log.LogWarning("Jagd: Nachricht nicht gesendet: " + e.Message); }
        }

        internal static void HostNone() => Send(0, null);

        internal static void HostStart(string mission, int display)
        {
            if (display >= 2) { Send(0, null); return; }  // "None": Auftrag wird gar nicht verraten
            Send(display == 1 ? (byte)2 : (byte)1, Spoken(mission));
        }

        internal static void HostEnd(bool success) => Send(success ? (byte)3 : (byte)4, null);

        // Auftragsbörse (Skill WIR-8): 1x pro Tag den Jagd-Auftrag neu würfeln, jeder darf. Altes Ziel verschwindet.
        private static int rerollDay = -1;
        internal static string RequestReroll()
        {
            if (LethalFlow.Modules.Skills.Skills.Active && !LethalFlow.Modules.Skills.Skills.Has("WIR-8"))
                return L.T("GESPERRT: Erst im Skill-Tree freischalten (Team: Auftragsbörse).", "LOCKED: unlock it in the skill tree first (Team: Contract Exchange).");
            if (Commands_InOrbit()) return L.T("Aufträge gibt es erst nach der Landung.", "Contracts only exist after landing.");
            Messages.SendToHost("hunt.reroll", 4, w => w.WriteByte(1));
            return L.T("Anfrage an die Auftragsbörse geschickt ...", "Request sent to the contract exchange ...");
        }

        private static string HostReroll()
        {
            var sor = StartOfRound.Instance; var rm = RoundManager.Instance;
            if (sor == null || rm == null || sor.inShipPhase || !sor.shipHasLanded) return L.T("Erst landen, dann neu würfeln.", "Land first, then reroll.");
            if (LethalFlow.Modules.Skills.Skills.Active && !LethalFlow.Modules.Skills.Skills.Has("WIR-8")) return null;
            int day = sor.gameStats != null ? sor.gameStats.daysSpent : 0;
            if (rerollDay == day) return L.T("Heute wurde schon neu gewürfelt.", "Already rerolled today.");
            var lvl = Ext.Huntdown.Huntdown._currentLevel ?? rm.currentLevel;
            var vents = Ext.Huntdown.Huntdown._allEnemyVents ?? rm.allEnemyVents;
            if (lvl == null || vents == null || vents.Length == 0) return L.T("Hier gibt es keine Aufträge.", "There are no contracts here.");
            rerollDay = day;
            foreach (var e in Ext.Huntdown.Mission.AliveEnemies.ToArray())
            {
                try { var no = e != null ? e.GetComponent<Unity.Netcode.NetworkObject>() : null; if (no != null && no.IsSpawned) no.Despawn(true); }
                catch (System.Exception ex) { LethalFlowPlugin.Log.LogWarning("Jagd: altes Ziel nicht entfernt: " + ex.Message); }
            }
            Ext.Huntdown.Huntdown._currentMission?.End();
            Ext.Huntdown.Patches.RoundManagerPatch.StartRandom(ref lvl, vents);
            return L.T("Neuer Auftrag ausgewürfelt.", "New contract rolled.");
        }

        /// <summary>Für Jarvis: "Auftrag?"</summary>
        internal static string Status()
        {
            if (Commands_InOrbit()) return L.J("Aufträge gibt es erst nach der Landung.", "Contracts only exist after landing.");
            if (Current == null) return L.J("Heute haben wir keinen Jagd-Auftrag.", "We have no hunt contract today.");
            if (Done) return LethalFlow.Ext.Huntdown.Huntdown.CreditReward ? L.J("Der Auftrag ist erledigt, die Belohnung ist schon auf dem Konto.", "The contract is done, the reward is already in the account.") : L.J("Der Auftrag ist erledigt. Die Belohnung liegt da, wo das Ziel gefallen ist.", "The contract is done. The reward lies where the target fell.");
            return Hidden ? L.J("Euer Ziel ist geheim. Haltet die Augen offen.", "Your target is secret. Keep your eyes open.") : L.J($"Euer Auftrag: Jagt {Current}.", $"Your contract: hunt {CurrentSay}.");
        }

        private static bool Commands_InOrbit() => StartOfRound.Instance != null && StartOfRound.Instance.inShipPhase;
    }
}

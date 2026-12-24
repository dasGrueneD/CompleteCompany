// Jarvis: Namen, Schiffsverbindung, Warnungen und Nachrichten übers Netzwerk (eigener Code, 0.14).

using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    // ---------- Namen ----------
    internal static class Names
    {
        internal static readonly Dictionary<ulong, string> Nicks = new Dictionary<ulong, string>();
        private static string sentNick;
        private static ulong sentFor = ulong.MaxValue;

        /// <summary>Wie Jarvis die Anrede ausspricht (Piper liest englische Wörter deutsch, daher Lautschrift).</summary>
        internal static string AddressWord => Jarvis.CfgAddress.Value == Jarvis.Address.Mam ? L.J("Mäm", "Ma'am") : L.J("Sör", "Sir");

        private static string Rufname()
        {
            var n = (Jarvis.CfgNick.Value ?? "").Trim();
            return n.Length > 24 ? n.Substring(0, 24) : n;
        }

        /// <summary>So nennen die anderen Jarvis-Stimmen mich: Rufname, sonst mein Steam-Name (andere immer mit Namen, damit klar ist, wer gemeint ist).</summary>
        internal static string OwnNick(PlayerControllerB me)
        {
            var n = Rufname();
            return n.Length > 0 ? n : Speakable(me != null ? me.playerUsername : "");
        }

        /// <summary>Steam-Namen vorlesbar machen: Ziffern/Zeichen weg, Großbuchstaben-Wörter normal schreiben, "CoolCat" → "Cool Cat".</summary>
        internal static string Speakable(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return L.J("Unbekannt", "Unknown");
            var sb = new System.Text.StringBuilder();
            char prev = ' ';
            foreach (var c in raw)
            {
                char ch = char.IsLetter(c) ? c : ' ';
                if (ch != ' ' && char.IsUpper(ch) && char.IsLower(prev)) sb.Append(' ');
                sb.Append(ch);
                prev = ch;
            }
            var words = sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => w.Length > 3 && w.All(char.IsUpper) ? char.ToUpper(w[0]) + w.Substring(1).ToLowerInvariant() : w)
                .Take(3).ToList();
            var r = string.Join(" ", words);
            if (r.Length > 24) r = r.Substring(0, 24);
            return r.Length > 0 ? r : L.J("Unbekannt", "Unknown");
        }

        /// <summary>So spricht mein Jarvis mich an.</summary>
        internal static string OwnAddress(PlayerControllerB me)
        {
            if (Jarvis.CfgAddress.Value != Jarvis.Address.Rufname) return AddressWord;
            var n = Rufname();
            return n.Length > 0 ? n : Speakable(me != null ? me.playerUsername : ""); // 0.48: vorlesbar statt roher Steam-Name
        }

        internal static string SpokenName(PlayerControllerB p)
        {
            if (p == null) return "";
            if (p == JarvisBehaviour.Local) return OwnAddress(p);
            var local = Mates.LocalName(p);          // 0.23: eigener Name aus „Modify Flow“ (nur auf diesem PC)
            if (local != null) return local;
            return Nicks.TryGetValue(p.actualClientId, out var n) && !string.IsNullOrWhiteSpace(n) && n != "Sör" && n != "Mäm" && n != "Sir" && n != "Ma'am" ? n : Speakable(p.playerUsername);
        }

        internal static IEnumerable<PlayerControllerB> Players()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || sor.allPlayerScripts == null) yield break;
            foreach (var p in sor.allPlayerScripts)
                if (p != null && (p.isPlayerControlled || p.isPlayerDead) && sor.ClientPlayerList.ContainsKey(p.actualClientId)) yield return p;
        }

        internal static IEnumerable<PlayerControllerB> Others(PlayerControllerB me) => Players().Where(p => p != me);

        private static Dictionary<string, List<string>> ParseAliases()
        {
            var d = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (Jarvis.CfgAliases.Value ?? "").Split(';'))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                var list = kv[1].Split(',').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToList();
                if (kv[0].Trim().Length > 0) d[kv[0].Trim()] = list;
            }
            return d;
        }

        private static IEnumerable<string> Tokens(string s) =>
            (s ?? "").ToLowerInvariant().Split(new[] { ' ', '_', '-', '.', '|' }, StringSplitOptions.RemoveEmptyEntries).Where(t => t.All(char.IsLetter));

        internal static List<string> WordsFor(PlayerControllerB p, Dictionary<string, List<string>> aliases)
        {
            var list = new List<string>();
            var nick = SpokenName(p);
            list.AddRange(Tokens(nick));
            list.AddRange(Tokens(p.playerUsername));
            if (Nicks.TryGetValue(p.actualClientId, out var rn)) list.AddRange(Tokens(rn)); // Rufname bleibt zusätzlich gültig
            if (aliases.TryGetValue(nick, out var a)) list.AddRange(a);
            if (aliases.TryGetValue(p.playerUsername ?? "", out var b)) list.AddRange(b);
            // 0.48: Namen, die Vosk nicht kennt, bekommen ähnlich klingende Ersatzwörter
            foreach (var t in list.ToList()) list.AddRange(SoundAlike.For(t));
            return list.Distinct().ToList();
        }

        internal static IEnumerable<string> AllSpokenWords()
        {
            var me = JarvisBehaviour.Local;
            var al = ParseAliases();
            foreach (var p in Others(me)) foreach (var w in WordsFor(p, al)) yield return w;
        }

        internal static PlayerControllerB Find(List<string> words, PlayerControllerB me)
        {
            var al = ParseAliases();
            foreach (var p in Others(me))
                if (WordsFor(p, al).Any(words.Contains)) return p;
            return null;
        }

        internal static void Tick()
        {
            var me = JarvisBehaviour.Local;
            var nm = NetworkManager.Singleton;
            if (me == null || nm == null || !nm.IsConnectedClient && !nm.IsServer) { sentNick = null; return; }
            var nick = OwnNick(me);
            if (nick == sentNick && sentFor == nm.LocalClientId) return;
            sentNick = nick;
            sentFor = nm.LocalClientId;
            JarvisNet.SendNick(nick);
        }

        internal static void Reset() { Nicks.Clear(); sentNick = null; sentFor = ulong.MaxValue; }
    }

    // ---------- Schiffsverbindung ----------
    internal static class Tracker
    {
        private static readonly Dictionary<ulong, float> lastSeen = new Dictionary<ulong, float>();

        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            bool orbit = Commands.InOrbit;
            foreach (var p in Names.Players())
            {
                if (p.isPlayerDead) continue; // Tote melden sich nicht mehr, ihr letzter Kontakt altert
                if (orbit || Ship.NearShip(p)) lastSeen[p.actualClientId] = now; // 0.24: Schiffsnähe wie beim Bestellen
            }
        }

        private static string Genitive(string n) => L.J("Die KI von ", "The AI of ") + n;

        private static int? Minutes(PlayerControllerB p, out bool now)
        {
            now = false;
            if (!lastSeen.TryGetValue(p.actualClientId, out var t)) return null;
            float age = Time.realtimeSinceStartup - t;
            if (age < 5f && !p.isPlayerDead) { now = true; return 0; }
            return Mathf.FloorToInt(age / 60f);
        }

        internal static string Describe(PlayerControllerB p)
        {
            var n = Genitive(Names.SpokenName(p));
            var m = Minutes(p, out bool now);
            if (m == null) return L.J($"{n} war heute noch nicht mit dem Schiff verbunden.", $"{n} hasn't been connected to the ship today.");
            if (now) return L.J($"{n} ist mit dem Schiff verbunden.", $"{n} is connected to the ship.");
            if (m.Value < 1) return L.J($"{n} war vor weniger als einer Minute das letzte Mal mit dem Schiff verbunden.", $"{n} was last connected to the ship less than a minute ago.");
            return m.Value == 1 ? L.J($"{n} war vor einer Minute das letzte Mal mit dem Schiff verbunden.", $"{n} was last connected to the ship a minute ago.")
                                : L.J($"{n} war vor {m.Value} Minuten das letzte Mal mit dem Schiff verbunden.", $"{n} was last connected to the ship {m.Value} minutes ago.");
        }

        internal static string Short(PlayerControllerB p)
        {
            var n = Names.SpokenName(p);
            var m = Minutes(p, out bool now);
            if (m == null) return L.J($"{n} heute noch nie", $"{n} never today");
            if (now) return $"{n} verbunden";
            return m.Value < 1 ? L.J($"{n} gerade eben", $"{n} just now") : m.Value == 1 ? L.J($"{n} vor einer Minute", $"{n} a minute ago") : L.J($"{n} vor {m.Value} Minuten", $"{n} {m.Value} minutes ago");
        }

        internal static void Reset() => lastSeen.Clear();
    }

    // ---------- Warnungen ----------
    internal static class Warnings
    {
        internal static bool Muted;
        private static bool health, weight, late, veryLate, quota, wasOrbit = true;
        private static readonly HashSet<int> lowBattery = new HashSet<int>();
        private static float nextQuotaCheck;
        private static float saleAt = -1f; // 0.29: Sale von allein ansagen (Zufall pro Landung)
        // 0.34: Jagd-Auftrag nach der Landung (vor dem Sale), Erinnerung um 15 Uhr, Laserpointer-Frage
        private static float landAt = -1f, lootAt = -1f; // 0.51: gebündelte Landungs-Ansage / Beute beim Abheben (nur Host)
        private static bool huntReminded, laserSaid;
        private static float maskSince = -1f; private static bool maskSaid; // 0.35: besessene Maske
        private static readonly HashSet<int> jesterWarned = new HashSet<int>(); // 0.36: Jester kurz vor dem Aufspringen

        private static string HuntLine()
        {
            var h = Gameplay.Ideas.HuntBridge.Hidden ? L.J("ein geheimes Ziel", "a secret target") : L.J("Jagt ", "Hunt ") + Gameplay.Ideas.HuntBridge.CurrentSay;
            var lvl = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevel : null;
            if (lvl == null) return L.J($"Euer Auftrag heute: {h}.", $"Your contract today: {h}.");
            var risk = (lvl.riskLevel ?? "").Trim().Replace("+", " plus");
            if (!LethalFlow.Modules.Ship.AntennaWeather.Known)   // 0.77.9: ohne Antenne kein Wetter
            {
                var s0 = L.J($"Euer Auftrag heute: {h}.", $"Your contract today: {h}.");
                return risk.Length > 0 ? s0 + L.J($" Gefahrenstufe {risk}.", $" Hazard level {risk}.") : s0;
            }
            var s = L.J($"Euer Auftrag heute: {h}. Wetter: {Commands.WeatherWord(lvl.currentWeather)}{Gameplay.LateGame.WeatherBonus.Spoken(lvl.currentWeather)}.", $"Your contract today: {h}. Weather: {Commands.WeatherWord(lvl.currentWeather)}{Gameplay.LateGame.WeatherBonus.Spoken(lvl.currentWeather)}.");
            return risk.Length > 0 ? s + L.J($" Gefahrenstufe {risk}.", $" Hazard level {risk}.") : s;
        }

        // 0.36: Ein Jester kurbelt und springt in ein paar Sekunden auf -> einmal pro Kurbel-Runde vage warnen.
        private static bool JesterSoon()
        {
            var rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return false;
            bool say = false;
            foreach (var e in rm.SpawnedEnemies)
            {
                if (!(e is JesterAI je) || je == null) continue;
                int id = je.GetInstanceID();
                if (je.isEnemyDead || je.currentBehaviourStateIndex != 1) { jesterWarned.Remove(id); continue; }
                if (je.popUpTimer <= 7f && je.popUpTimer > 0f && jesterWarned.Add(id)) say = true;
            }
            return say;
        }

        internal static void Tick(JarvisBehaviour j)
        {
            var me = JarvisBehaviour.Local;
            bool orbit = Commands.InOrbit;
            bool host = ShipPa.IsHost;
            if (orbit && !wasOrbit)
            {
                Gameplay.Ideas.HuntBridge.Fresh = false; late = veryLate = quota = false; Muted = false; saleAt = -1f; landAt = -1f; maskSaid = false; maskSince = -1f; Gameplay.Ideas.PossessedMasks.Jarvis_Possessed = false; jesterWarned.Clear();
                ShipPa.ClearPending();
                lootAt = host ? Time.unscaledTime + 4f : -1f; // 0.51: Beute-Ansage beim Abheben (Schiffslautsprecher)
            }
            if (!orbit && wasOrbit && host)
            {
                // 0.51: nur der Host plant die Landungs-Ansage, sie kommt gebündelt über den Schiffslautsprecher
                saleAt = (Gameplay.Info.SaleTip.JarvisTakesOver || UnityEngine.Random.value * 100f < Jarvis.CfgSaleChance.Value) ? 1f : -1f; // 0.45: ohne Fenster immer
                landAt = Time.unscaledTime + (Gameplay.Ideas.HuntBridge.Active ? 25f : 8f);
                huntReminded = false;
                lootAt = -1f;
            }
            wasOrbit = orbit;
            if (host) { HostTick(orbit); MaskJarvis.HostTick(); }
            if (Muted || me == null || me.isPlayerDead) return;
            if (World.DogNear(me)) return; // 0.20.2: Hund in der Nähe → Jarvis meldet sich nicht von selbst
            if (ShipPa.TickPending(j, me)) return; // 0.51: vom Host für alle ausgelöste Warnungen

            if (Gameplay.Ideas.PossessedMasks.Active && !maskSaid)
            {
                bool has = me.ItemSlots.Any(Gameplay.Ideas.PossessedMasks.IsHaunted);
                if (!has) maskSince = -1f;
                else if (maskSince < 0f) maskSince = Time.unscaledTime;
                else if (Time.unscaledTime - maskSince > 40f || (Gameplay.Ideas.PossessedMasks.Jarvis_Possessed && Time.unscaledTime - maskSince > 5f))
                {
                    maskSaid = true;
                    j.Warn(L.J("Du klingst anders als sonst.", "You sound different than usual."));
                    return;
                }
            }

            if (JesterSoon() && Commands.Lock("JAR-7") == null) { j.Warn(L.J("Da drin wird es gleich laut.", "It's about to get loud in there.")); return; }   // 0.69 Gefahrensinn
            if (Extras.Tick(j, me)) return; // 0.59: Tür offen, Apparat, Gewitter, Geister-Mädchen, Flüstern

            if (!laserSaid && Gameplay.Ideas.LaserMines.Active && Link.Items(me).Any(Gameplay.Ideas.LaserMines.IsLaser))
            {
                laserSaid = true;
                j.Warn(L.J("Was passiert eigentlich, wenn wir damit auf eine Mine leuchten?", "What actually happens if we point this at a mine?"));
                return;
            }

            bool diag = Commands.Lock("JAR-2") == null;   // 0.69 Selbstdiagnose: Warnungen Leben/Gewicht
            if (diag && !health && (Skills.ThickSkin.Percent(me) < 30 || me.criticallyInjured || me.bleedingHeavily)) { health = true; j.Warn(L.J("Achtung, du bist schwer verletzt.", "Careful, you are badly hurt.")); return; }
            if (health && Skills.ThickSkin.Percent(me) >= 50 && !me.criticallyInjured) health = false;
            if (World.Tick(j, me)) return;

            if (Commands.Lock("JAR-3") == null)   // 0.69 Akku-Check
            foreach (var i in Link.Items(me))
            {
                if (i == null || i.itemProperties == null || !i.itemProperties.requiresBattery || i.insertedBattery == null) continue;
                int id = i.GetInstanceID();
                float c = i.insertedBattery.charge;
                if (c > 0f && c < 0.15f && lowBattery.Add(id)) { j.Warn(L.J($"{Commands.ItemName(i.itemProperties.itemName)} macht's nicht mehr lange.", $"{Commands.ItemName(i.itemProperties.itemName)} won't last much longer.")); return; }
                if (c > 0.5f) lowBattery.Remove(id);
            }

            int lb = Commands.Weight(me);
            if (diag && !weight && lb > 100) { weight = true; j.Warn(L.J("Du schleppst dich kaputt.", "You're carrying yourself to death.")); return; }
            if (weight && lb < 80) weight = false;

            if (!orbit)
            {
                int m = Commands.ClockMinutes();
                if (!late && m >= 22 * 60 && (!me.isInsideFactory || m >= 22 * 60 + 30))
                {
                    late = true;
                    j.Warn(me.isInsideFactory ? L.J("Ich hab das Gefühl, wir sollten gehen.", "I have a feeling we should go.") : L.J("Es ist 22 Uhr, Zeit für den Rückweg.", "It's 10 PM, time to head back."));
                    return;
                }
            }
        }

        // 0.51: Alles, was alle gleichzeitig betrifft, entscheidet nur der Host (auch wenn er selbst tot ist)
        private static void HostTick(bool orbit)
        {
            float now = Time.unscaledTime;
            if (lootAt > 0f && now >= lootAt)
            {
                lootAt = -1f;
                var xmas = Commands.ShipScrap() > 0 ? Winter.WinterLook.TakeoffLine() : null;
                ShipPa.Announce(ShipPa.LootLine() + (xmas != null ? " " + xmas : ""));
            }
            if (landAt > 0f && (Gameplay.Ideas.HuntBridge.Fresh || now >= landAt))
            {
                landAt = -1f;
                var parts = new List<string>();
                if (Gameplay.Ideas.HuntBridge.Fresh)
                {
                    Gameplay.Ideas.HuntBridge.Fresh = false;
                    if (Gameplay.Ideas.HuntBridge.Current != null && !Gameplay.Ideas.HuntBridge.Done) parts.Add(HuntLine()); // Wetter + Gefahrenstufe stecken mit drin
                }
                if (parts.Count == 0)
                {
                    var lv = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevel : null;
                    var bonus = lv != null && LethalFlow.Modules.Ship.AntennaWeather.Known ? Gameplay.LateGame.WeatherBonus.Spoken(lv.currentWeather) : "";
                    if (bonus.Length > 0) parts.Add(L.J($"Wetter: {Commands.WeatherWord(lv.currentWeather)}{bonus}.", $"Weather: {Commands.WeatherWord(lv.currentWeather)}{bonus}."));
                }
                if (saleAt > 0f && World.HasSales()) parts.Add((parts.Count > 0 ? L.J("Übrigens, heute gibt's Angebote. ", "By the way, there are deals today. ") : L.J("Heute gibt's Angebote. ", "There are deals today. ")) + World.Sales());
                saleAt = -1f;
                var xmas = Winter.WinterLook.LandLine();
                if (xmas != null) parts.Add(xmas);
                if (parts.Count > 0) ShipPa.Announce(string.Join(" ", parts));
            }
            if (orbit) return;
            int m = Commands.ClockMinutes();
            if (!huntReminded && m >= 15 * 60 && Gameplay.Ideas.HuntBridge.Current != null && !Gameplay.Ideas.HuntBridge.Done)
            {
                huntReminded = true;
                ShipPa.WarnAll(ShipPa.Normal, Gameplay.Ideas.HuntBridge.Hidden ? L.J("Denkt an euer geheimes Ziel.", "Remember your secret target.") : L.J($"Denkt an euren Auftrag: Jagt {Gameplay.Ideas.HuntBridge.Current}.", $"Remember your contract: hunt {Gameplay.Ideas.HuntBridge.CurrentSay}."));
            }
            if (!veryLate && m >= 23 * 60 + 30) { veryLate = true; ShipPa.WarnAll(ShipPa.Normal, L.J("Das Schiff fliegt bald!", "The ship is leaving soon!")); }
            if (!quota && now >= nextQuotaCheck)
            {
                nextQuotaCheck = now + 5f;
                var t = TimeOfDay.Instance;
                if (t != null && t.quotaFulfilled < t.profitQuota && t.quotaFulfilled + Commands.ShipScrap() >= t.profitQuota)
                { quota = true; ShipPa.WarnAll(ShipPa.NeedsLink, L.J("Mit der Beute im Schiff ist die Quote voll!", "With the loot in the ship the quota is met!") + (Winter.WinterLook.QuotaLine() is string q ? " " + q : "")); }
            }
        }
    }

    // ---------- Netzwerk ----------
    internal static class JarvisNet
    {
        private const ulong All = ulong.MaxValue;
        internal static string LastIncoming; // 0.48: "Nachricht erneut" 
        private static float lastSend = -10f;
        private static readonly Dictionary<ulong, float> hostLast = new Dictionary<ulong, float>();

        internal static void Install()
        {
            Messages.OnHost("jarvis.nick", (sender, r) =>
            {
                r.ReadValueSafe(out string nick);
                Names.Nicks[sender] = Clean(nick);
                BroadcastNicks();
            });
            Messages.On("jarvis.nicks", r =>
            {
                r.ReadValueSafe(out int count);
                Names.Nicks.Clear();
                for (int i = 0; i < count && i < 64; i++)
                {
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out string nick);
                    Names.Nicks[id] = Clean(nick);
                }
            });
            // 0.19: Nachrichten als Text (nur Wörter, die Jarvis kennt), erscheinen beim Empfänger im Chat und werden vorgelesen
            Messages.OnHost("jarvis.msgt", (sender, r) =>
            {
                r.ReadValueSafe(out ulong target);
                r.ReadValueSafe(out string text);
                if (hostLast.TryGetValue(sender, out var t) && Time.unscaledTime - t < 2.5f) return; // Spam-Schutz
                hostLast[sender] = Time.unscaledTime;
                Deliver(sender, target, MsgClip(text));
            });
            Messages.On("jarvis.msgtd", r =>
            {
                r.ReadValueSafe(out ulong from);
                r.ReadValueSafe(out string text);
                Receive(from, MsgClip(text));
            });
            Messages.OnHost("jarvis.say", (sender, r) =>
            {
                r.ReadValueSafe(out string text);
                DeliverSay(sender, Clip(text));
            });
            Messages.On("jarvis.sayd", r =>
            {
                r.ReadValueSafe(out ulong from);
                r.ReadValueSafe(out string text);
                ReceiveSay(from, Clip(text));
            });
            Messages.OnReset += () => { Names.Reset(); Tracker.Reset(); hostLast.Clear(); };
        }

        private static string Clip(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 220 ? s.Substring(0, 220) : s;
        }

        // ---------- Andere hören meinen Jarvis ----------
        private static bool ShareAllowed => HostSync.GetBool("jarvis.share");

        internal static void ShareSay(string text)
        {
            if (!Jarvis.CfgShare.Value || !ShareAllowed) return;
            var me = JarvisBehaviour.Local;
            var nm = NetworkManager.Singleton;
            if (me == null || me.isPlayerDead || nm == null || string.IsNullOrWhiteSpace(text)) return;
            if (!Names.Others(me).Any()) return; // niemand da (0.55.1: auch Tote hören zu, deshalb nicht nur Lebende zählen)
            text = Clip(text);
            if (nm.IsServer) DeliverSay(nm.LocalClientId, text);
            else Messages.SendToHost("jarvis.say", 16 + text.Length * 4, w => w.WriteValueSafe(text));
        }

        private static void DeliverSay(ulong from, string text)
        {
            MaskJarvis.Remember(from, text); // 0.54: Echo für Masken
            var nm = NetworkManager.Singleton;
            if (nm == null || !ShareAllowed || text.Length == 0) return;
            foreach (var id in nm.ConnectedClientsIds.ToList())
            {
                if (id == from) continue;
                if (id == NetworkManager.ServerClientId) ReceiveSay(from, text);
                else Messages.SendToClient(id, "jarvis.sayd", 24 + text.Length * 4, w => { w.WriteValueSafe(from); w.WriteValueSafe(text); });
            }
        }

        private static void ReceiveSay(ulong from, string text)
        {
            if (!Jarvis.CfgHearOthers.Value || text.Length == 0) return;
            var me = JarvisBehaviour.Local;
            if (me == null) return;
            var sp = Names.Players().FirstOrDefault(p => p.actualClientId == from);
            if (sp == null || sp == me || sp.isPlayerDead) return;
            // 0.55.1: Tote hören über die Zuschauer-Kamera mit (vorher: tot = nichts)
            var sor = StartOfRound.Instance;
            Vector3 ear = me.isPlayerDead && sor != null && sor.spectateCamera != null ? sor.spectateCamera.transform.position : me.transform.position;
            if (Vector3.Distance(sp.transform.position, ear) > 30f) return; // zu weit weg, nicht erst erzeugen
            JarvisBehaviour.Instance?.SayAt(sp, text);
        }

        private static string Clean(string s)
        {
            s = (s ?? "").Trim();
            return s.Length > 24 ? s.Substring(0, 24) : s;
        }

        internal static void SendNick(string nick)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            nick = Clean(nick);
            if (nm.IsServer)
            {
                Names.Nicks[NetworkManager.ServerClientId] = nick;
                BroadcastNicks();
            }
            else Messages.SendToHost("jarvis.nick", 8 + nick.Length * 4, w => w.WriteValueSafe(nick));
        }

        private static void BroadcastNicks()
        {
            int size = 8;
            foreach (var kv in Names.Nicks) size += 12 + kv.Value.Length * 4;
            var snapshot = Names.Nicks.ToList();
            Messages.SendToClients("jarvis.nicks", size, w =>
            {
                w.WriteValueSafe(snapshot.Count);
                foreach (var kv in snapshot) { w.WriteValueSafe(kv.Key); w.WriteValueSafe(kv.Value); }
            });
        }

        /// <summary>0.24: Senden/Empfangen nach Walkie-Regel (Schiffsnähe oder eingeschaltetes Walkie), siehe ShipLog.cs.</summary>
        internal static bool CanRadio(PlayerControllerB me) => Link.Has(me);

        private static string MsgClip(string s)
        {
            s = (s ?? "").Replace("<", "").Replace(">", "").Trim();
            return s.Length > 120 ? s.Substring(0, 120) : s;
        }

        /// <summary>Nachricht abschicken. target null = an alle.</summary>
        internal static bool Send(PlayerControllerB target, string text)
        {
            text = MsgClip(text);
            if (text.Length == 0) return false;
            var me = JarvisBehaviour.Local;
            if (target != null && target == me) { Chat.Add(text, L.J($"Notiz ({Jarvis.Name})", $"Note ({Jarvis.Name})")); return true; } // 0.24: Nachricht an mich selbst (0.64.1: ohne Sperre)
            if (Time.unscaledTime - lastSend < 3f) return false;
            lastSend = Time.unscaledTime;
            var nm = NetworkManager.Singleton;
            if (nm == null) return false;
            ulong to = target == null ? All : target.actualClientId;
            if (nm.IsServer) Deliver(nm.LocalClientId, to, text);
            else Messages.SendToHost("jarvis.msgt", 24 + text.Length * 4, w => { w.WriteValueSafe(to); w.WriteValueSafe(text); });
            Chat.Add(target == null ? L.J("An alle: ", "To everyone: ") + text : L.J($"An {Mates.Display(target)}: ", $"To {Mates.Display(target)}: ") + text, Jarvis.Name);
            return true;
        }

        private static void Deliver(ulong from, ulong to, string text)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || text.Length == 0) return;
            foreach (var id in nm.ConnectedClientsIds.ToList())
            {
                if (id == from) continue;
                if (to != All && id != to) continue;
                if (id == NetworkManager.ServerClientId) Receive(from, text);
                else Messages.SendToClient(id, "jarvis.msgtd", 24 + text.Length * 4, w => { w.WriteValueSafe(from); w.WriteValueSafe(text); });
            }
        }

        private static void Receive(ulong from, string text)
        {
            var me = JarvisBehaviour.Local;
            if (me == null || text.Length == 0) return;
            if (me.isPlayerDead) return;
            if (!Link.Has(me)) { LethalFlowPlugin.Log.LogInfo("[Jarvis] Nachricht wartet (kein Walkie an und nicht am Schiff)."); Link.Hold(() => Receive(from, text)); return; }
            var sender = Names.Players().FirstOrDefault(p => p.actualClientId == from);
            var name = sender != null ? Names.SpokenName(sender) : L.J("jemandem", "someone");
            Chat.Add(text, (sender != null ? Mates.Display(sender) : "?") + " (Jarvis)");
            LastIncoming = L.J($"Nachricht von {name}: {text}", $"Message from {name}: {text}");
            JarvisBehaviour.Instance?.Incoming(LastIncoming);
        }
    }

    /// <summary>Zeile in den Spiel-Chat (nur lokal). HUDManager.AddChatMessage ist privat.</summary>
    internal static class Chat
    {
        private static System.Reflection.MethodInfo add;
        internal static void Add(string text, string from)
        {
            try
            {
                var hud = HUDManager.Instance;
                if (hud == null) return;
                if (add == null) add = HarmonyLib.AccessTools.Method(typeof(HUDManager), "AddChatMessage");
                add?.Invoke(hud, new object[] { text, from, -1, false });
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("[Jarvis] Chat-Zeile fehlgeschlagen: " + e.Message); }
        }
    }
}

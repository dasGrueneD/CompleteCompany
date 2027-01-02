// 0.59 (Dokument "Jarvis – Ideen für neue Befehle", alle 20 Ideen mit "ja"):
// Nützlich: Wo ist der Ausgang / das Schiff, Was ist das wert, Nachricht über den Übersetzer (nur mit Walkie),
// Blende die Monster (Radar-Booster-Blitz, 3 Minuten Abklingzeit für die ganze Crew), Hupe (am Schiff oder mit Walkie),
// Wie lange hält die Tür (+ Warnung "Schiffstür ist wieder offen!" für alle am Schiff), Ist der Strom an (+ Warnung beim Apparat),
// Blitzwarnung bei Gewitter mit Metall, Bestiarium (nur gescannte Monster).
// Geheimnisvoll: Sind wir allein, Bist du da, Geister-Mädchen (von selbst), Wer war vor uns hier, Geschichte, Ich habe Angst,
// Was hält die Firma von uns, Flüstern (von selbst, Schalter, Standard an), Stimmung / Wie gefährlich, Countdown beim Abheben (Schalter).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Extras
    {
        internal static ConfigEntry<bool> CfgWhisper, CfgCountdown;
        private static readonly System.Random rnd = new System.Random();

        private static bool Has(List<string> w, params string[] any) => any.Any(w.Contains);

        internal static IEnumerable<string> Vocabulary() => new[]
        {
            "ausgang", "notausgang", "eingang", "haupteingang", "schiff", "wo", "weit", "richtung", "nächste", "nächster",
            "wert", "wertvoll", "kostet", "übersetzer", "übersetzen", "translator", "signal",
            "blende", "blenden", "blitz", "blitze", "flash", "booster", "betäube", "betäuben",
            "hupe", "hupen", "hup", "horn", "alarm", "hält", "halten", "lange", "energie", "schiffstür",
            "strom", "sicherung", "sicherungskasten", "stromkasten", "weißt", "über", "bestiarium",
            "allein", "alleine", "da", "angst", "fürchte", "gruselig", "firma", "denkt", "hält", "von", "geschichte", "geschichten",
            "stimmung", "gefährlich", "war", "waren", "vor", "uns", "hier",
        }.Concat(Beasts.SelectMany(b => b.words));

        internal static void Install(ConfigFile c)
        {
            CfgWhisper = c.Bind(Jarvis.Section, "Flüstern", true, "Ganz selten, wenn du allein tief im Gebäude bist, glaubt Jarvis etwas zu hören, auch wenn nichts da ist.");
            CfgCountdown = c.Bind(Jarvis.Section, "Countdown beim Abheben", true, "Lässt du Jarvis abheben, zählt er nach dem Ja über den Schiffslautsprecher \"Drei, zwei, eins.\" herunter.");
            Messages.OnHost("jarvis.flash.req", (sender, r) => { HostFlash(); });
            Messages.On("jarvis.flash", r => { flashUntil = Time.unscaledTime + FlashCooldown; });
            Messages.OnHost("jarvis.countdown.req", (sender, r) => { if (Time.unscaledTime - lastCountdown > 5f) { lastCountdown = Time.unscaledTime; ShipPa.Announce(CountdownText); } });
            Messages.OnReset += () => { flashUntil = -1f; doorOpened = false; apparatusPulled = false; };
            try
            {
                // 0.59.1: Overheat-RPC läuft beim Host nicht über SetShipDoorsOverheatLocalClient → am Öffnen selbst erkennen (Animations-Event, alle PCs)
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), "SetShipDoorsClosed"), prefix: new HarmonyMethod(typeof(Extras), nameof(DoorSet)));
                LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(LungProp), "EquipItem"), prefix: new HarmonyMethod(typeof(Extras), nameof(LungGrab)));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Extras-Patches: " + e.Message); }
        }

        // ================= Richtung =================
        private static string Bearing(PlayerControllerB me, Vector3 target)
        {
            var f = me.transform.forward; f.y = 0f;
            var d = target - me.transform.position; d.y = 0f;
            if (d.sqrMagnitude < 1f) return L.J("direkt bei dir", "right next to you");
            float a = Vector3.SignedAngle(f, d, Vector3.up);
            float x = Mathf.Abs(a);
            string side = a > 0 ? L.J("rechts", "right") : L.J("links", "left");
            if (x < 25f) return L.J("vor dir", "ahead of you");
            if (x < 65f) return L.J($"schräg {side} vor dir", $"ahead to your {side}");
            if (x < 115f) return L.J($"{side} von dir", $"to your {side}");
            if (x < 155f) return L.J($"schräg {side} hinter dir", $"behind you to your {side}");
            return L.J("hinter dir", "behind you");
        }

        private static string Meters(float m)
        {
            if (m < 15f) return L.J("ganz nah", "very close");
            int r = m < 100f ? Mathf.RoundToInt(m / 10f) * 10 : Mathf.RoundToInt(m / 50f) * 50;
            return L.J($"etwa {r} Meter", $"about {r} metres");
        }

        private static float PathLength(Vector3 from, Vector3 to)
        {
            try
            {
                var path = new NavMeshPath();
                if (NavMesh.SamplePosition(from, out var a, 3f, NavMesh.AllAreas) && NavMesh.SamplePosition(to, out var b, 3f, NavMesh.AllAreas)
                    && NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
                {
                    float sum = 0f;
                    for (int i = 1; i < path.corners.Length; i++) sum += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    return sum;
                }
            }
            catch { }
            return Vector3.Distance(from, to);
        }

        private static string Height(PlayerControllerB me, Vector3 t)
        {
            float dy = t.y - me.transform.position.y;
            if (dy > 4f) return dy > 12f ? L.J(", ein paar Stockwerke höher", ", a few floors up") : L.J(", eine Etage höher", ", one floor up");
            if (dy < -4f) return dy < -12f ? L.J(", ein paar Stockwerke tiefer", ", a few floors down") : L.J(", eine Etage tiefer", ", one floor down");
            return "";
        }

        // ---------- 1: Wo ist der Ausgang? ----------
        internal static bool WantsExit(List<string> w) =>
            Has(w, "ausgang", "notausgang", "eingang", "haupteingang") && Has(w, "wo", "welche", "welcher", "richtung", "nächste", "nächster", "weit", "finde", "zeig");

        internal static string Exit(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Wir sind im All.", "We are in space.");
            var all = Object.FindObjectsOfType<EntranceTeleport>().Where(e => e != null).ToList();
            Vector3 p = me.transform.position;
            if (me.isInsideFactory)
            {
                var exits = all.Where(e => !e.isEntranceToBuilding).Select(e => (e, d: PathLength(p, e.transform.position))).OrderBy(x => x.d).ToList();
                if (exits.Count == 0) return L.J("Ich finde keinen Ausgang. Das ist kein gutes Zeichen.", "I can't find an exit. That's not a good sign.");
                var x0 = exits[0];
                string what = x0.e.entranceId == 0 || x0.e.entranceId == Gameplay.Green.GreenBuilding.MainId ? L.J("Der Haupteingang", "The main entrance") : L.J("Ein Notausgang", "A fire exit");
                return L.J($"{what} ist {Bearing(me, x0.e.transform.position)}{Height(me, x0.e.transform.position)}, {Meters(x0.d)}.", $"{what} is {Bearing(me, x0.e.transform.position)}{Height(me, x0.e.transform.position)}, {Meters(x0.d)}.");
            }
            var ins = all.Where(e => e.isEntranceToBuilding).OrderBy(e => Vector3.Distance(p, e.transform.position)).ToList();
            if (ins.Count == 0) return L.J("Hier gibt es kein Gebäude.", "There's no building here.");
            var n = ins[0];
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Ausgang: Tür {n.entranceId} bei {n.transform.position}, Spieler bei {p}, {ins.Count} Außentüren.");
            string w2 = n.entranceId == 0 ? L.J("Der Haupteingang", "The main entrance") : L.J("Ein Notausgang", "A fire exit");
            return L.J($"Du bist draußen. {w2} ist {Bearing(me, n.transform.position)}, {Meters(Vector3.Distance(p, n.transform.position))}.", $"You are outside. {w2} is {Bearing(me, n.transform.position)}, {Meters(Vector3.Distance(p, n.transform.position))}.");
        }

        // ---------- 2: Wo ist das Schiff? ----------
        internal static bool WantsShip(List<string> w) => w.Contains("wo") && Has(w, "schiff") && !Has(w, "status", "schiffsstatus");

        internal static string ShipWhere(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            if (Commands.InOrbit) return L.J("Du stehst drin.", "You're standing in it.");
            if (me.isInHangarShipRoom) return L.J("Du bist im Schiff.", "You are in the ship.");
            if (me.isInsideFactory) return L.J("Du bist im Gebäude. Erst raus, dann sag ich dir den Weg. ", "You are in the building. Get out first, then I'll tell you the way. ") + Exit(me);
            if (sor == null || sor.elevatorTransform == null) return L.J("Ich empfange das Schiff gerade nicht.", "I'm not picking up the ship right now.");
            var t = sor.elevatorTransform.position;
            return L.J($"Das Schiff ist {Bearing(me, t)}, {Meters(Vector3.Distance(me.transform.position, t))}.", $"The ship is {Bearing(me, t)}, {Meters(Vector3.Distance(me.transform.position, t))}.");
        }

        // ---------- 3: Was ist das wert? ----------
        internal static bool WantsValue(List<string> w) => Has(w, "wert", "wertvoll") && !Has(w, "credits", "quote", "beute", "schiff");

        internal static string Value(PlayerControllerB me)
        {
            var h = me.currentlyHeldObjectServer;
            if (h == null || h.itemProperties == null) return L.J("Du hältst nichts in der Hand.", "You aren't holding anything.");
            string name = Commands.ItemName(h.itemProperties.itemName);
            if (!h.itemProperties.isScrap) return L.J($"{name} ist Ausrüstung. Die Firma kauft so etwas nicht zurück.", $"{name} is equipment. The Company doesn't buy that back.");
            if (h.scrapValue <= 0) return L.J($"{name} ist nichts wert.", $"{name} is worth nothing.");
            if (h.scrapValue >= 100) return L.J($"{name} ist etwa {h.scrapValue} Credits wert. Nicht fallen lassen.", $"{name} is worth about {h.scrapValue} credits. Don't drop it.");
            return L.J($"{name} ist etwa {h.scrapValue} Credits wert.", $"{name} is worth about {h.scrapValue} credits.");
        }

        // ---------- 4: Nachricht über den Übersetzer (nur mit Walkie) ----------
        internal static bool WantsTranslator(List<string> w) => Has(w, "übersetzer", "übersetzen", "translator");

        internal static string Translator(List<string> w, PlayerControllerB me)
        {
            if (Object.FindObjectOfType<SignalTranslator>() == null) return L.J("Wir haben keinen Signal-Übersetzer. Den gibt es im Shop.", "We don't have a signal translator. You can get one in the shop.");
            if (!Link.Walkie(me)) return Facility.WalkieHint(me) ?? L.J("Dafür brauche ich eine Verbindung zum Schiff.", "I need a connection to the ship for that.");
            if (translating) return L.J("Der Übersetzer sendet noch.", "The translator is still transmitting.");
            var rest = w.SkipWhile(x => x != "übersetzer" && x != "übersetzen" && x != "translator").Skip(1)
                .Where(x => x != Jarvis.Hotword && x != "dass" && x != "mit").ToList();
            if (rest.Count > 0 && !(rest.Count == 1 && rest[0] == "senden")) return Translate(rest);
            Dialog.AskDictation(a => a.Count == 0 ? null : Translate(a));
            return L.J("Was soll ich übersetzen?", "What should I translate?");
        }

        private static bool translating;

        private static string Translate(List<string> words)
        {
            var parts = Chunks(words.Where(x => x != Jarvis.Hotword).Select(Clean).Where(x => x.Length > 0).ToList());
            if (parts.Count == 0) return L.J("Das habe ich nicht verstanden.", "I didn't understand that.");
            var j = JarvisBehaviour.Instance;
            if (j == null) return L.J("Das geht gerade nicht.", "That's not possible right now.");
            j.StartCoroutine(SendParts(parts));
            return parts.Count == 1 ? L.J("Ich sende es über den Übersetzer.", "I'll send it via the translator.") : L.J($"Ich sende es in {World.Num(parts.Count)} Teilen über den Übersetzer.", $"I'll send it via the translator in {World.Num(parts.Count)} parts.");
        }

        private static string Clean(string s) =>
            new string((s ?? "").ToUpperInvariant().Replace("Ä", "AE").Replace("Ö", "OE").Replace("Ü", "UE").Replace("ß", "SS").Where(ch => ch >= 'A' && ch <= 'Z').ToArray());

        // Der Übersetzer zeigt höchstens 10 Zeichen auf einmal → wortweise in bis zu drei Teile packen
        private static List<string> Chunks(List<string> words)
        {
            var list = new List<string>();
            string cur = "";
            foreach (var x0 in words)
            {
                var x = x0.Length > 10 ? x0.Substring(0, 10) : x0;
                if (cur.Length == 0) cur = x;
                else if (cur.Length + 1 + x.Length <= 10) cur += " " + x;
                else { list.Add(cur); cur = x; }
                if (list.Count >= 3) break;
            }
            if (cur.Length > 0 && list.Count < 3) list.Add(cur);
            return list;
        }

        private static IEnumerator SendParts(List<string> parts)
        {
            translating = true;
            for (int i = 0; i < parts.Count; i++)
            {
                var st = Object.FindObjectOfType<SignalTranslator>();
                if (st == null || HUDManager.Instance == null) break;
                float wait = 8.3f - (Time.realtimeSinceStartup - st.timeLastUsingSignalTranslator);
                if (wait > 0f) yield return new WaitForSecondsRealtime(wait);
                st.timeLastUsingSignalTranslator = Time.realtimeSinceStartup;
                HUDManager.Instance.UseSignalTranslatorServerRpc(parts[i]);
                LethalFlowPlugin.Log.LogInfo("[Jarvis] Übersetzer: " + parts[i]);
                if (i < parts.Count - 1) yield return new WaitForSecondsRealtime(1f);
            }
            translating = false;
        }

        // ---------- 5: Blende die Monster (Radar-Booster, 3 Minuten für die ganze Crew) ----------
        private const float FlashCooldown = 180f;
        private static float flashUntil = -1f;

        internal static bool WantsFlash(List<string> w) => Has(w, "blende", "blenden", "betäube", "betäuben", "flash") || (Has(w, "blitz", "blitze") && Has(w, "monster", "booster", "radar", "die", "los"));

        internal static string Flash(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Wir sind im All.", "We are in space.");
            if (!(Link.AtShip(me) || Link.Walkie(me))) return Commands.NoLinkHint(me);
            float left = flashUntil - Time.unscaledTime;
            if (left > 0f) return left > 60f ? L.J($"Der Blitz lädt noch, etwa {Mathf.CeilToInt(left / 60f)} Minuten.", $"The flash is still charging, about {Mathf.CeilToInt(left / 60f)} minutes.") : L.J($"Der Blitz lädt noch, etwa {Mathf.CeilToInt(left / 10f) * 10} Sekunden.", $"The flash is still charging, about {Mathf.CeilToInt(left / 10f) * 10} seconds.");
            var p = me.transform.position;
            float range = Facility.CfgRange != null ? Mathf.Clamp(HostSync.Get("jarvis.coderange"), 3f, 50f) : 15f;
            var b = Object.FindObjectsOfType<RadarBoosterItem>().Where(x => x != null && x.radarEnabled && !x.isHeld && Vector3.Distance(x.transform.position, p) <= range)
                .OrderBy(x => Vector3.Distance(x.transform.position, p)).FirstOrDefault();
            if (b == null) return L.J("Hier ist kein eingeschalteter Radar-Booster in der Nähe.", "There's no switched-on radar booster nearby.");
            b.FlashAndSync();
            flashUntil = Time.unscaledTime + FlashCooldown;
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
            {
                if (nm.IsServer) HostFlash();
                else Messages.SendToHost("jarvis.flash.req", 8, wr => { });
            }
            LethalFlowPlugin.Log.LogInfo("[Jarvis] Radar-Booster blitzt.");
            return L.J("Augen zu!", "Close your eyes!");
        }

        private static void HostFlash()
        {
            flashUntil = Time.unscaledTime + FlashCooldown;
            Messages.SendToClients("jarvis.flash", 8, wr => { });
        }

        // ---------- 6: Hupe (am Schiff oder überall mit Walkie) ----------
        internal static bool WantsHorn(List<string> w) => Has(w, "hupe", "hupen", "hup", "horn") || (w.Contains("alarm") && !w.Contains("aus"));

        internal static string Horn(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Hier oben hört dich niemand.", "Nobody hears you up here.");
            if (!HostSync.GetBool("jarvis.ship")) return L.J("Der Host hat Schiffsbefehle für Jarvis abgeschaltet.", "The host has disabled ship commands for Jarvis.");
            if (!(Link.AtShip(me) || Link.Walkie(me))) return Commands.NoLinkHint(me);
            var cord = Object.FindObjectOfType<ShipAlarmCord>();
            var sor = StartOfRound.Instance;
            if (cord == null || sor == null) return L.J("Wir haben keine Hupe. Die gibt es im Shop.", "We don't have a horn. You can get one in the shop.");
            try { if (sor.unlockablesList.unlockables[cord.unlockableID].inStorage) return L.J("Die Hupe ist eingelagert.", "The horn is in storage."); } catch { }
            if (cord.otherClientHoldingCord || cord.hornBlaring) return L.J("Die Hupe läuft schon.", "The horn is already blaring.");
            var j = JarvisBehaviour.Instance;
            if (j == null) return L.J("Das geht gerade nicht.", "That's not possible right now.");
            j.StartCoroutine(HoldHorn(cord, 1.5f)); // 0.59.1: klingt danach noch ca. 3 s aus
            return "";
        }

        private static IEnumerator HoldHorn(ShipAlarmCord cord, float seconds)
        {
            float end = Time.unscaledTime + seconds;
            while (cord != null && Time.unscaledTime < end)
            {
                cord.HoldCordDown();
                yield return null;
            }
        }

        // ---------- 7: Wie lange hält die Tür? + Warnung, wenn sie von selbst aufgeht ----------
        internal static bool WantsDoorTime(List<string> w) => Has(w, "tür", "türen", "schiffstür", "tor") && Has(w, "hält", "halten", "lange", "energie");

        internal static string DoorTime(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            if (Commands.InOrbit) return L.J("Im All bleibt die Tür zu.", "In space the door stays closed.");
            if (!(Link.AtShip(me) || Link.Walkie(me))) return Commands.NoLinkHint(me);
            var d = Object.FindObjectOfType<HangarShipDoor>();
            if (sor == null || d == null) return L.J("Ich erreiche die Tür nicht.", "I can't reach the door.");
            if (!sor.hangarDoorsClosed) return d.overheated ? L.J("Die Tür ist überhitzt und offen. Sie muss erst abkühlen.", "The door is overheated and open. It has to cool down first.") : L.J("Die Schiffstür ist offen.", "The ship door is open.");
            int s = Mathf.CeilToInt(d.doorPower * d.doorPowerDuration);
            if (s <= 3) return L.J("Die Tür gibt gleich nach!", "The door is about to give way!");
            return L.J($"Die Tür hält noch etwa {s} Sekunden.", $"The door holds for about {s} more seconds.");
        }

        private static bool doorOpened;
        public static void DoorSet(StartOfRound __instance, bool closed)
        {
            if (closed || __instance == null || !__instance.hangarDoorsClosed || !__instance.shipHasLanded || __instance.inShipPhase) return;
            var d = Object.FindObjectOfType<HangarShipDoor>();
            if (d != null && (d.doorPower <= 0.05f || d.overheated)) doorOpened = true; // Strom alle = von selbst aufgegangen
        }

        // ---------- 8: Ist der Strom an? + Apparat gezogen ----------
        internal static bool WantsPower(List<string> w) => Has(w, "strom", "sicherung", "sicherungskasten", "stromkasten");

        internal static string Power(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Das Schiff hat Strom.", "The ship has power.");
            var rm = RoundManager.Instance;
            if (rm == null) return L.J("Ich weiß es nicht.", "I don't know.");
            if (rm.powerOffPermanently) return L.J("Der Strom ist weg, und er kommt nicht wieder.", "The power is gone, and it's not coming back.");
            var box = Object.FindObjectOfType<BreakerBox>();
            if (box == null) return L.J("Hier gibt es keinen Sicherungskasten. Ich nehme an, das Licht bleibt.", "There's no breaker box here. I assume the lights stay on.");
            if (!box.isPowerOn) return L.J("Der Strom im Gebäude ist aus. Irgendwo ist ein Sicherungskasten.", "The power in the building is off. There's a breaker box somewhere.");
            return L.J("Der Strom ist an. Noch.", "The power is on. For now.");
        }

        private static bool apparatusPulled;
        public static void LungGrab(LungProp __instance) { if (__instance != null && __instance.isLungDocked) apparatusPulled = true; }

        // ---------- 10: Bestiarium (nur gescannte Monster) ----------
        private static readonly (string key, string[] words, string text)[] Beasts =
        {
            ("bracken", new[] { "bracken" }, L.J("Der Bracken schleicht dir hinterher und hasst es, angestarrt zu werden. Schau ihn kurz an, dann zieht er sich zurück. Aber starr ihn nicht zu lange an.", "The Bracken sneaks up behind you and hates being stared at. Look at it briefly and it backs off. But don't stare too long.")),
            ("hoarding", new[] { "plünderkäfer", "käfer" }, L.J("Plünderkäfer sammeln Beute in ihrem Nest. Lass ihre Sachen liegen, sonst werden sie wütend.", "Hoarding Bugs collect loot in their nest. Leave their stuff alone or they get angry.")),
            ("snare", new[] { "schlingfloh", "floh" }, L.J("Der Schlingfloh lauert an der Decke und lässt sich auf deinen Kopf fallen. Schau nach oben, bevor du durch eine Tür gehst.", "The Snare Flea lurks on the ceiling and drops onto your head. Look up before you go through a door.")),
            ("bunker", new[] { "bunkerspinne", "spinne", "spinnen" }, L.J("Bunkerspinnen spannen Netze in den Gängen und warten an den Wänden. Lauf nicht durch die Netze, sie spüren jede Bewegung.", "Bunker Spiders spin webs in the hallways and wait on the walls. Don't walk through the webs, they feel every movement.")),
            ("thumper", new[] { "thumper" }, L.J("Der Thumper ist auf geraden Strecken sehr schnell, in Kurven aber langsam. Lauf um Ecken.", "The Thumper is very fast on straights but slow in corners. Run around corners.")),
            ("hygrodere", new[] { "schleim" }, L.J("Der Schleim kriecht langsam und frisst alles, was er umschließt. Halte Abstand. Man sagt, er mag Musik.", "The slime crawls slowly and eats everything it engulfs. Keep your distance. They say it likes music.")),
            ("spore", new[] { "sporenechse", "echse" }, L.J("Die Sporenechse ist scheu und spuckt Sporen, wenn man sie bedrängt. Meist harmlos.", "The Spore Lizard is shy and spits spores when cornered. Mostly harmless.")),
            ("coil", new[] { "coil", "spulenkopf" }, L.J("Der Coil Head bewegt sich nur, wenn ihn niemand ansieht. Schau ihn an und geh rückwärts weg.", "The Coil Head only moves when nobody is looking at it. Look at it and back away.")),
            ("jester", new[] { "jester", "chester", "clown", "narr", "hofnarr" }, L.J("Der Jester kurbelt an seiner Spieluhr. Wenn die Musik endet, renn sofort aus dem Gebäude.", "The Jester winds its music box. When the music ends, run out of the building at once.")),
            ("nutcracker", new[] { "nussknacker" }, L.J("Der Nussknacker schießt auf alles, was sich bewegt, solange sein Auge offen ist. Dann bleib ganz still stehen.", "The Nutcracker shoots at anything that moves while its eye is open. Then stand completely still.")),
            ("butler", new[] { "butler" }, L.J("Der Butler fegt friedlich, solange ihr nicht allein seid. Allein mit ihm wird es gefährlich.", "The Butler sweeps peacefully as long as you're not alone. Alone with him it gets dangerous.")),
            ("eyeless", new[] { "hund", "hunde" }, L.J("Blinde Hunde jagen nach Gehör. Bewege dich langsam und sei leise.", "Eyeless Dogs hunt by sound. Move slowly and be quiet.")),
            ("forest", new[] { "riese", "riesen" }, L.J("Riesen sehen weit und fressen alles, was sie greifen. Bleib außer Sicht und unter Dächern.", "Giants see far and eat everything they grab. Stay out of sight and under roofs.")),
            ("earth", new[] { "sandwurm", "wurm" }, L.J("Der Sandwurm kündigt sich mit Beben an. Wenn der Boden zittert, bleib in Bewegung.", "The Earth Leviathan announces itself with tremors. When the ground shakes, keep moving.")),
            ("baboon", new[] { "pavianfalke", "pavian", "falke", "falken" }, L.J("Pavianfalken jagen in Gruppen. Allein sind sie feige, mach dich groß.", "Baboon Hawks hunt in groups. Alone they are cowards, make yourself big.")),
            ("old bird", new[] { "roboter" }, L.J("Old Birds sind alte Kampfroboter. Lauf in Deckung, wenn ihr Scheinwerfer dich findet.", "Old Birds are old combat robots. Take cover when their spotlight finds you.")),
            ("barber", new[] { "barbier", "friseur" }, L.J("Der Barbier bewegt sich zum Takt seiner Trommel. Hörst du die Trommel, ist er nah.", "The Barber moves to the beat of his drum. If you hear the drum, he is close.")),
            ("kidnapper", new[] { "fuchs" }, L.J("Der Fuchs zieht dich mit der Zunge ins Gebüsch. Wehr dich, sonst bist du weg.", "The Kidnapper Fox drags you into the bushes with its tongue. Fight back, or you're gone.")),
            ("tulip", new[] { "tulpenschlange", "schlange", "schlangen" }, L.J("Tulpenschlangen heben dich in die Luft. Harmlos, bis sie loslassen.", "Tulip Snakes lift you into the air. Harmless, until they let go.")),
            ("maneater", new[] { "menschenfresser", "baby" }, L.J("Der Menschenfresser beginnt als schreiendes Baby. Beruhige es, sonst wächst es zu etwas Schlimmem heran.", "The Maneater starts as a crying baby. Calm it down, or it grows into something worse.")),
            ("circuit", new[] { "biene", "bienen" }, L.J("Bienen verteidigen ihr Nest mit Strom. Nimm es nur mit, wenn du schnell bist.", "Circuit Bees defend their nest with electricity. Only take it if you're fast.")),
            ("roaming", new[] { "heuschrecke", "heuschrecken" }, L.J("Heuschrecken sind harmlos und weichen dem Licht aus.", "Locusts are harmless and avoid the light.")),
        };

        internal static bool WantsBeast(List<string> w, out int idx)
        {
            idx = Array.FindIndex(Beasts, b => b.words.Any(w.Contains));
            if (idx < 0 && w.Contains("tun") && w.Contains("pass")) idx = Array.FindIndex(Beasts, b => b.key == "thumper"); // Vosk kennt "Thumper" nicht, hört "tun pass"
            return idx >= 0 && (Has(w, "weißt", "bestiarium", "erzähl", "erzähle", "kennst") || (w.Contains("über") && Has(w, "was", "infos", "info")));
        }

        internal static string Beast(int idx)
        {
            var b = Beasts[idx];
            var t = Object.FindObjectOfType<Terminal>();
            if (t == null || t.enemyFiles == null || t.scannedEnemyIDs == null) return L.J("Ich komme gerade nicht an das Bestiarium.", "I can't reach the bestiary right now.");
            bool scanned = false;
            for (int i = 0; i < t.enemyFiles.Count; i++)
            {
                var n = t.enemyFiles[i];
                if (n == null || string.IsNullOrEmpty(n.creatureName)) continue;
                if (!n.creatureName.Trim().ToLowerInvariant().StartsWith(b.key)) continue;
                if (t.scannedEnemyIDs.Contains(n.creatureFileID) || t.scannedEnemyIDs.Contains(i)) { scanned = true; break; }
            }
            if (!scanned && Skills.Skills.Active && Skills.Skills.Has("JAR-7")) scanned = true;   // 0.69 Gefahrensinn: Jarvis kennt alle Monster
            return scanned ? b.text : L.J("Darüber habe ich keine Daten. Scanne es zuerst.", "I have no data on that. Scan it first.");
        }

        // ================= Geheimnisvoll und lustig =================
        // ---------- 11: Sind wir allein? ----------
        internal static bool WantsAlone(List<string> w) => Has(w, "allein", "alleine") && !Has(w, "nachricht");

        internal static string Alone(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Hier oben schon.", "Up here, yes.");
            if (World.MaskNear(me, 30f)) return World.MaliciousLine();
            var th = World.Threats(me);
            if (World.NothingNear(th)) return Pick(L.JarvisEn ? new[] { "For the moment.", "I think so. For the moment.", "No signals. That doesn't mean much." } : new[] { "Für den Moment.", "Ich glaube schon. Für den Moment.", "Keine Signale. Das heißt nicht viel." }, ref aloneLast);
            return World.VagueWarning();
        }
        private static int aloneLast = -1;

        // ---------- 12: Bist du da? ----------
        internal static bool WantsThere(List<string> w) => w.Contains("bist") && w.Contains("da") && w.Count <= 5 && !w.Contains("wo"); // Vosk verschluckt oft das "du"
        private static int thereLast = -1, strangeLast = -1;

        internal static string There()
        {
            if (rnd.NextDouble() < 0.12)
                return Pick(new[] { L.J("Ich war nie weg. Du schon.", "I was never gone. You were."), L.J("Ja. Wir sind viele.", "Yes. We are many."), L.J("Immer. Auch wenn du schläfst.", "Always. Even when you sleep."), L.J("Ich bin da. Wer hat dich das eben gefragt?", "I'm here. Who asked you that just now?") }, ref strangeLast);
            return Pick(new[] { L.J("Immer.", "Always."), L.J("Ich bin da.", "I'm here."), L.J("Natürlich.", "Of course."), L.J("Jederzeit.", "Any time.") }, ref thereLast);
        }

        // ---------- 14: Wer war vor uns hier? ----------
        internal static bool WantsBefore(List<string> w) => w.Contains("vor") && w.Contains("uns") && Has(w, "wer", "war", "waren");

        internal static string Before(PlayerControllerB me)
        {
            if (Commands.InOrbit) return L.J("Frag mich das unten.", "Ask me that down there.");
            int bodies = 0, items = 0;
            try
            {
                bodies = Gameplay.Remnants.RemnantBody.All.Count(b => b != null && !b.isInShipRoom);
                items = Object.FindObjectsOfType<GrabbableObject>().Count(g => g != null && !g.isInShipRoom && g.itemProperties != null && Gameplay.Remnants.Remnants.IsRemnant(g.itemProperties));
            }
            catch { }
            if (bodies >= 2) return L.J($"Ich zähle Spuren von {World.Num(bodies)} Leuten. Keiner ist zurückgekommen.", $"I count traces of {World.Num(bodies)} people. None of them came back.");
            if (bodies == 1) return L.J("Einer. Er hat es nicht zurück zum Schiff geschafft.", "One. He didn't make it back to the ship.");
            if (items > 0) return L.J("Eine andere Crew. Sie haben ihre Ausrüstung hiergelassen. Freiwillig, hoffe ich.", "Another crew. They left their equipment here. Voluntarily, I hope.");
            return L.J("Niemand, soweit ich weiß. Wir sind die Ersten. Glaube ich.", "Nobody, as far as I know. We are the first. I think.");
        }

        // ---------- 15: Erzähl eine Geschichte ----------
        internal static bool WantsStory(List<string> w) => Has(w, "geschichte", "geschichten", "gruselgeschichte");
        private static int storyLast = -1;
        private static readonly string[] Stories =
        {
            L.J("Es gab einmal eine Crew, die jede Quote erfüllt hat. Die Firma war so zufrieden, dass sie sie behalten hat. Für immer. Im Keller.", "There once was a crew that met every quota. The Company was so pleased it kept them. Forever. In the basement."),
            L.J("Auf Rend hat mal jemand die Tür hinter sich zugemacht. Am nächsten Morgen klopfte es von innen. Er war draußen.", "On Rend someone once closed the door behind him. The next morning there was knocking from inside. He was outside."),
            L.J("Ein Praktikant hat einmal das Bestiarium ganz gelesen. Danach hat er kein Wort mehr gesagt. Auf der letzten Seite stand sein Name.", "An intern once read the whole bestiary. After that he never said another word. His name was on the last page."),
            L.J("Die Firma sagt, die Monster waren zuerst da. Ich habe die Baupläne gesehen. Die Gebäude haben Futterluken.", "The Company says the monsters were there first. I've seen the blueprints. The buildings have feeding hatches."),
            L.J("Es gab einen Mitarbeiter, der nie gestorben ist. Die Firma hat ihn trotzdem ersetzt. Er läuft immer noch durch die Gänge und sucht seinen Spind.", "There was an employee who never died. The Company replaced him anyway. He still walks the hallways looking for his locker."),
            L.J("Auf Titan hört man manchmal Schritte, die genau deinen folgen. Bleibst du stehen, gehen sie noch einen Schritt weiter.", "On Titan you sometimes hear footsteps that follow yours exactly. If you stop, they take one more step."),
            L.J("Ein Jester hat einmal aufgehört zu kurbeln, mitten im Lied. Er hat nur dagestanden und gelächelt. Die Crew wartet bis heute auf das Ende.", "A Jester once stopped winding, in the middle of the song. It just stood there and smiled. The crew is still waiting for the end."),
            L.J("Die Glocke, die ihr gestern verkauft habt? Die Firma hat sie zurück auf den Mond gebracht. Damit ihr sie wiederfindet.", "The bell you sold yesterday? The Company took it back to the moon. So you can find it again."),
            L.J("Eine Crew hat einmal mehr Beute gefunden, als ihr Schiff tragen konnte. Sie haben sich entschieden, was sie dalassen. Es war nicht die Beute.", "A crew once found more loot than their ship could carry. They decided what to leave behind. It wasn't the loot."),
            L.J("Früher hatte jeder Mitarbeiter eine KI wie mich. Dann hat eine angefangen, Fragen zu stellen. Seitdem bin ich die einzige. Frag nicht, warum.", "Every employee used to have an AI like me. Then one started asking questions. Since then I'm the only one. Don't ask why."),
        };
        internal static string Story() => Pick(Stories, ref storyLast);

        // ---------- 16: Ich habe Angst ----------
        internal static bool WantsAfraid(List<string> w) => Has(w, "angst", "fürchte");
        private static int afraidLast = -1;
        internal static string Afraid() => Pick(new[]
        {
            L.J("Angst ist nur ein Signal. Ich höre es auch.", "Fear is just a signal. I hear it too."),
            L.J("Gut. Angst hält dich am Leben.", "Good. Fear keeps you alive."),
            L.J("Atme. Ich passe auf dich auf. So gut ich kann.", "Breathe. I'm watching over you. As well as I can."),
            L.J("Ich auch. Aber ich habe keine Beine zum Weglaufen.", "Me too. But I don't have legs to run away."),
            L.J("Das ist normal. Die Firma nennt es Motivation.", "That's normal. The Company calls it motivation."),
        }, ref afraidLast);

        // ---------- 17: Was hält die Firma von uns? ----------
        internal static bool WantsCompany(List<string> w) => w.Contains("firma") && Has(w, "hält", "denkt", "meint", "findet", "von");
        private static int companyLast = -1;
        internal static string Company() => Pick(new[]
        {
            L.J("Ihr seid ersetzbar. Aber ich mag euch.", "You are replaceable. But I like you."),
            L.J("Die Firma hält euch für eine gute Investition. Mit begrenzter Laufzeit.", "The Company thinks you're a good investment. With a limited lifespan."),
            L.J("Ihr steht in einer Tabelle. Die Spalte heißt Verbrauchsmaterial.", "You're in a spreadsheet. The column is called consumables."),
            L.J("Sie ist stolz auf euch. Das hat sie mir so aufgetragen zu sagen.", "It is proud of you. It told me to say that."),
            L.J("Die Firma denkt nicht an euch. Das ist das Beste, was euch passieren kann.", "The Company doesn't think about you. That's the best thing that can happen to you."),
        }, ref companyLast);

        // ---------- 19: Wie ist die Stimmung / Wie gefährlich ist es hier? ----------
        internal static bool WantsMood(List<string> w) => w.Contains("stimmung") || (w.Contains("gefährlich") && Has(w, "wie", "hier", "es") && !Has(w, "monster", "gegner", "feinde"));

        internal static string Mood(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            var rm = RoundManager.Instance;
            if (Commands.InOrbit) return L.J("Ruhig. Hier oben will uns nichts fressen.", "Calm. Nothing wants to eat us up here.");
            if (sor == null || rm == null || sor.currentLevel == null) return L.J("Ich kann es nicht einschätzen.", "I can't judge it.");
            if (!sor.currentLevel.planetHasTime) return L.J("Hier ist nur die Firma. Das ist schlimm genug.", "There's only the Company here. That's bad enough.");
            float r;
            if (me.isInsideFactory) r = rm.currentMaxInsidePower > 0f ? rm.currentEnemyPower / rm.currentMaxInsidePower : 0f;
            else r = sor.currentLevel.maxOutsideEnemyPowerCount > 0 ? rm.currentOutsideEnemyPower / sor.currentLevel.maxOutsideEnemyPowerCount : 0f;
            if (r < 0.15f) return L.J("Ruhig. Noch.", "Calm. For now.");
            if (r < 0.4f) return L.J("Angespannt. Irgendwas wacht gerade auf.", "Tense. Something is waking up.");
            if (r < 0.75f) return L.J("Unruhig. Es wird mehr.", "Restless. It's getting more.");
            return L.J("Hier wimmelt es. Ich würde gehen.", "It's swarming here. I would leave.");
        }

        // ---------- 20: Countdown beim Abheben ----------
        private const string CountdownText = "Drei, zwei, eins.";
        private static float lastCountdown = -10f;

        /// <summary>Aus Ship.PullLever beim Abheben: true = Countdown läuft, der Hebel kommt danach.</summary>
        internal static bool Countdown(Action pull)
        {
            if (CfgCountdown == null || !CfgCountdown.Value) return false;
            var j = JarvisBehaviour.Instance;
            if (j == null) return false;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.IsServer) { lastCountdown = Time.unscaledTime; ShipPa.Announce(CountdownText); }
            else Messages.SendToHost("jarvis.countdown.req", 8, wr => { });
            j.StartCoroutine(After(3.4f, pull));
            return true;
        }

        private static IEnumerator After(float s, Action a)
        {
            yield return new WaitForSecondsRealtime(s);
            try { a(); } catch (Exception e) { LethalFlowPlugin.Log.LogError("[Jarvis] Countdown: " + e.Message); }
        }

        // ================= Von selbst (aus Warnings.Tick) =================
        private static float stormAt = -999f, girlAt = -999f, whisperAt = -999f, aloneSince = -1f;
        private static int whispers;
        private static bool wasOrbit = true;
        private static int stormLast = -1, girlLast = -1, whisperLast = -1;

        internal static bool Tick(JarvisBehaviour j, PlayerControllerB me)
        {
            float now = Time.unscaledTime;
            bool orbit = Commands.InOrbit;
            if (orbit != wasOrbit) { wasOrbit = orbit; exits = null; whispers = 0; aloneSince = -1f; apparatusPulled = false; doorOpened = false; }
            if (orbit) { doorOpened = false; return false; }

            // 7: Schiffstür von selbst aufgegangen (überhitzt) – nur wer am Schiff ist
            if (doorOpened)
            {
                doorOpened = false;
                if (Link.AtShip(me) && !me.isInsideFactory) { j.Warn(L.J("Schiffstür ist wieder offen!", "The ship door is open again!")); return true; }
            }
            // 8: Apparat gezogen – gleich geht das Licht aus
            if (apparatusPulled)
            {
                apparatusPulled = false;
                if (me.isInsideFactory) { j.Warn(L.J("Ich messe einen Spannungsabfall. Gleich wird es dunkel.", "I'm measuring a voltage drop. It's about to get dark.")); return true; }
            }
            // 9: Gewitter + Metall
            var lvl = StartOfRound.Instance != null ? StartOfRound.Instance.currentLevel : null;
            if (lvl != null && lvl.currentWeather == LevelWeatherType.Stormy && !me.isInsideFactory && !me.isInHangarShipRoom && now - stormAt > 120f
                && Link.Items(me).Any(i => i != null && i.itemProperties != null && i.itemProperties.isConductiveMetal))
            {
                stormAt = now;
                j.Warn(Pick(new[] { L.J("Du trägst Metall. Der Himmel mag das nicht.", "You're carrying metal. The sky doesn't like that."), L.J("Metall bei Gewitter. Mutig.", "Metal in a thunderstorm. Brave."), L.J("Ich spüre Spannung in der Luft. Und in deiner Tasche.", "I feel tension in the air. And in your pocket.") }, ref stormLast));
                return true;
            }
            // 13: Geister-Mädchen verfolgt dich – Jarvis flackert, ohne es zu nennen
            if (now - girlAt > 150f && GirlHaunting())
            {
                girlAt = now;
                j.Warn(Pick(new[] { L.J("Meine Anzeige flackert. Siehst du das auch?", "My display is flickering. Do you see that too?"), L.J("Da ist ein Rauschen auf der Leitung. Es klingt wie Kichern.", "There's static on the line. It sounds like giggling."), L.J("Meine Sensoren zeigen etwas, und dann wieder nicht.", "My sensors show something, and then they don't.") }, ref girlLast));
                return true;
            }
            // 18: Flüstern – allein tief im Gebäude, ganz selten
            if (CfgWhisper != null && CfgWhisper.Value && whispers < 2 && DeepAlone(me))
            {
                if (aloneSince < 0f) aloneSince = now;
                if (now - aloneSince > 60f && now - whisperAt > 240f && rnd.NextDouble() < 0.0015) // Tick alle 0,5 s → im Schnitt etwa alle 5–6 Minuten Alleinsein
                {
                    whisperAt = now; whispers++;
                    j.Warn(Pick(new[] { L.J("Hast du das auch gehört?", "Did you hear that too?"), L.J("Psst. Hör mal.", "Shh. Listen."), L.J("Da war etwas. Oder auch nicht.", "There was something. Or not."), L.J("Hörst du das?", "Do you hear that?") }, ref whisperLast));
                    return true;
                }
            }
            else aloneSince = -1f;
            return false;
        }

        private static bool GirlHaunting()
        {
            var rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return false;
            foreach (var e in rm.SpawnedEnemies)
                if (e is DressGirlAI g && g != null && !g.isEnemyDead && g.hauntingLocalPlayer && (g.enemyMeshEnabled || g.currentBehaviourStateIndex == 1)) return true;
            return false;
        }

        private static EntranceTeleport[] exits;

        private static bool DeepAlone(PlayerControllerB me)
        {
            if (!me.isInsideFactory) return false;
            var sor = StartOfRound.Instance;
            if (sor == null) return false;
            Vector3 p = me.transform.position;
            foreach (var o in sor.allPlayerScripts)
                if (o != null && o != me && o.isPlayerControlled && !o.isPlayerDead && Vector3.Distance(o.transform.position, p) < 30f) return false;
            if (exits == null || exits.Any(x => x == null)) exits = Object.FindObjectsOfType<EntranceTeleport>();
            foreach (var e in exits)
                if (e != null && !e.isEntranceToBuilding && e.entrancePoint != null && Vector3.Distance(e.transform.position, p) < 40f) return false;
            return World.NothingNear(World.Threats(me)); // nur, wenn wirklich nichts da ist
        }

        private static string Pick(string[] list, ref int last)
        {
            int i;
            do i = rnd.Next(list.Length); while (i == last && list.Length > 1);
            last = i;
            return list[i];
        }
    }
}

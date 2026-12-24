// 0.76 (Punkt 8, Stufe 4): englische Anzeige für den Skill-Tree. SkillTreeData.cs bleibt automatisch erzeugt (deutsch);
// hier stehen nur die Übersetzungen (Id → Name, Wirkung, Notiz). Fehlt eine, zeigt das Menü den deutschen Text.
using System.Collections.Generic;

namespace LethalFlow.Modules.Skills
{
    internal static class SkillEn
    {
        private static readonly Dictionary<string, (string name, string effect, string note)> Defs = new Dictionary<string, (string, string, string)>
        {
            { "KOE-0", ("Fists up", "Fist fight: fists up/down (key under Modify Flow > Keys, default F). Without Ready Grip everything falls out of the inventory.", null) },
            { "KOE-1", ("Long Lung", "Sprint drain 1.0 → 0.85/0.75/0.65", null) },
            { "KOE-2", ("Second Wind", "Stamina recovery standing/walking 1.0 → 1.2/1.4/1.6 or 1.1/1.25/1.4", null) },
            { "KOE-3", ("Pack Mule", "Weight penalty 100% → 85/70/50%", null) },
            { "KOE-4", ("Spring Legs", "Jump drain 1.0 → 0.75; then jump power 1.0 → 1.15", null) },
            { "KOE-5", ("Sprinter", "Sprint 2.25 → 2.4/2.55, lvl 2 instant sprint", null) },
            { "KOE-6", ("Climbing Monkey", "Ladder 1.0 → 1.2; ladder sprint x1.5", null) },
            { "KOE-7", ("Ship Rest", "Healing in the ship +5 HP/3 ticks → /2 ticks → also outside +2 HP/4 ticks (max 30/round)", null) },
            { "KOE-8", ("Wound Care", "Self-healing when critical up to 20 → 30/40 HP (own idea)", null) },
            { "KOE-9", ("Hard Bones", "Fall damage -15/-30/-45%, lvl 3: lethal fall 100 → 90", null) },
            { "KOE-10", ("Diver's Lung", "Air under water about 10 s → 15/25/40 s", null) },
            { "KOE-11", ("Hard Right", "Fist damage to monsters 0.5 → 0.75/1.0/1.25 shovel hits", null) },
            { "KOE-12", ("Quick Fists", "Punch pause 1.0 → 0.8/0.6 s, range 1.2 → 1.35/1.5", null) },
            { "KOE-14", ("Grounded", "Immune to lightning during storms (even holding metal)", null) },
            { "KOE-13", ("Ready Grip", "Fists up drops: everything → slots 1-4 → only hand", null) },
            { "AUS-0", ("Belt", "Utility slot clearly visible next to the slots (without skill: invisible like vanilla)", null) },
            { "AUS-00", ("Handy Moves", "Quick drop (Q), hold scan", null) },
            { "AUS-1.1", ("Side Pocket", "Inventory 4 → 5 slots", null) },
            { "AUS-1.2", ("Backpack", "Inventory 5 → 6 slots", null) },
            { "AUS-1.3", ("Pack Horse", "Inventory 6 → 7 slots", null) },
            { "AUS-2", ("Nimble Fingers", "Switch cooldown 0.3 → 0.05 s, drop 0.2 → 0.05 s", null) },
            { "AUS-4.1", ("Fresh Battery", "Flashlight 140 → 200 s, pro 300 → 400 s", null) },
            { "AUS-4.2", ("Lithium Cell", "Flashlight 200 → 260 s, pro 400 → 500 s", null) },
            { "AUS-4.3", ("Long Burner", "Flashlight 260 → 300 s, pro 500 → 600 s", null) },
            { "AUS-5.1", ("Device Care", "Walkie 820 → 1500 s", null) },
            { "AUS-5.2", ("High-Power Cells", "Jetpack 60 → 140 s, zap gun 22 → 66 s", null) },
            { "AUS-6.1", ("Energy-Saving Bulb", "Light only dims below 30 % instead of 60 %", null) },
            { "AUS-6.2", ("Afterglow", "Minimum brightness 15 % → 35 %", null) },
            { "AUS-7.1", ("Charge Display", "Battery bar under every slot with a battery device", null) },
            { "AUS-7.2", ("Lightning Rod Sense", "Slot flashes yellow before lightning strikes the metal item", null) },
            { "AUS-8.1", ("Loot Slip", "Scan list with totals + loot in the ship", null) },
            { "AUS-8.2", ("Far-Sight Scanner", "Loot scan range +50 %", null) },
            { "AUS-9.1", ("Breadcrumbs", "Own glowing trails for 60 s when you ask Jarvis\n\"Jarvis, find the way back\"", "Jarvis command 'show me the way back' / 'we are lost' / 'we have to get out of here'. Needs the radio base module.") },
            { "AUS-9.2", ("Tracker", "+ teammate trails, Jarvis duration 60 → 120 s", null) },
            { "AUS-9.3", ("Pathfinder", "Own trails always visible, 10 m far", null) },
            { "AUS-10.1", ("Graffiti Artist", "Graffiti leaves paint as a marker\nSpray can: colour change, size up to 2x\nErasing, shaking 0.15 → 0.3\nSpray can never runs empty", null) },
            { "JAR-1", ("Radio Base Module", "Start: help (only unlocked), stop, be quiet, jokes, how are you, time (vague inside), messages by radio rules, dog whisper", null) },
            { "JAR-2", ("Self-Diagnosis", "Status, health, weight, inventory; warning at health < 30 and > 100 lb", null) },
            { "JAR-3", ("Battery Check", "Warns when the battery is below 15%. (For all electronic devices)", null) },
            { "JAR-4", ("Loot Counter", "Loot? carried value + items within 20 m", null) },
            { "JAR-5", ("Quota Calculator", "Quota, money, scrap in the ship, is that enough?, quota met message (only near the ship 25 m)", null) },
            { "JAR-6", ("Bestiary Match", "Monsters? (30 m, count), names only after terminal scan, auto warning; host can lock", null) },
            { "JAR-7", ("Danger Sense", "Jester early warning (popUpTimer <= 7 s); when very scared Jarvis stutters (own idea)\nJarvis knows all monsters and their info", null) },
            { "JAR-10", ("Crew Link", "Connection [Crewmate] / crew: last ship contact in minutes, never 'dead', only near the ship", null) },
            { "JAR-12", ("Ship Interface", "Lights, door, random suit, 'show [Crewmate] on the terminal' by voice", null) },
            { "JAR-13", ("Delivery Service", "Ordering with price confirmation as a question, ask prices, sales + sale announcement", null) },
            { "JAR-14", ("Navigator", "Moon route in orbit with confirmation, weather/moon + visit count, announce daily contract", null) },
            { "JAR-15", ("Bridge Access", "Land/take off, teleporter, inverse teleporter by voice, always with confirmation", null) },
            { "CRW-1", ("Crew Radio Rules", "Start: walkie rule + outbox, death report only after finding and transmission at the ship, Jarvis 'info X', last scream 2 s", null) },
            { "CRW-2", ("Traces of Earlier Crews", "Start: 3-8 remnants per moon, bodies of earlier crews (2 % x 1.2 per danger level)", null) },
            { "CRW-3", ("Echo of the Dead", "Bodies of earlier crews play a noisy blackbox", null) },
            { "CRW-4", ("Blackbox", "Last 10 s of the dead player playable at their body (radio noise)", null) },
            { "CRW-5", ("Clear Frequency", "Blackbox 5 s → 10 s, half as many dropouts (own idea)", null) },
            { "CRW-6", ("Lazarus", "Revive at the bed for 30 % of the quota, once per day", null) },
            { "CRW-7", ("Field Hospital", "Revive for 20 % of the quota, twice per day, once per player", null) },
            { "CRW-8", ("Jarvis Medic", "Jarvis 'revive X': the body only has to lie in the ship, with price confirmation (own idea)", null) },
            { "CRW-9", ("Gentle Giants", "Giant sight 70 m → about 23 m in fog/snow, no camping at the ship", null) },
            { "CRW-10", ("Attack of the Machines", "Turrets, mines (5.7 m) and quicksand (5 s) hit mortal monsters", "Traps hit monsters") },
            { "CRW-11", ("Name Tags", "Free. Names 1.5x bigger, visible up to 20 m, speaking icon", null) },
            { "CRW-12", ("Hit Marker", "Hit cross, sound, damage number, 'killed' message", null) },
            { "CRW-13", ("Ghost Camera", "While dead also watch monsters", null) },
            { "NEU-1", ("Cargo Pilot", "Bodies, beehives, bird eggs and tools can be carried while flying yourself (own idea)", null) },
            { "NEU-2", ("Combat Pilot", "The drone has 10 shots the pilot may fire! (own idea)", null) },
            { "NEU-3", ("Poseidon", "You move faster in water\n(own idea)", null) },
            { "NEU-4", ("Six-Shooter", "The revolver does more damage\n-1HP -> -2HP\n-2HP -> -3HP\n-3HP -> -5HP", null) },
            { "NEU-5", ("Swift Shotgun", "The shotgun does more damage\n-1HP -> -2.5HP\n-2.5HP -> -4HP\n-4HP -> -6HP\n", null) },
            { "NEU-7", ("That's a Gun!", "The rifle does more damage\n-1HP -> -2HP\n-2HP -> -3HP\n-3HP -> -5HP", null) },
            { "NEU-8", ("Bodycams", "The left screen now shows a live view of the player!", "Before, only the outside camera was shown there!") },
            { "NEU-9", ("The Left-Behind", "Find the left-behind on Experimentation.", "Under the bridge outside Experimentation a dead man sits against the wall. His AI is still transmitting. What it tells you leads you to Embrion.") },
            { "SCH-0", ("Ship Equipment", "Free: space sky, Milky Way light, coloured planets, terminal colours, neutral commands (clear, quit, randomsuit, route random, restart)", null) },
            { "SCH-1", ("Portholes", "2 windows (door + left) with shutters and switch", null) },
            { "SCH-2", ("Panorama Glass", "+floor and roof windows, lights under the ship", null) },
            { "SCH-3", ("Sphere", "Invisible sphere around the ship: door open in space, catwalk with railing walkable\nAntenna on the roof repairable with [E]", "An invisible sphere surrounds the ship. It lets you go outside in space and repair the antenna that delivers weather data.") },
            { "SCH-6", ("Cargo Drone", "Visible drone + live image on the right monitor; fetches 1 item outside up to 60 m from the ship, cooldown 120 s", null) },
            { "SCH-7", ("Drone Pilot", "Fly the drone yourself at the terminal, only outside, 150 m, battery 60 s / 180 s charge (own idea)", null) },
            { "SCH-8", ("Board Computer", "Monitors show quota+days, loot in the ship, collected/sold/overtime", null) },
            { "SCH-9", ("Remote Control", "Terminal: door, lights, lever, tp, itp", null) },
            { "SCH-10", ("Inventory", "Terminal: loot, loot detail, show items", null) },
            { "SCH-11", ("Second Radar Map", "Own terminal map, monitor stays on its player, night vision outside", null) },
            { "SCH-12", ("Tactical Screen", "Tap the radar monitor: turret/mine off, door, select player, booster ping/flash", null) },
            { "SCH-13", ("Teleporter Luggage", "Teleporter: the item in your hand comes along (vanilla: everything drops), inverse stays vanilla (own idea)", null) },
            { "WIR-0", ("Company Catalogue", "Start node: shop (knife/ammo/shotgun) + sales on landing", null) },
            { "WIR-1", ("Appraiser I", "Scrap value 1.0x → 1.15x", null) },
            { "WIR-2", ("Appraiser II", "Scrap value 1.15x → 1.3x", null) },
            { "WIR-3", ("Double Value", "2x scrap value on paid moons, from quota 5", null) },
            { "WIR-4", ("Good Rate", "Buying rate before the last day +15 % points (max 100 %)", null) },
            { "WIR-5", ("Regular Customer", "Shop always -10 %, at least 1 sale every day", null) },
            { "WIR-6", ("Moon Discount", "Moons stay unlocked after buying (own idea)", null) },
            { "WIR-7", ("Bounty", "Hunt contract reward x1.5 (50..400 → 75..600)", null) },
            { "WIR-8", ("Contract Exchange", "Reroll the hunt contract once per day, anyone may (own idea)", null) },
            { "WIR-9", ("Insurance", "Crew dead: each item stays at 50 %, 25 % chance everything stays, at least 50 % of the value safe", null) },
            { "WIR-10", ("Company Loyalty", "Fired: lvl 1 suits+furniture stay, lvl 2 upgrades too", null) },
            { "WIR-11", ("Gentle Quota", "Quota increase -20 % (baseIncrease 200 → 160)", null) },
            { "WIR-12", ("Overtime Bonus", "Overtime bonus x1.5 (own idea)", null) },
        };

        private static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            { "Persönlich", "Personal" }, { "Team", "Team" }, { "Körper", "Body" }, { "Ausrüstung", "Gear" }, { "Jarvis", "Jarvis" },
            { "Schiff & Orbit", "Ship & orbit" }, { "Firma & Geld", "Company & money" }, { "Crew & Rettung", "Crew & rescue" }, { "Eigene", "Own ideas" },
        };

        internal static string Name(SkillDef d) => L.En && d != null && Defs.TryGetValue(d.Id, out var e) ? e.name : d?.Name;
        internal static string NameEn(SkillDef d) => d != null && Defs.TryGetValue(d.Id, out var e) ? e.name : null;
        internal static string Effect(SkillDef d) => L.En && d != null && Defs.TryGetValue(d.Id, out var e) && e.effect != null ? e.effect : d?.Effekt;
        internal static string Note(SkillDef d) => L.En && d != null && Defs.TryGetValue(d.Id, out var e) && e.note != null ? e.note : d?.Notiz;
        internal static string Word(string de) => L.En && de != null && Words.TryGetValue(de, out var e) ? e : de;
    }
}

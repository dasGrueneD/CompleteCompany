// Statistiken (M5): Anzeigenamen (Deutsch/Englisch) für Werte, Monster und Todesursachen.

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace LethalFlow.Modules.Stats
{
    internal static class StatNames
    {
        /// <summary>Reihenfolge und Beschriftung der Seite.</summary>
        internal static (string key, string label)[] Rows => new[]
        {
            (Stat.Rounds, L.T("Runden", "Rounds")),
            (Stat.Quotas, L.T("Geschaffte Quoten", "Quotas met")),
            (Stat.Scrap, L.T("Schrott zum Schiff (Credits)", "Scrap brought to the ship (credits)")),
            (Stat.Spent, L.T("Credits ausgegeben", "Credits spent")),
            (Stat.Deaths, L.T("Tode", "Deaths")),
            (Stat.Kills, L.T("Monster getötet", "Monsters killed")),
            (Stat.Mines, L.T("Minen ausgelöst", "Mines set off")),
            (Stat.Falls, L.T("Stürze mit Schaden", "Falls that hurt")),
            (Stat.In, L.T("Gelaufen im Gebäude", "Walked inside")),
            (Stat.Out, L.T("Gelaufen draußen", "Walked outside")),
            (Stat.Emotes, "Emotes"),
            (Stat.Door, L.T("Tür zu, während jemand draußen war", "Closed the door on someone outside")),
        };

        internal static string Format(string key, float v)
        {
            var c = CultureInfo.GetCultureInfo(L.En ? "en-US" : "de-DE");
            if (key == Stat.In || key == Stat.Out) return v >= 1000f ? (v / 1000f).ToString("0.0", c) + " km" : v.ToString("0", c) + " m";
            return Mathf.Round(v).ToString("#,0", c);
        }

        // Spielname des Monsters (EnemyType.enemyName) -> (deutsch, deutsch im Dativ mit Artikel, englisch)
        private static readonly Dictionary<string, (string de, string dat, string en)> names = new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            { "Flowerman", ("Bracken", "vom Bracken", "Bracken") }, { "Spring", ("Spulenkopf", "vom Spulenkopf", "Coil-Head") },
            { "Centipede", ("Schlingfloh", "vom Schlingfloh", "Snare Flea") }, { "Bunker Spider", ("Bunkerspinne", "von der Bunkerspinne", "Bunker Spider") },
            { "Hoarding bug", ("Plünderkäfer", "vom Plünderkäfer", "Hoarding Bug") }, { "Crawler", ("Thumper", "vom Thumper", "Thumper") },
            { "Blob", ("Schleim", "vom Schleim", "Hygrodere") }, { "Girl", ("Geistermädchen", "vom Geistermädchen", "Ghost Girl") },
            { "Puffer", ("Sporenechse", "von der Sporenechse", "Spore Lizard") }, { "Nutcracker", ("Nussknacker", "vom Nussknacker", "Nutcracker") },
            { "Jester", ("Jester", "vom Jester", "Jester") }, { "Masked", ("Maskierter", "von einem Maskierten", "Masked") },
            { "Butler", ("Butler", "vom Butler", "Butler") }, { "Butler Bees", ("Butler-Hornissen", "von den Butler-Hornissen", "Mask Hornets") },
            { "Clay Surgeon", ("Barbier", "vom Barbier", "Barber") }, { "Maneater", ("Menschenfresser", "vom Menschenfresser", "Maneater") },
            { "MouthDog", ("Blinder Hund", "vom blinden Hund", "Eyeless Dog") }, { "ForestGiant", ("Riese", "vom Riesen", "Forest Keeper") },
            { "Earth Leviathan", ("Sandwurm", "vom Sandwurm", "Earth Leviathan") }, { "RadMech", ("Old Bird", "vom Old Bird", "Old Bird") },
            { "Baboon hawk", ("Pavianfalke", "vom Pavianfalken", "Baboon Hawk") }, { "Bush Wolf", ("Fuchs", "vom Fuchs", "Kidnapper Fox") },
            { "Tulip Snake", ("Tulpenschlange", "von der Tulpenschlange", "Tulip Snake") }, { "Red Locust Bees", ("Bienen", "von den Bienen", "Circuit Bees") },
            { "GiantKiwi", ("Riesenkiwi", "vom Riesenkiwi", "Giant Sapsucker") },
            // kein Monster
            { "#Turret", ("Geschütz", "vom Geschütz", "Turret") }, { "#Landmine", ("Landmine", "von einer Landmine", "Landmine") },
            { "#SpikeRoofTrap", ("Stachelfalle", "von der Stachelfalle", "Spike trap") }, { "#VehicleController", ("Cruiser", "vom Cruiser", "Cruiser") },
            { "#ShotgunItem", ("Schrotflinte", "von der Schrotflinte", "Shotgun") }, { "#HauntedMaskItem", ("Verfluchte Maske", "von einer Maske", "Cursed mask") },
            { "#DepositItemsDesk", ("Die Firma", "von der Firma", "The Company") }, { "#StormyWeather", ("Blitz", "vom Blitz", "Lightning") },
            { "#Unknown", ("Unbekannt", null, "Unknown") }, { "#Bludgeoning", ("Erschlagen", null, "Bludgeoned") }, { "#Gravity", ("Zu tief gefallen", null, "Fell too far") },
            { "#Blast", ("Explosion", "von einer Explosion", "Explosion") }, { "#Strangulation", ("Erwürgt", null, "Strangled") }, { "#Suffocation", ("Erstickt", null, "Suffocated") },
            { "#Mauling", ("Zerfleischt", null, "Mauled") }, { "#Gunshots", ("Erschossen", null, "Shot") }, { "#Crushing", ("Zerquetscht", null, "Crushed") },
            { "#Drowning", ("Ertrunken", null, "Drowned") }, { "#Abandoned", ("Zurückgelassen", null, "Left behind") }, { "#Electrocution", ("Stromschlag", "vom Strom", "Electrocuted") },
            { "#Kicking", ("Getreten", null, "Kicked") }, { "#Burning", ("Verbrannt", null, "Burned") }, { "#Stabbing", ("Erstochen", null, "Stabbed") },
            { "#Fan", ("Ventilator", "vom Ventilator", "Fan") }, { "#Inertia", ("Autounfall", null, "Car crash") }, { "#Snipping", ("Zerschnitten", null, "Snipped") }, { "#Scratching", ("Zerkratzt", null, "Scratched") },
        };

        internal static string By(string id) => names.TryGetValue(id, out var n) ? L.T(n.de, n.en) : id.TrimStart('#');

        /// <summary>„vom Spulenkopf“ / „the Coil-Head“, null wenn es keinen Täter gibt (z. B. ertrunken).</summary>
        internal static string ByWhom(string id)
        {
            if (!names.TryGetValue(id, out var n)) return id.StartsWith("#", StringComparison.Ordinal) ? null : L.T("von " + id, "the " + id);
            return n.dat == null ? null : L.T(n.dat, n.en == "The Company" ? n.en : "the " + n.en);
        }
    }
}

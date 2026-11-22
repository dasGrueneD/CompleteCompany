// Skill-Tree, Team-Bäume (eigener Code, 0.69). Viele Team-Skills schalten bestehende HOST-Werte: dafür überschreibt der Host
// über HostSync.Override den Config-Wert (null = Config gilt, z. B. im Klassik-Modus). Nach jedem Kauf schickt Skills alle Werte neu.
// Weitere Team-Wirkungen stecken direkt in den Modulen (BedRevive, KeepPurchases, SaveOurLoot, BodyCam über Unlocks).

using LethalFlow.Net;

namespace LethalFlow.Modules.Skills
{
    internal static class TeamSkills
    {
        private static float? On(string id) => Tree ? (Skills.Has(id) ? 1f : 0f) : (float?)null;
        private static bool Tree => Skills.HostOn;   // 0.73.3: Wert des Spielstands
        // 0.71: ohne Skill aus (Vanilla), mit Skill gilt die Host-Einstellung
        private static float? Gate(string id) => Tree && !Skills.Has(id) ? 0f : (float?)null;

        internal static void Install()
        {
            // Schiff & Orbit
            HostSync.Override("ship.window.Door", () => On("SCH-1"));        // Bullaugen: Tür + links
            HostSync.Override("ship.window.SideLeft", () => On("SCH-1"));
            HostSync.Override("ship.window.Floor", () => On("SCH-2"));       // Panoramaglas: Boden + Dach
            HostSync.Override("ship.window.Roof", () => On("SCH-2"));
            HostSync.Override("ship.window.SideRight", () => Tree ? 0f : (float?)null);
            HostSync.Override("orbit.out", () => On("SCH-3"));               // Raumanzug
            HostSync.Override("orbit.roof", () => On("SCH-4"));              // Dachleiter
            HostSync.Override("drone.loot", () => On("SCH-6"));              // Lastendrohne
            // Firma & Geld
            HostSync.Override("mond.frei", () => On("WIR-6"));               // Mond-Rabatt: gekaufte Monde bleiben frei
            // Crew & Rettung: Lazarus (CRW-6) 30 % der Quote, 1x pro Tag; Feldlazarett (CRW-7) 20 %, 2x pro Tag, pro Spieler 1x
            HostSync.Override("bett.Kosten Prozent der Quote", () => Tree ? (Skills.Has("CRW-7") ? 20f : 30f) : (float?)null);
            HostSync.Override("bett.Feste Kosten", () => Tree ? 0f : (float?)null);
            HostSync.Override("bett.Limit pro Tag", () => Tree ? (Skills.Has("CRW-7") ? 2f : 1f) : (float?)null);
            // 0.71 (16.11.): Sanfte Riesen (CRW-9) und Angriff der Maschinen (CRW-10) kosten jetzt 1 Punkt
            foreach (var k in new[] { "Sicht bei Nebel kürzer", "Sicht auf Schnee kürzer", "Weg vom Schiff" })
                HostSync.Override("riesen." + k, () => Gate("CRW-9"));
            foreach (var k in new[] { "Geschütze treffen sterbliche Monster", "Minen für sterbliche Monster", "Treibsand tötet sterbliche Monster", "Unsterbliche lösen Fallen aus" })
                HostSync.Override("traps." + k, () => Gate("CRW-10"));
            HostSync.Override("bett.Limit pro Spieler pro Tag", () => Tree ? (Skills.Has("CRW-7") ? 1f : 0f) : (float?)null);

            foreach (var id in new[] { "SCH-1", "SCH-2", "SCH-3", "SCH-6", "SCH-8", "SCH-9", "SCH-10", "SCH-11", "SCH-12", "CRW-3", "CRW-4", "CRW-5", "CRW-13", "WIR-6", "WIR-9", "WIR-10", "CRW-6", "CRW-7" })
                SkillLogic.MarkDone(id);
        }
    }
}

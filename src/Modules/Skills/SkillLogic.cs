// Skill-Tree: Wirkung der einzelnen Skills (eigener Code, 0.69).
// Die Module fragen Skills.Level/Has/Value(id) selbst ab. Hier steht nur, welche Skills schon wirken,
// damit der Skill-Tree ehrlich anzeigt, was noch kommt.

using System.Collections.Generic;

namespace LethalFlow.Modules.Skills
{
    internal static class SkillLogic
    {
        // Skills, deren Wirkung eingebaut ist (wächst Ast für Ast)
        private static readonly HashSet<string> done = new HashSet<string>
        {
            "NEU-8",   // Bodycam (Unlocks "bodycam")
            // 0.71: früher gratis, jetzt 1 Punkt (16.11.) – eigene Sperren in den Modulen
            "JAR-1", "AUS-0", "CRW-12", "CRW-2", "CRW-9", "CRW-10",
        };
        // Skills, die bewusst immer an sind (gratis Grundausstattung) – keine eigene Wirkung nötig
        private static readonly HashSet<string> always = new HashSet<string>
        {
            "CRW-11", "SCH-0", "WIR-0", "CRW-1",   // 0.71: nur noch diese 4 sind gratis
        };
        // Wartet auf Entscheidung
        private static Dictionary<string, string> waiting => new Dictionary<string, string>
        {
        };

        // Fertig, aber mit Hinweis
        private static Dictionary<string, string> notes => new Dictionary<string, string>
        {
            { "SCH-1", L.T("Die Fenster werden beim nächsten Start der Lobby eingebaut.", "The windows are installed at the next lobby start.") },
            { "SCH-2", L.T("Die Fenster werden beim nächsten Start der Lobby eingebaut. Die Lampen unter dem Schiff leuchten gelandet, wenn das Schiffslicht an ist.", "The windows are installed at the next lobby start. The lights under the ship shine when landed and the ship light is on.") },
            { "CRW-8", L.T("Jarvis \"belebe X wieder\": die Leiche muss nur im Schiff liegen (oder du trägst sie zum Bett).", "Jarvis \"revive X\": the body only has to lie in the ship (or you carry it to the bed).") },
            { "WIR-8", L.T("Terminal-Befehl \"auftrag neu\" (1x pro Tag, jeder darf). Das alte Ziel verschwindet.", "Terminal command \"auftrag neu\" (once per day, anyone may). The old target disappears.") },
            { "SCH-4", L.T("Dachleiter wirkt. Wetter-Anzeige an der Antenne kommt in einer der nächsten Versionen.", "Roof ladder works. Weather display on the antenna comes in a later version.") },
        };

        internal static void MarkDone(string id) => done.Add(id);

        /// <summary>Hinweis für die Detailspalte, oder null wenn der Skill fertig wirkt.</summary>
        internal static string Status(string id)
        {
            if (waiting.TryGetValue(id, out var w)) return w;
            if (notes.TryGetValue(id, out var n)) return n;
            if (done.Contains(id) || always.Contains(id)) return null;
            return L.T("Wirkung kommt in einer der nächsten Versionen.", "The effect comes in a later version.");
        }
    }
}

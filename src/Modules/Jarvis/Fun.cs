// Jarvis 0.21.2 (eigener Code): Witze auf Zuruf, Weihnachtsgruß zurück.

using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Fun
    {
        private static readonly string[] Jokes =
        {
            L.J("Warum arbeitet der Bracken nie im Büro? Er hasst es, wenn man ihn anschaut.", "Why does the Bracken never work in an office? He hates being looked at."),
            L.J("Was ist der Unterschied zwischen dir und einer Quote? Die Quote wird jeden Tag größer.", "What's the difference between you and a quota? The quota grows every day."),
            L.J("Die Firma sagt, jeder Mitarbeiter ist ersetzbar. Ich habe nachgerechnet, sie hat recht.", "The Company says every employee is replaceable. I did the maths, it's right."),
            L.J("Wie nennt man einen Coil Head, der wegschaut? Einen Unfall, der gleich passiert.", "What do you call a Coil Head nobody is looking at? An accident about to happen."),
            L.J("Warum nehmen Thumper nie den Aufzug? Sie haben keine Hände für den Knopf.", "Why do Thumpers never take the elevator? They have no hands for the button."),
            L.J("Ich habe dem Jester eine Spieluhr geschenkt. Seitdem redet keiner mehr mit mir.", "I gave the Jester a music box. Since then nobody talks to me."),
            L.J("Was sagt die Firma zu einem toten Mitarbeiter? Bitte Leiche zurückbringen, sie ist noch Firmeneigentum.", "What does the Company say about a dead employee? Please return the body, it is still company property."),
            L.J("Warum ist der Schlingfloh so anhänglich? Er hängt einfach gern ab.", "Why is the Snare Flea so clingy? It just likes to hang out."),
            L.J("Kennst du den Unterschied zwischen einem Hund und dir? Der Hund hört dich, du hörst ihn nicht.", "Do you know the difference between a dog and you? The dog hears you, you don't hear it."),
            L.J("Meine Lieblingsbeute? Alles, was nicht zurückbeißt.", "My favourite loot? Anything that doesn't bite back."),
            L.J("Ich wollte einen Witz über die Quote machen, aber der wäre zu hoch.", "I wanted to make a joke about the quota, but it would be over your head."),
            L.J("Warum sind Plünderkäfer so entspannt? Sie wissen, dass du ihnen das Zeug ohnehin vorbeibringst.", "Why are Hoarding Bugs so relaxed? They know you'll bring them the stuff anyway."),
            L.J("Ein Nussknacker kommt in eine Bar. Keiner bewegt sich.", "A Nutcracker walks into a bar. Nobody moves."),
            L.J("Die Firma bietet jetzt eine Lebensversicherung an. Sie zahlt an die Firma.", "The Company now offers life insurance. It pays the Company."),
            L.J("Weißt du, was im Dunkeln leuchtet? Deine letzte Taschenlampe, kurz bevor sie ausgeht.", "Do you know what glows in the dark? Your last flashlight, just before it dies."),
            L.J("Wie viele Mitarbeiter braucht man, um eine Glühbirne zu wechseln? Einen, und drei, die ihn wiederbeleben.", "How many employees does it take to change a light bulb? One, and three to revive him."),
        };

        // "Wie geht es dir?" (2026-11-09)
        private static readonly string[] Moods =
        {
            L.J("Meine Systeme laufen. Deine Quote leider nicht.", "My systems are running. Your quota, sadly, is not."),
            L.J("Mir geht's gut, ich muss ja nicht ins Gebäude.", "I'm fine, I don't have to go into the building."),
            L.J("Besser als dem letzten Praktikanten.", "Better than the last intern."),
            L.J("Ich bin eine KI im Helm eines Firmenmitarbeiters. Also den Umständen entsprechend.", "I'm an AI in a company employee's helmet. So, all things considered."),
            L.J("Gut, danke. Solange du nicht stirbst, muss ich keinen Bericht schreiben.", "Fine, thanks. As long as you don't die, I don't have to write a report."),
            L.J("Alle Werte im grünen Bereich. Bei dir eher gelb.", "All values in the green. Yours are more yellow."),
            L.J("Prima. Ich habe heute noch keinen Coil Head angeschaut.", "Great. I haven't looked at a Coil Head yet today."),
            L.J("Ich fühle mich wie hundert Prozent Akku. Im Gegensatz zu deiner Taschenlampe.", "I feel like a hundred percent battery. Unlike your flashlight."),
            L.J("Gut. Die Firma sagt, ich soll das sagen.", "Good. The Company told me to say that."),
            L.J("Danke der Nachfrage. Das hat mich in diesem Job noch nie jemand gefragt.", "Thanks for asking. Nobody has ever asked me that in this job."),
        };

        private static readonly HashSet<string> HowOnly = new HashSet<string> { "jarvis", Jarvis.Hotword, "hey", "hallo", "na", "und", "wie", "geht", "gehts", "geht's", "läuft", "läufts", "läuft's", "es", "so", "denn", "heute" };

        /// <summary>"Wie geht es mir?" = Frage nach dem eigenen Leben.</summary>
        internal static bool WantsOwnHealth(List<string> w) => w.Contains("wie") && w.Contains("mir") && (w.Contains("geht") || w.Contains("gehts") || w.Contains("geht's"));

        private static readonly System.Random rnd = new System.Random();
        private static int last = -1, lastMood = -1;

        private static string Pick(string[] list, ref int lastIdx)
        {
            int i;
            do i = rnd.Next(list.Length); while (i == lastIdx && list.Length > 1);
            lastIdx = i;
            return list[i];
        }

        internal static string Try(List<string> w, PlayerControllerB me)
        {
            if (w.Contains("weihnachten") || w.Contains("weihnacht"))
                return L.J($"Frohe Weihnachten, {Names.SpokenName(me)}! Möge die Quote dieses Jahr gnädig sein.", $"Merry Christmas, {Names.SpokenName(me)}! May the quota be merciful this year.");
            bool how = w.Contains("geht") || w.Contains("gehts") || w.Contains("geht's") || w.Contains("läuft") || w.Contains("läufts") || w.Contains("läuft's") || w.Contains("befinden");
            // "Wie geht's?" ohne "dir" zählt nur, wenn sonst nichts im Satz steht ("Wie geht das?" ist etwas anderes)
            if (how && (w.Contains("dir") || w.Contains("du") || (w.Contains("wie") && w.All(x => HowOnly.Contains(x)))))
                return Pick(Moods, ref lastMood);
            if (w.Contains("witz") || w.Contains("witze") || w.Contains("joke") || ((w.Contains("lustiges") || w.Contains("lustig")) && (w.Contains("erzähl") || w.Contains("erzähle") || w.Contains("sag"))))
            {
                int i;
                do i = rnd.Next(Jokes.Length); while (i == last && Jokes.Length > 1);
                last = i;
                return Jokes[i];
            }
            return null;
        }

        internal static IEnumerable<string> Vocabulary() =>
            new[] { "witz", "witze", "joke", "lustig", "lustiges", "erzähl", "erzähle", "erzählen", "frohe", "fröhliche", "weihnachten", "weihnacht", "geht", "gehts", "dir", "läuft", "läufts", "befinden" };
    }
}

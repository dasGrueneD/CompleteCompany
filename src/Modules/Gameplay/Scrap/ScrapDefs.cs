// Gameplay-Modul: Eigener Schrott (1.3.0, Darius-Liste "Eigene Schrott-Items für LethalFlow", Stufe 1).
// Eigene Ideen, eigene Modelle (3D-Modell-Thread, OBJ zur Laufzeit geladen), kein fremder Mod-Code.
// Hier stehen nur die Daten der Items. Werte = angezeigte Credits (wie im Spiel nach dem Wert-Faktor).

using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal enum Tier { Gewoehnlich = 0, Selten = 1, Legendaer = 2 }

    internal enum Effect { None, Rattle, Trophy, Vase, Glowsticks, Coffee, Compass, Plasters, Gloves, CarBattery, Voucher,
        MusicBox, Extinguisher, Briefcase, RedPyramid, Patrick, Mirror, Chronos,
        Tape, BluePyramid, FlowerHeart, YellowPyramid, GreenPyramid, Television }

    internal sealed class ScrapDef
    {
        public string Id, De, En;
        public int Min, Max, Lb;
        public bool TwoHanded, Metal, SnowOnly;
        public Tier Tier;
        public float WeightFactor = 1f;
        public Effect Effect;
        public string TipDe, TipEn, JarvisDe, JarvisEn;
        // In der Hand: aufrecht im Körper-Raum des Spielers; Verschiebung nach unten/vorn (m) und Größe
        public float HoldDown, HoldFwd, HoldScale = 1f;
        // Drehung in der Hand: erst Gieren um die eigene Hochachse, dann Oberseite zum Spieler kippen (Grad)
        public float HoldYaw, HoldTilt, HoldRoll, HoldSide;
        public float ModelScale = ScrapModel.ModelScale; // Faktor auf die OBJ-Größe, pro Item passend zu Vanilla-Schrott (Darius 14.12.)
        public float GlowScale = 1f;   // Faktor auf leuchtende Teile (Darius 14.12.: Pflaster, Schneekugel, Batterie -85 %)
        public bool Kick;              // Physik wie der Vanilla-Fußball (wegtreten beim Dagegenlaufen)
        public bool DullDrop;          // dumpfer Abstell-Ton
        // Platzhalter, solange kein Modell da ist
        public PrimitiveType Shape = PrimitiveType.Cube;
        public Vector3 Size = new Vector3(0.15f, 0.15f, 0.15f);
        public Color Color = Color.gray;

        public string Name => L.En ? En : De;
    }

    internal static class ScrapDefs
    {
        private static Color C(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        internal static readonly ScrapDef[] All =
        {
            new ScrapDef { Id = "konservendose", De = "Konservendose", En = "Tin can", Min = 8, Max = 16, Lb = 3, ModelScale = 1.86f, HoldTilt = 1.342f, HoldYaw = -42.836f, HoldRoll = 0.0f, HoldDown = -0.062f, HoldFwd = 0.14f, HoldSide = -0.035f, HoldScale = 1.006f, Tier = Tier.Gewoehnlich, Effect = Effect.Rattle,
                JarvisDe = "Abgelaufen seit vierzig Jahren.", JarvisEn = "Expired forty years ago.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.08f, 0.12f, 0.08f), Color = C("#8a8f94") },
            new ScrapDef { Id = "goldzaehne", De = "Goldzähne", En = "Gold teeth", Min = 45, Max = 75, Lb = 1, ModelScale = 2.04f, HoldTilt = -9.896f, HoldYaw = -130.701f, HoldRoll = 0.0f, HoldDown = -0.054f, HoldFwd = 0.131f, HoldSide = -0.037f, HoldScale = 0.836f, Tier = Tier.Gewoehnlich,
                JarvisDe = "Die gehörten mal jemandem. Fragen wir besser nicht, wem.", JarvisEn = "These belonged to someone. Better not ask who.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.07f, 0.1f, 0.07f), Color = C("#d4a83a") },
            new ScrapDef { Id = "pokal", De = "Firmen-Pokal", En = "Company trophy", Min = 30, Max = 55, Lb = 12, ModelScale = 1.56f, HoldTilt = -17.956f, HoldYaw = 49.756f, HoldRoll = 21.871f, HoldDown = -0.075f, HoldFwd = 0.09f, HoldSide = 0.041f, HoldScale = 1.086f, Tier = Tier.Gewoehnlich, Effect = Effect.Trophy,
                JarvisDe = "Mitarbeiter des Monats. Seitdem hat die Firma den Titel nie wieder vergeben.", JarvisEn = "Employee of the month. The Company never gave out the title again.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.14f, 0.35f, 0.14f), Color = C("#b08d3c") },
            new ScrapDef { Id = "vase", De = "Porzellanvase", En = "Porcelain vase", Min = 70, Max = 110, Lb = 18, TwoHanded = true, ModelScale = 1.35f, HoldTilt = 3.443f, HoldYaw = -165.864f, HoldRoll = 66.912f, HoldDown = 0.013f, HoldFwd = 0.081f, HoldSide = -0.267f, HoldScale = 0.987f, Tier = Tier.Gewoehnlich, Effect = Effect.Vase, JarvisDe = "Bitte nicht fallen lassen.", JarvisEn = "Please don't drop it.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.25f, 0.6f, 0.25f), Color = C("#e8e8f0") },
            new ScrapDef { Id = "schneemann", De = "Schneemann", En = "Snowman", Min = 70, Max = 110, Lb = 40, TwoHanded = true, SnowOnly = true, DullDrop = true, ModelScale = 1.4f, HoldTilt = 7.418f, HoldYaw = 43.51f, HoldRoll = 17.44f, HoldDown = -0.001f, HoldFwd = 0.125f, HoldSide = -0.008f, HoldScale = 0.552f, Tier = Tier.Selten,
                
                JarvisDe = "Der stand vorhin noch nicht da.", JarvisEn = "That wasn't there a minute ago.",
                Shape = PrimitiveType.Capsule, Size = new Vector3(0.6f, 1.5f, 0.6f), Color = C("#f2f4f8") },
            new ScrapDef { Id = "schneekugel", De = "Schneekugel", En = "Snow globe", Min = 30, Max = 50, Lb = 7, SnowOnly = true, GlowScale = 0.15f, ModelScale = 1.8f, HoldTilt = 3.693f, HoldYaw = -38.093f, HoldRoll = 0.0f, HoldDown = -0.104f, HoldFwd = 0.167f, HoldSide = -0.047f, HoldScale = 0.902f, Tier = Tier.Selten,
                JarvisDe = "Seltsam. Das Schiff darin sieht aus wie unseres.", JarvisEn = "Strange. The ship inside looks just like ours.",
                Shape = PrimitiveType.Sphere, Size = new Vector3(0.13f, 0.15f, 0.13f), Color = C("#a8c8e0") },
            new ScrapDef { Id = "knicklichter", De = "Knicklichter", En = "Glow sticks", Min = 10, Max = 20, Lb = 1, ModelScale = 1.62f, HoldTilt = 88.023f, HoldYaw = -90.337f, HoldRoll = 0.0f, HoldDown = 0.0f, HoldFwd = 0.105f, HoldSide = 0.014f, HoldScale = 1.064f, Tier = Tier.Gewoehnlich, Effect = Effect.Glowsticks,
                TipDe = "Knicklicht werfen : [LMB]", TipEn = "Throw glow stick : [LMB]",
                JarvisDe = "Grün heißt hier: Da war schon jemand.", JarvisEn = "Green means someone has been here before.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.2f, 0.04f, 0.04f), Color = C("#3cff5a") },
            new ScrapDef { Id = "kaffeebecher", De = "Kaffeebecher", En = "Company coffee", Min = 12, Max = 24, Lb = 2, ModelScale = 1.8f, HoldTilt = 8.291f, HoldYaw = -166.314f, HoldRoll = 0.0f, HoldDown = -0.034f, HoldFwd = 0.121f, HoldSide = -0.088f, HoldScale = 1.0f, Tier = Tier.Gewoehnlich, Effect = Effect.Coffee,
                TipDe = "Trinken : [LMB]", TipEn = "Drink : [LMB]",
                JarvisDe = "Firmenkaffee. Wirkt schnell, schmeckt nach Überstunden.", JarvisEn = "Company coffee. Works fast, tastes like overtime.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.09f, 0.12f, 0.09f), Color = C("#f0f0f0") },
            new ScrapDef { Id = "kompass", De = "Alter Kompass", En = "Old compass", Min = 20, Max = 35, Lb = 2, ModelScale = 2.352f, HoldTilt = 16.557f, HoldYaw = 54.194f, HoldRoll = 0.0f, HoldDown = -0.125f, HoldFwd = 0.068f, HoldSide = -0.067f, HoldScale = 0.854f, Tier = Tier.Selten, Effect = Effect.Compass,
                JarvisDe = "Er zeigt nicht nach Norden.", JarvisEn = "It doesn't point north.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.08f, 0.03f, 0.08f), Color = C("#b08d3c") },
            new ScrapDef { Id = "pflasterdose", De = "Pflaster-Dose", En = "Plaster tin", Min = 15, Max = 25, Lb = 1, GlowScale = 0.15f, ModelScale = 2.4f, HoldTilt = 37.3f, HoldYaw = 16.679f, HoldRoll = 0.0f, HoldDown = -0.042f, HoldFwd = 0.121f, HoldSide = -0.099f, HoldScale = 0.902f, Tier = Tier.Gewoehnlich, Effect = Effect.Plasters,
                TipDe = "Verarzten : [LMB]", TipEn = "Patch up : [LMB]",
                JarvisDe = "Klein, aber besser als nichts.", JarvisEn = "Small, but better than nothing.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.1f, 0.03f, 0.06f), Color = C("#3d8a4a") },
            new ScrapDef { Id = "boxhandschuhe", De = "Boxhandschuhe", En = "Boxing gloves", Min = 15, Max = 30, Lb = 5, ModelScale = 1.38f, HoldTilt = -25.5f, HoldYaw = 41.8f, HoldRoll = -1.129f, HoldDown = 0.08f, HoldFwd = 0.177f, HoldSide = -0.148f, HoldScale = 1.021f, Tier = Tier.Gewoehnlich, Effect = Effect.Gloves,
                JarvisDe = "Damit wird dein Faustkampf endlich ernst zu nehmen.", JarvisEn = "Now your fist fighting finally gets serious.",
                Shape = PrimitiveType.Sphere, Size = new Vector3(0.3f, 0.15f, 0.15f), Color = C("#b0242a") },
            new ScrapDef { Id = "autobatterie", De = "Autobatterie", En = "Car battery", Min = 55, Max = 90, Lb = 45, TwoHanded = true, Metal = true, GlowScale = 0.15f, ModelScale = 1.62f, HoldTilt = 8.067f, HoldYaw = 23.112f, HoldRoll = 0.0f, HoldDown = 0.13f, HoldFwd = 0.139f, HoldSide = -0.398f, HoldScale = 1.373f, Tier = Tier.Selten, Effect = Effect.CarBattery,
                TipDe = "Im Schiff alles aufladen : [LMB]", TipEn = "Charge everything in the ship : [LMB]",
                JarvisDe = "Damit bekomme ich das ganze Schiff wieder voll.", JarvisEn = "With this I can top up the whole ship.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.3f, 0.2f, 0.18f), Color = C("#1c1c1c") },
            new ScrapDef { Id = "gutschein", De = "Firmen-Gutschein", En = "Company voucher", Min = 0, Max = 0, Lb = 0, ModelScale = 1.8f, HoldTilt = 67.43f, HoldYaw = 95.487f, HoldRoll = -38.862f, HoldDown = -0.089f, HoldFwd = 0.113f, HoldSide = -0.031f, HoldScale = 0.995f, Tier = Tier.Selten, WeightFactor = 0.4f, Effect = Effect.Voucher,
                TipDe = "Einlösen : [LMB]", TipEn = "Redeem : [LMB]",
                JarvisDe = "Ein Gutschein der Firma? Ich wusste nicht, dass die großzügig sein kann.", JarvisEn = "A Company voucher? I didn't know they could be generous.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.15f, 0.005f, 0.07f), Color = C("#e8dca0") },

            // ---------- Stufe 2 (Darius-GO 17.12.; Haltungen stellt Darius mit F8 ein) ----------
            new ScrapDef { Id = "spieluhr", De = "Spieluhr", En = "Music box", Min = 35, Max = 60, Lb = 6, ModelScale = 1.8f, HoldTilt = 6.039f, HoldYaw = 42.879f, HoldRoll = 0f, HoldDown = -0.099f, HoldFwd = 0.093f, HoldSide = -0.131f, HoldScale = 0.875f, Tier = Tier.Gewoehnlich, Effect = Effect.MusicBox,
                TipDe = "Aufziehen : [LMB]", TipEn = "Wind up : [LMB]",
                JarvisDe = "Ich kenne die Melodie nicht.", JarvisEn = "I don't know this melody." },
            new ScrapDef { Id = "feuerloescher", De = "Feuerlöscher", En = "Fire extinguisher", Min = 40, Max = 60, Lb = 30, TwoHanded = true, Metal = true, ModelScale = 1.5f, HoldTilt = 2.442f, HoldYaw = 56.656f, HoldRoll = 65.228f, HoldDown = 0.085f, HoldFwd = 0.213f, HoldSide = -0.232f, HoldScale = 1.373f, Tier = Tier.Selten, Effect = Effect.Extinguisher,
                TipDe = "Nebelwolke : [LMB]", TipEn = "Smoke cloud : [LMB]",
                JarvisDe = "Für Notfälle. Hier drin ist eigentlich immer einer.", JarvisEn = "For emergencies. In here, there always is one." },
            new ScrapDef { Id = "aktenkoffer", De = "Aktenkoffer", En = "Briefcase", Min = 300, Max = 500, Lb = 10, ModelScale = 1.3f, HoldTilt = -3.815f, HoldYaw = 7.536f, HoldRoll = 0f, HoldDown = 0.074f, HoldFwd = 0.165f, HoldSide = -0.245f, HoldScale = 1f, Tier = Tier.Legendaer, Effect = Effect.Briefcase,
                JarvisDe = "Lauf.", JarvisEn = "Run." },
            new ScrapDef { Id = "pyramide_rot", De = "Rote Pyramide", En = "Red pyramid", Min = 70, Max = 150, Lb = 6, ModelScale = 1.8f, HoldTilt = 0f, HoldYaw = 0f, HoldRoll = 0f, HoldDown = -0.04f, HoldFwd = 0.105f, HoldSide = 0.092f, HoldScale = 0.861f, Tier = Tier.Legendaer, Effect = Effect.RedPyramid,
                JarvisDe = "Die Pyramide summt. Bleib nicht zu lange an einem Ort.", JarvisEn = "The pyramid is humming. Don't stay in one place for too long." },
            new ScrapDef { Id = "patrick", De = "Patrick", En = "Patrick", Min = 500, Max = 600, Lb = 10, TwoHanded = true, ModelScale = 1.4f, HoldTilt = 23.153f, HoldYaw = 128.386f, HoldRoll = 0f, HoldDown = -0.101f, HoldFwd = 0.031f, HoldSide = -0.124f, HoldScale = 1.203f, Tier = Tier.Legendaer, Effect = Effect.Patrick,
                JarvisDe = "Er ist schneller als du. Aber nicht klüger.", JarvisEn = "He's faster than you. But not smarter." },
            new ScrapDef { Id = "spiegel_scherbe", De = "Spiegel-Scherbe", En = "Mirror shard", Min = 70, Max = 95, Lb = 7, ModelScale = 1.4f, HoldTilt = 176.718f, HoldYaw = -123.302f, HoldRoll = 178.323f, HoldDown = -0.183f, HoldFwd = 0.179f, HoldSide = -0.04f, HoldScale = 1f, Tier = Tier.Legendaer, Effect = Effect.Mirror,
                TipDe = "Hindurchsehen : [LMB]", TipEn = "Look through : [LMB]",
                JarvisDe = "Schau nicht zu lange hinein.", JarvisEn = "Don't look into it for too long." },
            new ScrapDef { Id = "chronos", De = "Chronos-Kondensator", En = "Chronos capacitor", Min = 90, Max = 120, Lb = 30, TwoHanded = true, Metal = true, ModelScale = 1.4f, HoldTilt = 22.57f, HoldYaw = 81.684f, HoldRoll = 64.582f, HoldDown = 0.007f, HoldFwd = 0.088f, HoldSide = -0.289f, HoldScale = 1.109f, Tier = Tier.Legendaer, Effect = Effect.Chronos,
                JarvisDe = "Meine Uhr läuft plötzlich doppelt so schnell. Halt dich fest.", JarvisEn = "My clock suddenly runs twice as fast. Hold on." },

            // ---------- Stufe 3 (Darius-Antworten 18.12.; Haltungen sind Platzhalter, Darius stellt sie mit F8 ein) ----------
            new ScrapDef { Id = "tonbandgeraet", De = "Tonbandgerät", En = "Tape recorder", Min = 45, Max = 65, Lb = 6, ModelScale = 1.8f, HoldTilt = 49.999f, HoldYaw = 12.218f, HoldRoll = 0f, HoldDown = -0.055f, HoldFwd = 0.189f, HoldSide = -0.167f, HoldScale = 0.998f, Tier = Tier.Selten, Effect = Effect.Tape,
                JarvisDe = "Es nimmt immer noch auf.", JarvisEn = "It's still recording." },
            new ScrapDef { Id = "pyramide_blau", De = "Blaue Pyramide", En = "Blue pyramid", Min = 70, Max = 150, Lb = 6, ModelScale = 1.8f, HoldTilt = 0f, HoldYaw = 0f, HoldRoll = 0f, HoldDown = -0.04f, HoldFwd = 0.105f, HoldSide = 0.092f, HoldScale = 0.861f, Tier = Tier.Legendaer, Effect = Effect.BluePyramid,
                JarvisDe = "Ich kann dich kaum noch sehen.", JarvisEn = "I can barely see you." },
            new ScrapDef { Id = "blumen_herz", De = "Blumen-Herz", En = "Flower heart", Min = 85, Max = 110, Lb = 100, TwoHanded = true, ModelScale = 1.4f, HoldTilt = 28.195f, HoldYaw = -135.422f, HoldRoll = 0f, HoldDown = -0.297f, HoldFwd = 0.147f, HoldSide = -0.051f, HoldScale = 0.755f, Tier = Tier.Selten, Effect = Effect.FlowerHeart,
                JarvisDe = "Es schlägt. Lauf lieber nicht damit.", JarvisEn = "It's beating. Better not run with it." },

            // ---------- Stufe 4 (Darius-Antworten 23.12., analyse/schrott-stufe4-antworten.md) ----------
            new ScrapDef { Id = "pyramide_gelb", De = "Gelbe Pyramide", En = "Yellow pyramid", Min = 70, Max = 150, Lb = 6, ModelScale = 1.8f, HoldTilt = 0f, HoldYaw = 0f, HoldRoll = 0f, HoldDown = -0.04f, HoldFwd = 0.105f, HoldSide = 0.092f, HoldScale = 0.861f, Tier = Tier.Legendaer, Effect = Effect.YellowPyramid,
                JarvisDe = "Irgendwas stimmt mit der Welt nicht. Alles ist seitenverkehrt.", JarvisEn = "Something is wrong with the world. Everything is mirrored." },
            new ScrapDef { Id = "pyramide_gruen", De = "Grüne Pyramide", En = "Green pyramid", Min = 70, Max = 150, Lb = 6, ModelScale = 1.8f, HoldTilt = 0f, HoldYaw = 0f, HoldRoll = 0f, HoldDown = -0.04f, HoldFwd = 0.105f, HoldSide = 0.092f, HoldScale = 0.861f, Tier = Tier.Legendaer, Effect = Effect.GreenPyramid,
                JarvisDe = "Dein Signal war kurz weg. Jetzt kommt es aus einer anderen Richtung.", JarvisEn = "I lost your signal for a moment. Now it's coming from a different direction." },

            // ---------- Fernseher (M9; Haltung ist ein Platzhalter, wird mit F8 eingestellt) ----------
            new ScrapDef { Id = "fernseher", De = "Röhrenfernseher", En = "Old television", Min = 200, Max = 300, Lb = 40, TwoHanded = true, GlowScale = 0.15f, ModelScale = 1f, HoldTilt = 10f, HoldYaw = 0f, HoldRoll = 0f, HoldDown = -0.18f, HoldFwd = 0.235f, HoldSide = -0.305f, HoldScale = 0.6f, Tier = Tier.Legendaer, Effect = Effect.Television,
                JarvisDe = "Der hat keinen Stecker. Und er redet über euch.", JarvisEn = "It isn't plugged in. And it's talking about you.",
                Size = new Vector3(0.6f, 0.5f, 0.5f), Color = C("#7a4a26") },
        };
    }
}

// Gameplay-Modul: Eigener Schrott (1.3.0, Darius-Liste "Eigene Schrott-Items für LethalFlow", Stufe 1).
// Eigene Ideen, eigene Modelle (3D-Modell-Thread, OBJ zur Laufzeit geladen), kein fremder Mod-Code.
// Hier stehen nur die Daten der Items. Werte = angezeigte Credits (wie im Spiel nach dem Wert-Faktor).

using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal enum Tier { Gewoehnlich = 0, Selten = 1, Legendaer = 2 }

    internal enum Effect { None, Rattle, Trophy, Vase, Glowsticks, Coffee, Compass, Plasters, Gloves, CarBattery, Voucher }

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
            new ScrapDef { Id = "konservendose", De = "Konservendose", En = "Tin can", Min = 8, Max = 16, Lb = 3, HoldTilt = 15f, ModelScale = 1.55f, Tier = Tier.Gewoehnlich, Effect = Effect.Rattle,
                JarvisDe = "Abgelaufen seit vierzig Jahren.", JarvisEn = "Expired forty years ago.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.08f, 0.12f, 0.08f), Color = C("#8a8f94") },
            new ScrapDef { Id = "goldzaehne", De = "Goldzähne", En = "Gold teeth", Min = 45, Max = 75, Lb = 1, HoldTilt = 20f, ModelScale = 1.7f, Tier = Tier.Gewoehnlich,
                JarvisDe = "Die gehörten mal jemandem. Fragen wir besser nicht, wem.", JarvisEn = "These belonged to someone. Better not ask who.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.07f, 0.1f, 0.07f), Color = C("#d4a83a") },
            new ScrapDef { Id = "pokal", De = "Firmen-Pokal", En = "Company trophy", Min = 30, Max = 55, Lb = 12, HoldTilt = 10f, ModelScale = 1.3f, Tier = Tier.Gewoehnlich, Effect = Effect.Trophy,
                JarvisDe = "Mitarbeiter des Monats. Seitdem hat die Firma den Titel nie wieder vergeben.", JarvisEn = "Employee of the month. The Company never gave out the title again.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.14f, 0.35f, 0.14f), Color = C("#b08d3c") },
            new ScrapDef { Id = "vase", De = "Porzellanvase", En = "Porcelain vase", Min = 70, Max = 110, Lb = 18, TwoHanded = true, ModelScale = 1.0f, Tier = Tier.Gewoehnlich, Effect = Effect.Vase, HoldDown = 0.3f, HoldFwd = 0.1f,
                JarvisDe = "Bitte nicht fallen lassen.", JarvisEn = "Please don't drop it.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.25f, 0.6f, 0.25f), Color = C("#e8e8f0") },
            new ScrapDef { Id = "schneemann", De = "Schneemann", En = "Snowman", Min = 70, Max = 110, Lb = 40, TwoHanded = true, SnowOnly = true, DullDrop = true, ModelScale = 1.4f, HoldTilt = -10.3f, HoldYaw = 19.5f, HoldDown = 0.18f, HoldFwd = 0.2f, HoldScale = 0.36f, Tier = Tier.Selten,
                
                JarvisDe = "Der stand vorhin noch nicht da.", JarvisEn = "That wasn't there a minute ago.",
                Shape = PrimitiveType.Capsule, Size = new Vector3(0.6f, 1.5f, 0.6f), Color = C("#f2f4f8") },
            new ScrapDef { Id = "schneekugel", De = "Schneekugel", En = "Snow globe", Min = 30, Max = 50, Lb = 7, SnowOnly = true, HoldTilt = 15f, GlowScale = 0.15f, ModelScale = 1.5f, Tier = Tier.Selten,
                JarvisDe = "Seltsam. Das Schiff darin sieht aus wie unseres.", JarvisEn = "Strange. The ship inside looks just like ours.",
                Shape = PrimitiveType.Sphere, Size = new Vector3(0.13f, 0.15f, 0.13f), Color = C("#a8c8e0") },
            new ScrapDef { Id = "knicklichter", De = "Knicklichter", En = "Glow sticks", Min = 10, Max = 20, Lb = 1, ModelScale = 1.35f, Tier = Tier.Gewoehnlich, Effect = Effect.Glowsticks,
                TipDe = "Knicklicht werfen : [LMB]", TipEn = "Throw glow stick : [LMB]",
                JarvisDe = "Grün heißt hier: Da war schon jemand.", JarvisEn = "Green means someone has been here before.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.2f, 0.04f, 0.04f), Color = C("#3cff5a") },
            new ScrapDef { Id = "kaffeebecher", De = "Kaffeebecher", En = "Company coffee", Min = 12, Max = 24, Lb = 2, HoldTilt = 15f, HoldYaw = 30f, ModelScale = 1.5f, Tier = Tier.Gewoehnlich, Effect = Effect.Coffee,
                TipDe = "Trinken : [LMB]", TipEn = "Drink : [LMB]",
                JarvisDe = "Firmenkaffee. Wirkt schnell, schmeckt nach Überstunden.", JarvisEn = "Company coffee. Works fast, tastes like overtime.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.09f, 0.12f, 0.09f), Color = C("#f0f0f0") },
            new ScrapDef { Id = "kompass", De = "Alter Kompass", En = "Old compass", Min = 20, Max = 35, Lb = 2, HoldYaw = 180f, HoldTilt = 55f, ModelScale = 1.96f, Tier = Tier.Selten, Effect = Effect.Compass,
                JarvisDe = "Er zeigt nicht nach Norden.", JarvisEn = "It doesn't point north.",
                Shape = PrimitiveType.Cylinder, Size = new Vector3(0.08f, 0.03f, 0.08f), Color = C("#b08d3c") },
            new ScrapDef { Id = "pflasterdose", De = "Pflaster-Dose", En = "Plaster tin", Min = 15, Max = 25, Lb = 1, HoldTilt = 55f, GlowScale = 0.15f, ModelScale = 2.0f, Tier = Tier.Gewoehnlich, Effect = Effect.Plasters,
                TipDe = "Verarzten : [LMB]", TipEn = "Patch up : [LMB]",
                JarvisDe = "Klein, aber besser als nichts.", JarvisEn = "Small, but better than nothing.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.1f, 0.03f, 0.06f), Color = C("#3d8a4a") },
            new ScrapDef { Id = "boxhandschuhe", De = "Boxhandschuhe", En = "Boxing gloves", Min = 15, Max = 30, Lb = 5, HoldDown = 0.1f, HoldFwd = 0.1f, HoldScale = 0.8f, Kick = true, ModelScale = 1.15f, Tier = Tier.Gewoehnlich, Effect = Effect.Gloves,
                JarvisDe = "Damit wird dein Faustkampf endlich ernst zu nehmen.", JarvisEn = "Now your fist fighting finally gets serious.",
                Shape = PrimitiveType.Sphere, Size = new Vector3(0.3f, 0.15f, 0.15f), Color = C("#b0242a") },
            new ScrapDef { Id = "autobatterie", De = "Autobatterie", En = "Car battery", Min = 55, Max = 90, Lb = 45, TwoHanded = true, Metal = true, HoldDown = 0.12f, HoldFwd = 0.25f, HoldTilt = 25f, HoldScale = 0.8f, GlowScale = 0.15f, ModelScale = 1.2f, Tier = Tier.Selten, Effect = Effect.CarBattery,
                TipDe = "Im Schiff alles aufladen : [LMB]", TipEn = "Charge everything in the ship : [LMB]",
                JarvisDe = "Damit bekomme ich das ganze Schiff wieder voll.", JarvisEn = "With this I can top up the whole ship.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.3f, 0.2f, 0.18f), Color = C("#1c1c1c") },
            new ScrapDef { Id = "gutschein", De = "Firmen-Gutschein", En = "Company voucher", Min = 0, Max = 0, Lb = 0, HoldTilt = 60f, ModelScale = 1.5f, Tier = Tier.Selten, WeightFactor = 0.4f, Effect = Effect.Voucher,
                TipDe = "Einlösen : [LMB]", TipEn = "Redeem : [LMB]",
                JarvisDe = "Ein Gutschein der Firma? Ich wusste nicht, dass die großzügig sein kann.", JarvisEn = "A Company voucher? I didn't know they could be generous.",
                Shape = PrimitiveType.Cube, Size = new Vector3(0.15f, 0.005f, 0.07f), Color = C("#e8dca0") },
        };
    }
}

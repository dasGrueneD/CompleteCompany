// Winterlook: Schneefall, Schnee am Boden und auf dem Schiff, Lichterkette, Weihnachtsbäume, weiße Fußstapfen,
// Glöckchen beim Abheben, Atemwolken, Jarvis-Sprüche. Rein optisch und nur auf dem eigenen PC.
// Einzige Ausnahme: Ob die Bäume stehen, bestimmt der Host (HostSync "winter.baum"), weil man nicht durch sie hindurchlaufen kann.
// Es gibt den Winterlook nur vom 15. November bis 31. Januar. Es zählt das Datum beim Host (HostSync "winter.zeit").

using System;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class WinterLook
    {
        internal const string Section = "Winterlook";
        private const string TreeKey = "winter.baum";
        // Text statt Schalter: Hier stand bis 1.15.4 ein Platz. Alte Plätze werden beim Laden zum ersten Wert, "Aus" bleibt aus.
        private const string TreesYes = "An", TreesNo = "Aus";
        /// <summary>Englische Anzeige der Baum-Einstellung, alles andere bleibt unverändert.</summary>
        internal static string TreesEn(string s) => s == TreesYes ? "On" : s == TreesNo ? "Off" : s == RealDate ? "Real date" : s;

        // ---------- Zeitraum ----------
        private const string SeasonKey = "winter.zeit", RealDate = "Echtes Datum";
        private static ConfigEntry<string> testDate;   // nur mit Schlüssel-Datei, sonst null
        private static StartOfRound seasonLobby;
        private static bool seasonNow;

        private static bool InSeason(int month, int day) => month == 12 || month == 1 || (month == 11 && day >= 15);
        private static bool InSeason(DateTime d) => InSeason(d.Month, d.Day);

        /// <summary>Host: Das Datum zählt beim Laden der Lobby. So wechselt der Look nicht mitten in der Runde, und alle sehen dasselbe.</summary>
        private static bool HostSeason()
        {
            if (testDate != null && testDate.Value != RealDate && DateTime.TryParseExact("2027-" + testDate.Value, "yyyy-dd.MM.", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d))
                return InSeason(d);
            var lobby = StartOfRound.Instance;
            if (lobby == null) return InSeason(DateTime.Now);
            if (seasonLobby != lobby) { seasonLobby = lobby; seasonNow = InSeason(DateTime.Now); }
            return seasonNow;
        }

        /// <summary>Winterlook eingeschaltet und gerade Winterzeit?</summary>
        internal static bool Running => on.Value && HostSync.GetBool(SeasonKey);
        internal static ConfigEntry<bool> on, ground, cover, shipSnow, lights, steps, breath, lines, song;
        internal static ConfigEntry<int> fall, bell;
        internal static ConfigEntry<string> tree;

        // Ordner in assets/winter/ketten: gluehbirnen, eiszapfen oder tannengirlande
        internal const string ChainId = "tannengirlande";

        internal static bool Active { get; private set; }

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            on = c.Bind(Section, "An", true, "Schaltet den ganzen Winterlook an oder aus. Es gibt ihn nur vom 15. November bis 31. Januar, es zählt das Datum beim Host.");
            fall = c.Bind(Section, "Schneefall (%)", 100, new ConfigDescription("Wie dicht es draußen schneit. 0 = kein Schneefall. Bei Regen, Sturm und Flut schneit es nicht.", new AcceptableValueRange<int>(0, 200)));
            ground = c.Bind(Section, "Schnee am Boden", true, "Der Boden der Monde ist weiß. Monde, auf denen schon Schnee liegt, bleiben wie sie sind.");
            cover = c.Bind(Section, "Schnee auf Häusern und Felsen", true, "Auf Dächern, Felsen und Bäumen der Monde liegt Schnee.");
            shipSnow = c.Bind(Section, "Schnee auf dem Schiff", true, "Auf dem Dach des Schiffs liegt Schnee.");
            lights = c.Bind(Section, "Lichterkette", true, "Tannengirlande mit bunten Lichtern am Geländer des Schiffs, einige Farben blinken.");
            tree = c.Bind(Section, "Weihnachtsbaum", TreesYes, new ConfigDescription("Weihnachtsbäume am Schiff: links vor der Tür, am Heck und auf dem Dach. HOST-Einstellung, gilt für alle.", new AcceptableValueList<string>(TreesYes, TreesNo)));
            steps = c.Bind(Section, "Weiße Fußstapfen", true, "Wer ein Gebäude betritt, hinterlässt bei den ersten 10 Schritten Schnee, der wieder schmilzt.");
            breath = c.Bind(Section, "Atemwolken", true, "Draußen sieht man den Atem der Spieler, beim Sprinten öfter.");
            bell = c.Bind(Section, "Glöckchen (%)", 60, new ConfigDescription("Lautstärke der Glöckchen, wenn das Schiff abhebt. 0 = aus.", new AcceptableValueRange<int>(0, 100)));
            song = c.Bind(Section, "Weihnachtslied der Lieferrakete", true, "Die Lieferrakete spielt „We Wish You a Merry Christmas“ statt ihrer normalen Musik.");
            lines = c.Bind(Section, "Jarvis-Weihnachtssprüche", true, "Jarvis sagt ab und zu etwas Weihnachtliches. Für die gemeinsamen Ansagen zählt die Einstellung des Hosts.");
            Menu.Live.Mark(Menu.LiveKind.Now, Section);
            HostSync.Register(TreeKey, () => tree.Value == TreesNo ? 0f : 1f, 0f);

            // Eigenes Datum als Ersatzwert, solange vom Host noch nichts da ist
            HostSync.Register(SeasonKey, () => HostSeason() ? 1f : 0f, InSeason(DateTime.Now) ? 1f : 0f);
            if (Gameplay.Scrap.TestTools.Unlocked)
            {
                testDate = c.Bind(Gameplay.Scrap.HoldEditor.KeySection, "Winterlook: Datum", RealDate, new ConfigDescription("Test: Der Winterlook tut so, als wäre dieser Tag. Gilt für die ganze Lobby, wenn du hostest.",
                    new AcceptableValueList<string>(RealDate, "14.11.", "15.11.", "24.12.", "31.01.", "01.02.")));
                Menu.Live.Mark(Menu.LiveKind.Now, Gameplay.Scrap.HoldEditor.KeySection, "Winterlook: Datum");
            }

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(StartOfRound), nameof(StartOfRound.ShipLeave)), postfix: new HarmonyMethod(typeof(WinterLook), nameof(OnShipLeave)));
            h.Patch(AccessTools.Method(typeof(PlayerControllerB), nameof(PlayerControllerB.PlayFootstepSound)), prefix: new HarmonyMethod(typeof(SnowSteps), nameof(SnowSteps.OnFootstep)));

            h.Patch(AccessTools.Method(typeof(ItemDropship), nameof(ItemDropship.Start)), postfix: new HarmonyMethod(typeof(RocketSong), nameof(RocketSong.OnStart)));

            var go = new GameObject("LFWinterlook") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<WinterRunner>();
            Active = true;
            LethalFlowPlugin.Log.LogInfo("Winterlook: bereit.");
        }

        internal static bool TreesOn => HostSync.GetBool(TreeKey);

        private static void OnShipLeave(StartOfRound __instance)
        {
            try { if (Running && bell.Value > 0) ShipDeco.Ring(__instance.elevatorTransform, bell.Value / 200f); }   // der Klang ist laut: 100 % = halbe Lautstärke
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Winterlook Glöckchen: " + e.Message); }
        }

        // ---------- Jarvis ----------
        private static readonly System.Random rnd = new System.Random();
        private static bool Talks => Active && Running && lines.Value;
        private static string Pick(string[] list) => list[rnd.Next(list.Length)];

        /// <summary>Host: etwa bei jeder dritten Landung, sonst null.</summary>
        internal static string LandLine() => !Talks || rnd.Next(3) != 0 ? null : Pick(new[]
        {
            L.J("Es schneit. Die Quote schneit leider nicht vom Himmel.", "It's snowing. Sadly, the quota doesn't fall from the sky."),
            L.J("Zieht euch warm an. Die Firma zahlt keine Heizung.", "Dress warmly. The Company doesn't pay for heating."),
            L.J("Alle Jahre wieder: Schrott sammeln im Schnee.", "It's that time of year again: collecting scrap in the snow."),
            L.J("Falls ihr einen Mann mit Sack trefft: Vielleicht ist es nur ein Plünderkäfer.", "If you meet someone carrying a sack, it may just be a Hoarding Bug."),
        });

        /// <summary>Host: beim Abheben mit Beute, etwa jedes zweite Mal.</summary>
        internal static string TakeoffLine() => !Talks || rnd.Next(2) != 0 ? null : Pick(new[]
        {
            L.J("Der Schlitten ist beladen.", "The sleigh is loaded."),
            L.J("Eine schöne Bescherung.", "A fine haul of presents."),
            L.J("Mehr Geschenke, als die Firma verdient.", "More presents than the Company deserves."),
        });

        /// <summary>Host: wenn die Quote voll ist.</summary>
        internal static string QuotaLine() => !Talks ? null : Pick(new[]
        {
            L.J("Das ist wie Weihnachten.", "It feels like Christmas."),
            L.J("Ihr steht dieses Jahr auf der braven Liste.", "You're on the nice list this year."),
        });

        private const string GreetPref = "LethalFlow_Weihnachtsgruss";
        /// <summary>Vom 24. bis 26. Dezember einmal am Tag, sonst null.</summary>
        internal static string DailyGreeting()
        {
            var d = DateTime.Now;
            if (!Talks || d.Month != 12 || d.Day < 24 || d.Day > 26) return null;
            string today = d.ToString("yyyy-MM-dd");
            if (PlayerPrefs.GetString(GreetPref, "") == today) return null;
            PlayerPrefs.SetString(GreetPref, today);
            return L.J("Frohe Weihnachten! Schön, dass du heute da bist.", "Merry Christmas! Good to have you here today.");
        }
    }

    internal sealed class WinterRunner : MonoBehaviour
    {
        private float slow;

        private void Update()
        {
            var sor = StartOfRound.Instance;
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            bool run = sor != null && me != null && WinterLook.Running;
            try
            {
                if (run) SnowAir.Tick(sor, me); else SnowAir.Off();
                LightChain.Blink();
                SnowSteps.Tick(run);
                if (Time.unscaledTime < slow) return;
                slow = Time.unscaledTime + 0.5f;
                ShipDeco.Refresh(sor, run);
                SnowGround.Refresh(sor, run);
                SnowCover.Refresh(sor, run);
                RocketSong.Refresh(run);
            }
            catch (Exception e)
            {
                LethalFlowPlugin.Log.LogError("Winterlook bleibt bis zum Neustart aus: " + e);
                try { SnowAir.Off(); SnowSteps.Tick(false); ShipDeco.Refresh(sor, false); SnowGround.Refresh(sor, false); SnowCover.Refresh(sor, false); RocketSong.Refresh(false); } catch { }
                enabled = false;
            }
        }

        private void LateUpdate() => SnowCover.Follow(StartOfRound.Instance);   // die Kamera steht jetzt für dieses Bild
    }

    internal static class WinterAssets
    {
        private static string Dir => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "winter");
        internal static string File(string name) => System.IO.Path.Combine(Dir, name);
        internal static Material Template => Gameplay.Scrap.OwnScrap.Template;

        internal static Texture2D Png(string name, FilterMode filter)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!ImageConversion.LoadImage(t, System.IO.File.ReadAllBytes(File(name)))) throw new Exception("Bild nicht lesbar: " + name);
            t.name = "LFWinter_" + name; t.filterMode = filter; t.wrapMode = TextureWrapMode.Repeat; t.anisoLevel = 8;
            Object.DontDestroyOnLoad(t);
            return t;
        }

        private static Texture2D snow, mask;
        internal static Texture2D Snow => snow != null ? snow : snow = Png("schnee.png", FilterMode.Bilinear);

        /// <summary>Neutrale HDRP-Maske: kein Metall, volle Umgebung, matt.</summary>
        internal static Texture2D Mask
        {
            get
            {
                if (mask != null) return mask;
                mask = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { name = "LFWinterMaske" };
                var c = new Color(0f, 1f, 0.5f, 0.15f);
                mask.SetPixels(new[] { c, c, c, c });
                mask.Apply();
                Object.DontDestroyOnLoad(mask);
                return mask;
            }
        }

        /// <summary>Das Gitter-Material des Laufstegs: matt, mit ausgeschnittenem Alpha.</summary>
        internal static Material Cutout(StartOfRound sor, Texture2D tex)
        {
            Renderer cat = null;
            foreach (var r in sor.elevatorTransform.GetComponentsInChildren<Renderer>(true)) if (r.name == "CatwalkShip") { cat = r; break; }
            if (cat == null || cat.sharedMaterial == null) return null;
            var m = new Material(cat.sharedMaterial) { name = "LFWinterAusschnitt" };
            m.SetTexture("_BaseColorMap", tex); m.SetTexture("_MainTex", tex); m.SetTexture("_NormalMap", null);
            m.SetTextureScale("_BaseColorMap", Vector2.one); m.SetTextureScale("_MainTex", Vector2.one);
            m.SetColor("_BaseColor", Color.white); m.SetColor("_Color", Color.white);
            m.SetFloat("_Smoothness", 0.1f); m.SetFloat("_Metallic", 0f);
            return m;
        }
    }
}

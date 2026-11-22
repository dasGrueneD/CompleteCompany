// Mitspieler-Einstellungen nur auf diesem PC (eigener Code, 0.23):
// eigener Name pro Mitspieler (Jarvis hört darauf und spricht ihn so aus) und Lautstärke seines Jarvis.
// Gespeichert in LocalLow\ZeekerssRBLX\Lethal Company\lethalflow.persoenlich.cfg (nicht im Profil, damit es beim Teilen nicht mitwandert).

using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using UnityEngine;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Mates
    {
        internal const string Section = "Mitspieler";
        private static ConfigFile personal;

        internal static ConfigFile Personal =>
            personal ?? (personal = new ConfigFile(Path.Combine(Application.persistentDataPath, LethalFlowPlugin.Guid + ".persoenlich.cfg"), true));

        private static string Key(PlayerControllerB p)
        {
            if (p.playerSteamId != 0) return p.playerSteamId.ToString();
            var sb = new System.Text.StringBuilder();
            foreach (var c in p.playerUsername ?? "") if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.Length > 0 ? sb.ToString() : "Spieler" + p.playerClientId;
        }

        internal static ConfigEntry<string> NameEntry(PlayerControllerB p) =>
            Personal.Bind(Section, Key(p) + " Name", "", $"Eigener Name für {p.playerUsername}, nur auf deinem PC. Jarvis hört darauf und nennt ihn so (leer = sein Rufname oder Steam-Name).");

        internal static ConfigEntry<float> JarvisEntry(PlayerControllerB p) =>
            Personal.Bind(Section, Key(p) + " Jarvis", 1f, new ConfigDescription($"Lautstärke des Jarvis von {p.playerUsername} bei dir (1 = normal).", new AcceptableValueRange<float>(0f, 2f)));

        internal static string LocalName(PlayerControllerB p)
        {
            if (p == null) return null;
            try
            {
                var n = (NameEntry(p).Value ?? "").Trim();
                if (n.Length > 24) n = n.Substring(0, 24);
                return n.Length > 0 ? n : null;
            }
            catch { return null; }
        }

        internal static float JarvisVolume(PlayerControllerB p)
        {
            try { return p == null ? 1f : Mathf.Clamp(JarvisEntry(p).Value, 0f, 2f); } catch { return 1f; }
        }

        /// <summary>Anzeigename in Liste und Chat: eigener Name, sonst Steam-Name.</summary>
        internal static string Display(PlayerControllerB p) => LocalName(p) ?? p?.playerUsername ?? "?";
    }
}

// Test-Werkzeuge (Haltungs-Editor F8, Items spawnen F9, Menüseite „Beta-Werkzeuge“) nur mit Schlüssel-Datei:
// LocalLow\ZeekerssRBLX\Lethal Company\lethalflow.test-schluessel.txt. Im Code steht nur der SHA-256-Prüfwert,
// der Schlüssel selbst gehört nicht ins Repo. Ohne gültige Datei gibt es Tasten und Menüseite nicht.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal static class TestTools
    {
        private const string KeyHash = "83baa929c5e5defac73d1d10cb712f834cefa4eb39950e7b9645ee312db6e064";
        private static bool? unlocked;

        internal static bool Unlocked => unlocked ?? (unlocked = Check()).Value;

        private static bool Check()
        {
            try
            {
                var path = Path.Combine(Application.persistentDataPath, LethalFlowPlugin.Guid + ".test-schluessel.txt");
                if (!File.Exists(path)) return false;
                using (var sha = SHA256.Create())
                {
                    var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(File.ReadAllText(path).Trim()))).Replace("-", "");
                    bool ok = string.Equals(hash, KeyHash, StringComparison.OrdinalIgnoreCase);
                    LethalFlowPlugin.Log.LogInfo(ok ? "Test-Werkzeuge freigeschaltet." : "Test-Werkzeuge: Schlüssel-Datei ist ungültig.");
                    return ok;
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Test-Werkzeuge: Schlüssel-Datei nicht lesbar: " + e.Message); return false; }
        }
    }
}

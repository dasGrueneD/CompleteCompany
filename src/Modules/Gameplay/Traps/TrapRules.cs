// Fallen treffen Monster – Regeln (ersetzt die ~250 Einzel-Einträge von FairAI durch Klassen).
//
// Zwei Fragen pro Monster:
//  1. Kann es sterben? (EnemyType.canDie, kennt das Spiel für jedes Monster, auch aus anderen Mods)
//  2. Hat es einen Körper am Boden? (nur dann Minen und Treibsand; kleine Ausnahmeliste)
// Werte des HOSTS gelten für alle (Host-Sync). Ohne Host mit LethalFlow: alles aus = Vanilla.

using System.Collections.Generic;
using BepInEx.Configuration;
using LethalFlow.Net;

namespace LethalFlow.Modules.Gameplay.Traps
{
    internal static class TrapRules
    {
        private const string S = "Fallen treffen Monster";

        // Aktuelle Werte (nach jedem Host-Sync neu gelesen, damit Geschütze pro Frame keine Config-Suche machen)
        internal static bool MortalTurret, MortalMine, MortalSand, ImmortalTriggers;
        internal static int TurretDamage;
        internal static float SinkTime, SandSpeed;

        private static ConfigEntry<string> noGround, never;
        private static string[] noGroundTokens = new string[0], neverTokens = new string[0];
        private static readonly Dictionary<EnemyType, int> kinds = new Dictionary<EnemyType, int>();
        private const int Mortal = 1, Ground = 2, Never = 4;

        internal static void Bind()
        {
            Reg("Geschütze treffen sterbliche Monster", 1f, "1 = Geschütze zielen auf Monster, die sterben können, und machen Schaden.");
            Reg("Minen für sterbliche Monster", 1f, "1 = Monster mit Körper am Boden lösen Minen aus (die Explosion selbst ist Vanilla).");
            Reg("Treibsand tötet sterbliche Monster", 1f, "1 = Monster, die sterben können, versinken im Treibsand.");
            Reg("Unsterbliche lösen Fallen aus", 0f, "1 = auch unsterbliche Monster (Coil-Head, Jester ...) werden anvisiert, lösen Minen aus und werden im Treibsand gebremst. Schaden bekommen sie nie.");
            Reg("Geschütz-Schaden pro Schuss", 1f, "Schaden pro Schuss an Monstern (Schaufel = 1, ein Geschütz feuert etwa 5x pro Sekunde).");
            Reg("Treibsand Zeit bis versunken", 5f, "Sekunden im Treibsand, bis ein sterbliches Monster versinkt.");
            Reg("Treibsand Tempo in Prozent", 33f, "Wie schnell Monster im Treibsand noch laufen (100 = normal).");
            noGround = LethalFlowPlugin.Cfg.Bind(S, "Ohne Körper am Boden", "Leviathan, SandWorm, Girl, Bees, FlowerSnake, Doublewing, Manticoil",
                "Monster (Name oder Teil davon, mit Komma getrennt), die keine Minen und keinen Treibsand auslösen. Gilt für jeden Spieler selbst, im Profil gleich lassen.");
            never = LethalFlowPlugin.Cfg.Bind(S, "Nie beeinflussen", "",
                "Monster (Name oder Teil davon, mit Komma getrennt), die von gar keiner Falle betroffen sind.");
            noGround.SettingChanged += (_, __) => ParseLists();
            never.SettingChanged += (_, __) => ParseLists();
            ParseLists();
            HostSync.OnSynced += Refresh;
            Refresh();
        }

        private static void Reg(string key, float def, string desc)
        {
            var e = LethalFlowPlugin.Cfg.Bind(S, key, def, "[Host] " + desc);
            HostSync.Register("traps." + key, () => e.Value, 0f);
        }

        private static void Refresh()
        {
            MortalTurret = HostSync.GetBool("traps.Geschütze treffen sterbliche Monster");
            MortalMine = HostSync.GetBool("traps.Minen für sterbliche Monster");
            MortalSand = HostSync.GetBool("traps.Treibsand tötet sterbliche Monster");
            ImmortalTriggers = HostSync.GetBool("traps.Unsterbliche lösen Fallen aus");
            TurretDamage = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(HostSync.Get("traps.Geschütz-Schaden pro Schuss")), 0, 100);
            SinkTime = UnityEngine.Mathf.Max(0.5f, HostSync.Get("traps.Treibsand Zeit bis versunken"));
            SandSpeed = UnityEngine.Mathf.Clamp(HostSync.Get("traps.Treibsand Tempo in Prozent"), 0f, 100f) / 100f;
        }

        private static void ParseLists()
        {
            noGroundTokens = Tokens(noGround.Value);
            neverTokens = Tokens(never.Value);
            kinds.Clear();
        }

        private static string[] Tokens(string list)
        {
            var result = new List<string>();
            foreach (var part in list.Split(','))
            {
                var t = Normalize(part);
                if (t.Length > 0) result.Add(t);
            }
            return result.ToArray();
        }

        private static string Normalize(string s) => s.Replace(" ", "").Replace("-", "").ToLowerInvariant();

        private static bool Matches(string[] tokens, string enemyName, string typeName)
        {
            foreach (var t in tokens)
                if (enemyName.Contains(t) || typeName.Contains(t)) return true;
            return false;
        }

        private static int Kind(EnemyAI e)
        {
            var type = e.enemyType;
            if (type == null) return Never;
            if (kinds.TryGetValue(type, out int k)) return k;
            string name = Normalize(type.enemyName ?? ""), typeName = e.GetType().Name.ToLowerInvariant();
            k = (type.canDie ? Mortal : 0)
              | (Matches(noGroundTokens, name, typeName) ? 0 : Ground)
              | (Matches(neverTokens, name, typeName) ? Never : 0);
            kinds[type] = k;
            return k;
        }

        private static bool Alive(EnemyAI e) => e != null && !e.isEnemyDead;

        internal static bool CanTarget(EnemyAI e)
        {
            if (!Alive(e)) return false;
            int k = Kind(e);
            if ((k & Never) != 0) return false;
            return (k & Mortal) != 0 ? MortalTurret : ImmortalTriggers;
        }

        internal static bool CanDamage(EnemyAI e) => MortalTurret && Alive(e) && (Kind(e) & (Mortal | Never)) == Mortal;

        internal static bool ExplosionHurts(EnemyAI e) => MortalMine && Alive(e) && (Kind(e) & (Mortal | Never)) == Mortal;

        internal static bool TriggersMine(EnemyAI e)
        {
            if (!Alive(e)) return false;
            int k = Kind(e);
            if ((k & Never) != 0 || (k & Ground) == 0) return false;
            return (k & Mortal) != 0 ? MortalMine : ImmortalTriggers;
        }

        /// <summary>0 = Treibsand egal, 1 = nur bremsen, 2 = bremsen und versinken lassen.</summary>
        internal static int Quicksand(EnemyAI e)
        {
            if (!Alive(e)) return 0;
            int k = Kind(e);
            if ((k & Never) != 0 || (k & Ground) == 0) return 0;
            if ((k & Mortal) != 0) return MortalSand ? 2 : 0;
            return ImmortalTriggers ? 1 : 0;
        }
    }
}

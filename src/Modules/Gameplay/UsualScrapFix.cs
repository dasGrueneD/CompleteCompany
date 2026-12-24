// Fix für UsualScrap 2.0.7 (etherealemil): FuelCylinder (Gasflasche) im Multiplayer
//
// Problem (11.10.2026 in Nates Lobby: 4224 Fehler in einer Sitzung): Die Gasflasche schreibt auf JEDEM Client
// Netzwerk-Variablen, die nur der Host schreiben darf (currentEffectTime / startingEffectTime in der
// Pitch-Animation, jeden Frame; defusalActive beim Ablegen). Jeder Versuch erzeugt einen Fehler im Log,
// und das jeden Frame, solange die Flasche brennt.
//
// Lösung: Diese Schreibzugriffe werden nur noch auf dem Host ausgeführt. Die Clients bekommen die Werte
// ohnehin automatisch vom Host (der dieselbe Animation laufen lässt), Aussehen und Ablauf bleiben gleich.
// 1.7.3 dazu: die Schere (SizableScissors). GrabItem startet die Verletzungs-Schleife nur beim Spieler, der sie aufhebt;
// DiscardItem läuft aber bei allen und stoppt sie ungeprüft. Bei allen anderen war sie nie gestartet → NullReferenceException
// beim Ablegen und Werfen. Die übrigen UsualScrap-Skripte prüfen vorher selbst (durchgesehen in 2.0.7).
//
// UsualScrap selbst bleibt installiert (Items, Modelle, Netzwerk-IDs) – das hier ist nur die Reparatur.
// Muss bei ALLEN Spielern laufen, die Client sein können (also alle).

using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class UsualScrapFix
    {
        private static int sites;

        internal static void Install()
        {
            Scissors();
            var type = AccessTools.TypeByName("UsualScrap.Behaviors.FuelCylinderScript");
            if (type == null) { LethalFlowPlugin.Log.LogInfo("UsualScrap nicht installiert – Fix übersprungen."); return; }
            if (!LethalFlowPlugin.Enabled("UsualScrap Gasflaschen-Fix", "Verhindert Fehler-Spam bei Clients durch die Gasflasche (FuelCylinder) aus UsualScrap.")) return;

            var tp = new HarmonyMethod(typeof(UsualScrapFix), nameof(Transpiler));
            var drop = AccessTools.Method(type, "DropAndShipUpdate");
            var pitch = AccessTools.Method(type, "Pitch");
            if (drop != null) LethalFlowPlugin.H.Patch(drop, transpiler: tp);
            if (pitch != null) LethalFlowPlugin.H.Patch(AccessTools.EnumeratorMoveNext(pitch), transpiler: tp);
            if (sites == 0) LethalFlowPlugin.Log.LogWarning("UsualScrap-Fix: keine Schreibstellen gefunden (andere UsualScrap-Version?) – wirkungslos.");
            else LethalFlowPlugin.Log.LogInfo($"UsualScrap-Fix: {sites} Schreibstellen der Gasflasche nur noch beim Host.");
        }

        private static void Scissors()
        {
            var type = AccessTools.TypeByName("UsualScrap.Behaviors.SizableScissorsScript");
            var discard = type != null ? AccessTools.DeclaredMethod(type, "DiscardItem") : null;
            if (discard == null) return;
            if (!LethalFlowPlugin.Enabled("UsualScrap Scheren-Fix", "Verhindert den Fehler beim Ablegen und Werfen der Schere (SizableScissors) aus UsualScrap.")) return;
            LethalFlowPlugin.H.Patch(discard, transpiler: new HarmonyMethod(typeof(UsualScrapFix), nameof(StopTranspiler)));
            if (stops == 0) LethalFlowPlugin.Log.LogWarning("UsualScrap-Fix: Schere hat keine passende Stelle (andere UsualScrap-Version?) – wirkungslos.");
            else LethalFlowPlugin.Log.LogInfo("UsualScrap-Fix: Schere lässt sich ohne Fehler ablegen.");
        }

        private static int stops;
        private static IEnumerable<CodeInstruction> StopTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var stop = AccessTools.Method(typeof(MonoBehaviour), nameof(MonoBehaviour.StopCoroutine), new[] { typeof(Coroutine) });
            foreach (var ins in instructions)
            {
                if (ins.operand is MethodInfo m && m == stop) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(UsualScrapFix), nameof(StopSafe)); stops++; }
                yield return ins;
            }
        }

        public static void StopSafe(MonoBehaviour owner, Coroutine c) { if (c != null) owner.StopCoroutine(c); }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var ins in instructions)
            {
                if (ins.operand is MethodInfo m && (ins.opcode == OpCodes.Callvirt || ins.opcode == OpCodes.Call))
                {
                    bool isSet = m.Name == "set_Value";
                    if (isSet && m.DeclaringType == typeof(NetworkVariable<float>)) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(UsualScrapFix), nameof(SetFloat)); sites++; }
                    else if (isSet && m.DeclaringType == typeof(NetworkVariable<bool>)) { ins.opcode = OpCodes.Call; ins.operand = AccessTools.Method(typeof(UsualScrapFix), nameof(SetBool)); sites++; }
                }
                yield return ins;
            }
        }

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        public static void SetFloat(NetworkVariable<float> v, float value) { if (IsServer) v.Value = value; }
        public static void SetBool(NetworkVariable<bool> v, bool value) { if (IsServer) v.Value = value; }
    }
}

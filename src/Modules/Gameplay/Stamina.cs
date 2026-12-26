// Gameplay-Modul: Ausdauer, Tempo und Tragegewicht
// Ersetzt BetterStamina 1.4.x (FlipMods). Gleiche Einstellungen (Werte aus eurer bisherigen BetterStamina-Config
// übernommen), die Werte des HOSTS gelten für alle (Host-Sync).
//
// Repariert gegenüber dem Original (eigene Korrekturen):
// 1. Drinnen/Draußen-Multiplikatoren waren vertauscht (Verbrauch nutzte "Regen", Regen nutzte "Verbrauch").
// 2. Das Tragegewicht wurde für ALLE Spieler durch das Gewicht des LOKALEN Spielers ersetzt (z. B. beim
//    Wegschieben anderer Spieler). Jetzt wird jeder Spieler mit seinem eigenen Gewicht gerechnet.
// 3. Der Sprint-Wert 2,25 wurde überall im Code ersetzt, auch in der Rechnung für Betrunken/Gift.
//    Jetzt nur noch an der einen Stelle, an der das Sprinttempo steht.
// 4. Tempo-Rechnung nur noch für den eigenen Spieler statt für alle 12 Spieler-Objekte pro Frame.

using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal static class Stamina
    {
        private const float VanillaSprint = 2.25f, VanillaCrouch = 0.6666666f;
        private static readonly AccessTools.FieldRef<PlayerControllerB, bool> isWalking = AccessTools.FieldRefAccess<PlayerControllerB, bool>("isWalking");
        private static readonly AccessTools.FieldRef<PlayerControllerB, float> movementSpeed = AccessTools.FieldRefAccess<PlayerControllerB, float>("movementSpeed");
        private static readonly AccessTools.FieldRef<PlayerControllerB, float> sprintMultiplier = AccessTools.FieldRefAccess<PlayerControllerB, float>("sprintMultiplier");

        private static float savedSpeed, savedClimb, prevSprintMeter = -1f, prevJumpMeter = -1f;
        private static bool speedSaved;

        /// <summary>1.5.x: Zusatz-Faktoren anderer Module (Chronos, Blumen-Herz) für Laufen (x) und Klettern (y).
        /// Laufen über die EINE Sicherung hier, statt dass jedes Modul selbst speichert und zurücksetzt:
        /// Harmony ruft Postfixe in derselben Reihenfolge wie Prefixe auf (nicht umgekehrt), zwei eigene
        /// Sicherungen ergaben pro Frame Faktor 0,99 beim Ducken -> Tempo lief gegen 0 (Chronos-Bug 1.4.4).</summary>
        internal static readonly List<System.Func<PlayerControllerB, Vector2>> SpeedFactors = new List<System.Func<PlayerControllerB, Vector2>>();
        internal static bool Installed;

        private static Vector2 Extra(PlayerControllerB p)
        {
            var f = Vector2.one;
            foreach (var fn in SpeedFactors)
            {
                try { var v = fn(p); f.x *= v.x; f.y *= v.y; } catch { }
            }
            return f;
        }

        private static void Reg(string section, string key, float def, float neutral, string desc)
        {
            var e = LethalFlowPlugin.Cfg.Bind(section, key, def, "[Host] " + desc);
            HostSync.Register("stamina." + key, () => e.Value, neutral);
        }
        private static float V(string key)
        {
            // 0.69 Skill-Tree (Ast Körper): mit Skill-Tree gelten Vanilla-Werte, die Skills verbessern sie.
            if (Skills.Skills.Active)
                switch (key)
                {
                    case "Verbrauch Sprinten": return Skills.Skills.Value("KOE-1", 1f, 0.85f, 0.75f, 0.65f);
                    case "Regen Stehen": return Skills.Skills.Value("KOE-2", 1f, 1.2f, 1.4f, 1.6f);
                    case "Regen Gehen": return Skills.Skills.Value("KOE-2", 1f, 1.1f, 1.25f, 1.4f);
                    case "Tragegewicht-Strafe": return Skills.Skills.Value("KOE-3", 1f, 0.85f, 0.7f, 0.5f);
                    case "Verbrauch Springen": return Skills.Skills.Value("KOE-4", 1f, 0.75f, 0.75f, 0.75f);
                    case "Sprungkraft": return Skills.Skills.Value("KOE-4", 1f, 1f, 1.15f, 1.3f);
                    case "Sprinten": return Skills.Skills.Value("KOE-5", VanillaSprint, 2.4f, 2.55f);
                    case "Sofort-Sprint": return Skills.Skills.Value("KOE-5", 0f, 0f, 1f);
                    case "Leiter": return Skills.Skills.Value("KOE-6", 1f, 1.2f, 1.2f);
                    case "Leiter sprinten": return Skills.Skills.Value("KOE-6", 1f, 1f, 1.5f);
                }
            return HostSync.Get("stamina." + key);
        }

        /// <summary>0.69 Skill Poseidon (NEU-3): schneller im Wasser.</summary>
        private static float WaterFactor(PlayerControllerB p)
        {
            if (!Skills.Skills.Active) return 1f;
            bool inWater = p.isUnderwater || (p.isMovementHindered > 0 && p.underwaterCollider != null);
            return inWater ? Skills.Skills.Value("NEU-3", 1f, 1.25f, 1.5f, 1.75f) : 1f;
        }

        internal static void Install()
        {
            // Standardwerte = eure bisherige BetterStamina-Config
            Reg("Ausdauer", "Tragegewicht-Strafe", 0.5f, 1f, "Wie stark Gewicht bremst (1 = Vanilla, 0,5 = halb so stark).");
            Reg("Ausdauer", "Verbrauch Sprinten", 0.75f, 1f, "Ausdauerverbrauch beim Sprinten (1 = Vanilla).");
            Reg("Ausdauer", "Verbrauch Springen", 0.75f, 1f, "Ausdauerverbrauch beim Springen (1 = Vanilla).");
            Reg("Ausdauer", "Verbrauch Betrunken", 1f, 1f, "Zusätzlicher Faktor auf den Verbrauch, wenn betrunken.");
            Reg("Ausdauer", "Regen Stehen", 1.4f, 1f, "Ausdauer-Erholung im Stehen (1 = Vanilla).");
            Reg("Ausdauer", "Regen Gehen", 1.25f, 1f, "Ausdauer-Erholung beim Gehen (1 = Vanilla).");
            Reg("Ausdauer", "Regen Ducken", 1.2f, 1f, "Zusätzlicher Faktor auf die Erholung beim Ducken.");
            Reg("Ausdauer", "Regen Betrunken", 1f, 1f, "Zusätzlicher Faktor auf die Erholung, wenn betrunken.");
            Reg("Ausdauer", "Regen drinnen", 1f, 1f, "Erholung im Gebäude (1 = gleich).");
            Reg("Ausdauer", "Regen draußen", 1f, 1f, "Erholung draußen (1 = gleich).");
            Reg("Ausdauer", "Verbrauch drinnen", 1f, 1f, "Verbrauch im Gebäude (1 = gleich).");
            Reg("Ausdauer", "Verbrauch draußen", 1f, 1f, "Verbrauch draußen (1 = gleich).");
            Reg("Tempo", "Gehen", 1f, 1f, "Lauftempo (1 = Vanilla).");
            Reg("Tempo", "Ducken", 0.66f, VanillaCrouch, "Tempo beim Ducken (Vanilla 0,666).");
            Reg("Tempo", "Sprinten", 2.25f, VanillaSprint, "Sprint-Multiplikator (Vanilla 2,25).");
            Reg("Tempo", "Leiter", 1f, 1f, "Klettertempo auf Leitern (1 = Vanilla).");
            Reg("Tempo", "Leiter sprinten", 1.5f, 1f, "Faktor, wenn man auf der Leiter sprintet.");
            Reg("Tempo", "Betrunken", 1f, 1f, "Tempo-Faktor, wenn betrunken.");
            Reg("Tempo", "Drinnen", 1f, 1f, "Tempo im Gebäude.");
            Reg("Tempo", "Draußen", 1f, 1f, "Tempo draußen.");
            Reg("Tempo", "Sofort-Sprint", 0f, 0f, "1 = Sprinttempo sofort statt Beschleunigen (0 = Vanilla).");
            Reg("Springen", "Sprungkraft", 1f, 1f, "Sprungkraft (1 = Vanilla).");

            var t = typeof(Stamina);
            var update = AccessTools.Method(typeof(PlayerControllerB), "Update");
            var late = AccessTools.Method(typeof(PlayerControllerB), "LateUpdate");
            var jump = AccessTools.Method(typeof(PlayerControllerB), "Jump_performed");
            var H = LethalFlowPlugin.H;
            H.Patch(update, prefix: new HarmonyMethod(t, nameof(UpdatePrefix)), postfix: new HarmonyMethod(t, nameof(UpdatePostfix)), transpiler: new HarmonyMethod(t, nameof(UpdateTranspiler)));
            H.Patch(late, prefix: new HarmonyMethod(t, nameof(LatePrefix)), postfix: new HarmonyMethod(t, nameof(LatePostfix)), transpiler: new HarmonyMethod(t, nameof(WeightTranspiler)));
            H.Patch(jump, prefix: new HarmonyMethod(t, nameof(JumpPrefix)), postfix: new HarmonyMethod(t, nameof(JumpPostfix)));
            Installed = true;
            HostSync.OnSynced += ApplyJumpForce;
            Skills.Skills.Changed += ApplyJumpForce;   // 0.69: Sprungfeder wirkt sofort nach dem Kauf
            LethalFlowPlugin.Log.LogInfo($"Ausdauer: aktiv (Gewicht-Stellen umgestellt: {weightSites}, Sprint-Stelle: {sprintSites}).");
        }

        // ---------- Sprungkraft (einmal pro Verbindung, wie im Original) ----------
        private static float baseJumpForce = -1f;
        private static void ApplyJumpForce()
        {
            var p = StartOfRound.Instance?.localPlayerController;
            if (p == null) return;
            if (baseJumpForce < 0f) baseJumpForce = p.jumpForce;
            p.jumpForce = baseJumpForce * Mathf.Pow(V("Sprungkraft"), 0.55f);
        }

        private static bool IsLocal(PlayerControllerB p) => p != null && p.isPlayerControlled && p == StartOfRound.Instance?.localPlayerController;

        // ---------- Tempo (Update) ----------
        public static void UpdatePrefix(PlayerControllerB __instance)
        {
            speedSaved = false;
            if (!IsLocal(__instance)) return;
            bool synced = HostSync.Synced;
            var factor = Extra(__instance);
            if (!synced && factor == Vector2.one) return;
            ref float speed = ref movementSpeed(__instance);
            savedSpeed = speed; savedClimb = __instance.climbSpeed; speedSaved = true;
            speed *= factor.x;
            __instance.climbSpeed *= factor.y;
            if (!synced) return;

            speed *= V("Gehen");
            if (__instance.isCrouching) speed *= V("Ducken") / VanillaCrouch;
            speed *= __instance.isInsideFactory ? V("Drinnen") : V("Draußen");
            speed *= WaterFactor(__instance);
            __instance.climbSpeed *= V("Leiter");
            if (__instance.isClimbingLadder && __instance.isSprinting) __instance.climbSpeed *= V("Leiter sprinten");
            if (__instance.drunkness > 0f) { speed *= V("Betrunken"); __instance.climbSpeed *= V("Betrunken"); }

            float sprint = V("Sprinten");
            bool instant = V("Sofort-Sprint") > 0.5f;
            if (sprint != VanillaSprint || instant)
            {
                ref float sm = ref sprintMultiplier(__instance);
                float extra = Mathf.Max((sprint - VanillaSprint) / VanillaSprint, 0f);
                if (__instance.isSprinting) sm = Mathf.Lerp(sm, sprint, Time.deltaTime * extra * 0.5f);
                else if (instant) sm = 1f;
            }
        }

        public static void UpdatePostfix(PlayerControllerB __instance)
        {
            if (!speedSaved || !IsLocal(__instance)) return;
            movementSpeed(__instance) = savedSpeed;
            __instance.climbSpeed = savedClimb;
            speedSaved = false;
        }

        // ---------- Ausdauer (LateUpdate) ----------
        public static void LatePrefix(PlayerControllerB __instance)
        {
            prevSprintMeter = IsLocal(__instance) ? __instance.sprintMeter : -1f;
        }

        public static void LatePostfix(PlayerControllerB __instance)
        {
            if (prevSprintMeter < 0f || !HostSync.Synced || !IsLocal(__instance)) return;
            float delta = __instance.sprintMeter - prevSprintMeter;
            float f = 1f;
            bool inside = __instance.isInsideFactory;
            if (delta < 0f) // Verbrauch
            {
                if (__instance.isSprinting) f *= V("Verbrauch Sprinten");
                if (__instance.drunkness > 0f) f *= V("Verbrauch Betrunken");
                f *= inside ? V("Verbrauch drinnen") : V("Verbrauch draußen");
            }
            else if (delta > 0f) // Erholung
            {
                bool idle = !isWalking(__instance) && !__instance.isSprinting && !__instance.isClimbingLadder;
                f *= idle ? V("Regen Stehen") : V("Regen Gehen");
                if (__instance.isCrouching) f *= V("Regen Ducken");
                if (__instance.drunkness > 0f) f *= V("Regen Betrunken");
                f *= inside ? V("Regen drinnen") : V("Regen draußen");
            }
            if (f != 1f) __instance.sprintMeter = Mathf.Clamp(prevSprintMeter + delta * f, 0f, 1f);
        }

        // ---------- Springen ----------
        public static void JumpPrefix(PlayerControllerB __instance) { prevJumpMeter = IsLocal(__instance) ? __instance.sprintMeter : -1f; }

        public static void JumpPostfix(PlayerControllerB __instance)
        {
            if (prevJumpMeter < 0f || !HostSync.Synced || !IsLocal(__instance)) return;
            float delta = __instance.sprintMeter - prevJumpMeter;
            if (delta >= 0f) return;
            float f = V("Verbrauch Springen");
            if (__instance.drunkness > 0f) f *= V("Verbrauch Betrunken");
            f *= __instance.isInsideFactory ? V("Verbrauch drinnen") : V("Verbrauch draußen");
            if (f != 1f) __instance.sprintMeter = Mathf.Max(prevJumpMeter + delta * f, 0f);
        }

        // ---------- Tragegewicht + Sprinttempo (Transpiler) ----------
        private static readonly FieldInfo carryWeight = AccessTools.Field(typeof(PlayerControllerB), nameof(PlayerControllerB.carryWeight));
        private static readonly FieldInfo sprintMult = AccessTools.Field(typeof(PlayerControllerB), "sprintMultiplier");
        private static int weightSites, sprintSites;

        public static float AdjustedWeight(PlayerControllerB p)
        {
            float w = p.carryWeight;
            if (!HostSync.Synced) return w;
            return (w - 1f) * V("Tragegewicht-Strafe") + 1f;
        }

        public static float SprintTarget() => HostSync.Synced ? V("Sprinten") : VanillaSprint;

        public static IEnumerable<CodeInstruction> WeightTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var call = AccessTools.Method(typeof(Stamina), nameof(AdjustedWeight));
            foreach (var ins in instructions)
            {
                if (ins.opcode == OpCodes.Ldfld && ins.operand is FieldInfo f && f == carryWeight)
                {
                    // Instanz liegt schon auf dem Stack → statt Feld lesen: AdjustedWeight(instanz)
                    ins.opcode = OpCodes.Call; ins.operand = call; weightSites++;
                }
                yield return ins;
            }
        }

        public static IEnumerable<CodeInstruction> UpdateTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var call = AccessTools.Method(typeof(Stamina), nameof(SprintTarget));
            CodeInstruction prev = null;
            foreach (var ins in WeightTranspiler(instructions))
            {
                // Nur Mathf.Lerp(sprintMultiplier, 2.25f, …) – nicht die 2,25 in der Betrunken/Gift-Rechnung
                if (ins.opcode == OpCodes.Ldc_R4 && ins.operand is float c && c == VanillaSprint
                    && prev != null && prev.opcode == OpCodes.Ldfld && prev.operand is FieldInfo pf && pf == sprintMult)
                {
                    ins.opcode = OpCodes.Call; ins.operand = call; sprintSites++;
                }
                prev = ins;
                yield return ins;
            }
        }
    }
}

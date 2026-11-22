// Fix-Modul: Nahkampf (0.28, ersetzt MeleeFixes 1.5.0 von ButteryStancakes, Code weitgehend übernommen).
// - Schaufel bleibt nicht mehr hängen, wenn jemand mitten im Schwung stirbt.
// - Treffer-Effekte (Schaufel-Abprallen, Messer-Blut) nur noch bei echten Treffern; jedes Ziel nur einmal pro Schlag.
// - Kein teures FindObjectOfType<RoundManager>() mehr bei jedem Treffer-Sound (weniger Ruckler im Kampf).
// - Schrotflinte: Schaden auf mehrere Monster gleichmäßiger, Ohrenklingeln aus nächster Nähe richtig.
// Rein lokal (wirkt auf eigene Schläge/Schüsse), kein Netzwerk.

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Fixes
{
    internal static class MeleeFixes
    {
        private static readonly FieldInfo ShovelHits = AccessTools.Field(typeof(Shovel), "objectsHitByShovelList");
        private static readonly FieldInfo KnifeHits = AccessTools.Field(typeof(KnifeItem), "objectsHitByKnifeList");
        private static readonly FieldInfo EnemyColliders = AccessTools.Field(typeof(ShotgunItem), "enemyColliders");
        private static readonly MethodInfo FindRoundManager = AccessTools.Method(typeof(Object), "FindObjectOfType", null, new[] { typeof(RoundManager) });
        private static readonly MethodInfo RoundManagerInstance = AccessTools.DeclaredPropertyGetter(typeof(RoundManager), "Instance");

        internal static void Install()
        {
            var h = LethalFlowPlugin.H;
            var hit = new HarmonyMethod(typeof(MeleeFixes), nameof(TransHit)) { priority = Priority.First };
            h.Patch(AccessTools.Method(typeof(Shovel), "HitShovel"), transpiler: hit);
            h.Patch(AccessTools.Method(typeof(KnifeItem), "HitKnife"), transpiler: hit);
            h.Patch(AccessTools.Method(typeof(Shovel), "ItemActivate"), prefix: new HarmonyMethod(typeof(MeleeFixes), nameof(ShovelActivate)));
            h.Patch(AccessTools.Method(typeof(ShotgunItem), "ShootGun"), transpiler: new HarmonyMethod(typeof(MeleeFixes), nameof(TransShoot)));
            LethalFlowPlugin.Log.LogInfo("Nahkampf-Fixes: aktiv.");
        }

        public static IEnumerable<CodeInstruction> TransHit(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            bool filtered = false;
            for (int i = 0; i < list.Count - 1; i++)
            {
                if (!filtered && list[i].opcode == OpCodes.Stfld && (Equals(list[i].operand, ShovelHits) || Equals(list[i].operand, KnifeHits)))
                {
                    list.InsertRange(i + 1, new[]
                    {
                        new CodeInstruction(OpCodes.Ldarg_0),
                        new CodeInstruction(OpCodes.Ldflda, list[i].operand),
                        new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MeleeFixes), nameof(FilterTargets))),
                    });
                    filtered = true;
                }
                else if (list[i].opcode == OpCodes.Call && Equals(list[i].operand, FindRoundManager))
                    list[i].operand = RoundManagerInstance;
            }
            if (!filtered) LethalFlowPlugin.Log.LogWarning("Nahkampf-Fixes: Trefferliste nicht gefunden (Spiel-Update?).");
            return list;
        }

        public static void FilterTargets(ref List<RaycastHit> hits)
        {
            var seen = new HashSet<IHittable>();
            for (int i = 0; i < hits.Count; i++)
            {
                if (!hits[i].transform.TryGetComponent<IHittable>(out var h)) continue;
                if (!seen.Add(h)) { hits.RemoveAt(i--); continue; }
                if (h is EnemyAICollisionDetect e && e.onlyCollideWhenGrounded && !e.alwaysAllowHitting) hits.RemoveAt(i--);
            }
        }

        public static void ShovelActivate(Shovel __instance, PlayerControllerB ___previousPlayerHeldBy, ref bool ___reelingUp)
        {
            if (___reelingUp && ___previousPlayerHeldBy != __instance.playerHeldBy)
            {
                ___reelingUp = false;
                LethalFlowPlugin.Log.LogInfo("Nahkampf-Fixes: hängende Schaufel wieder freigegeben.");
            }
        }

        public static IEnumerable<CodeInstruction> TransShoot(IEnumerable<CodeInstruction> instructions)
        {
            var list = instructions.ToList();
            bool ears = false;
            for (int i = 2; i < list.Count; i++)
            {
                if (!ears && list[i].opcode == OpCodes.Bge_Un && list[i - 2].opcode == OpCodes.Ldloc_2)
                {
                    int at = -1;
                    for (int j = i + 1; j < list.Count - 1; j++)
                    {
                        if (list[j + 1].opcode != OpCodes.Ldloc_2) continue;
                        if (at >= 0 && list[j].opcode == OpCodes.Br)
                        {
                            list.Insert(at, new CodeInstruction(OpCodes.Br, list[j].operand));
                            ears = true;
                            break;
                        }
                        if (at < 0 && list[j].opcode == OpCodes.Stloc_S) at = j + 1;
                    }
                }
                else if (list[i].opcode == OpCodes.Newarr && Equals(list[i].operand, typeof(RaycastHit)) && list[i - 1].opcode == OpCodes.Ldc_I4_S && System.Convert.ToInt32(list[i - 1].operand) == 10)
                    list[i - 1].operand = (sbyte)50;
                else if (list[i].opcode == OpCodes.Call && list[i].operand != null && list[i].operand.ToString().Contains("SphereCastNonAlloc"))
                {
                    list.InsertRange(i + 2, new[]
                    {
                        new CodeInstruction(OpCodes.Ldarg_1),
                        new CodeInstruction(OpCodes.Ldloca_S, list[i + 1].operand),
                        new CodeInstruction(OpCodes.Ldarg_0),
                        new CodeInstruction(OpCodes.Ldflda, EnemyColliders),
                        new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MeleeFixes), nameof(ShotgunPreProcess))),
                    });
                }
            }
            return list;
        }

        public static void ShotgunPreProcess(Vector3 shotgunPosition, ref int num, ref RaycastHit[] results)
        {
            int n = 0;
            var enemies = new HashSet<EnemyAI>();
            var invincible = new List<RaycastHit>();
            var sorted = results.Take(num).OrderBy(h => Vector3.Distance(shotgunPosition, h.point)).ToArray();
            for (int i = 0; i < num; i++)
            {
                if (!sorted[i].transform.TryGetComponent<EnemyAICollisionDetect>(out var c) || (c.onlyCollideWhenGrounded && !c.alwaysAllowHitting)) continue;
                var ai = c.mainScript;
                if (!enemies.Add(ai)) continue;
                if (!ai.enemyType.canDie || ai.enemyType.name == "DocileLocustBees") invincible.Add(sorted[i]);
                else if (!ai.isEnemyDead)
                {
                    results[n++] = sorted[i];
                    if (n == 10) { num = 10; return; }
                }
            }
            foreach (var h in invincible.OrderByDescending(x => x.transform.GetComponent<EnemyAICollisionDetect>().mainScript is BlobAI))
            {
                results[n++] = h;
                if (n == 10) { num = 10; return; }
            }
            num = n;
        }
    }
}

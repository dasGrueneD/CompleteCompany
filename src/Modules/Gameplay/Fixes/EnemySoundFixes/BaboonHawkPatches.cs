using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class BaboonHawkPatches
{
	[HarmonyPatch(typeof(BaboonBirdAI), "HitEnemy")]
	[HarmonyPostfix]
	private static void BaboonBirdAI_Post_HitEnemy(BaboonBirdAI __instance, bool playHitSFX)
	{
		if (playHitSFX && !((EnemyAI)__instance).isEnemyDead)
		{
			if (!((EnemyAI)__instance).isEnemyDead && (Object)(object)References.baboonTakeDamage != (Object)null)
			{
				((EnemyAI)__instance).creatureVoice.PlayOneShot(References.baboonTakeDamage);
				Plugin.Logger.LogDebug((object)"Baboon hawk: Ouch");
			}
			else if ((Object)(object)References.hitEnemyBody != (Object)null)
			{
				((EnemyAI)__instance).creatureSFX.PlayOneShot(References.hitEnemyBody);
			}
		}
	}

	[HarmonyPatch(typeof(BaboonBirdAI), "OnCollideWithEnemy")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> BaboonBirdAI_Trans_OnCollideWithEnemy(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		//IL_01aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Expected O, but got Unknown
		//IL_01bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c2: Expected O, but got Unknown
		//IL_01ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d0: Expected O, but got Unknown
		//IL_01d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01de: Expected O, but got Unknown
		//IL_00f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f7: Expected O, but got Unknown
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_0109: Expected O, but got Unknown
		//IL_0117: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		MethodInfo methodInfo = AccessTools.Method(typeof(Animator), "ResetTrigger", new Type[1] { typeof(string) }, (Type[])null);
		MethodInfo methodInfo2 = AccessTools.DeclaredPropertyGetter(typeof(RoundManager), "Instance");
		for (int i = 3; i < list.Count; i++)
		{
			if (list[i].opcode == OpCodes.Callvirt && (MethodInfo)list[i].operand == methodInfo)
			{
				for (int j = i + 1; j < list.Count; j++)
				{
					if (list[j].opcode == OpCodes.Call && (MethodInfo)list[j].operand == methodInfo2)
					{
						Label label = generator.DefineLabel();
						list[j].labels.Add(label);
						list.InsertRange(i - 3, (new CodeInstruction[3]
						{
							new CodeInstruction(OpCodes.Ldarg_2, (object)null),
							new CodeInstruction(OpCodes.Ldfld, (object)References.IS_ENEMY_DEAD),
							new CodeInstruction(OpCodes.Brtrue, (object)label)
						}));
						Plugin.Logger.LogDebug((object)"Transpiler (Baboon hawk): Don't play hit sound when attacking dead enemy (A)");
						i += 3;
						break;
					}
				}
			}
			else if (list[i].opcode == OpCodes.Callvirt && (MethodInfo)list[i].operand == References.HIT_ENEMY)
			{
				list.RemoveAt(i - 2);
				list.InsertRange(i - 2, (new CodeInstruction[4]
				{
					new CodeInstruction(OpCodes.Ldarg_2, (object)null),
					new CodeInstruction(OpCodes.Ldfld, (object)References.IS_ENEMY_DEAD),
					new CodeInstruction(OpCodes.Ldc_I4_0, (object)null),
					new CodeInstruction(OpCodes.Ceq, (object)null)
				}));
				Plugin.Logger.LogDebug((object)"Transpiler (Baboon hawk): Don't play hit sound when attacking dead enemy (B)");
				i += 4;
			}
		}
		return list;
	}
}

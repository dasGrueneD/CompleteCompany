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
internal static class KidnapperFoxPatches
{
	[HarmonyPatch(typeof(BushWolfEnemy), "HitTongueLocalClient")]
	[HarmonyPostfix]
	private static void BushWolfEnemy_Post_HitTongueLocalClient(BushWolfEnemy __instance)
	{
		((EnemyAI)__instance).creatureVoice.PlayOneShot(__instance.hitBushWolfSFX);
		Plugin.Logger.LogDebug((object)"Kidnapper fox: Bit my tongue");
	}

	[HarmonyPatch(typeof(BushWolfEnemy), "Update")]
	[HarmonyPostfix]
	private static void BushWolfEnemy_Post_Update(BushWolfEnemy __instance, bool ___dragging)
	{
		if ((!___dragging || ((EnemyAI)__instance).isEnemyDead || ((EnemyAI)__instance).stunNormalizedTimer > 0f) && ((EnemyAI)__instance).creatureVoice.isPlaying && (Object)(object)((EnemyAI)__instance).creatureVoice.clip == (Object)(object)__instance.snarlSFX)
		{
			((EnemyAI)__instance).creatureVoice.clip = null;
			Plugin.Logger.LogDebug((object)"Kidnapper fox: Cancel snarl (failsafe)");
		}
		if (((EnemyAI)__instance).isEnemyDead && __instance.spitParticle.isEmitting)
		{
			__instance.spitParticle.Stop();
			Plugin.Logger.LogDebug((object)"Kidnapper fox: Cancel drool");
		}
	}

	[HarmonyPatch(typeof(BushWolfEnemy), "CancelReelingPlayerIn")]
	[HarmonyPrefix]
	private static void BushWolfEnemy_Pre_CancelReelingPlayerIn(BushWolfEnemy __instance, ref bool ___dragging)
	{
		if (___dragging && ((EnemyAI)__instance).isEnemyDead)
		{
			___dragging = false;
			Plugin.Logger.LogDebug((object)"Kidnapper fox: Don't let dragging interrupt death voice");
		}
	}

	[HarmonyPatch(typeof(BushWolfEnemy), "HitEnemy")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> BushWolfEnemy_Trans_HitEnemy(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Expected O, but got Unknown
		//IL_00a1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Expected O, but got Unknown
		//IL_00b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		MethodInfo methodInfo = AccessTools.Method(typeof(BushWolfEnemy), "CancelReelingPlayerIn", (Type[])null, (Type[])null);
		Label label = generator.DefineLabel();
		list[list.Count - 1].labels.Add(label);
		for (int num = list.Count - 1; num >= 0; num--)
		{
			if (list[num].opcode == OpCodes.Call && (MethodInfo)list[num].operand == methodInfo)
			{
				list.InsertRange(num + 1, (new CodeInstruction[3]
				{
					new CodeInstruction(OpCodes.Ldarg_0, (object)null),
					new CodeInstruction(OpCodes.Ldfld, (object)References.IS_ENEMY_DEAD),
					new CodeInstruction(OpCodes.Brtrue, (object)label)
				}));
				Plugin.Logger.LogDebug((object)"Transpiler (Kidnapper fox): Don't cry when dead");
				break;
			}
		}
		return list;
	}
}

using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class SnareFleaPatches
{
	[HarmonyPatch(typeof(CentipedeAI), "delayedShriek", MethodType.Enumerator)]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> CentipedeAI_Trans_delayedShriek(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Expected O, but got Unknown
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Expected O, but got Unknown
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Expected O, but got Unknown
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ca: Expected O, but got Unknown
		//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d8: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		Label label = generator.DefineLabel();
		for (int i = 0; i < list.Count - 1; i++)
		{
			if (list[i].opcode == OpCodes.Ldloc_1 && list[i + 1].opcode == OpCodes.Ldfld && (FieldInfo)list[i + 1].operand == References.CREATURE_VOICE)
			{
				list[i].labels.Add(label);
				list.InsertRange(i, (new CodeInstruction[5]
				{
					new CodeInstruction(OpCodes.Ldloc_1, (object)null),
					new CodeInstruction(OpCodes.Ldfld, (object)References.IS_ENEMY_DEAD),
					new CodeInstruction(OpCodes.Brfalse, (object)label),
					new CodeInstruction(OpCodes.Ldc_I4_0, (object)null),
					new CodeInstruction(OpCodes.Ret, (object)null)
				}));
				Plugin.Logger.LogDebug((object)"Transpiler (Snare flea): Don't shriek when dead (A)");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(CentipedeAI), "Update")]
	[HarmonyPrefix]
	private static void CentipedeAI_Pre_Update(CentipedeAI __instance)
	{
		if (((EnemyAI)__instance).creatureSFX.isPlaying && (Object)(object)((EnemyAI)__instance).creatureSFX.clip == (Object)(object)((EnemyAI)__instance).enemyBehaviourStates[2].SFXClip && (((EnemyAI)__instance).isEnemyDead || ((EnemyAI)__instance).currentBehaviourStateIndex != 2))
		{
			((EnemyAI)__instance).creatureSFX.Stop();
			((EnemyAI)__instance).creatureSFX.clip = null;
			Plugin.Logger.LogDebug((object)"Snare flea: Stop walking while dead, clinging to player, or sneaking away");
		}
	}

	[HarmonyPatch(typeof(CentipedeAI), "KillEnemy")]
	[HarmonyPostfix]
	private static void CentipedeAI_Post_KillEnemy(CentipedeAI __instance)
	{
		((EnemyAI)__instance).creatureSFX.clip = null;
	}

	[HarmonyPatch(typeof(EnemyAI), "PlayAudioOfCurrentState")]
	[HarmonyPostfix]
	private static void EnemyAI_Post_PlayAudioOfCurrentState(EnemyAI __instance)
	{
		if (__instance is CentipedeAI && __instance.currentBehaviourStateIndex == 1 && __instance.creatureVoice.pitch > 1f)
		{
			__instance.creatureVoice.pitch = 1f;
			Plugin.Logger.LogDebug((object)"Snare flea: Reset \"voice\" pitch for attacking again");
		}
	}

	[HarmonyPatch(typeof(CentipedeAI), "HitEnemy")]
	[HarmonyPrefix]
	private static void CentipedeAI_Pre_HitEnemy(CentipedeAI __instance)
	{
		if (((EnemyAI)__instance).creatureSFX.isPlaying && (Object)(object)((EnemyAI)__instance).creatureSFX.clip == (Object)(object)((EnemyAI)__instance).enemyBehaviourStates[2].SFXClip)
		{
			((EnemyAI)__instance).creatureSFX.Stop();
			((EnemyAI)__instance).creatureSFX.clip = null;
		}
	}

	[HarmonyPatch(typeof(CentipedeAI), "fallFromCeiling", MethodType.Enumerator)]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> CentipedeAI_Trans_fallFromCeiling(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c9: Expected O, but got Unknown
		//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00db: Expected O, but got Unknown
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ee: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		Label label = generator.DefineLabel();
		FieldInfo fieldInfo = AccessTools.Field(typeof(CentipedeAI), "shriekClips");
		for (int i = 8; i < list.Count - 2; i++)
		{
			if (list[i].opcode == OpCodes.Call && (MethodInfo)list[i].operand == References.PLAY_RANDOM_CLIP && list[i - 5].opcode == OpCodes.Ldfld && (FieldInfo)list[i - 5].operand == fieldInfo)
			{
				list[i + 2].labels.Add(label);
				list.InsertRange(i - 8, (new CodeInstruction[3]
				{
					new CodeInstruction(OpCodes.Ldloc_1, (object)null),
					new CodeInstruction(OpCodes.Ldfld, (object)References.IS_ENEMY_DEAD),
					new CodeInstruction(OpCodes.Brtrue, (object)label)
				}));
				Plugin.Logger.LogDebug((object)"Transpiler (Snare flea): Don't shriek when dead (B)");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(CentipedeAI), "StopClingingToPlayer")]
	[HarmonyPostfix]
	private static void CentipedeAI_Post_StopClingingToPlayer(CentipedeAI __instance)
	{
		__instance.clingingToPlayer2DAudio.Stop();
	}
}

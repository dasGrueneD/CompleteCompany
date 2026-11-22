using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class EyelessDogPatches
{
	private const float TIME_DROP_CARRIED_BODY = 5.01f;

	private static Dictionary<MouthDogAI, (float Pitch, float Time)> dogPitches = new Dictionary<MouthDogAI, (float, float)>();

	[HarmonyPatch(typeof(MouthDogAI), "KillEnemy")]
	[HarmonyPostfix]
	private static void MouthDogAI_Post_KillEnemy(MouthDogAI __instance, bool destroy)
	{
		if (GeneralPatches.playHitSound)
		{
			GeneralPatches.playHitSound = false;
			if (!destroy && (Object)(object)References.hitEnemyBody != (Object)null)
			{
				((EnemyAI)__instance).creatureSFX.PlayOneShot(((EnemyAI)__instance).enemyType.hitBodySFX);
				Plugin.Logger.LogDebug((object)"Mouth dog: Play hit sound on death");
			}
		}
		if (!destroy)
		{
			if (Plugin.configShootTheDog.Value && (Object)(object)((EnemyAI)__instance).enemyType.stunSFX != (Object)null)
			{
				((EnemyAI)__instance).creatureVoice.PlayOneShot(((EnemyAI)__instance).enemyType.stunSFX);
				Plugin.Logger.LogDebug((object)"Eyeless dog: React grievously to agonizing departure");
			}
			else
			{
				((EnemyAI)__instance).creatureVoice.mute = true;
				Plugin.Logger.LogDebug((object)"Eyeless dog: Don't start breathing after death");
			}
		}
	}

	[HarmonyPatch(typeof(MouthDogAI), "Start")]
	[HarmonyPostfix]
	private static void MouthDogAI_Post_Start(MouthDogAI __instance)
	{
		System.Random random = new System.Random(StartOfRound.Instance.randomMapSeed + (int)((NetworkBehaviour)__instance).NetworkObjectId);
		if (random.Next(10) < 2)
		{
			((EnemyAI)__instance).creatureVoice.pitch = 0.6f + 0.7f * (float)random.NextDouble();
		}
		else
		{
			((EnemyAI)__instance).creatureVoice.pitch = 0.9f + 0.2f * (float)random.NextDouble();
		}
		Plugin.Logger.LogDebug((object)"Eyeless dog: Reroll voice pitch (seeded random)");
	}

	[HarmonyPatch(typeof(MouthDogAI), "KillPlayerClientRpc")]
	[HarmonyPrefix]
	private static void MouthDogAI_Pre_KillPlayerClientRpc(MouthDogAI __instance)
	{
		if (!dogPitches.ContainsKey(__instance))
		{
			dogPitches.Add(__instance, (((EnemyAI)__instance).creatureVoice.pitch, Time.timeSinceLevelLoad + 5.01f));
			Plugin.Logger.LogDebug((object)$"Eyeless dog #{((Object)__instance).GetInstanceID()}: Cached {((EnemyAI)__instance).creatureVoice.pitch}x voice pitch (kill animation will start)");
		}
		else
		{
			Plugin.Logger.LogWarning((object)$"Eyeless dog #{((Object)__instance).GetInstanceID()}: Tried to initiate kill animation before ending previous kill animation");
		}
	}

	[HarmonyPatch(typeof(MouthDogAI), "Update")]
	[HarmonyPostfix]
	private static void MouthDogAI_Post_Update(MouthDogAI __instance, bool ___inKillAnimation)
	{
		if (!((EnemyAI)__instance).isEnemyDead)
		{
			if (dogPitches.Count > 0 && !___inKillAnimation && dogPitches.TryGetValue(__instance, out (float, float) value) && Time.timeSinceLevelLoad >= value.Item2)
			{
				dogPitches.Remove(__instance);
				Plugin.Logger.LogDebug((object)$"Eyeless dog #{((Object)__instance).GetInstanceID()}: Reset voice pitch now that kill sound is done ({((EnemyAI)__instance).creatureVoice.pitch}x -> {value.Item1}x)");
				((EnemyAI)__instance).creatureVoice.pitch = value.Item1;
			}
			if (!((EnemyAI)__instance).creatureVoice.isPlaying)
			{
				((EnemyAI)__instance).creatureVoice.Play();
			}
		}
	}

	[HarmonyPatch(typeof(MouthDogAI), "enterChaseMode", MethodType.Enumerator)]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> MouthDogAI_Trans_EnterChaseMode(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> list = instructions.ToList();
		for (int i = 1; i < list.Count; i++)
		{
			if (list[i].opcode == OpCodes.Callvirt && (MethodInfo)list[i].operand == References.PLAY_ONE_SHOT && list[i - 1].opcode == OpCodes.Ldfld && (FieldInfo)list[i - 1].operand == AccessTools.Field(typeof(MouthDogAI), "breathingSFX"))
			{
				for (int j = i - 4; j <= i; j++)
				{
					list[j].opcode = OpCodes.Nop;
				}
				Plugin.Logger.LogDebug((object)"Transpiler (Eyeless dog): Fix overlapping breathing");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(EnemyAI), "SubtractFromPowerLevel")]
	[HarmonyPostfix]
	private static void EnemyAI_Post_SubtractFromPowerLevel(EnemyAI __instance)
	{
		MouthDogAI val = (MouthDogAI)(object)((__instance is MouthDogAI) ? __instance : null);
		if ((Object)(object)val != (Object)null && dogPitches.Remove(val))
		{
			Plugin.Logger.LogDebug((object)$"Eyeless dog #{((Object)__instance).GetInstanceID()}: Died mid kill animation (clean up cached reference)");
		}
	}

	[HarmonyPatch(typeof(RoundManager), "ResetEnemyVariables")]
	[HarmonyPostfix]
	private static void RoundManager_Post_ResetEnemyVariables()
	{
		dogPitches.Clear();
	}

	[HarmonyPatch(typeof(MouthDogAI), "HitEnemy")]
	[HarmonyPrefix]
	private static void MouthDogAI_Pre_HitEnemy(MouthDogAI __instance, int force, bool playHitSFX)
	{
		GeneralPatches.playHitSound = playHitSFX && !((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).enemyHP <= force;
	}
}

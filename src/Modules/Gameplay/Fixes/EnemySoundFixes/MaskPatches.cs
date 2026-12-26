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
internal static class MaskPatches
{
	private static EntranceTeleport mainEntranceScript;

	[HarmonyPatch(typeof(MaskedPlayerEnemy), "Start")]
	[HarmonyPostfix]
	private static void MaskedPlayerEnemy_Post_Start(MaskedPlayerEnemy __instance)
	{
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		if (!Plugin.configBetterMimicSteps.Value)
		{
			return;
		}
		AudioSource val = GameNetworkManager.Instance?.localPlayerController?.movementAudio;
		if ((Object)(object)val == (Object)null)
		{
			return;
		}
		((Component)__instance.movementAudio).transform.localPosition = new Vector3(0f, 0.278f, 0f);
		__instance.movementAudio.volume = val.volume;
		__instance.movementAudio.dopplerLevel = val.dopplerLevel;
		__instance.movementAudio.spread = val.spread;
		__instance.movementAudio.rolloffMode = (AudioRolloffMode)2;
		foreach (AudioSourceCurveType value in Enum.GetValues(typeof(AudioSourceCurveType)))
		{
			__instance.movementAudio.SetCustomCurve(value, val.GetCustomCurve(value));
		}
		Plugin.Logger.LogDebug((object)"Mimic: Footsteps match players");
	}

	[HarmonyPatch(typeof(MaskedPlayerEnemy), "HitEnemy")]
	[HarmonyPrefix]
	private static void MaskedPlayerEnemy_Pre_HitEnemy(MaskedPlayerEnemy __instance, int force, bool playHitSFX)
	{
		GeneralPatches.playHitSound = playHitSFX && !((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).enemyHP <= force;
	}

	[HarmonyPatch(typeof(MaskedPlayerEnemy), "KillEnemy")]
	[HarmonyPostfix]
	private static void MaskedPlayerEnemy_Post_KillEnemy(MaskedPlayerEnemy __instance, bool destroy)
	{
		if (GeneralPatches.playHitSound)
		{
			GeneralPatches.playHitSound = false;
			if (!destroy)
			{
				((EnemyAI)__instance).creatureSFX.PlayOneShot(((EnemyAI)__instance).enemyType.hitBodySFX);
				Plugin.Logger.LogDebug((object)"Mimic: Play hit sound on death");
			}
		}
	}

	[HarmonyPatch(typeof(MaskedPlayerEnemy), "TeleportMaskedEnemy")]
	[HarmonyTranspiler]
	[HarmonyPriority(800)]
	private static IEnumerable<CodeInstruction> MaskedPlayerEnemy_Trans_TeleportMaskedEnemy(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> list = instructions.ToList();
		MethodInfo methodInfo = AccessTools.Method(typeof(RoundManager), "FindMainEntranceScript", (Type[])null, (Type[])null);
		for (int num = list.Count - 2; num >= 0; num--)
		{
			if (list[num].opcode == OpCodes.Call && (MethodInfo)list[num].operand == methodInfo)
			{
				list.RemoveAt(num);
				list.RemoveAt(num - 1);
				Plugin.Logger.LogDebug((object)"Transpiler (Mimic teleport): Remove old sound code");
				return list;
			}
			list.RemoveAt(num);
		}
		Plugin.Logger.LogError((object)"Mimic teleport transpiler failed");
		return instructions;
	}

	[HarmonyPatch(typeof(MaskedPlayerEnemy), "TeleportMaskedEnemy")]
	[HarmonyPostfix]
	private static void MaskedPlayerEnemy_Post_TeleportMaskedEnemy()
	{
		if ((Object)(object)mainEntranceScript == (Object)null)
		{
			mainEntranceScript = Object.FindObjectsByType<EntranceTeleport>((FindObjectsSortMode)0)?.FirstOrDefault((Func<EntranceTeleport, bool>)((EntranceTeleport entranceTeleport) => entranceTeleport.entranceId == 0));
		}
		// exitScript fehlt, solange niemand den Eingang benutzt hat (NullReference im Test 1.7.1)
		if ((Object)(object)mainEntranceScript != (Object)null && ((Object)(object)mainEntranceScript.exitScript != (Object)null || mainEntranceScript.FindExitPoint()))
		{
			mainEntranceScript.PlayAudioAtTeleportPositions();
			Plugin.Logger.LogDebug((object)"Mimic: Play door sound");
		}
	}
}

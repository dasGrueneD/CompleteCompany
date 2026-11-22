using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class ForestKeeperPatches
{
	private const float TIME_PLAY_AUDIO_2 = 2.2f;

	[HarmonyPatch(typeof(ForestGiantAI), "Update")]
	[HarmonyPostfix]
	private static void ForestGiantAI_Post_Update(ForestGiantAI __instance)
	{
		if (((EnemyAI)__instance).stunNormalizedTimer > 0f || ((EnemyAI)__instance).isEnemyDead || ((EnemyAI)__instance).currentBehaviourStateIndex == 2)
		{
			PlayAudioAnimationEvent component = ((Component)__instance.animationContainer).GetComponent<PlayAudioAnimationEvent>();
			AudioSource audioToPlay = component.audioToPlay;
			if (audioToPlay.isPlaying && (Object)(object)audioToPlay.clip != (Object)null)
			{
				audioToPlay.clip = null;
				audioToPlay.Stop();
				Plugin.Logger.LogDebug((object)"Forest keeper: Stop chewing (eating animation interrupted)");
			}
			ParticleSystem particle = component.particle;
			if (particle.isEmitting)
			{
				particle.Stop();
				Plugin.Logger.LogDebug((object)"Forest keeper: Stop spraying blood from mouth (eating animation interrupted)");
			}
		}
	}

	[HarmonyPatch(typeof(ForestGiantAI), "StopKillAnimation")]
	[HarmonyPatch(typeof(ForestGiantAI), "EatPlayerAnimation", MethodType.Enumerator)]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> ForestGiantAI_Trans_Animation(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> list = instructions.ToList();
		for (int i = 1; i < list.Count - 1; i++)
		{
			if (list[i].opcode == OpCodes.Ldfld && (FieldInfo)list[i].operand == References.CREATURE_VOICE)
			{
				for (int j = i - 1; j <= i + 1; j++)
				{
					list[j].opcode = OpCodes.Nop;
					list[j].operand = null;
				}
				Plugin.Logger.LogDebug((object)"Transpiler (Forest Keeper): Don't interrupt voice");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(ForestGiantAI), "AnimationEventA")]
	[HarmonyPostfix]
	private static void ForestGiantAI_Post_AnimationEventA(ForestGiantAI __instance)
	{
		((EnemyAI)__instance).creatureSFX.PlayOneShot(__instance.giantFall);
		Plugin.Logger.LogDebug((object)"Forest keeper: Fallen down");
	}

	[HarmonyPatch(typeof(PlayAudioAnimationEvent), "PlayAudio2")]
	[HarmonyPrefix]
	private static bool PlayAudioAnimationEvent_Pre_PlayAudio2(PlayAudioAnimationEvent __instance)
	{
		if (((Object)__instance.audioClip2).name == "FGiantEatPlayerSFX")
		{
			EnemyAI mainScript = ((Component)__instance).GetComponent<EnemyAnimationEvent>().mainScript;
			ForestGiantAI val = (ForestGiantAI)(object)((mainScript is ForestGiantAI) ? mainScript : null);
			if ((Object)(object)((EnemyAI)val).inSpecialAnimationWithPlayer != (Object)null && (Object)(object)((EnemyAI)val).inSpecialAnimationWithPlayer.inAnimationWithEnemy == (Object)(object)val)
			{
				__instance.audioToPlay.PlayOneShot(__instance.audioClip2);
				Plugin.Logger.LogDebug((object)"Forest keeper: Play bite sound effect with overlap");
			}
			else
			{
				Plugin.Logger.LogDebug((object)"Forest keeper: Don't bite (player was teleported)");
			}
			return false;
		}
		return true;
	}

	[HarmonyPatch(typeof(PlayAudioAnimationEvent), "PlayParticle")]
	[HarmonyPrefix]
	private static bool PlayAudioAnimationEvent_Pre_PlayParticle(PlayAudioAnimationEvent __instance)
	{
		if ((Object)(object)__instance.audioClip2 != (Object)null && ((Object)__instance.audioClip2).name == "FGiantEatPlayerSFX")
		{
			EnemyAI mainScript = ((Component)__instance).GetComponent<EnemyAnimationEvent>().mainScript;
			if ((Object)(object)mainScript.inSpecialAnimationWithPlayer == (Object)null || (Object)(object)mainScript.inSpecialAnimationWithPlayer.inAnimationWithEnemy != (Object)(object)mainScript)
			{
				Plugin.Logger.LogDebug((object)"Forest keeper: Don't spray blood (player was teleported)");
				return false;
			}
		}
		return true;
	}

	[HarmonyPatch(typeof(EnemyAI), "CancelSpecialAnimationWithPlayer")]
	[HarmonyPrefix]
	private static void EnemyAI_Pre_CancelSpecialAnimationWithPlayer(EnemyAI __instance)
	{
		if (!(__instance is ForestGiantAI) || !((Object)(object)__instance.inSpecialAnimationWithPlayer != (Object)null) || !((Object)(object)__instance.inSpecialAnimationWithPlayer.inAnimationWithEnemy == (Object)(object)__instance) || __instance.inSpecialAnimationWithPlayer.isPlayerDead)
		{
			return;
		}
		PlayAudioAnimationEvent component = ((Component)((ForestGiantAI)((__instance is ForestGiantAI) ? __instance : null)).animationContainer).GetComponent<PlayAudioAnimationEvent>();
		AudioSource audioToPlay = component.audioToPlay;
		if (!audioToPlay.isPlaying)
		{
			return;
		}
		AudioClip clip = audioToPlay.clip;
		if (((clip != null) ? ((Object)clip).name : null) == "Roar" && audioToPlay.time > 2.2f)
		{
			audioToPlay.Stop();
			Plugin.Logger.LogDebug((object)"Forest keeper: Stop chewing (player was teleported)");
			ParticleSystem particle = component.particle;
			if (particle.isEmitting)
			{
				particle.Stop();
				Plugin.Logger.LogDebug((object)"Forest keeper: Stop spraying blood from mouth (player was teleported)");
			}
		}
	}
}

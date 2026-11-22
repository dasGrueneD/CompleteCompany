using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class TulipSnakePatches
{
	[HarmonyPatch(typeof(FlowerSnakeEnemy), "Update")]
	[HarmonyPostfix]
	private static void FlowerSnakeEnemy_Post_Update(FlowerSnakeEnemy __instance, bool ___flapping)
	{
		if (!__instance.flappingAudio.isPlaying)
		{
			return;
		}
		if (((EnemyAI)__instance).isEnemyDead)
		{
			__instance.flappingAudio.Stop();
			__instance.flappingAudio.mute = true;
			Plugin.Logger.LogDebug((object)"Tulip snake: Stop making noise while dead");
		}
		else if (!Plugin.INSTALLED_SOUND_API)
		{
			if ((Object)(object)__instance.flappingAudio.clip == (Object)(object)((EnemyAI)__instance).enemyType.audioClips[9])
			{
				if ((Object)(object)__instance.clingingToPlayer != (Object)null)
				{
					__instance.flappingAudio.Stop();
					Plugin.Logger.LogDebug((object)"Tulip snake: Stop scurrying (latched to player)");
				}
			}
			else if ((Object)(object)__instance.clingingToPlayer == (Object)null)
			{
				__instance.flappingAudio.Stop();
				Plugin.Logger.LogDebug((object)"Tulip snake: Stop flapping (no longer clinging)");
			}
		}
		if (___flapping)
		{
			__instance.flappingAudio.volume = 0.85f;
		}
	}

	[HarmonyPatch(typeof(FlowerSnakeEnemy), "StopLeapOnLocalClient")]
	[HarmonyPostfix]
	private static void FlowerSnakeEnemy_Post_StopLeapOnLocalClient(FlowerSnakeEnemy __instance, bool landOnGround)
	{
		if (landOnGround && !((EnemyAI)__instance).isEnemyDead)
		{
			__instance.flappingAudio.pitch = Random.Range(0.8f, 1.2f);
			Plugin.Logger.LogDebug((object)"Tulip snake: Reroll scurry pitch (landed from leap)");
		}
	}

	[HarmonyPatch(typeof(FlowerSnakeEnemy), "StopClingingOnLocalClient")]
	[HarmonyPostfix]
	private static void FlowerSnakeEnemy_Post_StopClingingOnLocalClient(FlowerSnakeEnemy __instance)
	{
		if (!((EnemyAI)__instance).isEnemyDead)
		{
			__instance.flappingAudio.pitch = Random.Range(0.8f, 1.2f);
			Plugin.Logger.LogDebug((object)"Tulip snake: Reroll scurry pitch (dismounted player)");
		}
	}

	[HarmonyPatch(typeof(FlowerSnakeEnemy), "HitEnemy")]
	[HarmonyPrefix]
	private static void FlowerSnakeEnemy_Pre_HitEnemy(FlowerSnakeEnemy __instance, bool playHitSFX)
	{
		GeneralPatches.playHitSound = playHitSFX && !((EnemyAI)__instance).isEnemyDead;
	}

	[HarmonyPatch(typeof(FlowerSnakeEnemy), "KillEnemy")]
	[HarmonyPostfix]
	private static void FlowerSnakeEnemy_Post_KillEnemy(FlowerSnakeEnemy __instance, bool destroy)
	{
		if (GeneralPatches.playHitSound)
		{
			GeneralPatches.playHitSound = false;
			if (!destroy && (Object)(object)References.hitEnemyBody != (Object)null)
			{
				((EnemyAI)__instance).creatureSFX.PlayOneShot(References.hitEnemyBody);
				Plugin.Logger.LogDebug((object)"Tulip snake: Squish");
			}
		}
	}
}

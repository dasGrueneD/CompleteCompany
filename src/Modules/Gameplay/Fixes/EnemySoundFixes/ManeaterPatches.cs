using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class ManeaterPatches
{
	[HarmonyPatch(typeof(CaveDwellerAI), "HitEnemy")]
	[HarmonyPrefix]
	private static void CaveDwellerAI_Pre_HitEnemy(CaveDwellerAI __instance, int force, bool playHitSFX)
	{
		GeneralPatches.playHitSound = playHitSFX && !((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).enemyHP <= 1;
	}

	[HarmonyPatch(typeof(CaveDwellerAI), "KillEnemy")]
	[HarmonyPostfix]
	private static void CaveDwellerAI_Post_KillEnemy(CaveDwellerAI __instance, bool destroy)
	{
		if (destroy)
		{
			return;
		}
		if (GeneralPatches.playHitSound)
		{
			GeneralPatches.playHitSound = false;
			if (!destroy)
			{
				((EnemyAI)__instance).creatureSFX.Stop();
				((EnemyAI)__instance).creatureSFX.PlayOneShot(((EnemyAI)__instance).enemyType.hitBodySFX);
				Plugin.Logger.LogDebug((object)"Maneater: Play hit sound on death");
			}
		}
		AudioSource[] array = (AudioSource[])(object)new AudioSource[5] { __instance.clickingAudio1, __instance.clickingAudio2, __instance.walkingAudio, __instance.screamAudio, __instance.screamAudioNonDiagetic };
		foreach (AudioSource obj in array)
		{
			obj.Stop();
			obj.mute = true;
		}
	}
}

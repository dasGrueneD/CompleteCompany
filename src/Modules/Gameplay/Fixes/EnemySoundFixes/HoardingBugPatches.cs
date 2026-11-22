using HarmonyLib;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class HoardingBugPatches
{
	[HarmonyPatch(typeof(HoarderBugAI), "KillEnemy")]
	[HarmonyPostfix]
	private static void HoarderBugAI_Post_KillEnemy(HoarderBugAI __instance, bool destroy)
	{
		if (GeneralPatches.playHitSound)
		{
			GeneralPatches.playHitSound = false;
			if (!destroy)
			{
				((EnemyAI)__instance).creatureSFX.PlayOneShot(((EnemyAI)__instance).enemyType.hitBodySFX);
				Plugin.Logger.LogDebug((object)"Hoarding bug: Play hit sound on death");
			}
		}
		if (!destroy)
		{
			((EnemyAI)__instance).creatureVoice.PlayOneShot(((EnemyAI)__instance).enemyType.deathSFX);
			Plugin.Logger.LogDebug((object)"Hoarding bug: Played backup death sound");
		}
	}

	[HarmonyPatch(typeof(HoarderBugAI), "HitEnemy")]
	[HarmonyPrefix]
	private static void HoarderBugAI_Pre_HitEnemy(HoarderBugAI __instance, int force, bool playHitSFX)
	{
		GeneralPatches.playHitSound = playHitSFX && !((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).enemyHP <= force;
	}
}

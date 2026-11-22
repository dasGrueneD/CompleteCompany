using HarmonyLib;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class BrackenPatches
{
	[HarmonyPatch(typeof(FlowermanAI), "HitEnemy")]
	[HarmonyPrefix]
	private static void FlowermanAI_Pre_HitEnemy(FlowermanAI __instance, int force, bool playHitSFX)
	{
		GeneralPatches.playHitSound = playHitSFX && !((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).enemyHP <= force;
	}

	[HarmonyPatch(typeof(FlowermanAI), "KillEnemy")]
	[HarmonyPostfix]
	private static void FlowermanAI_Post_KillEnemy(FlowermanAI __instance, bool destroy)
	{
		if (GeneralPatches.playHitSound)
		{
			GeneralPatches.playHitSound = false;
			if (!destroy)
			{
				((EnemyAI)__instance).creatureSFX.PlayOneShot(((EnemyAI)__instance).enemyType.hitBodySFX);
				Plugin.Logger.LogDebug((object)"Bracken: Play hit sound on death");
			}
		}
	}
}

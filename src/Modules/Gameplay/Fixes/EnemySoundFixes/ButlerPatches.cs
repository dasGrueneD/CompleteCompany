using HarmonyLib;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class ButlerPatches
{
	[HarmonyPatch(typeof(ButlerEnemyAI), "Update")]
	[HarmonyPostfix]
	private static void ButlerEnemyAI_Post_Update(ButlerEnemyAI __instance)
	{
		if (((EnemyAI)__instance).isEnemyDead && __instance.buzzingAmbience.isPlaying && ((EnemyAI)__instance).creatureAnimator.GetBool("popFinish"))
		{
			__instance.buzzingAmbience.Stop();
			Plugin.Logger.LogDebug((object)"Butler: Stop buzzing (bugs are free)");
		}
	}
}

using HarmonyLib;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class SapsuckerPatches
{
	[HarmonyPatch(typeof(GiantKiwiAI), "Update")]
	[HarmonyPostfix]
	private static void GiantKiwiAI_Post_Update(GiantKiwiAI __instance)
	{
		if (((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).creatureSFX.isPlaying)
		{
			((EnemyAI)__instance).creatureSFX.Stop();
			Plugin.Logger.LogDebug((object)"Sapsucker: Stop snoring (dead)");
		}
	}
}

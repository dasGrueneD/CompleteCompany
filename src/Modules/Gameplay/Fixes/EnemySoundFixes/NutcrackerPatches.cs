using HarmonyLib;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class NutcrackerPatches
{
	[HarmonyPatch(typeof(NutcrackerEnemyAI), "KillEnemy")]
	[HarmonyPostfix]
	private static void NutcrackerEnemyAI_Post_KillEnemy(NutcrackerEnemyAI __instance, bool destroy)
	{
		if (!destroy)
		{
			((EnemyAI)__instance).creatureVoice.loop = false;
			((EnemyAI)__instance).creatureVoice.clip = null;
			((EnemyAI)__instance).creatureVoice.pitch = 1f;
			((EnemyAI)__instance).creatureVoice.PlayOneShot(((EnemyAI)__instance).enemyType.deathSFX);
			Plugin.Logger.LogDebug((object)"Nutcracker: Played death sound");
		}
	}
}

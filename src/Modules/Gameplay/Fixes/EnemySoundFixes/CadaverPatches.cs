using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class CadaverPatches
{
	private static MoldSpreadManager moldSpreadManager;

	[HarmonyPatch(typeof(CadaverGrowthAI), "Start")]
	[HarmonyPostfix]
	private static void CadaverGrowthAI_Post_Start(CadaverGrowthAI __instance)
	{
		if ((Object)(object)moldSpreadManager == (Object)null)
		{
			moldSpreadManager = Object.FindAnyObjectByType<MoldSpreadManager>();
		}
		if ((Object)(object)moldSpreadManager != (Object)null && (Object)(object)__instance.destroyAudio != (Object)null && (Object)(object)__instance.destroyAudio.clip == (Object)null)
		{
			AudioSource destroyAudio = __instance.destroyAudio;
			AudioSource destroyAudio2 = moldSpreadManager.destroyAudio;
			destroyAudio.clip = ((destroyAudio2 != null) ? destroyAudio2.clip : null);
		}
	}
}

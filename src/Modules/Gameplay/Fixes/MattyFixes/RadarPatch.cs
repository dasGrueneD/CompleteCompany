using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal class RadarPatch
{
	[HarmonyPatch]
	internal class ItemInShipPatch
	{
		[HarmonyPostfix]
		[HarmonyPatch(typeof(GrabbableObject), "LateUpdate")]
		[HarmonyPriority(0)]
		private static void UpdatePatch(GrabbableObject __instance, bool __runOriginal)
		{
			if (__runOriginal && MattyFixes.PluginConfig.Radar.RemoveOnShip.Value && __instance.isInShipRoom && (Object)(object)__instance.radarIcon != (Object)null)
			{
				Object.Destroy((Object)(object)((Component)__instance.radarIcon).gameObject);
			}
		}
	}

	[HarmonyPatch]
	internal class DeletedObjectPatch
	{
		[HarmonyPrefix]
		[HarmonyPatch(typeof(NetworkBehaviour), "OnDestroy")]
		private static void DestroyPatch(NetworkBehaviour __instance)
		{
			if (MattyFixes.PluginConfig.Radar.Enabled.Value && MattyFixes.PluginConfig.Radar.RemoveDeleted.Value)
			{
				GrabbableObject val = (GrabbableObject)(object)((__instance is GrabbableObject) ? __instance : null);
				if ((Object)(object)val != (Object)null && (Object)(object)val.radarIcon != (Object)null && (Object)(object)((Component)val.radarIcon).gameObject != (Object)null)
				{
					Object.Destroy((Object)(object)((Component)val.radarIcon).gameObject);
				}
			}
		}
	}
}

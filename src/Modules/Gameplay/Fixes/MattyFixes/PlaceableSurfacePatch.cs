using System;
using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
public static class PlaceableSurfacePatch
{
	[HarmonyPrefix]
	[HarmonyPatch(typeof(PlaceableObjectsSurface), "itemPlacementPosition")]
	private static bool ItemPlacementPositionPatch(PlaceableObjectsSurface __instance, ref Vector3 __result, Transform gameplayCamera, GrabbableObject heldObject)
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		if (!MattyFixes.PluginConfig.CupBoard.Enabled.Value)
		{
			return true;
		}
		try
		{
			RaycastHit val = default(RaycastHit);
			if (Physics.Raycast(gameplayCamera.position, gameplayCamera.forward, out val, 7f, 1073744640, (QueryTriggerInteraction)1))
			{
				Vector3 val2 = val.collider.ClosestPointOnBounds(val.point);
				__result = val2 + Vector3.up * heldObject.itemProperties.verticalOffset;
				return false;
			}
			__result = Vector3.zero;
			return false;
		}
		catch (Exception arg)
		{
			MattyFixes.Log.LogError((object)$"Exception while finding the Placement {arg}");
			return true;
		}
	}
}

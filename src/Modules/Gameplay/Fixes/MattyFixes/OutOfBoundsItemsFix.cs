using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using LethalFlow.Ext.Matty.IL;
using Unity.Netcode;
using LogLevel = BepInEx.Logging.LogLevel;
using UnityEngine;
using UnityEngine.AI;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal class OutOfBoundsItemsFix
{
	[HarmonyPostfix]
	[HarmonyPatch(typeof(RoundManager), "DespawnPropsAtEndOfRound")]
	private static void ShipLeave(RoundManager __instance, bool despawnAllItems)
	{
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_0154: Unknown result type (might be due to invalid IL or missing references)
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_018f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0193: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d0: Unknown result type (might be due to invalid IL or missing references)
		if (!MattyFixes.PluginConfig.OutOfBounds.Enabled.Value)
		{
			return;
		}
		MattyFixes.VerboseItemsLog((LogLevel)16, () => "Ship left the planet: starting check for OOB items!");
		Transform elevatorTransform = StartOfRound.Instance.elevatorTransform;
		GrabbableObject[] componentsInChildren = ((Component)elevatorTransform).GetComponentsInChildren<GrabbableObject>();
		Collider shipInnerRoomBounds = StartOfRound.Instance.shipInnerRoomBounds;
		Bounds bounds = shipInnerRoomBounds.bounds;
		float miny = bounds.min.y;
		MattyFixes.VerboseItemsLog((LogLevel)32, () => $"Bottom Ship is at y? {miny}");
		GrabbableObject[] array = componentsInChildren;
		foreach (GrabbableObject item in array)
		{
			if ((Object)(object)((Component)((NetworkBehaviour)item).NetworkObject).transform.parent != (Object)(object)elevatorTransform)
			{
				MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{item.itemProperties.itemName}({((NetworkBehaviour)item).NetworkObjectId}) was not parented to the ship. SKIPPING!");
				continue;
			}
			MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{item.itemProperties.itemName}({((NetworkBehaviour)item).NetworkObjectId}) in ship room? {item.isInShipRoom}");
			if (!item.isInShipRoom)
			{
				continue;
			}
			Transform transform = ((Component)item).transform;
			MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{item.itemProperties.itemName}({((NetworkBehaviour)item).NetworkObjectId}) y position? {transform.position.y}");
			if (!(transform.position.y >= miny))
			{
				MattyFixes.VerboseItemsLog((LogLevel)16, () => $"{item.itemProperties.itemName}({((NetworkBehaviour)item).NetworkObjectId}) was found OutOfBounds, teleporting inside!");
				Transform obj = transform;
				bounds = shipInnerRoomBounds.bounds;
				obj.position = bounds.center;
				item.targetFloorPosition = transform.localPosition;
				item.FallToGround(false, false, default(Vector3));
				MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{item.itemProperties.itemName}({((NetworkBehaviour)item).NetworkObjectId}) new pos: {item.targetFloorPosition}");
			}
		}
	}

	[HarmonyTranspiler]
	[HarmonyAfter(new string[] { "ShaosilGaming.GeneralImprovements" })]
	[HarmonyPatch(typeof(GameNetworkManager), "SaveItemsInShip")]
	private static IEnumerable<CodeInstruction> SaveItemsCorrectly(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator)
	{
		//IL_015e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0164: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		MethodInfo method = typeof(OutOfBoundsItemsFix).GetMethod("GetAdjustedPosition", AccessTools.all);
		MethodInfo method2 = typeof(Component).GetProperty("transform", AccessTools.all)?.GetMethod;
		MethodInfo method3 = typeof(Transform).GetProperty("position", AccessTools.all)?.GetMethod;
		ILInjector iLInjector = new ILInjector(list, ilGenerator).Find(ILMatcher.Ldloc(), ILMatcher.Ldloc(), ILMatcher.Ldloc(), ILMatcher.Predicate((CodeInstruction i) => i.opcode == OpCodes.Ldelem_Ref), ILMatcher.Callvirt(method2, "SaveItemsCorrectly", "./Plugin/src/Patches/OutOfBoundsItemsFix.cs", 85), ILMatcher.Callvirt(method3, "SaveItemsCorrectly", "./Plugin/src/Patches/OutOfBoundsItemsFix.cs", 86));
		if (!iLInjector.IsValid)
		{
			MattyFixes.Log.LogWarning((object)"GameNetworkManager.SaveItemsInShip patch failed!!");
			MattyFixes.Log.LogDebug((object)string.Join("\n", iLInjector.ReleaseInstructions()));
			return list;
		}
		iLInjector.GoToMatchEnd().Back(2).Remove(2)
			.Insert(new CodeInstruction(OpCodes.Call, (object)method));
		MattyFixes.Log.LogDebug((object)"SaveItemsInShip Patched");
		return iLInjector.ReleaseInstructions();
	}

	private static Vector3 GetAdjustedPosition(GrabbableObject grabbable)
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_0096: Unknown result type (might be due to invalid IL or missing references)
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		Vector3 position = ((Component)grabbable).transform.position;
		if (!MattyFixes.PluginConfig.OutOfBounds.Enabled.Value)
		{
			return position;
		}
		if (grabbable.isHeld || grabbable.isHeldByEnemy || !grabbable.hasHitGround)
		{
			return position;
		}
		Vector3 newPos = position;
		newPos += Vector3.down * grabbable.itemProperties.verticalOffset;
		newPos += Vector3.up * MattyFixes.PluginConfig.OutOfBounds.VerticalOffset.Value;
		MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) fixing saved position pos:{position} newpos:{newPos}");
		return newPos;
	}

	[HarmonyTranspiler]
	[HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
	private static IEnumerable<CodeInstruction> FixSpawns(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator)
	{
		List<CodeInstruction> list = instructions.ToList();
		if (!MattyFixes.PluginConfig.OutOfBounds.Enabled.Value)
		{
			return list;
		}
		if (!MattyFixes.PluginConfig.OutOfBounds.SpawnInFurniture.Value)
		{
			return list;
		}
		MethodInfo method = typeof(RoundManager).GetMethod("GetRandomNavMeshPositionInBoxPredictable", new Type[6]
		{
			typeof(Vector3),
			typeof(float),
			typeof(NavMeshHit),
			typeof(System.Random),
			typeof(int),
			typeof(float)
		});
		FieldInfo field = typeof(Item).GetField("verticalOffset", AccessTools.all);
		MethodInfo method2 = typeof(Vector3).GetMethod("op_Multiply", new Type[2]
		{
			typeof(Vector3),
			typeof(float)
		});
		MethodInfo method3 = typeof(Vector3).GetMethod("op_Addition", new Type[2]
		{
			typeof(Vector3),
			typeof(Vector3)
		});
		ILInjector iLInjector = new ILInjector(list, ilGenerator).Find(ILMatcher.Call(method, "FixSpawns", "./Plugin/src/Patches/OutOfBoundsItemsFix.cs", 150));
		if (!iLInjector.IsValid)
		{
			MattyFixes.Log.LogWarning((object)"RoundManager.SpawnScrapInLevel patch failed 1!!");
			MattyFixes.Log.LogDebug((object)string.Join("\n", iLInjector.ReleaseInstructions()));
			return list;
		}
		iLInjector.Find(ILMatcher.Ldfld(field, "FixSpawns", "./Plugin/src/Patches/OutOfBoundsItemsFix.cs", 161), ILMatcher.Call(method2, "FixSpawns", "./Plugin/src/Patches/OutOfBoundsItemsFix.cs", 162), ILMatcher.Call(method3, "FixSpawns", "./Plugin/src/Patches/OutOfBoundsItemsFix.cs", 163), ILMatcher.Stloc());
		if (!iLInjector.IsValid)
		{
			MattyFixes.Log.LogWarning((object)"RoundManager.SpawnScrapInLevel patch failed 2!!");
			MattyFixes.Log.LogDebug((object)string.Join("\n", iLInjector.ReleaseInstructions()));
			return list;
		}
		iLInjector.GoToMatchEnd().Back(1).GoToPush(0)
			.RemoveLastMatch();
		MattyFixes.Log.LogDebug((object)"RoundManager.SpawnScrapInLevel patched");
		return iLInjector.ReleaseInstructions();
	}
}

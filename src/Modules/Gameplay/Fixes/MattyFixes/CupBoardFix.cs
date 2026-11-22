using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;
using LogLevel = BepInEx.Logging.LogLevel;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal class CupBoardFix
{
	internal struct ClosetHolder
	{
		public readonly UnlockableItem Unlockable;

		public readonly GameObject gameObject;

		public readonly List<ShelfHolder> Shelves;

		public readonly Collider Collider;

		public bool IsInitialized;

		public ClosetHolder()
		{
			IsInitialized = false;
			Unlockable = StartOfRound.Instance.unlockablesList.unlockables.Find((UnlockableItem u) => u.unlockableName == "Cupboard");
			gameObject = GameObject.Find("/Environment/HangarShip/StorageCloset");
			Collider = gameObject.GetComponent<Collider>();
			Shelves = gameObject.GetComponentsInChildren<PlaceableObjectsSurface>().Select(delegate(PlaceableObjectsSurface s)
			{
				ShelfHolder result = default(ShelfHolder);
				result.Shelf = s;
				result.Collider = ((Component)s).GetComponent<Collider>();
				return result;
			}).ToList();
		}
	}

	internal struct ShelfHolder
	{
		public PlaceableObjectsSurface Shelf;

		public Collider Collider;
	}

	private static ClosetHolder? _closet;

	internal static ClosetHolder Closet
	{
		get
		{
			ClosetHolder valueOrDefault = _closet.GetValueOrDefault();
			if (!_closet.HasValue)
			{
				valueOrDefault = new ClosetHolder();
				_closet = valueOrDefault;
			}
			return _closet.Value;
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(StartOfRound), "OnLocalDisconnect")]
	[HarmonyPatch(typeof(StartOfRound), "OnDestroy")]
	private static void ResetOnDisconnect()
	{
		_closet = null;
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(StartOfRound), "SyncShipUnlockablesClientRpc")]
	private static void AfterCupboardSync(StartOfRound __instance)
	{
		if (!((NetworkBehaviour)(object)__instance).IsRPCClientStage() || ((NetworkBehaviour)__instance).IsServer)
		{
			return;
		}
		ClosetHolder closet = Closet;
		if (closet.IsInitialized)
		{
			MattyFixes.VerboseCupboardLog((LogLevel)4, () => "SyncShipUnlockablesClientRpc Cupboard Triggered but was already Initialized!");
			return;
		}
		closet.IsInitialized = true;
		if (closet.Unlockable.inStorage)
		{
			return;
		}
		closet.gameObject.GetComponent<AutoParentToShip>().MoveToOffset();
		Physics.SyncTransforms();
		GrabbableObject[] source = Object.FindObjectsOfType<GrabbableObject>();
		foreach (GrabbableObject item in source.Where((GrabbableObject g) => g.isInShipRoom))
		{
			float offset = 0f;
			if (item.hasHitGround)
			{
				offset = item.itemProperties.verticalOffset;
			}
			ShelfCheck(item, offset);
		}
	}

	[HarmonyPostfix]
	[HarmonyPriority(0)]
	[HarmonyPatch(typeof(StartOfRound), "LoadShipGrabbableItems")]
	private static void OnServerSpawn(GrabbableObject __instance)
	{
		ClosetHolder closet = Closet;
		if (closet.IsInitialized)
		{
			MattyFixes.VerboseCupboardLog((LogLevel)4, () => "LoadShipGrabbableItems Cupboard Triggered but was already Initialized!");
			return;
		}
		closet.IsInitialized = true;
		if (closet.Unlockable.inStorage)
		{
			return;
		}
		closet.gameObject.GetComponent<AutoParentToShip>().MoveToOffset();
		Physics.SyncTransforms();
		GrabbableObject[] source = Object.FindObjectsOfType<GrabbableObject>();
		foreach (GrabbableObject item in source.Where((GrabbableObject g) => g.isInShipRoom))
		{
			ShelfCheck(item);
		}
	}

	private static void ShelfCheck(GrabbableObject grabbable, float offset = 0f)
	{
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_0108: Unknown result type (might be due to invalid IL or missing references)
		//IL_010c: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_0127: Unknown result type (might be due to invalid IL or missing references)
		//IL_0284: Unknown result type (might be due to invalid IL or missing references)
		//IL_0289: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0193: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fa: Unknown result type (might be due to invalid IL or missing references)
		MattyFixes.VerboseCupboardLog((LogLevel)16, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) - Cupboard Triggered!");
		if (grabbable is ClipboardItem || (grabbable is PhysicsProp && grabbable.itemProperties.itemName == "Sticky note"))
		{
			return;
		}
		float value = MattyFixes.PluginConfig.CupBoard.Tolerance.Value;
		float num = value * value;
		try
		{
			Vector3 pos = ((Component)grabbable).transform.position + Vector3.down * offset;
			MattyFixes.VerboseCupboardLog((LogLevel)32, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) - Item pos {pos}!");
			ClosetHolder closet = Closet;
			float distance = float.MaxValue;
			PlaceableObjectsSurface val = null;
			Vector3? closest = null;
			MattyFixes.VerboseCupboardLog((LogLevel)32, delegate
			{
				//IL_003a: Unknown result type (might be due to invalid IL or missing references)
				//IL_003f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0042: Unknown result type (might be due to invalid IL or missing references)
				string itemName = grabbable.itemProperties.itemName;
				object arg2 = ((NetworkBehaviour)grabbable).NetworkObjectId;
				Bounds bounds2 = closet.Collider.bounds;
				return $"{itemName}({arg2}) - Cupboard pos {bounds2.min}!";
			});
			Collider collider = closet.Collider;
			float y = pos.y;
			Bounds bounds = collider.bounds;
			if (y < bounds.max.y)
			{
				bounds = collider.bounds;
				if (bounds.SqrDistance(pos) <= num)
				{
					foreach (ShelfHolder shelf in closet.Shelves)
					{
						Vector3 val2 = shelf.Collider.ClosestPointOnBounds(pos);
						float tmp = pos.y - val2.y;
						MattyFixes.VerboseCupboardLog((LogLevel)32, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) - Shelve is {tmp} away!");
						if (tmp >= 0f && tmp < distance)
						{
							val = shelf.Shelf;
							distance = tmp;
							closest = val2;
						}
					}
					MattyFixes.VerboseCupboardLog((LogLevel)32, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) - Chosen Shelve is {distance} away!");
					MattyFixes.VerboseCupboardLog((LogLevel)32, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) - With hitpoint at {closest}!");
				}
			}
			Transform transform = ((Component)grabbable).transform;
			if ((Object)(object)val != (Object)null)
			{
				Vector3 newPos = closest.Value + Vector3.up * grabbable.itemProperties.verticalOffset;
				transform.parent = closet.gameObject.transform;
				transform.position = newPos;
				grabbable.targetFloorPosition = transform.localPosition;
				MattyFixes.VerboseCupboardLog((LogLevel)16, () => $"{grabbable.itemProperties.itemName}({((NetworkBehaviour)grabbable).NetworkObjectId}) - Pos on shelf {newPos}!");
			}
		}
		catch (Exception arg)
		{
			MattyFixes.Log.LogError((object)$"Exception while checking for Cupboard {arg}");
		}
	}
}

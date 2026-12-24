using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Ext.Huntdown.Patches;

[HarmonyPatch(typeof(HoarderBugAI))]
internal class HoarderBugAIPatch
{
	private static float _blunderbugShootTimer = 3f;

	private static float _blunderbugAngryTimer = 0f;

	[HarmonyPatch("Start")]
	[HarmonyPostfix]
	public static void WeaponiseBugs(HoarderBugAI __instance)
	{
		if (!Huntdown._isHost)
		{
			return;
		}
		for (int i = 0; i < Mission.AliveEnemies.Count; i++)
		{
			if (!(__instance == Mission.AliveEnemies[i]))
			{
				continue;
			}
			if (Huntdown._currentMission.Name == "Bug Mafia")
			{
				for (int j = 0; j < StartOfRound.Instance.allItemsList.itemsList.Count; j++)
				{
					if (StartOfRound.Instance.allItemsList.itemsList[j].ToString() == Huntdown._storedItems[10].ID)
					{
						GameObject gameObject = Object.Instantiate(StartOfRound.Instance.allItemsList.itemsList[j].spawnPrefab, __instance.serverPosition, Quaternion.identity, StartOfRound.Instance.propsContainer);
						gameObject.GetComponent<GrabbableObject>().fallTime = 0f;
						NetworkObject component = gameObject.GetComponent<NetworkObject>();
						GrabbableObject component2 = component.gameObject.GetComponent<GrabbableObject>();
						__instance.targetItem = null;
						HoarderBugAI.HoarderBugItems.Add(new HoarderBugItem(component2, HoarderBugItemStatus.Owned, __instance.nestPosition));
						__instance.heldItem = HoarderBugAI.HoarderBugItems[HoarderBugAI.HoarderBugItems.Count - 1];
						component2.parentObject = __instance.grabTarget;
						component2.hasHitGround = false;
						component2.isHeldByEnemy = true;
						component2.grabbableToEnemies = false;
						component2.grabbable = true;
						component2.GrabItemFromEnemy(__instance);
						component2.EnablePhysics(enable: false);
						component.Spawn();
						__instance.GrabItemServerRpc(component);
					}
				}
			}
			else if (Huntdown._currentMission.Name == "Stabbin' Bros")
			{
				for (int k = 0; k < StartOfRound.Instance.allItemsList.itemsList.Count; k++)
				{
					if (StartOfRound.Instance.allItemsList.itemsList[k].ToString() == Huntdown._storedItems[75].ID)
					{
						GameObject gameObject2 = Object.Instantiate(StartOfRound.Instance.allItemsList.itemsList[k].spawnPrefab, __instance.serverPosition, Quaternion.identity, StartOfRound.Instance.propsContainer);
						gameObject2.GetComponent<GrabbableObject>().fallTime = 0f;
						gameObject2.GetComponent<GrabbableObject>().SetScrapValue(Random.Range(4, 7));
						NetworkObject component3 = gameObject2.GetComponent<NetworkObject>();
						GrabbableObject component4 = component3.gameObject.GetComponent<GrabbableObject>();
						__instance.targetItem = null;
						HoarderBugAI.HoarderBugItems.Add(new HoarderBugItem(component4, HoarderBugItemStatus.Owned, __instance.nestPosition));
						__instance.heldItem = HoarderBugAI.HoarderBugItems[HoarderBugAI.HoarderBugItems.Count - 1];
						component4.parentObject = __instance.grabTarget;
						component4.hasHitGround = false;
						component4.isHeldByEnemy = true;
						component4.grabbableToEnemies = false;
						component4.grabbable = true;
						component4.GrabItemFromEnemy(__instance);
						component4.EnablePhysics(enable: false);
						component3.Spawn();
						__instance.GrabItemServerRpc(component3);
					}
				}
			}
			else
			{
				if (!(Huntdown._currentMission.Name == "Blunderbug"))
				{
					continue;
				}
				for (int l = 0; l < StartOfRound.Instance.allItemsList.itemsList.Count; l++)
				{
					if (StartOfRound.Instance.allItemsList.itemsList[l].ToString() == Huntdown._storedItems[59].ID)
					{
						GameObject gameObject3 = Object.Instantiate(StartOfRound.Instance.allItemsList.itemsList[l].spawnPrefab, __instance.serverPosition, Quaternion.identity, RoundManager.Instance.spawnedScrapContainer);
						gameObject3.GetComponent<GrabbableObject>().fallTime = 0f;
						NetworkObject component5 = gameObject3.GetComponent<NetworkObject>();
						GrabbableObject component6 = component5.gameObject.GetComponent<GrabbableObject>();
						__instance.targetItem = null;
						HoarderBugAI.HoarderBugItems.Add(new HoarderBugItem(component6, HoarderBugItemStatus.Owned, __instance.nestPosition));
						__instance.heldItem = HoarderBugAI.HoarderBugItems[HoarderBugAI.HoarderBugItems.Count - 1];
						component6.parentObject = __instance.grabTarget;
						component6.hasHitGround = false;
						component6.isHeldByEnemy = true;
						component6.grabbableToEnemies = false;
						component6.grabbable = false;
						component6.GrabItemFromEnemy(__instance);
						component6.EnablePhysics(enable: false);
						component5.Spawn();
						__instance.GrabItemServerRpc(component5);
					}
				}
			}
		}
	}

	[HarmonyPatch("DropItem")]
	[HarmonyPrefix]
	public static bool ForcePreventDrop(HoarderBugAI __instance)
	{
		if (!KeepsItem(__instance))
		{
			return true;
		}
		__instance.targetItem = null;
		return false;
	}

	// 1.7.4: auch HoarderBugFix fragt das (dort wird schon das Senden gesperrt)
	internal static bool KeepsItem(HoarderBugAI bug)
	{
		if (!Huntdown._isHost || Huntdown._currentMission == null)
		{
			return false;
		}
		for (int i = 0; i < Mission.AliveEnemies.Count; i++)
		{
			if (bug == Mission.AliveEnemies[i] && !bug.isEnemyDead && (Huntdown._currentMission.Name == "Bug Mafia" || Huntdown._currentMission.Name == "Blunderbug" || Huntdown._currentMission.Name == "Stabbin' Bros"))
			{
				return true;
			}
		}
		return false;
	}

	private static void ShootGun(ShotgunItem item, HoarderBugAI instance)
	{
		if (item.safetyOn)
		{
			item.safetyOn = false;
		}
		if (item.shellsLoaded == 0)
		{
			item.shellsLoaded = 2;
		}
		Vector3 position = instance.watchingPlayer.transform.position;
		Vector3 forward = item.shotgunRayPoint.forward;
		item.ShootGunServerRpc(position, forward);
	}

	[HarmonyPatch("Update")]
	[HarmonyPostfix]
	public static void BlunderShoot(HoarderBugAI __instance)
	{
		for (int i = 0; i < Mission.AliveEnemies.Count; i++)
		{
			if (!(__instance == Mission.AliveEnemies[i]) || !(Huntdown._currentMission.Name == "Blunderbug"))
			{
				continue;
			}
			_blunderbugShootTimer += Time.deltaTime;
			if (__instance.heldItem == null)
			{
				continue;
			}
			GrabbableObject itemGrabbableObject = __instance.heldItem.itemGrabbableObject;
			if (itemGrabbableObject == null)
			{
				continue;
			}
			if (itemGrabbableObject.GetComponent<ShotgunItem>() != null && __instance.angryTimer > 0f)
			{
				_blunderbugAngryTimer += Time.deltaTime;
				// wütend, aber gerade niemand im Blick (watchingPlayer null): warten statt schießen, sonst Fehler in jedem Bild
				if (_blunderbugAngryTimer >= 1f && _blunderbugShootTimer >= 3f && __instance.watchingPlayer != null)
				{
					ShootGun((ShotgunItem)itemGrabbableObject, __instance);
					_blunderbugShootTimer = 0f;
				}
			}
			else if (__instance.angryTimer <= 0f)
			{
				_blunderbugAngryTimer = 0f;
			}
		}
	}
}

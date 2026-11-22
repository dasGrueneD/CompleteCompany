using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace LethalFlow.Ext.LethalFixes;

[HarmonyPatch]
internal static class Patches_Enemy
{
	internal static Dictionary<string, int> outsideObjectWidths = new Dictionary<string, int>();

	internal static List<Transform> cachedOutsideObjects = new List<Transform>();

	public static bool ShouldDenyLocation(GameObject[] spawnDenialPoints, Vector3 spawnPosition)
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		bool flag = false;
		for (int i = 0; i < spawnDenialPoints.Length; i++)
		{
			if (((bool)((Object)(object)spawnDenialPoints[i])) && Vector3.Distance(spawnPosition, spawnDenialPoints[i].transform.position) < 16f)
			{
				flag = true;
				break;
			}
		}
		if (!flag)
		{
			foreach (Transform cachedOutsideObject in cachedOutsideObjects)
			{
				if (!((Object)(object)cachedOutsideObject == (Object)null))
				{
					string key = ((Object)cachedOutsideObject).name.Replace("(Clone)", "");
					if (outsideObjectWidths.ContainsKey(key) && Vector3.Distance(spawnPosition, cachedOutsideObject.position) <= (float)outsideObjectWidths[key])
					{
						flag = true;
						break;
					}
				}
			}
		}
		return flag;
	}

	[HarmonyPatch(typeof(RoundManager), "SpawnMapObjects")]
	[HarmonyPostfix]
	public static void Fix_OutdoorEnemySpawn_CacheValues(RoundManager __instance)
	{
		//IL_00c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Expected O, but got Unknown
		outsideObjectWidths.Clear();
		cachedOutsideObjects.Clear();
		if (__instance.currentLevel.spawnableMapObjects.Length >= 1)
		{
			SpawnableOutsideObject[] array = __instance.currentLevel.spawnableOutsideObjects.Select((SpawnableOutsideObjectWithRarity x) => x.spawnableObject).ToArray();
			foreach (SpawnableOutsideObject val in array)
			{
				if ((Object)(object)val.prefabToSpawn != (Object)null && !outsideObjectWidths.ContainsKey(((Object)val.prefabToSpawn).name))
				{
					outsideObjectWidths.Add(((Object)val.prefabToSpawn).name, val.objectWidth);
				}
			}
			foreach (Transform item in __instance.mapPropsContainer.transform)
			{
				Transform val2 = item;
				if ((Object)(object)val2 != (Object)null && outsideObjectWidths.ContainsKey(((Object)val2).name.Replace("(Clone)", "")))
				{
					cachedOutsideObjects.Add(val2);
				}
			}
		}
		PluginLoader.logSource.LogInfo((object)$"Cached {cachedOutsideObjects.Count} Outside Map Objects");
	}

	[HarmonyPatch(typeof(RoundManager), "PositionWithDenialPointsChecked")]
	[HarmonyPrefix]
	public static bool Fix_OutdoorEnemySpawn_Denial(ref RoundManager __instance, ref Vector3 __result, Vector3 spawnPosition, GameObject[] spawnPoints, EnemyType enemyType)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0080: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		if (spawnPoints.Length == 0)
		{
			return true;
		}
		if (ShouldDenyLocation(__instance.spawnDenialPoints, spawnPosition))
		{
			bool flag = false;
			List<Vector3> list = (from x in spawnPoints
				select x.transform.position into x
				orderby Vector3.Distance(spawnPosition, x)
				select x).ToList();
			while (!flag && list.Count > 0)
			{
				Vector3 val = list[0];
				list.RemoveAt(0);
				if (!ShouldDenyLocation(__instance.spawnDenialPoints, val))
				{
					Vector3 randomNavMeshPositionInBoxPredictable = __instance.GetRandomNavMeshPositionInBoxPredictable(val, 10f, default(NavMeshHit), __instance.AnomalyRandom, __instance.GetLayermaskForEnemySizeLimit(enemyType, false, -1), 1f);
					if (!ShouldDenyLocation(__instance.spawnDenialPoints, randomNavMeshPositionInBoxPredictable))
					{
						flag = true;
						__result = randomNavMeshPositionInBoxPredictable;
						break;
					}
				}
			}
			if (!flag)
			{
				__result = spawnPosition;
			}
		}
		else
		{
			__result = spawnPosition;
		}
		return false;
	}

	[HarmonyPatch(typeof(EnemyAI), "Start")]
	[HarmonyPostfix]
	public static void EnemyAI_Start(EnemyAI __instance)
	{
		if ((Object)(object)__instance.dieSFX == (Object)null && (Object)(object)__instance.enemyType.deathSFX != (Object)null && (__instance is BaboonBirdAI || __instance is HoarderBugAI || __instance is NutcrackerEnemyAI))
		{
			__instance.dieSFX = __instance.enemyType.deathSFX;
		}
	}

	[HarmonyPatch(typeof(RadMechAI), "Update")]
	[HarmonyPrefix]
	public static void RadMech_SetFinishingFlight(RadMechAI __instance, ref bool ___finishingFlight, ref bool ___inFlyingMode)
	{
		if (!((NetworkBehaviour)__instance).IsServer && ((EnemyAI)__instance).previousBehaviourStateIndex == 2 && ((EnemyAI)__instance).currentBehaviourStateIndex != 2)
		{
			if (___finishingFlight)
			{
				___finishingFlight = false;
			}
			if (___inFlyingMode)
			{
				___inFlyingMode = false;
				((EnemyAI)__instance).inSpecialAnimation = false;
			}
		}
	}

	[HarmonyPatch(typeof(MaskedPlayerEnemy), "DoAIInterval")]
	[HarmonyPostfix]
	public static void MaskedEnemy_DoAIInterval(MaskedPlayerEnemy __instance)
	{
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		if (GameNetworkManager.Instance.gameVersionNum < 64 && !((EnemyAI)__instance).isEnemyDead && ((EnemyAI)__instance).currentBehaviourStateIndex == 0 && (Object)(object)__instance.elevatorScript == (Object)null && (!(__instance.interestInShipCooldown >= 17f) || !(Vector3.Distance(((Component)__instance).transform.position, StartOfRound.Instance.elevatorTransform.position) < 22f)) && Time.realtimeSinceStartup - __instance.timeAtLastUsingEntrance > 3f && ((EnemyAI)__instance).GetClosestPlayer(!((EnemyAI)__instance).isOutside, false, false) == null)
		{
			bool flag = __instance.GoTowardsEntrance();
			if (Vector3.Distance(((Component)__instance).transform.position, __instance.mainEntrancePosition) < 1f)
			{
				__instance.TeleportMaskedEnemyAndSync(RoundManager.FindMainEntrancePosition(true, !((EnemyAI)__instance).isOutside), !((EnemyAI)__instance).isOutside);
			}
			else if (flag && __instance.searchForPlayers.inProgress)
			{
				((EnemyAI)__instance).StopSearch(__instance.searchForPlayers, true);
			}
		}
	}

	public static void RadMech_FixThreatTransform(RadMechAI __instance)
	{
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		if (!((bool)((Object)(object)__instance.focusedThreatTransform)) && ((EnemyAI)__instance).currentBehaviourStateIndex == 1 && GameNetworkManager.Instance.gameVersionNum < 64)
		{
			GameObject val = (GameObject)(((object)GameObject.Find("RadMechTarget")) ?? ((object)new GameObject("RadMechTarget")));
			val.transform.position = new Vector3(0f, -5000f, 0f);
			__instance.focusedThreatTransform = val.transform;
		}
	}

	[HarmonyPatch(typeof(RadMechAI), "MoveTowardsThreat")]
	[HarmonyPrefix]
	public static void RadMechAI_MoveTowardsThreat(RadMechAI __instance)
	{
		RadMech_FixThreatTransform(__instance);
	}

	[HarmonyPatch(typeof(RadMechAI), "Update")]
	[HarmonyPrefix]
	public static void RadMechAI_Update(RadMechAI __instance)
	{
		RadMech_FixThreatTransform(__instance);
	}
}

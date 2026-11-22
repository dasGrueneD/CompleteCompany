using LethalFlow.Modules;
using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Ext.Huntdown.Patches;

[HarmonyPatch(typeof(RoundManager))]
internal class RoundManagerPatch
{
	private static Vector3 _lastEnemyKilledPosition;

	public static int CalculateTotalWeight()
	{
		Huntdown._logger.LogInfo("Calculating total weight of all missions...");
		int num = 0;
		for (int i = 0; i < Huntdown._possibleMissions.Length; i++)
		{
			if (Huntdown._possibleMissions[i].Enabled)
			{
				Huntdown._logger.LogInfo("Adding " + Huntdown._possibleMissions[i].Name + "'s weight of " + Huntdown._possibleMissions[i].Weight + " to total weight.");
				num += Huntdown._possibleMissions[i].Weight;
			}
			else
			{
				Huntdown._logger.LogInfo(Huntdown._possibleMissions[i].Name + " is a disabled mission, not adding weight.");
			}
			Huntdown._logger.LogInfo("New total weight: " + num + ".");
		}
		Huntdown._logger.LogInfo("Final total weight: " + num + ".");
		return num;
	}

	public static bool ChooseRandomMission(int weightTotal)
	{
		Huntdown._logger.LogInfo("Choosing random mission...");
		int num = new System.Random().Next(0, weightTotal);
		bool flag = false;
		for (int i = 0; i < Huntdown._possibleMissions.Length; i++)
		{
			if (!Huntdown._possibleMissions[i].Enabled)
			{
				continue;
			}
			Huntdown._logger.LogInfo("Rolling for the mission " + Huntdown._possibleMissions[i].Name + ".");
			Huntdown._logger.LogInfo("Rolled " + (num - Huntdown._possibleMissions[i].Weight));
			if ((num -= Huntdown._possibleMissions[i].Weight) < 0 && !flag)
			{
				flag = true;
				Huntdown._currentMission = Huntdown._possibleMissions[i];
				if ((bool)ConfigSettings.ConfigEntries[2].BoxedValue)
				{
					Huntdown._possibleMissions[i].Weight = Huntdown._possibleMissions[i].BaseWeight;
				}
				Huntdown._logger.LogInfo("Mission chosen: " + Huntdown._currentMission.Name + ".");
			}
			else if ((bool)ConfigSettings.ConfigEntries[2].BoxedValue)
			{
				Huntdown._possibleMissions[i].Weight += Huntdown._possibleMissions[i].BaseWeight;
			}
		}
		return flag;
	}

	[HarmonyPatch("Start")]
	[HarmonyPrefix]
	public static void SetIsHost()
	{
		Huntdown._isHost = RoundManager.Instance.NetworkManager.IsHost;
		Huntdown._logger.LogInfo("Is the player the host: " + Huntdown._isHost + ".");
		if (Huntdown._currentMission != null)
		{
			Huntdown._currentMission.End();
		}
	}

	[HarmonyPatch("BeginEnemySpawning")]
	[HarmonyPostfix]
	public static void SpawnTargetPatch(ref SelectableLevel ___currentLevel, ref EnemyVent[] ___allEnemyVents)
	{
		if (!Huntdown._isHost)
		{
			Huntdown._currentMission = null;
			return;
		}
		if (LethalFlow.Modules.Story.LeftBehind.SuppressHunt)   // 0.78: Sonderauftrag "Drei Crewmates" auf Embrion
		{
			Huntdown._currentMission = null;
			LethalFlow.Modules.Gameplay.Ideas.HuntBridge.HostNone();
			return;
		}
		if (!Mission.RollMissionChance())
		{
			Huntdown._currentMission = null;
			LethalFlow.Modules.Gameplay.Ideas.HuntBridge.HostNone();
			return;
		}
		StartRandom(ref ___currentLevel, ___allEnemyVents);
	}

	// LethalFlow: ausgelagert, damit "Auftragsbörse" (Skill WIR-8) neu würfeln kann
	internal static void StartRandom(ref SelectableLevel ___currentLevel, EnemyVent[] ___allEnemyVents)
	{
		Mission.TotalWeight = CalculateTotalWeight();
		if (!ChooseRandomMission(Mission.TotalWeight))
		{
			Huntdown._logger.LogError("Error: Somehow no mission was selected, do you have all your missions disabled?.");
			return;
		}
		try
		{
			Huntdown._logger.LogInfo("Attempting to generate mission '" + Huntdown._currentMission.Name + "'.");
			Huntdown._currentMission.Start(ref ___currentLevel, ___allEnemyVents);
			Huntdown._logger.LogInfo("Mission '" + Huntdown._currentMission.Name + "' generated successfully.");
		}
		catch (Exception ex)
		{
			Huntdown._logger.LogError("There was an error when trying to generate the mission.\n" + ex.Message);
		}
		Huntdown._rewardCredits = UnityEngine.Random.Range(Huntdown.CreditMin, Huntdown.CreditMax + 1);
		if (LethalFlow.Modules.Skills.Skills.Active && LethalFlow.Modules.Skills.Skills.Has("WIR-7")) Huntdown._rewardCredits = Mathf.RoundToInt(Huntdown._rewardCredits * 1.5f); // Kopfgeld
		string rewardLine = Huntdown.CreditReward ? L.T("\n<color=green>BELOHNUNG: </color><color=white>", "\n<color=green>REWARD: </color><color=white>") + Huntdown._rewardCredits + " Credits</color>" : "";
		LethalFlow.LethalFlowPlugin.Log.LogInfo("[Sprache] Jagd-Chat in " + L.Current + " (En=" + L.En + ")");
		LethalFlow.Modules.Gameplay.Ideas.HuntBridge.HostStart(Huntdown._currentMission.Name, (int)ConfigSettings.ConfigEntries[0].BoxedValue);
		if ((int)ConfigSettings.ConfigEntries[0].BoxedValue == 0)
		{
			HUDManager.Instance.AddTextToChatOnServer(L.T("<color=purple>ZIEL: </color><color=white>", "<color=purple>TARGET: </color><color=white>") + LethalFlow.Modules.Gameplay.Ideas.HuntBridge.ChatName(Huntdown._currentMission.Name) + "</color>" + rewardLine);
		}
		else if ((int)ConfigSettings.ConfigEntries[0].BoxedValue == 1)
		{
			HUDManager.Instance.AddTextToChatOnServer(L.T("<color=purple>ZIEL: </color><color=white>???</color>", "<color=purple>TARGET: </color><color=white>???</color>") + rewardLine);
		}
		if ((int)ConfigSettings.ConfigEntries[0].BoxedValue == 0)
		{
			Huntdown._terminalNode.displayText = L.T("Euer Auftrag: ", "Your contract: ") + LethalFlow.Modules.Gameplay.Ideas.HuntBridge.ChatName(Huntdown._currentMission.Name) + (Huntdown.CreditReward ? L.T("\nBelohnung: ", "\nReward: ") + Huntdown._rewardCredits + " Credits" : "");
		}
		else
		{
			Huntdown._terminalNode.displayText = L.T("Der Auftrag wird nicht angezeigt (Einstellung 'Ziel anzeigen').", "The contract is not shown (setting 'Ziel anzeigen').");
		}
	}

	[HarmonyPatch("Update")]
	[HarmonyPostfix]
	public static void CheckEnemyDead()
	{
		if (Huntdown._currentMission == null || !Huntdown._isHost)
		{
			return;
		}
		for (int i = 0; i < Mission.AliveEnemies.Count; i++)
		{
			if (Mission.AliveEnemies[i] != null)
			{
				_lastEnemyKilledPosition = Mission.AliveEnemies[i].transform.position;
				if (Mission.AliveEnemies[i].isEnemyDead)
				{
					try
					{
						Huntdown._lastEnemyKilled = Mission.AliveEnemies[i];
						Mission.AliveEnemies.RemoveAt(i);
						HUDManager.Instance.AddTextToChatOnServer("(" + (Mission._maxEnemies - Mission.AliveEnemies.Count) + "/" + Mission._maxEnemies + ") " + L.T("<color=purple>ZIELE ERLEDIGT</color>", "<color=purple>TARGETS DOWN</color>"));
						Huntdown._logger.LogInfo("The mission enemy '" + Huntdown._lastEnemyKilled.name + "' was killed.");
					}
					catch (Exception ex)
					{
						Huntdown._logger.LogError("A mission enemy was killed, but there was an error.\n" + ex.Message);
					}
					break;
				}
			}
			else
			{
				try
				{
					Mission.AliveEnemies.RemoveAt(i);
					i--;
					HUDManager.Instance.AddTextToChatOnServer("(" + (Mission._maxEnemies - Mission.AliveEnemies.Count) + "/" + Mission._maxEnemies + ") " + L.T("<color=purple>ZIELE ERLEDIGT</color>", "<color=purple>TARGETS DOWN</color>"));
				}
				catch (Exception ex2)
				{
					Huntdown._logger.LogError("A mission enemy was destroyed, but there was an error.\n" + ex2.Message);
				}
			}
		}
		if (Mission.AliveEnemies.Count == 0)
		{
			Huntdown._logger.LogInfo("Mission '" + Huntdown._currentMission.Name + "'has been completed!");
			if ((int)ConfigSettings.ConfigEntries[0].BoxedValue == 0)
			{
				Huntdown._terminalNode.displayText = L.T("Ihr habt gerade keinen Auftrag.", "You have no contract right now.");
			}
			else
			{
				Huntdown._terminalNode.displayText = L.T("Der Auftrag wird nicht angezeigt (Einstellung 'Ziel anzeigen').", "The contract is not shown (setting 'Ziel anzeigen').");
			}
			System.Random rand = new System.Random();
			Huntdown._logger.LogInfo("Spawning default reward");
			if (Huntdown.CreditReward) PayCredits();
			else SpawnMissionReward(rand);
			Huntdown._currentMission.End();
			LethalFlow.Modules.Gameplay.Ideas.HuntBridge.HostEnd(true);
		}
	}

	[HarmonyPatch("waitForScrapToSpawnToSync")]
	[HarmonyPrefix]
	public static void StoreGeneratedScrap(ref NetworkObjectReference[] spawnedScrap, ref int[] scrapValues)
	{
		if (Huntdown._isHost)
		{
			Huntdown._logger.LogInfo("Storing values for scrap generated on new level.");
			Huntdown._allScrapNetwork = spawnedScrap;
			Huntdown._allScrapValue = scrapValues;
		}
	}

	// 0.42.7: Belohnung direkt aufs Konto (Host setzt groupCredits und gleicht mit allen ab, wie ein Verkauf)
	private static void PayCredits()
	{
		Terminal t = UnityEngine.Object.FindObjectOfType<Terminal>();
		if (t == null) { Huntdown._logger.LogWarning("Kein Terminal gefunden, Credits nicht überwiesen."); return; }
		int amount = Huntdown._rewardCredits;
		t.groupCredits += amount;
		t.SyncGroupCreditsClientRpc(t.groupCredits, t.numberOfItemsInDropship);
		Huntdown._logger.LogInfo($"Belohnung {amount} Credits überwiesen, Konto jetzt {t.groupCredits}.");
		HUDManager.Instance.AddTextToChatOnServer(L.T("<color=purple>AUFTRAG ERFÜLLT</color>\n<color=green>BELOHNUNG: </color><color=white>", "<color=purple>CONTRACT DONE</color>\n<color=green>REWARD: </color><color=white>") + amount + L.T(" Credits überwiesen</color>", " credits transferred</color>"));
	}

	private static void SpawnMissionReward(System.Random rand)
	{
		int index = rand.Next(0, Huntdown._currentMission.RewardPool.Rewards.Count);
		StoredItem storedItem = Huntdown._currentMission.RewardPool.Rewards[index];
		GameObject gameObject = UnityEngine.Object.Instantiate(storedItem.GameItem.spawnPrefab, _lastEnemyKilledPosition, Quaternion.identity, RoundManager.Instance.spawnedScrapContainer);
		GrabbableObject component = gameObject.GetComponent<GrabbableObject>();
		component.transform.rotation = Quaternion.Euler(component.itemProperties.restingRotation);
		component.fallTime = 0f;
		new System.Random();
		int num = rand.Next(0, 11) - 5;
		if (storedItem.GameItem.isScrap)
		{
			if (Huntdown._currentMission.RewardPool.Value + num > 0)
			{
				component.SetScrapValue(Huntdown._currentMission.RewardPool.Value + num);
			}
			else
			{
				component.SetScrapValue(Huntdown._currentMission.RewardPool.Value);
			}
		}
		try
		{
			NetworkObject component2 = gameObject.GetComponent<NetworkObject>();
			component2.Spawn();
			HUDManager.Instance.AddTextToChatOnServer(L.T("<color=purple>AUFTRAG ERFÜLLT</color>\n<color=green>BELOHNUNG: </color><color=white>", "<color=purple>CONTRACT DONE</color>\n<color=green>REWARD: </color><color=white>") + storedItem.Name + "</color>");
			if (storedItem.GameItem.isScrap)
			{
				int resultBefore = 0;
				Array.ForEach(Huntdown._allScrapValue, delegate(int value)
				{
					resultBefore += value;
				});
				Huntdown._logger.LogInfo("Value of total scrap before correction: " + resultBefore);
				Huntdown._logger.LogInfo("Length of AllScrapNetwork array: " + Huntdown._allScrapNetwork.Length);
				NetworkObjectReference[] array = new NetworkObjectReference[Huntdown._allScrapNetwork.Length + 1];
				Huntdown._logger.LogInfo("Length of correctedScrapNetworkArray array: " + array.Length);
				Huntdown._allScrapNetwork.CopyTo(array, 0);
				array[Huntdown._allScrapNetwork.Length] = component2;
				int[] array2 = new int[Huntdown._allScrapValue.Length + 1];
				Huntdown._allScrapValue.CopyTo(array2, 0);
				array2[Huntdown._allScrapValue.Length] = component.scrapValue;
				Huntdown._logger.LogInfo("Attempting to sync server and client scrap values.");
				RoundManager.Instance.SyncScrapValuesClientRpc(array, array2);
				int resultAfter = 0;
				Array.ForEach(array2, delegate(int value)
				{
					resultAfter += value;
				});
				Huntdown._logger.LogInfo("Value of total scrap after correction: " + resultAfter);
			}
		}
		catch (Exception ex)
		{
			Huntdown._logger.LogError("Calculation of new total scrap in level failed.\n" + ex.Message);
		}
	}
}

using LethalFlow.Modules;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LethalFlow.Ext.Huntdown.Patches;

[HarmonyPatch(typeof(Terminal))]
internal class TerminalPatch
{
	[HarmonyPatch("Start")]
	[HarmonyPostfix]
	public static void StoreObjects(ref Terminal __instance, ref SelectableLevel[] ___moonsCatalogueList)
	{
		if (!Huntdown._objectsStored)
		{
			Huntdown._logger.LogInfo("Attempting to store enemies and items for later use.");
			try
			{
				List<SpawnableEnemyWithRarity> list = new List<SpawnableEnemyWithRarity>();
				SelectableLevel[] array = ___moonsCatalogueList;
				foreach (SelectableLevel selectableLevel in array)
				{
					list.AddRange(selectableLevel.Enemies);
					list.AddRange(selectableLevel.OutsideEnemies);
					foreach (SpawnableEnemyWithRarity enemy in list)
					{
						if (!Huntdown._storedEnemies.Any((StoredEnemy b) => b.ID == enemy.enemyType.ToString()))
						{
							continue;
						}
						for (int j = 0; j < Huntdown._storedEnemies.Length; j++)
						{
							if (Huntdown._storedEnemies[j].ID == enemy.enemyType.ToString() && Huntdown._storedEnemies[j].SpawnableEnemy == null)
							{
								Huntdown._storedEnemies[j].SpawnableEnemy = enemy;
								Huntdown._storedEnemies[j].Name = enemy.enemyType.enemyName;
								Huntdown._logger.LogInfo("Stored: " + Huntdown._storedEnemies[j].Name + ".");
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				Huntdown._logger.LogError(ex.Message);
			}
			Huntdown._objectsStored = true;
			Huntdown._logger.LogInfo("Finished storing enemies and items.");
		}
		try
		{
			Huntdown._terminalNode.displayText = L.T("Nur der Host kann den Auftrag hier abrufen, und erst nach der Landung.", "Only the host can check the contract here, and only after landing.");
			Huntdown._terminalNode.clearPreviousText = true;
			Huntdown._terminalKeyword.word = "target";
			Huntdown._terminalKeyword.specialKeywordResult = Huntdown._terminalNode;
			TerminalKeyword[] array2 = new TerminalKeyword[__instance.terminalNodes.allKeywords.Length + 1];
			__instance.terminalNodes.allKeywords.CopyTo(array2, 0);
			array2[__instance.terminalNodes.allKeywords.Length] = Huntdown._terminalKeyword;
			__instance.terminalNodes.allKeywords = array2;
		}
		catch (Exception ex2)
		{
			Huntdown._logger.LogError("Couldn't create terminal 'target' command.\n" + ex2.Message);
		}
	}
}

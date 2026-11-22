using LethalFlow.Modules;
using HarmonyLib;

namespace LethalFlow.Ext.Huntdown.Patches;

[HarmonyPatch(typeof(StartOfRound))]
internal class StartOfRoundPatch
{
	[HarmonyPatch("Start")]
	[HarmonyPrefix]
	public static void IsPlayerHost(StartOfRound __instance)
	{
		Huntdown._isHost = __instance.IsServer || __instance.IsHost;
	}

	[HarmonyPatch("ShipLeave")]
	[HarmonyPrefix]
	public static void ShipLeavePatch(StartOfRound __instance)
	{
		if (Huntdown._isHost && Huntdown._currentMission != null)
		{
			HUDManager.Instance.AddTextToChatOnServer(L.T("<color=red>AUFTRAG GESCHEITERT. ZIEL WAR: </color><color=white>", "<color=red>CONTRACT FAILED. TARGET WAS: </color><color=white>") + LethalFlow.Modules.Gameplay.Ideas.HuntBridge.ChatName(Huntdown._currentMission.Name) + "</color>");
			LethalFlow.Modules.Gameplay.Ideas.HuntBridge.HostEnd(false);
			Huntdown._currentMission.End();
		}
	}

	[HarmonyPatch("Start")]
	[HarmonyPostfix]
	public static void StoreItems()
	{
		if (!Huntdown._isHost)
		{
			return;
		}
		for (int i = 0; i < StartOfRound.Instance.allItemsList.itemsList.Count; i++)
		{
			for (int j = 0; j < Huntdown._storedItems.Length; j++)
			{
				if (StartOfRound.Instance.allItemsList.itemsList[i].ToString() == Huntdown._storedItems[j].ID)
				{
					Huntdown._storedItems[j].GameItem = StartOfRound.Instance.allItemsList.itemsList[i];
					Huntdown._storedItems[j].Name = StartOfRound.Instance.allItemsList.itemsList[i].itemName;
					break;
				}
			}
		}
	}
}

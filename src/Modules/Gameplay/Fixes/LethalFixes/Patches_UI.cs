using Dissonance;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace LethalFlow.Ext.LethalFixes;

[HarmonyPatch]
internal static class Patches_UI
{
	[HarmonyPatch(typeof(StartOfRound), "Update")]
	[HarmonyPostfix]
	[HarmonyWrapSafe]
	public static void SpeakingIndicator_VAC(StartOfRound __instance)
	{
		if (FixesConfig.VACSpeakingIndicator.Value && ((bool)((Object)(object)GameNetworkManager.Instance)) && ((bool)((Object)(object)GameNetworkManager.Instance.localPlayerController)) && !IngamePlayerSettings.Instance.settings.pushToTalk && IngamePlayerSettings.Instance.settings.micEnabled && (Object)(object)__instance.voiceChatModule != (Object)null && !__instance.voiceChatModule.IsMuted)
		{
			VoicePlayerState val = __instance.voiceChatModule.FindPlayer(__instance.voiceChatModule.LocalPlayerName);
			if (val != null && val.IsSpeaking)
			{
				((Behaviour)HUDManager.Instance.PTTIcon).enabled = true;
			}
		}
	}

	[HarmonyPatch(typeof(NetworkSceneManager), "PopulateScenePlacedObjects")]
	[HarmonyPostfix]
	public static void Fix_LANUsernameBillboard()
	{
		PlayerControllerB[] allPlayerScripts = StartOfRound.Instance.allPlayerScripts;
		foreach (PlayerControllerB val in allPlayerScripts)
		{
			((TMP_Text)val.usernameBillboardText).text = val.playerUsername;
		}
	}

	[HarmonyPatch(typeof(MenuManager), "OnEnable")]
	[HarmonyPostfix]
	public static void AlignMenuButtons(MenuManager __instance, Button ___startHostButton)
	{
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)(object)___startHostButton != (Object)null)
		{
			float x = ((Component)___startHostButton).transform.localPosition.x;
			float z = ((Component)___startHostButton).transform.localPosition.z;
			Button[] componentsInChildren = __instance.menuButtons.GetComponentsInChildren<Button>(true);
			foreach (Button val in componentsInChildren)
			{
				((Component)val).transform.localPosition = new Vector3(x, ((Component)val).transform.localPosition.y, z);
			}
		}
	}

	[HarmonyPatch(typeof(QuickMenuManager), "OpenQuickMenu")]
	[HarmonyPostfix]
	public static void DebugMenu_ButtonStateText(QuickMenuManager __instance)
	{
		TextMeshProUGUI component = ((Component)__instance.debugMenuUI.transform.Find("Image/ToggleTestRoomButton/Text (TMP)")).GetComponent<TextMeshProUGUI>();
		((TMP_Text)component).text = (((Object)(object)StartOfRound.Instance.testRoom != (Object)null) ? "Test Room: Enabled" : "Test Room: Disabled");
		((TMP_Text)component).fontSize = 12f;
		((TMP_Text)((Component)__instance.debugMenuUI.transform.Find("Image/ToggleInvincibility/Text (TMP)")).GetComponent<TextMeshProUGUI>()).text = ((!StartOfRound.Instance.allowLocalPlayerDeath) ? "God Mode: Enabled" : "God Mode: Disabled");
	}

	[HarmonyPatch(typeof(StartOfRound), "Debug_EnableTestRoomClientRpc")]
	[HarmonyPostfix]
	public static void DebugMenu_ButtonStateText_TestRoom(bool enable)
	{
		((TMP_Text)((Component)Object.FindFirstObjectByType<QuickMenuManager>().debugMenuUI.transform.Find("Image/ToggleTestRoomButton/Text (TMP)")).GetComponent<TextMeshProUGUI>()).text = (enable ? "Test Room: Enabled" : "Test Room: Disabled");
	}

	[HarmonyPatch(typeof(StartOfRound), "Debug_ToggleAllowDeathClientRpc")]
	[HarmonyPostfix]
	public static void DebugMenu_ButtonStateText_Invincibility(bool allowDeath)
	{
		((TMP_Text)((Component)Object.FindFirstObjectByType<QuickMenuManager>().debugMenuUI.transform.Find("Image/ToggleInvincibility/Text (TMP)")).GetComponent<TextMeshProUGUI>()).text = ((!allowDeath) ? "God Mode: Enabled" : "God Mode: Disabled");
	}
}

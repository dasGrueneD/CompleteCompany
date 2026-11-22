using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Modules.Ship.TwoRadar.IL;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship.TwoRadar;

internal static class PatchVanillaBugs
{
	[HarmonyFinalizer]
	[HarmonyPatch(typeof(PlayerControllerB), "ConnectClientToPlayerObject")]
	[HarmonyAfter(new string[] { "Zaggy1024.OpenBodyCams" })]
	private static void ConnectClientToPlayerObjectPostfix()
	{
		UpdateMonitoredPlayerNames();
	}

	[HarmonyTranspiler]
	[HarmonyPatch(typeof(PlayerControllerB), "SendNewPlayerValuesClientRpc")]
	private static IEnumerable<CodeInstruction> SendNewPlayerValuesClientRpcTranspiler(IEnumerable<CodeInstruction> instructions)
	{
		CodeInstruction variable;
		CodeInstruction variable2;
		ILInjector iLInjector = new ILInjector(instructions).Find(ILMatcher.Call(Reflection.m_StartOfRound_Instance, "SendNewPlayerValuesClientRpcTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchVanillaBugs.cs", 55), ILMatcher.Ldfld(Reflection.f_StartOfRound_mapScreen, "SendNewPlayerValuesClientRpcTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchVanillaBugs.cs", 56), ILMatcher.Ldfld(Reflection.f_ManualCameraRenderer_radarTargets, "SendNewPlayerValuesClientRpcTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchVanillaBugs.cs", 57), ILMatcher.Ldloc().CaptureAs(out variable), ILMatcher.Callvirt(Reflection.m_List_TransformAndName_get_Item, "SendNewPlayerValuesClientRpcTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchVanillaBugs.cs", 59), ILMatcher.Ldloc().CaptureAs(out variable2), ILMatcher.Stfld(Reflection.f_TransformAndName_name, "SendNewPlayerValuesClientRpcTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchVanillaBugs.cs", 61));
		if (!iLInjector.IsValid)
		{
			if (!Chainloader.PluginInfos.ContainsKey("mattymatty.LobbyControl"))
			{
				TwoRadar.Instance.Logger.LogWarning((object)"Failed to patch SendNewPlayerValuesClientRpc to set the correct transform index's name.");
				TwoRadar.Instance.Logger.LogWarning((object)"LobbyControl is not installed, but another mod may have fixed this vanilla bug.");
			}
			return instructions;
		}
		return iLInjector.ReplaceLastMatch(new CodeInstruction(OpCodes.Call, (object)Reflection.m_StartOfRound_Instance), new CodeInstruction(OpCodes.Ldfld, (object)Reflection.f_StartOfRound_mapScreen), new CodeInstruction(OpCodes.Call, (object)Reflection.m_StartOfRound_Instance), new CodeInstruction(OpCodes.Ldfld, (object)Reflection.f_StartOfRound_allPlayerScripts), variable, new CodeInstruction(OpCodes.Ldelem, (object)typeof(PlayerControllerB)), new CodeInstruction(OpCodes.Call, (object)Reflection.m_Component_Transform), variable2, new CodeInstruction(OpCodes.Call, (object)typeof(ManualCameraRenderer).GetMethod("ChangeNameOfTargetTransform", new Type[2]
		{
			typeof(Transform),
			typeof(string)
		}))).ReleaseInstructions();
	}

	private static void UpdateMonitoredPlayerNames()
	{
		TwoRadar.EnsureAllMapRenderersHaveValidTargets();
	}

	[HarmonyPatch(typeof(StartOfRound), "OnClientConnect")]
	[HarmonyTranspiler]
	public static IEnumerable<CodeInstruction> OnClientConnectTranspiler(IEnumerable<CodeInstruction> instructions)
	{
		ILInjector iLInjector = new ILInjector(instructions).Find(ILMatcher.Call(typeof(StartOfRound).GetMethod("OnPlayerConnectedClientRpc", BindingFlags.Instance | BindingFlags.NonPublic), "OnClientConnectTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchVanillaBugs.cs", 101)).GoToMatchEnd();
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to find the call to OnPlayerConnectedClientRpc in StartOfRound.OnClientConnect().");
			return instructions;
		}
		return iLInjector.Insert(new CodeInstruction(OpCodes.Call, (object)typeof(PatchVanillaBugs).GetMethod("SynchronizeMapTargetsToNewClient", BindingFlags.Static | BindingFlags.NonPublic))).ReleaseInstructions();
	}

	private static void SynchronizeMapTargetsToNewClient()
	{
		StartOfRound.Instance.mapScreen.SwitchRadarTargetClientRpc(StartOfRound.Instance.mapScreen.targetTransformIndex);
		TwoRadar.TerminalMapRenderer.SwitchRadarTargetClientRpc(TwoRadar.TerminalMapRenderer.targetTransformIndex);
	}
}

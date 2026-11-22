using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using LethalFlow.Modules.Ship.TwoRadar.IL;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace LethalFlow.Modules.Ship.TwoRadar;

[HarmonyPatch(typeof(Terminal))]
internal static class PatchTerminal
{
	[HarmonyPostfix]
	[HarmonyPatch("Awake")]
	public static void AwakePostfix(Terminal __instance)
	{
		TwoRadar.Terminal = __instance;
		TerminalCommands.Initialize();
	}

	[HarmonyPrefix]
	[HarmonyPatch("Start")]
	private static void StartPrefix()
	{
		GameObject gameObject = ((Component)TwoRadar.Terminal).gameObject;
		GameObject val = GameObject.Find("Systems/GameSystems/ItemSystems");
		if ((Object)(object)val == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Could not find the ItemSystems object.");
			return;
		}
		Transform obj = val.transform.Find("MapCamera");
		GameObject val2 = ((obj != null) ? ((Component)obj).gameObject : null);
		if ((Object)(object)val2 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Could not find the default map camera.");
			return;
		}
		ManualCameraRenderer val3 = StartOfRound.Instance?.mapScreen;
		if ((Object)(object)val3 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Default map camera renderer is null.");
			return;
		}
		Transform obj2 = val.transform.Find("MapScreenUI");
		GameObject val4 = ((obj2 != null) ? ((Component)obj2).gameObject : null);
		if ((Object)(object)val4 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Could not find the map screen UI.");
			return;
		}
		GameObject val5 = Object.Instantiate<GameObject>(val2, val.transform, false);
		Camera val6 = ((val5 != null) ? val5.GetComponent<Camera>() : null);
		if ((Object)(object)val6 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to clone the default map camera.");
			return;
		}
		((Object)val5).name = "TerminalMapCamera";
		GameObject val7 = Object.Instantiate<GameObject>(val4, val.transform, false);
		Canvas val8 = ((val7 != null) ? val7.GetComponent<Canvas>() : null);
		val8.worldCamera = val6;
		if ((Object)(object)val8 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to clone the default map's UI.");
			return;
		}
		((Object)val7).name = "TerminalMapScreenUI";
		Transform obj3 = val7.transform.Find("PlanetVideoReel");
		GameObject val9 = ((obj3 != null) ? ((Component)obj3).gameObject : null);
		Transform obj4 = val7.transform.Find("PlanetDescription");
		GameObject val10 = ((obj4 != null) ? ((Component)obj4).gameObject : null);
		if ((Object)(object)val9 == (Object)null || (Object)(object)val10 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to delete duplicated planet description.");
			return;
		}
		Object.Destroy((Object)(object)val9);
		Object.Destroy((Object)(object)val10);
		Transform obj5 = val7.transform.Find(((Object)val3.shipArrowUI).name);
		GameObject val11 = ((obj5 != null) ? ((Component)obj5).gameObject : null);
		Transform val12 = val11.transform.Find(((Object)val3.shipArrowPointer).name);
		Transform obj6 = val7.transform.Find(((Object)val3.shipIcon).name);
		GameObject val13 = ((obj6 != null) ? ((Component)obj6).gameObject : null);
		if ((Object)(object)val11 == (Object)null || (Object)(object)val12 == (Object)null || (Object)(object)val13 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to get cloned ship arrow pointer.");
			return;
		}
		Transform obj7 = val7.transform.Find(((Object)val3.LostSignalUI).name);
		GameObject val14 = ((obj7 != null) ? ((Component)obj7).gameObject : null);
		if ((Object)(object)val14 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to get cloned signal lost text UI.");
			return;
		}
		Transform val15 = val7.transform.Find("MonitoringPlayerUIContainer");
		Transform obj8 = val15.Find("PlayerBeingMonitored");
		TextMeshProUGUI val16 = ((obj8 != null) ? ((Component)obj8).GetComponent<TextMeshProUGUI>() : null);
		if ((Object)(object)val16 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to get cloned player name text UI.");
			return;
		}
		((Behaviour)val16).enabled = true;
		Transform obj9 = val15.Find(((Object)val3.headMountedCamUI).name);
		RawImage val17 = ((obj9 != null) ? ((Component)obj9).GetComponent<RawImage>() : null);
		if ((Object)(object)val17 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to get cloned head mounted cam view UI.");
			return;
		}
		((Behaviour)val17).enabled = true;
		Transform obj10 = val15.Find(((Object)val3.localPlayerPlaceholder).name);
		Image val18 = ((obj10 != null) ? ((Component)obj10).GetComponent<Image>() : null);
		if ((Object)(object)val18 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to get the local player placeholder head mounted cam view UI.");
			return;
		}
		((Behaviour)val18).enabled = true;
		Transform obj11 = val15.Find(((Object)val3.compassRose).name);
		Image val19 = ((obj11 != null) ? ((Component)obj11).GetComponent<Image>() : null);
		if ((Object)(object)val19 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to get cloned compass UI.");
			return;
		}
		((Behaviour)val19).enabled = true;
		Animator componentInChildren = val5.GetComponentInChildren<Animator>();
		if ((Object)(object)componentInChildren == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to find new map flash animation.");
			return;
		}
		Camera val20 = Object.Instantiate<Camera>(val3.headMountedCam, val.transform, false);
		if ((Object)(object)val20 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to create a head mounted camera for the terminal map.");
			return;
		}
		((Object)val20).name = "TerminalHeadMountedCamera";
		val20.targetTexture = new RenderTexture(val3.headMountedCam.targetTexture);
		val17.texture = (Texture)(object)val20.targetTexture;
		LineRenderer val21 = Object.Instantiate<LineRenderer>(val3.lineFromRadarTargetToExit, val.transform, false);
		if ((Object)(object)val21 == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to create a new map exit line for the terminal.");
			return;
		}
		((Object)val21).name = "TerminalMapExitLine";
		GameObject obj12 = GameObject.Find("Environment/HangarShip/Terminal");
		if ((Object)(object)((obj12 != null) ? obj12.GetComponentInChildren<MeshRenderer>() : null) == (Object)null)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to find terminal object mesh.");
			return;
		}
		ManualCameraRenderer val22 = gameObject.AddComponent<ManualCameraRenderer>();
		val22.cameraNearPlane = val3.cameraNearPlane;
		val22.cameraFarPlane = val3.cameraFarPlane;
		val22.cam = val6;
		val22.mapCamera = val6;
		val22.cam.targetTexture = new RenderTexture(val3.cam.targetTexture)
		{
			name = "TerminalMapTexture",
			filterMode = TwoRadar.TextureFiltering.Value
		};
		val22.mapCameraStationaryUI = val3.mapCameraStationaryUI;
		val22.shipArrowUI = val11;
		val22.shipArrowPointer = val12;
		val22.shipIcon = val13;
		val22.compassRose = val19;
		val22.headMountedCam = val20;
		val22.headMountedCamData = ((Component)val20).GetComponent<HDAdditionalCameraData>();
		val22.headMountedCamPositionOffset = val3.headMountedCamPositionOffset;
		val22.headMountedCamRotationOffset = val3.headMountedCamRotationOffset;
		val22.headMountedCamUI = val17;
		val22.localPlayerPlaceholder = val18;
		val22.LostSignalUI = val14;
		val22.mapCameraAnimator = componentInChildren;
		val22.lineFromRadarTargetToExit = val21;
		val22.targetedPlayer = val3.targetedPlayer;
		TerminalNode val23 = ((IEnumerable<CompatibleNoun>)((IEnumerable<TerminalKeyword>)TwoRadar.Terminal.terminalNodes.allKeywords).FirstOrDefault((Func<TerminalKeyword, bool>)((TerminalKeyword keyword) => keyword.word == "view"))?.compatibleNouns).FirstOrDefault((Func<CompatibleNoun, bool>)((CompatibleNoun noun) => noun.noun.word == "monitor"))?.result;
		if ((Object)(object)val23 != (Object)null)
		{
			val23.displayTexture = (Texture)(object)val22.cam.targetTexture;
			TwoRadar.Instance.Logger.LogInfo((object)("Terminal node '" + ((Object)val23).name + "' will now use a separate texture."));
		}
		TwoRadar.TerminalMapRenderer = val22;
		TwoRadar.TerminalMapScreenUICanvas = val8;
		TwoRadar.TerminalMapScreenPlayerName = val16;
		val3.SyncOrderOfRadarBoostersInList();
		TwoRadar.UpdateZoomFactors();
	}

	[HarmonyTranspiler]
	[HarmonyPatch("RunTerminalEvents")]
	[HarmonyPatch("ParsePlayerSentence")]
	[HarmonyPatch("CheckForPlayerNameCommand")]
	private static IEnumerable<CodeInstruction> TranspileRunTerminalEvents(IEnumerable<CodeInstruction> instructions)
	{
		return new ILInjector(instructions).ReplaceMainMapWithTerminalMap().ReleaseInstructions();
	}

	[HarmonyPrefix]
	[HarmonyPatch("RunTerminalEvents")]
	private static bool RunTerminalEventsPrefix(TerminalNode __0)
	{
		return TerminalCommands.ProcessNode(__0);
	}
}

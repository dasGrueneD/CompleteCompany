using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.Rendering;

namespace LethalFlow.Modules.Ship.TwoRadar;

// Schiff-Modul: Zwei Radarkarten (0.30, übernommen aus TwoRadarMaps 1.6.5 von Zaggy1024, MIT-Lizenz).
// Das Terminal bekommt eine eigene Radarkarte: "switch"/"view monitor" am Terminal ändern nur noch die Terminal-Karte,
// der große Monitor vorne bleibt bei seinem Spieler. Nachtsicht der Karte wirkt auch draußen.
// Weggelassen: Kompatibilität zu OpenBodyCams-Bild-im-Bild, EnhancedRadarBooster und LobbyControl.
public static class TwoRadar
{
	internal sealed class LogShim { public void LogInfo(object o) => LethalFlowPlugin.Log.LogInfo("[Zwei Radarkarten] " + o); public void LogWarning(object o) => LethalFlowPlugin.Log.LogWarning("[Zwei Radarkarten] " + o); public void LogError(object o) => LethalFlowPlugin.Log.LogError("[Zwei Radarkarten] " + o); }
	internal sealed class InstanceShim { public LogShim Logger { get; } = new LogShim(); }
	internal static readonly InstanceShim Instance = new InstanceShim();
	internal static Harmony Harmony => LethalFlowPlugin.H;

	public static ConfigEntry<FilterMode> TextureFiltering;
	public static ConfigEntry<bool> EnableZoom;
	public static ConfigEntry<string> ZoomLevels;
	public static ConfigEntry<int> DefaultZoomLevel;
	public static ConfigEntry<bool> EnableTeleportCommand;
	public static ConfigEntry<bool> EnableTeleportCommandShorthand;
	private const string DEFAULT_ZOOM_LEVELS = "30, 45, 60";
	internal static Terminal Terminal;
	internal static ShipTeleporter Teleporter;
	public static ManualCameraRenderer TerminalMapRenderer;
	public static TextMeshProUGUI TerminalMapScreenPlayerName;
	public static Canvas TerminalMapScreenUICanvas;
	public static float[] TerminalMapZoomLevelOptions;
	public static int TerminalMapZoomLevel;

	internal static void Install()
	{
		var c = LethalFlowPlugin.Cfg;
		const string sec = "Zwei Radarkarten";
		TextureFiltering = c.Bind(sec, "Pixel-Filter", (FilterMode)0, "Point = scharfe Pixel, Bilinear/Trilinear = weich.");
		TextureFiltering.SettingChanged += delegate { if (TerminalMapRenderer != null) TerminalMapRenderer.cam.targetTexture.filterMode = TextureFiltering.Value; };
		EnableZoom = c.Bind(sec, "Zoom-Befehle", false, "Terminal-Befehle 'zoom', 'zoom in', 'zoom out', 'reset zoom' für die Terminal-Karte.");
		EnableZoom.SettingChanged += delegate { TerminalCommands.Initialize(); };
		ZoomLevels = c.Bind(sec, "Zoom-Stufen", DEFAULT_ZOOM_LEVELS, "Kartengrößen der Zoom-Stufen, durch Komma getrennt (kleiner = näher, 30 = normal).");
		ZoomLevels.SettingChanged += delegate { UpdateZoomFactors(); };
		DefaultZoomLevel = c.Bind(sec, "Start-Zoomstufe", 0, "Welche Zoom-Stufe am Anfang gilt (erste = 0).");
		EnableTeleportCommand = c.Bind(sec, "Befehl activate teleporter", false, "Terminal-Befehl 'activate teleporter' holt den Spieler der Terminal-Karte ins Schiff (LethalFlow hat schon 'tp').");
		EnableTeleportCommand.SettingChanged += delegate { TerminalCommands.Initialize(); };
		EnableTeleportCommandShorthand = c.Bind(sec, "Kurzbefehl tp", false, "Zusätzlich 'tp' als Kurzform (nur wenn der Befehl oben an ist; überschreibt dann LethalFlows 'tp').");
		EnableTeleportCommandShorthand.SettingChanged += delegate { TerminalCommands.Initialize(); };
		Harmony.PatchAll(typeof(PatchTerminal));
		Harmony.PatchAll(typeof(PatchVanillaBugs));
		Harmony.PatchAll(typeof(PatchManualCameraRenderer));
		PatchShipTeleporter.Apply();
		RenderPipelineManager.beginCameraRendering += BeforeCameraRendering;
		Active = true;
		LethalFlowPlugin.Log.LogInfo("Zwei Radarkarten: aktiv.");
	}

	internal static bool Active { get; private set; }

	// LethalFlow Skill-Tree: "Zweite Radarkarte" (SCH-11). Ohne den Skill zeigt das Terminal dieselbe Karte wie der Schiffsmonitor.
	internal static bool Locked => LethalFlow.Modules.Skills.Skills.Active && !LethalFlow.Modules.Skills.Skills.Has("SCH-11");
	public static ManualCameraRenderer TermMap() => Locked || TerminalMapRenderer == null ? StartOfRound.Instance.mapScreen : TerminalMapRenderer;

	public static void BeforeCameraRendering(ScriptableRenderContext context, Camera camera)
	{
		ManualCameraRenderer val = StartOfRound.Instance?.mapScreen;
		if ((Object)(object)val == (Object)null)
		{
			return;
		}
		ManualCameraRenderer val2 = null;
		((Renderer)val.lineFromRadarTargetToExit).forceRenderingOff = true;
		if ((Object)(object)camera == (Object)(object)val.cam)
		{
			val2 = val;
		}
		if ((Object)(object)TerminalMapRenderer != (Object)null)
		{
			((Renderer)TerminalMapRenderer.lineFromRadarTargetToExit).forceRenderingOff = true;
			if ((Object)(object)camera == (Object)(object)TerminalMapRenderer.cam)
			{
				if (Locked && TerminalMapRenderer.targetTransformIndex != val.targetTransformIndex)
					SetTargetIndex(TerminalMapRenderer, val.targetTransformIndex);
				val2 = TerminalMapRenderer;
			}
		}
		if (!((Object)(object)val2 == (Object)null))
		{
			((Renderer)val2.lineFromRadarTargetToExit).forceRenderingOff = false;
			SetContourMapVisibility(val2);
		}
	}

	private static void SetContourMapVisibility(ManualCameraRenderer map)
	{
		GameObject contourMap = StartOfRound.Instance.mapScreen.contourMap;
		if (!((Object)(object)contourMap == (Object)null))
		{
			if ((Object)(object)map.targetedPlayer == (Object)null && P.HeadTarget(map).transform.position.y <= -80f)
			{
				contourMap.SetActive(false);
				return;
			}
			if ((Object)(object)map.targetedPlayer != (Object)null && map.targetedPlayer.isInsideFactory)
			{
				contourMap.SetActive(false);
				return;
			}
			contourMap.SetActive(true);
			contourMap.transform.position = new Vector3(contourMap.transform.position.x, P.HeadTarget(map).transform.position.y - 1.5f, contourMap.transform.position.z);
		}
	}

	private static bool TargetIsValid(Transform targetTransform)
	{
		if ((Object)(object)targetTransform == (Object)null)
		{
			return false;
		}
		PlayerControllerB val = default(PlayerControllerB);
		if (!((Component)((Component)targetTransform).transform).TryGetComponent<PlayerControllerB>(out val))
		{
			return true;
		}
		if (!val.isPlayerControlled && !val.isPlayerDead)
		{
			return (Object)(object)val.redirectToEnemy != (Object)null;
		}
		return true;
	}

	internal static void SetTargetIndex(ManualCameraRenderer mapRenderer, int targetIndex)
	{
		if (targetIndex >= 0 && targetIndex < mapRenderer.radarTargets.Count)
		{
			mapRenderer.targetTransformIndex = targetIndex;
			mapRenderer.targetedPlayer = ((Component)mapRenderer.radarTargets[targetIndex].transform).GetComponent<PlayerControllerB>();
		}
	}

	internal static int GetNextValidTarget(List<TransformAndName> targets, int initialIndex)
	{
		int count = targets.Count;
		for (int i = 0; i < count; i++)
		{
			int num = (initialIndex + i) % count;
			if (TargetIsValid(targets[num]?.transform))
			{
				return num;
			}
		}
		return -1;
	}

	internal static void StartTargetTransition(ManualCameraRenderer mapRenderer, int targetIndex)
	{
		if (P.Coro(mapRenderer) != null)
		{
			((MonoBehaviour)mapRenderer).StopCoroutine(P.Coro(mapRenderer));
		}
		P.Coro(mapRenderer) = ((MonoBehaviour)mapRenderer).StartCoroutine(P.UpdateTarget(mapRenderer, targetIndex, true));
	}

	internal static void EnsureMapRendererHasValidTarget(ManualCameraRenderer mapRenderer)
	{
		int nextValidTarget = GetNextValidTarget(mapRenderer.radarTargets, mapRenderer.targetTransformIndex);
		if (nextValidTarget != -1)
		{
			StartTargetTransition(mapRenderer, nextValidTarget);
		}
	}

	public static void EnsureAllMapRenderersHaveValidTargets()
	{
		if (((NetworkBehaviour)StartOfRound.Instance.mapScreen).IsOwner)
		{
			EnsureMapRendererHasValidTarget(StartOfRound.Instance.mapScreen);
		}
		EnsureMapRendererHasValidTarget(TerminalMapRenderer);
	}

	public static void UpdateZoomFactors(string factors)
	{
		try
		{
			TerminalMapZoomLevelOptions = (from s in factors.Split(new char[2] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
				select float.Parse(s.Trim(), CultureInfo.InvariantCulture)).ToArray();
		}
		catch (Exception arg)
		{
			Instance.Logger.LogError((object)$"Failed to parse terminal map radar zoom levels: {arg}");
			UpdateZoomFactors("30, 45, 60");
		}
		SetZoomLevel(DefaultZoomLevel.Value);
	}

	public static void UpdateZoomFactors()
	{
		UpdateZoomFactors(ZoomLevels.Value);
	}

	public static float GetZoomOrthographicSize()
	{
		return TerminalMapZoomLevelOptions[TerminalMapZoomLevel];
	}

	public static void SetZoomLevel(int level)
	{
		if (!((Object)(object)TerminalMapRenderer == (Object)null))
		{
			TerminalMapRenderer.mapCameraAnimator.SetTrigger("Transition");
			TerminalMapZoomLevel = Math.Max(0, Math.Min(level, TerminalMapZoomLevelOptions.Length - 1));
			TerminalMapRenderer.cam.orthographicSize = GetZoomOrthographicSize();
		}
	}

	public static void CycleTerminalMapZoom()
	{
		SetZoomLevel((TerminalMapZoomLevel + 1) % TerminalMapZoomLevelOptions.Length);
	}

	public static void ZoomTerminalMapIn()
	{
		SetZoomLevel(TerminalMapZoomLevel - 1);
	}

	public static void ZoomTerminalMapOut()
	{
		SetZoomLevel(TerminalMapZoomLevel + 1);
	}

	public static void TeleportTarget(int targetIndex)
	{
		ManualCameraRenderer mapScreen = StartOfRound.Instance.mapScreen;
		if (mapScreen.targetTransformIndex >= mapScreen.radarTargets.Count)
		{
			Instance.Logger.LogError((object)$"Attempted to teleport target #{targetIndex} which is out of bounds of the {mapScreen.radarTargets.Count} targets available.");
		}
		else if ((Object)(object)Teleporter == (Object)null)
		{
			Instance.Logger.LogError((object)$"Attempted to teleport target #{targetIndex} ({mapScreen.radarTargets[targetIndex].name}) with no teleporter.");
		}
		else if (!(P.Cooldown(Teleporter) > 0f))
		{
			int targetTransformIndex = mapScreen.targetTransformIndex;
			SetTargetIndex(mapScreen, targetIndex);
			Teleporter.PressTeleportButtonOnLocalClient();
			SetTargetIndex(mapScreen, targetTransformIndex);
		}
	}
}

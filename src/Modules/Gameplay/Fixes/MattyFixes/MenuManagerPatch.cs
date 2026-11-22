using System;
using HarmonyLib;
using UnityEngine;
using LethalFlow.Ext.VertexLibrary;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch(typeof(MenuManager))]
internal static class MenuManagerPatch
{
	internal static bool GameHasLoaded;

	private static bool _isFirstLoad = true;

	[HarmonyPrefix]
	[HarmonyPatch("Awake")]
	private static void OnAwake(MenuManager __instance)
	{
		GameHasLoaded = true;
	}

	[HarmonyFinalizer]
	[HarmonyPatch("Start")]
	private static void OnStart(MenuManager __instance)
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		if (!_isFirstLoad)
		{
			return;
		}
		_isFirstLoad = false;
		try
		{
			GrabbableObject[] array = Resources.FindObjectsOfTypeAll<GrabbableObject>();
			MattyFixes.Log.LogWarning((object)$"Caching vertexes for {array.Length} items!");
			GrabbableObject[] array2 = array;
			foreach (GrabbableObject val in array2)
			{
				Transform transform = ((Component)val).transform;
				ExecutionOptions val2 = new ExecutionOptions();
				val2.CullingMask = MattyFixes.VisibleLayerMask;
				val2.LogHandler = MattyFixes.VerboseMeshLog;
				val2.VertexCache = VertexesExtensions.GlobalPartialCache;
				VertexesExtensions.CacheVertexes(transform, val2);
			}
		}
		catch (Exception arg)
		{
			MattyFixes.Log.LogFatal((object)$"Exception while caching items: {arg}");
		}
	}
}

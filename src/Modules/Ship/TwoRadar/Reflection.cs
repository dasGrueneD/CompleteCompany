using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship.TwoRadar;

public static class Reflection
{
	public static readonly MethodInfo m_Component_Transform = typeof(Component).GetMethod("get_transform");

	public static readonly MethodInfo m_StartOfRound_Instance = typeof(StartOfRound).GetMethod("get_Instance");

	public static readonly FieldInfo f_StartOfRound_allPlayerScripts = typeof(StartOfRound).GetField("allPlayerScripts");

	public static readonly FieldInfo f_StartOfRound_mapScreen = typeof(StartOfRound).GetField("mapScreen");

	public static readonly FieldInfo f_StartOfRound_mapScreenPlayerName = typeof(StartOfRound).GetField("mapScreenPlayerName");

	public static readonly FieldInfo f_StartOfRound_radarCanvas = typeof(StartOfRound).GetField("radarCanvas");

	public static readonly FieldInfo f_ManualCameraRenderer_radarTargets = typeof(ManualCameraRenderer).GetField("radarTargets");

	public static readonly MethodInfo m_List_TransformAndName_get_Item = typeof(List<TransformAndName>).GetMethod("get_Item", new Type[1] { typeof(int) });

	public static readonly FieldInfo f_Plugin_terminalMapRenderer = typeof(TwoRadar).GetField("TerminalMapRenderer");

	public static readonly FieldInfo f_Plugin_terminalMapScreenUICanvas = typeof(TwoRadar).GetField("TerminalMapScreenUICanvas");

	public static readonly FieldInfo f_Plugin_terminalMapScreenPlayerName = typeof(TwoRadar).GetField("TerminalMapScreenPlayerName");

	public static readonly FieldInfo f_TransformAndName_name = typeof(TransformAndName).GetField("name");

	public static readonly MethodInfo m_UnityEngine_Object_op_Equality = typeof(Object).GetMethod("op_Equality", new Type[2]
	{
		typeof(Object),
		typeof(Object)
	});

	public static MethodInfo GetMethod(this Type type, string name, BindingFlags bindingFlags, Type[] parameters)
	{
		return type.GetMethod(name, bindingFlags, null, parameters, null);
	}
}

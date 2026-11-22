using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LethalFlow.Modules.Ship.TwoRadar.IL;

namespace LethalFlow.Modules.Ship.TwoRadar;

internal static class Common
{
	public static ILInjector ReplaceMainMapWithTerminalMap(this ILInjector injector)
	{
		injector.GoToStart();
		while (true)
		{
			injector.Find(ILMatcher.Call(Reflection.m_StartOfRound_Instance, "ReplaceMainMapWithTerminalMap", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\Common.cs", 20), ILMatcher.Ldfld(Reflection.f_StartOfRound_mapScreen, "ReplaceMainMapWithTerminalMap", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\Common.cs", 21));
			if (!injector.IsValid)
			{
				break;
			}
			injector.ReplaceLastMatch(new CodeInstruction(OpCodes.Call, (object)HarmonyLib.AccessTools.Method(typeof(TwoRadar), nameof(TwoRadar.TermMap)))); // LethalFlow: ohne Skill SCH-11 bedient das Terminal die Hauptkarte
		}
		return injector.GoToStart();
	}

	internal static ILInjector InsertTerminalField(this ILInjector injector, CodeInstruction loadRenderer, FieldInfo vanillaStartOfRoundField, FieldInfo pluginField)
	{
		injector.GoToStart();
		while (true)
		{
			injector.Find(ILMatcher.Call(Reflection.m_StartOfRound_Instance, "InsertTerminalField", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\Common.cs", 44), ILMatcher.Ldfld(vanillaStartOfRoundField, "InsertTerminalField", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\Common.cs", 45));
			if (!injector.IsValid)
			{
				break;
			}
			injector.DefineLabel(out var label).Insert(loadRenderer, new CodeInstruction(OpCodes.Ldsfld, (object)Reflection.f_Plugin_terminalMapRenderer), new CodeInstruction(OpCodes.Beq_S, (object)label)).GoToMatchEnd()
				.AddLabel(out var label2)
				.Insert(new CodeInstruction(OpCodes.Br_S, (object)label2), CodeInstructionExtensions.WithLabels(new CodeInstruction(OpCodes.Ldsfld, (object)pluginField), new Label[1] { label }));
		}
		return injector.GoToStart();
	}
}

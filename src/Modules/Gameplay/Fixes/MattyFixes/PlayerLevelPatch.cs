using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal class PlayerLevelPatch
{
	[HarmonyTranspiler]
	[HarmonyPatch(typeof(HUDManager), "SyncAllPlayerLevelsClientRpc", new Type[]
	{
		typeof(int[]),
		typeof(int)
	})]
	private static IEnumerable<CodeInstruction> AlwaysUpdateLocalPlayer(IEnumerable<CodeInstruction> instructions)
	{
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Expected O, but got Unknown
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Expected O, but got Unknown
		if (!MattyFixes.PluginConfig.BadgeFixes.Enabled.Value)
		{
			return instructions;
		}
		List<CodeInstruction> list = instructions.ToList();
		FieldInfo field = typeof(GameNetworkManager).GetField("localPlayerController");
		Label? label = default(Label?);
		for (int i = 0; i < list.Count; i++)
		{
			CodeInstruction val = list[i];
			if (CodeInstructionExtensions.LoadsField(val, field, false) && CodeInstructionExtensions.Branches(list[i + 2], out label))
			{
				for (int j = i - 5; j < i + 2; j++)
				{
					list[j] = new CodeInstruction(OpCodes.Nop, (object)null)
					{
						labels = list[j].labels,
						blocks = list[j].blocks
					};
				}
				list[i + 2] = new CodeInstruction(OpCodes.Br, (object)label)
				{
					labels = list[i + 2].labels,
					blocks = list[i + 2].blocks
				};
				MattyFixes.Log.LogDebug((object)"SyncAllPlayerLevelsClientRpc patched!");
				break;
			}
		}
		return list;
	}
}

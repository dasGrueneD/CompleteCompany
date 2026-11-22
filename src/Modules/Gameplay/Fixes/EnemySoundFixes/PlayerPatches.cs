using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class PlayerPatches
{
	[HarmonyPatch(typeof(PlayerControllerB), "DamagePlayer")]
	[HarmonyPrefix]
	private static void PlayerControllerB_Pre_DamagePlayer(CauseOfDeath causeOfDeath, ref bool fallDamage)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0002: Invalid comparison between Unknown and I4
		if ((int)causeOfDeath == 2 && !fallDamage)
		{
			fallDamage = true;
			Plugin.Logger.LogDebug((object)"Player: Treat Gravity damage as fall damage");
		}
	}

	[HarmonyPatch(typeof(PlayerControllerB), "DamagePlayerFromOtherClientClientRpc")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> PlayerControllerB_Trans_DamagePlayerFromOtherClientClientRpc(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> list = instructions.ToList();
		for (int i = 3; i < list.Count; i++)
		{
			if (!(list[i].opcode == OpCodes.Call) || !((MethodInfo)list[i].operand == References.DAMAGE_PLAYER))
			{
				continue;
			}
			for (int num = i - 1; num > 0; num--)
			{
				if (list[num].opcode == OpCodes.Ldarg_1 && list[num + 1].opcode == OpCodes.Ldc_I4_1)
				{
					list[num + 1].opcode = OpCodes.Ldc_I4_0;
					Plugin.Logger.LogDebug((object)"Transpiler (Players): Melee weapons don't stack hit sounds");
					break;
				}
			}
		}
		return list;
	}
}

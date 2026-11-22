using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class BranchMatcher : ILMatcher
{
	public bool Matches(CodeInstruction instruction)
	{
		return instruction.Branches(out _);
	}
}

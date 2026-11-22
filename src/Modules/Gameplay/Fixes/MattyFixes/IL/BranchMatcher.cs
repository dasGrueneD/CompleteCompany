using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class BranchMatcher : ILMatcher
{
	public bool Matches(CodeInstruction instruction)
	{
		Label? label = default(Label?);
		return CodeInstructionExtensions.Branches(instruction, out label);
	}
}

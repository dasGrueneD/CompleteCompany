using System;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class PredicateMatcher : ILMatcher
{
	private readonly Func<CodeInstruction, bool> predicate;

	public PredicateMatcher(Func<CodeInstruction, bool> predicate)
	{
		this.predicate = predicate;
	}

	public bool Matches(CodeInstruction instruction)
	{
		return predicate(instruction);
	}
}

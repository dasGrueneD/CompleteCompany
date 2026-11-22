using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class NotMatcher : ILMatcher
{
	private readonly ILMatcher matcher;

	public NotMatcher(ILMatcher matcher)
	{
		this.matcher = matcher;
	}

	public bool Matches(CodeInstruction instruction)
	{
		return !matcher.Matches(instruction);
	}
}

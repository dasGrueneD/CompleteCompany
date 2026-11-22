using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class LdlocMatcher : ILMatcher
{
	private readonly int? loc;

	public LdlocMatcher(int? loc)
	{
		this.loc = loc;
	}

	public bool Matches(CodeInstruction instruction)
	{
		if (!loc.HasValue)
		{
			return instruction.GetLdlocIndex().HasValue;
		}
		return instruction.GetLdlocIndex() == loc;
	}
}

using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class StlocMatcher : ILMatcher
{
	private readonly int? loc;

	public StlocMatcher(int? loc)
	{
		this.loc = loc;
	}

	public bool Matches(CodeInstruction instruction)
	{
		if (!loc.HasValue)
		{
			return instruction.GetStlocIndex().HasValue;
		}
		return instruction.GetStlocIndex() == loc;
	}
}

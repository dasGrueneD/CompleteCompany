using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class LdargMatcher : ILMatcher
{
	private readonly int? arg;

	public LdargMatcher(int? arg)
	{
		this.arg = arg;
	}

	public bool Matches(CodeInstruction instruction)
	{
		if (!arg.HasValue)
		{
			return instruction.GetLdargIndex().HasValue;
		}
		return instruction.GetLdargIndex() == arg;
	}
}

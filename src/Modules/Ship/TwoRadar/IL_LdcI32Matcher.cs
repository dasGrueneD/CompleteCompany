using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class LdcI32Matcher : ILMatcher
{
	private readonly int? value;

	public LdcI32Matcher(int? value)
	{
		this.value = value;
	}

	public bool Matches(CodeInstruction instruction)
	{
		if (!value.HasValue)
		{
			return instruction.GetLdcI32().HasValue;
		}
		return instruction.GetLdcI32() == value;
	}
}

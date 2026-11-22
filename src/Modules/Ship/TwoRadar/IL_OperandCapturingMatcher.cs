using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class OperandCapturingMatcher<T> : ILMatcher where T : unmanaged
{
	private readonly ILMatcher matcher;

	private unsafe readonly T* operand;

	public unsafe OperandCapturingMatcher(ILMatcher matcher, T* operand)
	{
		this.matcher = matcher;
		this.operand = operand;
	}

	public unsafe bool Matches(CodeInstruction instruction)
	{
		bool num = matcher.Matches(instruction);
		if (num)
		{
			*operand = (T)instruction.operand;
		}
		return num;
	}
}

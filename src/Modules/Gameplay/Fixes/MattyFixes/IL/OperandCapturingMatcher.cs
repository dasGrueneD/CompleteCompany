using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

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
		bool flag = matcher.Matches(instruction);
		if (flag)
		{
			*operand = (T)instruction.operand;
		}
		return flag;
	}
}

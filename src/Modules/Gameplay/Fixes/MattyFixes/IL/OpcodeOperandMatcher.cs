using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class OpcodeOperandMatcher : ILMatcher
{
	private readonly OpCode opcode;

	private readonly object operand;

	public OpcodeOperandMatcher(OpCode opcode, object operand)
	{
		this.opcode = opcode;
		this.operand = operand;
	}

	public bool Matches(CodeInstruction instruction)
	{
		if (instruction.opcode == opcode)
		{
			return instruction.operand == operand;
		}
		return false;
	}
}

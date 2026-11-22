using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class OpcodeMatcher : ILMatcher
{
	private readonly OpCode opcode;

	public OpcodeMatcher(OpCode opcode)
	{
		this.opcode = opcode;
	}

	public bool Matches(CodeInstruction instruction)
	{
		return instruction.opcode == opcode;
	}
}

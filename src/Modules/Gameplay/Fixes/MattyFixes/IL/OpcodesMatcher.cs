using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class OpcodesMatcher : ILMatcher
{
	private readonly OpCode[] opcodes;

	public OpcodesMatcher(OpCode[] opcodes)
	{
		this.opcodes = opcodes;
	}

	public bool Matches(CodeInstruction instruction)
	{
		return opcodes.Contains(instruction.opcode);
	}
}

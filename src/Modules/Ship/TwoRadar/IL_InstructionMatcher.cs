using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class InstructionMatcher : ILMatcher
{
	private readonly OpCode opcode;

	private readonly object operand;

	private readonly Label[] labels;

	public InstructionMatcher(CodeInstruction instruction)
	{
		opcode = instruction.opcode;
		operand = instruction.operand;
		labels = instruction.labels.ToArray();
	}

	public bool Matches(CodeInstruction instruction)
	{
		if (instruction.opcode != opcode)
		{
			return false;
		}
		if (instruction.operand != operand)
		{
			return false;
		}
		if (instruction.labels.Count != labels.Length)
		{
			return false;
		}
		for (int i = 0; i < labels.Length; i++)
		{
			if (labels[i] != instruction.labels[i])
			{
				return false;
			}
		}
		return true;
	}
}

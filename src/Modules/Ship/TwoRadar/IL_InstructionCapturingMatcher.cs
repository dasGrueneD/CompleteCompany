using System.Linq;
using HarmonyLib;

namespace LethalFlow.Modules.Ship.TwoRadar.IL;

internal class InstructionCapturingMatcher : ILMatcher
{
	private readonly ILMatcher matcher;

	private readonly CodeInstruction variable;

	public InstructionCapturingMatcher(ILMatcher matcher, CodeInstruction variable)
	{
		this.matcher = matcher;
		this.variable = variable;
	}

	public bool Matches(CodeInstruction instruction)
	{
		bool num = matcher.Matches(instruction);
		if (num)
		{
			variable.opcode = instruction.opcode;
			variable.operand = instruction.operand;
			variable.blocks = instruction.blocks.ToList();
			variable.labels = instruction.labels.ToList();
		}
		return num;
	}
}

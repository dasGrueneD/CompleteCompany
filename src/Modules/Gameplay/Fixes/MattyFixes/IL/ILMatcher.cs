using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal interface ILMatcher
{
	bool Matches(CodeInstruction instruction);

	ILMatcher CaptureAs(out CodeInstruction variable)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Expected O, but got Unknown
		variable = new CodeInstruction(OpCodes.Nop, (object)null);
		return new InstructionCapturingMatcher(this, variable);
	}

	unsafe ILMatcher CaptureOperandAs<T>(out T operand) where T : unmanaged
	{
		operand = default(T);
		fixed (T* operand2 = &operand)
		{
			return new OperandCapturingMatcher<T>(this, operand2);
		}
	}

	static ILMatcher Not(ILMatcher matcher)
	{
		return new NotMatcher(matcher);
	}

	static ILMatcher Opcode(OpCode opcode)
	{
		return new OpcodeMatcher(opcode);
	}

	static ILMatcher Opcodes(params OpCode[] opcodes)
	{
		return new OpcodesMatcher(opcodes);
	}

	static ILMatcher OpcodeOperand(OpCode opcode, object operand)
	{
		return new OpcodeOperandMatcher(opcode, operand);
	}

	static ILMatcher Instruction(CodeInstruction instruction)
	{
		return new InstructionMatcher(instruction);
	}

	static ILMatcher Ldarg(int? arg = null)
	{
		return new LdargMatcher(arg);
	}

	static ILMatcher Ldloc(int? loc = null)
	{
		return new LdlocMatcher(loc);
	}

	static ILMatcher Stloc(int? loc = null)
	{
		return new StlocMatcher(loc);
	}

	static ILMatcher Ldc(int? value = null)
	{
		return new LdcI32Matcher(value);
	}

	static ILMatcher Branch()
	{
		return new BranchMatcher();
	}

	static ILMatcher Ldfld(FieldInfo field, [CallerMemberName] string callerName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0)
	{
		if (field == null)
		{
			MattyFixes.Log.LogWarning((object)$"Field passed to ILMatcher.Ldfld() was null at {sourceFilePath}#{sourceLineNumber} ({callerName})");
		}
		return new OpcodeOperandMatcher(OpCodes.Ldfld, field);
	}

	static ILMatcher Ldsfld(FieldInfo field, [CallerMemberName] string callerName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0)
	{
		if (field == null)
		{
			MattyFixes.Log.LogWarning((object)$"Field passed to ILMatcher.Ldsfld() was null at {sourceFilePath}#{sourceLineNumber} ({callerName})");
		}
		return new OpcodeOperandMatcher(OpCodes.Ldsfld, field);
	}

	static ILMatcher Stfld(FieldInfo field, [CallerMemberName] string callerName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0)
	{
		if (field == null)
		{
			MattyFixes.Log.LogWarning((object)$"Field passed to ILMatcher.Stfld() was null at {sourceFilePath}#{sourceLineNumber} ({callerName})");
		}
		return new OpcodeOperandMatcher(OpCodes.Stfld, field);
	}

	static ILMatcher Stsfld(FieldInfo field, [CallerMemberName] string callerName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0)
	{
		if (field == null)
		{
			MattyFixes.Log.LogWarning((object)$"Field passed to ILMatcher.Stsfld() was null at {sourceFilePath}#{sourceLineNumber} ({callerName})");
		}
		return new OpcodeOperandMatcher(OpCodes.Stsfld, field);
	}

	static ILMatcher Callvirt(MethodBase method, [CallerMemberName] string callerName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0)
	{
		if (method == null)
		{
			MattyFixes.Log.LogWarning((object)$"Method passed to ILMatcher.Callvirt() was null at {sourceFilePath}#{sourceLineNumber} ({callerName})");
		}
		return OpcodeOperand(OpCodes.Callvirt, method);
	}

	static ILMatcher Call(MethodBase method, [CallerMemberName] string callerName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0)
	{
		if (method == null)
		{
			MattyFixes.Log.LogWarning((object)$"Method passed to ILMatcher.Call() was null at {sourceFilePath}#{sourceLineNumber} ({callerName})");
		}
		return OpcodeOperand(OpCodes.Call, method);
	}

	static ILMatcher Predicate(Func<CodeInstruction, bool> predicate)
	{
		return new PredicateMatcher(predicate);
	}

	static ILMatcher Predicate(Func<FieldInfo, bool> predicate)
	{
		return new PredicateMatcher((CodeInstruction insn) => insn.operand is FieldInfo arg && predicate(arg));
	}
}

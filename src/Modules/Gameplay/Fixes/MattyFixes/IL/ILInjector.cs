using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;

namespace LethalFlow.Ext.Matty.IL;

internal class ILInjector
{
	[CompilerGenerated]
	private sealed class _003CGetRelativeInstructions_003Ed__34 : IEnumerable<CodeInstruction>, IEnumerable, IEnumerator<CodeInstruction>, IEnumerator, IDisposable
	{
		private int _003C_003E1__state;

		private CodeInstruction _003C_003E2__current;

		private int _003C_003El__initialThreadId;

		public ILInjector _003C_003E4__this;

		private int offset;

		public int _003C_003E3__offset;

		private int size;

		public int _003C_003E3__size;

		private int _003Ci_003E5__2;

		CodeInstruction IEnumerator<CodeInstruction>.Current
		{
			[DebuggerHidden]
			get
			{
				return _003C_003E2__current;
			}
		}

		object IEnumerator.Current
		{
			[DebuggerHidden]
			get
			{
				return _003C_003E2__current;
			}
		}

		[DebuggerHidden]
		public _003CGetRelativeInstructions_003Ed__34(int _003C_003E1__state)
		{
			this._003C_003E1__state = _003C_003E1__state;
			_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
		}

		[DebuggerHidden]
		void IDisposable.Dispose()
		{
			_003C_003E1__state = -2;
		}

		private bool MoveNext()
		{
			int num = _003C_003E1__state;
			ILInjector iLInjector = _003C_003E4__this;
			switch (num)
			{
			default:
				return false;
			case 0:
				_003C_003E1__state = -1;
				_003Ci_003E5__2 = 0;
				break;
			case 1:
				_003C_003E1__state = -1;
				_003Ci_003E5__2++;
				break;
			}
			if (_003Ci_003E5__2 < size)
			{
				_003C_003E2__current = iLInjector.instructions[iLInjector.index + offset + _003Ci_003E5__2];
				_003C_003E1__state = 1;
				return true;
			}
			return false;
		}

		bool IEnumerator.MoveNext()
		{
			//ILSpy generated this explicit interface implementation from .override directive in MoveNext
			return this.MoveNext();
		}

		[DebuggerHidden]
		void IEnumerator.Reset()
		{
			throw new NotSupportedException();
		}

		[DebuggerHidden]
		IEnumerator<CodeInstruction> IEnumerable<CodeInstruction>.GetEnumerator()
		{
			_003CGetRelativeInstructions_003Ed__34 _003CGetRelativeInstructions_003Ed__;
			if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
			{
				_003C_003E1__state = 0;
				_003CGetRelativeInstructions_003Ed__ = this;
			}
			else
			{
				_003CGetRelativeInstructions_003Ed__ = new _003CGetRelativeInstructions_003Ed__34(0)
				{
					_003C_003E4__this = _003C_003E4__this
				};
			}
			_003CGetRelativeInstructions_003Ed__.offset = _003C_003E3__offset;
			_003CGetRelativeInstructions_003Ed__.size = _003C_003E3__size;
			return _003CGetRelativeInstructions_003Ed__;
		}

		[DebuggerHidden]
		IEnumerator IEnumerable.GetEnumerator()
		{
			return ((IEnumerable<CodeInstruction>)this).GetEnumerator();
		}
	}

	private const string INVALID = "Injector is invalid";

	private List<CodeInstruction> instructions;

	private ILGenerator generator;

	private int index;

	private int matchEnd;

	public int Index
	{
		get
		{
			return index;
		}
		set
		{
			index = value;
		}
	}

	public bool IsValid
	{
		get
		{
			if (instructions != null)
			{
				return IsIndexValid(index);
			}
			return false;
		}
	}

	public CodeInstruction Instruction
	{
		get
		{
			if (!IsIndexInRange(index))
			{
				return null;
			}
			return instructions[index];
		}
		set
		{
			if (!IsIndexInRange(index))
			{
				throw new InvalidOperationException($"Current index {index} is out of range of instruction count {instructions.Count}");
			}
			instructions[index] = value;
		}
	}

	public CodeInstruction LastMatchedInstruction
	{
		get
		{
			int num = matchEnd - 1;
			if (!IsIndexInRange(num))
			{
				return null;
			}
			return instructions[num];
		}
		set
		{
			int num = matchEnd - 1;
			if (!IsIndexInRange(num))
			{
				throw new InvalidOperationException($"Last matched index {index} is out of range of instruction count {instructions.Count}");
			}
			instructions[num] = value;
		}
	}

	public ICollection<CodeInstruction> Instructions => instructions.AsReadOnly();

	public ILInjector(IEnumerable<CodeInstruction> instructions, ILGenerator generator = null)
	{
		this.instructions = instructions.ToList();
		this.generator = generator;
		matchEnd = -1;
	}

	public ILInjector GoToStart()
	{
		matchEnd = index;
		index = 0;
		return this;
	}

	public ILInjector GoToEnd()
	{
		matchEnd = index;
		index = instructions.Count;
		return this;
	}

	public ILInjector Forward(int offset)
	{
		if (!IsValid)
		{
			return this;
		}
		matchEnd = index;
		index = Math.Clamp(index + offset, -1, instructions.Count);
		return this;
	}

	public ILInjector Back(int offset)
	{
		return Forward(-offset);
	}

	private void MarkInvalid()
	{
		index = -1;
		matchEnd = -1;
	}

	private void Search(bool forward, ILMatcher[] predicates)
	{
		if (!IsValid)
		{
			return;
		}
		int num = 1;
		if (!forward)
		{
			num = -1;
			index--;
		}
		while (forward ? (index < instructions.Count) : (index >= 0))
		{
			if (forward && index + predicates.Length > instructions.Count)
			{
				index = instructions.Count;
				break;
			}
			int i;
			for (i = 0; i < predicates.Length && predicates[i].Matches(instructions[index + i]); i++)
			{
			}
			if (i == predicates.Length)
			{
				matchEnd = index + i;
				return;
			}
			index += num;
		}
		MarkInvalid();
	}

	public ILInjector Find(params ILMatcher[] predicates)
	{
		Search(forward: true, predicates);
		return this;
	}

	public ILInjector ReverseFind(params ILMatcher[] predicates)
	{
		Search(forward: false, predicates);
		return this;
	}

	public ILInjector GoToPush(int popIndex)
	{
		if (!IsValid)
		{
			return this;
		}
		matchEnd = index;
		index--;
		int num = 0;
		while (index >= 0)
		{
			CodeInstruction instruction = instructions[index];
			num += instruction.PushCount();
			num -= instruction.PopCount();
			if (num >= popIndex)
			{
				return this;
			}
			index--;
		}
		return this;
	}

	public ILInjector SkipBranch()
	{
		if (Instruction == null)
		{
			return this;
		}
		if (!(Instruction.operand is Label label))
		{
			throw new InvalidOperationException($"Current instruction is not a branch: {Instruction}");
		}
		return FindLabel(label);
	}

	public ILInjector FindLabel(Label label)
	{
		if (label == default(Label))
		{
			return this;
		}
		matchEnd = index;
		for (index = 0; index < instructions.Count; index++)
		{
			if (instructions[index].labels.Contains(label))
			{
				return this;
			}
		}
		MarkInvalid();
		return this;
	}

	public ILInjector GoToMatchEnd()
	{
		index = matchEnd;
		return this;
	}

	public ILInjector GoToLastMatchedInstruction()
	{
		if (!IsIndexValid(matchEnd))
		{
			return this;
		}
		index = matchEnd - 1;
		return this;
	}

	private bool IsIndexValid(int index)
	{
		return index != -1;
	}

	private bool IsIndexInRange(int index)
	{
		if (index >= 0)
		{
			return index < instructions.Count;
		}
		return false;
	}

	public CodeInstruction GetRelativeInstruction(int offset)
	{
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid");
		}
		int num = index + offset;
		if (!IsIndexInRange(num))
		{
			throw new IndexOutOfRangeException($"Offset {offset} would read out of bounds at index {num}");
		}
		return instructions[num];
	}

	public ILInjector SetRelativeInstruction(int offset, CodeInstruction instruction)
	{
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid");
		}
		int num = index + offset;
		if (!IsIndexInRange(num))
		{
			throw new IndexOutOfRangeException($"Offset {offset} would write out of bounds at index {num}");
		}
		instructions[num] = instruction;
		return this;
	}

	[IteratorStateMachine(typeof(_003CGetRelativeInstructions_003Ed__34))]
	public IEnumerable<CodeInstruction> GetRelativeInstructions(int offset, int size)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CGetRelativeInstructions_003Ed__34(-2)
		{
			_003C_003E4__this = this,
			_003C_003E3__offset = offset,
			_003C_003E3__size = size
		};
	}

	public IEnumerable<CodeInstruction> GetRelativeInstructions(int size)
	{
		return GetRelativeInstructions(0, size);
	}

	private void GetLastMatchRangeAbsolute(out int start, out int end)
	{
		start = index;
		end = matchEnd;
		if (start > end)
		{
			int num = end;
			int num2 = start;
			start = num;
			end = num2;
		}
	}

	private void GetLastMatchRange(out int start, out int size)
	{
		GetLastMatchRangeAbsolute(out start, out var end);
		if (start < 0 || start >= instructions.Count)
		{
			throw new InvalidOperationException($"Last match range starts at invalid index {start}");
		}
		if (end < 0 || end > instructions.Count)
		{
			throw new InvalidOperationException($"Last match range ends at invalid index {end}");
		}
		size = end - start;
	}

	public List<CodeInstruction> GetLastMatch()
	{
		GetLastMatchRange(out var start, out var size);
		return instructions.GetRange(start, size);
	}

	public ILInjector DefineLabel(out Label label)
	{
		if (generator == null)
		{
			throw new InvalidOperationException("No ILGenerator was provided");
		}
		label = generator.DefineLabel();
		return this;
	}

	public ILInjector AddLabel(out Label label)
	{
		DefineLabel(out label);
		return AddLabel(label);
	}

	public ILInjector AddLabel(Label label)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Expected O, but got Unknown
		Instruction = new CodeInstruction(Instruction);
		Instruction.labels.Add(label);
		return this;
	}

	public ILInjector InsertInPlace(params CodeInstruction[] instructions)
	{
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid");
		}
		this.instructions.InsertRange(index, instructions);
		if (matchEnd >= index)
		{
			matchEnd += instructions.Length;
		}
		return this;
	}

	public ILInjector Insert(params CodeInstruction[] instructions)
	{
		InsertInPlace(instructions);
		index += instructions.Length;
		return this;
	}

	public ILInjector InsertInPlaceAfterBranch(params CodeInstruction[] instructions)
	{
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Expected O, but got Unknown
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid");
		}
		List<Label> labels = Instruction.labels;
		Instruction = new CodeInstruction(Instruction);
		Instruction.labels.Clear();
		this.instructions.InsertRange(index, instructions);
		Instruction.labels.AddRange(labels);
		if (matchEnd >= index)
		{
			matchEnd += instructions.Length;
		}
		return this;
	}

	public ILInjector InsertAfterBranch(params CodeInstruction[] instructions)
	{
		InsertInPlaceAfterBranch(instructions);
		index += instructions.Length;
		return this;
	}

	public ILInjector RemoveAllPreviousInstructions()
	{
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid");
		}
		instructions.RemoveRange(0, index);
		matchEnd -= index;
		if (matchEnd < 0)
		{
			matchEnd = 0;
		}
		index = 0;
		return this;
	}

	public ILInjector Remove(int count = 1)
	{
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid");
		}
		instructions.RemoveRange(index, count);
		if (matchEnd > index)
		{
			matchEnd = Math.Max(index, matchEnd - count);
		}
		return this;
	}

	public ILInjector RemoveLastMatch()
	{
		GetLastMatchRange(out var start, out var size);
		List<Label> labels = instructions[start].labels;
		instructions.RemoveRange(start, size);
		index = start;
		matchEnd = start;
		instructions[start].labels.AddRange(labels);
		return this;
	}

	public ILInjector ReplaceLastMatch(params CodeInstruction[] replacementInstructions)
	{
		if (replacementInstructions.Length == 0)
		{
			throw new ArgumentException("Cannot replace a match with an empty array.");
		}
		GetLastMatchRange(out var start, out var size);
		List<Label> labels = instructions[start].labels;
		instructions.RemoveRange(start, size);
		instructions.InsertRange(start, replacementInstructions);
		index = start;
		matchEnd = start + replacementInstructions.Length;
		instructions[start].labels.AddRange(labels);
		return this;
	}

	public List<CodeInstruction> ReleaseInstructions()
	{
		List<CodeInstruction> result = instructions;
		instructions = null;
		return result;
	}

	public ILInjector PrintContext(int context, string header = "")
	{
		if (!IsValid)
		{
			throw new InvalidOperationException("Injector is invalid (" + header + ")");
		}
		StringBuilder stringBuilder = new StringBuilder(header);
		if (header.Length > 0)
		{
			stringBuilder.Append(':');
		}
		stringBuilder.AppendLine();
		GetLastMatchRangeAbsolute(out var start, out var end);
		int num = Math.Min(end + 1 + context, instructions.Count);
		for (int i = Math.Max(start - context, 0); i < num; i++)
		{
			if (end == -1 && i == index)
			{
				stringBuilder.Append("╶> ");
			}
			else
			{
				if (i >= start && i < end)
				{
					stringBuilder.Append("│");
				}
				else
				{
					stringBuilder.Append(" ");
				}
				if (i == index)
				{
					stringBuilder.Append("╶> ");
				}
				else
				{
					stringBuilder.Append("   ");
				}
			}
			stringBuilder.AppendLine($"{i}: {instructions[i]}");
		}
		MattyFixes.Log.LogFatal((object)stringBuilder);
		return this;
	}

	public ILInjector PrintContext(string header = "")
	{
		return PrintContext(4, header);
	}
}

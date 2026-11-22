using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LethalFlow.Modules.Ship.TwoRadar.IL;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.UI;

namespace LethalFlow.Modules.Ship.TwoRadar;

[HarmonyPatch(typeof(ManualCameraRenderer))]
internal static class PatchManualCameraRenderer
{
	[CompilerGenerated]
	private sealed class _003CSyncOrderOfRadarBoostersInListPostfix_003Ed__8 : IEnumerable<CodeInstruction>, IEnumerable, IEnumerator<CodeInstruction>, IEnumerator, IDisposable
	{
		private int _003C_003E1__state;

		private CodeInstruction _003C_003E2__current;

		private int _003C_003El__initialThreadId;

		private IEnumerable<CodeInstruction> instructions;

		public IEnumerable<CodeInstruction> _003C_003E3__instructions;

		private IEnumerator<CodeInstruction> _003C_003E7__wrap1;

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
		public _003CSyncOrderOfRadarBoostersInListPostfix_003Ed__8(int _003C_003E1__state)
		{
			this._003C_003E1__state = _003C_003E1__state;
			_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
		}

		[DebuggerHidden]
		void IDisposable.Dispose()
		{
			int num = _003C_003E1__state;
			if (num == -3 || (uint)(num - 1) <= 1u)
			{
				try
				{
				}
				finally
				{
					_003C_003Em__Finally1();
				}
			}
			_003C_003E7__wrap1 = null;
			_003C_003E1__state = -2;
		}

		private bool MoveNext()
		{
			try
			{
				switch (_003C_003E1__state)
				{
				default:
					return false;
				case 0:
					_003C_003E1__state = -1;
					_003C_003E7__wrap1 = instructions.GetEnumerator();
					_003C_003E1__state = -3;
					break;
				case 1:
					_003C_003E1__state = -3;
					break;
				case 2:
					_003C_003E1__state = -3;
					break;
				}
				if (_003C_003E7__wrap1.MoveNext())
				{
					CodeInstruction current = _003C_003E7__wrap1.Current;
					if (CodeInstructionExtensions.StoresField(current, Reflection.f_ManualCameraRenderer_radarTargets))
					{
						_003C_003E2__current = new CodeInstruction(OpCodes.Call, (object)Reflection.GetMethod(typeof(PatchManualCameraRenderer), "ApplySortedTargets", BindingFlags.Static | BindingFlags.NonPublic, new Type[2]
						{
							typeof(ManualCameraRenderer),
							typeof(List<TransformAndName>)
						}));
						_003C_003E1__state = 1;
						return true;
					}
					_003C_003E2__current = current;
					_003C_003E1__state = 2;
					return true;
				}
				_003C_003Em__Finally1();
				_003C_003E7__wrap1 = null;
				return false;
			}
			catch
			{
				//try-fault
				((IDisposable)this).Dispose();
				throw;
			}
		}

		bool IEnumerator.MoveNext()
		{
			//ILSpy generated this explicit interface implementation from .override directive in MoveNext
			return this.MoveNext();
		}

		private void _003C_003Em__Finally1()
		{
			_003C_003E1__state = -1;
			if (_003C_003E7__wrap1 != null)
			{
				_003C_003E7__wrap1.Dispose();
			}
		}

		[DebuggerHidden]
		void IEnumerator.Reset()
		{
			throw new NotSupportedException();
		}

		[DebuggerHidden]
		IEnumerator<CodeInstruction> IEnumerable<CodeInstruction>.GetEnumerator()
		{
			_003CSyncOrderOfRadarBoostersInListPostfix_003Ed__8 _003CSyncOrderOfRadarBoostersInListPostfix_003Ed__;
			if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
			{
				_003C_003E1__state = 0;
				_003CSyncOrderOfRadarBoostersInListPostfix_003Ed__ = this;
			}
			else
			{
				_003CSyncOrderOfRadarBoostersInListPostfix_003Ed__ = new _003CSyncOrderOfRadarBoostersInListPostfix_003Ed__8(0);
			}
			_003CSyncOrderOfRadarBoostersInListPostfix_003Ed__.instructions = _003C_003E3__instructions;
			return _003CSyncOrderOfRadarBoostersInListPostfix_003Ed__;
		}

		[DebuggerHidden]
		IEnumerator IEnumerable.GetEnumerator()
		{
			return ((IEnumerable<CodeInstruction>)this).GetEnumerator();
		}
	}

	[HarmonyPatch("updateMapTarget", MethodType.Enumerator)]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> updateMapTargetTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		return new ILInjector(instructions, generator).InsertTerminalField(new CodeInstruction(OpCodes.Ldloc_1, (object)null), Reflection.f_StartOfRound_mapScreenPlayerName, Reflection.f_Plugin_terminalMapScreenPlayerName).ReleaseInstructions();
	}

	[HarmonyPatch("MapCameraFocusOnPosition")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> MapCameraFocusOnPositionTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		return new ILInjector(instructions, generator).InsertTerminalField(new CodeInstruction(OpCodes.Ldarg_0, (object)null), Reflection.f_StartOfRound_radarCanvas, Reflection.f_Plugin_terminalMapScreenUICanvas).ReleaseInstructions();
	}

	[HarmonyPatch("ChangeNameOfTargetTransform")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> ChangeNameOfTargetTransformTranspiler(IEnumerable<CodeInstruction> instructions)
	{
		CodeInstruction variable;
		ILInjector iLInjector = new ILInjector(instructions).Find(ILMatcher.Ldarg(0), ILMatcher.Ldfld(Reflection.f_ManualCameraRenderer_radarTargets, "ChangeNameOfTargetTransformTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 44), ILMatcher.Ldloc().CaptureAs(out variable), ILMatcher.Callvirt(Reflection.m_List_TransformAndName_get_Item, "ChangeNameOfTargetTransformTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 46), ILMatcher.Ldarg(), ILMatcher.Stfld(Reflection.f_TransformAndName_name, "ChangeNameOfTargetTransformTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 48));
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)"Could not find setting of a radar target name in ManualCameraRenderer.ChangeNameOfTargetTransform().");
			return instructions;
		}
		return iLInjector.Insert(variable, new CodeInstruction(OpCodes.Call, (object)Reflection.GetMethod(typeof(PatchManualCameraRenderer), "OnTargetNameChanged", BindingFlags.Static | BindingFlags.NonPublic, new Type[1] { typeof(int) }))).ReleaseInstructions();
	}

	private static void ApplyTargetNameChange(ManualCameraRenderer mapRenderer, int targetIndex)
	{
		if (targetIndex == mapRenderer.targetTransformIndex)
		{
			TwoRadar.StartTargetTransition(mapRenderer, mapRenderer.targetTransformIndex);
		}
	}

	private static void OnTargetNameChanged(int targetIndex)
	{
		ApplyTargetNameChange(StartOfRound.Instance.mapScreen, targetIndex);
		ApplyTargetNameChange(TwoRadar.TerminalMapRenderer, targetIndex);
	}

	[HarmonyPatch("RemoveTargetFromRadar")]
	[HarmonyTranspiler]
	[HarmonyAfter(new string[] { "Zaggy1024.OpenBodyCams" })]
	[HarmonyPriority(Priority.Low)] // LethalFlow: nach OpenBodyCams laufen, sonst findet dessen Transpiler SwitchRadarTargetForward nicht mehr
	private static IEnumerable<CodeInstruction> RemoveTargetFromRadarTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
	{
		CodeInstruction variable;
		ILInjector iLInjector = new ILInjector(instructions, generator).Find(ILMatcher.Ldarg(0), ILMatcher.Ldfld(Reflection.f_ManualCameraRenderer_radarTargets, "RemoveTargetFromRadarTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 100), ILMatcher.Ldloc().CaptureAs(out variable), ILMatcher.Callvirt(typeof(List<TransformAndName>).GetMethod("RemoveAt", new Type[1] { typeof(int) }), "RemoveTargetFromRadarTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 102));
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)"Failed to find the removal of a target from the list in ManualCameraRenderer.RemoveTargetFromRadar.");
			return instructions;
		}
		iLInjector.Find(ILMatcher.Ldarg(0), ILMatcher.Ldfld(typeof(ManualCameraRenderer).GetField("targetTransformIndex"), "RemoveTargetFromRadarTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 114), ILMatcher.Ldarg(0), ILMatcher.Ldfld(Reflection.f_ManualCameraRenderer_radarTargets, "RemoveTargetFromRadarTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 116), ILMatcher.Callvirt(typeof(List<TransformAndName>).GetMethod("get_Count"), "RemoveTargetFromRadarTranspiler", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchManualCameraRenderer.cs", 117), ILMatcher.Opcode(OpCodes.Blt).CaptureOperandAs<Label>(out var operand)).FindLabel(operand);
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)"No check for out-of-bounds target was found in ManualCameraRenderer.RemoveTargetFromRadar.");
			return instructions;
		}
		return iLInjector.ReplaceLastMatch(new CodeInstruction(variable), new CodeInstruction(OpCodes.Call, (object)Reflection.GetMethod(typeof(PatchManualCameraRenderer), "RadarTargetWasRemoved", BindingFlags.Static | BindingFlags.NonPublic, new Type[1] { typeof(int) }))).ReleaseInstructions();
	}

	private static void FixUpRadarTargetRemovalFor(ManualCameraRenderer mapRenderer, int removedIndex)
	{
		bool flag = removedIndex <= mapRenderer.targetTransformIndex;
		if (mapRenderer.targetTransformIndex >= mapRenderer.radarTargets.Count)
		{
			mapRenderer.targetTransformIndex--;
		}
		int nextValidTarget = TwoRadar.GetNextValidTarget(mapRenderer.radarTargets, mapRenderer.targetTransformIndex);
		if (nextValidTarget == -1)
		{
			mapRenderer.targetedPlayer = null;
		}
		else if (flag)
		{
			TwoRadar.StartTargetTransition(mapRenderer, nextValidTarget);
		}
	}

	private static void RadarTargetWasRemoved(int removedIndex)
	{
		FixUpRadarTargetRemovalFor(StartOfRound.Instance.mapScreen, removedIndex);
		FixUpRadarTargetRemovalFor(TwoRadar.TerminalMapRenderer, removedIndex);
	}

	[IteratorStateMachine(typeof(_003CSyncOrderOfRadarBoostersInListPostfix_003Ed__8))]
	[HarmonyPatch("SyncOrderOfRadarBoostersInList")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> SyncOrderOfRadarBoostersInListPostfix(IEnumerable<CodeInstruction> instructions)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CSyncOrderOfRadarBoostersInListPostfix_003Ed__8(-2)
		{
			_003C_003E3__instructions = instructions
		};
	}

	private static void OnTargetListResorted(ManualCameraRenderer mapRenderer, List<TransformAndName> sortedTargets)
	{
		int targetTransformIndex = mapRenderer.targetTransformIndex;
		Transform transform = mapRenderer.radarTargets[targetTransformIndex].transform;
		if (mapRenderer.radarTargets[targetTransformIndex] == sortedTargets[targetTransformIndex])
		{
			return;
		}
		for (int i = 0; i < sortedTargets.Count; i++)
		{
			if ((Object)(object)sortedTargets[i].transform == (Object)(object)transform)
			{
				TwoRadar.SetTargetIndex(mapRenderer, i);
				return;
			}
		}
		mapRenderer.radarTargets = sortedTargets;
		int nextValidTarget = TwoRadar.GetNextValidTarget(sortedTargets, targetTransformIndex);
		if (nextValidTarget != -1)
		{
			TwoRadar.StartTargetTransition(mapRenderer, nextValidTarget);
		}
	}

	internal static void ApplySortedTargets(ManualCameraRenderer _, List<TransformAndName> sortedTargets)
	{
		OnTargetListResorted(StartOfRound.Instance.mapScreen, sortedTargets);
		OnTargetListResorted(TwoRadar.TerminalMapRenderer, sortedTargets);
		StartOfRound.Instance.mapScreen.radarTargets = sortedTargets;
		TwoRadar.TerminalMapRenderer.radarTargets = sortedTargets;
	}

	[HarmonyPatch("MeetsCameraEnabledConditions")]
	[HarmonyPostfix]
	private static void MeetsCameraEnabledConditionsPostfix(ManualCameraRenderer __instance, ref bool __result)
	{
		if (!((Object)(object)__instance != (Object)(object)TwoRadar.TerminalMapRenderer) && __result)
		{
			RawImage terminalImage = TwoRadar.Terminal.terminalImage;
			__result = ((Behaviour)terminalImage).isActiveAndEnabled && (Object)(object)terminalImage.texture == (Object)(object)__instance.cam.targetTexture;
		}
	}
}

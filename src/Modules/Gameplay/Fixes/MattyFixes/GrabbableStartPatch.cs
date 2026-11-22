using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using LethalFlow.Ext.Matty.IL;
using Unity.Netcode;
using LogLevel = BepInEx.Logging.LogLevel;
using UnityEngine;
using LethalFlow.Ext.VertexLibrary;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal class GrabbableStartPatch
{
	[CompilerGenerated]
	private sealed class _003C_003Ec__DisplayClass1_0
	{
		public Animator[] animators;

		internal bool _003CProcessGrabbable_003Eb__0()
		{
			return animators.All(delegate(Animator a)
			{
				//IL_001c: Unknown result type (might be due to invalid IL or missing references)
				//IL_0021: Unknown result type (might be due to invalid IL or missing references)
				if (((bool)((Object)(object)a)) && !Mathf.Approximately(a.speed, 0f))
				{
					AnimatorStateInfo currentAnimatorStateInfo = a.GetCurrentAnimatorStateInfo(0);
					return currentAnimatorStateInfo.normalizedTime >= 1f;
				}
				return true;
			});
		}
	}

	[CompilerGenerated]
	private sealed class _003CProcessGrabbable_003Ed__1 : IEnumerator<object>, IEnumerator, IDisposable
	{
		private int _003C_003E1__state;

		private object _003C_003E2__current;

		public GrabbableObject grabbable;

		public bool updatePosition;

		private Item _003CitemType_003E5__2;

		private string _003Ckey_003E5__3;

		private float _003ColdOffset_003E5__4;

		object IEnumerator<object>.Current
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
		public _003CProcessGrabbable_003Ed__1(int _003C_003E1__state)
		{
			this._003C_003E1__state = _003C_003E1__state;
		}

		[DebuggerHidden]
		void IDisposable.Dispose()
		{
			_003CitemType_003E5__2 = null;
			_003Ckey_003E5__3 = null;
			_003C_003E1__state = -2;
		}

		private bool MoveNext()
		{
			//IL_006e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0078: Expected O, but got Unknown
			//IL_0153: Unknown result type (might be due to invalid IL or missing references)
			//IL_0158: Unknown result type (might be due to invalid IL or missing references)
			//IL_0160: Unknown result type (might be due to invalid IL or missing references)
			//IL_0165: Unknown result type (might be due to invalid IL or missing references)
			//IL_0170: Unknown result type (might be due to invalid IL or missing references)
			//IL_0175: Unknown result type (might be due to invalid IL or missing references)
			//IL_017a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0186: Unknown result type (might be due to invalid IL or missing references)
			//IL_018b: Unknown result type (might be due to invalid IL or missing references)
			//IL_019b: Unknown result type (might be due to invalid IL or missing references)
			//IL_01a0: Unknown result type (might be due to invalid IL or missing references)
			//IL_01a5: Unknown result type (might be due to invalid IL or missing references)
			//IL_01d8: Unknown result type (might be due to invalid IL or missing references)
			//IL_01e7: Unknown result type (might be due to invalid IL or missing references)
			switch (_003C_003E1__state)
			{
			default:
				return false;
			case 0:
			{
				_003C_003E1__state = -1;
				_003C_003Ec__DisplayClass1_0 CS_0024_003C_003E8__locals0 = new _003C_003Ec__DisplayClass1_0();
				_003CitemType_003E5__2 = grabbable.itemProperties;
				_003Ckey_003E5__3 = _003CitemType_003E5__2.GetPath();
				_003ColdOffset_003E5__4 = _003CitemType_003E5__2.verticalOffset;
				CS_0024_003C_003E8__locals0.animators = ((Component)grabbable).GetComponentsInChildren<Animator>();
				_003C_003E2__current = (object)new WaitUntil((Func<bool>)(() => CS_0024_003C_003E8__locals0.animators.All(delegate(Animator a)
				{
					//IL_001c: Unknown result type (might be due to invalid IL or missing references)
					//IL_0021: Unknown result type (might be due to invalid IL or missing references)
					if (((bool)((Object)(object)a)) && !Mathf.Approximately(a.speed, 0f))
					{
						AnimatorStateInfo currentAnimatorStateInfo = a.GetCurrentAnimatorStateInfo(0);
						return currentAnimatorStateInfo.normalizedTime >= 1f;
					}
					return true;
				})));
				_003C_003E1__state = 1;
				return true;
			}
			case 1:
			{
				_003C_003E1__state = -1;
				if (!ItemExt.Of(_003CitemType_003E5__2).MattyFixes_HasComputedOffset)
				{
					ItemExt.Of(_003CitemType_003E5__2).MattyFixes_HasComputedOffset = true;
					MattyFixes.Log.LogDebug((object)$"{_003Ckey_003E5__3}({((NetworkBehaviour)grabbable).NetworkObjectId}) is computing vertical offset");
					_003CitemType_003E5__2.verticalOffset = ComputeVerticalOffset(grabbable);
					bool flag = Mathf.Approximately(_003ColdOffset_003E5__4, _003CitemType_003E5__2.verticalOffset);
					MattyFixes.Log.LogDebug((object)string.Format("{0} {1} offset is {2}", _003Ckey_003E5__3, flag ? "original" : "new", _003CitemType_003E5__2.verticalOffset));
					if (flag)
					{
						return false;
					}
				}
				if (!updatePosition)
				{
					return false;
				}
				Vector3 targetFloorPosition = grabbable.targetFloorPosition;
				GrabbableObject obj = grabbable;
				obj.targetFloorPosition -= Vector3.up * _003ColdOffset_003E5__4;
				GrabbableObject obj2 = grabbable;
				obj2.targetFloorPosition += Vector3.up * _003CitemType_003E5__2.verticalOffset;
				MattyFixes.Log.LogDebug((object)$"{_003Ckey_003E5__3}({((NetworkBehaviour)grabbable).NetworkObjectId}) position updated [{targetFloorPosition}] -> [{grabbable.targetFloorPosition}]");
				return false;
			}
			}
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
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(GrabbableObject), "Start")]
	internal static void OnObjectSpawn(GrabbableObject __instance)
	{
		if (MattyFixes.PluginConfig.ItemClipping.Enabled.Value)
		{
			Item itemProperties = __instance.itemProperties;
			if (!ItemExt.Of(itemProperties).MattyFixes_HasComputedOffset)
			{
				string path = itemProperties.GetPath();
				MattyFixes.Log.LogDebug((object)$"{path}({((NetworkBehaviour)__instance).NetworkObjectId}) needs to compute vertical offset - scheduled");
				bool updatePosition = ShouldSpawnOnGround(__instance) || (Object)(object)((Component)__instance).transform.parent == (Object)(object)CupBoardFix.Closet.gameObject.transform;
				((MonoBehaviour)__instance).StartCoroutine(ProcessGrabbable(__instance, updatePosition));
			}
		}
	}

	[IteratorStateMachine(typeof(_003CProcessGrabbable_003Ed__1))]
	private static IEnumerator ProcessGrabbable(GrabbableObject grabbable, bool updatePosition = true)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CProcessGrabbable_003Ed__1(0)
		{
			grabbable = grabbable,
			updatePosition = updatePosition
		};
	}

	private static float ComputeVerticalOffset(GrabbableObject grabbable)
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		Item itemProperties = grabbable.itemProperties;
		string path = itemProperties.GetPath();
		try
		{
			if (MattyFixes.PluginConfig.ItemClipping.ManualOffsetMap.TryGetValue(path, out var value))
			{
				return value;
			}
			ExecutionOptions val = new ExecutionOptions();
			val.VertexCache = VertexesExtensions.GlobalPartialCache;
			val.CullingMask = MattyFixes.VisibleLayerMask;
			val.LogHandler = MattyFixes.VerboseMeshLog;
			val.OverrideMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(grabbable.itemProperties.restingRotation.x, (float)grabbable.itemProperties.floorYOffset + 90f, grabbable.itemProperties.restingRotation.z), ((Component)grabbable).transform.lossyScale);
			ExecutionOptions val2 = val;
			Bounds val3 = default(Bounds);
			if (VertexesExtensions.TryGetBounds(((Component)grabbable).transform, out val3, val2))
			{
				value = 0f - val3.min.y;
				value += MattyFixes.PluginConfig.ItemClipping.VerticalOffset.Value;
			}
			else
			{
				value = itemProperties.verticalOffset;
			}
			return value;
		}
		catch (Exception arg)
		{
			MattyFixes.Log.LogError((object)$"{path} Failed to compute vertical offset! {arg}");
		}
		return itemProperties.verticalOffset;
	}

	[HarmonyTranspiler]
	[HarmonyPatch(typeof(GrabbableObject), "Start")]
	private static IEnumerable<CodeInstruction> RedirectSpawnOnGroundCheck(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator)
	{
		//IL_0108: Unknown result type (might be due to invalid IL or missing references)
		//IL_010e: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		FieldInfo field = typeof(GrabbableObject).GetField("itemProperties", AccessTools.all);
		FieldInfo field2 = typeof(Item).GetField("itemSpawnsOnGround", AccessTools.all);
		MethodInfo method = typeof(GrabbableStartPatch).GetMethod("NewSpawnOnGroundCheck", AccessTools.all);
		CodeInstruction variable;
		ILInjector iLInjector = new ILInjector(list, ilGenerator).Find(ILMatcher.Ldarg(), ILMatcher.Ldfld(field, "RedirectSpawnOnGroundCheck", "./Plugin/src/Patches/GrabbableStartPatch.cs", 144), ILMatcher.Ldfld(field2, "RedirectSpawnOnGroundCheck", "./Plugin/src/Patches/GrabbableStartPatch.cs", 145), ILMatcher.Branch().CaptureAs(out variable));
		if (!iLInjector.IsValid)
		{
			MattyFixes.Log.LogWarning((object)"GrabbableObject.Start patch failed!!");
			MattyFixes.Log.LogDebug((object)string.Join("\n", iLInjector.ReleaseInstructions()));
			return list;
		}
		iLInjector.ReplaceLastMatch(InstructionUtilities.MakeLdarg(0), new CodeInstruction(OpCodes.Call, (object)method), variable);
		MattyFixes.Log.LogDebug((object)"GrabbableObject.Start patched!");
		return iLInjector.ReleaseInstructions();
	}

	private static bool NewSpawnOnGroundCheck(GrabbableObject grabbableObject)
	{
		MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{grabbableObject.itemProperties.itemName}({((NetworkBehaviour)grabbableObject).NetworkObjectId}) processing GrabbableObject pos {((Component)grabbableObject).transform.position}");
		bool ret = ShouldSpawnOnGround(grabbableObject);
		MattyFixes.VerboseItemsLog((LogLevel)32, () => $"{grabbableObject.itemProperties.itemName}({((NetworkBehaviour)grabbableObject).NetworkObjectId}) processing GrabbableObject spawnState " + $"OnGround - was: {grabbableObject.itemProperties.itemSpawnsOnGround} new:{ret}");
		return ret;
	}

	private static bool ShouldSpawnOnGround(GrabbableObject grabbableObject)
	{
		bool result = grabbableObject.itemProperties.itemSpawnsOnGround;
		if (!MattyFixes.PluginConfig.OutOfBounds.Enabled.Value && !MattyFixes.PluginConfig.CupBoard.Enabled.Value)
		{
			return result;
		}
		if (grabbableObject is ClipboardItem || (grabbableObject is PhysicsProp && grabbableObject.itemProperties.itemName == "Sticky note"))
		{
			return result;
		}
		if (((bool)((Object)(object)StartOfRound.Instance.localPlayerController)) && !StartOfRoundPatch.IsInitializingGame)
		{
			return result;
		}
		if (MattyFixes.PluginConfig.OutOfBounds.Enabled.Value)
		{
			result = ((NetworkBehaviour)StartOfRound.Instance).IsServer;
		}
		if (!MattyFixes.PluginConfig.CupBoard.Enabled.Value)
		{
			return result;
		}
		if (((bool)((Object)(object)CupBoardFix.Closet.gameObject)) && (Object)(object)((Component)grabbableObject).transform.parent == (Object)(object)CupBoardFix.Closet.gameObject.transform)
		{
			result = false;
		}
		return result;
	}
}

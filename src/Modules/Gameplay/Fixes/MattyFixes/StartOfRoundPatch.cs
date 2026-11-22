using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal class StartOfRoundPatch
{
	[CompilerGenerated]
	private sealed class _003CWaitCoupleOfFrames_003Ed__2 : IEnumerator<object>, IEnumerator, IDisposable
	{
		private int _003C_003E1__state;

		private object _003C_003E2__current;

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
		public _003CWaitCoupleOfFrames_003Ed__2(int _003C_003E1__state)
		{
			this._003C_003E1__state = _003C_003E1__state;
		}

		[DebuggerHidden]
		void IDisposable.Dispose()
		{
			_003C_003E1__state = -2;
		}

		private bool MoveNext()
		{
			//IL_0027: Unknown result type (might be due to invalid IL or missing references)
			//IL_0031: Expected O, but got Unknown
			//IL_0042: Unknown result type (might be due to invalid IL or missing references)
			//IL_004c: Expected O, but got Unknown
			//IL_005d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0067: Expected O, but got Unknown
			switch (_003C_003E1__state)
			{
			default:
				return false;
			case 0:
				_003C_003E1__state = -1;
				_003C_003E2__current = (object)new WaitForEndOfFrame();
				_003C_003E1__state = 1;
				return true;
			case 1:
				_003C_003E1__state = -1;
				_003C_003E2__current = (object)new WaitForEndOfFrame();
				_003C_003E1__state = 2;
				return true;
			case 2:
				_003C_003E1__state = -1;
				_003C_003E2__current = (object)new WaitForEndOfFrame();
				_003C_003E1__state = 3;
				return true;
			case 3:
				_003C_003E1__state = -1;
				IsInitializingGame = false;
				return false;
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

	internal static bool IsInitializingGame;

	[HarmonyPrefix]
	[HarmonyPatch(typeof(StartOfRound), "Start")]
	private static void MarkServerStart(StartOfRound __instance)
	{
		IsInitializingGame = true;
		((MonoBehaviour)__instance).StartCoroutine(WaitCoupleOfFrames());
	}

	[IteratorStateMachine(typeof(_003CWaitCoupleOfFrames_003Ed__2))]
	private static IEnumerator WaitCoupleOfFrames()
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CWaitCoupleOfFrames_003Ed__2(0);
	}

	[HarmonyPrefix]
	[HarmonyAfter(new string[] { "evaisa.lethallib", "imabatby.lethallevelloader", "com.github.teamxiaolan.dawnlib" })]
	[HarmonyPatch(typeof(StartOfRound), "Start")]
	private static void PopulateModdedCache(StartOfRound __instance, bool __runOriginal)
	{
		if (LethalLibProxy.Enabled)
		{
			LethalLibProxy.PopulateModdedItems();
		}
		if (DawnLibProxy.Enabled)
		{
			DawnLibProxy.PopulateModdedItems();
		}
		if (!MattyFixes.PluginConfig.ItemClipping.Enabled.Value || !__runOriginal)
		{
			return;
		}
		foreach (Item items in __instance.allItemsList.itemsList)
		{
			try
			{
				ItemPatches.TryUpdateItemRotation(items);
			}
			catch (Exception arg)
			{
				MattyFixes.Log.LogError((object)$"{items.GetPath()} crashed badly ! {arg}");
			}
		}
	}
}

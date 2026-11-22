using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

using Object = UnityEngine.Object;


namespace LethalFlow.Ext.LethalFixes;

[HarmonyPatch]
internal static class Patches_General
{
	[CompilerGenerated]
	private sealed class _003CCancelSpecialTriggerAnimationsAfterDelay_003Ed__10 : IEnumerator<object>, IEnumerator, IDisposable
	{
		private int _003C_003E1__state;

		private object _003C_003E2__current;

		public VehicleController __instance;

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
		public _003CCancelSpecialTriggerAnimationsAfterDelay_003Ed__10(int _003C_003E1__state)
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
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0027: Expected O, but got Unknown
			switch (_003C_003E1__state)
			{
			default:
				return false;
			case 0:
				_003C_003E1__state = -1;
				_003C_003E2__current = (object)new WaitForSeconds(1f);
				_003C_003E1__state = 1;
				return true;
			case 1:
			{
				_003C_003E1__state = -1;
				VehicleController _instance = __instance;
				object obj;
				if (_instance == null)
				{
					obj = null;
				}
				else
				{
					Transform transform = ((Component)_instance).transform;
					if (transform == null)
					{
						obj = null;
					}
					else
					{
						Transform obj2 = transform.Find("Triggers/DriverSide/DriverSeatTrigger");
						obj = ((obj2 != null) ? ((Component)obj2).GetComponent<InteractTrigger>() : null);
					}
				}
				InteractTrigger val = (InteractTrigger)obj;
				PlayerControllerB localPlayerController = GameNetworkManager.Instance.localPlayerController;
				if ((Object)(object)localPlayerController.currentTriggerInAnimationWith == (Object)(object)val)
				{
					localPlayerController.CancelSpecialTriggerAnimations();
					PluginLoader.logSource.LogInfo((object)"[TakeControlOfVehicle] Forced player out of drivers seat");
				}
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

	[HarmonyPatch(typeof(NetworkManager), "Awake")]
	[HarmonyPostfix]
	private static void Fix_RPCLogLevel(NetworkManager __instance)
	{
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		int num = FixesConfig.LogLevelNetworkManager.Value;
		if (num < 0 || num > 3)
		{
			if (num != -1)
			{
				FixesConfig.LogLevelNetworkManager.Value = -1;
				LethalFlow.LethalFlowPlugin.Cfg.Save();
			}
			num = 1;
		}
		__instance.LogLevel = (LogLevel)num;
	}

	[HarmonyPatch(typeof(GrabbableObject), "Start")]
	[HarmonyPostfix]
	[HarmonyPriority(800)]
	public static void Fix_OnItemStart(GrabbableObject __instance)
	{
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		if (__instance.itemProperties.isConductiveMetal)
		{
			StormyWeather val = Object.FindFirstObjectByType<StormyWeather>();
			if ((Object)(object)val != (Object)null && val.metalObjects.Count > 0 && !val.metalObjects.Contains(__instance))
			{
				val.metalObjects.Add(__instance);
			}
		}
		if (FixesConfig.PropShadows.Value || !FixesConfig.lightShadowItems.Contains(((Object)__instance.itemProperties).name))
		{
			return;
		}
		Light componentInChildren = ((Component)__instance).GetComponentInChildren<Light>();
		if ((Object)(object)componentInChildren != (Object)null)
		{
			if (!FixesConfig.lightShadowDefaults.ContainsKey(((Object)__instance.itemProperties).name))
			{
				FixesConfig.lightShadowDefaults.Add(((Object)__instance.itemProperties).name, componentInChildren.shadows);
			}
			componentInChildren.shadows = (LightShadows)0;
		}
	}

	[HarmonyPatch(typeof(NetworkBehaviour), "OnDestroy")]
	[HarmonyPostfix]
	public static void StormyFix_OnItemDestroy(NetworkBehaviour __instance)
	{
		GrabbableObject val = (GrabbableObject)(object)((__instance is GrabbableObject) ? __instance : null);
		if (val != null)
		{
			StormyWeather val2 = Object.FindFirstObjectByType<StormyWeather>();
			if ((Object)(object)val2 != (Object)null && val2.metalObjects.Contains(val))
			{
				val2.metalObjects.Remove(val);
			}
		}
	}

	[HarmonyPatch(typeof(StormyWeather), "OnDisable")]
	[HarmonyPostfix]
	public static void StormyFix_OnDisable(StormyWeather __instance)
	{
		__instance.metalObjects.Clear();
	}

	[HarmonyPatch(typeof(StartMatchLever), "BeginHoldingInteractOnLever")]
	[HarmonyPostfix]
	public static void Fix_LeverDeadline(StartMatchLever __instance)
	{
		if (TimeOfDay.Instance.daysUntilDeadline <= 0 && __instance.playersManager.inShipPhase && StartOfRound.Instance.currentLevel.planetHasTime)
		{
			__instance.triggerScript.timeToHold = 4f;
		}
		else
		{
			__instance.triggerScript.timeToHold = 0.7f;
		}
	}

	[HarmonyPatch(typeof(Terminal), "TextPostProcess")]
	[HarmonyPrefix]
	public static void Fix_TerminalScan(ref string modifiedDisplayText)
	{
		if (!FixesConfig.ModTerminalScan.Value || !modifiedDisplayText.Contains("[scanForItems]") || StartOfRound.Instance.inShipPhase)
		{
			return;
		}
		System.Random random = new System.Random(StartOfRound.Instance.randomMapSeed + 91);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		GrabbableObject[] array = Object.FindObjectsByType<GrabbableObject>((FindObjectsSortMode)1);
		for (int i = 0; i < array.Length; i++)
		{
			if (!array[i].itemProperties.isScrap || array[i] is RagdollGrabbableObject)
			{
				continue;
			}
			if (!array[i].isInShipRoom && !array[i].isInElevator)
			{
				if (FixesConfig.ExactItemScan.Value)
				{
					num2 += array[i].scrapValue;
				}
				else if (array[i].itemProperties.maxValue >= array[i].itemProperties.minValue)
				{
					num2 += Mathf.Clamp((int)((float)random.Next(array[i].itemProperties.minValue, array[i].itemProperties.maxValue) * RoundManager.Instance.scrapValueMultiplier), array[i].scrapValue - 6 * num, array[i].scrapValue + 9 * num);
				}
				num++;
			}
			else
			{
				if (FixesConfig.ExactItemScan.Value)
				{
					num4 += array[i].scrapValue;
				}
				else if (array[i].itemProperties.maxValue >= array[i].itemProperties.minValue)
				{
					num4 += Mathf.Clamp((int)((float)random.Next(array[i].itemProperties.minValue, array[i].itemProperties.maxValue) * RoundManager.Instance.scrapValueMultiplier), array[i].scrapValue - 6 * num3, array[i].scrapValue + 9 * num3);
				}
				num3++;
			}
		}
		if (FixesConfig.ExactItemScan.Value)
		{
			modifiedDisplayText = modifiedDisplayText.Replace("[scanForItems]", $"There are {num} objects outside the ship, totalling at an exact value of ${num2}.");
		}
		else
		{
			modifiedDisplayText = modifiedDisplayText.Replace("[scanForItems]", $"There are {num} objects outside the ship, totalling at an approximate value of ${num2}.");
		}
	}

	[HarmonyPatch(typeof(StartOfRound), "KickPlayer")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> KickPlayer_Reason(IEnumerable<CodeInstruction> instructions)
	{
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Expected O, but got Unknown
		List<CodeInstruction> list = new List<CodeInstruction>();
		bool flag = false;
		bool flag2 = false;
		foreach (CodeInstruction instruction in instructions)
		{
			if (!flag2)
			{
				if (!flag && instruction.opcode == OpCodes.Ldfld && instruction.operand?.ToString() == "System.UInt64 actualClientId")
				{
					flag = true;
					list.Add(instruction);
					CodeInstruction item = new CodeInstruction(OpCodes.Ldstr, (object)"You have been kicked.");
					list.Add(item);
					continue;
				}
				if (flag && instruction.opcode == OpCodes.Callvirt && instruction.operand?.ToString() == "Void DisconnectClient(UInt64)")
				{
					flag2 = true;
					instruction.operand = AccessTools.Method(typeof(NetworkManager), "DisconnectClient", new Type[2]
					{
						typeof(ulong),
						typeof(string)
					}, (Type[])null);
				}
			}
			list.Add(instruction);
		}
		if (!flag2)
		{
			PluginLoader.logSource.LogWarning((object)"KickPlayer failed to add reason");
		}
		IEnumerable<CodeInstruction> source;
		if (!flag2)
		{
			source = instructions;
		}
		else
		{
			IEnumerable<CodeInstruction> enumerable = list;
			source = enumerable;
		}
		return source.AsEnumerable();
	}

	[HarmonyPatch(typeof(HUDManager), "SetSavedValues")]
	[HarmonyPostfix]
	private static void HUDSetSavedValues(HUDManager __instance)
	{
		if (((NetworkBehaviour)__instance).IsHost)
		{
			GameNetworkManager.Instance.localPlayerController.playerLevelNumber = __instance.localPlayerLevel;
		}
	}

	[HarmonyPatch(typeof(VehicleController), "SetPassengerInCar")]
	[HarmonyPrefix]
	private static bool SetPassengerInCar(PlayerControllerB player)
	{
		return (Object)(object)player != (Object)null;
	}

	[HarmonyPatch(typeof(VehicleController), "SetCarEffects")]
	[HarmonyPrefix]
	public static void SetCarEffects(VehicleController __instance, ref float setSteering, ref float ___steeringWheelAnimFloat)
	{
		setSteering = 0f;
		___steeringWheelAnimFloat = __instance.steeringInput / 6f;
	}

	[IteratorStateMachine(typeof(_003CCancelSpecialTriggerAnimationsAfterDelay_003Ed__10))]
	public static IEnumerator CancelSpecialTriggerAnimationsAfterDelay(VehicleController __instance)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CCancelSpecialTriggerAnimationsAfterDelay_003Ed__10(0)
		{
			__instance = __instance
		};
	}

	[HarmonyPatch(typeof(VehicleController), "TakeControlOfVehicle")]
	[HarmonyPostfix]
	public static void TakeControlOfVehicle(VehicleController __instance)
	{
		if (!__instance.localPlayerInControl)
		{
			((MonoBehaviour)__instance).StartCoroutine(CancelSpecialTriggerAnimationsAfterDelay(__instance));
		}
	}
}

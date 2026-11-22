using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class CruiserPatches
{
	[CompilerGenerated]
	private sealed class _003CTwistKey_003Ed__6 : IEnumerator<object>, IEnumerator, IDisposable
	{
		private int _003C_003E1__state;

		private object _003C_003E2__current;

		public VehicleController vehicleController;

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
		public _003CTwistKey_003Ed__6(int _003C_003E1__state)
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
				_003C_003E2__current = (object)new WaitForSeconds(0.85f);
				_003C_003E1__state = 1;
				return true;
			case 1:
				_003C_003E1__state = -1;
				if (vehicleController.keyIgnitionCoroutine != null && (Object)(object)vehicleController.currentDriver != (Object)null)
				{
					vehicleController.currentDriver.movementAudio.PlayOneShot(vehicleController.twistKey);
				}
				twistingKey = null;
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

	private static Coroutine twistingKey;

	[HarmonyPatch(typeof(VehicleController), "RevCarClientRpc")]
	[HarmonyPatch(typeof(VehicleController), "TryIgnition", MethodType.Enumerator)]
	[HarmonyPatch(typeof(VehicleController), "SetIgnition")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> VehicleController_Trans_EngineRev(IEnumerable<CodeInstruction> instructions)
	{
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Expected O, but got Unknown
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c5: Expected O, but got Unknown
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		for (int i = 4; i < list.Count; i++)
		{
			if (list[i].opcode == OpCodes.Callvirt && (MethodInfo)list[i].operand == References.PLAY_ONE_SHOT && list[i - 3].opcode == OpCodes.Ldfld && (FieldInfo)list[i - 3].operand == References.ENGINE_AUDIO_1)
			{
				list.InsertRange(i - 4, (new CodeInstruction[3]
				{
					new CodeInstruction(list[i - 4].opcode, list[i - 4].operand),
					new CodeInstruction(OpCodes.Ldfld, (object)References.ENGINE_AUDIO_1),
					new CodeInstruction(OpCodes.Callvirt, (object)References.STOP)
				}));
				Plugin.Logger.LogDebug((object)"Transpiler (Cruiser): Reset engine rev sounds");
				return list;
			}
		}
		Plugin.Logger.LogError((object)"Cruiser transpiler failed");
		return list;
	}

	[HarmonyPatch(typeof(VehicleController), "SetVehicleAudioProperties")]
	[HarmonyPrefix]
	private static void VehicleController_Pre_SetVehicleAudioProperties(VehicleController __instance, AudioSource audio, ref bool audioActive)
	{
		if (audioActive && (((Object)(object)audio == (Object)(object)__instance.extremeStressAudio && __instance.magnetedToShip) || (((Object)(object)audio == (Object)(object)__instance.rollingAudio || (Object)(object)audio == (Object)(object)__instance.skiddingAudio) && (__instance.magnetedToShip || (!__instance.FrontLeftWheel.isGrounded && !__instance.FrontRightWheel.isGrounded && !__instance.BackLeftWheel.isGrounded && !__instance.BackRightWheel.isGrounded)))))
		{
			audioActive = false;
		}
	}

	[HarmonyPatch(typeof(VehicleController), "SetVehicleAudioProperties")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> VehicleController_Trans_SetVehicleAudioProperties(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> list = instructions.ToList();
		MethodInfo methodInfo = AccessTools.DeclaredPropertyGetter(typeof(AudioSource), "volume");
		for (int i = 0; i < list.Count - 2; i++)
		{
			if (list[i].opcode == OpCodes.Callvirt && (MethodInfo)list[i].operand == methodInfo && list[i + 1].opcode == OpCodes.Ldc_R4 && (float)list[i + 1].operand == 0f && list[i - 2].opcode == OpCodes.Bne_Un)
			{
				list[i + 1].operand = 0.001f;
				list[i + 2].opcode = OpCodes.Bge;
				Plugin.Logger.LogDebug((object)"Transpiler (Cruiser): Stop audio source when volume is close enough to zero");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(VehicleController), "LateUpdate")]
	[HarmonyPostfix]
	private static void VehicleController_Post_LateUpdate(VehicleController __instance)
	{
		if (__instance.magnetedToShip && (StartOfRound.Instance.inShipPhase || !StartOfRound.Instance.shipDoorsEnabled) && Plugin.configSpaceMutesCruiser.Value > CruiserMute.Nothing)
		{
			__instance.hornAudio.mute = true;
			__instance.engineAudio1.mute = true;
			__instance.engineAudio2.mute = true;
			__instance.turbulenceAudio.mute = true;
			if (Plugin.configSpaceMutesCruiser.Value == CruiserMute.NotRadio)
			{
				__instance.radioAudio.mute = false;
				__instance.radioInterference.mute = false;
			}
			else
			{
				__instance.radioAudio.mute = true;
				__instance.radioInterference.mute = true;
			}
			__instance.pushAudio.mute = true;
		}
		else
		{
			__instance.hornAudio.mute = false;
			__instance.engineAudio1.mute = false;
			__instance.engineAudio2.mute = false;
			__instance.turbulenceAudio.mute = false;
			__instance.radioAudio.mute = false;
			__instance.radioInterference.mute = false;
			__instance.pushAudio.mute = false;
		}
		if (twistingKey != null && __instance.keyIgnitionCoroutine == null)
		{
			((MonoBehaviour)__instance).StopCoroutine(twistingKey);
			twistingKey = null;
		}
		if (__instance.honkingHorn && __instance.hornAudio.isPlaying && __instance.hornAudio.pitch < 1f)
		{
			__instance.hornAudio.Stop();
		}
	}

	[HarmonyPatch(typeof(VehicleController), "TryIgnition")]
	[HarmonyPrefix]
	private static void VehicleController_Pre_TryIgnition(VehicleController __instance, bool isLocalDriver)
	{
		if (!__instance.keyIsInIgnition && isLocalDriver && __instance.vehicleID == 0)
		{
			if (twistingKey != null)
			{
				((MonoBehaviour)__instance).StopCoroutine(twistingKey);
			}
			twistingKey = ((MonoBehaviour)__instance).StartCoroutine(TwistKey(__instance));
		}
	}

	[IteratorStateMachine(typeof(_003CTwistKey_003Ed__6))]
	private static IEnumerator TwistKey(VehicleController vehicleController)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CTwistKey_003Ed__6(0)
		{
			vehicleController = vehicleController
		};
	}

	[HarmonyPatch(typeof(VehicleController), "Awake")]
	[HarmonyPrefix]
	private static void VehicleController_Post_Awake(VehicleController __instance)
	{
		if (__instance.vehicleID != 0 || (Object)(object)References.cruiserDashboardButton == (Object)null || (Object)(object)References.sfx == (Object)null)
		{
			return;
		}
		Transform val = ((Component)__instance).transform.Find("Triggers");
		if (!((Object)(object)val != (Object)null))
		{
			return;
		}
		Transform[] array = (Transform[])(object)new Transform[2]
		{
			val.Find("ChangeChannel (1)"),
			val.Find("ChangeChannel (2)")
		};
		InteractTrigger val3 = default(InteractTrigger);
		foreach (Transform val2 in array)
		{
			if (!((Object)(object)val2 == (Object)null) && ((Component)val2).TryGetComponent<InteractTrigger>(out val3) && !((Object)(object)((Component)val2).GetComponent<AudioSource>() != (Object)null))
			{
				AudioSource audioSource = ((Component)val3).gameObject.AddComponent<AudioSource>();
				audioSource.clip = References.cruiserDashboardButton;
				audioSource.outputAudioMixerGroup = References.sfx;
				audioSource.spatialBlend = 1f;
				audioSource.spread = 33f;
				audioSource.rolloffMode = (AudioRolloffMode)1;
				audioSource.minDistance = 4f;
				audioSource.maxDistance = 15f;
				((UnityEvent<PlayerControllerB>)(object)val3.onInteract).AddListener((UnityAction<PlayerControllerB>)delegate
				{
					audioSource.Play();
				});
				Plugin.Logger.LogDebug((object)("Cruiser: Dashboard button (\"" + ((Object)val2).name + "\")"));
			}
		}
	}
}

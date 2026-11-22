using HarmonyLib;
using UnityEngine;

using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace LethalFlow.Ext.LethalFixes;

[HarmonyPatch]
internal static class Patches_Hazards
{
	internal static AudioClip spikeTrapActivateSound;

	internal static AudioClip spikeTrapDeactivateSound;

	[HarmonyPatch(typeof(SpikeRoofTrap), "Start")]
	[HarmonyPostfix]
	public static void Fix_SpikeTrapSafety_Start(ref SpikeRoofTrap __instance)
	{
		Landmine[] array = Resources.FindObjectsOfTypeAll<Landmine>();
		spikeTrapActivateSound = ((array == null) ? null : array[0]?.mineDeactivate);
		Landmine[] array2 = Resources.FindObjectsOfTypeAll<Landmine>();
		spikeTrapDeactivateSound = ((array2 == null) ? null : array2[0]?.mineDeactivate);
		Light component = ((Component)((Component)__instance).transform.parent.Find("Spot Light")).GetComponent<Light>();
		if ((Object)(object)component != (Object)null)
		{
			component.intensity = 5f;
		}
	}

	[HarmonyPatch(typeof(SpikeRoofTrap), "Update")]
	[HarmonyPrefix]
	public static void Fix_SpikeTrapSafety_Update(ref SpikeRoofTrap __instance, EntranceTeleport ___nearEntrance)
	{
		if (__instance.trapActive)
		{
			float num = 1.2f;
			if ((Object)(object)___nearEntrance != (Object)null && Time.realtimeSinceStartup - ___nearEntrance.timeAtLastUse < num)
			{
				__instance.timeSinceMovingUp = Time.realtimeSinceStartup;
			}
		}
	}

	[HarmonyPatch(typeof(SpikeRoofTrap), "ToggleSpikesEnabledLocalClient")]
	[HarmonyPostfix]
	public static void Fix_SpikeTrapSafety_ToggleSound(SpikeRoofTrap __instance, bool enabled)
	{
		if (enabled)
		{
			if (FixesConfig.SpikeTrapActivateSound.Value && (Object)(object)spikeTrapActivateSound != (Object)null)
			{
				__instance.spikeTrapAudio.PlayOneShot(spikeTrapActivateSound);
				WalkieTalkie.TransmitOneShotAudio(__instance.spikeTrapAudio, spikeTrapActivateSound, 1f);
			}
		}
		else if (FixesConfig.SpikeTrapDeactivateSound.Value && (Object)(object)spikeTrapDeactivateSound != (Object)null)
		{
			__instance.spikeTrapAudio.PlayOneShot(spikeTrapDeactivateSound);
			WalkieTalkie.TransmitOneShotAudio(__instance.spikeTrapAudio, spikeTrapDeactivateSound, 1f);
		}
		Light component = ((Component)((Component)__instance).transform.parent.Find("Spot Light")).GetComponent<Light>();
		if ((Object)(object)component != (Object)null)
		{
			((Behaviour)component).enabled = enabled;
		}
	}

	[HarmonyPatch(typeof(ShipTeleporter), "SpikeTrapsReactToInverseTeleport")]
	[HarmonyPrefix]
	public static bool ShipTeleporter_SpikeTrapsReactToInverseTeleport()
	{
		SpikeRoofTrap[] array = Object.FindObjectsByType<SpikeRoofTrap>((FindObjectsSortMode)0);
		for (int i = 0; i < array.Length; i++)
		{
			array[i].timeSinceMovingUp = Time.realtimeSinceStartup + 1f;
		}
		return false;
	}
}

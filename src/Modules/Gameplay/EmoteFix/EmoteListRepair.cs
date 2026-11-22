// Teil von LethalFlow: übernommen aus TooManyEmotesAddonFix 0.1.0 (Davesco), Code unverändert bis auf Einbindung.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Debug = UnityEngine.Debug;
using System.Reflection;
using HarmonyLib;
using TooManyEmotes;
using TooManyEmotes.Props;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.EmoteFix;

internal static class EmoteListRepair
{
	private readonly struct AddonEmoteSettings
	{
		private readonly bool boomboxAudio;

		private readonly bool canMoveWhileEmoting;

		private readonly string overrideAudioClipName;

		private readonly string overrideAudioLoopClipName;

		private readonly float recordSongLoopValue;

		private readonly bool requiresHeldProp;

		private readonly GameObject requiredHeldPropPrefab;

		private readonly List<string> propNamesInEmote;

		internal AddonEmoteSettings(UnlockableEmote emote)
		{
			boomboxAudio = isBoomboxAudio(emote);
			canMoveWhileEmoting = emote.canMoveWhileEmoting;
			overrideAudioClipName = emote.overrideAudioClipName;
			overrideAudioLoopClipName = emote.overrideAudioLoopClipName;
			recordSongLoopValue = emote.recordSongLoopValue;
			requiresHeldProp = emote.requiresHeldProp;
			requiredHeldPropPrefab = emote.requiredHeldPropPrefab;
			propNamesInEmote = emote.propNamesInEmote;
		}

		internal void ApplyTo(UnlockableEmote emote)
		{
			isBoomboxAudio(emote) = boomboxAudio;
			emote.canMoveWhileEmoting = canMoveWhileEmoting;
			emote.overrideAudioClipName = overrideAudioClipName;
			emote.overrideAudioLoopClipName = overrideAudioLoopClipName;
			emote.recordSongLoopValue = recordSongLoopValue;
			emote.requiresHeldProp = requiresHeldProp;
			emote.requiredHeldPropPrefab = requiredHeldPropPrefab;
			if (emote.propNamesInEmote == null)
			{
				emote.propNamesInEmote = propNamesInEmote;
			}
		}
	}

	private static bool ready;

	private static bool rebuilding;

	private static Dictionary<AnimationClip, AddonEmoteSettings> addonSettings;

	private static readonly AccessTools.FieldRef<UnlockableEmote, bool> isBoomboxAudio = AccessTools.FieldRefAccess<UnlockableEmote, bool>("_isBoomboxAudio");

	private static readonly FieldInfo emotePropsData = AccessTools.Field(AccessTools.TypeByName("TooManyEmotes.Props.EmotePropManager"), "emotePropsData");

	private static readonly MethodInfo buildEmotePropList = AccessTools.Method(AccessTools.TypeByName("TooManyEmotes.Props.EmotePropManager"), "BuildEmotePropList");

	internal static void AtStartup()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		BaseBundles.Find();
		ready = BaseBundles.Found;
		if (ready)
		{
			addonSettings = SaveAddonSettings();
			Repair();
			LethalFlow.LethalFlowPlugin.Log.LogInfo($"Emote list repaired and tiered in {stopwatch.ElapsedMilliseconds} ms.");
		}
	}

			public static void BeforeBuild()
	{
		if (ready && !rebuilding)
		{
			addonSettings = SaveAddonSettings();
		}
	}

			public static void AfterBuild()
	{
		if (ready && !rebuilding)
		{
			Repair();
		}
	}

	private static void Repair()
	{
		try
		{
			RestoreClipNames();
			rebuilding = true;
			try
			{
				EmotesManager.BuildEmotesList();
			}
			finally
			{
				rebuilding = false;
			}
			RerunBaseSetup();
			RestoreAddonSettings();
		}
		catch (Exception arg)
		{
			LethalFlow.LethalFlowPlugin.Log.LogError($"Could not repair the emote list: {arg}");
		}
		AddonTiers.Apply();
	}

	private static void RestoreClipNames()
	{
		foreach (var (val, text) in BaseBundles.Clips)
		{
			if ((UnityEngine.Object)(object)val != null && !string.Equals(((UnityEngine.Object)(object)val).name, text, StringComparison.OrdinalIgnoreCase))
			{
				((UnityEngine.Object)(object)val).name = text;
			}
		}
	}

	private static void RerunBaseSetup()
	{
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		if (emotePropsData?.GetValue(null) is IEnumerable enumerable)
		{
			foreach (EmotePropData item in enumerable)
			{
				if (item != null)
				{
					item.parentEmotes?.Clear();
				}
			}
		}
		buildEmotePropList?.Invoke(null, null);
		AdditionalEmoteData.SetAdditionalEmoteData();
		AdditionalEmoteData.SetAdditionalPropData();
		AdditionalEmoteData.SetAdditionalMusicData();
	}

	private static Dictionary<AnimationClip, AddonEmoteSettings> SaveAddonSettings()
	{
		Dictionary<AnimationClip, AddonEmoteSettings> dictionary = new Dictionary<AnimationClip, AddonEmoteSettings>();
		if (EmotesManager.allUnlockableEmotes == null)
		{
			return dictionary;
		}
		foreach (UnlockableEmote allUnlockableEmote in EmotesManager.allUnlockableEmotes)
		{
			if ((UnityEngine.Object)(object)allUnlockableEmote.animationClip != null && !BaseBundles.AllClips.Contains(allUnlockableEmote.animationClip))
			{
				dictionary[allUnlockableEmote.animationClip] = new AddonEmoteSettings(allUnlockableEmote);
			}
		}
		return dictionary;
	}

	private static void RestoreAddonSettings()
	{
		if (addonSettings == null)
		{
			return;
		}
		foreach (UnlockableEmote allUnlockableEmote in EmotesManager.allUnlockableEmotes)
		{
			if ((UnityEngine.Object)(object)allUnlockableEmote.animationClip != null && addonSettings.TryGetValue(allUnlockableEmote.animationClip, out var value))
			{
				value.ApplyTo(allUnlockableEmote);
			}
		}
	}
}

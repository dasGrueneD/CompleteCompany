// Teil von LethalFlow: übernommen aus TooManyEmotesAddonFix 0.1.0 (Davesco), Code unverändert bis auf Einbindung.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.EmoteFix;

internal static class BaseBundles
{
	private static readonly string[] emoteBundles = new string[6] { "emotes_0", "emotes_1", "emotes_2", "emotes_3", "emotes_complementary", "emotes_special" };

	private static readonly string[] freeBundles = new string[2] { "emotes_complementary", "emotes_special" };

	internal static List<(AnimationClip clip, string originalName)> Clips { get; private set; }

	internal static HashSet<AnimationClip> AllClips { get; private set; }

	internal static HashSet<AnimationClip> FreeClips { get; private set; }

	internal static bool Found => Clips != null;

	internal static void Find()
	{
		if (Found)
		{
			return;
		}
		List<(AnimationClip, string)> list = new List<(AnimationClip, string)>();
		HashSet<AnimationClip> hashSet = new HashSet<AnimationClip>();
		HashSet<AnimationClip> hashSet2 = new HashSet<AnimationClip>();
		int num = 0;
		foreach (AssetBundle allLoadedAssetBundle in AssetBundle.GetAllLoadedAssetBundles())
		{
			if (Array.IndexOf(emoteBundles, ((UnityEngine.Object)(object)allLoadedAssetBundle).name) < 0)
			{
				continue;
			}
			num++;
			bool flag = Array.IndexOf(freeBundles, ((UnityEngine.Object)(object)allLoadedAssetBundle).name) >= 0;
			string[] allAssetNames = allLoadedAssetBundle.GetAllAssetNames();
			foreach (string text in allAssetNames)
			{
				if (!text.EndsWith(".anim", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				AnimationClip val = allLoadedAssetBundle.LoadAsset<AnimationClip>(text);
				if (!((UnityEngine.Object)(object)val == null))
				{
					list.Add((val, Path.GetFileNameWithoutExtension(text)));
					hashSet.Add(val);
					if (flag)
					{
						hashSet2.Add(val);
					}
				}
			}
		}
		if (num < emoteBundles.Length)
		{
			LethalFlow.LethalFlowPlugin.Log.LogError($"Found {num} of TooManyEmotes' {emoteBundles.Length} emote bundles, emotes are left as they are.");
			return;
		}
		Clips = list;
		AllClips = hashSet;
		FreeClips = hashSet2;
	}
}

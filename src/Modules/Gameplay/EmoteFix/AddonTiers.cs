// Teil von LethalFlow: übernommen aus TooManyEmotesAddonFix 0.1.0 (Davesco), Code unverändert bis auf Einbindung.
using System.Collections.Generic;
using HarmonyLib;
using TooManyEmotes;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.EmoteFix;

internal static class AddonTiers
{
	private static readonly float[] tierFloors = new float[3] { 7f, 14f, 28f };

	private static readonly AccessTools.FieldRef<List<UnlockableEmote>> complementaryEmotesDefault = AccessTools.StaticFieldRefAccess<List<UnlockableEmote>>(AccessTools.Field(typeof(EmotesManager), "complementaryEmotesDefault"));

	internal static void Apply()
	{
		if (EmotesManager.allUnlockableEmotes == null || !BaseBundles.Found)
		{
			return;
		}
		int[] array = new int[4];
		foreach (UnlockableEmote allUnlockableEmote in EmotesManager.allUnlockableEmotes)
		{
			if (allUnlockableEmote.complementary && !((Object)(object)allUnlockableEmote.animationClip == null) && !BaseBundles.FreeClips.Contains(allUnlockableEmote.animationClip))
			{
				allUnlockableEmote.complementary = false;
				allUnlockableEmote.rarity = TierFor(allUnlockableEmote);
				allUnlockableEmote.displayName = OriginalCaseName(allUnlockableEmote);
				TierList(allUnlockableEmote.rarity).Add(allUnlockableEmote);
				complementaryEmotesDefault()?.Remove(allUnlockableEmote);
				EmotesManager.complementaryEmotes?.Remove(allUnlockableEmote);
				array[allUnlockableEmote.rarity]++;
			}
		}
		int num = array[0] + array[1] + array[2] + array[3];
		if (num > 0)
		{
			LethalFlow.LethalFlowPlugin.Log.LogInfo($"Tiered {num} addon emotes: {array[0]} Common, {array[1]} Rare, {array[2]} Epic, {array[3]} Legendary.");
		}
	}

	private static int TierFor(UnlockableEmote emote)
	{
		float num = emote.animationClip.length;
		if ((Object)(object)emote.transitionsToClip != null)
		{
			num += emote.transitionsToClip.length;
		}
		int i;
		for (i = 0; i < tierFloors.Length && num >= tierFloors[i]; i++)
		{
		}
		return i;
	}

	private static string OriginalCaseName(UnlockableEmote emote)
	{
		string text = ((emote.emoteSyncGroupName != "") ? emote.emoteSyncGroupName : emote.emoteName);
		text = text.Replace('_', ' ').Trim(' ');
		if (!(text != ""))
		{
			return emote.displayName;
		}
		return text;
	}

	private static List<UnlockableEmote> TierList(int rarity)
	{
		return rarity switch
		{
			1 => EmotesManager.allEmotesTier1, 
			2 => EmotesManager.allEmotesTier2, 
			3 => EmotesManager.allEmotesTier3, 
			_ => EmotesManager.allEmotesTier0, 
		};
	}
}

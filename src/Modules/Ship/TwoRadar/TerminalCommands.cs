using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship.TwoRadar;

public static class TerminalCommands
{
	public static TerminalNode CycleZoomNode = null;

	public static TerminalNode ZoomInNode = null;

	public static TerminalNode ZoomOutNode = null;

	public static TerminalNode ResetZoomNode = null;

	public static TerminalNode TeleportNode = null;

	private static readonly List<TerminalKeyword> newTerminalKeywords = new List<TerminalKeyword>();

	private static readonly List<TerminalKeyword> modifiedTerminalKeywords = new List<TerminalKeyword>();

	private static readonly List<(TerminalNode, string)> appendedDescriptions = new List<(TerminalNode, string)>();

	public static void Initialize()
	{
		if ((Object)(object)TwoRadar.Terminal == (Object)null)
		{
			return;
		}
		RemoveAddedKeywords();
		TwoRadar.UpdateZoomFactors();
		CycleZoomNode = null;
		ZoomInNode = null;
		ZoomOutNode = null;
		ResetZoomNode = null;
		if (TwoRadar.EnableZoom.Value)
		{
			CycleZoomNode = ScriptableObject.CreateInstance<TerminalNode>();
			((Object)CycleZoomNode).name = "CycleZoomNode";
			CycleZoomNode.displayText = "";
			CycleZoomNode.clearPreviousText = true;
			ZoomInNode = ScriptableObject.CreateInstance<TerminalNode>();
			((Object)ZoomInNode).name = "ZoomIn";
			ZoomInNode.displayText = "";
			ZoomInNode.clearPreviousText = true;
			ZoomOutNode = ScriptableObject.CreateInstance<TerminalNode>();
			((Object)ZoomOutNode).name = "ZoomOut";
			ZoomOutNode.displayText = "";
			ZoomOutNode.clearPreviousText = true;
			ResetZoomNode = ScriptableObject.CreateInstance<TerminalNode>();
			((Object)ResetZoomNode).name = "ResetZoom";
			ResetZoomNode.displayText = "";
			ResetZoomNode.clearPreviousText = true;
			TerminalKeyword val = FindOrCreateKeyword("In", "in", verb: false);
			TerminalKeyword val2 = FindOrCreateKeyword("Out", "out", verb: false);
			FindOrCreateKeyword("Zoom", "zoom", verb: true, (CompatibleNoun[])(object)new CompatibleNoun[2]
			{
				new CompatibleNoun(val, ZoomInNode),
				new CompatibleNoun(val2, ZoomOutNode)
			}).specialKeywordResult = CycleZoomNode;
			TerminalKeyword val3 = FindOrCreateKeyword("Zoom", "zoom", verb: false);
			FindOrCreateKeyword("Reset", "reset", verb: true, (CompatibleNoun[])(object)new CompatibleNoun[1]
			{
				new CompatibleNoun(val3, ResetZoomNode)
			});
			AddCommandDescription("other", "ZOOM", "Cycle through zoom levels on the map. Specify direction with 'IN' and 'OUT'.\nThe 'RESET ZOOM' command will set the zoom back to the default level.");
		}
		TeleportNode = null;
		if (TwoRadar.EnableTeleportCommand.Value)
		{
			TeleportNode = ScriptableObject.CreateInstance<TerminalNode>();
			((Object)TeleportNode).name = "TeleportNode";
			TeleportNode.clearPreviousText = true;
			TerminalKeyword val4 = FindOrCreateKeyword("Teleporter", "teleporter", verb: false);
			FindOrCreateKeyword("Activate", "activate", verb: true, (CompatibleNoun[])(object)new CompatibleNoun[1]
			{
				new CompatibleNoun(val4, TeleportNode)
			});
			string text = "";
			if (TwoRadar.EnableTeleportCommandShorthand.Value)
			{
				FindOrCreateKeyword("TeleportShorthand", "tp", verb: true).specialKeywordResult = TeleportNode;
				text = "/TP";
			}
			AddCommandDescription("other", "ACTIVATE TELEPORTER" + text, "Activate the teleporter to beam the player monitored on the map into the ship.");
		}
		AddNewlyCreatedCommands();
	}

	public static bool ProcessNode(TerminalNode node)
	{
		if ((Object)(object)node == (Object)(object)CycleZoomNode)
		{
			TwoRadar.CycleTerminalMapZoom();
			return false;
		}
		if ((Object)(object)node == (Object)(object)ZoomInNode)
		{
			TwoRadar.ZoomTerminalMapIn();
			return false;
		}
		if ((Object)(object)node == (Object)(object)ZoomOutNode)
		{
			TwoRadar.ZoomTerminalMapOut();
			return false;
		}
		if ((Object)(object)node == (Object)(object)ResetZoomNode)
		{
			TwoRadar.SetZoomLevel(TwoRadar.DefaultZoomLevel.Value);
			return false;
		}
		if ((Object)(object)node == (Object)(object)TeleportNode)
		{
			if ((Object)(object)TwoRadar.Teleporter == (Object)null)
			{
				TeleportNode.displayText = "Teleporter is not installed.\n\n";
				return true;
			}
			if (P.Cooldown(TwoRadar.Teleporter) > 0f)
			{
				TeleportNode.displayText = $"Teleporter is on cooldown for {(int)(P.Cooldown(TwoRadar.Teleporter) + 1f)} more seconds.";
				return true;
			}
			TeleportNode.displayText = "Teleporting " + StartOfRound.Instance.mapScreen.radarTargets[TwoRadar.TerminalMapRenderer.targetTransformIndex]?.name + "...\n\n";
			TwoRadar.TeleportTarget(TwoRadar.TerminalMapRenderer.targetTransformIndex);
			return false;
		}
		return true;
	}

	private static TerminalKeyword FindKeyword(string word, bool verb)
	{
		return ((IEnumerable<TerminalKeyword>)TwoRadar.Terminal.terminalNodes.allKeywords).FirstOrDefault((Func<TerminalKeyword, bool>)((TerminalKeyword keyword) => keyword.word == word && keyword.isVerb == verb));
	}

	private static CompatibleNoun FindCompatibleNoun(this TerminalKeyword keyword, string noun)
	{
		return ((IEnumerable<CompatibleNoun>)keyword.compatibleNouns).FirstOrDefault((Func<CompatibleNoun, bool>)((CompatibleNoun compatible) => compatible.noun.word == noun));
	}

	private static TerminalKeyword FindOrCreateKeyword(string name, string word, bool verb, CompatibleNoun[] compatibleNouns = null)
	{
		TwoRadar.Instance.Logger.LogInfo((object)("Creating terminal " + (verb ? "verb" : "noun") + " '" + word + "' (" + name + ")."));
		TerminalKeyword val = FindKeyword(word, verb);
		if ((Object)(object)val == (Object)null)
		{
			val = ScriptableObject.CreateInstance<TerminalKeyword>();
			((Object)val).name = name;
			val.isVerb = verb;
			val.word = word;
			val.compatibleNouns = compatibleNouns;
			newTerminalKeywords.Add(val);
			TwoRadar.Instance.Logger.LogInfo((object)"  Keyword was not found, created a new one.");
		}
		else
		{
			TerminalKeyword obj = val;
			CompatibleNoun[] array = val.compatibleNouns ?? Array.Empty<CompatibleNoun>();
			CompatibleNoun[] array2 = compatibleNouns ?? Array.Empty<CompatibleNoun>();
			int num = 0;
			CompatibleNoun[] array3 = (CompatibleNoun[])(object)new CompatibleNoun[array.Length + array2.Length];
			ReadOnlySpan<CompatibleNoun> readOnlySpan = new ReadOnlySpan<CompatibleNoun>(array);
			readOnlySpan.CopyTo(new Span<CompatibleNoun>(array3).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			ReadOnlySpan<CompatibleNoun> readOnlySpan2 = new ReadOnlySpan<CompatibleNoun>(array2);
			readOnlySpan2.CopyTo(new Span<CompatibleNoun>(array3).Slice(num, readOnlySpan2.Length));
			num += readOnlySpan2.Length;
			obj.compatibleNouns = array3;
			TwoRadar.Instance.Logger.LogInfo((object)"  Keyword existed, appended nouns.");
		}
		modifiedTerminalKeywords.Add(val);
		return val;
	}

	private static void AddNewlyCreatedCommands()
	{
		TerminalNodesList terminalNodes;
		TerminalKeyword[] allKeywords = (terminalNodes = TwoRadar.Terminal.terminalNodes).allKeywords;
		List<TerminalKeyword> list = newTerminalKeywords;
		int num = 0;
		TerminalKeyword[] array = (TerminalKeyword[])(object)new TerminalKeyword[allKeywords.Length + list.Count];
		ReadOnlySpan<TerminalKeyword> readOnlySpan = new ReadOnlySpan<TerminalKeyword>(allKeywords);
		readOnlySpan.CopyTo(new Span<TerminalKeyword>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		foreach (TerminalKeyword item in list)
		{
			array[num] = item;
			num++;
		}
		terminalNodes.allKeywords = array;
	}

	private static void AddCommandDescription(string category, string word, string description)
	{
		TerminalNode specialKeywordResult = FindKeyword(category, verb: false).specialKeywordResult;
		string text = new StringBuilder(word.Length + description.Length + 5).Append(">").Append(word).Append("\n")
			.Append(description)
			.Append("\n\n")
			.ToString();
		appendedDescriptions.Add((specialKeywordResult, text));
		if (specialKeywordResult.displayText.EndsWith("\n\n\n"))
		{
			specialKeywordResult.displayText = specialKeywordResult.displayText.Insert(specialKeywordResult.displayText.Length - 1, text);
		}
		else
		{
			specialKeywordResult.displayText += text;
		}
	}

	private static void RemoveAddedKeywords()
	{
		foreach (TerminalKeyword modifiedTerminalKeyword in modifiedTerminalKeywords)
		{
			if (modifiedTerminalKeyword.compatibleNouns != null)
			{
				modifiedTerminalKeyword.compatibleNouns = modifiedTerminalKeyword.compatibleNouns.Where((CompatibleNoun compatible) => !newTerminalKeywords.Contains(compatible.noun)).ToArray();
			}
		}
		modifiedTerminalKeywords.Clear();
		foreach (TerminalKeyword newTerminalKeyword in newTerminalKeywords)
		{
			Object.Destroy((Object)(object)newTerminalKeyword);
		}
		TerminalNodesList terminalNodes = TwoRadar.Terminal.terminalNodes;
		terminalNodes.allKeywords = terminalNodes.allKeywords.Where((TerminalKeyword keyword) => !newTerminalKeywords.Contains(keyword)).ToArray();
		newTerminalKeywords.Clear();
		foreach (var appendedDescription in appendedDescriptions)
		{
			TerminalNode item = appendedDescription.Item1;
			string item2 = appendedDescription.Item2;
			int num = item.displayText.IndexOf(item2);
			if (num == -1)
			{
				TwoRadar.Instance.Logger.LogError((object)("Could not find command description text in " + ((Object)item).name + " to remove it:"));
				TwoRadar.Instance.Logger.LogError((object)item2);
			}
			else
			{
				item.displayText = item.displayText.Remove(num, item2.Length);
			}
		}
		appendedDescriptions.Clear();
	}
}

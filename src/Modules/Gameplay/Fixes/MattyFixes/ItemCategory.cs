using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

public static class ItemCategory
{
	public enum ItemType
	{
		Unknown,
		Vanilla,
		Modded
	}

	private static readonly Regex ConfigFilterRegex = new Regex("[\\n\\t\\\\\\'\\[\\]]");

	
	public static string GetPath(this Item item)
	{
		string mattyFixes_Path = ItemExt.Of(item).MattyFixes_Path;
		if (mattyFixes_Path != null)
		{
			return mattyFixes_Path;
		}
		// 1.2.1: ohne DawnLib. Was LethalLib registriert hat, ist "Modded", alles andere gilt als Spiel-Gegenstand ("Vanilla"),
		// damit die eingebauten Drehungen (PluginResources, Schlüssel "Vanilla/...") weiter greifen.
		ItemType itemType = ItemType.Vanilla;
		mattyFixes_Path = item.ComputePath("Vanilla");
		if (LethalLibProxy.Enabled && LethalLibProxy.TryGetModName(item, out string modName))
		{
			itemType = ItemType.Modded;
			mattyFixes_Path = item.ComputePath("LethalLib", modName);
		}
		ItemExt.Of(item).MattyFixes_ItemType = itemType;
		ItemExt.Of(item).MattyFixes_Path = mattyFixes_Path;
		return mattyFixes_Path;
	}

	public static string ComputePath(this Item item, string library, params string[] path)
	{
		List<string> list = new List<string>(2 + path.Length);
		list.Add(library);
		list.AddRange(path);
		list.Add(item.itemName ?? ((Object)item).name);
		return string.Join('/', list.Select((string p) => string.Join("_", p.Split(Path.GetInvalidPathChars(), StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.')).ToArray()).Replace(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
	}

	public static string SanitizeForConfig(string input)
	{
		return ConfigFilterRegex.Replace(input, "").Trim();
	}
}

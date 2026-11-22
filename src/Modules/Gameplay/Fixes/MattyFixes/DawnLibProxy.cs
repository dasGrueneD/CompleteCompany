using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using Dawn;

namespace LethalFlow.Ext.Matty;

public static class DawnLibProxy
{
	private static bool? _enabled;

	public static bool Enabled
	{
		get
		{
			bool valueOrDefault = _enabled.GetValueOrDefault();
			if (!_enabled.HasValue)
			{
				valueOrDefault = Chainloader.PluginInfos.ContainsKey("com.github.teamxiaolan.dawnlib");
				_enabled = valueOrDefault;
			}
			return _enabled.Value;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
	public static void PopulateModdedItems()
	{
		MattyFixes.Log.LogWarning((object)"DawnLib found, reading LethalContent.Items for modded items");
		foreach (var (val3, val4) in (Registry<DawnItemInfo>)(object)LethalContent.Items)
		{
			if (ItemExt.Of(val4.Item).MattyFixes_ItemType < ItemCategory.ItemType.Modded)
			{
				if (((NamespacedKey)val3).IsVanilla())
				{
					ItemExt.Of(val4.Item).MattyFixes_ItemType = ItemCategory.ItemType.Vanilla;
					ItemExt.Of(val4.Item).MattyFixes_Path = val4.Item.ComputePath("Vanilla");
				}
				else
				{
					ItemExt.Of(val4.Item).MattyFixes_ItemType = ItemCategory.ItemType.Modded;
					ItemExt.Of(val4.Item).MattyFixes_Path = val4.Item.ComputePath("DawnLib", ((NamespacedKey)val3).Namespace);
				}
			}
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
	public static ItemCategory.ItemType DefineItem(Item item, out string path)
	{
		DawnItemInfo dawnInfo = ItemExtensions.GetDawnInfo(item);
		if (dawnInfo == null)
		{
			path = item.ComputePath("Unknown");
			return ItemCategory.ItemType.Unknown;
		}
		if (((DawnBaseInfo<DawnItemInfo>)(object)dawnInfo).Key.IsVanilla())
		{
			path = item.ComputePath("Vanilla");
			return ItemCategory.ItemType.Vanilla;
		}
		path = item.ComputePath("DawnLib", ((DawnBaseInfo<DawnItemInfo>)(object)dawnInfo).Key.Namespace);
		return ItemCategory.ItemType.Modded;
	}
}

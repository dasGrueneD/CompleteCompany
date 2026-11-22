using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using LethalLib.Modules;

namespace LethalFlow.Ext.Matty;

public static class LethalLibProxy
{
	private static bool? _enabled;

	public static bool Enabled
	{
		get
		{
			bool valueOrDefault = _enabled.GetValueOrDefault();
			if (!_enabled.HasValue)
			{
				valueOrDefault = Chainloader.PluginInfos.ContainsKey("evaisa.lethallib");
				_enabled = valueOrDefault;
			}
			return _enabled.Value;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
	public static void PopulateModdedItems()
	{
		MattyFixes.Log.LogWarning((object)"LethalLib found, reading Items.scrapItems");
		foreach (Items.ScrapItem scrapItem in Items.scrapItems)
		{
			RegisterItem(scrapItem.item, scrapItem.modName);
		}
		foreach (Items.PlainItem plainItem in Items.plainItems)
		{
			RegisterItem(plainItem.item, plainItem.modName);
		}
		foreach (Items.ShopItem shopItem in Items.shopItems)
		{
			RegisterItem(shopItem.item, shopItem.modName);
		}
		static void RegisterItem(Item item, string modName)
		{
			if (ItemExt.Of(item).MattyFixes_ItemType < ItemCategory.ItemType.Modded)
			{
				ItemExt.Of(item).MattyFixes_ItemType = ItemCategory.ItemType.Modded;
				ItemExt.Of(item).MattyFixes_Path = item.ComputePath("LethalLib", modName);
			}
		}
	}
}

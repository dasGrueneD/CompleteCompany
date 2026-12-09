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

	/// <summary>1.2.1: Ist der Gegenstand (oder ein Klon mit gleichem Namen) bei LethalLib registriert?</summary>
	[MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
	public static bool TryGetModName(Item item, out string modName)
	{
		foreach (Items.ScrapItem scrapItem in Items.scrapItems)
		{
			if (Same(scrapItem.item, item)) { modName = scrapItem.modName; return true; }
		}
		foreach (Items.PlainItem plainItem in Items.plainItems)
		{
			if (Same(plainItem.item, item)) { modName = plainItem.modName; return true; }
		}
		foreach (Items.ShopItem shopItem in Items.shopItems)
		{
			if (Same(shopItem.item, item)) { modName = shopItem.modName; return true; }
		}
		modName = null;
		return false;
		static bool Same(Item a, Item b) => a == b || (a != null && b != null && a.itemName != null && a.itemName == b.itemName);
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

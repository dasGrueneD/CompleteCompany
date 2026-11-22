// LethalFlow: Ersatz für die per MonkeyInjectionLibrary in "Item" eingefügten Felder (IInjectedItem) von Matty's Fixes.
// Statt die Spielklasse beim Laden umzubauen, merken wir uns die Werte pro Item in einer Tabelle.
using System.Runtime.CompilerServices;

namespace LethalFlow.Ext.Matty;

internal sealed class ItemExt
{
    private static readonly ConditionalWeakTable<Item, ItemExt> Table = new ConditionalWeakTable<Item, ItemExt>();
    internal static ItemExt Of(Item item) => Table.GetValue(item, _ => new ItemExt());

    public bool MattyFixes_IsRegistered { get; set; }
    public bool MattyFixes_HasComputedOffset { get; set; }
    public ItemCategory.ItemType MattyFixes_ItemType { get; set; }
    public string MattyFixes_Path { get; set; }
}

namespace LethalFlow.Ext.Huntdown;

public class StoredItem
{
	private ItemKey _key;

	private string _ID;

	private string _name;

	private Item _gameItem;

	public ItemKey Key
	{
		get
		{
			return _key;
		}
		set
		{
			_key = value;
		}
	}

	public string ID
	{
		get
		{
			return _ID;
		}
		set
		{
			_ID = value;
		}
	}

	public string Name
	{
		get
		{
			return _name;
		}
		set
		{
			_name = value;
		}
	}

	public Item GameItem
	{
		get
		{
			return _gameItem;
		}
		set
		{
			_gameItem = value;
		}
	}

	public StoredItem(ItemKey key, string id)
	{
		_key = key;
		_ID = id;
	}
}

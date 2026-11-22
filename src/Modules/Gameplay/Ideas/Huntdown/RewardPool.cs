using System.Collections.Generic;

namespace LethalFlow.Ext.Huntdown;

public class RewardPool
{
	private List<StoredItem> _rewards;

	private int _value;

	public List<StoredItem> Rewards
	{
		get
		{
			return _rewards;
		}
		set
		{
			_rewards = value;
		}
	}

	public int Value
	{
		get
		{
			return _value;
		}
		set
		{
			_value = value;
		}
	}

	public RewardPool(StoredItem[] rewards, int value)
	{
		_rewards = new List<StoredItem>(rewards);
		_value = value;
	}
}

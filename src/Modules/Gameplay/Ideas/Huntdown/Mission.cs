using LethalFlow.Modules;
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Ext.Huntdown;

public class Mission
{
	private readonly string _name;

	private readonly Dictionary<EnemyKey, int> _enemiesToSpawn;

	private static List<EnemyAI> _aliveEnemies = new List<EnemyAI>();

	public static int _maxEnemies;

	private RewardPool _rewardPool;

	private readonly int _baseWeight;

	private int _weight;

	private static int _totalWeight;

	private static readonly int _missionChance = (int)ConfigSettings.ConfigEntries[1].BoxedValue;

	private bool _enabled;

	private readonly List<EnemyKey> _randomEnemyChoices = new List<EnemyKey>
	{
		EnemyKey.Thumper,
		EnemyKey.BunkerSpider,
		EnemyKey.HoarderBug,
		EnemyKey.SnareFlea,
		EnemyKey.Nutcracker,
		EnemyKey.Masked,
		EnemyKey.Bracken,
		EnemyKey.Maneater
	};

	public string Name => _name;

	public Dictionary<EnemyKey, int> EnemiesToSpawn => _enemiesToSpawn;

	public RewardPool RewardPool
	{
		get
		{
			return _rewardPool;
		}
		set
		{
			_rewardPool = value;
		}
	}

	public int BaseWeight => _baseWeight;

	public int Weight
	{
		get
		{
			return _weight;
		}
		set
		{
			_weight = value;
		}
	}

	public static int TotalWeight
	{
		get
		{
			return _totalWeight;
		}
		set
		{
			_totalWeight = value;
		}
	}

	public static int MissionChance => _missionChance;

	public bool Enabled
	{
		get
		{
			return _enabled;
		}
		set
		{
			_enabled = value;
		}
	}

	public static List<EnemyAI> AliveEnemies
	{
		get
		{
			return _aliveEnemies;
		}
		set
		{
			_aliveEnemies = value;
		}
	}

	public Mission(string name, int baseWeight, Dictionary<EnemyKey, int> enemiesToSpawn, bool enabled, RewardPool rewardPool)
	{
		_name = name;
		_baseWeight = baseWeight;
		_weight = baseWeight;
		_enemiesToSpawn = enemiesToSpawn;
		_enabled = enabled;
		_rewardPool = rewardPool;
	}

	public void Start(ref SelectableLevel level, EnemyVent[] allVents)
	{
		Huntdown._currentLevel = level;
		Huntdown._allEnemyVents = allVents;
		SpawnEnemiesAtVent(ref level, RollRandomFarVent(allVents));
	}

	public void End()
	{
		if (Huntdown._currentMission != null)
		{
			_aliveEnemies.Clear();
			Huntdown._currentMission = null;
		}
	}

	public static EnemyVent RollRandomFarVent(EnemyVent[] allVents)
	{
		Huntdown._logger.LogInfo("Rolling for a random faraway vent...");
		Vector3 entrancePos = RoundManager.FindMainEntrancePosition();
		float longestDist = 0f;
		List<EnemyVent> list = new List<EnemyVent>();
		ManualLogSource logger = Huntdown._logger;
		Vector3 vector = entrancePos;
		logger.LogInfo("MainEntrancePos: " + vector.ToString());
		for (int i = 0; i < allVents.Length; i++)
		{
			Huntdown._logger.LogInfo(i + "VentPosEntrancePos: " + allVents[i].transform.position.ToString());
			float num = Vector3.Distance(entrancePos, allVents[i].transform.position);
			if (num > longestDist)
			{
				longestDist = num;
			}
		}
		Huntdown._logger.LogInfo("longest dist: " + longestDist);
		Vector3 vector2 = (entrancePos + allVents.Where((EnemyVent vent) => Vector3.Distance(entrancePos, vent.transform.position) == longestDist).FirstOrDefault().transform.position) / 2f;
		ManualLogSource logger2 = Huntdown._logger;
		vector = vector2;
		logger2.LogInfo("midpoint: " + vector.ToString());
		float num2 = Vector3.Distance(entrancePos, vector2);
		Huntdown._logger.LogInfo("halfway dist: " + num2);
		for (int j = 0; j < allVents.Length; j++)
		{
			Huntdown._logger.LogInfo(j + "VentPosEntrancePos: " + allVents[j].transform.position.ToString());
			float num3 = Vector3.Distance(entrancePos, allVents[j].transform.position);
			if (num3 >= num2)
			{
				Huntdown._logger.LogInfo("dist: " + num3);
				Huntdown._logger.LogInfo("halfwaydist " + num2);
				list.Add(allVents[j]);
			}
		}
		int index = new System.Random().Next(0, list.Count);
		Huntdown._logger.LogInfo("Rolled " + index + " out of " + list.Count + ".");
		return list[index];
	}

	public static bool RollMissionChance()
	{
		Huntdown._logger.LogInfo("Rolling for mission generation...");
		int num = new System.Random().Next(0, 100);
		ManualLogSource logger = Huntdown._logger;
		string[] obj = new string[5]
		{
			"Rolled ",
			num.ToString(),
			" out of ",
			null,
			null
		};
		int missionChance = _missionChance;
		obj[3] = missionChance.ToString();
		obj[4] = ".";
		logger.LogInfo(string.Concat(obj));
		Huntdown._logger.LogInfo("Mission received: " + (num <= _missionChance) + ".");
		return num <= _missionChance;
	}

	private void ForceAIInside(EnemyAI enemyAI)
	{
		Huntdown._logger.LogInfo("Forcing AI to work indoors.");
		enemyAI.enemyType.isOutsideEnemy = false;
		enemyAI.daytimeEnemyLeaving = false;
		enemyAI.allAINodes = GameObject.FindGameObjectsWithTag("AINode");
	}

	private void SpawnUnnaturalEnemy(ref SelectableLevel level, EnemyVent vent, EnemyKey enemyKey)
	{
		Huntdown._logger.LogInfo("Spawning a single unnatural enemy of type: " + Huntdown._storedEnemies[(int)enemyKey].Name);
		level.Enemies.Add(Huntdown._storedEnemies[(int)enemyKey].SpawnableEnemy);
		int num = level.Enemies.IndexOf(Huntdown._storedEnemies[(int)enemyKey].SpawnableEnemy);
		RoundManager.Instance.SpawnEnemyOnServer(vent.transform.position, 0f, num);
		EnemyAI enemyAI = RoundManager.Instance.SpawnedEnemies.Last();
		_aliveEnemies.Add(enemyAI);
		if (enemyAI is MouthDogAI || enemyAI is BaboonBirdAI || enemyAI is ForestGiantAI)
		{
			ForceAIInside(enemyAI);
		}
		ApplyConditionalModifications(enemyAI);
		level.Enemies.RemoveAt(num);
	}

	private void ApplyConditionalModifications(EnemyAI enemyAI)
	{
		ScanNodeProperties componentInChildren = enemyAI.gameObject.GetComponentInChildren<ScanNodeProperties>();
		if (componentInChildren != null)
		{
			if ((bool)ConfigSettings.ConfigEntries[3].BoxedValue)
			{
				componentInChildren.subText = L.T("<color=white>ZIEL</color>", "<color=white>TARGET</color>");
			}
			else
			{
				componentInChildren.headerText = L.T("<color=white>ZIEL</color>", "<color=white>TARGET</color>");
			}
		}
		if (Huntdown._currentMission == null)
		{
			return;
		}
		if (Huntdown._currentMission.Name == "Facility Keeper")
		{
			SafeDespawn(enemyAI);
			enemyAI.transform.localScale /= 4f;
			enemyAI.enemyHP = 5;
			SafeRespawn(enemyAI);
		}
		else if (Huntdown._currentMission.Name == "Giant Size: Upgraded")
		{
			SafeDespawn(enemyAI);
			enemyAI.transform.localScale *= 2f;
			if (enemyAI is HoarderBugAI)
			{
				enemyAI.enemyHP *= 12;
			}
			else if (enemyAI is CentipedeAI)
			{
				enemyAI.enemyHP *= 17;
			}
			else if (enemyAI is MaskedPlayerEnemy)
			{
				enemyAI.enemyHP *= 5;
			}
			else if (enemyAI is CaveDwellerAI)
			{
				enemyAI.enemyHP *= 2;
			}
			else
			{
				enemyAI.enemyHP *= 3;
			}
			SafeRespawn(enemyAI);
		}
		else if (Huntdown._currentMission.Name == "Big Trouble Little Enemies" || Huntdown._currentMission.Name == "Who let the puppies out?")
		{
			SafeDespawn(enemyAI);
			enemyAI.transform.localScale /= 3f;
			enemyAI.enemyHP = 1;
			SafeRespawn(enemyAI);
		}
	}

	private void SafeDespawn(EnemyAI enemyAI)
	{
		if (enemyAI.gameObject.GetComponent<NetworkObject>().IsSpawned)
		{
			enemyAI.gameObject.GetComponent<NetworkObject>().Despawn(destroy: false);
		}
	}

	private void SafeRespawn(EnemyAI enemyAI)
	{
		if (!enemyAI.gameObject.GetComponent<NetworkObject>().IsSpawned)
		{
			enemyAI.gameObject.GetComponent<NetworkObject>().Spawn();
		}
	}

	public void SpawnEnemiesAtVent(ref SelectableLevel level, EnemyVent vent)
	{
		Huntdown._logger.LogInfo("Spawning mission targets...");
		_aliveEnemies.Clear();
		foreach (KeyValuePair<EnemyKey, int> item in _enemiesToSpawn)
		{
			for (int i = 0; i < item.Value; i++)
			{
				EnemyKey enemyKey = item.Key;
				if (enemyKey == EnemyKey.Random)
				{
					int index = new System.Random().Next(0, _randomEnemyChoices.Count);
					enemyKey = _randomEnemyChoices[index];
					Huntdown._logger.LogInfo("Randomly selected enemy: " + Huntdown._storedEnemies[(int)enemyKey].Name);
				}
				if (!level.Enemies.Contains(Huntdown._storedEnemies[(int)enemyKey].SpawnableEnemy))
				{
					SpawnUnnaturalEnemy(ref level, vent, enemyKey);
					continue;
				}
				RoundManager.Instance.SpawnEnemyOnServer(vent.transform.position, 0f, level.Enemies.IndexOf(Huntdown._storedEnemies[(int)enemyKey].SpawnableEnemy));
				EnemyAI enemyAI = RoundManager.Instance.SpawnedEnemies.Last();
				_aliveEnemies.Add(enemyAI);
				ApplyConditionalModifications(enemyAI);
			}
		}
		_maxEnemies = _aliveEnemies.Count;
		Huntdown._logger.LogInfo($"Total enemies spawned: {_maxEnemies}");
	}
}

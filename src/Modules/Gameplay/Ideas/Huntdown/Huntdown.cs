using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using LethalFlow.Ext.Huntdown.Patches;
using Unity.Netcode;

namespace LethalFlow.Ext.Huntdown;

public class Huntdown
{
	private const string _modGUID = "doggosuki.Huntdown";

	private const string _modName = "Huntdown";

	private const string _modVersion = "1.6.4";

	private static Harmony _harmony => LethalFlow.LethalFlowPlugin.H;

	internal static BepInEx.Configuration.ConfigFile Config;

	
	public static ManualLogSource _logger;

	public static bool _isHost = false;

	public static bool _objectsStored = false;

	public static int _framesPassedSinceInput = 0;

	public static SelectableLevel _currentLevel;

	public static EnemyVent[] _allEnemyVents;

	public static int[] _allScrapValue;

	public static NetworkObjectReference[] _allScrapNetwork;

	public static StoredEnemy[] _storedEnemies;

	public static StoredItem[] _storedItems;

	public static RewardPool[] _possibleRewardPools;

	public static Mission[] _possibleMissions;

	public static TerminalNode _terminalNode = new TerminalNode();

	public static TerminalKeyword _terminalKeyword = new TerminalKeyword();

	public static Mission _currentMission;

	internal static bool CreditReward = true;
	internal static int CreditMin = 100, CreditMax = 500;
	internal static int _rewardCredits; // pro Auftrag beim Start ausgewürfelt

	public static EnemyAI _lastEnemyKilled;

	public static bool lethalThingsPresent = false;

	public static bool hauntedHarpistPresent = false;

	public static bool needyCatsPresent = false;

	public static bool emergencyDicePresent = false;

	public static bool codeRebirthPresent = false;

	public static bool surfacedPresent = false;

	public static bool starlancerAIFixPresent = false;

	private static Dictionary<EnemyKey, int> CreateEnemyDictionary(params (EnemyKey key, int value)[] keyValuePairs)
	{
		Dictionary<EnemyKey, int> dictionary = new Dictionary<EnemyKey, int>();
		for (int i = 0; i < keyValuePairs.Length; i++)
		{
			(EnemyKey, int) tuple = keyValuePairs[i];
			dictionary.Add(tuple.Item1, tuple.Item2);
		}
		return dictionary;
	}

	private static RewardPool CreateRewardPool(StoredItem[] items, ConfigSettings.ConfigIndexes index)
	{
		int num = (int)ConfigSettings.ConfigEntries[(int)index].BoxedValue;
		_logger.LogInfo($"Creating reward pool. Index: {index}, Value: {num}");
		return new RewardPool(items.Where((StoredItem item) => item != null).ToArray(), (int)ConfigSettings.ConfigEntries[(int)index].BoxedValue);
	}

	private static Mission CreateMission(string name, ConfigSettings.ConfigIndexes weightIndex, Dictionary<EnemyKey, int> enemies, bool enabled, RewardPool rewardPool)
	{
		int num = (int)ConfigSettings.ConfigEntries[(int)weightIndex].BoxedValue;
		_logger.LogInfo($"Creating mission: {name}, Weight: {num}, Enabled: {enabled}");
		return new Mission(name, num, enemies, enabled, rewardPool);
	}

	internal static void Install()
	{
		_logger = BepInEx.Logging.Logger.CreateLogSource("LethalFlow.Jagd");
		Config = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "LethalFlow.Jagd.cfg"), true);
		// 0.42.7: Belohnung als Credits direkt aufs Konto statt Gegenstand an der Leiche
		CreditReward = Config.Bind("0: LethalFlow", "Belohnung als Credits", true, "true = die Belohnung wird direkt aufs Konto der Crew überwiesen, false = Gegenstand fällt beim letzten Ziel (Original).").Value;
		// 0.73.5: keine Obergrenze (stellt zum Testen teurer Monde absichtlich hohe Werte ein), nur min ≤ max
		CreditMin = Config.Bind("0: LethalFlow", "Credits min", 100, "Kleinste Belohnung in Credits.").Value;
		CreditMax = Config.Bind("0: LethalFlow", "Credits max", 500, "Größte Belohnung in Credits.").Value;
		if (CreditMax < CreditMin) CreditMax = CreditMin;
		if (CreditMin < 0) CreditMin = 0;
		if (CreditMax < CreditMin) CreditMax = CreditMin;
		lethalThingsPresent = Chainloader.PluginInfos.ContainsKey("evaisa.lethalthings");
		if (lethalThingsPresent)
		{
			_logger.LogInfo("LethalThings detected.  Zombie missions and more rewards will be available.");
		}
		hauntedHarpistPresent = Chainloader.PluginInfos.ContainsKey("LethalCompanyHarpGhost");
		if (hauntedHarpistPresent)
		{
			_logger.LogInfo("Haunted Harpist detected.  Ghost missions will be available.");
		}
		needyCatsPresent = Chainloader.PluginInfos.ContainsKey("Jordo.NeedyCats");
		if (needyCatsPresent)
		{
			_logger.LogInfo("Needy Cats detected.  Cat rewards will be available.");
		}
		emergencyDicePresent = Chainloader.PluginInfos.ContainsKey("Theronguard.EmergencyDice");
		if (emergencyDicePresent)
		{
			_logger.LogInfo("Emergency Dice detected.  Dice rewards will be available.");
		}
		codeRebirthPresent = Chainloader.PluginInfos.ContainsKey("CodeRebirth");
		if (codeRebirthPresent)
		{
			_logger.LogInfo("Code Rebirth detected.  More missions will be available.");
		}
		surfacedPresent = Chainloader.PluginInfos.ContainsKey("Surfaced");
		if (surfacedPresent)
		{
			_logger.LogInfo("Surfaced detected.  Bell Crab mission will be available.");
		}
		starlancerAIFixPresent = Chainloader.PluginInfos.ContainsKey("AudioKnight.StarlancerAIFix");
		if (starlancerAIFixPresent)
		{
			_logger.LogInfo("Starlancer AI Fix detected.  More missions will be available.");
		}
		try
		{
			_logger.LogInfo("Binding configs.");
			ConfigSettings.BindConfigSettings();
			_logger.LogInfo("Configs successfully bound.");
		}
		catch (Exception ex)
		{
			_logger.LogError("Could not bind configs.\n" + ex.Message);
		}
		try
		{
			_logger.LogInfo("Assigning keys to enemies.");
			_storedEnemies = new StoredEnemy[20]
			{
				new StoredEnemy(EnemyKey.SnareFlea, "Centipede (EnemyType)"),
				new StoredEnemy(EnemyKey.BunkerSpider, "SandSpider (EnemyType)"),
				new StoredEnemy(EnemyKey.HoarderBug, "HoarderBug (EnemyType)"),
				new StoredEnemy(EnemyKey.Bracken, "Flowerman (EnemyType)"),
				new StoredEnemy(EnemyKey.Thumper, "Crawler (EnemyType)"),
				new StoredEnemy(EnemyKey.Nutcracker, "Nutcracker (EnemyType)"),
				new StoredEnemy(EnemyKey.Masked, "MaskedPlayerEnemy (EnemyType)"),
				new StoredEnemy(EnemyKey.EyelessDog, "MouthDog (EnemyType)"),
				new StoredEnemy(EnemyKey.Butler, "Butler (EnemyType)"),
				new StoredEnemy(EnemyKey.Maneater, "CaveDweller (EnemyType)"),
				new StoredEnemy(EnemyKey.BaboonHawk, "BaboonHawk (EnemyType)"),
				new StoredEnemy(EnemyKey.ForestKeeper, "ForestGiant (EnemyType)"),
				new StoredEnemy(EnemyKey.Zombie, "Maggie (EnemyType)"),
				new StoredEnemy(EnemyKey.HauntedHarpist, "HarpGhost (EnemyType)"),
				new StoredEnemy(EnemyKey.PhantomPiper, "BagpipesGhost (EnemyType)"),
				new StoredEnemy(EnemyKey.EnforcerGhost, "EnforcerGhost (EnemyType)"),
				new StoredEnemy(EnemyKey.ManorLord, "ManorLordObj (EnemyType)"),
				new StoredEnemy(EnemyKey.Janitor, "JanitorObj (EnemyType)"),
				new StoredEnemy(EnemyKey.BellCrab, "BellCrabAsset (EnemyType)"),
				new StoredEnemy(EnemyKey.Boomba, "Boomba (EnemyType)")
			};
			_logger.LogInfo("Keys successfully assigned to enemies.");
		}
		catch (Exception ex2)
		{
			_logger.LogError("Could not assign keys to enemies.\n" + ex2.Message);
		}
		try
		{
			_logger.LogInfo("Assigning keys to items.");
			_storedItems = new StoredItem[105]
			{
				new StoredItem(ItemKey.Binoculars, "Binoculars (Item)"),
				new StoredItem(ItemKey.Boombox, "Boombox (Item)"),
				new StoredItem(ItemKey.CardboardBox, "CardboardBox (Item)"),
				new StoredItem(ItemKey.Flashlight, "Flashlight (Item)"),
				new StoredItem(ItemKey.Jetpack, "Jetpack (Item)"),
				new StoredItem(ItemKey.Key, "Key (Item)"),
				new StoredItem(ItemKey.LockPicker, "LockPicker (Item)"),
				new StoredItem(ItemKey.LungApparatus, "LungApparatus (Item)"),
				new StoredItem(ItemKey.MapDevice, "MapDevice (Item)"),
				new StoredItem(ItemKey.ProFlashlight, "ProFlashlight (Item)"),
				new StoredItem(ItemKey.Shovel, "Shovel (Item)"),
				new StoredItem(ItemKey.StunGrenade, "StunGrenade (Item)"),
				new StoredItem(ItemKey.ExtensionLadder, "ExtensionLadder (Item)"),
				new StoredItem(ItemKey.TZPInhalant, "TZPInhalant (Item)"),
				new StoredItem(ItemKey.WalkieTalkie, "WalkieTalkie (Item)"),
				new StoredItem(ItemKey.ZapGun, "ZapGun (Item)"),
				new StoredItem(ItemKey._7Ball, "7Ball (Item)"),
				new StoredItem(ItemKey.Airhorn, "Airhorn (Item)"),
				new StoredItem(ItemKey.Bell, "Bell (Item)"),
				new StoredItem(ItemKey.BigBolt, "BigBolt (Item)"),
				new StoredItem(ItemKey.BottleBin, "BottleBin (Item)"),
				new StoredItem(ItemKey.Brush, "Brush (Item)"),
				new StoredItem(ItemKey.Candy, "Candy (Item)"),
				new StoredItem(ItemKey.CashRegister, "CashRegister (Item)"),
				new StoredItem(ItemKey.ChemicalJug, "ChemicalJug (Item)"),
				new StoredItem(ItemKey.ClownHorn, "ClownHorn (Item)"),
				new StoredItem(ItemKey.Cog1, "Cog1 (Item)"),
				new StoredItem(ItemKey.Dentures, "Dentures (Item)"),
				new StoredItem(ItemKey.DustPan, "DustPan (Item)"),
				new StoredItem(ItemKey.EggBeater, "EggBeater (Item)"),
				new StoredItem(ItemKey.EnginePart1, "EnginePart1 (Item)"),
				new StoredItem(ItemKey.FancyCup, "FancyCup (Item)"),
				new StoredItem(ItemKey.FancyLamp, "FancyLamp (Item)"),
				new StoredItem(ItemKey.FancyPainting, "FancyPainting (Item)"),
				new StoredItem(ItemKey.FishTestProp, "FishTestProp (Item)"),
				new StoredItem(ItemKey.FlashLaserPointer, "FlashLaserPointer (Item)"),
				new StoredItem(ItemKey.GoldBar, "GoldBar (Item)"),
				new StoredItem(ItemKey.Hairdryer, "Hairdryer (Item)"),
				new StoredItem(ItemKey.MagnifyingGlass, "MagnifyingGlass (Item)"),
				new StoredItem(ItemKey.MetalSheet, "MetalSheet (Item)"),
				new StoredItem(ItemKey.MoldPan, "MoldPan (Item)"),
				new StoredItem(ItemKey.Mug, "Mug (Item)"),
				new StoredItem(ItemKey.PerfumeBottle, "PerfumeBottle (Item)"),
				new StoredItem(ItemKey.Phone, "Phone (Item)"),
				new StoredItem(ItemKey.PickleJar, "PickleJar (Item)"),
				new StoredItem(ItemKey.PillBottle, "PillBottle (Item)"),
				new StoredItem(ItemKey.Remote, "Remote (Item)"),
				new StoredItem(ItemKey.Ring, "Ring (Item)"),
				new StoredItem(ItemKey.RobotToy, "RobotToy (Item)"),
				new StoredItem(ItemKey.RubberDuck, "RubberDuck (Item)"),
				new StoredItem(ItemKey.SodaCanRed, "SodaCanRed (Item)"),
				new StoredItem(ItemKey.SteeringWheel, "SteeringWheel (Item)"),
				new StoredItem(ItemKey.StopSign, "StopSign (Item)"),
				new StoredItem(ItemKey.TeaKettle, "TeaKettle (Item)"),
				new StoredItem(ItemKey.Toothpaste, "Toothpaste (Item)"),
				new StoredItem(ItemKey.ToyCube, "ToyCube (Item)"),
				new StoredItem(ItemKey.RedLocustHive, "RedLocustHive (Item)"),
				new StoredItem(ItemKey.RadarBooster, "RadarBooster (Item)"),
				new StoredItem(ItemKey.YieldSign, "YieldSign (Item)"),
				new StoredItem(ItemKey.Shotgun, "Shotgun (Item)"),
				new StoredItem(ItemKey.GunAmmo, "GunAmmo (Item)"),
				new StoredItem(ItemKey.SprayPaint, "SprayPaint (Item)"),
				new StoredItem(ItemKey.DiyFlashbang, "DiyFlashbang (Item)"),
				new StoredItem(ItemKey.GiftBox, "GiftBox (Item)"),
				new StoredItem(ItemKey.Flask, "Flask (Item)"),
				new StoredItem(ItemKey.TragedyMask, "TragedyMask (Item)"),
				new StoredItem(ItemKey.ComedyMask, "ComedyMask (Item)"),
				new StoredItem(ItemKey.WhoopieCushion, "WhoopieCushion (Item)"),
				new StoredItem(ItemKey.EasterEgg, "EasterEgg (Item)"),
				new StoredItem(ItemKey.GarbageLid, "GarbageLid (Item)"),
				new StoredItem(ItemKey.ToiletPaperRolls, "ToiletPaperRolls (Item)"),
				new StoredItem(ItemKey.Zeddog, "Zeddog (Item)"),
				new StoredItem(ItemKey.WeedKillerBottle, "WeedKillerBottle (Item)"),
				new StoredItem(ItemKey.ToyTrain, "ToyTrain (Item)"),
				new StoredItem(ItemKey.SoccerBall, "SoccerBall (Item)"),
				new StoredItem(ItemKey.Knife, "Knife (Item)"),
				new StoredItem(ItemKey.ControlPad, "ControlPad (Item)"),
				new StoredItem(ItemKey.PlasticCup, "PlasticCup (Item)"),
				new StoredItem(ItemKey.BeltBag, "BeltBag (Item)"),
				new StoredItem(ItemKey.CaveDwellerBaby, "CaveDwellerBaby (Item)"),
				new StoredItem(ItemKey.Pokeball, "Pokeball (Item)"),
				new StoredItem(ItemKey.GreatBall, "GreatBall (Item)"),
				new StoredItem(ItemKey.UltraBall, "UltraBall (Item)"),
				new StoredItem(ItemKey.MasterBall, "MasterBall (Item)"),
				new StoredItem(ItemKey.CatItem, "CatItem (Item)"),
				new StoredItem(ItemKey.Pouch, "Pouch (Item)"),
				new StoredItem(ItemKey.ArsonPlush, "ArsonPlush (Item)"),
				new StoredItem(ItemKey.ArsonPlushDirty, "ArsonPlushDirty (Item)"),
				new StoredItem(ItemKey.CookieFumo, "CookieFumo (Item)"),
				new StoredItem(ItemKey.ToimariPlush, "ToimariPlush (Item)"),
				new StoredItem(ItemKey.glizzy, "glizzy (Item)"),
				new StoredItem(ItemKey.GhostPlushieItemData, "GhostPlushieItemData (Item)"),
				new StoredItem(ItemKey.HamisPlush, "HamisPlush (Item)"),
				new StoredItem(ItemKey.GnarpyPlush, "GnarpyPlush (Item)"),
				new StoredItem(ItemKey.RocketLauncher, "RocketLauncher (Item)"),
				new StoredItem(ItemKey.GremlinEnergy, "GremlinEnergy (Item)"),
				new StoredItem(ItemKey.Dingus, "Dingus (Item)"),
				new StoredItem(ItemKey.ToyGun, "ToyGun (Item)"),
				new StoredItem(ItemKey.Chronos, "Chronos (Item)"),
				new StoredItem(ItemKey.GamblerItem, "GamblerItem (Item)"),
				new StoredItem(ItemKey.Saint, "Saint (Item)"),
				new StoredItem(ItemKey.Sacrificer, "Sacrificer (Item)"),
				new StoredItem(ItemKey.SurfacedDieItem, "SurfacedDieItem (Item)"),
				new StoredItem(ItemKey.Rusty, "Rusty (Item)"),
				new StoredItem(ItemKey.BabyKiwiEgg, "BabyKiwiEgg (Item)")
			};
			_logger.LogInfo("Keys successfully assigned to items.");
		}
		catch (Exception ex3)
		{
			_logger.LogError("Could not assign keys to items.\n" + ex3.Message);
		}
		try
		{
			_logger.LogInfo("Creating reward pools for missions.");
			_possibleRewardPools = new RewardPool[7]
			{
				CreateRewardPool(new StoredItem[14]
				{
					_storedItems[49],
					_storedItems[55],
					_storedItems[22],
					_storedItems[67],
					_storedItems[34],
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[61] : null,
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[13] : null,
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[11] : null,
					_storedItems[68],
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[78] : null,
					_storedItems[28],
					_storedItems[21],
					lethalThingsPresent ? _storedItems[90] : null,
					lethalThingsPresent ? _storedItems[97] : null
				}, ConfigSettings.ConfigIndexes.RewardLow),
				CreateRewardPool(new StoredItem[16]
				{
					_storedItems[44],
					_storedItems[43],
					_storedItems[46],
					_storedItems[37],
					_storedItems[48],
					_storedItems[38],
					_storedItems[27],
					_storedItems[69],
					hauntedHarpistPresent ? _storedItems[91] : null,
					lethalThingsPresent ? _storedItems[92] : null,
					lethalThingsPresent ? _storedItems[95] : null,
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue && lethalThingsPresent) ? _storedItems[94] : null,
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue && lethalThingsPresent) ? _storedItems[85] : null,
					lethalThingsPresent ? _storedItems[89] : null,
					emergencyDicePresent ? _storedItems[102] : null,
					emergencyDicePresent ? _storedItems[101] : null
				}, ConfigSettings.ConfigIndexes.RewardMedium),
				CreateRewardPool(new StoredItem[18]
				{
					_storedItems[47],
					_storedItems[33],
					_storedItems[42],
					_storedItems[31],
					_storedItems[32],
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[4] : null,
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[15] : null,
					_storedItems[73],
					_storedItems[74],
					_storedItems[76],
					_storedItems[70],
					needyCatsPresent ? _storedItems[84] : null,
					lethalThingsPresent ? _storedItems[86] : null,
					lethalThingsPresent ? _storedItems[87] : null,
					lethalThingsPresent ? _storedItems[88] : null,
					lethalThingsPresent ? _storedItems[93] : null,
					emergencyDicePresent ? _storedItems[98] : null,
					emergencyDicePresent ? _storedItems[103] : null
				}, ConfigSettings.ConfigIndexes.RewardHigh),
				CreateRewardPool(new StoredItem[8]
				{
					_storedItems[36],
					_storedItems[23],
					((bool)ConfigSettings.ConfigEntries[86].BoxedValue) ? _storedItems[8] : null,
					_storedItems[71],
					_storedItems[77],
					lethalThingsPresent ? _storedItems[96] : null,
					emergencyDicePresent ? _storedItems[100] : null,
					needyCatsPresent ? _storedItems[84] : null
				}, ConfigSettings.ConfigIndexes.RewardExtreme),
				CreateRewardPool(new StoredItem[2]
				{
					_storedItems[65],
					_storedItems[66]
				}, ConfigSettings.ConfigIndexes.RewardMedium),
				CreateRewardPool(new StoredItem[5]
				{
					_storedItems[71],
					_storedItems[77],
					lethalThingsPresent ? _storedItems[96] : null,
					emergencyDicePresent ? _storedItems[100] : null,
					needyCatsPresent ? _storedItems[84] : null
				}, ConfigSettings.ConfigIndexes.RewardBrutal),
				CreateRewardPool(new StoredItem[1] { _storedItems[104] }, ConfigSettings.ConfigIndexes.RewardExecution)
			};
			_logger.LogInfo("Reward pools successfully created.");
		}
		catch (Exception ex4)
		{
			_logger.LogError("Could not create reward pools.\n" + ex4.Message);
		}
		try
		{
			_logger.LogInfo("Creating missions with information from player configuration.");
			List<Mission> list = new List<Mission>();
			list.Add(CreateMission("Snare Flea", ConfigSettings.ConfigIndexes.WeightFlea, CreateEnemyDictionary((EnemyKey.SnareFlea, 1)), (bool)ConfigSettings.ConfigEntries[4].BoxedValue, _possibleRewardPools[0]));
			list.Add(CreateMission("Bunker Spider", ConfigSettings.ConfigIndexes.WeightSpider, CreateEnemyDictionary((EnemyKey.BunkerSpider, 1)), (bool)ConfigSettings.ConfigEntries[5].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Hoarding Bug", ConfigSettings.ConfigIndexes.WeightHoarder, CreateEnemyDictionary((EnemyKey.HoarderBug, 1)), (bool)ConfigSettings.ConfigEntries[6].BoxedValue, _possibleRewardPools[0]));
			list.Add(CreateMission("Bracken", ConfigSettings.ConfigIndexes.WeightBracken, CreateEnemyDictionary((EnemyKey.Bracken, 1)), (bool)ConfigSettings.ConfigEntries[7].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Thumper", ConfigSettings.ConfigIndexes.WeightThumper, CreateEnemyDictionary((EnemyKey.Thumper, 1)), (bool)ConfigSettings.ConfigEntries[8].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Nutcracker", ConfigSettings.ConfigIndexes.WeightNutcracker, CreateEnemyDictionary((EnemyKey.Nutcracker, 1)), (bool)ConfigSettings.ConfigEntries[9].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Masked", ConfigSettings.ConfigIndexes.WeightMasked, CreateEnemyDictionary((EnemyKey.Masked, 1)), (bool)ConfigSettings.ConfigEntries[10].BoxedValue, _possibleRewardPools[4]));
			list.Add(CreateMission("A Good Boy", ConfigSettings.ConfigIndexes.WeightDog, CreateEnemyDictionary((EnemyKey.EyelessDog, 1)), (bool)ConfigSettings.ConfigEntries[11].BoxedValue, _possibleRewardPools[3]));
			list.Add(CreateMission("Bug Mafia", ConfigSettings.ConfigIndexes.WeightMafia, CreateEnemyDictionary((EnemyKey.HoarderBug, 5)), (bool)ConfigSettings.ConfigEntries[12].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Blunderbug", ConfigSettings.ConfigIndexes.WeightBlunderbug, CreateEnemyDictionary((EnemyKey.HoarderBug, 1)), (bool)ConfigSettings.ConfigEntries[13].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Infestation", ConfigSettings.ConfigIndexes.WeightInfestation, CreateEnemyDictionary((EnemyKey.HoarderBug, 2), (EnemyKey.SnareFlea, 2), (EnemyKey.BunkerSpider, 1)), (bool)ConfigSettings.ConfigEntries[14].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Last Month's Interns", ConfigSettings.ConfigIndexes.WeightLastcrew, CreateEnemyDictionary((EnemyKey.Masked, 4)), (bool)ConfigSettings.ConfigEntries[15].BoxedValue, _possibleRewardPools[3]));
			list.Add(CreateMission("Butler", ConfigSettings.ConfigIndexes.WeightButler, CreateEnemyDictionary((EnemyKey.Butler, 1)), (bool)ConfigSettings.ConfigEntries[16].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Maneater", ConfigSettings.ConfigIndexes.WeightManeater, CreateEnemyDictionary((EnemyKey.Maneater, 1)), (bool)ConfigSettings.ConfigEntries[17].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Stabbin' Bros", ConfigSettings.ConfigIndexes.WeightStabbinBros, CreateEnemyDictionary((EnemyKey.HoarderBug, 3), (EnemyKey.Butler, 2)), (bool)ConfigSettings.ConfigEntries[18].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Giant Size: Upgraded", ConfigSettings.ConfigIndexes.WeightGiantSize, CreateEnemyDictionary((EnemyKey.Random, 1)), (bool)ConfigSettings.ConfigEntries[19].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Big Trouble Little Enemies", ConfigSettings.ConfigIndexes.WeightLittleEnemies, CreateEnemyDictionary((EnemyKey.Random, 15)), (bool)ConfigSettings.ConfigEntries[20].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Who let the puppies out?", ConfigSettings.ConfigIndexes.WeightPuppies, CreateEnemyDictionary((EnemyKey.EyelessDog, 12)), (bool)ConfigSettings.ConfigEntries[21].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Baboon Gang", ConfigSettings.ConfigIndexes.WeightBaboonGang, CreateEnemyDictionary((EnemyKey.BaboonHawk, 3)), starlancerAIFixPresent && (bool)ConfigSettings.ConfigEntries[22].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Facility Keeper", ConfigSettings.ConfigIndexes.WeightFacilityKeeper, CreateEnemyDictionary((EnemyKey.ForestKeeper, 1)), starlancerAIFixPresent && (bool)ConfigSettings.ConfigEntries[23].BoxedValue, _possibleRewardPools[3]));
			list.Add(CreateMission("Lone Baboon Hawk", ConfigSettings.ConfigIndexes.WeightLoneHawk, CreateEnemyDictionary((EnemyKey.BaboonHawk, 1)), starlancerAIFixPresent && (bool)ConfigSettings.ConfigEntries[24].BoxedValue, _possibleRewardPools[0]));
			list.Add(CreateMission("Dynamic Duo", ConfigSettings.ConfigIndexes.WeightDuo, CreateEnemyDictionary((EnemyKey.Thumper, 1), (EnemyKey.BunkerSpider, 1)), (bool)ConfigSettings.ConfigEntries[25].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Monstrous Den", ConfigSettings.ConfigIndexes.WeightDen, CreateEnemyDictionary((EnemyKey.HoarderBug, 2), (EnemyKey.BunkerSpider, 2)), (bool)ConfigSettings.ConfigEntries[26].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Mask Outbreak", ConfigSettings.ConfigIndexes.WeightOutbreak, CreateEnemyDictionary((EnemyKey.Masked, 8)), (bool)ConfigSettings.ConfigEntries[27].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Left 4 Mask 2", ConfigSettings.ConfigIndexes.WeightLeft4Dead, CreateEnemyDictionary((EnemyKey.Masked, 15)), (bool)ConfigSettings.ConfigEntries[28].BoxedValue, _possibleRewardPools[6]));
			list.Add(CreateMission("Zombie", ConfigSettings.ConfigIndexes.WeightZombie, CreateEnemyDictionary((EnemyKey.Zombie, 1)), lethalThingsPresent && (bool)ConfigSettings.ConfigEntries[29].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Last Year's Interns", ConfigSettings.ConfigIndexes.WeightZombieCrew, CreateEnemyDictionary((EnemyKey.Zombie, 4)), lethalThingsPresent && (bool)ConfigSettings.ConfigEntries[30].BoxedValue, _possibleRewardPools[3]));
			list.Add(CreateMission("Zombie Apocalypse", ConfigSettings.ConfigIndexes.WeightZombieApocalypse, CreateEnemyDictionary((EnemyKey.Zombie, 15)), lethalThingsPresent && (bool)ConfigSettings.ConfigEntries[31].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Boomba", ConfigSettings.ConfigIndexes.WeightBoomba, CreateEnemyDictionary((EnemyKey.Boomba, 1)), lethalThingsPresent && (bool)ConfigSettings.ConfigEntries[32].BoxedValue, _possibleRewardPools[0]));
			list.Add(CreateMission("Boombopocalypse", ConfigSettings.ConfigIndexes.WeightBoombopocalypse, CreateEnemyDictionary((EnemyKey.Boomba, 15)), lethalThingsPresent && (bool)ConfigSettings.ConfigEntries[33].BoxedValue, _possibleRewardPools[3]));
			list.Add(CreateMission("Haunted Harpist", ConfigSettings.ConfigIndexes.WeightHauntedHarpist, CreateEnemyDictionary((EnemyKey.HauntedHarpist, 1)), hauntedHarpistPresent && (bool)ConfigSettings.ConfigEntries[34].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Phantom Piper", ConfigSettings.ConfigIndexes.WeightPhantomPiper, CreateEnemyDictionary((EnemyKey.PhantomPiper, 1)), hauntedHarpistPresent && (bool)ConfigSettings.ConfigEntries[35].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Enforcer", ConfigSettings.ConfigIndexes.WeightEnforcerGhost, CreateEnemyDictionary((EnemyKey.EnforcerGhost, 1)), hauntedHarpistPresent && (bool)ConfigSettings.ConfigEntries[36].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("The Firing Squad", ConfigSettings.ConfigIndexes.WeightFiringSquad, CreateEnemyDictionary((EnemyKey.EnforcerGhost, 4), (EnemyKey.Nutcracker, 1)), hauntedHarpistPresent && (bool)ConfigSettings.ConfigEntries[37].BoxedValue, _possibleRewardPools[3]));
			list.Add(CreateMission("The Manor Lord", ConfigSettings.ConfigIndexes.WeightManorLord, CreateEnemyDictionary((EnemyKey.ManorLord, 1)), codeRebirthPresent && (bool)ConfigSettings.ConfigEntries[38].BoxedValue, _possibleRewardPools[5]));
			list.Add(CreateMission("Janitor", ConfigSettings.ConfigIndexes.WeightJanitor, CreateEnemyDictionary((EnemyKey.Janitor, 1)), codeRebirthPresent && (bool)ConfigSettings.ConfigEntries[39].BoxedValue, _possibleRewardPools[1]));
			list.Add(CreateMission("Cleaner Rivals", ConfigSettings.ConfigIndexes.WeightRivals, CreateEnemyDictionary((EnemyKey.Janitor, 1), (EnemyKey.Butler, 1)), codeRebirthPresent && (bool)ConfigSettings.ConfigEntries[40].BoxedValue, _possibleRewardPools[2]));
			list.Add(CreateMission("Bell Crab", ConfigSettings.ConfigIndexes.WeightBellCrab, CreateEnemyDictionary((EnemyKey.BellCrab, 1)), surfacedPresent && (bool)ConfigSettings.ConfigEntries[41].BoxedValue, _possibleRewardPools[0]));
			_possibleMissions = list.ToArray();
			_logger.LogInfo("Missions successfully created.");
		}
		catch (Exception ex5)
		{
			_logger.LogError("Could not create missions.\n" + ex5.Message);
		}
		try
		{
			_logger.LogInfo("Patching mod.");
						_harmony.PatchAll(typeof(StartOfRoundPatch));
			_harmony.PatchAll(typeof(RoundManagerPatch));
			_harmony.PatchAll(typeof(TerminalPatch));
			_harmony.PatchAll(typeof(MouthDogAIPatch));
			_harmony.PatchAll(typeof(HoarderBugAIPatch));
			_logger.LogInfo("Patches were successful.");
		}
		catch (Exception ex6)
		{
			_logger.LogError("Could not patch mod.\n" + ex6.Message);
		}
		_logger.LogInfo("Huntdown mod loaded.");
	}
}

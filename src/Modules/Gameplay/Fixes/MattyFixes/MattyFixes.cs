using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using MonoMod.RuntimeDetour;
using UnityEngine;
using LethalFlow.Ext.VertexLibrary;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

internal class MattyFixes
{
	internal static class PluginConfig
	{
		internal static class ReadableMeshes
		{
			internal static ConfigEntry<bool> Enabled;
		}

		internal static class Particles
		{
			internal enum LightningType
			{
				Vanilla,
				Shape,
				Alternate
			}

			internal static ConfigEntry<LightningType> Lightning;

			internal static ConfigEntry<bool> Flies;
		}

		internal static class BadgeFixes
		{
			internal static ConfigEntry<bool> Enabled;
		}

		internal static class CupBoard
		{
			internal static ConfigEntry<bool> Enabled;

			internal static ConfigEntry<float> Tolerance;

			internal static ConfigEntry<float> Shift;
		}

		internal static class Radar
		{
			internal static ConfigEntry<bool> Enabled;

			internal static ConfigEntry<bool> RemoveDeleted;

			internal static ConfigEntry<bool> RemoveOnShip;
		}

		internal static class ItemClipping
		{
			internal static ConfigEntry<bool> Enabled;

			internal static ConfigEntry<bool> RotateOnSpawn;

			internal static ConfigEntry<float> VerticalOffset;

			internal static ConfigEntry<string> ManualOffsets;

			internal static readonly Dictionary<string, float> ManualOffsetMap = new Dictionary<string, float>(StringComparer.InvariantCultureIgnoreCase);

			internal static readonly Dictionary<Item, ItemRotationConfig> ItemRotations = new Dictionary<Item, ItemRotationConfig>();
		}

		internal static class OutOfBounds
		{
			internal static ConfigEntry<bool> Enabled;

			internal static ConfigEntry<float> VerticalOffset;

			internal static ConfigEntry<bool> SpawnInFurniture;
		}

		internal static class AlternateLightingParticle
		{
		}

		internal static class Debug
		{
			internal static ConfigEntry<LogLevel> VerboseMeshes;

			internal static ConfigEntry<LogLevel> VerboseCupboard;

			internal static ConfigEntry<LogLevel> VerboseItems;
		}

		internal static void Init()
		{
			//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c5: Expected O, but got Unknown
			//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
			//IL_00fd: Expected O, but got Unknown
			//IL_01b2: Unknown result type (might be due to invalid IL or missing references)
			//IL_01bc: Expected O, but got Unknown
			//IL_0224: Unknown result type (might be due to invalid IL or missing references)
			//IL_022e: Expected O, but got Unknown
			ConfigFile config = LethalFlow.LethalFlowPlugin.Cfg;
			ReadableMeshes.Enabled = config.Bind<bool>("Gegenstände-Fixes", "ReadableMeshes: enabled", true, "convert all meshes to readable at runtime");
			Particles.Lightning = config.Bind<Particles.LightningType>("Gegenstände-Fixes", "Particles: lightning", Particles.LightningType.Shape, "change rendering of the Lightning particles:\r\n- Vanilla   : no changes!\r\n- Shape     : show lightning particles as dev intended! (in the shape of the object) \r\n- Alternate : particles will show in a sphere around the item");
			Particles.Flies = config.Bind<bool>("Gegenstände-Fixes", "Particles: flies", true, "show crawling bugs particles as dev intended! ( affects Ear, Hand and Thigh )");
			BadgeFixes.Enabled = config.Bind<bool>("Gegenstände-Fixes", "BadgeFixes: enabled", true, "show correct level tag");
			CupBoard.Enabled = config.Bind<bool>("Gegenstände-Fixes", "CupBoard: enabled", true, "prevent items inside or above the Storage Closet from falling to the ground");
			CupBoard.Tolerance = config.Bind<float>("Gegenstände-Fixes", "CupBoard: tolerance", 0.05f, new ConfigDescription("how loosely \"close\" the items have to be to the top of the closet for them to count X/Z", (AcceptableValueBase)(object)new AcceptableValueRange<float>(0f, 0.5f), Array.Empty<object>()));
			CupBoard.Shift = config.Bind<float>("Gegenstände-Fixes", "CupBoard: shift", 0.1f, new ConfigDescription("how much move the items inside the closet on load ( only if ItemClippingFix disabled )", (AcceptableValueBase)(object)new AcceptableValueRange<float>(0f, 0.5f), Array.Empty<object>()));
			Radar.Enabled = config.Bind<bool>("Gegenstände-Fixes", "Radar: enabled", true, "remove orphan radar icons from deleted/collected scrap");
			Radar.RemoveDeleted = config.Bind<bool>("Gegenstände-Fixes", "Radar: deleted_scrap", true, "remove orphan radar icons from deleted scrap ( company building )");
			Radar.RemoveOnShip = config.Bind<bool>("Gegenstände-Fixes", "Radar: ship_loot", true, "remove orphan radar icons from scrap on the ship in a recently created game");
			ItemClipping.Enabled = config.Bind<bool>("Gegenstände-Fixes", "ItemClipping: enabled", true, "fix rotation and height of various items when on the Ground");
			ItemClipping.RotateOnSpawn = config.Bind<bool>("Gegenstände-Fixes", "ItemClipping: rotate_on_spawn", true, "fix rotation of newly spawned items");
			ItemClipping.VerticalOffset = config.Bind<float>("Gegenstände-Fixes", "ItemClipping: vertical_offset", 0f, new ConfigDescription("additional y offset for items on the ground", (AcceptableValueBase)(object)new AcceptableValueRange<float>(-0.5f, 0.5f), Array.Empty<object>()));
			ItemClipping.ManualOffsets = config.Bind<string>("Gegenstände-Fixes", "ItemClipping: manual_offsets", "", "y offset for items on the ground\nDictionary Format: '[key]:[value],[key2]:[value2]'\neg: `Vanilla/Ammo:0.0`");
			OutOfBounds.Enabled = config.Bind<bool>("Gegenstände-Fixes", "OutOfBounds: enabled", true, "prevent items from falling below the ship");
			OutOfBounds.VerticalOffset = config.Bind<float>("Gegenstände-Fixes", "OutOfBounds: vertical_offset", 0.01f, new ConfigDescription("vertical offset to apply to objects on load to prevent them from clipping into the floor", (AcceptableValueBase)(object)new AcceptableValueRange<float>(0.001f, 1f), Array.Empty<object>()));
			OutOfBounds.SpawnInFurniture = config.Bind<bool>("Gegenstände-Fixes", "OutOfBounds: spawn_in_furniture", true, "Fix items generating inside furniture ( eg: lamps inside the kitchen counter )");
			Debug.VerboseMeshes = config.Bind<LogLevel>("Gegenstände-Fixes", "Debug: Mesh Verbosity Level", (LogLevel)0, "Print A LOT more logs about Meshes");
			Debug.VerboseCupboard = config.Bind<LogLevel>("Gegenstände-Fixes", "Debug: Cupboard Verbosity Level", (LogLevel)0, "Print A LOT more logs about Cupboard detection");
			Debug.VerboseItems = config.Bind<LogLevel>("Gegenstände-Fixes", "Debug: Item Verbosity Level", (LogLevel)0, "Print A LOT more logs about Cupboard detection");
			string value = ItemClipping.ManualOffsets.Value;
			string[] array = value.Split(',');
			foreach (string text in array)
			{
				string[] array2 = text.Split(':');
				if (array2.Length > 1)
				{
					string key = array2[0].Trim();
					if (float.TryParse(array2[1], NumberStyles.Float | NumberStyles.AllowThousands, NumberFormatInfo.InvariantInfo, out var result))
					{
						ItemClipping.ManualOffsetMap.Add(key, result);
					}
				}
			}
		}

	}

	internal readonly struct ItemRotationConfig
	{
		public Vector3 Original { get; }

		public ConfigEntry<string> Config { get; }

		public ItemRotationConfig(Vector3 original, ConfigEntry<string> config)
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			Original = original;
			Config = config;
		}
	}

	public const string GUID = "mattymatty.MattyFixes";

	public const string NAME = "Matty's Fixes";

	public const string VERSION = "1.1.40";

	internal static ManualLogSource Log;

	private static int? _visibleLayerMask;

	internal static Harmony Harmony { get; private set; }

	internal static HashSet<Hook> Hooks { get; } = new HashSet<Hook>();



	public static int VisibleLayerMask
	{
		get
		{
			int valueOrDefault = _visibleLayerMask.GetValueOrDefault();
			if (!_visibleLayerMask.HasValue)
			{
				valueOrDefault = LayerMask.GetMask(new string[13]
				{
					"Default", "Player", "Water", "Props", "Room", "InteractableObject", "Foliage", "PhysicsObject", "Enemies", "PlayerRagdoll",
					"MapHazards", "MiscLevelGeometry", "Terrain"
				});
				_visibleLayerMask = valueOrDefault;
			}
			return _visibleLayerMask.Value;
		}
	}

	internal static ConfigFile RotationCfg;

	internal static void Install()
	{
		Log = LethalFlow.LethalFlowPlugin.Log;
		// Drehwinkel pro Gegenstand in eigener Datei, damit LethalFlow.cfg und Modify Flow nicht mit ~100 Einträgen volllaufen
		RotationCfg = new ConfigFile(System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "LethalFlow.Gegenstaende.cfg"), true);
		PluginConfig.Init();
		Harmony = LethalFlow.LethalFlowPlugin.H;
		foreach (var t in typeof(MattyFixes).Assembly.GetTypes())
		{
			if (t.Namespace != "LethalFlow.Ext.Matty" || t.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
			try { Harmony.CreateClassProcessor(t).Patch(); }
			catch (Exception e) { Log.LogError("Gegenstände-Fixes: " + t.Name + " nicht aktiv: " + e.Message); }
		}
		Log.LogInfo("Gegenstände-Fixes (Matty's Fixes): aktiv.");
	}

	internal static void VerboseMeshLog(LethalFlow.Ext.VertexLibrary.LogType logLevel, Func<string> message)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Invalid comparison between Unknown and I4
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Invalid comparison between Unknown and I4
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Invalid comparison between Unknown and I4
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Invalid comparison between Unknown and I4
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Invalid comparison between Unknown and I4
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Invalid comparison between Unknown and I4
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Invalid comparison between Unknown and I4
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Invalid comparison between Unknown and I4
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Invalid comparison between Unknown and I4
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Invalid comparison between Unknown and I4
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Invalid comparison between Unknown and I4
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Invalid comparison between Unknown and I4
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Invalid comparison between Unknown and I4
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Invalid comparison between Unknown and I4
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Invalid comparison between Unknown and I4
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Invalid comparison between Unknown and I4
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Invalid comparison between Unknown and I4
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Invalid comparison between Unknown and I4
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Invalid comparison between Unknown and I4
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		LogLevel val;
		if ((int)logLevel <= 128)
		{
			if ((int)logLevel <= 8)
			{
				if ((int)logLevel != 2)
				{
					if ((int)logLevel != 4)
					{
						if ((int)logLevel != 8)
						{
							goto IL_00a6;
						}
						val = (LogLevel)4;
					}
					else
					{
						val = (LogLevel)2;
					}
				}
				else
				{
					val = (LogLevel)1;
				}
				goto IL_00a8;
			}
			if ((int)logLevel <= 32)
			{
				if ((int)logLevel == 16 || (int)logLevel == 32)
				{
					goto IL_0097;
				}
			}
			else if ((int)logLevel == 64 || (int)logLevel == 128)
			{
				goto IL_0097;
			}
		}
		else if ((int)logLevel <= 512)
		{
			if ((int)logLevel == 240)
			{
				goto IL_0097;
			}
			if ((int)logLevel == 256 || (int)logLevel == 512)
			{
				goto IL_009c;
			}
		}
		else if ((int)logLevel <= 2048)
		{
			if ((int)logLevel == 1024 || (int)logLevel == 2048)
			{
				goto IL_009c;
			}
		}
		else
		{
			if ((int)logLevel == 3840)
			{
				goto IL_009c;
			}
			if ((int)logLevel == 4094)
			{
				val = (LogLevel)63;
				goto IL_00a8;
			}
		}
		goto IL_00a6;
		IL_00a8:
		LogLevel logLevel2 = val;
		VerboseMeshLog(logLevel2, message);
		return;
		IL_0097:
		val = (LogLevel)16;
		goto IL_00a8;
		IL_009c:
		val = (LogLevel)32;
		goto IL_00a8;
		IL_00a6:
		val = (LogLevel)0;
		goto IL_00a8;
	}

	internal static void VerboseMeshLog(LogLevel logLevel, Func<string> message)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		if ((PluginConfig.Debug.VerboseMeshes.Value & logLevel) != 0)
		{
			Log.Log(logLevel, (object)message());
		}
	}

	internal static void VerboseCupboardLog(LogLevel logLevel, Func<string> message)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		if ((PluginConfig.Debug.VerboseCupboard.Value & logLevel) != 0)
		{
			Log.Log(logLevel, (object)message());
		}
	}

	internal static void VerboseItemsLog(LogLevel logLevel, Func<string> message)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		if ((PluginConfig.Debug.VerboseItems.Value & logLevel) != 0)
		{
			Log.Log(logLevel, (object)message());
		}
	}
}

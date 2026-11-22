using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace LethalFlow.Ext.LethalFixes;

internal class FixesConfig
{
	public static List<string> lightShadowItems = new List<string> { "FancyLamp", "LungApparatus" };

	public static Dictionary<string, LightShadows> lightShadowDefaults = new Dictionary<string, LightShadows>();

	internal static ConfigEntry<bool> ExactItemScan;

	internal static ConfigEntry<bool> PropShadows;

	internal static ConfigEntry<bool> VACSpeakingIndicator;

	internal static ConfigEntry<bool> ModTerminalScan;

	internal static ConfigEntry<bool> SpikeTrapActivateSound;

	internal static ConfigEntry<bool> SpikeTrapDeactivateSound;

	internal static ConfigEntry<int> LogLevelDissonance;

	internal static ConfigEntry<int> LogLevelNetworkManager;

	internal static void InitConfig()
	{
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Expected O, but got Unknown
		//IL_0119: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Expected O, but got Unknown
		PluginLoader.BindConfig(ref ExactItemScan, "Vanilla-Fixes", "Scan: genauer Wert", defaultValue: false, "Der Terminal-Befehl scan zeigt den genauen statt einen ungefähren Beutewert.");
		PluginLoader.BindConfig(ref PropShadows, "Vanilla-Fixes", "Schatten von Lampe/Apparat", defaultValue: false, "Aus = Stehlampe und Apparat werfen keine Schatten (bessere Leistung).");
		PluginLoader.BindConfig(ref VACSpeakingIndicator, "Vanilla-Fixes", "Sprech-Symbol bei Sprachaktivierung", defaultValue: true, "Das Sprech-Symbol unten erscheint auch bei Sprachaktivierung (nicht nur Push-to-Talk).");
		PluginLoader.BindConfig(ref ModTerminalScan, "Vanilla-Fixes", "Scan-Befehl verbessern", defaultValue: true, "Terminal-Befehl scan: Wert mit Mond-Multiplikator, ohne Beute im Schiff und ohne Leichen.");
		PluginLoader.BindConfig(ref SpikeTrapActivateSound, "Vanilla-Fixes", "Stachelfalle: Ton beim Einschalten", defaultValue: false, "Stachelfallen machen einen Ton, wenn sie per Terminal wieder eingeschaltet werden.");
		PluginLoader.BindConfig(ref SpikeTrapDeactivateSound, "Vanilla-Fixes", "Stachelfalle: Ton beim Ausschalten", defaultValue: true, "Stachelfallen machen einen Ton und ihr Licht geht aus, wenn sie per Terminal ausgeschaltet werden.");
		AcceptableValueRange<int> val = new AcceptableValueRange<int>(-1, 4);
		LogLevelDissonance = LethalFlow.LethalFlowPlugin.Cfg.Bind<int>("Vanilla-Fixes", "Log-Stufe Sprachchat", -1, new ConfigDescription("-1 = Mod Default, 0 = Trace, 1 = Debug, 2 = Info, 3 = Warn, 4 = Error", (AcceptableValueBase)(object)val, Array.Empty<object>()));
		AcceptableValueRange<int> val2 = new AcceptableValueRange<int>(-1, 3);
		LogLevelNetworkManager = LethalFlow.LethalFlowPlugin.Cfg.Bind<int>("Vanilla-Fixes", "Log-Stufe Netzwerk", -1, new ConfigDescription("-1 = Mod Default, 0 = Developer, 1 = Normal, 2 = Error, 3 = Nothing", (AcceptableValueBase)(object)val2, Array.Empty<object>()));
		PropShadows.SettingChanged += delegate
		{
			//IL_0061: Unknown result type (might be due to invalid IL or missing references)
			//IL_008b: Unknown result type (might be due to invalid IL or missing references)
			GrabbableObject[] array = Object.FindObjectsByType<GrabbableObject>((FindObjectsSortMode)0);
			foreach (GrabbableObject val3 in array)
			{
				if (lightShadowItems.Contains(((Object)val3.itemProperties).name))
				{
					Light componentInChildren = ((Component)val3).GetComponentInChildren<Light>();
					if ((Object)(object)componentInChildren != (Object)null)
					{
						if (!lightShadowDefaults.ContainsKey(((Object)val3.itemProperties).name))
						{
							lightShadowDefaults.Add(((Object)val3.itemProperties).name, componentInChildren.shadows);
						}
						componentInChildren.shadows = (LightShadows)(PropShadows.Value ? ((int)lightShadowDefaults[((Object)val3.itemProperties).name]) : 0);
					}
				}
			}
		};
	}
}

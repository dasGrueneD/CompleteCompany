using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DunGen;
using DunGen.Graph;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.EnemySoundFixes;

[HarmonyPatch]
internal static class GeneralPatches
{
	internal static bool playHitSound;

	private static bool patchedDoorSfx;

	[HarmonyPatch(typeof(QuickMenuManager), "Start")]
	[HarmonyPostfix]
	private static void QuickMenuManager_Post_Start(QuickMenuManager __instance)
	{
		AudioClip val = null;
		try
		{
			AssetBundle obj = AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "assets", "enemysoundfixes"));
			val = obj.LoadAsset<AudioClip>("StunFlowerman");
			obj.Unload(false);
		}
		catch
		{
			Plugin.Logger.LogError((object)"Encountered some error loading assets from bundle \"enemysoundfixes\". Did you install the plugin correctly?");
		}
		List<SpawnableEnemyWithRarity> enemies = __instance.testAllEnemiesLevel.Enemies;
		List<SpawnableEnemyWithRarity> outsideEnemies = __instance.testAllEnemiesLevel.OutsideEnemies;
		List<SpawnableEnemyWithRarity> daytimeEnemies = __instance.testAllEnemiesLevel.DaytimeEnemies;
		List<SpawnableEnemyWithRarity> list = new List<SpawnableEnemyWithRarity>(enemies.Count + outsideEnemies.Count + daytimeEnemies.Count);
		list.AddRange(enemies);
		list.AddRange(outsideEnemies);
		list.AddRange(daytimeEnemies);
		EnemyType val2 = null;
		EnemyType val3 = null;
		foreach (SpawnableEnemyWithRarity item in list)
		{
			switch (((Object)item.enemyType).name)
			{
			case "BaboonHawk":
				if ((Object)(object)References.baboonTakeDamage == (Object)null)
				{
					References.baboonTakeDamage = item.enemyType.hitBodySFX;
					Plugin.Logger.LogDebug((object)"Cached baboon hawk damage sound");
				}
				item.enemyType.hitBodySFX = null;
				Plugin.Logger.LogDebug((object)"Overwritten baboon hawk damage sound");
				((EnemyAI)item.enemyType.enemyPrefab.GetComponent<BaboonBirdAI>()).dieSFX = item.enemyType.deathSFX;
				Plugin.Logger.LogDebug((object)"Overwritten missing baboon hawk death sound");
				break;
			case "CaveDweller":
			{
				CaveDwellerAI component2 = item.enemyType.enemyPrefab.GetComponent<CaveDwellerAI>();
				component2.clickingAudio1.volume = 0f;
				component2.clickingAudio2.volume = 0f;
				Plugin.Logger.LogDebug((object)"Fix maneater clicking volume");
				break;
			}
			case "Centipede":
				((EnemyAI)item.enemyType.enemyPrefab.GetComponent<CentipedeAI>()).creatureSFX.loop = true;
				Plugin.Logger.LogDebug((object)"Loop snare flea walking and clinging");
				break;
			case "Crawler":
				if (Plugin.configThumperNoThunder.Value)
				{
					EnemyBehaviourState val5 = ((IEnumerable<EnemyBehaviourState>)((EnemyAI)item.enemyType.enemyPrefab.GetComponent<CrawlerAI>()).enemyBehaviourStates).FirstOrDefault((Func<EnemyBehaviourState, bool>)((EnemyBehaviourState enemyBehaviourState) => enemyBehaviourState.name == "searching"));
					if (val5 != null)
					{
						val5.VoiceClip = null;
						val5.playOneShotVoice = false;
						Plugin.Logger.LogDebug((object)"Remove thunder sound from thumper");
					}
				}
				break;
			case "Flowerman":
				if ((Object)(object)val != (Object)null)
				{
					item.enemyType.stunSFX = val;
					Plugin.Logger.LogDebug((object)"Fix bracken stun sound");
				}
				break;
			case "ForestGiant":
			{
				ForestGiantAI component3 = item.enemyType.enemyPrefab.GetComponent<ForestGiantAI>();
				((EnemyAI)component3).creatureSFX.spatialBlend = 1f;
				Plugin.Logger.LogDebug((object)"Fix forest giant global audio volume");
				item.enemyType.hitBodySFX = ((IEnumerable<FootstepSurface>)StartOfRound.Instance.footstepSurfaces).FirstOrDefault((Func<FootstepSurface, bool>)((FootstepSurface footstepSurface) => footstepSurface.surfaceTag == "Wood")).hitSurfaceSFX;
				Plugin.Logger.LogDebug((object)"Overwritten missing forest giant hit sound");
				component3.giantBurningAudio.volume = 0f;
				Plugin.Logger.LogDebug((object)"Fix forest giant burning volume fade");
				break;
			}
			case "GiantKiwi":
			{
				val3 = item.enemyType;
				GiantKiwiAI component = item.enemyType.enemyPrefab.GetComponent<GiantKiwiAI>();
				object obj3;
				if (component == null)
				{
					obj3 = null;
				}
				else
				{
					GameObject feathersPrefab = component.feathersPrefab;
					obj3 = ((feathersPrefab != null) ? feathersPrefab.GetComponent<AudioSource>() : null);
				}
				AudioSource val4 = (AudioSource)obj3;
				if ((Object)(object)val4 != (Object)null)
				{
					val4.spatialBlend = 1f;
					Plugin.Logger.LogDebug((object)"Fix sapsucker death poof");
				}
				break;
			}
			case "MouthDog":
				val2 = item.enemyType;
				break;
			}
			if ((Object)(object)References.hitEnemyBody == (Object)null && ((Object)item.enemyType.hitBodySFX).name == "HitEnemyBody")
			{
				References.hitEnemyBody = item.enemyType.hitBodySFX;
				Plugin.Logger.LogDebug((object)"Cached generic damage sound");
			}
		}
		if ((Object)(object)References.hitEnemyBody != (Object)null)
		{
			if ((Object)(object)val2 != (Object)null)
			{
				val2.hitBodySFX = References.hitEnemyBody;
				Plugin.Logger.LogDebug((object)"Overwritten missing eyeless dog hit sound");
			}
			if ((Object)(object)val3 != (Object)null)
			{
				val3.hitBodySFX = References.hitEnemyBody;
				Plugin.Logger.LogDebug((object)"Overwritten missing giant sapsucker hit sound");
			}
		}
	}

	[HarmonyPatch(typeof(MouthDogAI), "OnCollideWithEnemy")]
	[HarmonyPatch(typeof(BushWolfEnemy), "OnCollideWithEnemy")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> EnemyAI_Trans_OnCollideWithEnemy(IEnumerable<CodeInstruction> instructions)
	{
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Expected O, but got Unknown
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Expected O, but got Unknown
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Expected O, but got Unknown
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Expected O, but got Unknown
		List<CodeInstruction> list = instructions.ToList();
		for (int i = 2; i < list.Count; i++)
		{
			if (list[i].opcode == OpCodes.Callvirt && (MethodInfo)list[i].operand == References.HIT_ENEMY)
			{
				list.RemoveAt(i - 2);
				list.InsertRange(i - 2, (new CodeInstruction[4]
				{
					new CodeInstruction(OpCodes.Ldarg_2, (object)null),
					new CodeInstruction(OpCodes.Ldfld, (object)References.IS_ENEMY_DEAD),
					new CodeInstruction(OpCodes.Ldc_I4_0, (object)null),
					new CodeInstruction(OpCodes.Ceq, (object)null)
				}));
				Plugin.Logger.LogDebug((object)"Transpiler: Don't play hit sound when attacking dead enemy");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(StormyWeather), "PlayThunderEffects")]
	[HarmonyTranspiler]
	private static IEnumerable<CodeInstruction> StormyWeather_Trans_PlayThunderEffects(IEnumerable<CodeInstruction> instructions)
	{
		List<CodeInstruction> list = instructions.ToList();
		FieldInfo fieldInfo = AccessTools.Field(typeof(StartOfRound), "shipCreakSFX");
		for (int i = 5; i < list.Count; i++)
		{
			if (list[i].opcode == OpCodes.Call && (MethodInfo)list[i].operand == References.PLAY_RANDOM_CLIP && list[i - 1].opcode == OpCodes.Ldc_I4 && (int)list[i - 1].operand == 1000 && list[i - 5].opcode == OpCodes.Ldfld && (FieldInfo)list[i - 5].operand == fieldInfo)
			{
				list[i - 1].opcode = OpCodes.Ldc_I4_6;
				Plugin.Logger.LogDebug((object)"Transpiler (Stormy weather): No \"Hey\" when ship is struck");
				break;
			}
		}
		return list;
	}

	[HarmonyPatch(typeof(RoundManager), "FinishGeneratingNewLevelClientRpc")]
	[HarmonyPostfix]
	private static void RoundManager_Post_FinishGeneratingNewLevelClientRpc()
	{
		if (patchedDoorSfx)
		{
			return;
		}
		patchedDoorSfx = true;
		if (!Plugin.configFixDoorSounds.Value)
		{
			return;
		}
		string text = null;
		if (StartOfRound.Instance.currentLevel.sceneName == "Level5Rend")
		{
			text = "/Environment/Map/SnowCabin/FancyDoorMapModel/SteelDoor (1)/DoorMesh/Cube";
		}
		else if (StartOfRound.Instance.currentLevel.sceneName == "Level10Adamance")
		{
			text = "/Environment/SnowCabin/FancyDoorMapModel/SteelDoor (1)/DoorMesh/Cube";
		}
		if (!string.IsNullOrEmpty(text) && References.woodenDoorOpen != null && References.woodenDoorOpen.Length != 0 && References.woodenDoorClose != null && References.woodenDoorClose.Length != 0)
		{
			GameObject obj = GameObject.Find(text);
			AnimatedObjectTrigger val = ((obj != null) ? obj.GetComponent<AnimatedObjectTrigger>() : null);
			if ((Object)(object)val != (Object)null)
			{
				val.boolFalseAudios = References.woodenDoorClose;
				val.boolTrueAudios = References.woodenDoorOpen;
				Plugin.Logger.LogDebug((object)"Overwritten cabin door sounds");
			}
		}
		AnimatedObjectTrigger[] array = Object.FindObjectsByType<AnimatedObjectTrigger>((FindObjectsSortMode)0);
		foreach (AnimatedObjectTrigger val2 in array)
		{
			if ((Object)(object)val2.thisAudioSource != (Object)null)
			{
				Transform parent = ((Component)val2).transform.parent;
				if (parent != null)
				{
					((Component)parent).GetComponent<Renderer>();
				}
				if (((Object)val2).name == "PowerBoxDoor" || ((Object)val2.thisAudioSource).name == "storage door")
				{
					AudioClip[] boolTrueAudios = (AudioClip[])val2.boolFalseAudios.Clone();
					val2.boolFalseAudios = (AudioClip[])val2.boolTrueAudios.Clone();
					val2.boolTrueAudios = boolTrueAudios;
					Plugin.Logger.LogDebug((object)(((Object)val2).name + ": AnimatedObjectTrigger audios"));
				}
			}
		}
	}

	[HarmonyPatch(typeof(StartOfRound), "EndOfGameClientRpc")]
	[HarmonyPatch(typeof(GameNetworkManager), "Disconnect")]
	[HarmonyPostfix]
	private static void ResetLoadState()
	{
		patchedDoorSfx = false;
	}

	[HarmonyPatch(typeof(RoundManager), "Awake")]
	[HarmonyPostfix]
	private static void RoundManager_Post_Awake(RoundManager __instance)
	{
		PatchManorDoors(__instance);
		MineshaftPatches(__instance);
	}

	private static void PatchManorDoors(RoundManager roundManager)
	{
		//IL_01ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_047f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0484: Unknown result type (might be due to invalid IL or missing references)
		//IL_0496: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_04bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_04cf: Unknown result type (might be due to invalid IL or missing references)
		AudioMixerGroup outputAudioMixerGroup = null;
		IndoorMapType val = ((IEnumerable<IndoorMapType>)roundManager.dungeonFlowTypes).FirstOrDefault((Func<IndoorMapType, bool>)delegate(IndoorMapType dungeonFlowType)
		{
			DungeonFlow dungeonFlow = dungeonFlowType.dungeonFlow;
			return ((dungeonFlow != null) ? ((Object)dungeonFlow).name : null) == "Level2Flow";
		});
		if (val == null)
		{
			return;
		}
		bool flag = References.woodenDoorOpen == null || References.woodenDoorOpen.Length < 1 || References.woodenDoorClose == null || References.woodenDoorClose.Length < 1;
		foreach (GraphNode node in val.dungeonFlow.Nodes)
		{
			foreach (TileSet tileSet in node.TileSets)
			{
				if (!(((Object)tileSet).name == "Level2CapTiles"))
				{
					continue;
				}
				GameObject val2 = ((IEnumerable<GameObjectChance>)tileSet.TileWeights.Weights).FirstOrDefault((Func<GameObjectChance, bool>)delegate(GameObjectChance weight)
				{
					GameObject value3 = weight.Value;
					return ((value3 != null) ? ((Object)value3).name : null) == "GarageTile";
				})?.Value;
				if (!((Object)(object)val2 != (Object)null))
				{
					continue;
				}
				Transform obj = val2.transform.Find("SpawnInteractables");
				GameObject val3 = ((obj == null) ? null : ((Component)obj).GetComponent<SpawnSyncedObject>()?.spawnPrefab);
				if ((Object)(object)val3 != (Object)null)
				{
					Transform obj2 = val3.transform.Find("GarbageBinContainer/GarbageBin");
					AnimatedObjectTrigger val4 = ((obj2 != null) ? ((Component)obj2).GetComponent<AnimatedObjectTrigger>() : null);
					if ((Object)(object)val4 != (Object)null && !((bool)((Object)(object)((Component)val4).GetComponent<AudioSource>())))
					{
						AudioSource thisAudioSource = val4.thisAudioSource;
						val4.thisAudioSource = ((Component)val4).gameObject.AddComponent<AudioSource>();
						outputAudioMixerGroup = thisAudioSource.outputAudioMixerGroup;
						val4.thisAudioSource.outputAudioMixerGroup = outputAudioMixerGroup;
						val4.thisAudioSource.pitch = thisAudioSource.pitch;
						val4.thisAudioSource.spatialBlend = thisAudioSource.spatialBlend;
						val4.thisAudioSource.dopplerLevel = thisAudioSource.dopplerLevel;
						val4.thisAudioSource.spread = thisAudioSource.spread;
						val4.thisAudioSource.rolloffMode = thisAudioSource.rolloffMode;
						val4.thisAudioSource.minDistance = thisAudioSource.minDistance;
						val4.thisAudioSource.maxDistance = thisAudioSource.maxDistance;
					}
				}
			}
		}
		foreach (GraphLine line in val.dungeonFlow.Lines)
		{
			foreach (DungeonArchetype dungeonArchetype in line.DungeonArchetypes)
			{
				foreach (TileSet tileSet2 in dungeonArchetype.TileSets)
				{
					if (((Object)tileSet2).name == "Level2HallwayTilesB")
					{
						if (!flag)
						{
							continue;
						}
						GameObject val5 = ((IEnumerable<GameObjectChance>)tileSet2.TileWeights.Weights).FirstOrDefault((Func<GameObjectChance, bool>)delegate(GameObjectChance weight)
						{
							GameObject value2 = weight.Value;
							return ((value2 != null) ? ((Object)value2).name : null) == "ManorStartRoomSmall";
						})?.Value;
						if (!((Object)(object)val5 != (Object)null))
						{
							continue;
						}
						Transform obj3 = val5.transform.Find("Doorways");
						object obj4;
						if (obj3 == null)
						{
							obj4 = null;
						}
						else
						{
							Doorway componentInChildren = ((Component)obj3).GetComponentInChildren<Doorway>();
							if (componentInChildren == null)
							{
								obj4 = null;
							}
							else
							{
								List<GameObjectWeight> connectorPrefabWeights = componentInChildren.ConnectorPrefabWeights;
								if (connectorPrefabWeights == null)
								{
									obj4 = null;
								}
								else
								{
									GameObjectWeight? obj5 = ((IEnumerable<GameObjectWeight>)connectorPrefabWeights).FirstOrDefault((Func<GameObjectWeight, bool>)((GameObjectWeight prefab) => ((Object)prefab.GameObject).name == "FancyDoorMapSpawn"));
									if (obj5 == null)
									{
										obj4 = null;
									}
									else
									{
										SpawnSyncedObject component = obj5.GameObject.GetComponent<SpawnSyncedObject>();
										if (component == null)
										{
											obj4 = null;
										}
										else
										{
											GameObject spawnPrefab = component.spawnPrefab;
											obj4 = ((spawnPrefab != null) ? spawnPrefab.GetComponentInChildren<AnimatedObjectTrigger>() : null);
										}
									}
								}
							}
						}
						AnimatedObjectTrigger val6 = (AnimatedObjectTrigger)obj4;
						if ((Object)(object)val6 != (Object)null)
						{
							References.woodenDoorClose = val6.boolFalseAudios;
							References.woodenDoorOpen = val6.boolTrueAudios;
							Plugin.Logger.LogDebug((object)"Cached wooden door sounds");
							flag = false;
						}
					}
					else
					{
						if (!(((Object)tileSet2).name == "Level2RoomTiles"))
						{
							continue;
						}
						GameObject val7 = ((IEnumerable<GameObjectChance>)tileSet2.TileWeights.Weights).FirstOrDefault((Func<GameObjectChance, bool>)delegate(GameObjectChance weight)
						{
							GameObject value = weight.Value;
							return ((value != null) ? ((Object)value).name : null) == "GreenhouseTile";
						})?.Value;
						if (!((Object)(object)val7 != (Object)null))
						{
							continue;
						}
						Transform obj6 = val7.transform.Find("GreenhouseSinkContainer/SpawnInteractables");
						GameObject val8 = ((obj6 == null) ? null : ((Component)obj6).GetComponent<SpawnSyncedObject>()?.spawnPrefab);
						if (!((Object)(object)val8 != (Object)null) || !((Object)(object)val8.transform.Find("SwingOpenCabinetAudio") == (Object)null))
						{
							continue;
						}
						GameObject val9 = new GameObject("SwingOpenCabinetAudio");
						val9.transform.SetParent(val8.transform);
						val9.transform.SetLocalPositionAndRotation(new Vector3(-10.515533f, -5.3320847f, 5.7967625f), Quaternion.Euler(0f, 90f, 0f));
						val9.transform.localScale = Vector3.one;
						AudioSource val10 = val9.AddComponent<AudioSource>();
						val10.outputAudioMixerGroup = outputAudioMixerGroup;
						val10.volume = 0.717f;
						val10.pitch = 0.91f;
						val10.spatialBlend = 1f;
						val10.spread = 41f;
						val10.rolloffMode = (AudioRolloffMode)1;
						val10.minDistance = 1f;
						val10.maxDistance = 12f;
						AnimatedObjectTrigger[] componentsInChildren = val8.GetComponentsInChildren<AnimatedObjectTrigger>();
						foreach (AnimatedObjectTrigger val11 in componentsInChildren)
						{
							if ((Object)(object)val11.triggerAnimator != (Object)null && ((Object)val11.triggerAnimator).name.StartsWith("BigCupboard"))
							{
								val11.thisAudioSource = val10;
								Plugin.Logger.LogDebug((object)("Fixed greenhouse door \"" + ((Object)val11).name + "\""));
							}
						}
					}
				}
			}
		}
	}

	private static void MineshaftPatches(RoundManager roundManager)
	{
		IndoorMapType val = ((IEnumerable<IndoorMapType>)roundManager.dungeonFlowTypes).FirstOrDefault((Func<IndoorMapType, bool>)delegate(IndoorMapType dungeonFlowType)
		{
			DungeonFlow dungeonFlow = dungeonFlowType.dungeonFlow;
			return ((dungeonFlow != null) ? ((Object)dungeonFlow).name : null) == "Level3Flow";
		});
		if (val != null)
		{
			PatchMineshaftDoors(val);
			GetButtonAudio(val);
		}
	}

	private static void PatchMineshaftDoors(IndoorMapType mineshaft)
	{
		foreach (GraphLine line in mineshaft.dungeonFlow.Lines)
		{
			foreach (DungeonArchetype dungeonArchetype in line.DungeonArchetypes)
			{
				foreach (TileSet tileSet in dungeonArchetype.TileSets)
				{
					if (!(((Object)tileSet).name == "Level3TunnelTiles"))
					{
						continue;
					}
					GameObject val = ((IEnumerable<GameObjectChance>)tileSet.TileWeights.Weights).FirstOrDefault((Func<GameObjectChance, bool>)delegate(GameObjectChance weight)
					{
						GameObject value = weight.Value;
						return ((value != null) ? ((Object)value).name : null) == "TunnelSplit";
					})?.Value;
					if (!((Object)(object)val != (Object)null))
					{
						continue;
					}
					Transform obj = val.transform.Find("DoorwayPointW");
					object obj2;
					if (obj == null)
					{
						obj2 = null;
					}
					else
					{
						Doorway componentInChildren = ((Component)obj).GetComponentInChildren<Doorway>();
						if (componentInChildren == null)
						{
							obj2 = null;
						}
						else
						{
							List<GameObjectWeight> connectorPrefabWeights = componentInChildren.ConnectorPrefabWeights;
							if (connectorPrefabWeights == null)
							{
								obj2 = null;
							}
							else
							{
								GameObjectWeight? obj3 = ((IEnumerable<GameObjectWeight>)connectorPrefabWeights).FirstOrDefault((Func<GameObjectWeight, bool>)((GameObjectWeight prefab) => ((Object)prefab.GameObject).name == "MineDoorSpawn"));
								if (obj3 == null)
								{
									obj2 = null;
								}
								else
								{
									SpawnSyncedObject componentInChildren2 = obj3.GameObject.GetComponentInChildren<SpawnSyncedObject>();
									if (componentInChildren2 == null)
									{
										obj2 = null;
									}
									else
									{
										GameObject spawnPrefab = componentInChildren2.spawnPrefab;
										obj2 = ((spawnPrefab != null) ? spawnPrefab.transform : null);
									}
								}
							}
						}
					}
					Transform val2 = (Transform)obj2;
					if (!((Object)(object)val2 != (Object)null))
					{
						continue;
					}
					Collider[] componentsInChildren = ((Component)val2).GetComponentsInChildren<Collider>();
					foreach (Collider val3 in componentsInChildren)
					{
						if (((Component)val3).gameObject.layer == 8 && ((Object)val3).name == "LOSBlocker" && ((Object)((Component)val3).transform.parent).name == "MineDoorMesh")
						{
							((Component)val3).gameObject.layer = 11;
							Plugin.Logger.LogDebug((object)"Fixed mineshaft door occlusion");
							return;
						}
					}
				}
			}
		}
	}

	private static void GetButtonAudio(IndoorMapType mineshaft)
	{
		if (!((Object)(object)References.cruiserDashboardButton == (Object)null) && !((Object)(object)References.sfx == (Object)null))
		{
			return;
		}
		foreach (GraphNode node in mineshaft.dungeonFlow.Nodes)
		{
			foreach (TileSet tileSet in node.TileSets)
			{
				if (!(((Object)tileSet).name == "MineshaftStartRooms"))
				{
					continue;
				}
				GameObject val = ((IEnumerable<GameObjectChance>)tileSet.TileWeights.Weights).FirstOrDefault((Func<GameObjectChance, bool>)delegate(GameObjectChance weight)
				{
					GameObject value = weight.Value;
					return ((value != null) ? ((Object)value).name : null) == "MineshaftStartTile";
				})?.Value;
				if (!((Object)(object)val != (Object)null))
				{
					continue;
				}
				Transform obj = val.transform.Find("ElevatorSpawn");
				object obj2;
				if (obj == null)
				{
					obj2 = null;
				}
				else
				{
					SpawnSyncedObject componentInChildren = ((Component)obj).GetComponentInChildren<SpawnSyncedObject>();
					if (componentInChildren == null)
					{
						obj2 = null;
					}
					else
					{
						GameObject spawnPrefab = componentInChildren.spawnPrefab;
						if (spawnPrefab == null)
						{
							obj2 = null;
						}
						else
						{
							Transform obj3 = spawnPrefab.transform.Find("AnimContainer/controlBox/redButton");
							obj2 = ((obj3 != null) ? ((Component)obj3).GetComponent<AnimatedObjectTrigger>() : null);
						}
					}
				}
				AnimatedObjectTrigger val2 = (AnimatedObjectTrigger)obj2;
				if ((Object)(object)val2 != (Object)null && val2.boolFalseAudios != null && val2.boolFalseAudios.Length != 0)
				{
					References.cruiserDashboardButton = val2.boolFalseAudios[0];
					AudioSource component = ((Component)val2).GetComponent<AudioSource>();
					References.sfx = ((component != null) ? component.outputAudioMixerGroup : null);
					Plugin.Logger.LogDebug((object)"Cached dashboard button sound");
					return;
				}
			}
		}
	}

	[HarmonyPatch(typeof(EnemyVent), "OpenVentClientRpc")]
	[HarmonyPostfix]
	private static void EnemyVent_Post_OpenVentClientRpc(EnemyVent __instance)
	{
		__instance.isPlayingAudio = false;
		__instance.ventAudio.Stop();
	}

	[HarmonyPatch(typeof(GrabbableObject), "PlayDropSFX")]
	[HarmonyPrefix]
	private static bool GrabbableObject_Pre_PlayDropSFX(GrabbableObject __instance)
	{
		LockPicker val = (LockPicker)(object)((__instance is LockPicker) ? __instance : null);
		if (val != null)
		{
			return !val.isOnDoor;
		}
		return true;
	}

	[HarmonyPatch(typeof(Landmine), "Detonate")]
	[HarmonyPostfix]
	private static void Landmine_Post_Detonate(Landmine __instance)
	{
		if ((Object)(object)__instance.mineFarAudio != (Object)null && (Object)(object)__instance.mineDetonateFar != (Object)null)
		{
			__instance.mineFarAudio.PlayOneShot(__instance.mineDetonateFar);
		}
	}

	[HarmonyPatch(typeof(ExtensionLadderItem), "StartLadderAnimation")]
	[HarmonyPostfix]
	private static void ExtensionLadderItem_Post_StartLadderAnimation(ExtensionLadderItem __instance)
	{
		if (__instance.ladderBlinkWarning)
		{
			__instance.ladderBlinkWarning = false;
			Plugin.Logger.LogDebug((object)"Fixed broken extension ladder warning");
		}
	}

	[HarmonyPatch(typeof(SoundManager), "PlayRandomOutsideMusic")]
	[HarmonyPrefix]
	private static bool SoundManager_Pre_PlayRandomOutsideMusic(SoundManager __instance)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Invalid comparison between Unknown and I4
		if (Plugin.configEclipsesBlockMusic.Value)
		{
			return (int)StartOfRound.Instance.currentLevel.currentWeather != 5;
		}
		return true;
	}

	[HarmonyPatch(typeof(StartOfRound), "Awake")]
	[HarmonyPostfix]
	[HarmonyWrapSafe]
	private static void StartOfRound_Post_Awake(StartOfRound __instance)
	{
		__instance.speakerAudioSource.dopplerLevel = Plugin.configMusicDopplerLevel.Value;
		__instance.shipDoorAudioSource.dopplerLevel = Plugin.configMusicDopplerLevel.Value;
		Plugin.Logger.LogDebug((object)"Doppler level: Ship speakers");
		((IEnumerable<GameObject>)__instance.VehiclesList).FirstOrDefault((Func<GameObject, bool>)((GameObject vehicle) => ((Object)vehicle).name == "CompanyCruiser")).GetComponent<VehicleController>().radioAudio.dopplerLevel = Plugin.configMusicDopplerLevel.Value;
		Plugin.Logger.LogDebug((object)"Doppler level: Cruiser");
		Transform obj = __instance.elevatorTransform.Find("StickyNoteItem");
		AudioSource val = ((obj != null) ? ((Component)obj).GetComponent<AudioSource>() : null);
		if ((Object)(object)val != (Object)null)
		{
			val.rolloffMode = (AudioRolloffMode)1;
			Plugin.Logger.LogDebug((object)"Audio rolloff: Sticky note");
		}
		Transform obj2 = __instance.elevatorTransform.Find("ClipboardManual");
		AudioSource val2 = ((obj2 != null) ? ((Component)obj2).GetComponent<AudioSource>() : null);
		if ((Object)(object)val2 != (Object)null)
		{
			val2.rolloffMode = (AudioRolloffMode)1;
			Plugin.Logger.LogDebug((object)"Audio rolloff: Clipboard");
		}
		foreach (UnlockableItem unlockable in StartOfRound.Instance.unlockablesList.unlockables)
		{
			switch (unlockable.unlockableName)
			{
			case "Record player":
				unlockable.prefabObject.GetComponentInChildren<AnimatedObjectTrigger>().thisAudioSource.dopplerLevel = Plugin.configMusicDopplerLevel.Value;
				Plugin.Logger.LogDebug((object)"Doppler level: Record player");
				break;
			case "Disco Ball":
				unlockable.prefabObject.GetComponentInChildren<CozyLights>().turnOnAudio.dopplerLevel = 0.92f * Plugin.configMusicDopplerLevel.Value;
				Plugin.Logger.LogDebug((object)"Doppler level: Disco ball");
				break;
			case "Microwave":
				((Component)unlockable.prefabObject.transform.Find("MicrowaveBody")).GetComponent<AudioSource>().playOnAwake = true;
				Plugin.Logger.LogDebug((object)"Audio: Microwave");
				break;
			}
		}
		AudioClip val3 = null;
		AudioClip val4 = null;
		AudioClip val5 = null;
		AudioClip val6 = null;
		AudioClip val7 = null;
		List<Item> list = new List<Item>();
		List<Item> list2 = new List<Item>();
		List<Item> list3 = new List<Item>();
		foreach (Item items in StartOfRound.Instance.allItemsList.itemsList)
		{
			bool flag = false;
			switch (((Object)items).name)
			{
			case "Boombox":
				items.spawnPrefab.GetComponent<BoomboxItem>().boomboxAudio.dopplerLevel = 0.3f * Plugin.configMusicDopplerLevel.Value;
				Plugin.Logger.LogDebug((object)"Doppler level: Boombox");
				break;
			case "BottleBin":
				val4 = items.grabSFX;
				break;
			case "ToyCube":
			case "Brush":
			case "Phone":
			case "Remote":
			case "SteeringWheel":
				list2.Add(items);
				break;
			case "Candy":
			case "PillBottle":
			case "Toothpaste":
				items.grabSFX = null;
				break;
			case "MapDevice":
			case "ZapGun":
			case "Cog1":
				flag = true;
				break;
			case "DustPan":
				val6 = items.dropSFX;
				break;
			case "FancyCup":
				if (!Plugin.INSTALLED_UPTURNED_VARIETY)
				{
					list.Add(items);
				}
				break;
			case "FancyPainting":
				list3.Add(items);
				break;
			case "FishTestProp":
				flag = true;
				break;
			case "GarbageLid":
			case "MetalSheet":
				list.Add(items);
				break;
			case "Mug":
				val5 = items.dropSFX;
				break;
			case "RedLocustHive":
				flag = true;
				break;
			case "TeaKettle":
				val3 = items.grabSFX;
				break;
			case "TragedyMask":
				val7 = items.grabSFX;
				break;
			}
			if (flag)
			{
				items.spawnPrefab.GetComponent<AudioSource>().rolloffMode = (AudioRolloffMode)1;
				Plugin.Logger.LogDebug((object)("Audio rolloff: " + items.itemName));
			}
		}
		if ((Object)(object)val3 != (Object)null)
		{
			foreach (Item item in list)
			{
				item.grabSFX = val3;
				Plugin.Logger.LogDebug((object)("Audio: " + item.itemName));
			}
		}
		if ((Object)(object)val4 != (Object)null)
		{
			foreach (Item item2 in list2)
			{
				item2.grabSFX = val4;
				Plugin.Logger.LogDebug((object)("Audio: " + item2.itemName));
				if (((Object)item2).name == "PillBottle")
				{
					if ((Object)(object)val5 != (Object)null)
					{
						item2.dropSFX = val5;
					}
				}
				else if (((Object)item2).name == "Phone" && (Object)(object)val6 != (Object)null)
				{
					item2.dropSFX = val6;
				}
			}
		}
		if (!((Object)(object)val7 != (Object)null))
		{
			return;
		}
		foreach (Item item3 in list3)
		{
			item3.grabSFX = val7;
			Plugin.Logger.LogDebug((object)("Audio: " + item3.itemName));
		}
	}

	[HarmonyPatch(typeof(ItemDropship), "Start")]
	[HarmonyPostfix]
	private static void ItemDropship_Post_Start(ItemDropship __instance)
	{
		Transform val = ((Component)__instance).transform.Find("Music");
		if ((Object)(object)val != (Object)null)
		{
			((Component)val).GetComponent<AudioSource>().dopplerLevel = 0.6f * Plugin.configMusicDopplerLevel.Value;
			Transform obj = val.Find("Music (1)");
			AudioSource val2 = ((obj != null) ? ((Component)obj).GetComponent<AudioSource>() : null);
			if ((Object)(object)val2 != (Object)null)
			{
				val2.dopplerLevel = 0.6f * Plugin.configMusicDopplerLevel.Value;
			}
			Plugin.Logger.LogDebug((object)"Doppler level: Dropship");
		}
	}

	[HarmonyPatch(typeof(MineshaftElevatorController), "OnEnable")]
	[HarmonyPostfix]
	private static void MineshaftElevatorController_Post_OnEnable(MineshaftElevatorController __instance)
	{
		__instance.elevatorJingleMusic.dopplerLevel = 0.58f * Plugin.configMusicDopplerLevel.Value;
		Plugin.Logger.LogDebug((object)"Doppler level: Mineshaft elevator");
	}
}

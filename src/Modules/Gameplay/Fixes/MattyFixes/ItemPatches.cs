using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using LethalFlow.Ext.Matty.IL;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Rendering;
using LethalFlow.Ext.VertexLibrary;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

[HarmonyPatch]
internal static class ItemPatches
{
	[HarmonyPatch(typeof(NetworkBehaviour), "OnNetworkSpawn")]
	internal static class NetworkSpawnPatch
	{
		[HarmonyPrefix]
		[HarmonyPriority(900)]
		private static void Prefix(NetworkBehaviour __instance)
		{
			GrabbableObject val = (GrabbableObject)(object)((__instance is GrabbableObject) ? __instance : null);
			if (val == null)
			{
				return;
			}
			Item itemProperties = val.itemProperties;
			TryUpdateItemRotation(itemProperties);
			if (!ComputedItems.Add(itemProperties) || !itemProperties.isConductiveMetal || !MattyFixes.PluginConfig.ReadableMeshes.Enabled.Value)
			{
				return;
			}
			try
			{
				if ((Object)(object)itemProperties.spawnPrefab != (Object)null)
				{
					CacheReadableMeshes(itemProperties.spawnPrefab);
				}
			}
			catch (Exception arg)
			{
				string path = itemProperties.GetPath();
				MattyFixes.Log.LogError((object)$"{path} Failed to mark prefab Mesh Readable! {arg}");
				BrokenMeshItems.Add(itemProperties);
				MattyFixes.Log.LogWarning((object)(path + " Added to the ignored Meshes!"));
			}
		}

		[HarmonyPostfix]
		[HarmonyPriority(-900)]
		private static void Postfix(NetworkBehaviour __instance)
		{
			//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
			//IL_0102: Unknown result type (might be due to invalid IL or missing references)
			GrabbableObject val = (GrabbableObject)(object)((__instance is GrabbableObject) ? __instance : null);
			if (val == null || val is ClipboardItem || (val is PhysicsProp && val.itemProperties.itemName == "Sticky note") || (((bool)((Object)(object)StartOfRound.Instance.localPlayerController)) && !StartOfRoundPatch.IsInitializingGame))
			{
				return;
			}
			try
			{
				val.isInElevator = true;
				val.isInShipRoom = true;
				LungProp val2 = (LungProp)(object)((val is LungProp) ? val : null);
				if (val2 != null)
				{
					val2.isLungDocked = false;
					val2.isLungPowered = false;
					val2.isLungDockedInElevator = false;
					AudioSource component = ((Component)val2).GetComponent<AudioSource>();
					if (component != null)
					{
						component.Stop();
					}
				}
				if (MattyFixes.PluginConfig.ItemClipping.RotateOnSpawn.Value)
				{
					val.floorYRot = (int)Math.Floor(((Component)val).transform.eulerAngles.y - 90f - (float)val.itemProperties.floorYOffset);
					((Component)val).transform.rotation = Quaternion.Euler(val.itemProperties.restingRotation.x, ((Component)val).transform.eulerAngles.y, val.itemProperties.restingRotation.z);
				}
			}
			catch (Exception arg)
			{
				MattyFixes.Log.LogError((object)$"Exception while setting rotation of {val.itemProperties.GetPath()} :{arg}");
			}
		}
	}

	[HarmonyPatch]
	internal class StormyWeatherPatch
	{
		private static (ParentConstraint parent, ScaleConstraint scale) _staticElectricityConstraints;

		private static (Vector3 position, Vector3 rotation, Vector3 scale) _originalOffsets;

		[HarmonyPrefix]
		[HarmonyPatch(typeof(StormyWeather), "OnEnable")]
		private static void Setup(StormyWeather __instance)
		{
			// LethalFlow: Original hängt an einem eingefügten Start(); OnEnable läuft jeden Gewitter-Tag, daher nur einmal einrichten
			if ((Object)(object)_staticElectricityConstraints.parent != (Object)null) return;
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0024: Unknown result type (might be due to invalid IL or missing references)
			//IL_002b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0058: Unknown result type (might be due to invalid IL or missing references)
			//IL_0069: Unknown result type (might be due to invalid IL or missing references)
			//IL_006e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_009a: Unknown result type (might be due to invalid IL or missing references)
			if (MattyFixes.PluginConfig.Particles.Lightning.Value != 0)
			{
				ParticleSystem staticElectricityParticle = __instance.staticElectricityParticle;
				ParticleSystem.ShapeModule shape = staticElectricityParticle.shape;
				_originalOffsets = (position: shape.position, rotation: shape.rotation, scale: shape.scale);
				ParentConstraint val = ((Component)staticElectricityParticle).gameObject.AddComponent<ParentConstraint>();
				val.weight = 1f;
				val.translationAtRest = ((Component)staticElectricityParticle).transform.position;
				Quaternion rotation = ((Component)staticElectricityParticle).transform.rotation;
				val.rotationAtRest = rotation.eulerAngles;
				ScaleConstraint val2 = ((Component)val).gameObject.AddComponent<ScaleConstraint>();
				val2.weight = 1f;
				val2.scaleAtRest = ((Component)staticElectricityParticle).transform.lossyScale;
				_staticElectricityConstraints = (parent: val, scale: val2);
			}
		}

		[HarmonyTranspiler]
		[HarmonyPatch(typeof(StormyWeather), "SetStaticElectricityWarning")]
		private static IEnumerable<CodeInstruction> SetStaticElectricityWarning(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator)
		{
			//IL_016c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0172: Expected O, but got Unknown
			//IL_017a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0180: Expected O, but got Unknown
			//IL_0189: Unknown result type (might be due to invalid IL or missing references)
			//IL_018f: Expected O, but got Unknown
			List<CodeInstruction> list = instructions.ToList();
			FieldInfo field = typeof(StormyWeather).GetField("staticElectricityParticle", AccessTools.all);
			MethodInfo method = typeof(ParticleSystem).GetProperty("time", AccessTools.all)?.GetSetMethod();
			MethodInfo method2 = typeof(ParticleSystem).GetMethod("Play", 0, Array.Empty<Type>());
			MethodInfo method3 = typeof(StormyWeatherPatch).GetMethod("ChangeParticleShape", AccessTools.all);
			ILInjector iLInjector = new ILInjector(list, ilGenerator).Find(ILMatcher.Ldarg(), ILMatcher.Ldfld(field, "SetStaticElectricityWarning", "./Plugin/src/Patches/ItemPatches.cs", 354), ILMatcher.Ldarg(), ILMatcher.Callvirt(method, "SetStaticElectricityWarning", "./Plugin/src/Patches/ItemPatches.cs", 356), ILMatcher.Ldarg(), ILMatcher.Ldfld(field, "SetStaticElectricityWarning", "./Plugin/src/Patches/ItemPatches.cs", 358), ILMatcher.Callvirt(method2, "SetStaticElectricityWarning", "./Plugin/src/Patches/ItemPatches.cs", 359));
			if (!iLInjector.IsValid)
			{
				MattyFixes.Log.LogWarning((object)"StormyWeather.SetStaticElectricityWarning patch failed!!");
				MattyFixes.Log.LogDebug((object)string.Join("\n", iLInjector.ReleaseInstructions()));
				return list;
			}
			iLInjector.Insert(new CodeInstruction(OpCodes.Ldarg_0, (object)null), new CodeInstruction(OpCodes.Ldarg_1, (object)null), new CodeInstruction(OpCodes.Call, (object)method3));
			MattyFixes.Log.LogDebug((object)"StormyWeather.SetStaticElectricityWarning patched!");
			return iLInjector.ReleaseInstructions();
		}

		private static void ChangeParticleShape(StormyWeather __instance, NetworkObject warningObject)
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0020: Unknown result type (might be due to invalid IL or missing references)
			//IL_0047: Unknown result type (might be due to invalid IL or missing references)
			//IL_0066: Unknown result type (might be due to invalid IL or missing references)
			//IL_0068: Unknown result type (might be due to invalid IL or missing references)
			//IL_007c: Unknown result type (might be due to invalid IL or missing references)
			//IL_008e: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ca: Unknown result type (might be due to invalid IL or missing references)
			//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
			//IL_010b: Unknown result type (might be due to invalid IL or missing references)
			//IL_010d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0115: Unknown result type (might be due to invalid IL or missing references)
			//IL_0137: Unknown result type (might be due to invalid IL or missing references)
			//IL_013c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0140: Unknown result type (might be due to invalid IL or missing references)
			//IL_015e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0163: Unknown result type (might be due to invalid IL or missing references)
			//IL_0167: Unknown result type (might be due to invalid IL or missing references)
			//IL_01ac: Unknown result type (might be due to invalid IL or missing references)
			//IL_01cc: Unknown result type (might be due to invalid IL or missing references)
			//IL_01ce: Unknown result type (might be due to invalid IL or missing references)
			//IL_01e2: Unknown result type (might be due to invalid IL or missing references)
			//IL_01f4: Unknown result type (might be due to invalid IL or missing references)
			//IL_0245: Unknown result type (might be due to invalid IL or missing references)
			//IL_0251: Unknown result type (might be due to invalid IL or missing references)
			//IL_025d: Unknown result type (might be due to invalid IL or missing references)
			try
			{
				GrabbableObject component = ((Component)warningObject).gameObject.GetComponent<GrabbableObject>();
				ParticleSystem staticElectricityParticle = __instance.staticElectricityParticle;
				ParticleSystem.ShapeModule shape = staticElectricityParticle.shape;
				ParticleSystem.MainModule main = staticElectricityParticle.main;
				ConstraintSource val2;
				switch (MattyFixes.PluginConfig.Particles.Lightning.Value)
				{
				case MattyFixes.PluginConfig.Particles.LightningType.Alternate:
				{
					val2 = default(ConstraintSource);
					val2.sourceTransform = ((Component)warningObject).transform;
					val2.weight = 1f;
					ConstraintSource val4 = val2;
					main.scalingMode = (ParticleSystemScalingMode)2;
					_staticElectricityConstraints.parent.AddSource(val4);
					_staticElectricityConstraints.scale.AddSource(val4);
					_staticElectricityConstraints.parent.constraintActive = true;
					_staticElectricityConstraints.scale.constraintActive = true;
					shape.shapeType = (ParticleSystemShapeType)0;
					shape.radiusThickness = 0.01f;
					ExecutionOptions val5 = new ExecutionOptions();
					val5.VertexCache = VertexesExtensions.GlobalPartialCache;
					val5.CullingMask = MattyFixes.VisibleLayerMask;
					val5.LogHandler = MattyFixes.VerboseMeshLog;
					ExecutionOptions val6 = val5;
					Vector3[] vertexes = VertexesExtensions.GetVertexes(((Component)warningObject).transform, val6);
					Bounds? bounds = VertexesExtensions.GetBounds((IEnumerable<Vector3>)vertexes);
					if (bounds.HasValue)
					{
						Bounds value = bounds.Value;
						float item = VertexesExtensions.GetFarthestPoint((IEnumerable<Vector3>)vertexes, value.center).Item2;
						shape.radius = item;
						value = bounds.Value;
						shape.position = value.center;
					}
					break;
				}
				case MattyFixes.PluginConfig.Particles.LightningType.Shape:
					if (BrokenMeshItems.Contains(component.itemProperties))
					{
						break;
					}
					try
					{
						GameObject gameObject = ((Component)shape.meshRenderer).gameObject;
						MeshFilter val = default(MeshFilter);
						if (gameObject.TryGetComponent<MeshFilter>(out val))
						{
							val2 = default(ConstraintSource);
							val2.sourceTransform = gameObject.transform;
							val2.weight = 1f;
							ConstraintSource val3 = val2;
							main.scalingMode = (ParticleSystemScalingMode)2;
							_staticElectricityConstraints.parent.AddSource(val3);
							_staticElectricityConstraints.scale.AddSource(val3);
							_staticElectricityConstraints.parent.constraintActive = true;
							_staticElectricityConstraints.scale.constraintActive = true;
							Mesh readableMesh = GetReadableMesh(val.sharedMesh);
							shape.shapeType = (ParticleSystemShapeType)6;
							shape.mesh = readableMesh;
							shape.meshRenderer = null;
							shape.position = Vector3.zero;
							shape.rotation = Vector3.zero;
							shape.scale = Vector3.one;
						}
						break;
					}
					catch (Exception arg)
					{
						Item itemProperties = component.itemProperties;
						string path = itemProperties.GetPath();
						MattyFixes.Log.LogError((object)$"{path} Failed to make prefab Mesh Readable! {arg}");
						BrokenMeshItems.Add(itemProperties);
						MattyFixes.Log.LogWarning((object)(path + " Added to the ignored Meshes!"));
						break;
					}
				case MattyFixes.PluginConfig.Particles.LightningType.Vanilla:
					break;
				}
			}
			catch (Exception ex)
			{
				MattyFixes.Log.LogError((object)ex);
			}
		}

		[HarmonyPrefix]
		[HarmonyPatch(typeof(StormyWeather), "LightningStrike")]
		private static void ResetMeshes(StormyWeather __instance, bool useTargetedObject)
		{
			//IL_006d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_0079: Unknown result type (might be due to invalid IL or missing references)
			//IL_007e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0097: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
			if (MattyFixes.PluginConfig.Particles.Lightning.Value != 0 && !((Object)(object)__instance.setStaticToObject == (Object)null) && useTargetedObject)
			{
				_staticElectricityConstraints.parent.constraintActive = false;
				_staticElectricityConstraints.scale.constraintActive = false;
				_staticElectricityConstraints.parent.SetSources(new List<ConstraintSource>());
				_staticElectricityConstraints.scale.SetSources(new List<ConstraintSource>());
				ParticleSystem.ShapeModule shape = __instance.staticElectricityParticle.shape;
				ParticleSystem.MainModule main = __instance.staticElectricityParticle.main;
				main.scalingMode = (ParticleSystemScalingMode)1;
				shape.shapeType = (ParticleSystemShapeType)13;
				shape.position = _originalOffsets.position;
				shape.rotation = _originalOffsets.rotation;
				shape.scale = _originalOffsets.scale;
			}
		}
	}

	[HarmonyPatch]
	internal class RandomFlyParticlePatches
	{
		[HarmonyTranspiler]
		[HarmonyPatch(typeof(RandomFlyParticle), "InitializeAfterPositioning")]
		private static IEnumerable<CodeInstruction> InitializeAfterPositioning(IEnumerable<CodeInstruction> instructions, ILGenerator ilGenerator)
		{
			//IL_00b4: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ba: Expected O, but got Unknown
			List<CodeInstruction> list = instructions.ToList();
			MethodInfo method = typeof(ParticleSystem.ShapeModule).GetProperty("meshRenderer", AccessTools.all)?.GetSetMethod();
			MethodInfo method2 = typeof(RandomFlyParticlePatches).GetMethod("ChangeParticleShape", AccessTools.all);
			ILInjector iLInjector = new ILInjector(list, ilGenerator).Find(ILMatcher.Call(method, "InitializeAfterPositioning", "./Plugin/src/Patches/ItemPatches.cs", 536));
			if (!iLInjector.IsValid)
			{
				MattyFixes.Log.LogWarning((object)"RandomFlyParticle.InitializeAfterPositioning patch failed!!");
				MattyFixes.Log.LogDebug((object)string.Join("\n", iLInjector.ReleaseInstructions()));
				return list;
			}
			iLInjector.ReplaceLastMatch(new CodeInstruction(OpCodes.Call, (object)method2));
			MattyFixes.Log.LogDebug((object)"RandomFlyParticle.InitializeAfterPositioning patched!");
			return iLInjector.ReleaseInstructions();
		}

		private static void ChangeParticleShape(ref ParticleSystem.ShapeModule shapeModule, MeshRenderer meshRenderer)
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_003b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0040: Unknown result type (might be due to invalid IL or missing references)
			//IL_005b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0060: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b2: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
			ParticleSystem particleSystem = (ParticleSystem)AccessTools.Field(typeof(ParticleSystem.ShapeModule), "m_ParticleSystem").GetValue(shapeModule);
			if (!MattyFixes.PluginConfig.Particles.Flies.Value)
			{
				shapeModule.meshRenderer = meshRenderer;
				return;
			}
			ParticleSystem.MainModule main = particleSystem.main;
			main.scalingMode = (ParticleSystemScalingMode)2;
			((Component)particleSystem).transform.localPosition = -((Component)particleSystem).transform.parent.localPosition;
			((Component)particleSystem).transform.localRotation = Quaternion.Inverse(((Component)particleSystem).transform.parent.localRotation);
			GameObject gameObject = ((Component)meshRenderer).gameObject;
			MeshFilter val = default(MeshFilter);
			if (gameObject.TryGetComponent<MeshFilter>(out val))
			{
				Mesh readableMesh = GetReadableMesh(val.sharedMesh);
				shapeModule.shapeType = (ParticleSystemShapeType)6;
				shapeModule.meshShapeType = (ParticleSystemMeshShapeType)2;
				shapeModule.mesh = readableMesh;
				shapeModule.meshRenderer = null;
				shapeModule.position = Vector3.zero;
				shapeModule.rotation = Vector3.zero;
				shapeModule.scale = Vector3.one;
			}
		}
	}

	private static readonly FieldInfo ChainloaderDoneField = typeof(Chainloader).GetField("_loaded", AccessTools.all);

	private static readonly Func<bool> IsChainloaderDone = (Func<bool>)ChainloaderDoneField.FastGetter();

	private static readonly HashSet<Item> ComputedItems = new HashSet<Item>();

	private static readonly Dictionary<Mesh, Mesh> ReadableMeshMap = new Dictionary<Mesh, Mesh>();

	private static readonly HashSet<Item> BrokenMeshItems = new HashSet<Item>();

	internal static bool TryUpdateItemRotation(Item item)
	{
		//IL_01e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_025d: Unknown result type (might be due to invalid IL or missing references)
		//IL_025e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0269: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_0178: Unknown result type (might be due to invalid IL or missing references)
		if (ItemExt.Of(item).MattyFixes_IsRegistered)
		{
			return false;
		}
		ItemExt.Of(item).MattyFixes_IsRegistered = true;
		if (!MattyFixes.PluginConfig.ItemClipping.ItemRotations.TryGetValue(item, out var value))
		{
			string path = item.GetPath();
			int num = path.LastIndexOf('/');
			string text = ((num > 0) ? path.Substring(0, num) : "Unknown");
			string text2 = path;
			int num2 = num + 1;
			string text3 = ItemCategory.SanitizeForConfig(text2.Substring(num2, text2.Length - num2));
			text = text.Replace('/', '|');
			text = ItemCategory.SanitizeForConfig(text);
			Vector3 restingRotation = item.restingRotation;
			restingRotation.y = item.floorYOffset;
			string text4 = restingRotation.x.ToString(CultureInfo.InvariantCulture) + "," + restingRotation.y.ToString(CultureInfo.InvariantCulture) + "," + restingRotation.z.ToString(CultureInfo.InvariantCulture);
			string text5 = "default";
			if (PluginResources.ItemClippingFixRotations.TryGetValue(path, out var value2))
			{
				text5 = $"{value2[0]},{value2[1]},{value2[2]}";
			}
			value = new MattyFixes.ItemRotationConfig(restingRotation, MattyFixes.RotationCfg.Bind<string>(text, text3, text5, "Comma separated Vector3 rotation\nvanilla default = '" + text4 + "'"));
			MattyFixes.PluginConfig.ItemClipping.ItemRotations[item] = value;
			value.Config.SettingChanged += delegate
			{
				TryUpdateItemRotation(item);
			};
		}
		Vector3 original = value.Original;
		string[] array = value.Config.Value.Split(",");
		if (array.Length == 3 && float.TryParse(array[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && float.TryParse(array[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var result2) && float.TryParse(array[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var result3))
		{
			original = new Vector3(result, result2, result3);
		}
		item.restingRotation = original;
		item.floorYOffset = (int)Math.Round(original.y);
		return true;
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(StartOfRound), "Start")]
	private static void RegisterItems(StartOfRound __instance, bool __runOriginal)
	{
		if (!MattyFixes.PluginConfig.ItemClipping.Enabled.Value || !__runOriginal)
		{
			return;
		}
		foreach (Item items in __instance.allItemsList.itemsList)
		{
			try
			{
				TryUpdateItemRotation(items);
			}
			catch (Exception arg)
			{
				MattyFixes.Log.LogError((object)$"{items.GetPath()} crashed badly ! {arg}");
			}
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(StartOfRound), "LoadUnlockables")]
	private static void CorrectlyPlaceAllUnlockables(StartOfRound __instance)
	{
		if (MattyFixes.PluginConfig.ItemClipping.Enabled.Value)
		{
			AutoParentToShip[] array = Object.FindObjectsOfType<AutoParentToShip>();
			foreach (AutoParentToShip val in array)
			{
				val.MoveToOffset();
			}
			Physics.SyncTransforms();
		}
	}

	private static Mesh GetReadableMesh(Mesh original)
	{
		if (original.isReadable)
		{
			return original;
		}
		if (ReadableMeshMap.TryGetValue(original, out var value))
		{
			return value;
		}
		value = MakeReadableMeshCopy(original);
		ReadableMeshMap[original] = value;
		return value;
	}

	private static void CacheReadableMeshes(GameObject go)
	{
		MeshFilter component = go.GetComponent<MeshFilter>();
		MeshFilter[] array = (MeshFilter[])((component == null) ? ((Array)go.GetComponentsInChildren<MeshFilter>()) : ((Array)new MeshFilter[1] { component }));
		MeshFilter[] array2 = array;
		foreach (MeshFilter val in array2)
		{
			Mesh sharedMesh = val.sharedMesh;
			GetReadableMesh(sharedMesh);
		}
	}

	private static Mesh MakeReadableMeshCopy(Mesh nonReadableMesh)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Expected O, but got Unknown
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		Mesh val = new Mesh
		{
			indexFormat = nonReadableMesh.indexFormat
		};
		nonReadableMesh.vertexBufferTarget = (GraphicsBuffer.Target)1;
		if (nonReadableMesh.vertexBufferCount > 0)
		{
			GraphicsBuffer vertexBuffer = nonReadableMesh.GetVertexBuffer(0);
			int num = vertexBuffer.stride * vertexBuffer.count;
			byte[] array = new byte[num];
			vertexBuffer.GetData((Array)array);
			val.SetVertexBufferParams(nonReadableMesh.vertexCount, nonReadableMesh.GetVertexAttributes());
			val.SetVertexBufferData<byte>(array, 0, 0, num, 0, (MeshUpdateFlags)0);
			vertexBuffer.Release();
		}
		nonReadableMesh.indexBufferTarget = (GraphicsBuffer.Target)2;
		val.subMeshCount = nonReadableMesh.subMeshCount;
		GraphicsBuffer indexBuffer = nonReadableMesh.GetIndexBuffer();
		int num2 = indexBuffer.stride * indexBuffer.count;
		byte[] array2 = new byte[num2];
		indexBuffer.GetData((Array)array2);
		val.SetIndexBufferParams(indexBuffer.count, nonReadableMesh.indexFormat);
		val.SetIndexBufferData<byte>(array2, 0, 0, num2, (MeshUpdateFlags)0);
		indexBuffer.Release();
		uint num3 = 0u;
		for (int i = 0; i < val.subMeshCount; i++)
		{
			uint indexCount = nonReadableMesh.GetIndexCount(i);
			val.SetSubMesh(i, new SubMeshDescriptor((int)num3, (int)indexCount, (MeshTopology)0), (MeshUpdateFlags)0);
			num3 += indexCount;
		}
		val.RecalculateNormals();
		val.RecalculateBounds();
		((Object)val).name = "Readable " + ((Object)nonReadableMesh).name;
		return val;
	}
}

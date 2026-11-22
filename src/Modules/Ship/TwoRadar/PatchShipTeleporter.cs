using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LethalFlow.Modules.Ship.TwoRadar.IL;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Ship.TwoRadar;

[HarmonyPatch(typeof(ShipTeleporter))]
internal static class PatchShipTeleporter
{
	private static readonly List<uint> rpcMessageIDs = new List<uint>(2);

	private static bool useOldRPCHandlerTable = false;

	internal static void Apply()
	{
		TwoRadar.Harmony.PatchAll(typeof(PatchShipTeleporter));
		MethodInfo method = typeof(ShipTeleporter).GetMethod("__initializeRpcs", BindingFlags.Instance | BindingFlags.NonPublic);
		if (method == null)
		{
			method = typeof(ShipTeleporter).GetMethod("InitializeRPCS_ShipTeleporter", BindingFlags.Static | BindingFlags.NonPublic);
			useOldRPCHandlerTable = true;
		}
		TwoRadar.Harmony.CreateProcessor((MethodBase)method).AddPostfix(typeof(PatchShipTeleporter).GetMethod("PatchRPCReceiveHandlers", BindingFlags.Static | BindingFlags.NonPublic)).Patch();
	}

	// LethalFlow: Zugriff per Reflection (Original nutzte publizierte Netcode-DLLs)
	private static bool TryGetRPCHandler(Type type, uint hash, out Delegate handler)
	{
		handler = null;
		var bf = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
		if (useOldRPCHandlerTable)
		{
			var old = typeof(NetworkManager).GetField("__rpc_func_table", bf)?.GetValue(null) as System.Collections.IDictionary;
			if (old == null || !old.Contains(hash)) return false;
			handler = old[hash] as Delegate;
			return handler != null;
		}
		var table = typeof(NetworkBehaviour).GetField("__rpc_func_table", bf)?.GetValue(null) as System.Collections.IDictionary;
		if (table == null || !table.Contains(type)) return false;
		var inner = table[type] as System.Collections.IDictionary;
		if (inner == null || !inner.Contains(hash)) return false;
		handler = inner[hash] as Delegate;
		return handler != null;
	}

	private static void PatchRPCReceiveHandlers()
	{
		MethodInfo method = typeof(PatchShipTeleporter).GetMethod("TranspileRPCReceiveHandlerToSetTarget", BindingFlags.Static | BindingFlags.NonPublic);
		foreach (uint rpcMessageID in rpcMessageIDs)
		{
			if (!TryGetRPCHandler(typeof(ShipTeleporter), rpcMessageID, out var handler))
			{
				TwoRadar.Instance.Logger.LogError((object)$"Failed to find RPC message handler with ID {rpcMessageID}.");
				TwoRadar.Instance.Logger.LogError((object)"This may cause errors when using the ship teleporter.");
			}
			else
			{
				TwoRadar.Harmony.CreateProcessor((MethodBase)handler.GetMethodInfo()).AddTranspiler(method).Patch();
			}
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch("OnEnable")]
	private static void OnEnablePostfix(ShipTeleporter __instance)
	{
		if (!__instance.isInverseTeleporter)
		{
			TwoRadar.Teleporter = __instance;
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch("OnDisable")]
	private static void OnDisablePostfix(ShipTeleporter __instance)
	{
		if (!((Object)(object)__instance != (Object)(object)TwoRadar.Teleporter))
		{
			TwoRadar.Teleporter = null;
		}
	}

	[HarmonyTranspiler]
	[HarmonyPatch("PressTeleportButtonServerRpc")]
	[HarmonyPatch("PressTeleportButtonClientRpc")]
	private static IEnumerable<CodeInstruction> TranspileRPCSendToWriteTargetIndex(IEnumerable<CodeInstruction> instructions, MethodBase method)
	{
		int operand;
		CodeInstruction variable;
		ILInjector iLInjector = new ILInjector(instructions).Find(ILMatcher.Ldarg(0), ILMatcher.Ldc().CaptureOperandAs<int>(out operand), ILMatcher.Ldloc(), ILMatcher.Ldc(), ILMatcher.Predicate((CodeInstruction insn) => insn.opcode == OpCodes.Call && ((MethodBase)insn.operand).Name.StartsWith("__beginSend")), ILMatcher.Stloc().CaptureAs(out variable)).GoToMatchEnd();
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)("No call to __beginSend[..]() was found in " + method.DeclaringType.Name + "." + method.Name + "()."));
			return instructions;
		}
		iLInjector.Insert(variable.StlocToLdloc(), new CodeInstruction(OpCodes.Call, (object)typeof(PatchShipTeleporter).GetMethod("WriteCurrentTargetIndex", BindingFlags.Static | BindingFlags.NonPublic)));
		rpcMessageIDs.Add((uint)operand);
		return iLInjector.ReleaseInstructions();
	}

	private static void WriteCurrentTargetIndex(FastBufferWriter writer)
	{
		int idx = StartOfRound.Instance.mapScreen.targetTransformIndex;
		writer.WriteValue(in idx, default(FastBufferWriter.ForPrimitives));
	}

	private static int ReadTargetIndexAndSet(FastBufferReader reader)
	{
		ManualCameraRenderer mapScreen = StartOfRound.Instance.mapScreen;
		int targetTransformIndex = mapScreen.targetTransformIndex;
		int targetIndex = default(int);
		reader.ReadValue(out targetIndex, default(FastBufferWriter.ForPrimitives));
		TwoRadar.SetTargetIndex(mapScreen, targetIndex);
		return targetTransformIndex;
	}

	private static IEnumerable<CodeInstruction> TranspileRPCReceiveHandlerToSetTarget(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase method)
	{
		Label operand;
		ILInjector iLInjector = new ILInjector(instructions).Find(ILMatcher.Ldloc(), ILMatcher.Callvirt(typeof(NetworkManager).GetProperty("IsListening").GetMethod, "TranspileRPCReceiveHandlerToSetTarget", "E:\\Development\\Lethal Company\\Projects\\TwoRadarMaps\\TwoRadarMaps\\Patches\\PatchShipTeleporter.cs", 160), ILMatcher.Opcode(OpCodes.Brtrue).CaptureOperandAs<Label>(out operand)).FindLabel(operand);
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)("No access of NetworkManager.IsListening was found in " + method.DeclaringType.Name + "." + method.Name + "()."));
			return instructions;
		}
		LocalBuilder localBuilder = generator.DeclareLocal(typeof(int));
		iLInjector.InsertAfterBranch(new CodeInstruction(OpCodes.Ldarg_1, (object)null), new CodeInstruction(OpCodes.Call, (object)typeof(PatchShipTeleporter).GetMethod("ReadTargetIndexAndSet", BindingFlags.Static | BindingFlags.NonPublic)), new CodeInstruction(OpCodes.Stloc, (object)localBuilder)).Find(ILMatcher.Opcode(OpCodes.Ret));
		if (!iLInjector.IsValid)
		{
			TwoRadar.Instance.Logger.LogError((object)("No return instruction was found in " + method.DeclaringType.Name + "." + method.Name + "()."));
			return instructions;
		}
		return iLInjector.Insert(new CodeInstruction(OpCodes.Call, (object)Reflection.m_StartOfRound_Instance), new CodeInstruction(OpCodes.Ldfld, (object)Reflection.f_StartOfRound_mapScreen), new CodeInstruction(OpCodes.Ldloc, (object)localBuilder), new CodeInstruction(OpCodes.Call, (object)typeof(TwoRadar).GetMethod("SetTargetIndex", BindingFlags.Static | BindingFlags.NonPublic))).ReleaseInstructions();
	}
}

using System;
using System.Reflection;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Collections.Generic;
using MonoMod.Utils;
using Unity.Netcode;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.Matty;

public static class NgoUtils
{
	private static readonly MethodInfo BeginSendClientRpc = AccessTools.Method(typeof(NetworkBehaviour), "__beginSendClientRpc", (Type[])null, (Type[])null);

	private static readonly MethodInfo BeginSendServerRpc = AccessTools.Method(typeof(NetworkBehaviour), "__beginSendServerRpc", (Type[])null, (Type[])null);

	private static readonly NetworkBehaviour.__RpcExecStage ClientRpcStage;

	private static readonly NetworkBehaviour.__RpcExecStage ServerRpcStage;

	public static bool IsRPCClientStage(this NetworkBehaviour self)
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		NetworkManager networkManager = self.NetworkManager;
		if ((Object)(object)networkManager == (Object)null || !networkManager.IsListening)
		{
			return false;
		}
		if (self.__rpc_exec_stage != ClientRpcStage || (!networkManager.IsClient && !networkManager.IsHost))
		{
			return false;
		}
		return true;
	}

	public static bool IsRPCServerStage(this NetworkBehaviour self)
	{
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		NetworkManager networkManager = self.NetworkManager;
		if ((Object)(object)networkManager == (Object)null || !networkManager.IsListening)
		{
			return false;
		}
		if (self.__rpc_exec_stage != ServerRpcStage || (!networkManager.IsServer && !networkManager.IsHost))
		{
			return false;
		}
		return true;
	}

	internal static bool TryGetRpcID(this MethodInfo methodInfo, out uint rpcID)
	{
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		Collection<Instruction> instructions = PatchManager.GetMethodPatcher((MethodBase)methodInfo).CopyOriginal().Definition.Body.Instructions;
		rpcID = 0u;
		for (int i = 0; i < instructions.Count; i++)
		{
			if (instructions[i].OpCode == OpCodes.Ldc_I4 && instructions[i - 1].OpCode == OpCodes.Ldarg_0)
			{
				rpcID = (uint)(int)instructions[i].Operand;
			}
			if (!(instructions[i].OpCode != OpCodes.Call))
			{
				object operand = instructions[i].Operand;
				MethodReference val = (MethodReference)((operand is MethodReference) ? operand : null);
				if (val != null && (Extensions.Is((MemberReference)(object)val, (MemberInfo)BeginSendClientRpc) || Extensions.Is((MemberReference)(object)val, (MemberInfo)BeginSendServerRpc)))
				{
					MattyFixes.Log.LogDebug((object)$"Rpc Id found for {methodInfo.Name}: {rpcID}U");
					return true;
				}
			}
		}
		MattyFixes.Log.LogFatal((object)("Cannot find Rpc ID for " + methodInfo.Name));
		return false;
	}

	static NgoUtils()
	{
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		string unityVersion = Application.unityVersion;
		NetworkBehaviour.__RpcExecStage clientRpcStage = ((!(unityVersion == "2022.3.9f1")) ? ((NetworkBehaviour.__RpcExecStage)1) : ((NetworkBehaviour.__RpcExecStage)2));
		ClientRpcStage = clientRpcStage;
		string unityVersion2 = Application.unityVersion;
		clientRpcStage = ((!(unityVersion2 == "2022.3.9f1")) ? ((NetworkBehaviour.__RpcExecStage)1) : ((NetworkBehaviour.__RpcExecStage)1));
		ServerRpcStage = clientRpcStage;
	}
}

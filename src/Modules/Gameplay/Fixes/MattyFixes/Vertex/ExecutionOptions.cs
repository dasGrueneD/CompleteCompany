using System;
using System.Collections.Generic;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.VertexLibrary;

public struct ExecutionOptions
{
	public Action<LogType, Func<string>> LogHandler { get; set; }

	public int CullingMask { get; set; }

	public ISet<Type>? FilteredComponents { get; set; }

	public Matrix4x4 OverrideMatrix { get; set; }

	public IVertexCache VertexCache { get; set; }

	public ExecutionOptions()
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		LogHandler = null;
		CullingMask = -1;
		FilteredComponents = new HashSet<Type>();
		OverrideMatrix = Matrix4x4.identity;
		VertexCache = VertexesExtensions.GlobalPartialCache;
	}
}

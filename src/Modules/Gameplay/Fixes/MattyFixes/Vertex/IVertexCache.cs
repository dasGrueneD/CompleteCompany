using System.Collections.Generic;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.VertexLibrary;

public interface IVertexCache
{
	bool IgnoreSkinnedRenders { get; }

	int CacheSize => Cache.Count;

	internal IDictionary<Mesh, Vector3[]> Cache { get; }

	Vector3[] this[Mesh mesh]
	{
		get
		{
			return Cache[mesh];
		}
		internal set
		{
			Cache[mesh] = value;
		}
	}

	bool ContainsKey(Mesh mesh)
	{
		return Cache.ContainsKey(mesh);
	}

	bool TryGetValue(Mesh mesh, out Vector3[] vertices)
	{
		return Cache.TryGetValue(mesh, out vertices);
	}

	IVertexCache AsPartial();

	IVertexCache AsFull();

	static IVertexCache CreateCache(bool partial)
	{
		if (partial)
		{
			return new PartialVertexCache();
		}
		return new FullVertexCache();
	}
}

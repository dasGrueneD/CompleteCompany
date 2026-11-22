using System.Collections.Generic;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.VertexLibrary;

internal class FullVertexCache : IVertexCache
{
	private IVertexCache? _complementaryCache;

	public bool IgnoreSkinnedRenders => false;

	public IDictionary<Mesh, Vector3[]> Cache { get; } = new Dictionary<Mesh, Vector3[]>();


	public FullVertexCache()
	{
	}

	public FullVertexCache(PartialVertexCache complementaryCache)
	{
		_complementaryCache = complementaryCache;
		Cache = complementaryCache.Cache;
	}

	public IVertexCache AsPartial()
	{
		if (_complementaryCache == null)
		{
			_complementaryCache = new PartialVertexCache(this);
		}
		return _complementaryCache;
	}

	public IVertexCache AsFull()
	{
		return this;
	}
}

using System.Collections.Generic;
using UnityEngine;

using Object = UnityEngine.Object;

namespace LethalFlow.Ext.VertexLibrary;

internal class PartialVertexCache : IVertexCache
{
	private IVertexCache? _complementaryCache;

	public bool IgnoreSkinnedRenders => true;

	public IDictionary<Mesh, Vector3[]> Cache { get; } = new Dictionary<Mesh, Vector3[]>();


	public PartialVertexCache()
	{
	}

	public PartialVertexCache(FullVertexCache complementaryCache)
	{
		_complementaryCache = complementaryCache;
		Cache = complementaryCache.Cache;
	}

	public IVertexCache AsPartial()
	{
		return this;
	}

	public IVertexCache AsFull()
	{
		if (_complementaryCache == null)
		{
			_complementaryCache = new FullVertexCache(this);
		}
		return _complementaryCache;
	}
}

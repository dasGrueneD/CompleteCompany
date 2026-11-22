// 0.36: Coroutinen auf dem Plugin-Objekt sterben beim ersten Szenenwechsel (LethalFlowPlugin.Instance wird zerstört).
// Eigenes unsichtbares Objekt, das alle Szenen überlebt. (0.82 aus SoundPack.cs herausgelöst.)

using UnityEngine;

namespace LethalFlow.Modules.Gameplay
{
    internal sealed class FlowRunner : MonoBehaviour
    {
        private static FlowRunner inst;
        internal static FlowRunner I
        {
            get
            {
                if (inst == null)
                {
                    var go = new GameObject("LethalFlowRunner") { hideFlags = HideFlags.HideAndDontSave };
                    DontDestroyOnLoad(go);
                    inst = go.AddComponent<FlowRunner>();
                }
                return inst;
            }
        }
    }
}

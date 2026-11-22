using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace LethalFlow.Modules.Ship.TwoRadar
{
    // LethalFlow: Zugriff auf private Felder (Original nutzte publizierte DLLs)
    internal static class P
    {
        private static readonly AccessTools.FieldRef<ManualCameraRenderer, Transform> headRef = AccessTools.FieldRefAccess<ManualCameraRenderer, Transform>("headMountedCamTarget");
        private static readonly AccessTools.FieldRef<ManualCameraRenderer, Coroutine> coroRef = AccessTools.FieldRefAccess<ManualCameraRenderer, Coroutine>("updateMapCameraCoroutine");
        private static readonly AccessTools.FieldRef<ShipTeleporter, float> coolRef = AccessTools.FieldRefAccess<ShipTeleporter, float>("cooldownTime");
        private static readonly System.Func<ManualCameraRenderer, int, bool, IEnumerator> upd =
            AccessTools.MethodDelegate<System.Func<ManualCameraRenderer, int, bool, IEnumerator>>(AccessTools.Method(typeof(ManualCameraRenderer), "updateMapTarget"));
        internal static Transform HeadTarget(ManualCameraRenderer m) => headRef(m);
        internal static ref Coroutine Coro(ManualCameraRenderer m) => ref coroRef(m);
        internal static float Cooldown(ShipTeleporter t) => coolRef(t);
        internal static IEnumerator UpdateTarget(ManualCameraRenderer m, int idx, bool rpc) => upd(m, idx, rpc);
    }
}

// Winterlook: Schnee an den Schuhen. Die ersten 10 Schritte im Gebäude hinterlassen weiße Abdrücke, die wegschmelzen.
using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay.Green;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Winter
{
    internal static class SnowSteps
    {
        private const int PerEntry = 10;
        private const float Life = 40f, Melt = 12f;
        private static readonly Dictionary<ulong, int> left = new Dictionary<ulong, int>();
        private static readonly Dictionary<ulong, float> last = new Dictionary<ulong, float>();
        private static readonly List<(GameObject go, Material mat, float born)> prints = new List<(GameObject, Material, float)>();
        private static readonly Material[] mats = new Material[2];   // links, rechts
        private static int mask;

        internal static void OnFootstep(PlayerControllerB __instance)
        {
            try { Step(__instance); }
            catch (Exception e) { LethalFlowPlugin.Log.LogDebug("Winterlook Fußstapfen: " + e.Message); }
        }

        private static void Step(PlayerControllerB p)
        {
            if (p == null || !p.isPlayerControlled || !WinterLook.Running || !WinterLook.steps.Value) return;
            ulong id = p.playerClientId;
            if (!p.isInsideFactory) { if (!p.isInHangarShipRoom) left[id] = PerEntry; return; }
            if (!left.TryGetValue(id, out int n) || n <= 0) return;
            if (last.TryGetValue(id, out var t) && Time.time - t < 0.12f) return;   // doppelte Aufrufe pro Schritt
            last[id] = Time.time;
            int side = n & 1;
            var mat = Mat(side);
            if (mat == null) return;
            if (mask == 0) mask = LayerMask.GetMask("Room", "Railing", "Default");
            var tr = p.transform;
            if (!Physics.Raycast(tr.position + tr.right * (side == 0 ? -0.2f : 0.2f) + Vector3.up * 0.3f, Vector3.down, out var hit, 2f, mask, QueryTriggerInteraction.Ignore)) return;
            if (GreenBuilding.InLift(tr.position) || GreenBuilding.InLift(hit.point + Vector3.up * 0.1f)) return;   // blieben beim Fahren in der Luft stehen
            left[id] = n - 1;

            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            go.name = "LFSchneeSpur";
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(hit.point + hit.normal * 0.004f, Quaternion.LookRotation(-tr.forward, hit.normal));
            go.transform.localScale = Vector3.one / 15f;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.material = mat;
            prints.Add((go, r.material, Time.time));
        }

        private static Material Mat(int side)
        {
            if (mats[side] != null) return mats[side];
            // Form der Leuchtspuren, aber weiß (die Vorlage ist schwarz) und unabhängig vom Modul Leuchtspuren
            var tex = WinterAssets.Png(System.IO.Path.Combine("..", "glowsteps", side == 0 ? "LMedium.png" : "RMedium.png"), FilterMode.Bilinear);
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(238, 243, 250, px[i].a);
            tex.SetPixels32(px); tex.Apply(true);
            return mats[side] = WinterAssets.Cutout(StartOfRound.Instance, tex);
        }

        internal static void Tick(bool run)
        {
            for (int i = prints.Count - 1; i >= 0; i--)
            {
                var (go, mat, born) = prints[i];
                float age = Time.time - born;
                if (go != null && run && age < Life)
                {
                    // Schmelzen: der Ausschnitt wird enger, bis nichts mehr übrig ist
                    if (age > Life - Melt) mat.SetFloat("_AlphaCutoff", Mathf.Lerp(0.5f, 1f, (age - (Life - Melt)) / Melt));
                    continue;
                }
                if (go != null) Object.Destroy(go);
                Object.Destroy(mat);
                prints.RemoveAt(i);
            }
            if (!run) left.Clear();
        }
    }
}

// Leiche einer früheren Crew (0.21.0). Ersetzt BodyGrabbableObject, BodySuitBehaviour und BodyMovementBehaviour aus Remnants.
// Aussehen = Anzug + Cosmetics-Seed. Der Host wählt es, Clients fragen beim Erscheinen nach (LethalFlow-Nachrichten statt eigener RPCs).
// Gespeichert wird beides in einer Zahl: Anzug-Index (untere 12 Bit) + Seed (obere Bits). Alte Remnants-Spielstände (nur Anzug) gehen weiter.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Remnants
{
    public class RemnantBody : GrabbableObject
    {
        internal static readonly List<RemnantBody> All = new List<RemnantBody>();
        internal enum BodyKind { Default, Coil, Webbed, HeadBurst }

        private int suit = -1, seed;
        private bool looked, settled;
        private float settleAt;
        private Rigidbody[] bodies;

        internal BodyKind Kind
        {
            get
            {
                string n = gameObject.name;
                if (n.StartsWith("WebbedBody")) return BodyKind.Webbed;
                if (n.StartsWith("CoilHeadBody")) return BodyKind.Coil;
                if (n.StartsWith("HeadBurstBody")) return BodyKind.HeadBurst;
                return BodyKind.Default;
            }
        }

        internal int Seed => seed;

        // ---------- wie BodyGrabbableObject.Start im Original ----------
        public override void Start()
        {
            propColliders = gameObject.GetComponentsInChildren<Collider>();
            originalScale = transform.localScale;
            if (itemProperties.isScrap && RoundManager.Instance != null && RoundManager.Instance.mapPropsContainer != null)
                radarIcon = Object.Instantiate(StartOfRound.Instance.itemRadarIconPrefab, RoundManager.Instance.mapPropsContainer.transform).transform;
            if (itemProperties.itemSpawnsOnGround)
            {
                startFallingPosition = transform.position;
                if (transform.parent != null) startFallingPosition = transform.parent.InverseTransformPoint(startFallingPosition);
                FallToGround(false, false, default(Vector3));
            }
            else
            {
                fallTime = 1f;
                hasHitGround = true;
                reachedFloorTarget = true;
                targetFloorPosition = transform.localPosition;
            }
            foreach (var r in gameObject.GetComponentsInChildren<MeshRenderer>()) r.renderingLayerMask = 1u;
            foreach (var r in gameObject.GetComponentsInChildren<SkinnedMeshRenderer>()) r.renderingLayerMask = 1u;
            EnablePhysics(true);

            // eigene Korrektur: ruhiger ablegen (kein Herumschleudern beim Einrasten in den Boden)
            bodies = GetComponentsInChildren<Rigidbody>().Where(b => b.gameObject.name != "ScanNode").ToArray();
            foreach (var b in bodies) { b.maxDepenetrationVelocity = 0.5f; b.velocity = Vector3.zero; b.angularVelocity = Vector3.zero; }
            settleAt = Time.time + 1.2f;

            All.Add(this);
            var nm = NetworkManager.Singleton;
            if (looked) ApplyLook();
            else if (nm != null && !nm.IsServer) Messages.SendToHost("rem.lookreq", 16, w => w.WriteValueSafe(NetworkObjectId));
        }

        public override void Update()
        {
            base.Update();
            if (!settled && bodies != null && Time.time >= settleAt)
            {
                settled = true;
                foreach (var b in bodies) if (b != null) b.isKinematic = true;
            }
        }

        public override void OnDestroy()
        {
            All.Remove(this);
            base.OnDestroy();
        }

        // ---------- Speichern ----------
        public override int GetItemDataToSave() => Mathf.Max(0, suit) | (seed << 12);

        public override void LoadItemSaveData(int saveData)
        {
            SetLook(saveData & 0xFFF, (saveData >> 12) & 0x7FFFF);
        }

        // ---------- Aussehen ----------
        internal void HostPickLook(System.Random rnd)
        {
            var list = StartOfRound.Instance.unlockablesList.unlockables;
            var suits = new List<int>();
            for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].suitMaterial != null) suits.Add(i);
            int pick = suits.Count > 0 ? suits[rnd.Next(suits.Count)] : 0;
            if (rnd.Next(100) < Remnants.CfgFavChance.Value)
            {
                var favs = Remnants.CfgFavSuits.Value.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                var favIdx = suits.Where(i => favs.Any(f => string.Equals(list[i].unlockableName, f, StringComparison.OrdinalIgnoreCase))).ToList();
                if (favIdx.Count > 0) pick = favIdx[rnd.Next(favIdx.Count)];
            }
            int s2 = Remnants.CfgCosmetics.Value > 0 ? rnd.Next(1, 0x7FFFF) : 0;
            SetLook(pick, s2);
            Messages.SendToClients("rem.look", 32, w => { w.WriteValueSafe(NetworkObjectId); w.WriteValueSafe(suit); w.WriteValueSafe(seed); });
        }

        private void SetLook(int s, int cosmeticSeed)
        {
            suit = s;
            seed = cosmeticSeed;
            looked = true;
            if (All.Contains(this)) ApplyLook();
        }

        private bool applied;
        private void ApplyLook()
        {
            if (applied) return;
            applied = true;
            var kind = Kind;
            if (kind == BodyKind.Webbed) return; // eingesponnen: eigenes Material, nichts zu sehen
            try
            {
                var list = StartOfRound.Instance.unlockablesList.unlockables;
                var mat = suit >= 0 && suit < list.Count ? list[suit].suitMaterial : null;
                var smr = GetComponentInChildren<SkinnedMeshRenderer>();
                if (mat != null && smr != null)
                {
                    var mats = smr.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    smr.sharedMaterials = mats;
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Fundstücke: Anzug der Leiche nicht gesetzt: " + e.Message); }
            if (seed != 0 && Remnants.CfgCosmetics.Value > 0)
                BodyCosmetics.Apply(transform, seed, Remnants.CfgCosmetics.Value, kind == BodyKind.HeadBurst);
        }

        // ---------- Netz ----------
        internal static void InstallNet()
        {
            Messages.On("rem.look", r =>
            {
                r.ReadValueSafe(out ulong id);
                r.ReadValueSafe(out int s);
                r.ReadValueSafe(out int sd);
                Find(id)?.SetLook(s, sd);
            });
            Messages.OnHost("rem.lookreq", (sender, r) =>
            {
                r.ReadValueSafe(out ulong id);
                var b = Find(id);
                if (b == null || !b.looked) return;
                Messages.SendToClient(sender, "rem.look", 32, w => { w.WriteValueSafe(id); w.WriteValueSafe(b.suit); w.WriteValueSafe(b.seed); });
            });
            Messages.OnReset += () => All.Clear();
        }

        private static RemnantBody Find(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            return nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var no) && no != null ? no.GetComponent<RemnantBody>() : null;
        }
    }

    // MoreCompany-Cosmetics an Leichen. Eigene Klasse, damit ohne MoreCompany nichts davon geladen wird.
    internal static class BodyCosmetics
    {
        private static bool? available;
        private static bool Available => available ?? (available = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("me.swipez.melonloader.morecompany")).Value;

        internal static void Apply(Transform root, int seed, int max, bool detachedHead)
        {
            if (!Available) return;
            try { Impl(root, seed, max, detachedHead); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Fundstücke: Cosmetics an der Leiche fehlgeschlagen: " + e.Message); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Impl(Transform root, int seed, int max, bool detachedHead)
        {
            var all = MoreCompany.Cosmetics.CosmeticRegistry.cosmeticInstances;
            if (all == null || all.Count == 0) return;
            var keys = all.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var rnd = new System.Random(seed);
            int want = rnd.Next(1, max + 1);
            var app = root.GetComponent<MoreCompany.Cosmetics.CosmeticApplication>() ?? root.gameObject.AddComponent<MoreCompany.Cosmetics.CosmeticApplication>();
            app.parentType = MoreCompany.Cosmetics.ParentType.DeadBody;
            app.detachedHead = detachedHead;
            app.ClearCosmetics();
            var usedTypes = new HashSet<MoreCompany.Cosmetics.CosmeticType>();
            for (int tries = 0; tries < 20 && usedTypes.Count < want; tries++)
            {
                var id = keys[rnd.Next(keys.Count)];
                var type = all[id].cosmeticType;
                if (usedTypes.Contains(type) || (detachedHead && type == MoreCompany.Cosmetics.CosmeticType.HAT)) continue;
                if (app.ApplyCosmetic(id, false)) usedTypes.Add(type);
            }
            foreach (var c in app.spawnedCosmetics) if (c != null) c.transform.localScale *= 0.38f;
            app.UpdateAllCosmeticVisibilities();
        }
    }
}

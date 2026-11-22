using LethalFlow.Modules;
// Sturmgewehr-Item (Skript im Bundle zeigt hierher: LethalFlow.dll / LethalFlow.Ext.Piggy / M4Item).
// Logik aus Piggys Variety Mod 1.4.2 übernommen, RPCs durch LethalFlow-Nachrichten ersetzt (Gameplay/Rifle/Rifle.cs).
// Feldnamen müssen zum Bundle passen (gunShootSFX ist dort ein Array, revolverAmmos ein Überbleibsel).

using System.Collections;
using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay;
using UnityEngine;

namespace LethalFlow.Ext.Piggy
{
    public class M4Item : GrabbableObject
    {
        public int gunCompatibleAmmoID = 485;
        public bool isReloading, isInspecting, cantFire, isFiring;
        public int ammosLoaded;
        public Animator gunAnimator;
        public AudioSource gunAudio, gunShootAudio, gunBulletsRicochetAudio;
        public AudioClip[] gunShootSFX;
        public AudioClip gunReloadSFX, gunInspectSFX, noAmmoSFX;
        public ParticleSystem gunShootParticle;
        public Transform gunRayPoint;
        public List<GrabbableObject> revolverAmmos = new List<GrabbableObject>();

        private int ammoSlotToUse = -1;
        private PlayerControllerB previousPlayerHeldBy;
        private RaycastHit[] enemyColliders, playerColliders;
        private EnemyAI heldByEnemy;
        private static readonly Dictionary<ulong, M4Item> all = new Dictionary<ulong, M4Item>();

        private AudioClip ShotClip => gunShootSFX != null && gunShootSFX.Length > 0 && gunShootSFX[0] != null ? gunShootSFX[0] : Rifle.FireClip;
        private bool Mine => playerHeldBy != null && playerHeldBy == GameNetworkManager.Instance.localPlayerController;

        public override void Start()
        {
            base.Start();
            all[NetworkObjectId] = this;
        }

        public override void OnDestroy()
        {
            all.Remove(NetworkObjectId);
            if (isHeld && playerHeldBy != null) Rifle.SwapAnim(playerHeldBy, false);
            base.OnDestroy();
        }

        public override int GetItemDataToSave() { base.GetItemDataToSave(); return ammosLoaded; }
        public override void LoadItemSaveData(int saveData) { base.LoadItemSaveData(saveData); ammosLoaded = saveData; }

        public override void Update()
        {
            base.Update();
            if (!Mine) return;
            if (!isInspecting && isFiring && !isReloading && !cantFire && Time.time >= nextShot && ammosLoaded > 0) ShootGunAndSync();
            if (Rifle.ReloadKey != null && Rifle.ReloadKey.triggered && !isReloading && ammosLoaded < 30 && !playerHeldBy.isTypingChat && !playerHeldBy.inTerminalMenu)
                StartReloadGunAndSync();
        }

        private void Body(string trigger, string vanillaBool = null, bool on = true)
        {
            if (playerHeldBy == null) return;
            try
            {
                if (Rifle.OwnAnim) { if (on) playerHeldBy.playerBodyAnimator.SetTrigger(trigger); }
                else if (vanillaBool != null) playerHeldBy.playerBodyAnimator.SetBool(vanillaBool, on);
                else if (on && trigger == "ShootM4") playerHeldBy.playerBodyAnimator.SetTrigger("ShootShotgun");
            }
            catch { }
        }

        public override void GrabItem()
        {
            Rifle.SwapAnim(playerHeldBy, true);
            base.GrabItem();
        }

        public override void EquipItem()
        {
            Rifle.SwapAnim(playerHeldBy, true);
            base.EquipItem();
            Skinned(true);
            previousPlayerHeldBy = playerHeldBy;
            if (previousPlayerHeldBy != null) previousPlayerHeldBy.equippedUsableItemQE = true;
            SetAmmoControlTip(false);
        }

        public override void GrabItemFromEnemy(EnemyAI enemy) { base.GrabItemFromEnemy(enemy); heldByEnemy = enemy; }
        public override void DiscardItemFromEnemy() { base.DiscardItemFromEnemy(); heldByEnemy = null; }

        public override void ItemActivate(bool used, bool buttonDown = true)
        {
            isFiring = buttonDown;
            if (buttonDown && !isInspecting && !isReloading && !cantFire && ammosLoaded <= 0 && gunAudio != null) gunAudio.PlayOneShot(noAmmoSFX);
        }

        private void ShootGunAndSync()
        {
            var cam = GameNetworkManager.Instance.localPlayerController.gameplayCamera.transform;
            Vector3 pos = cam.position - cam.up * 0.45f, fwd = cam.forward;
            ShootGun(pos, fwd);
            Rifle.Send("m4.shoot", NetworkObjectId, (int)playerHeldBy.playerClientId, pos, fwd);
        }

        // 0.58: Feuerpause per Zeitstempel statt einer neuen Coroutine pro Schuss (weniger Müll für den GC)
        private float nextShot;

        internal void ShootGun(Vector3 gunPosition, Vector3 gunForward)
        {
            if (playerHeldBy == null) return;
            if (Mine) SetAmmoControlTip(false);
            Rifle.HitClinging(playerHeldBy, 2);
            nextShot = Time.time + 0.07f;
            Body("ShootM4");
            if (gunAnimator != null) gunAnimator.SetTrigger("Fire");
            var clip = ShotClip;
            if (gunShootAudio != null && clip != null) { gunShootAudio.PlayOneShot(clip); WalkieTalkie.TransmitOneShotAudio(gunShootAudio, clip); }
            if (gunShootParticle != null) gunShootParticle.Play(true);
            ammosLoaded = Mathf.Clamp(ammosLoaded - 1, 0, 30);
            Rifle.Noise(playerHeldBy.transform.position, 25f, 0.8f);

            var local = GameNetworkManager.Instance.localPlayerController;
            if (local == null) return;
            if (gunRayPoint != null && Vector3.Distance(local.transform.position, gunRayPoint.position) < 12f) HUDManager.Instance.ShakeCamera(ScreenShakeType.Small);

            var camT = playerHeldBy.gameplayCamera.transform;
            var ray = new Ray(camT.position, camT.forward);
            if (gunBulletsRicochetAudio != null && Physics.Raycast(ray, out var hitInfo, Rifle.Range, StartOfRound.Instance.collidersAndRoomMaskAndDefault))
            {
                gunBulletsRicochetAudio.transform.position = ray.GetPoint(hitInfo.distance - 0.5f);
                gunBulletsRicochetAudio.Play();
            }
            if (playerHeldBy == local)
            {
                if (enemyColliders == null) enemyColliders = new RaycastHit[35];
                int n = Physics.SphereCastNonAlloc(ray, 0.25f, enemyColliders, Rifle.Range, 524288, QueryTriggerInteraction.Collide);
                var done = Rifle.HitOnce; done.Clear();
                for (int k = 0; k < n; k++)
                {
                    var det = enemyColliders[k].transform.GetComponent<EnemyAICollisionDetect>();
                    if (det == null || det.mainScript == null || det.mainScript == heldByEnemy || !done.Add(det.mainScript)) continue;
                    if (enemyColliders[k].distance == 0f) continue;
                    if (Physics.Linecast(camT.position, enemyColliders[k].point, out _, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) continue;
                    if (enemyColliders[k].transform.TryGetComponent<IHittable>(out var h)) h.Hit(Mathf.Max(1, Mathf.RoundToInt(Rifle.MonsterDamage * LethalFlow.Modules.Skills.WeaponSkills.Mult("NEU-7"))), camT.forward, playerHeldBy, true);   // 0.69 Das ist ne Knarre!
                }
            }
            // Spieler: DamagePlayer wirkt nur beim Besitzer, deshalb rechnet jeder PC für sich selbst
            // (0.58: der Schütze selbst und Tote brauchen den Cast nicht)
            if (local == playerHeldBy || local.isPlayerDead) return;
            if (playerColliders == null) playerColliders = new RaycastHit[10];
            int m = Physics.SphereCastNonAlloc(ray, 0.3f, playerColliders, Rifle.Range, StartOfRound.Instance.collidersRoomMaskDefaultAndPlayers, QueryTriggerInteraction.Collide);
            for (int l = 0; l < m; l++)
            {
                var p = playerColliders[l].transform.GetComponent<PlayerControllerB>();
                if (p == null || p == playerHeldBy || p != local) continue;
                if (Physics.Linecast(camT.position, playerColliders[l].point, out _, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) continue;
                float d = Vector3.Distance(camT.position, playerColliders[l].point);
                int max = Rifle.PlayerDamage;
                int dmg = d < 10f ? max : d < 25f ? max - max / 3 : max / 3;
                p.DamagePlayer(dmg, true, true, CauseOfDeath.Gunshots, 0, false, camT.forward * 30f);
            }
        }

        public override void ItemInteractLeftRight(bool right)
        {
            base.ItemInteractLeftRight(right);
            if (playerHeldBy != null && !right) StartCheckMagazine();
        }

        private void StartReloadGunAndSync()
        {
            if ((Rifle.Infinite || FindAmmo()) && !isReloading)
            {
                StartCoroutine(ReloadGunAnimation());
                Rifle.Send("m4.reload", NetworkObjectId, (int)playerHeldBy.playerClientId, Vector3.zero, Vector3.zero);
            }
            else if (gunAudio != null) gunAudio.PlayOneShot(noAmmoSFX);
        }

        private void StartCheckMagazine()
        {
            if (!isInspecting) StartCoroutine(CheckAmmoGunAnimation());
            else if (gunAudio != null) gunAudio.PlayOneShot(noAmmoSFX);
        }

        private IEnumerator CheckAmmoGunAnimation()
        {
            isInspecting = true;
            Body("InspectM4");
            if (gunAudio != null && gunInspectSFX != null)
            {
                gunAudio.PlayOneShot(gunInspectSFX);
                if (Mine) WalkieTalkie.TransmitOneShotAudio(gunAudio, gunInspectSFX);
            }
            yield return new WaitForSeconds(1f);
            SetAmmoControlTip(true);
            yield return new WaitForSeconds(1f);
            isInspecting = false;
        }

        private void SetAmmoControlTip(bool isChecking)
        {
            if (!IsOwner || !Mine) return;
            string q = L.T("Munition prüfen : [Q]", "Check ammo : [Q]");
            string s = !isChecking ? q + " [??]"
                : ammosLoaded >= 30 ? q + " [voll]"
                : ammosLoaded >= 20 ? q + " [<30]"
                : ammosLoaded >= 10 ? q + " [<20]"
                : ammosLoaded >= 1 ? q + " [<10]" : q + " [leer]";
            HUDManager.Instance.ChangeControlTip(3, s);
            HUDManager.Instance.ChangeControlTip(2, L.T("Nachladen : [R]", "Reload : [R]"));
        }

        internal IEnumerator ReloadGunAnimation()
        {
            isReloading = true;
            var holder = playerHeldBy;
            Body("ReloadM4", "ReloadShotgun", true);
            if (gunAnimator != null) gunAnimator.SetTrigger("Reloading");
            if (gunAudio != null && gunReloadSFX != null)
            {
                gunAudio.PlayOneShot(gunReloadSFX);
                if (Mine) WalkieTalkie.TransmitOneShotAudio(gunAudio, gunReloadSFX);
            }
            yield return new WaitForSeconds(2f);
            if (!Rifle.OwnAnim) try { if (holder != null) holder.playerBodyAnimator.SetBool("ReloadShotgun", false); } catch { }
            if (isReloading)
            {
                if (Mine && !Rifle.Infinite && ammoSlotToUse >= 0) playerHeldBy.DestroyItemInSlotAndSync(ammoSlotToUse);
                ammoSlotToUse = -1;
                ammosLoaded = 30;
                SetAmmoControlTip(true);
            }
            yield return new WaitForSeconds(0.55f);
            isReloading = false;
        }

        private bool FindAmmo()
        {
            for (int i = 0; i < playerHeldBy.ItemSlots.Length; i++)
                if (playerHeldBy.ItemSlots[i] is GunAmmo a && a.ammoType == gunCompatibleAmmoID) { ammoSlotToUse = i; return true; }
            return false;
        }

        public override void PocketItem() { Rifle.SwapAnim(playerHeldBy, false); base.PocketItem(); StopUsingGun(); Skinned(false); }

        // 0.46.2: Vanilla EnableItemMeshes blendet nur MeshRenderer aus; das M4-Modell ist animiert (SkinnedMeshRenderer)
        private void Skinned(bool on)
        {
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.enabled = on;
        }
        public override void DiscardItem() { Rifle.SwapAnim(playerHeldBy, false); base.DiscardItem(); StopUsingGun(); Skinned(true); }

        private void StopUsingGun()
        {
            isFiring = false;
            if (previousPlayerHeldBy != null)
            {
                previousPlayerHeldBy.equippedUsableItemQE = false;
                Rifle.SwapAnim(previousPlayerHeldBy, false);
                if (Rifle.OwnAnim) try { previousPlayerHeldBy.playerBodyAnimator.SetTrigger("SwitchHoldAnimation"); } catch { }
                try { previousPlayerHeldBy.playerBodyAnimator.SetBool("ReloadShotgun", false); } catch { }
            }
            if (gunAudio != null) gunAudio.Stop();
            isReloading = false;
            isInspecting = false;
            if (gunAnimator != null) gunAnimator.SetTrigger("Reset");
        }
    }
}

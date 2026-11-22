using LethalFlow.Modules;
// Revolver (0.47), Skript im Bundle zeigt hierher: LethalFlow.dll / LethalFlow.Ext.Piggy / RevolverItem.
// Logik aus Piggys Variety Mod 1.4.2; RPCs durch LethalFlow-Nachrichten ersetzt (rev.shoot/open/load über Rifle.cs).
// Neu gegenüber dem Original: Schüsse hören und sehen jetzt auch die anderen (im Original lief ShootGun nur lokal).

using System.Collections;
using System.Collections.Generic;
using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay;
using UnityEngine;

namespace LethalFlow.Ext.Piggy
{
    public class RevolverItem : GrabbableObject
    {
        public int gunCompatibleAmmoID = 500;
        public bool isReloading, cantFire, isCylinderMoving;
        public Transform cylinderTransform;
        public int ammosLoaded;
        public Animator gunAnimator;
        public AudioSource gunAudio, gunShootAudio, gunBulletsRicochetAudio;
        public List<AudioClip> gunShootSFX = new List<AudioClip>();
        public AudioClip gunReloadSFX, cylinderOpenSFX, cylinderCloseSFX, gunReloadFinishSFX, noAmmoSFX, gunSafetySFX, switchSafetyOnSFX, switchSafetyOffSFX;
        public ParticleSystem gunShootParticle;
        public Transform revolverRayPoint;
        public List<MeshRenderer> revolverAmmos = new List<MeshRenderer>();
        public MeshRenderer revolverAmmoInHand;
        public Transform revolverAmmoInHandTransform;

        private int ammoSlotToUse = -1;
        private PlayerControllerB previousPlayerHeldBy;
        private RaycastHit[] enemyColliders, playerColliders;
        private EnemyAI heldByEnemy;

        private bool Mine => playerHeldBy != null && playerHeldBy == GameNetworkManager.Instance.localPlayerController;
        private int Shooter => playerHeldBy != null ? (int)playerHeldBy.playerClientId : -1;

        public override int GetItemDataToSave() { base.GetItemDataToSave(); return ammosLoaded; }
        public override void LoadItemSaveData(int saveData) { base.LoadItemSaveData(saveData); ammosLoaded = saveData; }

        public override void Update()
        {
            base.Update();
            if (isReloading || cylinderTransform == null) return;
            var target = ammosLoaded >= 6 ? Quaternion.identity : Quaternion.Euler(0f, 60f * ammosLoaded, 0f);
            cylinderTransform.localRotation = ammosLoaded >= 6 ? target : Quaternion.Lerp(cylinderTransform.localRotation, target, Time.deltaTime * 25f);
        }

        private void ShowAmmo()
        {
            for (int i = 0; i < revolverAmmos.Count; i++) if (revolverAmmos[i] != null) revolverAmmos[i].enabled = i < ammosLoaded;
        }

        public override void EquipItem()
        {
            Rifle.SwapAnim(playerHeldBy, true, true);
            base.EquipItem();
            if (playerHeldBy != null) try { playerHeldBy.playerBodyAnimator.SetBool("ReloadRevolver", false); } catch { }
            if (gunAnimator != null) gunAnimator.SetBool("Reloading", false);
            if (revolverAmmoInHand != null) revolverAmmoInHand.enabled = false;
            previousPlayerHeldBy = playerHeldBy;
            if (previousPlayerHeldBy != null) previousPlayerHeldBy.equippedUsableItemQE = true;
            isCylinderMoving = false;
            ShowAmmo();
        }

        public override void GrabItem() { Rifle.SwapAnim(playerHeldBy, true, true); base.GrabItem(); }
        public override void GrabItemFromEnemy(EnemyAI enemy) { base.GrabItemFromEnemy(enemy); heldByEnemy = enemy; }
        public override void DiscardItemFromEnemy() { base.DiscardItemFromEnemy(); heldByEnemy = null; }

        public override void ItemActivate(bool used, bool buttonDown = true)
        {
            base.ItemActivate(used, buttonDown);
            if (isReloading || cantFire || (gunAnimator != null && gunAnimator.GetBool("Reloading"))) return;
            if (ammosLoaded > 0)
            {
                var cam = playerHeldBy.gameplayCamera.transform;
                Vector3 pos = cam.position - cam.up * 0.45f, fwd = cam.forward;
                ShootGun(pos, fwd);
                Rifle.Send("rev.shoot", NetworkObjectId, Shooter, pos, fwd);
            }
            else
            {
                StartCoroutine(FireDelay());
                if (gunAnimator != null) gunAnimator.SetTrigger("Fire");
                if (gunAudio != null) gunAudio.PlayOneShot(noAmmoSFX);
            }
        }

        internal void Remote(string kind, Vector3 pos, Vector3 fwd)
        {
            if (kind == "rev.shoot") ShootGun(pos, fwd);
            else if (kind == "rev.open") OpenOrClose();
            else if (kind == "rev.load") StartCoroutine(ReloadGunAnimation());
        }

        private AudioClip[] shootClips;
        private IEnumerator FireDelay() { cantFire = true; yield return new WaitForSeconds(0.2f); cantFire = false; }

        internal void ShootGun(Vector3 pos, Vector3 fwd)
        {
            if (playerHeldBy == null) return;
            Rifle.HitClinging(playerHeldBy, 5);
            StartCoroutine(FireDelay());
            try { playerHeldBy.playerBodyAnimator.SetTrigger("ShootRevolver"); } catch { }
            if (gunAnimator != null) gunAnimator.SetTrigger("Fire");
            if (gunShootAudio != null && gunShootSFX != null && gunShootSFX.Count > 0)
            {
                if (shootClips == null || shootClips.Length != gunShootSFX.Count) shootClips = gunShootSFX.ToArray();
                RoundManager.PlayRandomClip(gunShootAudio, shootClips, true, 1f, 1840);
                WalkieTalkie.TransmitOneShotAudio(gunShootAudio, gunShootSFX[0]);
            }
            if (gunShootParticle != null) gunShootParticle.Play(true);
            ammosLoaded = Mathf.Clamp(ammosLoaded - 1, 0, 6);
            ShowAmmo();
            Rifle.Noise(playerHeldBy.transform.position, 30f, 0.9f);

            var local = GameNetworkManager.Instance.localPlayerController;
            if (local == null) return;
            if (revolverRayPoint != null)
            {
                float near = Vector3.Distance(local.transform.position, revolverRayPoint.position);
                float ring = 0f;
                if (near < 5f) { ring = 0.25f; HUDManager.Instance.ShakeCamera(ScreenShakeType.Big); }
                else if (near < 15f) { ring = 0.15f; HUDManager.Instance.ShakeCamera(ScreenShakeType.Small); }
                if (ring > 0f && SoundManager.Instance.timeSinceEarsStartedRinging > 16f) StartCoroutine(Ears(ring));
            }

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
                    if (det == null || det.mainScript == null || det.mainScript == heldByEnemy || !done.Add(det.mainScript) || enemyColliders[k].distance == 0f) continue;
                    if (Physics.Linecast(camT.position, enemyColliders[k].point, out _, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) continue;
                    if (!enemyColliders[k].transform.TryGetComponent<IHittable>(out var h)) continue;
                    float d = Vector3.Distance(camT.position, enemyColliders[k].point);
                    int max = Mathf.Max(1, Mathf.RoundToInt(Rifle.RevMonsterDamage * LethalFlow.Modules.Skills.WeaponSkills.Mult("NEU-4")));   // 0.69 Schießeisen
                    int force = d < 3f ? max : d < 12f ? max / 2 : d < 26f ? max / 3 : max / 4;
                    h.Hit(Mathf.Max(1, force), camT.forward, playerHeldBy, true);
                }
            }
            if (local == playerHeldBy || local.isPlayerDead) return; // 0.58: Schütze/Tote brauchen den Spieler-Cast nicht
            if (playerColliders == null) playerColliders = new RaycastHit[10];
            int m = Physics.SphereCastNonAlloc(ray, 0.3f, playerColliders, Rifle.Range, StartOfRound.Instance.collidersRoomMaskDefaultAndPlayers, QueryTriggerInteraction.Collide);
            for (int l = 0; l < m; l++)
            {
                var p = playerColliders[l].transform.GetComponent<PlayerControllerB>();
                if (p == null || p == playerHeldBy || p != local) continue;
                if (Physics.Linecast(camT.position, playerColliders[l].point, out _, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore)) continue;
                float d = Vector3.Distance(camT.position, playerColliders[l].point);
                int max = Rifle.RevPlayerDamage;
                int dmg = d < 10f ? max : d < 25f ? max - max / 3 : max / 3;
                p.DamagePlayer(dmg, true, true, CauseOfDeath.Gunshots, 0, false, camT.forward * 30f);
            }
        }

        private IEnumerator Ears(float s) { yield return new WaitForSeconds(0.25f); SoundManager.Instance.earsRingingTimer = s; }

        public override void ItemInteractLeftRight(bool right)
        {
            base.ItemInteractLeftRight(right);
            ShowAmmo();
            if (playerHeldBy == null) return;
            if (!right)
            {
                if (isCylinderMoving || isReloading) { if (gunAudio != null) gunAudio.PlayOneShot(noAmmoSFX); return; }
                OpenOrClose();
                Rifle.Send("rev.open", NetworkObjectId, Shooter, Vector3.zero, Vector3.zero);
            }
            else if (!isCylinderMoving && !isReloading && ammosLoaded < 6 && gunAnimator != null && gunAnimator.GetBool("Reloading"))
            {
                if (Rifle.Infinite || FindAmmo())
                {
                    StartCoroutine(ReloadGunAnimation());
                    Rifle.Send("rev.load", NetworkObjectId, Shooter, Vector3.zero, Vector3.zero);
                }
                else if (gunAudio != null) gunAudio.PlayOneShot(noAmmoSFX);
            }
        }

        public override void SetControlTipsForItem()
        {
            var tips = (string[])itemProperties.toolTips.Clone();
            if (tips.Length > 2 && playerHeldBy != null)
                tips[2] = playerHeldBy.playerBodyAnimator.GetBool("ReloadRevolver") ? L.T("Trommel schließen : [Q]", "Close cylinder : [Q]") : L.T("Trommel öffnen : [Q]", "Open cylinder : [Q]");
            HUDManager.Instance.ChangeControlTipMultiple(tips, true, itemProperties);
        }

        private void OpenOrClose()
        {
            if (isCylinderMoving || isReloading || playerHeldBy == null) return;
            StartCoroutine(MoveCylinder());
        }

        private IEnumerator MoveCylinder()
        {
            isCylinderMoving = true;
            ShowAmmo();
            bool open = false;
            try
            {
                open = !playerHeldBy.playerBodyAnimator.GetBool("ReloadRevolver");
                playerHeldBy.playerBodyAnimator.SetBool("ReloadRevolver", open);
            }
            catch { }
            if (gunAnimator != null) gunAnimator.SetBool("Reloading", open);
            if (gunAudio != null)
            {
                var clip = open ? cylinderOpenSFX : cylinderCloseSFX;
                gunAudio.PlayOneShot(clip);
                if (!Mine) WalkieTalkie.TransmitOneShotAudio(gunAudio, clip);
            }
            if (Mine) SetControlTipsForItem();
            yield return new WaitForSeconds(0.45f);
            isCylinderMoving = false;
        }

        internal IEnumerator ReloadGunAnimation()
        {
            if (playerHeldBy == null || (isCylinderMoving && gunAnimator != null && !gunAnimator.GetBool("Reloading"))) yield break;
            yield return new WaitForSeconds(0.05f);
            var holder = playerHeldBy;
            if (holder == null) yield break;
            try { holder.playerBodyAnimator.SetTrigger("RevolverInsertBullet"); } catch { }
            isReloading = true;
            if (gunAudio != null)
            {
                gunAudio.PlayOneShot(gunReloadSFX);
                if (Mine) WalkieTalkie.TransmitOneShotAudio(gunAudio, gunReloadSFX);
            }
            if (Mine && revolverAmmoInHand != null && revolverAmmoInHandTransform != null)
            {
                revolverAmmoInHand.enabled = true;
                revolverAmmoInHandTransform.SetParent(holder.leftHandItemTarget);
                revolverAmmoInHandTransform.localPosition = new Vector3(0.0033f, 0.0732f, -0.0762f);
                revolverAmmoInHandTransform.localEulerAngles = new Vector3(6.533f, 106.232f, -12.891f);
            }
            if (cylinderTransform != null) cylinderTransform.localRotation = ammosLoaded >= 6 ? Quaternion.identity : Quaternion.Euler(0f, 60f * ammosLoaded, 0f);
            yield return new WaitForSeconds(0.75f);
            if (playerHeldBy != null)
            {
                if (Mine && !Rifle.Infinite && ammoSlotToUse >= 0) playerHeldBy.DestroyItemInSlotAndSync(ammoSlotToUse);
                ammoSlotToUse = -1;
                ammosLoaded = Mathf.Clamp(ammosLoaded + 1, 0, 6);
            }
            yield return new WaitForSeconds(0.1f);
            ShowAmmo();
            if (revolverAmmoInHand != null) revolverAmmoInHand.enabled = false;
            if (revolverAmmoInHandTransform != null) revolverAmmoInHandTransform.SetParent(transform);
            yield return new WaitForSeconds(1f);
            if (gunAudio != null && gunReloadFinishSFX != null) { gunAudio.PlayOneShot(gunReloadFinishSFX); WalkieTalkie.TransmitOneShotAudio(gunAudio, gunReloadFinishSFX); }
            isReloading = false;
        }

        private bool FindAmmo()
        {
            for (int i = 0; i < playerHeldBy.ItemSlots.Length; i++)
                if (playerHeldBy.ItemSlots[i] is GunAmmo a && a.ammoType == gunCompatibleAmmoID) { ammoSlotToUse = i; return true; }
            return false;
        }

        public override void PocketItem() { Rifle.SwapAnim(playerHeldBy, false, true); base.PocketItem(); StopUsingGun(); }
        public override void DiscardItem() { Rifle.SwapAnim(playerHeldBy, false, true); base.DiscardItem(); StopUsingGun(); }

        public override void OnDestroy()
        {
            if (isHeld && playerHeldBy != null) Rifle.SwapAnim(playerHeldBy, false, true);
            base.OnDestroy();
        }

        private void StopUsingGun()
        {
            isCylinderMoving = false;
            if (isReloading) { StopAllCoroutines(); isReloading = false; }
            if (previousPlayerHeldBy != null)
            {
                previousPlayerHeldBy.equippedUsableItemQE = false;
                try { previousPlayerHeldBy.playerBodyAnimator.SetBool("ReloadRevolver", false); } catch { }
            }
            if (gunAnimator != null && gunAnimator.GetBool("Reloading"))
            {
                gunAnimator.SetBool("Reloading", false);
                if (gunAudio != null) gunAudio.Stop();
                if (revolverAmmoInHandTransform != null) revolverAmmoInHandTransform.SetParent(transform);
                if (revolverAmmoInHand != null) revolverAmmoInHand.enabled = false;
                isReloading = false;
            }
        }
    }
}

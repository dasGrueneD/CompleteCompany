// Der Träger hält den Röhrenfernseher mit beiden Händen an den Seiten. Die Vanilla-Haltung für zweihändige Teile lässt
// die rechte Hand daneben in der Luft stehen. Deshalb biegt LethalFlow nach dem Animator beide Arme selbst
// (Knochen wie beim Faustkampf, siehe FistPose): Schulter bleibt, Ellbogen nach unten außen, Handfläche ans Gehäuse.

using GameNetcodeStuff;
using LethalFlow.Modules.Gameplay.Ideas;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Scrap
{
    internal sealed class TvHands
    {
        // Griffpunkt am Gehäuse in Metern des Modells: Seite, Höhe, Tiefe (vorn = zum Träger)
        private const float GripX = 0.303f, GripY = -0.17f, GripZ = 0.1f, PalmGap = 0.03f;
        // Lage der rechten Vanilla-Hand vor der Kamera (rechts, hoch, vor); die Haltungswerte zählen ab hier wie bei allen Items
        private static readonly Vector3 HandAt = new Vector3(0.32f, -0.28f, 0.56f);
        private const float MateScale = 0.8f, MaxShift = 0.4f;

        /// <summary>Nur für Gerätetests: den eigenen Träger so halten lassen, wie Mitspieler ihn sehen.</summary>
        internal static bool MateViewTest;

        private float since;
        private FistPose.State bent;
        private static bool logged;

        internal void Begin() { since = Time.time; }

        /// <summary>Schultern der Ego-Arme zurücksetzen, den Rest stellt der Animator selbst.</summary>
        internal void End()
        {
            if (bent == null) return;
            foreach (var set in bent.sets) foreach (var a in set) if (a.ego && a.upper != null) a.upper.localPosition = a.upperRest;
            bent = null;
        }

        private static bool Mine(PlayerControllerB p) =>
            !MateViewTest && GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;

        internal static void Place(GrabbableObject g, ScrapItem si, HoldPoseValues v)
        {
            var p = g.playerHeldBy;
            var tilt = Quaternion.AngleAxis(v.Tilt, Vector3.right) * Quaternion.AngleAxis(v.Roll, Vector3.forward) * Quaternion.AngleAxis(v.Yaw, Vector3.up);
            var body = Mine(p) ? null : BodyArms(p);
            if (body != null)
            {
                // Mitspieler sehen ihn dicht vor der Brust, so weit weg, wie die Arme reichen
                Vector3 f = Flat(p);
                float len = Vector3.Distance(body[1].upper.position, body[1].lower.position) + Vector3.Distance(body[1].lower.position, body[1].hand.position);
                Vector3 mid = (body[0].upper.position + body[1].upper.position) * 0.5f;
                g.transform.SetPositionAndRotation(mid + f * (len * 0.7f) - Vector3.up * (len * 0.35f), Quaternion.LookRotation(-f, Vector3.up) * tilt);
                si.SetHoldScale(g.isPocketed ? 1f : MateScale);
                return;
            }
            var cam = p.gameplayCamera != null ? p.gameplayCamera.transform : p.transform;
            g.transform.SetPositionAndRotation(
                cam.position + cam.right * (HandAt.x + v.Side) + cam.up * (HandAt.y - v.Down) + cam.forward * (HandAt.z + v.Fwd),
                Quaternion.LookRotation(-cam.forward, cam.up) * tilt);
            si.SetHoldScale(g.isPocketed ? 1f : v.Scale);
        }

        /// <summary>Nach dem LateUpdate des Spielers: Dann stehen Kamera und Arme für dieses Bild fest.</summary>
        internal static void AfterPlayer(PlayerControllerB __instance)
        {
            var g = __instance.currentlyHeldObjectServer;
            if (g == null || !g.isHeld || g.isPocketed || g.playerHeldBy != __instance) return;
            var tv = g.GetComponent<TvItem>();
            if (tv == null) return;
            ScrapEffects.HoldPose(g);
            tv.hands.Grip(__instance, g.transform.Find("Modell"));
        }

        private void Grip(PlayerControllerB p, Transform model)
        {
            if (model == null) return;
            if (p.isPlayerDead || p.inSpecialInteractAnimation || p.isClimbingLadder || p.inVehicleAnimation || p.performingEmote) { End(); return; }
            float w = Mathf.SmoothStep(0f, 1f, (Time.time - since) / 0.25f);
            var s = FistPose.Get(p, true);
            if (w <= 0f || s == null) return;
            if (bent != s) End();
            bent = s;
            bool mine = Mine(p);
            foreach (var set in s.sets)
            {
                if (set[0].upper == null || set[1].upper == null || (set[0].ego && !mine)) continue;
                for (int i = 0; i < 2; i++) Hold(set[i], i, model, p, w);
            }
        }

        private static void Hold(FistPose.Arm a, int side, Transform model, PlayerControllerB p, float w)
        {
            if (a.lower == null || a.hand == null) return;
            // Der Bildschirm zeigt zum Träger, die rechte Seite des Trägers ist also -X am Modell
            float x = side == 0 ? 1f : -1f;
            Vector3 outV = (model.right * x).normalized, fwd = -model.forward, up = model.up;
            Vector3 finger = (fwd + up * 0.25f - outV * 0.1f).normalized;
            Vector3 grip = model.TransformPoint(new Vector3(GripX * x, GripY, GripZ)) + outV * PalmGap;
            Vector3 wrist = grip - finger * a.hand.TransformVector(a.fistLocal).magnitude;

            if (a.ego) a.upper.localPosition = a.upperRest;
            float l1 = Vector3.Distance(a.upper.position, a.lower.position), l2 = Vector3.Distance(a.lower.position, a.hand.position);
            Vector3 to = wrist - a.upper.position;
            float reach = (l1 + l2) * 0.98f;
            if (a.ego && to.magnitude > reach)
            {
                // Ego-Arme sind kurz: Schulter (nicht im Bild) etwas nachziehen, damit die Hand anliegt
                a.upper.position += to.normalized * Mathf.Min(to.magnitude - reach, MaxShift) * w;
                to = wrist - a.upper.position;
            }
            float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.01f, reach);
            Vector3 dir = to.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(outV * 0.6f - (a.ego ? up : Vector3.up), dir).normalized;
            float along = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
            Vector3 elbow = a.upper.position + dir * along + pole * Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - along * along));
            FistPose.Aim(a.upper, a.lower.position, elbow, w);
            FistPose.Aim(a.lower, a.hand.position, a.upper.position + dir * dist, w);

            // Finger nach vorn, Daumen nach oben: Damit liegt die Handfläche von selbst innen am Gehäuse
            if (a.thumb == null) return;
            Vector3 f0 = a.hand.TransformVector(a.fistLocal);
            Vector3 t0 = Vector3.ProjectOnPlane(a.thumb.position - a.hand.position, f0);
            if (f0.sqrMagnitude < 1e-8f || t0.sqrMagnitude < 1e-8f) return;
            var turn = Quaternion.LookRotation(finger, up) * Quaternion.Inverse(Quaternion.LookRotation(f0, t0));
            a.hand.rotation = Quaternion.Slerp(Quaternion.identity, turn, w) * a.hand.rotation;

            if (logged || side == 0 || w < 1f) return;
            logged = true;
            LethalFlowPlugin.Log.LogInfo($"Fernseher-Griff: ego={a.ego} Arm {l1 + l2:0.00} m, Abstand Hand-Griff {Vector3.Distance(a.hand.position, wrist):0.000} m, Schulter verschoben {Vector3.Distance(a.upper.localPosition, a.upperRest):0.000}, Daumen {a.thumb.name}");
        }

        private static FistPose.Arm[] BodyArms(PlayerControllerB p)
        {
            var s = FistPose.Get(p, true);
            if (s == null) return null;
            foreach (var set in s.sets)
                if (!set[0].ego && set[0].upper != null && set[1].upper != null && set[1].lower != null && set[1].hand != null) return set;
            return null;
        }

        private static Vector3 Flat(PlayerControllerB p)
        {
            var f = Vector3.ProjectOnPlane(p.transform.forward, Vector3.up);
            return f.sqrMagnitude < 1e-4f ? p.transform.forward : f.normalized;
        }
    }
}

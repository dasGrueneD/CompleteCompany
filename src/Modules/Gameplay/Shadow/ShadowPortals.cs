// LethalFlow – Schattenwelt, Auswege (1.6.1, Schritt 3): 3 Portale pro Mond, nur in der Schattenwelt zu sehen.
// Aussehen, Knopf, Ton und Ablauf wie der Schiffs-Teleporter (Kopie seines Prefabs ohne Netz-Teile, damit nichts mit dem
// gekauften Teleporter kollidiert). Knopf drücken, 3 s Aufbau, dann sind alle auf der Plattform an derselben
// Stelle zurück in der normalen Welt. Der Knopf steht so, dass man ihn von der Plattform aus erreicht.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Shadow
{
    internal static class ShadowPortals
    {
        internal const string MsgPlace = "shadow.portals", MsgPress = "shadow.press";
        private const int Count = 3;
        private const float PadRadius = 2f, Cooldown = 10f, BeamTime = 3f, GlowFar = 1800f, LampLumen = 120f;

        private sealed class Portal
        {
            public Vector3 Pos; public GameObject Go; public Vector3 Pad, Button;
            public Animator PadAnim, ButtonAnim; public AudioSource PadAudio, ButtonAudio;
            public AudioClip Press, Spin, Beam, Body; public float ReadyAt;
            public UnityEngine.Rendering.HighDefinition.HDAdditionalLightData Glow; public Light GlowLight;
        }
        private static readonly List<Portal> portals = new List<Portal>();
        private static AudioClip hum;

        internal static void Install()
        {
            Messages.On(MsgPlace, r =>
            {
                r.ReadValueSafe(out int n);
                var l = new List<Vector3>();
                for (int i = 0; i < n && i < 8; i++) { r.ReadValueSafe(out Vector3 v); l.Add(v); }
                Place(l);
            });
            Messages.On(MsgPress, r => { r.ReadValueSafe(out int i); Pressed(i); });
            Messages.OnHost(MsgPress, (sender, r) => { r.ReadValueSafe(out int i); HostPress(i); });
        }

        internal static Vector3? Nearest(Vector3 from)
        {
            Vector3? best = null; float d = float.MaxValue;
            foreach (var p in portals) { float x = (p.Pos - from).sqrMagnitude; if (x < d) { d = x; best = p.Pos; } }
            return best;
        }

        // ================= Orte (Host) =================
        /// <summary>Host: einmal pro Tag drei erreichbare Außen-Wegpunkte, weit auseinander und weg vom Haupteingang.</summary>
        internal static void HostPlace()
        {
            if (portals.Count == 0)
            {
                try { Place(Pick()); }
                catch (Exception e) { LethalFlowPlugin.Log.LogError("Schattenwelt: Portal-Orte: " + e); }
            }
            // jedes Mal mitschicken: wer später dazukommt, kennt sie dann auch
            var l = portals.Select(p => p.Pos).ToList();
            Messages.SendToClients(MsgPlace, 4 + 12 * l.Count, w => { int n = l.Count; w.WriteValueSafe(n); foreach (var v in l) w.WriteValueSafe(v); });
        }

        /// <summary>Platz draußen vor dem Haupteingang.</summary>
        internal static Vector3 Exit()
        {
            var door = Object.FindObjectsOfType<EntranceTeleport>().FirstOrDefault(e => e.isEntranceToBuilding && e.entranceId == 0);
            return door != null && door.entrancePoint != null ? door.entrancePoint.position : StartOfRound.Instance.elevatorTransform.position;
        }

        private static List<Vector3> Pick()
        {
            var res = new List<Vector3>();
            var rm = RoundManager.Instance;
            var nodes = rm != null ? rm.outsideAINodes : null;
            if (nodes == null || nodes.Length == 0) nodes = GameObject.FindGameObjectsWithTag("OutsideAINode");
            Vector3 start = Exit();
            bool hasStart = NavMesh.SamplePosition(start, out var sh, 8f, NavMesh.AllAreas);
            var path = new NavMeshPath();
            var good = new List<Vector3>();
            var ship = StartOfRound.Instance.elevatorTransform.position;
            foreach (var n in nodes)
            {
                if (n == null || !NavMesh.SamplePosition(n.transform.position, out var hit, 5f, NavMesh.AllAreas)) continue;
                if (Vector3.Distance(hit.position, ship) < 25f) continue;
                if (hasStart && !(NavMesh.CalculatePath(sh.position, hit.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)) continue;
                good.Add(hit.position);
            }
            if (good.Count == 0) good.AddRange(nodes.Where(n => n != null).Select(n => n.transform.position));
            var taken = new List<Vector3> { start };
            while (res.Count < Count && good.Count > 0)
            {
                // aus dem am weitesten entfernten Drittel zufällig, damit es nicht jeden Tag dieselben Ecken sind
                good = good.OrderByDescending(g => taken.Min(t => Vector3.Distance(t, g))).ToList();
                var v = good[UnityEngine.Random.Range(0, Mathf.Max(1, good.Count / 3))];
                res.Add(v); taken.Add(v); good.Remove(v);
            }
            return res;
        }

        private static void Place(List<Vector3> at)
        {
            if (portals.Count > 0) return;
            foreach (var v in at) portals.Add(new Portal { Pos = v });
            LethalFlowPlugin.Log.LogInfo("Schattenwelt: Portale bei " + string.Join(" | ", at.Select(v => v.ToString("F1"))));
        }

        internal static void Clear()
        {
            foreach (var p in portals) if (p.Go != null) Object.Destroy(p.Go);
            portals.Clear();
        }

        // ================= Modell =================
        private static void Build(Portal p)
        {
            var un = StartOfRound.Instance.unlockablesList.unlockables.FirstOrDefault(u => u != null && u.prefabObject != null
                && u.prefabObject.GetComponentInChildren<ShipTeleporter>(true) is ShipTeleporter t && !t.isInverseTeleporter);
            var root = new GameObject("LFSchattenPortal");
            root.SetActive(false);
            p.Go = root;
            Physics.Raycast(p.Pos + Vector3.up * 3f, Vector3.down, out var ground, 12f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore);
            root.transform.position = ground.collider != null ? ground.point : p.Pos;
            p.Pad = root.transform.position; p.Button = p.Pad + new Vector3(1.1f, 1.2f, 0f);
            if (un == null) LethalFlowPlugin.Log.LogWarning("Schattenwelt: Teleporter-Vorlage nicht gefunden, Portal nur als Licht.");
            else
            {
                var go = Object.Instantiate(un.prefabObject, root.transform);
                go.transform.localRotation = Quaternion.identity;
                var st = go.GetComponentInChildren<ShipTeleporter>(true);
                var pad = st.teleporterPosition; var trig = st.buttonTrigger != null ? st.buttonTrigger.transform : null;
                p.PadAnim = st.teleporterAnimator; p.ButtonAnim = st.buttonAnimator;
                p.PadAudio = st.shipTeleporterAudio; p.ButtonAudio = st.buttonAudio;
                p.Press = st.buttonPressSFX; p.Spin = st.teleporterSpinSFX; p.Beam = st.teleporterBeamUpSFX; p.Body = st.beamUpPlayerBodySFX;
                // Unterkante der Plattform auf den Boden, Plattform-Mitte auf den Ort
                var padRoot = p.PadAnim != null ? p.PadAnim.transform : pad;
                Vector3 mid = pad != null ? pad.position : go.transform.position;
                float low = Lowest(padRoot, mid.y);
                go.transform.position += new Vector3(p.Pad.x - mid.x, p.Pad.y - low, p.Pad.z - mid.z);
                // Knopf-Teil (größter Ast mit dem Knopf, aber ohne Plattform) neben die Plattform setzen
                if (trig != null)
                {
                    var part = trig;
                    while (part.parent != null && part.parent != go.transform && !(padRoot != null && padRoot.IsChildOf(part.parent))) part = part.parent;
                    if (!(padRoot != null && padRoot.IsChildOf(part)))
                    {
                        part.position += p.Button - trig.position;
                        Post(root.transform, new Vector3(p.Button.x, 0f, p.Button.z), p.Pad.y, p.Button.y);
                    }
                    p.Button = trig.position;
                }
                LethalFlowPlugin.Log.LogInfo($"Schattenwelt: Portal gebaut, Knopf {Vector3.Distance(p.Button, p.Pad + Vector3.up * 1.2f):F2} m von der Plattform-Mitte.");
                Strip(go);
                // Die kleinen Lampen oben in der Kabine hängen im Stehen direkt vor der Kamera: im dichten Nebel nur noch Rauschen
                foreach (var l in go.GetComponentsInChildren<Light>(true).ToList())
                {
                    var hd = l.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    if (hd != null) Object.DestroyImmediate(hd);
                    Object.DestroyImmediate(l);
                }
                foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.fireEvents = false;   // die Empfänger der Animations-Ereignisse sind weg
            }
            var lgo = new GameObject("Licht"); lgo.transform.SetParent(root.transform, false); lgo.transform.localPosition = Vector3.up * 2.9f;
            var li = lgo.AddComponent<Light>(); li.type = LightType.Point; li.color = new Color(0.45f, 0.7f, 1f); li.range = 14f;
            p.Glow = lgo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            p.Glow.SetIntensity(GlowFar, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
            p.GlowLight = li;
            // Kleine Lampe hinter dem Knopf, damit er von der Plattform aus gut zu sehen ist, wenn das große Licht aus ist
            var lamp = new GameObject("Knopflampe"); lamp.transform.SetParent(root.transform, false);
            var side = Vector3.ProjectOnPlane(p.Button - p.Pad, Vector3.up).normalized;
            lamp.transform.position = p.Button + side * 0.5f + Vector3.up * 0.6f;
            var ll = lamp.AddComponent<Light>(); ll.type = LightType.Point; ll.color = new Color(0.65f, 0.82f, 1f); ll.range = 5f;
            var ld = lamp.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            ld.SetIntensity(LampLumen, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen); ld.affectsVolumetric = false;
            // tiefes Brummen, weit zu hören
            var au = lgo.AddComponent<AudioSource>();
            au.clip = hum != null ? hum : hum = Hum(); au.loop = true; au.spatialBlend = 1f; au.volume = 0.6f; au.dopplerLevel = 0f;
            au.rolloffMode = AudioRolloffMode.Linear; au.minDistance = 4f; au.maxDistance = 75f; au.playOnAwake = true;
            if (p.PadAudio != null) au.outputAudioMixerGroup = p.PadAudio.outputAudioMixerGroup;
        }

        private static float Lowest(Transform t, float fallback)
        {
            var rs = t != null ? t.GetComponentsInChildren<MeshRenderer>(true) : null;
            if (rs == null || rs.Length == 0) return fallback;
            // Grenzen über Mesh + Matrix: das Objekt ist noch aus, Renderer.bounds wären alt
            float low = float.MaxValue;
            foreach (var r in rs)
            {
                var f = r.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null || !r.enabled) continue;
                var b = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                    low = Mathf.Min(low, r.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))).y);
            }
            return low < fallback - 3f || low == float.MaxValue ? fallback : low;
        }

        private static void Post(Transform root, Vector3 xz, float from, float to)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.name = "Pfosten"; c.transform.SetParent(root, false);
            c.transform.position = new Vector3(xz.x, (from + to) * 0.5f - 0.1f, xz.z + 0.05f);
            c.transform.localScale = new Vector3(0.09f, Mathf.Max(0.1f, to - from), 0.09f);
            if (Scrap.OwnScrap.Template != null)
                c.GetComponent<MeshRenderer>().sharedMaterials = Scrap.ScrapModel.Materials(Scrap.OwnScrap.Template, new List<Scrap.PartStyle> { new Scrap.PartStyle { Color = new Color(0.16f, 0.17f, 0.18f), Metal = 0.6f, Key = "LFPortalPfosten" } });
        }

        /// <summary>Nur Bild, Animation und Ton behalten. Das Objekt war nie aktiv, also lief noch kein Awake.</summary>
        private static void Strip(GameObject go)
        {
            for (int pass = 0; pass < 6; pass++)
            {
                var l = go.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null
                    && !(m is UnityEngine.Rendering.HighDefinition.HDAdditionalLightData)
                    && (pass >= 3 || !(m is NetworkObject))).ToList();
                if (l.Count == 0 && pass >= 3) break;
                foreach (var m in l) Object.DestroyImmediate(m);
            }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) if (c.isTrigger || c.CompareTag("InteractTrigger")) Object.DestroyImmediate(c);
            var left = go.GetComponentsInChildren<NetworkBehaviour>(true).Length + go.GetComponentsInChildren<NetworkObject>(true).Length;
            if (left > 0) LethalFlowPlugin.Log.LogWarning($"Schattenwelt: Portal hat noch {left} Netz-Teile.");
        }

        private static AudioClip Hum()
        {
            // alle Töne passen ganzzahlig in 2 s, darum nahtlos
            const int rate = 22050; const float len = 2f;
            var d = new float[(int)(rate * len)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)rate, w = 2f * Mathf.PI * t;
                d[i] = (0.5f * Mathf.Sin(w * 55f) + 0.28f * Mathf.Sin(w * 110f) + 0.14f * Mathf.Sin(w * 165.5f)) * (0.75f + 0.25f * Mathf.Sin(w * 1f));
            }
            var c = AudioClip.Create("LFPortalBrummen", d.Length, 1, rate, false); c.SetData(d, 0); Object.DontDestroyOnLoad(c);
            return c;
        }

        // ================= Bedienung =================
        internal static void Tick(PlayerControllerB me, bool shadow)
        {
            Tip = null;
            for (int i = 0; i < portals.Count; i++)
            {
                var p = portals[i];
                try
                {
                    if (shadow && p.Go == null) Build(p);
                    if (p.Go == null) continue;
                    if (p.Go.activeSelf != shadow)
                    {
                        p.Go.SetActive(shadow);
                        if (shadow && p.ButtonAnim != null) p.ButtonAnim.SetBool("GlassOpen", true);   // Klappe immer offen
                    }
                    if (!shadow) continue;
                    Dim(me, p);
                    Use(me, p, i);
                }
                catch (Exception e)
                {
                    LethalFlowPlugin.Log.LogError("Schattenwelt: Portal " + i + ": " + e);
                    portals.RemoveAt(i--);
                    if (p.Go != null) Object.Destroy(p.Go);
                }
            }
        }

        /// <summary>Hinweis am Knopf. Das Spiel schreibt cursorTip erst in LateUpdate, darum setzt ihn ShadowScene.NoShipTrigger danach.</summary>
        internal static string Tip;

        // Aus der Ferne hell, auf der Plattform aus: dort hängt das Licht direkt am Kopf, das gab erst Weiß, dann grobes Nebel-Rauschen
        private static void Dim(PlayerControllerB me, Portal p)
        {
            if (p.Glow == null || me.gameplayCamera == null) return;
            float k = Mathf.InverseLerp(2.2f, 6f, Vector3.Distance(me.gameplayCamera.transform.position, p.Pad + Vector3.up * 2f));
            p.GlowLight.enabled = k > 0.01f;
            p.Glow.SetIntensity(GlowFar * k * k, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
            p.Glow.volumetricDimmer = k;
        }

        private static void Use(PlayerControllerB me, Portal p, int i)
        {
            var cam = me.gameplayCamera;
            if (cam == null || me.isTypingChat || me.inSpecialMenu || me.quickMenuManager.isMenuOpen) return;
            Vector3 d = p.Button - cam.transform.position;
            float along = Vector3.Dot(d, cam.transform.forward);
            if (d.magnitude > 3f || along < 0.1f || (d - cam.transform.forward * along).magnitude > 0.35f) return;
            var act = IngamePlayerSettings.Instance.playerInput.actions.FindAction("Interact");
            float left = p.ReadyAt - Time.time;
            string key = UnityEngine.InputSystem.InputActionRebindingExtensions.GetBindingDisplayString(act, 0);
            Tip = left > 0f ? $"[Cooldown: {Mathf.CeilToInt(left)} sec.]" : L.T($"Portal öffnen : [{key}]", $"Open portal : [{key}]");
            if (left > 0f || !act.WasPressedThisFrame()) return;
            if (HostSync.IsHost) HostPress(i); else Messages.SendToHost(MsgPress, 4, w => w.WriteValueSafe(i));
        }

        private static void HostPress(int i)
        {
            if (i < 0 || i >= portals.Count || Time.time < portals[i].ReadyAt) return;
            Messages.SendToClients(MsgPress, 4, w => w.WriteValueSafe(i));
            Pressed(i);
        }

        private static void Pressed(int i)
        {
            if (i < 0 || i >= portals.Count) return;
            portals[i].ReadyAt = Time.time + Cooldown;
            FlowRunner.I.StartCoroutine(Beam(portals[i]));
        }

        private static bool OnPad(PlayerControllerB q, Portal p) => ShadowWorld.InShadow(q) && q.isPlayerControlled
            && Vector3.ProjectOnPlane(q.transform.position - p.Pad, Vector3.up).magnitude < PadRadius && Mathf.Abs(q.transform.position.y - p.Pad.y) < 3f;

        private static IEnumerator Beam(Portal p)
        {
            var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            bool see = p.Go != null && p.Go.activeSelf;   // nur wer in der Schattenwelt ist, sieht und hört das Portal
            if (see)
            {
                if (p.ButtonAnim != null) p.ButtonAnim.SetTrigger("press");
                if (p.ButtonAudio != null && p.Press != null) p.ButtonAudio.PlayOneShot(p.Press);
                if (p.PadAnim != null) p.PadAnim.SetTrigger("useTeleporter");
                if (p.PadAudio != null && p.Spin != null) p.PadAudio.PlayOneShot(p.Spin);
            }
            var started = new HashSet<PlayerControllerB>();
            for (float t = 0f; t < BeamTime; t += Time.deltaTime)
            {
                if (see && StartOfRound.Instance != null)
                    foreach (var q in StartOfRound.Instance.allPlayerScripts)
                    {
                        if (q == null) continue;
                        bool on = OnPad(q, p);
                        if (on && started.Add(q))
                        {
                            if (q.beamUpParticle != null) q.beamUpParticle.Play();
                            if (p.Body != null && q.movementAudio != null) q.movementAudio.PlayOneShot(p.Body);
                        }
                        else if (!on && started.Remove(q))
                        {
                            if (q.beamUpParticle != null) q.beamUpParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                            if (q.movementAudio != null) q.movementAudio.Stop();
                        }
                    }
                yield return null;
            }
            if (me == null || p.Go == null || !OnPad(me, p)) yield break;
            if (p.Beam != null && me.movementAudio != null) me.movementAudio.PlayOneShot(p.Beam);
            if (HUDManager.Instance != null) HUDManager.Instance.ShakeCamera(ScreenShakeType.Big);
            LethalFlowPlugin.Log.LogInfo("Schattenwelt: durch das Portal zurück.");
            ShadowWorld.Request(me, 0);
        }
    }
}

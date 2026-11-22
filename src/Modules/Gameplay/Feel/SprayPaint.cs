// Gameplay-Modul: Sprühdose (0.31, eigene einfachere Fassung von BetterSprayPaint 2.1.0 von taffyko)
// Das Original hängt eigene NetworkBehaviours (NetcodePatcher) an Spieler und Dosen. LethalFlow nutzt stattdessen
// seine benannten Nachrichten, die Dose selbst bleibt Vanilla:
//  - Farbe wechseln mit [T] (Farben der Vanilla-Palette), Größe mit [+]/[-] (bis "Max. Größe" des Hosts),
//    gilt für die Dose in deiner Hand; alle sehen dieselbe Farbe/Größe (Nachricht spray.set über den Host),
//  - Radieren: [E] gedrückt halten und sprühen (wenn der Host es erlaubt), Nachricht spray.erase,
//  - Host-Regeln: Dose leert sich nie, Schütteln stärker oder gar nicht nötig,
//  - lokal: Lautstärke, mehr Farbflecken gleichzeitig (4000 statt 1000), weiter sichtbar (35 m statt 20 m).
// Weggelassen: Vorschau-Projektion, eigene Farbwahl außerhalb der Palette, Cruiser-Lackierbarkeit.

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class SprayPaint
    {
        internal static ConfigEntry<bool> infinite, noShake, allowErase, allowColor;
        internal static ConfigEntry<float> shakeAmount, maxSize, volume, drawDistance;
        internal static ConfigEntry<int> maxDecals;
        // 0.69 Skill-Tree: Graffiti-Künstler (AUS-10.1). St.1 Farbwechsel + Größe bis 2x, St.2 Radieren + Schütteln 0,3,
        // St.3 Dose wird nie leer. Ohne Skill: normale Vanilla-Dose. Gilt für den, der sprüht (sein PC rechnet).
        private static float G(string k)
        {
            if (!Skills.Skills.Active) return HostSync.Get(k);
            int lv = Skills.Skills.Level("AUS-10.1");
            switch (k)
            {
                case KMax: return lv >= 1 ? 2f : 1f;
                case KShake: return lv >= 2 ? 0.3f : 0.15f;
                case KColor: return lv >= 1 ? 1f : 0f;
                case KErase: return lv >= 2 ? 1f : 0f;
                case KInf: return lv >= 3 ? 1f : 0f;
                case KNoShake: return 0f;
            }
            return HostSync.Get(k);
        }
        private static bool GB(string k) => G(k) > 0.5f;

        private const string KInf = "spray.inf", KNoShake = "spray.noshake", KShake = "spray.shake", KMax = "spray.max", KErase = "spray.erase", KColor = "spray.color";
        private const string MsgSet = "spray.set", MsgErase = "spray.erase";

        private static readonly AccessTools.FieldRef<SprayPaintItem, float> tank = AccessTools.FieldRefAccess<SprayPaintItem, float>("sprayCanTank");
        private static readonly AccessTools.FieldRef<SprayPaintItem, float> shake = AccessTools.FieldRefAccess<SprayPaintItem, float>("sprayCanShakeMeter");
        private static readonly AccessTools.FieldRef<SprayPaintItem, int> matIndex = AccessTools.FieldRefAccess<SprayPaintItem, int>("sprayCanMatsIndex");
        private static readonly AccessTools.FieldRef<SprayPaintItem, int> paintMask = AccessTools.FieldRefAccess<SprayPaintItem, int>("sprayPaintMask");
        private static readonly AccessTools.FieldRef<SprayPaintItem, bool> spraying = AccessTools.FieldRefAccess<SprayPaintItem, bool>("isSpraying");
        private static readonly AccessTools.FieldRef<SprayPaintItem, DecalProjector> lastDecal = AccessTools.FieldRefAccess<SprayPaintItem, DecalProjector>("delayedSprayPaintDecal");

        private class CanState { public int color = -1; public float size = 1f; }
        private static readonly Dictionary<ulong, CanState> cans = new Dictionary<ulong, CanState>();
        private static int myColor = -1;
        private static float mySize = 1f;
        private static InputAction colorKey, biggerKey, smallerKey;
        private static Vector3 baseSize = Vector3.zero;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            infinite = c.Bind("Sprühdose", "Endlos sprühen", true, "Host-Regel: Die Sprühdose wird nie leer (Unkrautvernichter bleibt normal).");
            noShake = c.Bind("Sprühdose", "Ohne Schütteln", false, "Host-Regel: Die Dose muss nie geschüttelt werden.");
            shakeAmount = c.Bind("Sprühdose", "Schütteln-Wirkung", 0.3f, new ConfigDescription("Host-Regel: So viel füllt einmal Schütteln auf (Spiel: 0,15).", new AcceptableValueRange<float>(0.05f, 1f)));
            maxSize = c.Bind("Sprühdose", "Max. Größe", 2f, new ConfigDescription("Host-Regel: Größte erlaubte Farbfleck-Größe (1 = wie im Spiel).", new AcceptableValueRange<float>(1f, 5f)));
            allowErase = c.Bind("Sprühdose", "Radieren erlaubt", true, "Host-Regel: Mit [E] gedrückt + sprühen lässt sich Farbe wegmachen.");
            allowColor = c.Bind("Sprühdose", "Farbwechsel erlaubt", true, "Host-Regel: Mit [T] die Farbe wechseln.");
            volume = c.Bind("Sprühdose", "Lautstärke", 0.3f, new ConfigDescription("Lautstärke der Sprühdosen (Spiel: 1).", new AcceptableValueRange<float>(0f, 1f)));
            maxDecals = c.Bind("Sprühdose", "Max. Farbflecken", 4000, new ConfigDescription("So viele Farbflecken bleiben gleichzeitig (Spiel: 1000). Danach verschwinden die ältesten.", new AcceptableValueRange<int>(500, 10000)));
            drawDistance = c.Bind("Sprühdose", "Sichtweite (m)", 35f, new ConfigDescription("Bis zu dieser Entfernung sieht man die Farbe (Spiel: 20).", new AcceptableValueRange<float>(10f, 100f)));

            HostSync.Register(KInf, () => infinite.Value ? 1f : 0f, 0f);
            HostSync.Register(KNoShake, () => noShake.Value ? 1f : 0f, 0f);
            HostSync.Register(KShake, () => shakeAmount.Value, 0.15f);
            HostSync.Register(KMax, () => maxSize.Value, 1f);
            HostSync.Register(KErase, () => allowErase.Value ? 1f : 0f, 0f);
            HostSync.Register(KColor, () => allowColor.Value ? 1f : 0f, 0f);

            Messages.OnHost(MsgSet, (cid, r) => { if (ReadSet(r, out var id, out var col, out var size)) { Apply(id, col, size); Relay(id, col, size); } });
            Messages.On(MsgSet, r => { if (ReadSet(r, out var id, out var col, out var size)) Apply(id, col, size); });
            Messages.OnHost(MsgErase, (cid, r) => { r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out float rad); Erase(p, rad); Messages.SendToClients(MsgErase, 32, w => { w.WriteValueSafe(p); w.WriteValueSafe(rad); }); });
            Messages.On(MsgErase, r => { r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out float rad); Erase(p, rad); });
            Messages.OnReset += () => cans.Clear();

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "Start"), postfix: new HarmonyMethod(typeof(SprayPaint), nameof(CanStart)));
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "LateUpdate"), postfix: new HarmonyMethod(typeof(SprayPaint), nameof(CanLateUpdate)));
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "ItemInteractLeftRight"), postfix: new HarmonyMethod(typeof(SprayPaint), nameof(AfterShake)));
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "EquipItem"), postfix: new HarmonyMethod(typeof(SprayPaint), nameof(AfterEquip)));
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "TrySpraying"), prefix: new HarmonyMethod(typeof(SprayPaint), nameof(BeforeSpray)));
            h.Patch(AccessTools.Method(typeof(SprayPaintItem), "AddSprayPaintLocal"), prefix: new HarmonyMethod(typeof(SprayPaint), nameof(BeforeAdd)),
                postfix: new HarmonyMethod(typeof(SprayPaint), nameof(AfterAdd)));

            // 0.68: Tasten jetzt im Reiter „Tasten“ umstellbar (vorher fest)
            const string held = "Mit Sprühdose in der Hand.";
            colorKey = Menu.FlowKeys.Register("spray-farbe", "Sprühdose: Farbe wechseln", held, "Sprühdose", "<Keyboard>/t").Action;
            colorKey.performed += _ => ChangeColor();
            biggerKey = Menu.FlowKeys.Register("spray-groesser", "Sprühdose: größer", held, "Sprühdose", "<Keyboard>/equals", "<Keyboard>/numpadPlus").Action;
            biggerKey.performed += _ => ChangeSize(1.25f);
            smallerKey = Menu.FlowKeys.Register("spray-kleiner", "Sprühdose: kleiner", held, "Sprühdose", "<Keyboard>/minus", "<Keyboard>/numpadMinus").Action;
            smallerKey.performed += _ => ChangeSize(0.8f);
            LethalFlowPlugin.Log.LogInfo("Sprühdose: aktiv.");
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        private static SprayPaintItem MyCan()
        {
            var me = Me;
            if (me == null || me.isPlayerDead || me.isTypingChat || me.inTerminalMenu || (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen)) return null;
            var can = me.currentlyHeldObjectServer as SprayPaintItem;
            return can != null && !can.isWeedKillerSprayBottle && can.IsOwner ? can : null;
        }

        private static CanState State(SprayPaintItem can)
        {
            ulong id = can.NetworkObject != null ? can.NetworkObjectId : 0;
            if (!cans.TryGetValue(id, out var s)) cans[id] = s = new CanState();
            return s;
        }

        // ---------- Tasten ----------
        private static void ChangeColor()
        {
            try
            {
                var can = MyCan();
                if (can == null || can.sprayCanMats == null || can.sprayCanMats.Length == 0) return;
                bool sig = Signature.Mine() != null;   // 0.71 KOS-9: Signaturfarbe als extra Farbe
                if (!GB(KColor))
                {
                    if (!sig) { HUDManager.Instance?.DisplayTip(L.T("Sprühdose", "Spray can"), L.T("Der Host hat den Farbwechsel ausgeschaltet.", "The host has switched off colour changing.")); return; }
                    myColor = myColor == -2 ? -1 : -2;
                }
                else
                {
                    int n = can.sprayCanMats.Length;
                    if (myColor == -2) myColor = 0;
                    else if (sig && matIndex(can) == n - 1) myColor = -2;
                    else myColor = (matIndex(can) + 1) % n;
                }
                if (myColor == -2) HUDManager.Instance?.DisplayTip(L.T("Sprühdose", "Spray can"), L.T("Deine Signaturfarbe", "Your signature colour"));
                Send(can);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Sprühdose: " + e.Message); }
        }

        private static void ChangeSize(float f)
        {
            try
            {
                var can = MyCan();
                if (can == null) return;
                float max = Mathf.Max(1f, G(KMax));
                mySize = Mathf.Clamp(mySize * f, 0.3f, max);
                if (Mathf.Abs(mySize - 1f) < 0.05f) mySize = 1f;
                Send(can);
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Sprühdose: " + e.Message); }
        }

        private static void Send(SprayPaintItem can)
        {
            if (can.NetworkObject == null) return;
            ulong id = can.NetworkObjectId;
            int col = myColor == -2 ? -2 : myColor >= 0 && GB(KColor) ? myColor : -1;
            float size = Mathf.Clamp(mySize, 0.3f, Mathf.Max(1f, G(KMax)));
            Apply(id, col, size);
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (nm.IsServer) Relay(id, col, size);
            else Messages.SendToHost(MsgSet, 32, w => { w.WriteValueSafe(id); w.WriteValueSafe(col); w.WriteValueSafe(size); });
        }

        private static void Relay(ulong id, int col, float size) =>
            Messages.SendToClients(MsgSet, 32, w => { w.WriteValueSafe(id); w.WriteValueSafe(col); w.WriteValueSafe(size); });

        private static bool ReadSet(FastBufferReader r, out ulong id, out int col, out float size)
        {
            id = 0; col = -1; size = 1f;
            try { r.ReadValueSafe(out id); r.ReadValueSafe(out col); r.ReadValueSafe(out size); return true; }
            catch { return false; }
        }

        private static void Apply(ulong id, int col, float size)
        {
            if (!cans.TryGetValue(id, out var s)) cans[id] = s = new CanState();
            s.color = col; s.size = Mathf.Clamp(size, 0.3f, 5f);
            if (col < 0 || NetworkManager.Singleton == null) return;
            if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(id, out var no)) return;
            var can = no.GetComponent<SprayPaintItem>();
            if (can != null) SetColor(can, col);
        }

        private static void SetColor(SprayPaintItem can, int col)
        {
            if (can.sprayCanMats == null || col < 0 || col >= can.sprayCanMats.Length) return;
            matIndex(can) = col;
            try
            {
                if (can.particleMats != null && col < can.particleMats.Length)
                {
                    if (can.sprayParticle != null) can.sprayParticle.GetComponent<ParticleSystemRenderer>().material = can.particleMats[col];
                    if (can.sprayCanNeedsShakingParticle != null) can.sprayCanNeedsShakingParticle.GetComponent<ParticleSystemRenderer>().material = can.particleMats[col];
                }
            }
            catch { }
        }

        // ---------- Dose ----------
        public static void CanStart(SprayPaintItem __instance)
        {
            try
            {
                if (__instance.isWeedKillerSprayBottle) return;
                __instance.maxSprayPaintDecals = maxDecals.Value;
                if (__instance.sprayAudio != null) __instance.sprayAudio.volume = volume.Value;
                if (baseSize == Vector3.zero && __instance.sprayPaintPrefab != null)
                {
                    var dp = __instance.sprayPaintPrefab.GetComponent<DecalProjector>();
                    if (dp != null) baseSize = dp.size;
                }
                // Hinweise am Bildschirmrand (einmal pro Item-Art)
                var props = __instance.itemProperties;
                if (props != null && props.toolTips != null && Array.FindIndex(props.toolTips, t => t != null && t.StartsWith("Farbe")) < 0)
                {
                    var list = new List<string>(props.toolTips);
                    while (list.Count > 2) list.RemoveAt(list.Count - 1);
                    list.Add(L.T("Farbe : [T]   Größe : [+/-]", "Colour : [T]   Size : [+/-]"));
                    list.Add(L.T("Radieren : [E] + sprühen", "Erase : [E] + spray"));
                    props.toolTips = list.ToArray();
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Sprühdose: " + e.Message); }
        }

        public static void CanLateUpdate(SprayPaintItem __instance)
        {
            if (__instance.isWeedKillerSprayBottle) return;
            if (GB(KInf)) tank(__instance) = 1f;
            if (GB(KNoShake)) shake(__instance) = 1f;
        }

        public static void AfterShake(SprayPaintItem __instance, bool right)
        {
            if (__instance.isWeedKillerSprayBottle || right || __instance.playerHeldBy == null || spraying(__instance)) return;
            float extra = G(KShake) - 0.15f;
            shake(__instance) = Mathf.Clamp01(shake(__instance) + extra);
        }

        public static void AfterEquip(SprayPaintItem __instance)
        {
            try
            {
                if (__instance.isWeedKillerSprayBottle || !__instance.IsOwner || __instance.playerHeldBy != Me) return;
                if (myColor != -1 || Mathf.Abs(mySize - 1f) > 0.01f) Send(__instance);
            }
            catch { }
        }

        private static InputAction interact;
        private static bool ErasePressed()
        {
            try
            {
                if (interact == null) interact = IngamePlayerSettings.Instance.playerInput.actions.FindAction("Interact", false);
                return interact != null && interact.IsPressed();
            }
            catch { return false; }
        }

        public static bool BeforeSpray(SprayPaintItem __instance, ref bool __result)
        {
            try
            {
                if (__instance.isWeedKillerSprayBottle || !ErasePressed() || !GB(KErase)) return true;
                var cam = Me != null ? Me.gameplayCamera : null;
                if (cam == null) return true;
                __result = true;
                var ray = new Ray(cam.transform.position + cam.transform.forward, cam.transform.forward);
                if (!Physics.Raycast(ray, out var hit, 7f, paintMask(__instance), QueryTriggerInteraction.Collide)) { __result = false; return false; }
                float rad = 0.35f * State(__instance).size;
                Erase(hit.point, rad);
                var nm = NetworkManager.Singleton;
                var p = hit.point;
                if (nm != null && nm.IsServer) Messages.SendToClients(MsgErase, 32, w => { w.WriteValueSafe(p); w.WriteValueSafe(rad); });
                else Messages.SendToHost(MsgErase, 32, w => { w.WriteValueSafe(p); w.WriteValueSafe(rad); });
                return false;
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Sprühdose: " + e.Message); return true; }
        }

        private static void Erase(Vector3 pos, float rad)
        {
            int n = 0;
            float r2 = rad * rad;
            foreach (var d in SprayPaintItem.sprayPaintDecals)
            {
                if (d == null || !d.activeSelf) continue;
                // Decal sitzt 0,1 m vor der Wand -> Abstand zur Projektionsachse messen
                var t = d.transform;
                var to = pos - t.position;
                var along = Vector3.Dot(to, t.forward);
                if (along < -0.3f || along > 0.6f) continue;
                if ((to - t.forward * along).sqrMagnitude <= r2) { d.SetActive(false); n++; }
            }
        }

        // Farbe der Dose vor dem Malen setzen (falls Nachricht vor dem Spawn kam) und Größe/Sichtweite danach
        public static void BeforeAdd(SprayPaintItem __instance)
        {
            if (__instance.isWeedKillerSprayBottle || __instance.NetworkObject == null) return;
            if (cans.TryGetValue(__instance.NetworkObjectId, out var s) && s.color >= 0 && matIndex(__instance) != s.color) SetColor(__instance, s.color);
        }

        // 0.71 KOS-9: Decal-Material in der Signaturfarbe (einmal je Farbe gebaut)
        private static readonly Dictionary<string, Material> tinted = new Dictionary<string, Material>();
        private static Material Tinted(Material src, Color c)
        {
            string key = src.GetInstanceID() + "/" + ColorUtility.ToHtmlStringRGB(c);
            if (tinted.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(src) { name = "LFSignatur" + ColorUtility.ToHtmlStringRGB(c) };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", c * 0.2f);
            Object.DontDestroyOnLoad(m);
            return tinted[key] = m;
        }

        public static void AfterAdd(SprayPaintItem __instance, bool __result)
        {
            if (!__result || __instance.isWeedKillerSprayBottle) return;
            try
            {
                var dp = lastDecal(__instance);
                if (dp == null) return;
                CanState s = null;
                if (__instance.NetworkObject != null) cans.TryGetValue(__instance.NetworkObjectId, out s);
                float size = s != null ? s.size : 1f;
                if (s != null && s.color == -2) { var sc = Signature.Of(__instance.playerHeldBy); if (sc.HasValue && dp.material != null) dp.material = Tinted(dp.material, sc.Value); }
                var b = baseSize == Vector3.zero ? dp.size : baseSize;
                if (baseSize == Vector3.zero) baseSize = dp.size;
                dp.size = new Vector3(b.x * size, b.y * size, b.z);
                dp.drawDistance = drawDistance.Value;
            }
            catch { }
        }
    }
}

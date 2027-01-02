// Leuchtfackel (Skill AUS-11, eigener Code): rote Signalfackel aus der Sauerstoffflasche auf dem Rücken.
// Taste (Standard L) oder Jarvis („Leuchtfackel!“, „mach auf mich aufmerksam“). Je Stufe eine Fackel pro Landung, Klassik-Modus = 3.
// Richtung = Achse der Flasche (Rücken-Knochen, also mit Ducken und Blickneigung), dazu bis zu 5° Zufall.
// Draußen: hoch, kurzer Bogen, dann langsames Sinken; nach 25 s geht sie in der Luft aus. Wo sie anstößt (Decke, Wand, Baum),
// bleibt sie stecken, fällt später ab oder gleich zurück und brennt am Boden weiter. Abschuss und Einschlag knallen und locken Monster an.
// Netz: Client -> Host "flare.req" (Ort, Achse), Host zählt mit und rechnet die ganze Bahn samt Einschlägen einmal aus -> alle
// "flare.fire". Jeder spielt nur diese Punkte ab, darum fliegt die Fackel überall gleich. Lärm für Monster meldet nur der Host.

using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using LethalFlow.Modules.Gameplay.Shadow;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class Flare
    {
        internal const string Skill = "AUS-11";
        internal const float Burn = 25f;
        private const float Speed = 34f, Gravity = 9.81f, Step = 0.04f, Spread = 5f;
        private const float NoiseRange = 50f, NoiseLoud = 2f;   // Hund: greift bis 36 m direkt an, weiter weg wird er misstrauisch
        private static ConfigEntry<float> bright, volume;
        private static readonly Dictionary<string, int> used = new Dictionary<string, int>();   // Host: verschossen seit der Landung
        private static float nextPress, voiceUntil;

        internal static float Bright => bright.Value;
        internal static float Volume => volume.Value;
        // Default, Room, Terrain, Vehicle (wie das Spiel bei Sichtlinien) und Geländer
        internal static int Solid => StartOfRound.Instance.collidersAndRoomMaskAndDefault | 1 << 28;

        internal struct Point { public float T; public Vector3 P; }

        internal sealed class Shot
        {
            public int Who; public byte World;
            public readonly List<Point> Path = new List<Point>(), Hits = new List<Point>();
        }

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            const string S = "Leuchtfackel";
            bright = c.Bind(S, "Fackel-Helligkeit", 1f, new ConfigDescription("Wie hell Leuchtfackeln die Umgebung beleuchten.", new AcceptableValueRange<float>(0.2f, 4f)));
            volume = c.Bind(S, "Fackel-Lautstärke", 0.8f, new ConfigDescription("Knall und Zischen der Leuchtfackeln, nur bei dir. Monster hören sie immer gleich laut.", new AcceptableValueRange<float>(0f, 1f)));
            var key = Menu.FlowKeys.Register("leuchtfackel", "Leuchtfackel", "Schießt eine rote Leuchtfackel aus der Flasche auf deinem Rücken. Monster hören den Knall.", "Spieler", "<Keyboard>/l").Action;
            key.performed += _ => { try { KeyPressed(); } catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Leuchtfackel: " + e); } };

            Messages.OnHost("flare.req", (sender, r) =>
            {
                r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out Vector3 axis);
                HostFire(sender, PlayerOf(sender), pos, axis);
            });
            Messages.On("flare.fire", r => { var s = Read(r, out int left); Launched(s, left); });
            Messages.On("flare.no", r => Empty());
            Messages.OnReset += () => { used.Clear(); voiceUntil = 0f; FlareShow.Clear(); };
            LethalFlowPlugin.H.Patch(AccessTools.Method(typeof(StartOfRound), nameof(StartOfRound.StartGame)), postfix: new HarmonyMethod(typeof(Flare), nameof(NewDay)));
            Skills.SkillLogic.MarkDone(Skill);
            LethalFlowPlugin.Log.LogInfo("Leuchtfackel: aktiv (Taste im Reiter Tasten).");
        }

        // StartGame läuft nur beim Host: neue Landung = neuer Tag
        private static void NewDay() => used.Clear();

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        private static PlayerControllerB PlayerOf(ulong clientId)
        {
            var sor = StartOfRound.Instance;
            return sor != null && sor.ClientPlayerList.TryGetValue(clientId, out int i) && i >= 0 && i < sor.allPlayerScripts.Length ? sor.allPlayerScripts[i] : null;
        }

        // ================= Auslösen =================
        private static void KeyPressed()
        {
            var me = Me;
            if (me == null || !me.isPlayerControlled || me.isPlayerDead || me.isTypingChat || me.inTerminalMenu) return;
            if (me.quickMenuManager != null && me.quickMenuManager.isMenuOpen) return;
            if (Time.unscaledTime < nextPress || !Skills.Skills.Has(Skill)) return;
            nextPress = Time.unscaledTime + 0.25f;   // nur gegen Prellen, kein Abklingen
            var no = Fire(me);
            if (no != null) Jarvis.ShipLog.Say(no);
        }

        /// <summary>Jarvis-Befehl: Antwort oder "" (dann antwortet Jarvis, sobald der Host die Fackel gezündet hat).</summary>
        internal static string Command(PlayerControllerB me)
        {
            var no = Jarvis.Commands.Lock(Skill) ?? Fire(me);
            if (no != null) return no;
            voiceUntil = Time.unscaledTime + 4f;
            if (HostSync.IsHost) Answer();
            return "";
        }

        /// <summary>Zündet die eigene Fackel. Rückgabe: Grund, warum es hier nicht geht, sonst null.</summary>
        private static string Fire(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            if (sor == null || me == null || me.isPlayerDead) return "";
            if (sor.inShipPhase || (!sor.shipHasLanded && !sor.shipIsLeaving)) return L.J("Im All zünden wir keine Leuchtfackel.", "We don't light a flare in space.");
            if (me.isInHangarShipRoom) return L.J("Nicht hier im Schiff. Geh erst nach draußen.", "Not in here. Leave the ship first.");
            Tank(me, out var pos, out var axis);
            if (HostSync.IsHost) HostFire(NetworkManager.ServerClientId, me, pos, axis);
            else Messages.SendToHost("flare.req", 32, w => { w.WriteValueSafe(pos); w.WriteValueSafe(axis); });
            return null;
        }

        /// <summary>Oberes Ende der Sauerstoffflasche und ihre Achse. Der obere Rücken-Knochen macht Ducken und Blickneigung mit.</summary>
        internal static void Tank(PlayerControllerB p, out Vector3 pos, out Vector3 axis)
        {
            var body = p.transform;
            axis = body.up;
            var chest = body.position + body.up * 1.4f;
            if (p.upperSpine != null && p.lowerSpine != null)
            {
                chest = p.upperSpine.position;
                // Welche Achse des Knochens am Rücken entlang läuft, zeigt die Richtung vom unteren zum oberen Knochen
                var along = chest - p.lowerSpine.position;
                float best = 0f;
                foreach (var a in new[] { p.upperSpine.up, p.upperSpine.forward, p.upperSpine.right })
                {
                    float d = Vector3.Dot(a, along);
                    if (Mathf.Abs(d) > best) { best = Mathf.Abs(d); axis = a * Mathf.Sign(d); }
                }
            }
            var back = Vector3.ProjectOnPlane(-body.forward, axis).normalized;
            pos = chest + axis * 0.35f + back * 0.25f;
            // Rücken an der Wand: nicht hinter der Wand starten
            if (Physics.Linecast(chest, pos, Solid, QueryTriggerInteraction.Ignore)) pos = chest;
        }

        // ================= Host =================
        private static void HostFire(ulong sender, PlayerControllerB p, Vector3 pos, Vector3 axis)
        {
            var sor = StartOfRound.Instance;
            if (p == null || p.isPlayerDead || sor == null || sor.inShipPhase) return;
            string who = Skills.Skills.KeyOf(p);
            used.TryGetValue(who, out int n);
            int left = Skills.Skills.Level(Skill, p) - n - 1;
            if (left < 0)
            {
                if (sender == NetworkManager.ServerClientId) Empty();
                else Messages.SendToClient(sender, "flare.no", 4, w => w.WriteValueSafe((byte)0));
                return;
            }
            if (!((pos - p.transform.position).sqrMagnitude < 100f) || !(axis.sqrMagnitude > 0.5f)) Tank(p, out pos, out axis);
            used[who] = n + 1;
            // Zufall gleichmäßig in einem Kegel um die Achse
            var dir = Quaternion.AngleAxis(Spread * Mathf.Sqrt(UnityEngine.Random.value), Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), axis) * Side(axis)) * axis.normalized;
            var s = new Shot { Who = (int)p.playerClientId, World = ShadowWorld.World(p) };
            Fly(s, pos, dir);
            LethalFlowPlugin.Log.LogInfo($"Leuchtfackel: {p.playerUsername} ab {pos}, Richtung {dir} ({Vector3.Angle(dir, Vector3.up):0}° zur Senkrechten), höchster Punkt +{s.Path.Max(x => x.P.y) - pos.y:0.0} m, "
                + $"Einschläge {string.Join(", ", s.Hits.Select(h => $"{h.T:0.0} s {h.P}"))}, Ende {s.Path[s.Path.Count - 1].T:0.0} s {s.Path[s.Path.Count - 1].P}, übrig {left}.");
            Messages.SendToClients("flare.fire", 24 + 16 * (s.Path.Count + s.Hits.Count), w => Write(w, s, left));
            Launched(s, left);
        }

        private static Vector3 Side(Vector3 axis) => Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;

        /// <summary>Host: Monster hören Abschuss und Einschlag. In der Schattenwelt hört die normale Welt nichts.</summary>
        internal static void Noise(Vector3 pos, byte world)
        {
            if (HostSync.IsHost && world == 0 && RoundManager.Instance != null) RoundManager.Instance.PlayAudibleNoise(pos, NoiseRange, NoiseLoud);
        }

        /// <summary>Host: ganze Bahn mit allen Einschlägen vorausrechnen.</summary>
        private static void Fly(Shot s, Vector3 pos, Vector3 dir)
        {
            var path = s.Path;
            var v = dir * Speed;
            float t = 0f, sink = -1f, floor = pos.y - 200f;
            bool dropping = false;   // nach einem Einschlag: fällt normal statt zu schweben
            path.Add(new Point { T = 0f, P = pos });
            while (t < Burn && pos.y > floor)
            {
                v.y -= Gravity * Step;
                if (!dropping && v.y < 0f)
                {
                    if (sink < 0f)
                    {
                        // Gipfel: so langsam sinken, dass sie über dem Boden ausgeht
                        float h = Physics.Raycast(pos, Vector3.down, out var g, 300f, Solid, QueryTriggerInteraction.Ignore) ? g.distance : 60f;
                        sink = Mathf.Clamp((h - 5f) / (Burn - t), 0.4f, 2.4f);
                    }
                    v.y = Mathf.Max(v.y, -sink);
                    float drag = Mathf.Exp(-Step / 1.5f);
                    v.x *= drag; v.z *= drag;
                }
                else if (dropping) v.y = Mathf.Max(v.y, -15f);
                var move = v * Step;
                if (!Physics.Raycast(pos, move, out var hit, move.magnitude + 0.05f, Solid, QueryTriggerInteraction.Ignore))
                {
                    pos += move; t += Step;
                    if (t - path[path.Count - 1].T >= 0.119f) path.Add(new Point { T = t, P = pos });
                    continue;
                }
                float speed = v.magnitude;
                t += Step * Mathf.Clamp01(hit.distance / Mathf.Max(0.001f, move.magnitude));
                pos = hit.point + hit.normal * 0.06f;
                path.Add(new Point { T = t, P = pos });
                if (speed > 2f && s.Hits.Count < 4) s.Hits.Add(new Point { T = t, P = pos });
                if (hit.normal.y > 0.6f) break;   // liegt am Boden
                float roll = dropping ? 1f : UnityEngine.Random.value;
                if (roll < 0.45f) break;          // steckt bis zum Schluss
                if (roll < 0.75f)                 // steckt erst und fällt dann ab
                {
                    t = Mathf.Min(Burn, t + UnityEngine.Random.Range(2f, 9f));
                    path.Add(new Point { T = t, P = pos });
                }
                dropping = true;
                v = hit.normal * 0.6f;
            }
            path.Add(new Point { T = Mathf.Max(t, Burn), P = pos });
        }

        // ================= Netz =================
        private static void Write(FastBufferWriter w, Shot s, int left)
        {
            w.WriteValueSafe(s.Who); w.WriteValueSafe(s.World); w.WriteValueSafe(left);
            foreach (var l in new[] { s.Path, s.Hits })
            {
                w.WriteValueSafe(l.Count);
                foreach (var p in l) { w.WriteValueSafe(p.T); w.WriteValueSafe(p.P); }
            }
        }

        private static Shot Read(FastBufferReader r, out int left)
        {
            var s = new Shot();
            r.ReadValueSafe(out s.Who); r.ReadValueSafe(out s.World); r.ReadValueSafe(out left);
            foreach (var l in new[] { s.Path, s.Hits })
            {
                r.ReadValueSafe(out int n);
                for (int i = 0; i < n; i++) { Point p; r.ReadValueSafe(out p.T); r.ReadValueSafe(out p.P); l.Add(p); }
            }
            return s;
        }

        // ================= Alle =================
        private static int leftNow = -1;   // letzte Antwort des Hosts auf die eigene Fackel, -1 = leer

        private static void Launched(Shot s, int left)
        {
            FlareShow.Add(s);
            var me = Me;
            if (me == null || s.Who != (int)me.playerClientId) return;
            leftNow = left;
            Answer();
        }

        private static void Empty()
        {
            leftNow = -1;
            voiceUntil = 0f;
            Jarvis.ShipLog.Say(L.J("Keine Leuchtfackeln mehr für heute.", "No flares left for today."));
        }

        // Nur auf den Sprachbefehl hin; mit der Taste bleibt Jarvis still
        private static void Answer()
        {
            if (Time.unscaledTime > voiceUntil || leftNow < 0) return;
            voiceUntil = 0f;
            Jarvis.ShipLog.Say(leftNow == 0 ? L.J("Leuchtfackel ist gezündet. Das war die letzte für heute.", "Flare is lit. That was the last one for today.")
                : L.J($"Leuchtfackel ist gezündet. Noch {leftNow} übrig.", $"Flare is lit. {leftNow} left."));
        }
    }
}

// Jarvis: Blackbox (eigener Code, 0.18).
// Jeder PC hält die letzten 10 Sekunden des eigenen Mikrofons im Arbeitsspeicher (Ringpuffer, nichts auf der Festplatte).
// Beim eigenen Tod: Aufnahme auf 8 kHz / 8 Bit (µ-law, ca. 80 KB) packen und in Stücken an den Host schicken.
// Der Host meldet allen: "Für Spieler X gibt es eine Blackbox". Wer nah an Xs Leiche steht, wird von seinem Jarvis gefragt,
// ob er die letzte Aufnahme hören will. Bei Ja schickt der Host die Aufnahme, sie wird mit Funk-Rauschen abgespielt.
// Keine Leiche, keine Blackbox. Rückkehr in den Orbit löscht alles.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using LethalFlow.Net;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Jarvis
{
    internal static class Blackbox
    {
        private const int Rate = 16000, Seconds = 10, OutRate = 8000, Chunk = 1000;

        // ---------- Ringpuffer (Dissonance-Thread schreibt, Spiel-Thread liest) ----------
        private static readonly short[] ring = new short[Rate * Seconds];
        private static int pos;
        private static bool full;
        private static readonly object ringLock = new object();

        internal static void Write(short[] s, int n)
        {
            if (Jarvis.CfgBlackboxRecord == null || !Jarvis.CfgBlackboxRecord.Value) return;
            lock (ringLock)
            {
                for (int i = 0; i < n; i++)
                {
                    ring[pos++] = s[i];
                    if (pos >= ring.Length) { pos = 0; full = true; }
                }
            }
        }

        private static byte[] Snapshot()
        {
            short[] lin;
            lock (ringLock)
            {
                int len = full ? ring.Length : pos;
                lin = new short[len];
                if (full)
                {
                    Array.Copy(ring, pos, lin, 0, ring.Length - pos);
                    Array.Copy(ring, 0, lin, ring.Length - pos, pos);
                }
                else Array.Copy(ring, 0, lin, 0, pos);
            }
            var o = new byte[lin.Length / 2];
            for (int i = 0; i < o.Length; i++) o[i] = MuLaw((short)((lin[2 * i] + lin[2 * i + 1]) / 2));
            return o;
        }

        private static float uploadAt = -1f;

        private static void ClearRing() { lock (ringLock) { pos = 0; full = false; } }

        // ---------- µ-law (G.711) ----------
        private static byte MuLaw(short pcm)
        {
            const int Bias = 0x84, Clip = 32635;
            int sign = (pcm >> 8) & 0x80;
            int s = sign != 0 ? -pcm : pcm;
            if (s > Clip) s = Clip;
            s += Bias;
            int exp = 7;
            for (int mask = 0x4000; (s & mask) == 0 && exp > 0; mask >>= 1) exp--;
            int man = (s >> (exp + 3)) & 0x0F;
            return (byte)~(sign | (exp << 4) | man);
        }

        private static float UnMuLaw(byte b)
        {
            b = (byte)~b;
            int sign = b & 0x80, exp = (b >> 4) & 0x07, man = b & 0x0F;
            int s = ((man << 3) + 0x84) << exp;
            s -= 0x84;
            return (sign != 0 ? -s : s) / 32768f;
        }

        // ---------- Zustand ----------
        private static readonly Dictionary<ulong, byte[]> hostStore = new Dictionary<ulong, byte[]>();       // nur Host
        private static readonly Dictionary<ulong, (byte[] buf, int got)> incoming = new Dictionary<ulong, (byte[], int)>(); // Host: Uploads, Client: Downloads
        private static readonly HashSet<ulong> available = new HashSet<ulong>();
        private static readonly HashSet<ulong> offered = new HashSet<ulong>();
        private static bool wasDead, wasOrbit = true;
        private static ulong waitingFor = ulong.MaxValue;

        internal static void Install()
        {
            Messages.OnHost("jarvis.bbup", (sender, r) =>
            {
                r.ReadValueSafe(out int total);
                r.ReadValueSafe(out int offset);
                r.ReadValueSafe(out byte[] data, default(FastBufferWriter.ForPrimitives));
                if (Assemble(sender, total, offset, data, out var done)) HostStore(sender, done);
            });
            Messages.On("jarvis.bbhas", r =>
            {
                r.ReadValueSafe(out ulong id);
                available.Add(id);
            });
            Messages.OnHost("jarvis.bbget", (sender, r) =>
            {
                r.ReadValueSafe(out ulong id);
                if (!hostStore.TryGetValue(id, out var rec)) return;
                SendTo(sender, id, rec);
                ShareWithOwner(id, rec, sender);
            });
            Messages.On("jarvis.bbdata", r =>
            {
                r.ReadValueSafe(out ulong id);
                r.ReadValueSafe(out int total);
                r.ReadValueSafe(out int offset);
                r.ReadValueSafe(out byte[] data, default(FastBufferWriter.ForPrimitives));
                if (Assemble(id, total, offset, data, out var done)) Got(id, done);
            });
            Messages.OnReset += Reset;
        }

        private static void Reset()
        {
            hostStore.Clear(); incoming.Clear(); available.Clear(); offered.Clear(); remnantOffered.Clear();
            waitingFor = ulong.MaxValue; wasDead = false;
        }

        private static bool Assemble(ulong key, int total, int offset, byte[] data, out byte[] done)
        {
            done = null;
            if (total <= 0 || total > 200000 || data == null || offset < 0 || offset + data.Length > total) return false;
            if (!incoming.TryGetValue(key, out var st)|| st.buf.Length != total) st = (new byte[total], 0);
            Array.Copy(data, 0, st.buf, offset, data.Length);
            st.got += data.Length;
            incoming[key] = st;
            if (st.got < total) return false;
            incoming.Remove(key);
            done = st.buf;
            return true;
        }

        private static IEnumerator SendChunks(byte[] rec, Action<int, int, byte[]> send)
        {
            for (int off = 0; off < rec.Length; off += Chunk)
            {
                int n = Math.Min(Chunk, rec.Length - off);
                var part = new byte[n];
                Array.Copy(rec, off, part, 0, n);
                send(rec.Length, off, part);
                if ((off / Chunk) % 4 == 3) yield return null; // nicht alles in einem Frame
            }
        }

        private static void SendTo(ulong client, ulong id, byte[] rec) =>
            JarvisBehaviour.Instance?.StartCoroutine(SendChunks(rec, (total, off, part) =>
                Messages.SendToClient(client, "jarvis.bbdata", 32 + part.Length, w => { w.WriteValueSafe(id); w.WriteValueSafe(total); w.WriteValueSafe(off); w.WriteValueSafe(part, default(FastBufferWriter.ForPrimitives)); })));

        /// <summary>0.19.1: Der Tote (schaut zu) hört seine eigene Aufnahme mit, wenn jemand sie abspielt.</summary>
        private static void ShareWithOwner(ulong owner, byte[] rec, ulong requester)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || owner == requester) return;
            var p = Names.Players().FirstOrDefault(x => x.actualClientId == owner);
            if (p == null || !p.isPlayerDead) return;
            if (owner == nm.LocalClientId) Got(owner, rec);
            else if (nm.ConnectedClientsIds.Contains(owner)) SendTo(owner, owner, rec);
        }

        private static void HostStore(ulong player, byte[] rec)
        {
            hostStore[player] = rec;
            available.Add(player);
            Messages.SendToClients("jarvis.bbhas", 16, w => w.WriteValueSafe(player));
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Blackbox von Spieler {player} gespeichert ({rec.Length / 1000} KB).");
        }

        // ---------- jede halbe Sekunde aus JarvisBehaviour ----------
        internal static void Tick(JarvisBehaviour j)
        {
            var me = JarvisBehaviour.Local;
            var nm = NetworkManager.Singleton;
            if (me == null || nm == null) return;

            bool orbit = Commands.InOrbit;
            if (orbit && !wasOrbit) { Reset(); ClearRing(); } // Runde vorbei: alles weg
            wasOrbit = orbit;

            // eigener Tod: Aufnahme hochladen
            bool dead = me.isPlayerDead;
            // 0.30: mit Modul "Letzter Schrei" wartet die Aufnahme so lange, wie die anderen dich nach dem Tod noch hören
            if (dead && !wasDead && !orbit && Jarvis.CfgBlackboxRecord.Value) uploadAt = Time.unscaledTime + Gameplay.Death.LastScream.Seconds;
            if (!dead || orbit) uploadAt = -1f;
            if (uploadAt > 0f && Time.unscaledTime >= uploadAt)
            {
                uploadAt = -1f;
                var rec = Snapshot();
                ClearRing();
                if (rec.Length > OutRate) // mindestens 1 Sekunde
                {
                    if (nm.IsServer) HostStore(nm.LocalClientId, rec);
                    else j.StartCoroutine(SendChunks(rec, (total, off, part) =>
                        Messages.SendToHost("jarvis.bbup", 24 + part.Length, w => { w.WriteValueSafe(total); w.WriteValueSafe(off); w.WriteValueSafe(part, default(FastBufferWriter.ForPrimitives)); })));
                }
            }
            wasDead = dead;

            // Leiche in der Nähe?
            if (dead || orbit || Dialog.Active || j.Busy || World.DogNear(me)) return;
            var body = Jarvis.CfgBlackboxOffer.Value && available.Count > 0 && Sk("CRW-4") ? NearBody(me, available.Where(id => !offered.Contains(id))) : null;
            if (body != null)
            {
                offered.Add(body.actualClientId);
                Offer(j, body);
                return;
            }
            // 0.21: Leichen früherer Crews (Fundstücke) haben auch eine Blackbox (Skill-Tree: "Echo der Toten" CRW-3)
            // 0.77.8: Jarvis sagt beim Fund einer fremden Leiche immer etwas, auch ohne Skill und ohne eigene Tote
            var old = RemnantBlackbox.Near(me, remnantOffered);
            if (old == null) return;
            if (Story.LeftBehind.TryOffer(j, old)) return;   // 0.78: Drei Crewmates auf Embrion
            remnantOffered.Add(old.NetworkObjectId);
            if (Sk("CRW-3") && Jarvis.CfgBlackboxOffer.Value) OfferRemnant(j, old);
            else j.SayText(ForeignLine());
        }

        private static readonly string[][] foreign =
        {
            new[] { "Seine Crew hat ihn wohl zurückgelassen.", "His crew must have left him behind." },
            new[] { "Der gehört nicht zu uns. Seine Crew hat ihn wohl zurückgelassen.", "He's not one of ours. His crew must have left him behind." },
            new[] { "Eine frühere Crew. Die haben es wohl nicht mehr zum Schiff geschafft.", "An earlier crew. They didn't make it back to the ship." },
        };
        private static string ForeignLine() { var l = foreign[UnityEngine.Random.Range(0, foreign.Length)]; return L.J(l[0], l[1]); }

        private static readonly HashSet<ulong> remnantOffered = new HashSet<ulong>();

        private static void OfferRemnant(JarvisBehaviour j, Gameplay.Remnants.RemnantBody body)
        {
            Dialog.Ask(ans => Ship.IsYes(ans) || ans.Contains("blackbox") || ans.Contains("aufnahme") || ans.Contains("abspielen") ? RemnantBlackbox.Play(j, body) : null);
            j.SayText(L.J("Seine Crew hat ihn wohl zurückgelassen. Ich empfange noch ein sehr altes, schwaches Signal. Willst du es hören?", "His crew must have left him behind. I'm still picking up a very old, weak signal. Do you want to hear it?"));
        }

        private static PlayerControllerB NearBody(PlayerControllerB me, IEnumerable<ulong> ids)
        {
            var set = new HashSet<ulong>(ids);
            if (set.Count == 0) return null;
            Vector3 p = me.transform.position;
            foreach (var db in Object.FindObjectsOfType<DeadBodyInfo>())
            {
                if (db == null || db.playerScript == null || db.playerScript == me || !set.Contains(db.playerScript.actualClientId)) continue;
                Vector3 bp = db.bodyParts != null && db.bodyParts.Length > 0 && db.bodyParts[0] != null ? db.bodyParts[0].position : db.transform.position;
                if (Vector3.Distance(p, bp) <= 3.5f) return db.playerScript;
            }
            return null;
        }

        private static void Offer(JarvisBehaviour j, PlayerControllerB dead)
        {
            ulong id = dead.actualClientId;
            Dialog.Ask(ans => Ship.IsYes(ans) || ans.Contains("blackbox") || ans.Contains("aufnahme") || ans.Contains("abspielen") ? Request(id) : null);
            j.SayText(L.J($"Ich empfange ein schwaches Signal von der KI von {Names.SpokenName(dead)}. Willst du die letzte Aufnahme hören?", $"I'm picking up a weak signal from {Names.SpokenName(dead)}'s AI. Do you want to hear the last recording?"));
        }

        /// <summary>Befehl "Jarvis, Blackbox" / "Aufnahme abspielen" in der Nähe einer Leiche.</summary>
        internal static string Command(PlayerControllerB me)
        {
            if (!Jarvis.CfgBlackboxOffer.Value) return L.J("Die Blackbox ist bei dir abgeschaltet.", "The black box is switched off for you.");
            var body = Sk("CRW-4") ? NearBody(me, available) : null;
            if (body == null)
            {
                var old = Sk("CRW-3") ? RemnantBlackbox.Near(me, null) : null;
                if (old == null && Skills.Skills.Active && !Skills.Skills.Has("CRW-4") && NearBody(me, available) != null) return Commands.Lock("CRW-4");
                if (old == null) return L.J("Ich empfange hier kein Signal.", "I'm not picking up any signal here.");
                remnantOffered.Add(old.NetworkObjectId);
                return JarvisBehaviour.Instance != null ? RemnantBlackbox.Play(JarvisBehaviour.Instance, old) : L.J("Kein Signal.", "No signal.");
            }
            offered.Add(body.actualClientId);
            return Request(body.actualClientId);
        }

        private static string Request(ulong id)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return L.J("Kein Signal.", "No signal.");
            if (nm.IsServer)
            {
                if (!hostStore.TryGetValue(id, out var rec)) return L.J("Das Signal ist weg.", "The signal is gone.");
                Got(id, rec);
                ShareWithOwner(id, rec, nm.LocalClientId);
            }
            else
            {
                waitingFor = id;
                Messages.SendToHost("jarvis.bbget", 16, w => w.WriteValueSafe(id));
            }
            return ""; // still: die Aufnahme selbst ist die Antwort
        }

        // Skill-Tree: ohne aktiven Baum gilt alles als freigeschaltet
        private static bool Sk(string id) => !Skills.Skills.Active || Skills.Skills.Has(id);

        private static void Got(ulong id, byte[] rec)
        {
            waitingFor = ulong.MaxValue;
            // Skill-Tree: ohne "Klare Frequenz" (CRW-5) nur die letzten 5 s und doppelt so viele Aussetzer
            bool clear = Sk("CRW-5");
            if (!clear && rec.Length > OutRate * 5) { var cut = new byte[OutRate * 5]; Array.Copy(rec, rec.Length - cut.Length, cut, 0, cut.Length); rec = cut; }
            var s = new float[rec.Length];
            var rnd = new System.Random(rec.Length);
            float peak = 0f;
            for (int i = 0; i < rec.Length; i++)
            {
                float v = UnMuLaw(rec[i]);
                if (Math.Abs(v) > peak) peak = Math.Abs(v);
                s[i] = v;
            }
            float gain = peak > 0.02f ? Mathf.Min(0.8f / peak, 6f) : 1f; // leise Aufnahmen anheben
            for (int i = 0; i < s.Length; i++)
            {
                float noise = ((float)rnd.NextDouble() * 2f - 1f) * 0.035f;
                // kurze Aussetzer wie bei schlechtem Empfang
                int ph = (i / 1200) % 23;
                if (ph == 7 || (!clear && ph == 18)) s[i] *= 0.15f;
                s[i] = Mathf.Clamp(s[i] * gain + noise, -1f, 1f);
            }
            LethalFlowPlugin.Log.LogInfo($"[Jarvis] Blackbox wird abgespielt ({s.Length / (float)OutRate:0.0} s, Pegel {peak:0.000}).");
            JarvisBehaviour.Instance?.PlayRecording(s, OutRate);
        }
    }
}

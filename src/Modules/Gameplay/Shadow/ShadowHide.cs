// LethalFlow – Schattenwelt (1.6.2): Objekte nur auf dem eigenen PC ausblenden (Bild, Licht, Ton, Schrift-Flächen, Scan).
// Alles umkehrbar, die Objekte selbst laufen für alle anderen unverändert weiter.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LethalFlow.Modules.Gameplay.Shadow
{
    internal sealed class ShadowHide
    {
        private static readonly List<ShadowHide> all = new List<ShadowHide>();
        private static bool hooked;

        private readonly HashSet<Renderer> rends = new HashSet<Renderer>();
        private readonly HashSet<Light> lights = new HashSet<Light>();
        private readonly HashSet<AudioSource> sounds = new HashSet<AudioSource>();
        private readonly HashSet<Canvas> canvases = new HashSet<Canvas>();
        private readonly HashSet<Collider> scans = new HashSet<Collider>();
        private readonly Dictionary<DecalProjector, float> decals = new Dictionary<DecalProjector, float>();

        /// <summary>Alles unter root ausblenden. Mehrfach aufrufbar, nimmt dann nur Neues dazu. skip = Teile, die sichtbar bleiben.</summary>
        internal void Hide(Transform root, Func<Component, bool> skip)
        {
            if (root == null) return;
            if (!hooked) { hooked = true; RenderPipelineManager.beginContextRendering += (c, cams) => { for (int i = 0; i < all.Count; i++) all[i].Enforce(); }; }
            if (!all.Contains(this)) all.Add(this);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) if (!r.forceRenderingOff && !skip(r)) { r.forceRenderingOff = true; rends.Add(r); }
            foreach (var l in root.GetComponentsInChildren<Light>(true)) if (l.enabled && !skip(l)) { l.enabled = false; lights.Add(l); }
            foreach (var a in root.GetComponentsInChildren<AudioSource>(true)) if (!a.mute && !skip(a)) { a.mute = true; sounds.Add(a); }
            foreach (var c in root.GetComponentsInChildren<Canvas>(true)) if (c.enabled && !skip(c)) { c.enabled = false; canvases.Add(c); }
            foreach (var d in root.GetComponentsInChildren<DecalProjector>(true)) if (!decals.ContainsKey(d) && !skip(d)) { decals[d] = d.fadeFactor; d.fadeFactor = 0f; }
            foreach (var s in root.GetComponentsInChildren<ScanNodeProperties>(true))
            {
                var c = s.GetComponent<Collider>();
                if (c != null && c.enabled && !skip(c)) { c.enabled = false; scans.Add(c); }
            }
        }

        // Direkt vor dem Zeichnen: Schiffslicht-Animation und Bauchlampen schalten sich jedes Bild selbst wieder ein.
        private void Enforce()
        {
            foreach (var l in lights) if (l != null && l.enabled) l.enabled = false;
        }

        /// <summary>Nur dieses Objekt wieder zeigen (z. B. ein Item, das jemand aus dem Schiff trägt).</summary>
        internal void Release(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (rends.Remove(r)) r.forceRenderingOff = false;
            foreach (var l in go.GetComponentsInChildren<Light>(true)) if (lights.Remove(l)) l.enabled = true;
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true)) if (sounds.Remove(a)) a.mute = false;
            foreach (var c in go.GetComponentsInChildren<Canvas>(true)) if (canvases.Remove(c)) c.enabled = true;
            foreach (var d in go.GetComponentsInChildren<DecalProjector>(true)) if (decals.TryGetValue(d, out var f)) { d.fadeFactor = f; decals.Remove(d); }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) if (scans.Remove(c)) c.enabled = true;
        }

        internal void Show(bool scan = true)
        {
            all.Remove(this);
            foreach (var r in rends) if (r != null) r.forceRenderingOff = false;
            foreach (var l in lights) if (l != null) l.enabled = true;
            foreach (var a in sounds) if (a != null) a.mute = false;
            foreach (var c in canvases) if (c != null) c.enabled = true;
            foreach (var d in decals) if (d.Key != null) d.Key.fadeFactor = d.Value;
            if (scan) foreach (var c in scans) if (c != null) c.enabled = true;
            rends.Clear(); lights.Clear(); sounds.Clear(); canvases.Clear(); decals.Clear(); scans.Clear();
        }
    }
}

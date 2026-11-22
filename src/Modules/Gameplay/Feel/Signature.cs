// Signaturfarbe (0.71, seit 0.82 ohne Skill für alle frei):
//  eigene Farbe für das Namensschild (bei den anderen), die eigenen Leuchtspuren und als extra Farbe der Sprühdose ([T]).
//  dazu ein kurzer Titel unter dem Namen.
// Einstellung pro PC in Modify Flow > LethalFlow > Anzeige & HUD > Signaturfarbe. Weiß = keine eigene Farbe (alles wie vorher).
// Netz: jeder Client schickt seine Farbe + Titel an den Host ("sig.set"), der Host verteilt sie ("sig.one") und schickt
// Nachzüglern den ganzen Stand.

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GameNetcodeStuff;
using LethalFlow.Net;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class Signature
    {
        internal static ConfigEntry<string> color, title;
        private class Entry { public string hex = ""; public string title = ""; }
        private static readonly Dictionary<ulong, Entry> table = new Dictionary<ulong, Entry>();
        private static readonly Dictionary<PlayerControllerB, TextMeshProUGUI> titles = new Dictionary<PlayerControllerB, TextMeshProUGUI>();
        private static bool dirty = true;
        private static float sendAt;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            color = c.Bind("Signaturfarbe", "Farbe", "#FFFFFF", "Deine Farbe für Namensschild, Leuchtspuren und Sprühdose ([T] bis zur letzten Farbe drücken). Weiß = keine eigene Farbe.");
            title = c.Bind("Signaturfarbe", "Titel", "", "Kurzer Titel unter deinem Namen (höchstens 24 Zeichen), leer = kein Titel.");
            color.SettingChanged += (_, __) => Changed();
            title.SettingChanged += (_, __) => Changed();

            Messages.OnHost("sig.set", (sender, r) =>
            {
                r.ReadValueSafe(out string hex); r.ReadValueSafe(out string t);
                Store(sender, hex, t);
                Messages.SendToClients("sig.one", 128, w => Write(w, sender, table[sender]));
                foreach (var kv in table)   // Nachzügler bekommt alle anderen
                    if (kv.Key != sender) { var k = kv.Key; var e = kv.Value; Messages.SendToClient(sender, "sig.one", 128, w => Write(w, k, e)); }
            });
            Messages.On("sig.one", r =>
            {
                r.ReadValueSafe(out ulong id); r.ReadValueSafe(out string hex); r.ReadValueSafe(out string t);
                Store(id, hex, t);
            });
            Messages.OnReset += () => { table.Clear(); titles.Clear(); dirty = true; };

            var go = new GameObject("LFSignaturfarbe");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<Ticker>();
            LethalFlowPlugin.Log.LogInfo("Signaturfarbe: aktiv.");
        }

        private static void Changed() { dirty = true; sendAt = Time.unscaledTime + 0.5f; }

        private static void Write(FastBufferWriter w, ulong id, Entry e) { w.WriteValueSafe(id); w.WriteValueSafe(e.hex ?? ""); w.WriteValueSafe(e.title ?? ""); }

        private static void Store(ulong id, string hex, string t)
        {
            if (!table.TryGetValue(id, out var e)) table[id] = e = new Entry();
            e.hex = (hex ?? "").Length > 9 ? hex.Substring(0, 9) : hex ?? ""; e.title = Clean(t);
        }

        private static string Clean(string t)
        {
            t = (t ?? "").Replace("<", "").Replace(">", "").Trim();
            return t.Length > 24 ? t.Substring(0, 24) : t;
        }

        private static Color? Parse(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            if (!hex.StartsWith("#")) hex = "#" + hex;
            if (!ColorUtility.TryParseHtmlString(hex, out var c)) return null;
            if (c.r > 0.97f && c.g > 0.97f && c.b > 0.97f) return null;   // Weiß = keine eigene Farbe
            c.a = 1f;
            return c;
        }

        private static bool IsMe(PlayerControllerB p) => p != null && GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;

        /// <summary>Eigene Signaturfarbe (null = keine).</summary>
        internal static Color? Mine() => Parse(color.Value);

        /// <summary>Signaturfarbe eines Spielers (null = keine).</summary>
        internal static Color? Of(PlayerControllerB p)
        {
            if (p == null || color == null) return null;
            if (IsMe(p)) return Mine();
            if (!table.TryGetValue(p.actualClientId, out var e)) return null;
            return Parse(e.hex);
        }

        internal static string TitleOf(PlayerControllerB p)
        {
            if (p == null || title == null) return "";
            if (IsMe(p)) return Clean(title.Value);
            return table.TryGetValue(p.actualClientId, out var e) ? e.title : "";
        }

        /// <summary>Aus Nameplates.PlayerUpdate: Namensfarbe und Titel setzen.</summary>
        internal static void ApplyPlate(PlayerControllerB p)
        {
            var txt = p.usernameBillboardText;
            if (txt == null) return;
            var want = Of(p) ?? Color.white;
            if (txt.color != want) txt.color = want;
            string t = TitleOf(p);
            titles.TryGetValue(p, out var tt);
            if (tt == null)
            {
                if (t.Length == 0) return;
                var go = UnityEngine.Object.Instantiate(txt.gameObject, txt.transform.parent, false);
                go.name = "LFTitel";
                foreach (Transform ch in go.transform) UnityEngine.Object.Destroy(ch.gameObject);
                tt = go.GetComponent<TextMeshProUGUI>();
                tt.raycastTarget = false;
                tt.fontSize = txt.fontSize * 0.6f;
                tt.fontStyle = FontStyles.Italic;
                var rt = tt.rectTransform;
                rt.anchoredPosition = txt.rectTransform.anchoredPosition - new Vector2(0f, txt.fontSize * 0.95f);
                titles[p] = tt;
            }
            if (tt.text != t) tt.text = t;
            tt.color = want;
            bool on = t.Length > 0 && txt.enabled;
            if (tt.enabled != on) tt.enabled = on;
        }

        private sealed class Ticker : MonoBehaviour
        {
            private void Update()
            {
                if (!dirty || Time.unscaledTime < sendAt) return;
                var nm = NetworkManager.Singleton;
                var me = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
                if (nm == null || !nm.IsConnectedClient && !nm.IsServer || me == null || !me.isPlayerControlled) return;
                dirty = false;
                string hex = (color.Value ?? "").Trim(), t = Clean(title.Value);
                if (hex.Length > 9) hex = hex.Substring(0, 9);
                if (nm.IsServer)
                {
                    ulong id = nm.LocalClientId;
                    Store(id, hex, t);
                    Messages.SendToClients("sig.one", 128, w => Write(w, id, table[id]));
                }
                else Messages.SendToHost("sig.set", 128, w => { w.WriteValueSafe(hex); w.WriteValueSafe(t); });
            }
        }
    }
}

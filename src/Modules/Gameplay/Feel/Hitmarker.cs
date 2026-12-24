// Gameplay-Modul: Trefferanzeige (0.31, ersetzt Hitmarker 1.2.3 von Zehs)
// Trifft man ein Monster, das sterben kann: kurzes Kreuz in der Bildmitte (rot beim tödlichen Treffer) + Treffer-Ton,
// rechts daneben "Name -1 HP" bzw. "Name erledigt". Optional auch Meldungen, wenn Mitspieler etwas erledigen.
// Original lädt ein AssetBundle mit Skripten aus seiner eigenen DLL – das geht hier nicht, darum baut dieses Modul
// die Anzeige selbst (Bild assets/hitmarker/treffer.png, Ton treffer.wav aus dem Original-Bundle).
// Rein lokal, keine Netzwerk-Daten (wie das Original: Patches auf HitEnemyOnLocalClient / HitEnemyServerRpc / ClientRpc).

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LethalFlow.Modules.Gameplay.Feel
{
    internal static class Hitmarker
    {
        internal static ConfigEntry<bool> showImage, playSound, damageMsg, killMsg, othersKills;
        internal static ConfigEntry<int> imageSize, fontSize;
        internal static ConfigEntry<float> duration, volume;
        internal static Sprite sprite;
        internal static AudioClip sound;

        internal static void Install()
        {
            var c = LethalFlowPlugin.Cfg;
            showImage = c.Bind("Trefferanzeige", "Kreuz zeigen", true, "Bei einem Treffer kurz ein Kreuz in der Bildmitte zeigen (rot, wenn der Treffer tödlich war).");
            imageSize = c.Bind("Trefferanzeige", "Kreuz-Größe", 40, new ConfigDescription("Größe des Kreuzes in Pixeln.", new AcceptableValueRange<int>(10, 100)));
            playSound = c.Bind("Trefferanzeige", "Treffer-Ton", true, "Bei einem Treffer einen kurzen Ton abspielen.");
            volume = c.Bind("Trefferanzeige", "Lautstärke", 1f, new ConfigDescription("Lautstärke des Treffer-Tons.", new AcceptableValueRange<float>(0f, 1f)));
            damageMsg = c.Bind("Trefferanzeige", "Schaden anzeigen", true, "Neben dem Fadenkreuz steht, wie viel Schaden du gemacht hast.");
            killMsg = c.Bind("Trefferanzeige", "Erledigt anzeigen", true, "Meldung, wenn ein Monster erledigt ist.");
            othersKills = c.Bind("Trefferanzeige", "Auch von Mitspielern", false, "Auch melden, wenn ein Mitspieler ein Monster erledigt.");
            duration = c.Bind("Trefferanzeige", "Anzeigedauer (s)", 4f, new ConfigDescription("So lange bleibt eine Meldung stehen (danach 1 s ausblenden).", new AcceptableValueRange<float>(1f, 10f)));
            fontSize = c.Bind("Trefferanzeige", "Schriftgröße", 24, new ConfigDescription("Schriftgröße der Meldungen.", new AcceptableValueRange<int>(10, 60)));

            var dir = Path.Combine(Path.GetDirectoryName(LethalFlowPlugin.Instance.Info.Location), "assets", "hitmarker");
            try
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (ImageConversion.LoadImage(tex, File.ReadAllBytes(Path.Combine(dir, "treffer.png"))))
                {
                    Object.DontDestroyOnLoad(tex);
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    Object.DontDestroyOnLoad(sprite);
                }
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Trefferanzeige: Bild fehlt (" + e.Message + "), nur Text."); }
            try { sound = Wav.Load(Path.Combine(dir, "treffer.wav"), "LFTreffer"); if (sound != null) Object.DontDestroyOnLoad(sound); }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Trefferanzeige: Ton fehlt (" + e.Message + ")."); }

            var h = LethalFlowPlugin.H;
            h.Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyOnLocalClient"), prefix: new HarmonyMethod(typeof(Hitmarker), nameof(OnLocal)) { priority = Priority.First });   // vor dem Faustschlag, der zieht die HP sofort ab
            h.Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyServerRpc"), prefix: new HarmonyMethod(typeof(Hitmarker), nameof(OnServerRpc)));
            h.Patch(AccessTools.Method(typeof(EnemyAI), "HitEnemyClientRpc"), prefix: new HarmonyMethod(typeof(Hitmarker), nameof(OnClientRpc)));
            LethalFlowPlugin.Log.LogInfo("Trefferanzeige: aktiv.");
        }

        private static PlayerControllerB Me => GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;

        private static PlayerControllerB Player(int id)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            return all != null && id >= 0 && id < all.Length ? all[id] : null;
        }

        public static void OnLocal(EnemyAI __instance, int force, PlayerControllerB playerWhoHit)
        {
            if (Shadow.ShadowEnemies.Apart(__instance, playerWhoHit)) return;   // 1.6.3: Monster der anderen Welt, der Schlag zählt nicht
            if (playerWhoHit != null && playerWhoHit == Me) Hit(__instance, force, playerWhoHit);
        }

        // Server-RPC-Prefix läuft beim Host vor der Ausführung (und beim Absender vor dem Senden – dort ist es der lokale Spieler, wird übersprungen)
        public static void OnServerRpc(EnemyAI __instance, int force, int playerWhoHit)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || playerWhoHit < 0) return;
            var p = Player(playerWhoHit);
            if (p != null && p != Me) Hit(__instance, force, p);
        }

        public static void OnClientRpc(EnemyAI __instance, int force, int playerWhoHit)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || playerWhoHit < 0) return;
            var p = Player(playerWhoHit);
            if (p != null && p != Me) Hit(__instance, force, p);
        }

        private static void Hit(EnemyAI enemy, int force, PlayerControllerB by)
        {
            try
            {
                if (enemy == null || enemy.enemyType == null || !enemy.enemyType.canDie || enemy.isEnemyDead || enemy.enemyHP <= 0) return;
                if (Skills.Skills.Active && !Skills.Skills.Has("CRW-12")) return;   // 0.71 Skill Trefferanzeige
                bool mine = by == Me;
                // Faustschläge kommen mit einer Kennzahl statt mit dem Schaden
                bool fist = force == Ideas.Fists.Marker;
                string shown = fist ? Ideas.Fists.EnemyDamage.ToString("0.##") : force.ToString();
                if (fist) force = Ideas.Fists.NextDamage(enemy);
                bool kill = enemy.enemyHP - force <= 0;
                string name = enemy.enemyType.enemyName;
                var ui = HitmarkerUI.Get();
                if (ui == null) return;
                if (mine)
                {
                    if (showImage.Value) ui.Flash(kill);
                    if (playSound.Value && sound != null && HUDManager.Instance != null) HUDManager.Instance.UIAudio.PlayOneShot(sound, volume.Value);
                    if (damageMsg.Value && !kill) ui.Message($"{name} -{shown} HP", Color.white);
                }
                if (kill && killMsg.Value && (mine || othersKills.Value))
                    ui.Message(mine ? L.T($"{name} erledigt", $"{name} killed") : L.T($"{by.playerUsername} hat {name} erledigt", $"{by.playerUsername} killed {name}"), new Color(1f, 0.25f, 0.2f));
            }
            catch (Exception e) { LethalFlowPlugin.Log.LogWarning("Trefferanzeige: " + e.Message); }
        }
    }

    internal sealed class HitmarkerUI : MonoBehaviour
    {
        private static HitmarkerUI inst;
        private Image cross;
        private RectTransform list;
        private Coroutine fade;
        private readonly Queue<TextMeshProUGUI> pool = new Queue<TextMeshProUGUI>();

        internal static HitmarkerUI Get()
        {
            if (inst != null) return inst;
            var go = new GameObject("LFTrefferanzeige");
            DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            inst = go.AddComponent<HitmarkerUI>();
            inst.Build();
            return inst;
        }

        private void Build()
        {
            var cg = new GameObject("Kreuz", typeof(RectTransform));
            cg.transform.SetParent(transform, false);
            cross = cg.AddComponent<Image>();
            cross.sprite = Hitmarker.sprite;
            cross.raycastTarget = false;
            cross.preserveAspect = true;
            if (Hitmarker.sprite == null) cross.enabled = false;
            int sz = Hitmarker.imageSize.Value;
            cross.rectTransform.sizeDelta = new Vector2(sz, sz);
            cross.color = new Color(1f, 1f, 1f, 0f);

            var lg = new GameObject("Meldungen", typeof(RectTransform));
            lg.transform.SetParent(transform, false);
            list = (RectTransform)lg.transform;
            list.anchorMin = list.anchorMax = new Vector2(0.5f, 0.5f);
            list.pivot = new Vector2(0f, 1f);
            list.anchoredPosition = new Vector2(45f, -25f);
            list.sizeDelta = new Vector2(600f, 400f);
            var v = lg.AddComponent<VerticalLayoutGroup>();
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlHeight = true; v.childControlWidth = true;
            v.childForceExpandHeight = false; v.childForceExpandWidth = true;
            v.spacing = 2f;

            TMP_FontAsset font = null;
            try { font = HUDManager.Instance != null && HUDManager.Instance.chatText != null ? HUDManager.Instance.chatText.font : null; } catch { }
            for (int i = 0; i < 12; i++)
            {
                var tg = new GameObject("Meldung", typeof(RectTransform));
                tg.transform.SetParent(list, false);
                var t = tg.AddComponent<TextMeshProUGUI>();
                if (font != null) t.font = font;
                t.fontSize = Hitmarker.fontSize.Value;
                t.raycastTarget = false;
                t.enableWordWrapping = false;
                t.outlineWidth = 0.15f;
                tg.SetActive(false);
                pool.Enqueue(t);
            }
        }

        internal void Flash(bool kill)
        {
            if (cross == null || !cross.enabled) return;
            int sz = Hitmarker.imageSize.Value;
            cross.rectTransform.sizeDelta = new Vector2(sz, sz);
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeCross(kill ? new Color(1f, 0.2f, 0.15f) : Color.white));
        }

        private IEnumerator FadeCross(Color c)
        {
            for (float t = 0f; t < 0.25f; t += Time.deltaTime) { c.a = 1f - t / 0.25f; cross.color = c; yield return null; }
            c.a = 0f; cross.color = c;
        }

        internal void Message(string text, Color color)
        {
            var t = pool.Dequeue();
            pool.Enqueue(t);
            t.fontSize = Hitmarker.fontSize.Value;
            t.text = text;
            t.color = color;
            t.gameObject.SetActive(false);
            t.gameObject.SetActive(true);
            t.transform.SetAsLastSibling();
            StartCoroutine(Life(t, text));
        }

        private IEnumerator Life(TextMeshProUGUI t, string text)
        {
            yield return new WaitForSeconds(Hitmarker.duration.Value);
            var c = t.color;
            for (float x = 0f; x < 1f; x += Time.deltaTime)
            {
                if (t.text != text) yield break;   // schon für eine neue Meldung benutzt
                c.a = 1f - x; t.color = c; yield return null;
            }
            if (t.text == text) t.gameObject.SetActive(false);
        }
    }

    /// <summary>Kleiner WAV-Leser (PCM 8/16/24/32 Bit, Mono/Stereo).</summary>
    internal static class Wav
    {
        internal static AudioClip Load(string path, string name)
        {
            var b = File.ReadAllBytes(path);
            if (b.Length < 44 || b[0] != 'R' || b[8] != 'W') return null;
            int ch = 1, rate = 44100, bits = 16, pos = 12, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
                int len = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0) return null;
            int bps = bits / 8, n = dataLen / bps;
            var f = new float[n];
            for (int i = 0; i < n; i++)
            {
                int o = dataPos + i * bps;
                f[i] = bits == 8 ? (b[o] - 128) / 128f
                     : bits == 16 ? BitConverter.ToInt16(b, o) / 32768f
                     : bits == 24 ? ((b[o] | b[o + 1] << 8 | (sbyte)b[o + 2] << 16) / 8388608f)
                     : BitConverter.ToInt32(b, o) / 2147483648f;
            }
            var clip = AudioClip.Create(name, n / ch, ch, rate, false);
            clip.SetData(f, 0);
            return clip;
        }
    }
}

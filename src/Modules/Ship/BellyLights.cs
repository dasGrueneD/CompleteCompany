// Skill "Panoramaglas" (SCH-2), Teil 2 (0.71): Lampen unter dem Schiff.
// Zwei Strahler unter dem Rumpf leuchten nach unten, solange das Schiff gelandet ist und das Schiffslicht an ist.
// Rein lokal (jeder PC baut sie selbst), keine Netzwerk-Daten. Klassik-Modus: an (wie alle Skills).
// Lage: Elevator-lokal, knapp unter den Boden-Kollidern (Dump analyse/schiff-dump-orbit.md: Unterseite y ≈ -1,2 welt = -1,5 lokal).

using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LethalFlow.Modules.Ship
{
    internal static class BellyLights
    {
        internal static BepInEx.Configuration.ConfigEntry<float> lumen;

        internal static void Install()
        {
            lumen = LethalFlowPlugin.Cfg.Bind("Schiffsfenster", "Lampen unter dem Schiff (Lumen)", 2500f,
                new BepInEx.Configuration.ConfigDescription("Helligkeit der zwei Strahler unter dem Schiff (Skill Panoramaglas). 0 = aus.", new BepInEx.Configuration.AcceptableValueRange<float>(0f, 10000f)));
            var go = new GameObject("LethalFlow.BellyLights") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            LethalFlowPlugin.Log.LogInfo("Lampen unter dem Schiff: aktiv.");
        }

        private sealed class Runner : MonoBehaviour
        {
            private Transform ship;
            private Light[] lamps;
            private HDAdditionalLightData[] hds;
            private float lastLumen = -1f;

            private void Update()
            {
                var sor = StartOfRound.Instance;
                if (sor == null || sor.elevatorTransform == null) return;
                if (ship != sor.elevatorTransform || lamps == null || lamps[0] == null) Build(sor.elevatorTransform);
                bool on = lumen.Value > 0f && sor.shipHasLanded && !sor.inShipPhase && Skills.Skills.Has("SCH-2")
                          && (sor.shipRoomLights == null || sor.shipRoomLights.areLightsOn);
                if (!Mathf.Approximately(lastLumen, lumen.Value)) { lastLumen = lumen.Value; foreach (var h in hds) h.SetIntensity(lumen.Value, LightUnit.Lumen); }
                foreach (var l in lamps) if (l.enabled != on) l.enabled = on;
            }

            private void Build(Transform elevator)
            {
                ship = elevator;
                var pos = new[] { new Vector3(-3.5f, -1.75f, -6.6f), new Vector3(6.5f, -1.75f, -6.6f) };
                lamps = new Light[pos.Length]; hds = new HDAdditionalLightData[pos.Length];
                for (int i = 0; i < pos.Length; i++)
                {
                    var t = new GameObject("LethalFlow Bauchlampe " + (i + 1)).transform;
                    t.SetParent(elevator, false);
                    t.localPosition = pos[i];
                    t.localRotation = Quaternion.Euler(90f, 0f, 0f);   // nach unten
                    var l = t.gameObject.AddComponent<Light>();
                    l.type = LightType.Spot;
                    l.spotAngle = 120f;
                    l.color = new Color(1f, 0.93f, 0.82f);
                    var hd = t.gameObject.AddComponent<HDAdditionalLightData>();
                    hd.SetIntensity(lumen.Value, LightUnit.Lumen);
                    hd.range = 22f;
                    hd.SetSpotAngle(120f);
                    hd.EnableShadows(false);
                    hd.affectsVolumetric = true;
                    l.enabled = false;
                    lamps[i] = l; hds[i] = hd;
                }
                lastLumen = lumen.Value;
            }
        }
    }
}

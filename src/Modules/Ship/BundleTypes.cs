// Schiffsfenster – Skript-Typen für die Asset-Bundles aus ShipWindows 2.11.1 (TestAccount666).
//
// Die Prefabs in den Bundles verweisen auf Skripte. Im Original zeigten diese auf die Assembly
// "TestAccount666.ShipWindows" bzw. "TestAccount666.TestAccountCore". Für LethalFlow wurden die Bundles
// einmal umgeschrieben (nur die Skript-Verweise, sonst Byte für Byte gleiche Inhalte): sie zeigen jetzt auf
// LethalFlow.dll, Namensraum LethalFlow.Ship.Bundle. Deshalb müssen Klassen- und Feldnamen hier exakt
// so heißen wie im Original, sonst lädt Unity die gespeicherten Werte (Meshes, Animatoren, Fensterdaten) nicht.
//
// Die Logik steckt bewusst NICHT hier, sondern in ShipWindows.cs. Diese Klassen sind nur Datenhalter
// plus das Nötigste pro Frame (Himmel drehen, Tür-Hindernisse).

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LethalFlow.Ship.Bundle
{
    // Fensterdaten (ScriptableObject im Bundle: Name, Typ, Preis, Prefab, abzuschaltende Schiffsteile)
    public class WindowInfo : ScriptableObject
    {
        public string windowName;
        public string windowDescription;
        public int cost;
        public string windowType;
        public List<string> objectsToDisable;
        public GameObject windowPrefab;
        public bool deactivatedByDefault;
        public bool allowEnemyTriggering = true;
        public bool alwaysUnlocked;
    }

    public abstract class AbstractWindow : MonoBehaviour
    {
        public WindowInfo windowInfo;
        public MeshRenderer[] meshRenderers;
        public Collider[] colliders;
        public Animator shutterAnimator;
    }

    public class Window : AbstractWindow { }

    public class DoorWindow : AbstractWindow
    {
        public GameObject leftDoorWindow;
        public GameObject rightDoorWindow;
        public Mesh leftDoorMesh;
        public Mesh rightDoorMesh;
        public Mesh originalLeftDoorMesh;
        public Mesh originalRightDoorMesh;
        public NavMeshObstacle[] obstacles;

        private bool lastClosed;

        // Wie im Original: Hindernisse für Monster nur, solange die Schiffstür zu ist. Nur bei Änderung schreiben.
        private void Update()
        {
            var sor = StartOfRound.Instance;
            if (sor == null || obstacles == null) return;
            bool closed = sor.hangarDoorsClosed;
            if (closed == lastClosed) return;
            lastClosed = closed;
            foreach (var o in obstacles) if (o != null) o.enabled = closed;
        }
    }

    public class FloorWindow : AbstractWindow
    {
        public GameObject underlights;
    }

    public class RightWindow : AbstractWindow
    {
        public Mesh postersMesh;
    }

    public abstract class AbstractSkyBox : MonoBehaviour
    {
        public abstract void SetRotation(float degrees);
        public abstract void ToggleSkyBox(bool enable);

        private float angle;
        private void Update()
        {
            float speed = LethalFlow.Modules.Ship.ShipWindows.SkyRotationSpeed;
            if (speed == 0f) return;
            angle = Mathf.Repeat(angle + Time.deltaTime * speed, 360f);
            SetRotation(angle);
        }
    }

    public class HdriSpaceSkybox : AbstractSkyBox
    {
        public Volume skyVolume;
        private HDRISky sky;

        public override void SetRotation(float degrees)
        {
            if (sky == null && (skyVolume == null || !skyVolume.profile.TryGet(out sky))) return;
            sky.rotation.overrideState = true;
            sky.rotation.value = degrees;
        }

        public override void ToggleSkyBox(bool enable)
        {
            if (skyVolume == null) return;
            skyVolume.gameObject.SetActive(enable);
            skyVolume.enabled = enable;
        }
    }

    public class CelestialTintSkybox : AbstractSkyBox
    {
        public Volume skyVolume;
        public override void SetRotation(float degrees) { }
        public override void ToggleSkyBox(bool enable) { if (skyVolume != null) skyVolume.gameObject.SetActive(enable); }
    }

    public class StarsSkybox : AbstractSkyBox
    {
        public Transform stars;
        public GameObject starsObject;
        public MeshRenderer starsRenderer;

        public override void SetRotation(float degrees)
        {
            if (stars == null) return;
            var e = stars.rotation.eulerAngles;
            e.y = degrees;
            stars.rotation = Quaternion.Euler(e);
        }

        public override void ToggleSkyBox(bool enable) { if (starsObject != null) starsObject.SetActive(enable); }
    }

    // Rollladen-Schalter (im Original ein kaufbares, verschiebbares Schiffs-Möbel mit eigenem Netzwerk-Objekt).
    // In LethalFlow ein fest montierter Schalter, der Zustand läuft über das LethalFlow-Nachrichtensystem.
    public class ShutterSwitchBehavior : MonoBehaviour
    {
        public Animator animator;
        public InteractTrigger interactTrigger;
        public AudioSource shutterSound;
        public AudioClip enableSound;
        public AudioClip disableSound;
        public GameObject scanNodeObject;
        public BoxCollider scanNodeCollider;

        // Ziel des gespeicherten Klick-Ereignisses im Prefab (InteractTrigger.onInteract → ToggleSwitch).
        public void ToggleSwitch(GameNetcodeStuff.PlayerControllerB player) => LethalFlow.Modules.Ship.ShipWindows.OnSwitchPressed();
        public void ToggleSwitch() => LethalFlow.Modules.Ship.ShipWindows.OnSwitchPressed();
    }

    // Unlockable-Daten aus TestAccountCore. Wird nur gelesen, um das Schalter-Prefab zu finden.
    public class UnlockableWithPrice : ScriptableObject
    {
        public int storeType;
        public string unlockableName;
        public int price;
        public float luckValue;
        public GameObject spawnPrefab;
        public bool isRegistered;
    }
}

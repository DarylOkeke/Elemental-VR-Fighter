using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// Fixes "I'm huge, everything is small and far away": the XR Origin can add a "camera height" on top of the height your
/// headset already reports from the floor. A moment after the headset starts tracking, this compares the height the GAME thinks
/// your eyes are at with the height the HEADSET reports, and removes the extra.
///  - Prints "[Bending] Rig state" about 2 s after start (send me that line if you're still the wrong size).
///  - MANUAL FALLBACK: squeeze BOTH thumbsticks (or press H in the Editor) to set your eye height to assumedEyeHeight.
public class RigHeightFix : MonoBehaviour
{
    public Transform head;           // camera (filled automatically from LocalRigReferences)
    public Transform offsetObject;   // the "Camera Offset" parent of the camera (or the origin itself if there is none)
    public float timeout = 10f;
    public float assumedEyeHeight = 1.65f;

    float elapsed;
    bool done, logged, latched;
    InputAction leftClick, rightClick, key;

    void Awake()
    {
        leftClick = new InputAction("LeftClick", InputActionType.Button, "<XRController>{LeftHand}/{Primary2DAxisClick}");
        rightClick = new InputAction("RightClick", InputActionType.Button, "<XRController>{RightHand}/{Primary2DAxisClick}");
        key = new InputAction("RecalKey", InputActionType.Button, "<Keyboard>/h");
    }

    void OnEnable() { leftClick.Enable(); rightClick.Enable(); key.Enable(); }
    void OnDisable() { leftClick.Disable(); rightClick.Disable(); key.Disable(); }

    void Start() { Resolve(); }

    void Resolve()
    {
        var rig = LocalRigReferences.Instance;
        if (head == null && rig != null) head = rig.head;
        if (head != null && offsetObject == null) offsetObject = head.parent != null ? head.parent : transform;
    }

    void Update()
    {
        if (head == null) { Resolve(); if (head == null) return; }
        elapsed += Time.deltaTime;

        bool both = leftClick.IsPressed() && rightClick.IsPressed();
        if ((both && !latched) || key.WasPressedThisFrame()) RecalibrateToAssumedHeight();
        latched = both;

        if (!logged && elapsed >= 2f) { logged = true; LogState(); }
        if (done) return;

        var dev = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        Vector3 devPos = Vector3.zero;
        bool have = dev.isValid && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out devPos);
        if (!have || devPos.y < 0.3f)                      // headset not tracking yet (or eye-level tracking space)
        {
            if (elapsed >= timeout) done = true;
            return;
        }

        float gameEye = head.position.y - transform.position.y;
        float extra = gameEye - devPos.y;
        if (devPos.y > 0.9f && extra > 0.25f && offsetObject != null)   // floor-based tracking + extra camera height
        {
            offsetObject.position -= Vector3.up * extra;
            Debug.Log($"[Bending] Removed {extra:0.00} m of extra camera height (headset reports {devPos.y:0.00} m).");
        }
        done = true;
    }

    public void RecalibrateToAssumedHeight()
    {
        if (head == null) return;
        float gameEye = head.position.y - transform.position.y;
        var target = offsetObject != null ? offsetObject : transform;
        target.position -= Vector3.up * (gameEye - assumedEyeHeight);
        Debug.Log($"[Bending] Height recalibrated: eye height {gameEye:0.00} m -> {assumedEyeHeight:0.00} m (moved '{target.name}').");
    }

    void LogState()
    {
        var rig = LocalRigReferences.Instance;
        var dev = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        Vector3 devPos = Vector3.zero;
        bool have = dev.isValid && dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out devPos);
        string l = rig != null && rig.leftHand != null ? rig.leftHand.name : "MISSING";
        string r = rig != null && rig.rightHand != null ? rig.rightHand.name : "MISSING";
        Debug.Log($"[Bending] Rig state: origin y={transform.position.y:0.00}, head='{head.name}' world y={head.position.y:0.00}, " +
                  $"camera offset object='{(offsetObject != null ? offsetObject.name : "none")}', headset tracked={have} (y={devPos.y:0.00}), " +
                  $"left hand='{l}', right hand='{r}'");
    }
}
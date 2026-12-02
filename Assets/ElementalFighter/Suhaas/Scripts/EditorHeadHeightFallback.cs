using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

/// <summary>
/// Editor-only convenience: raises the rig's "Camera Offset" so the head is at standing height (1.6 m) when there is no
/// real headset. Three cases:
///  - a real XRHMD: does nothing (and undoes its own change);
///  - no XRHMD: follows the camera continuously (the camera is untracked, so its local Y is constant);
///  - a simulated XRHMD (XR Device Simulator, layout / type name contains "Simulated"): the rig uses a Floor tracking
///    origin, so the simulated head Y is in tracking space and the offset is simply standingHeight minus the simulated
///    HMD's devicePosition.y, recomputed every LateUpdate (no latching), so the head's world Y stays at standing height.
///    A safety clamp restores standing height (and warns once) if the main camera ever ends up below 0.5 m or above 3 m.
/// ComboHeightAdjust runs after this and adds the player's own offset on top.
/// </summary>
public class EditorHeadHeightFallback : MonoBehaviour
{
    private enum Mode { None, Real, Simulated, NoHeadset }

    [SerializeField] private string offsetObjectName = "Camera Offset";
    [SerializeField] private float standingHeight = 1.6f;
    [SerializeField] private float minSafeHeight = 0.5f;
    [SerializeField] private float maxSafeHeight = 3f;

    private Transform offset;
    private Camera cam;
    private float originalY;
    private bool applied;
    private Mode mode = Mode.None;
    private bool warned;

    /// <summary>The Camera Offset transform this component drives (null until found). Used by the F1 debug panel.</summary>
    public Transform OffsetTransform { get { return offset; } }

    private void Awake()
    {
        // Device builds always have a headset; only the editor needs this.
        if (!Application.isEditor) enabled = false;
    }

    private static Mode DetectMode(out XRHMD hmd)
    {
        hmd = InputSystem.GetDevice<XRHMD>();
        if (hmd == null) return Mode.NoHeadset;
        bool simulated = hmd.GetType().Name.Contains("Simulated") || hmd.layout.Contains("Simulated");
        return simulated ? Mode.Simulated : Mode.Real;
    }

    // LateUpdate so it runs after XROrigin has (re)applied its own floor/device offset.
    private void LateUpdate()
    {
        if (offset == null)
        {
            GameObject go = GameObject.Find(offsetObjectName);
            if (go == null) return;
            offset = go.transform;
            applied = false;
        }

        XRHMD hmd;
        Mode now = DetectMode(out hmd);
        if (now != mode)
        {
            mode = now;
            if (mode == Mode.Simulated) ComboSimDiagnostics.LogOnce();   // how many simulators / simulated HMDs exist
        }
        Vector3 p = offset.localPosition;

        if (mode == Mode.Real)
        {
            if (applied) { p.y = originalY; offset.localPosition = p; applied = false; }
            return;
        }

        if (!applied) { originalY = p.y; applied = true; }
        if (cam == null) cam = Camera.main != null ? Camera.main : offset.GetComponentInChildren<Camera>(true);
        // camera height inside the offset's own space: unaffected by the offset itself
        float camLocalY = cam != null ? offset.InverseTransformPoint(cam.transform.position).y : 0f;

        float target;
        if (mode == Mode.Simulated)
        {
            // simulated head Y in tracking space, independent of the Camera Offset; the camera sits at offset + that Y
            float headY = hmd.devicePosition.ReadValue().y;
            target = standingHeight - headY;
        }
        else
        {
            // No headset: aim for the camera sitting standingHeight above the rig. With no tracking the camera's own
            // local Y is 0, so the offset becomes exactly standingHeight; a serialized camera height (e.g. 1.65) is
            // subtracted so the head doesn't end up double-height.
            target = standingHeight - camLocalY;
        }
        if (!Mathf.Approximately(p.y, target)) { p.y = target; offset.localPosition = p; }

        // safety clamp (simulator only): never leave the camera under the floor or far above the rig
        if (mode == Mode.Simulated && cam != null)
        {
            float worldY = cam.transform.position.y;
            if (worldY < minSafeHeight || worldY > maxSafeHeight)
            {
                float restored = standingHeight - camLocalY;     // use the camera's actual local height instead
                p.y = restored;
                offset.localPosition = p;
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("EditorHeadHeightFallback: with a simulated HMD the camera world Y was " + worldY.ToString("0.00") +
                                     " m (outside " + minSafeHeight + "-" + maxSafeHeight + " m); restored standing height (Camera Offset Y " +
                                     restored.ToString("0.00") + "). Simulated head Y was " + hmd.devicePosition.ReadValue().y.ToString("0.00") +
                                     ". Is a second simulator running?\n" + ComboSimDiagnostics.Describe());
                }
            }
        }
    }

    private void OnDisable()
    {
        if (applied && offset != null)
        {
            Vector3 p = offset.localPosition; p.y = originalY; offset.localPosition = p;
        }
        applied = false; mode = Mode.None;
    }
}

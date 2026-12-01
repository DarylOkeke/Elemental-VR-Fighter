using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

/// <summary>
/// Editor-only convenience: with no XR headset device present, raises the rig's "Camera Offset" to standing head height
/// so the Game view isn't at floor level. When a headset device exists it does nothing (and undoes its own change).
/// </summary>
public class EditorHeadHeightFallback : MonoBehaviour
{
    [SerializeField] private string offsetObjectName = "Camera Offset";
    [SerializeField] private float standingHeight = 1.6f;

    private Transform offset;
    private Camera cam;
    private float originalY;
    private bool applied;

    private void Awake()
    {
        // Device builds always have a headset; only the editor needs this.
        if (!Application.isEditor) enabled = false;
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

        bool headsetPresent = InputSystem.GetDevice<XRHMD>() != null;
        Vector3 p = offset.localPosition;

        if (headsetPresent)
        {
            if (applied) { p.y = originalY; offset.localPosition = p; applied = false; }
            return;
        }

        if (!applied) { originalY = p.y; applied = true; }

        // Aim for the camera sitting standingHeight above the rig. With no tracking the camera's own local Y is 0, so
        // the offset becomes exactly standingHeight; if the camera already has a local height (e.g. a serialized 1.65)
        // that part is subtracted so the head doesn't end up double-height.
        if (cam == null) cam = offset.GetComponentInChildren<Camera>(true);
        float camLocalY = cam != null ? offset.InverseTransformPoint(cam.transform.position).y : 0f;
        float target = standingHeight - camLocalY;
        if (!Mathf.Approximately(p.y, target))
        {
            p.y = target;
            offset.localPosition = p;
        }
    }

    private void OnDisable()
    {
        if (applied && offset != null)
        {
            Vector3 p = offset.localPosition; p.y = originalY; offset.localPosition = p;
        }
        applied = false;
    }
}

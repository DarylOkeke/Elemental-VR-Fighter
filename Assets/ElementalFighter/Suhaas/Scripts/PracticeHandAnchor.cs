using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Puts a hand anchor (the object Giovanni's hand benders sit on) at the tracked controller pose, in the tracking space of the rig
/// it is parented to (the Daryl rig's "Camera Offset"). The Daryl rig has no hand objects of its own. Runs before the benders, which
/// read the anchor's world position in their Update. An untracked controller leaves the anchor where it was.
/// </summary>
[DefaultExecutionOrder(-100)]
public class PracticeHandAnchor : MonoBehaviour
{
    public bool left;

    private InputAction position, rotation;

    private void OnEnable()
    {
        string hand = left ? "LeftHand" : "RightHand";
        position = new InputAction(type: InputActionType.Value, binding: "<XRController>{" + hand + "}/devicePosition");
        rotation = new InputAction(type: InputActionType.Value, binding: "<XRController>{" + hand + "}/deviceRotation");
        position.Enable();
        rotation.Enable();
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { position, rotation }) if (a != null) { a.Disable(); a.Dispose(); }
        position = rotation = null;
    }

    private void Update()
    {
        if (position == null || rotation == null) return;
        Vector3 p = position.ReadValue<Vector3>();
        Quaternion q = rotation.ReadValue<Quaternion>();
        if (p.sqrMagnitude < 1e-6f) return;                                   // not tracked
        if (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w < 0.5f) q = Quaternion.identity;
        transform.SetLocalPositionAndRotation(p, q);
    }
}

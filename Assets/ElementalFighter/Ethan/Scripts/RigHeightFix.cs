using UnityEngine;
using UnityEngine.XR;

/// Fixes "I'm huge, everything is small and far away": the XR Origin adds a "camera height" on top of the height your
/// headset already reports from the floor. A moment after the headset starts tracking, this compares the height the GAME thinks
/// your eyes are at with the height the HEADSET reports, and removes the extra. It also prints what it found to the Console
/// (look for "[Bending] Rig check"), including which head / hand objects the avatar is following.
public class RigHeightFix : MonoBehaviour
{
    public Transform head;           // camera (filled automatically from LocalRigReferences)
    public Transform offsetObject;   // the "Camera Offset" parent of the camera
    public float timeout = 10f;

    float elapsed;
    bool done;

    void Start()
    {
        var rig = LocalRigReferences.Instance;
        if (head == null && rig != null) head = rig.head;
        if (head != null && offsetObject == null) offsetObject = head.parent;
    }

    void Update()
    {
        if (done || head == null) return;
        elapsed += Time.deltaTime;

        var dev = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        Vector3 devPos = Vector3.zero;
        bool have = dev.isValid && dev.TryGetFeatureValue(CommonUsages.devicePosition, out devPos);
        if (!have || devPos.y < 0.3f)                      // headset not tracking yet (or eye-level tracking space)
        {
            if (elapsed >= timeout) { Report(have ? devPos.y : -1f, 0f); done = true; }
            return;
        }

        float gameEye = head.position.y - transform.position.y;
        float extra = gameEye - devPos.y;
        float removed = 0f;
        if (devPos.y > 0.9f && extra > 0.25f && offsetObject != null)   // floor-based tracking + extra camera height
        {
            offsetObject.position -= Vector3.up * extra;
            removed = extra;
        }
        Report(devPos.y, removed);
        done = true;
    }

    void Report(float headsetY, float removed)
    {
        var rig = LocalRigReferences.Instance;
        string l = rig != null && rig.leftHand != null ? rig.leftHand.name : "MISSING";
        string r = rig != null && rig.rightHand != null ? rig.rightHand.name : "MISSING";
        Debug.Log($"[Bending] Rig check: head='{head.name}', headset reports eye height {headsetY:0.00} m, " +
                  $"game eye height now {(head.position.y - transform.position.y):0.00} m, removed {removed:0.00} m of extra camera height, " +
                  $"left hand='{l}', right hand='{r}'");
    }
}

using UnityEngine;

public class HipSatchelFollower : MonoBehaviour
{
    [Tooltip("Drag CenterEyeAnchor from OVRCameraRig here.")]
    public Transform headTransform;

    [Header("Hip Placement")]
    public float hipHeightOffset = 0.65f;
    public float followSmoothSpeed = 12f;

    private void LateUpdate()
    {
        if (headTransform == null)
        {
            if (Camera.main != null) headTransform = Camera.main.transform;
            else return;
        }

        // Position at hip level directly under the headset
        Vector3 targetPos = headTransform.position;
        targetPos.y = Mathf.Max(0.2f, headTransform.position.y - hipHeightOffset);
        transform.position = Vector3.Lerp(transform.position, targetPos, Time.deltaTime * followSmoothSpeed);

        // Rotate on Y-axis only (yaw) so satchels stay at your sides
        Vector3 flatForward = headTransform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * followSmoothSpeed);
        }
    }
}
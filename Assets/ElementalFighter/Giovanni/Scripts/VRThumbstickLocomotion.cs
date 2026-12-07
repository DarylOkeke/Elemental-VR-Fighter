using UnityEngine;

public class VRThumbstickLocomotion : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Drag CenterEyeAnchor here. Auto-finds Camera.main if left empty.")]
    public Transform headTransform;

    [Header("Movement (Left Stick)")]
    public float moveSpeed = 3.5f;
    public float deadzone = 0.15f;

    [Header("Snap Turn (Right Stick)")]
    public bool enableSnapTurn = true;
    public float snapTurnAngle = 45f;
    public float turnThreshold = 0.65f;

    private bool canSnapTurn = true;

    private void Start()
    {
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }
    }

    private void Update()
    {
        HandleMovement();
        if (enableSnapTurn)
        {
            HandleSnapTurn();
        }
    }

    private void HandleMovement()
    {
        Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.LTouch);
        if (stick.magnitude < deadzone) return;

        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        // Flatten head forward/right so looking up or down doesn't make you fly or sink
        Vector3 forward = headTransform != null ? headTransform.forward : transform.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 right = headTransform != null ? headTransform.right : transform.right;
        right.y = 0f;
        right.Normalize();

        Vector3 moveDir = (forward * stick.y + right * stick.x);
        if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

        transform.position += moveDir * (moveSpeed * Time.deltaTime);
    }

    private void HandleSnapTurn()
    {
        Vector2 rightStick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.RTouch);

        if (Mathf.Abs(rightStick.x) >= turnThreshold)
        {
            if (canSnapTurn)
            {
                float angle = rightStick.x > 0f ? snapTurnAngle : -snapTurnAngle;
                Vector3 pivot = headTransform != null ? headTransform.position : transform.position;
                transform.RotateAround(pivot, Vector3.up, angle);
                canSnapTurn = false;
            }
        }
        else if (Mathf.Abs(rightStick.x) < 0.25f)
        {
            canSnapTurn = true;
        }
    }
}
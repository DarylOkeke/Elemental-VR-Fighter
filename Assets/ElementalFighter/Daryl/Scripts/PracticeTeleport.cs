using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

public sealed class PracticeTeleport : MonoBehaviour
{
    private const float AimDistance = 9f;
    private const float RingRadius = .25f;
    private const float EdgeMargin = RingRadius + .08f;
    private const float StartStick = .65f;
    private const float ReleaseStick = .25f;

    private Camera view;
    private Transform trackingSpace;
    private Transform rig;
    private Collider floor;
    private ArenaBounds arenaBounds;
    private InputAction stickAction;
    private InputAction aimTracked;
    private InputAction aimState;
    private InputAction aimPosition;
    private InputAction aimRotation;
    private InputAction controllerTracked;
    private InputAction flatAimPosition;
    private InputAction flatAimRotation;
    private InputAction headTracked;
    private GameObject marker;
    private LineRenderer aimLine;
    private Texture2D ringTexture;
    private bool waitForRelease = true;
    private bool aiming;
    private bool previewValid;
    private Vector3 lastPreview;
    private readonly Collider[] nearby = new Collider[12];

    public bool IsAiming => aiming;

    public void Initialize(Camera playerView, Transform playerRig, Collider practiceFloor)
    {
        view = playerView;
        trackingSpace = view != null ? view.transform.parent : null;
        rig = playerRig;
        floor = practiceFloor;
        arenaBounds = rig != null ? rig.GetComponent<ArenaBounds>() : null;
        if (stickAction != null) return;

        stickAction = new InputAction(binding: "<XRController>{RightHand}/thumbstick");
        const string aim = "<XRController>{RightHand}/pointer/";
        aimTracked = new InputAction(binding: aim + "isTracked");
        aimState = new InputAction(binding: aim + "trackingState");
        aimPosition = new InputAction(binding: aim + "position");
        aimRotation = new InputAction(binding: aim + "rotation");
        controllerTracked = new InputAction(binding: "<XRController>{RightHand}/isTracked");
        flatAimPosition = new InputAction(binding: "<XRController>{RightHand}/pointerPosition");
        flatAimRotation = new InputAction(binding: "<XRController>{RightHand}/pointerRotation");
        headTracked = new InputAction(binding: "<XRHMD>/isTracked");
        if (isActiveAndEnabled) EnableInputs();
    }

    public void Tick(bool allowed)
    {
        if (!allowed || stickAction == null || view == null || rig == null ||
            floor == null || !floor.enabled || !floor.gameObject.activeInHierarchy)
        {
            Cancel();
            return;
        }

        var controller = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        Vector2 stick = stickAction.ReadValue<Vector2>();
        if (stickAction.controls.Count == 0 &&
            controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 fallbackStick))
            stick = fallbackStick;
        bool released = stick.sqrMagnitude <= ReleaseStick * ReleaseStick;
        if (waitForRelease)
        {
            if (released) waitForRelease = false;
            return;
        }

        if (!aiming)
        {
            if (stick.y < StartStick) return;
            aiming = true;
        }

        if (!HasHeadTracking() || !TryAim(controller, out Vector3 aimPoint, out Quaternion aimOrientation))
        {
            Cancel();
            return;
        }

        if (released)
        {
            // confirm the last visible destination even if releasing the stick moves the wrist
            if (previewValid && TryRigTarget(lastPreview, out Vector3 rigTarget))
                rig.position = rigTarget;
            Cancel();
            return;
        }
        if (stick.y < -ReleaseStick)
        {
            Cancel();
            return;
        }

        bool valid = TryLanding(aimPoint, aimOrientation, out Vector3 landing);
        previewValid = valid;
        ShowAimLine(aimPoint, aimOrientation, valid, landing);
        if (!valid)
        {
            HideMarker();
            return;
        }

        lastPreview = landing;
        if (marker == null) CreateMarker();
        marker.transform.position = landing + Vector3.up * .02f;
        marker.SetActive(true);
    }

    private bool HasHeadTracking()
    {
        if (headTracked.IsPressed()) return true;
        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        return head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked;
    }

    private bool TryAim(UnityEngine.XR.InputDevice controller, out Vector3 point, out Quaternion rotation)
    {
        const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
        var trackedBits = (InputTrackingState)aimState.ReadValue<int>();
        if (aimTracked.IsPressed() && (trackedBits & required) == required)
        {
            point = aimPosition.ReadValue<Vector3>();
            rotation = aimRotation.ReadValue<Quaternion>();
            return true;
        }

        point = default;
        rotation = default;
        bool rightTracked = controllerTracked.IsPressed() ||
            (controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked);
        if (!rightTracked) return false;

        if (flatAimPosition.controls.Count > 0 && flatAimRotation.controls.Count > 0)
        {
            rotation = flatAimRotation.ReadValue<Quaternion>();
            if (Quaternion.Dot(rotation, rotation) > .5f)
            {
                point = flatAimPosition.ReadValue<Vector3>();
                return true;
            }
        }
        if (controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trackingState, out InputTrackingState state) &&
            (state & required) != required)
            return false;
        return controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out point) &&
            controller.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation);
    }

    private bool TryLanding(Vector3 aimPoint, Quaternion aimOrientation, out Vector3 landing)
    {
        landing = default;
        if (trackingSpace == null || !view.transform.IsChildOf(rig)) return false;

        var origin = trackingSpace.TransformPoint(aimPoint);
        var direction = trackingSpace.TransformDirection(aimOrientation * Vector3.forward);
        if (!(direction.y < -.05f) ||
            !Physics.Raycast(origin, direction, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore) ||
            hit.collider != floor || hit.normal.y < .95f)
            return false;

        landing = hit.point;
        return TryRigTarget(landing, out _);
    }

    private bool TryRigTarget(Vector3 landing, out Vector3 rigTarget)
    {
        rigTarget = default;
        var bounds = floor.bounds;
        if (!view.transform.IsChildOf(rig) ||
            landing.x < bounds.min.x + EdgeMargin || landing.x > bounds.max.x - EdgeMargin ||
            landing.z < bounds.min.z + EdgeMargin || landing.z > bounds.max.z - EdgeMargin)
            return false;

        // move the rig, not the tracked camera; keep the physical head offset and orientation
        Vector3 shift = landing - view.transform.position;
        shift.y = 0f;
        rigTarget = rig.position + shift;
        if (rigTarget.x < bounds.min.x || rigTarget.x > bounds.max.x ||
            rigTarget.z < bounds.min.z || rigTarget.z > bounds.max.z)
            return false;

        if (arenaBounds != null && (arenaBounds.ClampPosition(rigTarget) - rigTarget).sqrMagnitude >= .000001f)
            return false;

        int count = Physics.OverlapCapsuleNonAlloc(
            landing + Vector3.up * .32f, landing + Vector3.up * 1.65f,
            .22f, nearby, ~0, QueryTriggerInteraction.Ignore);
        if (count >= nearby.Length) return false;
        for (int i = 0; i < count; i++)
            if (nearby[i] != floor && !nearby[i].transform.IsChildOf(rig)) return false;
        return true;
    }

    private void ShowAimLine(Vector3 aimPoint, Quaternion aimRotation, bool valid, Vector3 landing)
    {
        if (trackingSpace == null) return;
        if (aimLine == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            var root = new GameObject("Practice teleport preview");
            root.transform.SetParent(transform, false);
            aimLine = root.AddComponent<LineRenderer>();
            aimLine.sharedMaterial = new Material(shader);
            aimLine.positionCount = 2;
            aimLine.startWidth = .012f;
            aimLine.endWidth = .006f;
        }
        Vector3 origin = trackingSpace.TransformPoint(aimPoint);
        Vector3 forward = trackingSpace.TransformDirection(aimRotation * Vector3.forward);
        aimLine.SetPosition(0, origin + forward * .06f);
        aimLine.SetPosition(1, valid ? landing + Vector3.up * .02f : origin + forward * 2.2f);
        aimLine.sharedMaterial.color = valid ? new Color(.26f, .98f, .72f) : new Color(.93f, .65f, .29f);
        aimLine.enabled = true;
    }

    private void CreateMarker()
    {
        marker = new GameObject("Practice teleport landing", typeof(RectTransform), typeof(Canvas));
        marker.layer = floor.gameObject.layer;
        var rect = (RectTransform)marker.transform;
        rect.SetParent(transform, false);
        rect.rotation = Quaternion.Euler(90f, 0f, 0f);
        rect.sizeDelta = Vector2.one * (2f * RingRadius);

        var canvas = marker.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = view;

        var image = new GameObject("Landing ring", typeof(RectTransform), typeof(RawImage));
        image.layer = marker.layer;
        var imageRect = (RectTransform)image.transform;
        imageRect.SetParent(rect, false);
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = Vector2.zero;
        imageRect.offsetMax = Vector2.zero;

        const int size = 64;
        ringTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        ringTexture.wrapMode = TextureWrapMode.Clamp;
        ringTexture.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(2f * x / (size - 1) - 1f, 2f * y / (size - 1) - 1f);
                float radius = point.magnitude;
                float alpha = Mathf.InverseLerp(.72f, .78f, radius) *
                              (1f - Mathf.InverseLerp(.91f, .98f, radius));
                pixels[y * size + x] = new Color32(95, 252, 214, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }
        ringTexture.SetPixels32(pixels);
        ringTexture.Apply(false, true);

        var graphic = image.GetComponent<RawImage>();
        graphic.texture = ringTexture;
        graphic.raycastTarget = false;
    }

    private void Cancel()
    {
        aiming = false;
        previewValid = false;
        waitForRelease = true;
        if (aimLine != null) aimLine.enabled = false;
        HideMarker();
    }

    private void HideMarker()
    {
        if (marker != null) marker.SetActive(false);
    }

    private void OnEnable()
    {
        if (stickAction != null) EnableInputs();
    }

    private void EnableInputs()
    {
        stickAction.Enable();
        aimTracked.Enable();
        aimState.Enable();
        aimPosition.Enable();
        aimRotation.Enable();
        controllerTracked.Enable();
        flatAimPosition.Enable();
        flatAimRotation.Enable();
        headTracked.Enable();
    }

    private void OnDisable()
    {
        Cancel();
        stickAction?.Disable();
        aimTracked?.Disable();
        aimState?.Disable();
        aimPosition?.Disable();
        aimRotation?.Disable();
        controllerTracked?.Disable();
        flatAimPosition?.Disable();
        flatAimRotation?.Disable();
        headTracked?.Disable();
    }

    private void OnDestroy()
    {
        stickAction?.Dispose();
        aimTracked?.Dispose();
        aimState?.Dispose();
        aimPosition?.Dispose();
        aimRotation?.Dispose();
        controllerTracked?.Dispose();
        flatAimPosition?.Dispose();
        flatAimRotation?.Dispose();
        headTracked?.Dispose();
        if (ringTexture != null) Destroy(ringTexture);
        if (marker != null) Destroy(marker);
        if (aimLine != null) Destroy(aimLine.sharedMaterial);
    }
}

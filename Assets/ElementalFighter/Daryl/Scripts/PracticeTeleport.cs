using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;

public sealed class PracticeTeleport : MonoBehaviour
{
    private const float AimDistance = 9f;
    private const float RingRadius = .25f;
    private const float EdgeMargin = RingRadius + .08f;
    private const float StartTrigger = .65f;
    private const float ReleaseTrigger = .25f;

    private Camera view;
    private Transform trackingSpace;
    private Transform rig;
    private Collider floor;
    private ArenaBounds arenaBounds;
    private InputAction trigger;
    private InputAction aimTracked;
    private InputAction aimState;
    private InputAction aimPosition;
    private InputAction aimRotation;
    private InputAction headTracked;
    private GameObject marker;
    private Texture2D ringTexture;
    private bool waitForRelease = true;
    private bool aiming;
    private bool previewValid;
    private Vector3 lastPreview;
    private readonly Collider[] nearby = new Collider[12];

    public void Initialize(Camera playerView, Transform playerRig, Collider practiceFloor)
    {
        view = playerView;
        trackingSpace = view != null ? view.transform.parent : null;
        rig = playerRig;
        floor = practiceFloor;
        arenaBounds = rig != null ? rig.GetComponent<ArenaBounds>() : null;
        if (trigger != null) return;

        trigger = new InputAction(binding: "<XRController>{LeftHand}/trigger");
        const string aim = "<XRController>{LeftHand}/pointer/";
        aimTracked = new InputAction(binding: aim + "isTracked");
        aimState = new InputAction(binding: aim + "trackingState");
        aimPosition = new InputAction(binding: aim + "position");
        aimRotation = new InputAction(binding: aim + "rotation");
        headTracked = new InputAction(binding: "<XRHMD>/isTracked");
        if (isActiveAndEnabled) EnableInputs();
    }

    public void Tick(bool allowed)
    {
        if (!allowed || trigger == null || view == null || rig == null ||
            floor == null || !floor.enabled || !floor.gameObject.activeInHierarchy)
        {
            Cancel();
            return;
        }

        const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
        var tracking = (InputTrackingState)aimState.ReadValue<int>();
        if (!headTracked.IsPressed() || !aimTracked.IsPressed() || (tracking & required) != required)
        {
            Cancel();
            return;
        }

        float pressure = trigger.ReadValue<float>();
        if (waitForRelease)
        {
            if (pressure <= ReleaseTrigger) waitForRelease = false;
            return;
        }

        if (!aiming)
        {
            if (pressure < StartTrigger) return;
            aiming = true;
        }

        bool valid = TryLanding(aimPosition.ReadValue<Vector3>(), aimRotation.ReadValue<Quaternion>(), out Vector3 landing, out Vector3 rigTarget);
        if (pressure <= ReleaseTrigger)
        {
            // use only a destination the player could already see before releasing
            if (valid && previewValid && (landing - lastPreview).sqrMagnitude < .04f)
                rig.position = rigTarget;
            Cancel();
            return;
        }

        previewValid = valid;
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

    private bool TryLanding(Vector3 aimPoint, Quaternion aimOrientation, out Vector3 landing, out Vector3 rigTarget)
    {
        landing = default;
        rigTarget = default;
        if (trackingSpace == null || !view.transform.IsChildOf(rig)) return false;

        var origin = trackingSpace.TransformPoint(aimPoint);
        var direction = trackingSpace.TransformDirection(aimOrientation * Vector3.forward);
        if (!(direction.y < -.05f) ||
            !Physics.Raycast(origin, direction, out RaycastHit hit, AimDistance, ~0, QueryTriggerInteraction.Ignore) ||
            hit.collider != floor || hit.normal.y < .95f)
            return false;

        var bounds = floor.bounds;
        if (hit.point.x < bounds.min.x + EdgeMargin || hit.point.x > bounds.max.x - EdgeMargin ||
            hit.point.z < bounds.min.z + EdgeMargin || hit.point.z > bounds.max.z - EdgeMargin)
            return false;

        landing = hit.point;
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
        HideMarker();
    }

    private void HideMarker()
    {
        if (marker != null) marker.SetActive(false);
    }

    private void OnEnable()
    {
        if (trigger != null) EnableInputs();
    }

    private void EnableInputs()
    {
        trigger.Enable();
        aimTracked.Enable();
        aimState.Enable();
        aimPosition.Enable();
        aimRotation.Enable();
        headTracked.Enable();
    }

    private void OnDisable()
    {
        Cancel();
        trigger?.Disable();
        aimTracked?.Disable();
        aimState?.Disable();
        aimPosition?.Disable();
        aimRotation?.Disable();
        headTracked?.Disable();
    }

    private void OnDestroy()
    {
        trigger?.Dispose();
        aimTracked?.Dispose();
        aimState?.Dispose();
        aimPosition?.Dispose();
        aimRotation?.Dispose();
        headTracked?.Dispose();
        if (ringTexture != null) Destroy(ringTexture);
        if (marker != null) Destroy(marker);
    }
}

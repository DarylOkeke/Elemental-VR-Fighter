using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.XR;

public sealed class PracticeComfort : MonoBehaviour
{
    private const float MaxHeightOffset = .45f;
    private const float StickDeadZone = .75f;
    private const float HeightSpeed = .30f;

    private Camera playerCamera;
    private Camera displayCamera;
    private bool xrMode;
    private Transform heightPivot;
    private Transform trackingParent;
    private GameObject vignettePanel;
    private GameObject trackingDots;
    private RawImage vignette;
    private Texture2D mask;
    private float opacity;
    private bool leftClickWasHeld;

    public bool AdjustingHeight { get; private set; }
    public bool VignetteEnabled { get; set; }
    public float HeightOffset { get; private set; }
    public string HeightLabel => $"Height {HeightOffset:+0.00;-0.00;0.00} m";

    public void Initialize(Camera view, bool isXrMode, Camera display = null)
    {
        playerCamera = view;
        displayCamera = display == null ? view : display;
        xrMode = isXrMode;
    }

    public void PollControls(float deltaTime)
    {
        float heightInput = 0f;
        if (xrMode)
        {
            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            bool leftClick = left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out bool held) && held;
            if (leftClick && !leftClickWasHeld) VignetteEnabled = !VignetteEnabled;
            leftClickWasHeld = leftClick;
            AdjustingHeight = VignetteEnabled &&
                left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float trigger) && trigger > .5f;
            if (AdjustingHeight && right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 stick))
                heightInput = stick.y;
        }
        else
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.vKey.wasPressedThisFrame) VignetteEnabled = !VignetteEnabled;
            heightInput = (keyboard.upArrowKey.isPressed ? 1f : 0f) -
                          (keyboard.downArrowKey.isPressed ? 1f : 0f);
        }

        if (VignetteEnabled) AdjustHeight(heightInput, deltaTime);
        if (xrMode && VignetteEnabled && trackingDots == null) CreateTrackingDots();
        if (trackingDots != null && trackingDots.activeSelf != VignetteEnabled)
            trackingDots.SetActive(VignetteEnabled);
    }

    public void AdjustHeight(float direction, float deltaTime)
    {
        if (!(deltaTime > 0f) || !(Mathf.Abs(direction) >= StickDeadZone)) return;
        HeightOffset = Mathf.Clamp(
            HeightOffset + Mathf.Sign(direction) * HeightSpeed * deltaTime,
            -MaxHeightOffset, MaxHeightOffset);
        ApplyHeight();
    }

    public void ResetHeight()
    {
        HeightOffset = 0f;
        ApplyHeight();
    }

    public void Tick(bool isDashing, float deltaTime)
    {
        bool show = VignetteEnabled && isDashing;
        if (show && vignette == null && displayCamera != null) CreateVignette();
        if (vignette == null || !(deltaTime > 0f)) return;

        float fadeTime = show ? .07f : .16f;
        opacity = Mathf.MoveTowards(opacity, show ? 1f : 0f, deltaTime / fadeTime);
        vignette.color = new Color(0f, 0f, 0f, opacity);
        vignettePanel.SetActive(opacity > 0f);
    }

    private void ApplyHeight()
    {
        if (!xrMode || playerCamera == null) return;
        if (heightPivot == null)
        {
            if (Mathf.Approximately(HeightOffset, 0f)) return;

            // leave the tracked camera and the XR Origin's own offset under their original control
            Transform headset = playerCamera.transform;
            trackingParent = headset.parent;
            heightPivot = new GameObject("Practice height offset").transform;
            heightPivot.SetParent(trackingParent, false);
            headset.SetParent(heightPivot, false);
        }

        heightPivot.localPosition = Vector3.up * HeightOffset;
    }

    private void CreateTrackingDots()
    {
        Transform parent = heightPivot == null ? playerCamera.transform.parent : trackingParent;
        if (parent == null) return;
        trackingDots = new GameObject("Tracking space dots");
        trackingDots.transform.SetParent(parent, false);
        for (int i = 0; i < 12; i++)
        {
            float angle = i * Mathf.PI / 6f;
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "Comfort dot";
            dot.transform.SetParent(trackingDots.transform, false);
            dot.transform.localPosition = new Vector3(1.4f * Mathf.Sin(angle), .74f, 1.4f * Mathf.Cos(angle));
            dot.transform.localScale = Vector3.one * .022f;
            dot.GetComponent<Collider>().enabled = false;
            var color = new MaterialPropertyBlock();
            color.SetColor("_BaseColor", new Color(.25f, .55f, .56f));
            dot.GetComponent<Renderer>().SetPropertyBlock(color);
        }
    }

    private void CreateVignette()
    {
        var panel = new GameObject("Practice dash vignette", typeof(RectTransform), typeof(Canvas));
        vignettePanel = panel;
        panel.layer = displayCamera.gameObject.layer;
        var rect = (RectTransform)panel.transform;
        rect.SetParent(displayCamera.transform, false);

        float distance = Mathf.Max(.35f, displayCamera.nearClipPlane + .04f);
        float halfHeight = xrMode ? distance * 1.55f :
            distance * Mathf.Tan(displayCamera.fieldOfView * Mathf.Deg2Rad * .5f);
        float halfWidth = xrMode ? distance * 1.85f : halfHeight * displayCamera.aspect;
        rect.localPosition = Vector3.forward * distance;
        rect.sizeDelta = new Vector2(2f * halfWidth, 2f * halfHeight);

        var canvas = panel.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = displayCamera;
        canvas.sortingOrder = 900;

        var image = new GameObject("Shade", typeof(RectTransform), typeof(RawImage));
        image.layer = panel.layer;
        var imageRect = (RectTransform)image.transform;
        imageRect.SetParent(rect, false);
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = Vector2.zero;
        imageRect.offsetMax = Vector2.zero;
        vignette = image.GetComponent<RawImage>();
        vignette.raycastTarget = false;
        vignette.texture = CreateMask();
        vignette.color = Color.clear;
        panel.SetActive(false);
    }

    private Texture2D CreateMask()
    {
        const int size = 64;
        mask = new Texture2D(size, size, TextureFormat.RGBA32, false);
        mask.wrapMode = TextureWrapMode.Clamp;
        mask.filterMode = FilterMode.Bilinear;

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2((2f * x / (size - 1)) - 1f, (2f * y / (size - 1)) - 1f);
                float edge = Mathf.InverseLerp(.44f, .86f, point.magnitude);
                byte alpha = (byte)Mathf.RoundToInt(Mathf.SmoothStep(0f, 215f, edge));
                pixels[y * size + x] = new Color32(0, 0, 0, alpha);
            }
        }

        mask.SetPixels32(pixels);
        mask.Apply(false, true);
        return mask;
    }

    private void OnDisable()
    {
        opacity = 0f;
        if (vignettePanel != null) vignettePanel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (vignettePanel != null) Destroy(vignettePanel);
        if (trackingDots != null) Destroy(trackingDots);
        if (mask != null) Destroy(mask);
        if (heightPivot == null) return;
        if (playerCamera != null && playerCamera.transform.parent == heightPivot)
            playerCamera.transform.SetParent(trackingParent, false);
        Destroy(heightPivot.gameObject);
    }
}

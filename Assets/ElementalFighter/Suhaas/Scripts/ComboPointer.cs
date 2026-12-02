using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

/// <summary>
/// One pointer for the laptop and the headset, with no EventSystem. The ray (mouse through the main camera, or the right
/// controller's laser) is intersected with the menu canvas plane; the hit is tested against each widget's RectTransform.
/// Laptop: left mouse clicks / drags, Up / Down move the highlight, Left / Right change a slider, Enter activates.
/// Headset: two simple controller visuals (capsule + laser); the right trigger clicks and drags.
/// </summary>
[DisallowMultipleComponent]
public class ComboPointer : MonoBehaviour
{
    [SerializeField] private Color laserColor = new Color(0.45f, 0.8f, 1f, 1f);
    [SerializeField] private Color laserHoverColor = new Color(1f, 0.82f, 0.2f, 1f);
    [SerializeField, Min(0.5f)] private float laserLength = 4f;
    [Tooltip("Left / Right arrows change a slider by this fraction of its range.")]
    [SerializeField, Range(0.01f, 0.25f)] private float sliderKeyFraction = 0.05f;

    public bool Active { get; private set; }
    public bool HeadsetMode { get; private set; }
    public ComboMenuWidget Hovered { get; private set; }
    public ComboMenuWidget Highlighted { get; private set; }

    private ComboTracker tracker;
    private Transform plane;
    private IReadOnlyList<ComboMenuWidget> widgets;
    private ComboMenuWidget pressed;
    private bool wasDown;

    private InputAction leftPos, leftRot, rightPos, rightRot, trigger;
    private Transform leftHand, rightHand;
    private LineRenderer leftLaser, rightLaser;
    private Material laserMaterial;
    private float nextRepeat;

    private void Awake() { tracker = FindAnyObjectByType<ComboTracker>(); }

    private void OnEnable()
    {
        leftPos = MakeValue("<XRController>{LeftHand}/devicePosition");
        leftRot = MakeValue("<XRController>{LeftHand}/deviceRotation");
        rightPos = MakeValue("<XRController>{RightHand}/devicePosition");
        rightRot = MakeValue("<XRController>{RightHand}/deviceRotation");
        trigger = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/triggerPressed");
        trigger.Enable();
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { leftPos, leftRot, rightPos, rightRot, trigger })
        {
            if (a == null) continue;
            a.Disable(); a.Dispose();
        }
        leftPos = leftRot = rightPos = rightRot = trigger = null;
        if (leftHand != null) Destroy(leftHand.gameObject);
        if (rightHand != null) Destroy(rightHand.gameObject);
        leftHand = rightHand = null;
        if (laserMaterial != null) Destroy(laserMaterial);
    }

    private static InputAction MakeValue(string path)
    {
        var a = new InputAction(type: InputActionType.Value, binding: path);
        a.Enable();
        return a;
    }

    private static bool HeadsetPresent() { return InputSystem.GetDevice<XRHMD>() != null; }

    // ---------------------------------------------------------------- menu hookup

    /// <summary>Starts pointing at a menu. plane's forward is the viewing direction (the canvas transform).</summary>
    public void Begin(Transform menuPlane, IReadOnlyList<ComboMenuWidget> menuWidgets)
    {
        plane = menuPlane;
        widgets = menuWidgets;
        Active = true;
        pressed = null; Hovered = null; wasDown = false;
        Highlighted = widgets != null && widgets.Count > 0 ? widgets[0] : null;
        RefreshHighlights();
    }

    public void End()
    {
        Active = false;
        if (pressed != null) pressed.SetPressed(false);
        pressed = null; Hovered = null; Highlighted = null;
        if (widgets != null) foreach (ComboMenuWidget w in widgets) if (w != null) { w.SetHighlight(false); w.SetPressed(false); }
        widgets = null;
        SetLaser(leftLaser, false); SetLaser(rightLaser, false);
    }

    // ---------------------------------------------------------------- per frame

    private void Update()
    {
        HeadsetMode = HeadsetPresent();
        if (HeadsetMode) UpdateHands();
        if (!Active || plane == null || widgets == null) return;

        Ray ray;
        bool down;
        if (HeadsetMode && rightHand != null)
        {
            ray = new Ray(rightHand.position, rightHand.forward);
            down = trigger != null && trigger.IsPressed();
        }
        else
        {
            Camera cam = Camera.main;
            Mouse mouse = Mouse.current;
            if (cam == null || mouse == null) { UpdateKeyboard(); return; }
            Vector2 mp = mouse.position.ReadValue();
            ray = cam.ScreenPointToRay(mp);
            down = mouse.leftButton.isPressed;
        }

        bool haveHit = false;
        Vector3 hit = Vector3.zero;
        var p = new Plane(plane.forward, plane.position);
        if (p.Raycast(ray, out float dist) && dist > 0f) { haveHit = true; hit = ray.GetPoint(dist); }

        ComboMenuWidget over = haveHit ? Pick(hit) : null;
        if (over != Hovered)
        {
            Hovered = over;
            if (over != null) Highlighted = over;       // the pointer takes the highlight when it moves onto a widget
        }

        // press / drag / release
        bool wasDownBefore = wasDown;
        if (down && !wasDownBefore)
        {
            if (Hovered != null)
            {
                pressed = Hovered;
                pressed.SetPressed(true);
                if (pressed.IsDraggable && haveHit) pressed.DragTo(hit);
                if (!Live) return;                       // a drag callback may have closed the menu
            }
        }
        else if (down && pressed != null && pressed.IsDraggable && haveHit)
        {
            pressed.DragTo(hit);
            if (!Live) return;
        }
        wasDown = down;
        if (!down && wasDownBefore && pressed != null)
        {
            ComboMenuWidget w = pressed;
            pressed = null;                              // clear first: Activate() can close the menu (End())
            bool activate = !w.IsDraggable && Hovered == w;
            w.SetPressed(false);
            if (activate) w.Activate();
            if (!Live) return;                           // the menu closed; widgets / Active were reset by End()
        }

        UpdateKeyboard();
        if (!Live) return;
        RefreshHighlights();

        if (HeadsetMode && Live) UpdateLaser(ray, haveHit, hit);
    }

    private bool Live { get { return Active && widgets != null && plane != null; } }

    private ComboMenuWidget Pick(Vector3 worldHit)
    {
        ComboMenuWidget best = null;
        if (widgets == null) return null;
        foreach (ComboMenuWidget w in widgets)
        {
            if (w == null || !w.isActiveAndEnabled) continue;
            Vector3 lp = w.RectTransform.InverseTransformPoint(worldHit);
            if (w.RectTransform.rect.Contains(new Vector2(lp.x, lp.y))) best = w;
        }
        return best;
    }

    private void RefreshHighlights()
    {
        if (widgets == null) return;
        foreach (ComboMenuWidget w in widgets) if (w != null) w.SetHighlight(w == Highlighted);
    }

    // ---------------------------------------------------------------- keyboard navigation

    private void UpdateKeyboard()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || widgets == null || widgets.Count == 0) return;
        // each step re-checks Live: Enter / Left / Right can activate a widget that closes the menu
        if (kb.upArrowKey.wasPressedThisFrame) MoveHighlight(-1);
        if (kb.downArrowKey.wasPressedThisFrame) MoveHighlight(1);
        if (kb.leftArrowKey.wasPressedThisFrame) { Nudge(-1); nextRepeat = Time.unscaledTime + 0.4f; }
        if (kb.rightArrowKey.wasPressedThisFrame) { Nudge(1); nextRepeat = Time.unscaledTime + 0.4f; }
        if (!Live) return;
        if (Time.unscaledTime >= nextRepeat)            // held: repeat so a slider can be swept
        {
            if (kb.leftArrowKey.isPressed) { Nudge(-1); nextRepeat = Time.unscaledTime + 0.1f; }
            else if (kb.rightArrowKey.isPressed) { Nudge(1); nextRepeat = Time.unscaledTime + 0.1f; }
        }
        if (!Live) return;
        if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && Highlighted != null && !Highlighted.IsDraggable)
        {
            ComboMenuWidget w = Highlighted;
            w.Activate();                                // may close the menu; nothing touches widgets afterwards
        }
    }

    private void Nudge(int dir)
    {
        if (!Live) return;
        if (Highlighted != null && Highlighted.IsDraggable) Highlighted.Nudge(dir * sliderKeyFraction);
    }

    private void MoveHighlight(int dir)
    {
        if (widgets == null || widgets.Count == 0) return;
        int n = widgets.Count;
        int i = 0;
        for (int k = 0; k < n; k++) if (widgets[k] == Highlighted) { i = k; break; }
        for (int k = 1; k <= n; k++)
        {
            ComboMenuWidget w = widgets[((i + dir * k) % n + n) % n];
            if (w != null && w.isActiveAndEnabled) { Highlighted = w; break; }
        }
    }

    // ---------------------------------------------------------------- headset visuals

    private void BuildHands()
    {
        Transform parent = null;
        GameObject owner = tracker != null ? tracker.Owner : null;
        if (owner != null) parent = FindDeep(owner.transform, "Camera Offset");
        if (parent == null && owner != null) parent = owner.transform;
        laserMaterial = new Material(Shader.Find("Sprites/Default"));
        leftHand = MakeHand("Controller_Left", parent, out leftLaser);
        rightHand = MakeHand("Controller_Right", parent, out rightLaser);
    }

    private Transform MakeHand(string name, Transform parent, out LineRenderer laser)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        cap.name = "Visual";
        Collider col = cap.GetComponent<Collider>();
        if (col != null) Destroy(col);
        cap.transform.SetParent(root.transform, false);
        cap.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // capsule length along forward
        cap.transform.localScale = new Vector3(0.035f, 0.05f, 0.035f);
        var lgo = new GameObject("Laser");
        lgo.transform.SetParent(root.transform, false);
        laser = lgo.AddComponent<LineRenderer>();
        laser.useWorldSpace = true;
        laser.positionCount = 2;
        laser.widthMultiplier = 0.004f;
        laser.material = laserMaterial;
        laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        laser.enabled = false;
        root.SetActive(false);
        return root.transform;
    }

    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    private void UpdateHands()
    {
        if (leftHand == null) BuildHands();
        PoseHand(leftHand, leftPos, leftRot);
        PoseHand(rightHand, rightPos, rightRot);
    }

    private static void PoseHand(Transform hand, InputAction pos, InputAction rot)
    {
        if (hand == null || pos == null || rot == null) return;
        Vector3 p = pos.ReadValue<Vector3>();
        bool tracked = p != Vector3.zero;
        if (hand.gameObject.activeSelf != tracked) hand.gameObject.SetActive(tracked);
        if (!tracked) return;
        hand.localPosition = p;
        hand.localRotation = rot.ReadValue<Quaternion>();
    }

    private void UpdateLaser(Ray ray, bool haveHit, Vector3 hit)
    {
        // only the right laser points at the menu; the left one is a dim stub
        if (rightLaser != null && rightHand != null && rightHand.gameObject.activeSelf)
        {
            Color c = Hovered != null ? laserHoverColor : laserColor;
            rightLaser.startColor = rightLaser.endColor = c;
            rightLaser.SetPosition(0, ray.origin);
            rightLaser.SetPosition(1, haveHit && Vector3.Distance(ray.origin, hit) < laserLength ? hit : ray.GetPoint(laserLength));
            rightLaser.enabled = true;
        }
        if (leftLaser != null && leftHand != null && leftHand.gameObject.activeSelf)
        {
            Color d = laserColor; d.a = 0.25f;
            leftLaser.startColor = leftLaser.endColor = d;
            leftLaser.SetPosition(0, leftHand.position);
            leftLaser.SetPosition(1, leftHand.position + leftHand.forward * 0.3f);
            leftLaser.enabled = true;
        }
    }

    private static void SetLaser(LineRenderer l, bool on) { if (l != null) l.enabled = on; }
}

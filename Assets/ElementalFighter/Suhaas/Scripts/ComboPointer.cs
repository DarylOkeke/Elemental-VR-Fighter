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
    [Tooltip("Length of the faint laser the right controller always shows.")]
    [SerializeField, Min(0.1f)] private float faintLaserLength = 0.4f;
    [Tooltip("Seconds the controller hint labels stay after the controllers first appear (they also show while the menu is open).")]
    [SerializeField, Min(1f)] private float hintSeconds = 40f;
    [Tooltip("Left / Right arrows change a slider by this fraction of its range.")]
    [SerializeField, Range(0.01f, 0.25f)] private float sliderKeyFraction = 0.05f;

    public bool Active { get; private set; }
    public bool HeadsetMode { get; private set; }
    public ComboMenuWidget Hovered { get; private set; }
    public ComboMenuWidget Highlighted { get; private set; }
    /// <summary>Up / Down move the highlight (default). A panel that scrolls with them turns it off after Begin; End() restores it.</summary>
    public bool ArrowNavigation { get; set; } = true;

    private ComboTracker tracker;
    private Transform plane;
    private IReadOnlyList<ComboMenuWidget> widgets;
    private ComboMenuWidget pressed;
    private bool wasDown;

    private InputAction leftPos, leftRot, rightPos, rightRot, trigger;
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
        MakeFeedbackActions();
    }

    private static void DestroyHand(Hand h)
    {
        if (h == null) return;
        if (h.Root != null) Destroy(h.Root.gameObject);
        if (h.Label != null) Destroy(h.Label.gameObject);
        if (h.Shadow != null) Destroy(h.Shadow.gameObject);
        foreach (Material m in new[] { h.BodyMat, h.StickMat, h.TriggerMat, h.AMat, h.BMat }) if (m != null) Destroy(m);
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { leftPos, leftRot, rightPos, rightRot, trigger })
        {
            if (a == null) continue;
            a.Disable(); a.Dispose();
        }
        leftPos = leftRot = rightPos = rightRot = trigger = null;
        DisposeFeedbackActions();
        DestroyHand(left); DestroyHand(right);
        left = right = null;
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

    /// <summary>Moves the keyboard / laser highlight to a widget (the start card puts it on the safe button).</summary>
    public void Highlight(ComboMenuWidget w) { if (Active && w != null) { Highlighted = w; RefreshHighlights(); } }

    public void End()
    {
        Active = false;
        ArrowNavigation = true;
        if (pressed != null) pressed.SetPressed(false);
        pressed = null; Hovered = null; Highlighted = null;
        if (widgets != null) foreach (ComboMenuWidget w in widgets) if (w != null) { w.SetHighlight(false); w.SetPressed(false); }
        widgets = null;
        if (left != null) SetLaser(left.Laser, false);
        if (right != null) SetLaser(right.Laser, false);   // the faint laser comes back next frame
    }

    // ---------------------------------------------------------------- per frame

    private void Update()
    {
        HeadsetMode = HeadsetPresent();
        if (HeadsetMode) { UpdateHands(); UpdateHandVisuals(); }
        else HideHands();
        if (!Active || plane == null || widgets == null) return;

        Ray ray;
        bool down;
        if (HeadsetMode && right != null && right.Tracked)
        {
            ray = new Ray(right.Root.position, right.Root.forward);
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
        if (ArrowNavigation && kb.upArrowKey.wasPressedThisFrame) MoveHighlight(-1);
        if (ArrowNavigation && kb.downArrowKey.wasPressedThisFrame) MoveHighlight(1);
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
        else if (Highlighted != null) Highlighted.Step(dir);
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

    /// <summary>One controller: a small body with a thumbstick, trigger and two buttons that light up when pressed, a laser and a hint label.</summary>
    private sealed class Hand
    {
        public bool Left;
        public Transform Root;
        public LineRenderer Laser;
        public Renderer Body, Stick, Trigger, ButtonA, ButtonB;
        public Material BodyMat, StickMat, TriggerMat, AMat, BMat;
        public Color BaseColor;
        public TextMesh Label, Shadow;
        public float LabelAlpha;
        public float StickLit, TriggerLit, ALit, BLit;   // time until which the part stays lit
        public bool Tracked;
    }

    private static readonly Color LitColor = new Color(1f, 0.95f, 0.15f, 1f);
    private static readonly Color LeftColor = new Color(0.25f, 0.55f, 1f, 1f);     // blue-ish
    private static readonly Color RightColor = new Color(1f, 0.55f, 0.15f, 1f);    // orange-ish

    private Hand left, right;
    private float handsBuiltTime;
    private InputAction rTrigger, rA, rB, rStickClick, rStick, lTrigger, lY, lStickClick, lStick;

    private void MakeFeedbackActions()
    {
        rTrigger = trigger;
        rA = MakeButton("<XRController>{RightHand}/primaryButton");
        rB = MakeButton("<XRController>{RightHand}/secondaryButton");
        rStickClick = MakeButton("<XRController>{RightHand}/{Primary2DAxisClick}");
        rStick = MakeValue("<XRController>{RightHand}/{Primary2DAxis}");
        lTrigger = MakeButton("<XRController>{LeftHand}/triggerPressed");
        lY = MakeButton("<XRController>{LeftHand}/secondaryButton");
        lStickClick = MakeButton("<XRController>{LeftHand}/{Primary2DAxisClick}");
        lStick = MakeValue("<XRController>{LeftHand}/{Primary2DAxis}");
    }

    private static InputAction MakeButton(string path)
    {
        var a = new InputAction(type: InputActionType.Button, binding: path);
        a.Enable();
        return a;
    }

    private void DisposeFeedbackActions()
    {
        foreach (InputAction a in new[] { rA, rB, rStickClick, rStick, lTrigger, lY, lStickClick, lStick })
        {
            if (a == null) continue;
            a.Disable(); a.Dispose();
        }
        rA = rB = rStickClick = rStick = lTrigger = lY = lStickClick = lStick = null;
        rTrigger = null;   // disposed with the other actions in OnDisable
    }

    private static Material UnlitMaterial(Color c)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        m.color = c;
        return m;
    }

    private void BuildHands()
    {
        Transform parent = null;
        GameObject owner = tracker != null ? tracker.Owner : null;
        if (owner != null) parent = FindDeep(owner.transform, "Camera Offset");
        if (parent == null && owner != null) parent = owner.transform;
        laserMaterial = new Material(Shader.Find("Sprites/Default"));
        left = MakeHand("Controller_Left", parent, true);
        right = MakeHand("Controller_Right", parent, false);
        handsBuiltTime = Time.unscaledTime;
    }

    private Hand MakeHand(string name, Transform parent, bool isLeft)
    {
        var h = new Hand { Left = isLeft, BaseColor = isLeft ? LeftColor : RightColor };
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        h.Root = root.transform;
        Color part = h.BaseColor * 0.55f; part.a = 1f;

        h.BodyMat = UnlitMaterial(h.BaseColor);
        h.StickMat = UnlitMaterial(part);
        h.TriggerMat = UnlitMaterial(part);
        h.AMat = UnlitMaterial(part);
        h.BMat = UnlitMaterial(part);
        // about 5 cm x 14 cm; forward is +Z
        h.Body = MakePart(root.transform, PrimitiveType.Cube, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.05f, 0.035f, 0.14f), h.BodyMat);
        h.Stick = MakePart(root.transform, PrimitiveType.Sphere, "Thumbstick", new Vector3(0f, 0.03f, 0.03f), Vector3.one * 0.026f, h.StickMat);
        h.Trigger = MakePart(root.transform, PrimitiveType.Cube, "Trigger", new Vector3(0f, -0.026f, 0.045f), new Vector3(0.014f, 0.022f, 0.024f), h.TriggerMat);
        h.ButtonA = MakePart(root.transform, PrimitiveType.Sphere, "ButtonPrimary", new Vector3(0.013f, 0.021f, -0.015f), Vector3.one * 0.014f, h.AMat);
        h.ButtonB = MakePart(root.transform, PrimitiveType.Sphere, "ButtonSecondary", new Vector3(-0.013f, 0.021f, -0.035f), Vector3.one * 0.014f, h.BMat);

        var lgo = new GameObject("Laser");
        lgo.transform.SetParent(root.transform, false);
        h.Laser = lgo.AddComponent<LineRenderer>();
        h.Laser.useWorldSpace = true;
        h.Laser.positionCount = 2;
        h.Laser.widthMultiplier = 0.004f;
        h.Laser.material = laserMaterial;
        h.Laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        h.Laser.enabled = false;

        // floating hint label (not a child of the hand: it always faces the head, not the controller)
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        h.Shadow = MakeLabel(name + "_HintShadow", parent, font, new Color(0f, 0f, 0f, 0f));
        h.Label = MakeLabel(name + "_Hint", parent, font, new Color(1f, 1f, 0.8f, 0f));
        h.Label.anchor = isLeft ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        h.Shadow.anchor = h.Label.anchor;
        h.Label.alignment = h.Shadow.alignment = isLeft ? TextAlignment.Right : TextAlignment.Left;
        root.SetActive(false);
        h.Label.gameObject.SetActive(false); h.Shadow.gameObject.SetActive(false);
        return h;
    }

    private static Renderer MakePart(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }

    private static TextMesh MakeLabel(string name, Transform parent, Font font, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMesh>();
        t.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        t.fontSize = 64;
        t.characterSize = 0.0048f;      // about 3 cm per line: readable at arm's length
        t.lineSpacing = 1.1f;
        t.color = color;
        return t;
    }

    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    private void UpdateHands()
    {
        if (left == null) BuildHands();
        PoseHand(left, leftPos, leftRot);
        PoseHand(right, rightPos, rightRot);
    }

    private static void PoseHand(Hand h, InputAction pos, InputAction rot)
    {
        if (h == null || pos == null || rot == null) return;
        Vector3 p = pos.ReadValue<Vector3>();
        h.Tracked = p != Vector3.zero;
        if (h.Root.gameObject.activeSelf != h.Tracked) h.Root.gameObject.SetActive(h.Tracked);
        if (!h.Tracked) return;
        h.Root.localPosition = p;
        h.Root.localRotation = rot.ReadValue<Quaternion>();
    }

    private void HideHands()
    {
        foreach (Hand h in new[] { left, right })
        {
            if (h == null) continue;
            if (h.Root.gameObject.activeSelf) h.Root.gameObject.SetActive(false);
            if (h.Label.gameObject.activeSelf) { h.Label.gameObject.SetActive(false); h.Shadow.gameObject.SetActive(false); }
        }
    }

    // Button feedback, the always-on faint laser and the hint labels. Runs every frame in headset mode, menu open or not.
    private void UpdateHandVisuals()
    {
        float now = Time.unscaledTime;
        const float hold = 0.12f;
        if (right != null)
        {
            if (rTrigger != null && rTrigger.IsPressed()) right.TriggerLit = now + hold;
            if (rA != null && rA.IsPressed()) right.ALit = now + hold;
            if (rB != null && rB.IsPressed()) right.BLit = now + hold;
            if ((rStickClick != null && rStickClick.IsPressed()) || (rStick != null && rStick.ReadValue<Vector2>().sqrMagnitude > 0.16f)) right.StickLit = now + hold;
            Light(right, now);
        }
        if (left != null)
        {
            if (lTrigger != null && lTrigger.IsPressed()) left.TriggerLit = now + hold;
            if (lY != null && lY.IsPressed()) left.BLit = now + hold;
            if ((lStickClick != null && lStickClick.IsPressed()) || (lStick != null && lStick.ReadValue<Vector2>().sqrMagnitude > 0.16f)) left.StickLit = now + hold;
            Light(left, now);
        }

        // short faint laser from the right hand at all times (the full menu laser overrides it while the menu is open)
        if (right != null && right.Tracked && !Active)
        {
            Color c = laserColor; c.a = 0.3f;
            right.Laser.startColor = right.Laser.endColor = c;
            right.Laser.SetPosition(0, right.Root.position);
            right.Laser.SetPosition(1, right.Root.position + right.Root.forward * faintLaserLength);
            right.Laser.enabled = true;
        }

        // labels: first 40 s after the hands appear, and whenever the menu is open; fade out otherwise
        bool show = ComboHints.ShowControllerHints && (Active || now - handsBuiltTime < hintSeconds);
        Camera cam = Camera.main;
        UpdateLabel(left, ComboHints.LeftHandLabels, show, cam, -1f);
        UpdateLabel(right, ComboHints.RightHandLabels, show, cam, 1f);
    }

    private static void Light(Hand h, float now)
    {
        SetLit(h.StickMat, h.StickLit > now, h.BaseColor * 0.55f);
        SetLit(h.TriggerMat, h.TriggerLit > now, h.BaseColor * 0.55f);
        SetLit(h.AMat, h.ALit > now, h.BaseColor * 0.55f);
        SetLit(h.BMat, h.BLit > now, h.BaseColor * 0.55f);
    }

    private static void SetLit(Material m, bool lit, Color baseColor)
    {
        baseColor.a = 1f;
        Color target = lit ? LitColor : baseColor;
        if (m.color != target) m.color = target;
    }

    private void UpdateLabel(Hand h, string text, bool show, Camera cam, float side)
    {
        if (h == null) return;
        float target = show && h.Tracked ? 1f : 0f;
        h.LabelAlpha = Mathf.MoveTowards(h.LabelAlpha, target, Time.unscaledDeltaTime / 1.2f);
        bool visible = h.LabelAlpha > 0.01f && cam != null;
        if (h.Label.gameObject.activeSelf != visible) { h.Label.gameObject.SetActive(visible); h.Shadow.gameObject.SetActive(visible); }
        if (!visible) return;

        // next to the controller, to the outside, facing the head
        Vector3 pos = h.Root.position + cam.transform.right * (0.11f * side) + cam.transform.up * 0.05f;
        Quaternion face = Quaternion.LookRotation(pos - cam.transform.position);    // TextMesh reads when it points away from the viewer
        if (h.Label.text != text) { h.Label.text = text; h.Shadow.text = text; }
        h.Label.transform.SetPositionAndRotation(pos, face);
        h.Shadow.transform.SetPositionAndRotation(pos + face * new Vector3(0.0018f, -0.0018f, 0.0015f), face);
        Color c = h.Label.color; c.a = h.LabelAlpha; h.Label.color = c;
        h.Shadow.color = new Color(0f, 0f, 0f, h.LabelAlpha * 0.85f);
    }

    private void UpdateLaser(Ray ray, bool haveHit, Vector3 hit)
    {
        // only the right laser points at the menu; the left one is a dim stub
        if (right != null && right.Root.gameObject.activeSelf)
        {
            Color c = Hovered != null ? laserHoverColor : laserColor;
            right.Laser.startColor = right.Laser.endColor = c;
            right.Laser.SetPosition(0, ray.origin);
            right.Laser.SetPosition(1, haveHit && Vector3.Distance(ray.origin, hit) < laserLength ? hit : ray.GetPoint(laserLength));
            right.Laser.enabled = true;
        }
        if (left != null && left.Root.gameObject.activeSelf)
        {
            Color d = laserColor; d.a = 0.25f;
            left.Laser.startColor = left.Laser.endColor = d;
            left.Laser.SetPosition(0, left.Root.position);
            left.Laser.SetPosition(1, left.Root.position + left.Root.forward * 0.3f);
            left.Laser.enabled = true;
        }
    }

    private static void SetLaser(LineRenderer l, bool on) { if (l != null) l.enabled = on; }
}

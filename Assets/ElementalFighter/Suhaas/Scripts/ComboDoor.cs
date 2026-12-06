using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum DoorState { Locked, Open }

/// <summary>
/// Level exit. Locked: red light, red "LOCKED" sign. Open: green pulsing light, sliding panels, a glowing doorway and a
/// chime. Used with the right controller ray + trigger (headset) or mouse click / Enter (laptop). The geometry comes from
/// Prefabs/Suhaas_Door.prefab (children found by name); the sign, hint text, light and chime are built at runtime.
/// </summary>
public class ComboDoor : MonoBehaviour
{
    [Header("Wired in the prefab")]
    [SerializeField] private Transform panelLeft;
    [SerializeField] private Transform panelRight;
    [SerializeField] private Renderer statusLight;
    [SerializeField] private Renderer glow;
    [SerializeField] private Collider useCollider;

    [Header("Behaviour")]
    [SerializeField] private float panelSlide = 0.6f;
    [SerializeField, Min(0.1f)] private float openSeconds = 1f;
    [SerializeField, Min(1f)] private float headsetMaxDistance = 8f;
    [SerializeField] private Vector3 signLocalPosition = new Vector3(0.1f, 2.45f, -0.19f);
    [SerializeField] private Vector3 hintLocalPosition = new Vector3(0f, 2.95f, -0.19f);

    public DoorState State { get; private set; } = DoorState.Locked;
    public bool Hovered { get; private set; }
    public string OpenSign { get; private set; } = "NEXT LEVEL";

    /// <summary>Raised when an open door is used.</summary>
    public event Action Used;
    /// <summary>Raised when a locked door is hovered or clicked (the level controller shows the "[LOCKED] ..." message).</summary>
    public event Action LockedTouched;
    /// <summary>The level controller can veto the Enter key (reveal / sandbox showing).</summary>
    public Func<bool> KeyAllowed;

    private static readonly Color Red = new Color(1f, 0.15f, 0.1f);
    private static readonly Color Green = new Color(0.2f, 1f, 0.35f);

    private TextMesh sign, hint;
    private Light doorLight;
    private AudioSource audioSource;
    private AudioClip chime;
    private float openT;                 // 0 closed .. 1 open
    private float hoverBlend;
    private string hintOverride;
    private bool wasHover, idlePrev;
    private int enterBlockedUntilFrame;
    private InputAction rightPos, rightRot, trigger, enter;
    private Vector3 leftClosed, rightClosed;
    private Material lightMat, glowMat;
    private Transform signBack, hintBack;   // black strips behind the sign texts, shown in high contrast

    /// <summary>Hint box (m): width stays, the text wraps to two lines from Large up and the box grows upwards (also read by the layout audit).</summary>
    public static Vector2 HintBox { get { float s = ComboTheme.Scale; return new Vector2(1.9f, 0.3f * s * (s > 1.1f ? 2f : 1f)); } }
    public static float HintLift { get { return (HintBox.y - 0.3f) * 0.5f + 0.4f * (ComboTheme.Scale - 1f); } }   // also clears the taller sign

    private static string WrapHint(string h)
    {
        if (ComboTheme.Scale <= 1.1f || h.Length < 18) return h;
        int mid = h.Length / 2, best = -1;
        for (int i = 0; i < h.Length; i++) if (h[i] == ' ' && (best < 0 || Mathf.Abs(i - mid) < Mathf.Abs(best - mid))) best = i;
        return best < 0 ? h : h.Substring(0, best) + '\n' + h.Substring(best + 1);
    }

    private void Awake()
    {
        if (panelLeft == null) panelLeft = transform.Find("PanelLeft");
        if (panelRight == null) panelRight = transform.Find("PanelRight");
        if (useCollider == null) useCollider = GetComponent<Collider>();
        if (statusLight == null) { Transform t = transform.Find("StatusLight"); if (t != null) statusLight = t.GetComponent<Renderer>(); }
        if (glow == null) { Transform t = transform.Find("Glow"); if (t != null) glow = t.GetComponent<Renderer>(); }
        if (panelLeft != null) leftClosed = panelLeft.localPosition;
        if (panelRight != null) rightClosed = panelRight.localPosition;
        if (statusLight != null) lightMat = statusLight.material;   // instances: the prefab asset stays untouched
        if (glow != null) glowMat = glow.material;

        sign = MakeText("Sign", signLocalPosition, 0.03f, TextAnchor.MiddleCenter);
        hint = MakeText("Hint", hintLocalPosition, 0.028f, TextAnchor.MiddleCenter);
        signBack = MakeBack("SignBack", signLocalPosition, new Vector2(1.5f, 0.36f));
        hintBack = MakeBack("HintBack", hintLocalPosition, new Vector2(2.1f, 0.22f));
        var lg = new GameObject("DoorLight");
        lg.transform.SetParent(transform, false);
        lg.transform.localPosition = new Vector3(0f, 1.4f, -0.8f);
        doorLight = lg.AddComponent<Light>();
        doorLight.type = LightType.Point; doorLight.range = 4f; doorLight.intensity = 0f;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false; audioSource.spatialBlend = 0f;
        ApplyVisuals(0f);
    }

    private Transform MakeBack(string name, Vector3 pos, Vector2 size)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(transform, false);
        q.transform.localPosition = pos + new Vector3(0f, 0f, 0.02f);
        q.transform.localRotation = Quaternion.identity;
        q.transform.localScale = new Vector3(size.x, size.y, 1f);
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Unlit/Color");
        var m = new Material(sh);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.black);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.black);
        q.GetComponent<Renderer>().sharedMaterial = m;
        q.SetActive(false);
        return q.transform;
    }

    private TextMesh MakeText(string name, Vector3 pos, float charSize, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;
        var tm = go.AddComponent<TextMesh>();
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        tm.font = f;
        go.GetComponent<MeshRenderer>().sharedMaterial = f.material;
        tm.anchor = anchor; tm.alignment = TextAlignment.Center;
        tm.characterSize = charSize; tm.fontSize = 48; tm.fontStyle = FontStyle.Bold;
        return tm;
    }

    private void OnEnable()
    {
        rightPos = new InputAction(type: InputActionType.Value, binding: "<XRController>{RightHand}/devicePosition"); rightPos.Enable();
        rightRot = new InputAction(type: InputActionType.Value, binding: "<XRController>{RightHand}/deviceRotation"); rightRot.Enable();
        trigger = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/triggerPressed"); trigger.Enable();
        enter = new InputAction(type: InputActionType.Button);
        enter.AddBinding("<Keyboard>/enter"); enter.AddBinding("<Keyboard>/numpadEnter"); enter.Enable();
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { rightPos, rightRot, trigger, enter }) if (a != null) { a.Disable(); a.Dispose(); }
        rightPos = rightRot = trigger = enter = null;
    }

    private void OnDestroy()
    {
        if (lightMat != null) Destroy(lightMat);
        if (glowMat != null) Destroy(glowMat);
    }

    // ---------------------------------------------------------------- state

    public void SetLocked()
    {
        State = DoorState.Locked;
        hintOverride = null;
    }

    /// <summary>Opens the door with the given sign ("NEXT LEVEL", "FINISH", "PLAY AGAIN").</summary>
    public void SetOpen(string signText, bool playChime = true)
    {
        OpenSign = signText;
        bool was = State == DoorState.Open;
        State = DoorState.Open;
        if (!was) enterBlockedUntilFrame = Time.frameCount + 2;   // the Enter that closed the score screen must not use the door
        if (!was && playChime) PlayChime();
    }

    /// <summary>Changes the sign of an already open door (level 3 after FINISH: "PLAY AGAIN").</summary>
    public void SetOpenSign(string signText) { OpenSign = signText; }

    // ---------------------------------------------------------------- per frame

    private void Update()
    {
        bool open = State == DoorState.Open;
        openT = Mathf.MoveTowards(openT, open ? 1f : 0f, Time.unscaledDeltaTime / openSeconds);
        float e = openT * openT * (3f - 2f * openT);   // smoothstep
        if (panelLeft != null) panelLeft.localPosition = leftClosed + new Vector3(-panelSlide * e, 0f, 0f);
        if (panelRight != null) panelRight.localPosition = rightClosed + new Vector3(panelSlide * e, 0f, 0f);

        bool hover = false, click = false;
        if (!ComboPause.IsPaused && !ComboLevelLoader.Loading) PollInput(out hover, out click);
        Hovered = hover;
        if (hover && !wasHover && !open && LockedTouched != null) LockedTouched();
        wasHover = hover;

        if (click)
        {
            if (open) { if (Used != null) Used(); }
            else if (LockedTouched != null) LockedTouched();
        }
        hoverBlend = Mathf.MoveTowards(hoverBlend, hover && open ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        ApplyVisuals(e);
    }

    private void PollInput(out bool hover, out bool click)
    {
        hover = click = false;
        Camera cam = Camera.main;
        bool stageIdle = KeyAllowed == null || KeyAllowed();
        if (ComboHints.Headset)
        {
            if (rightPos != null && useCollider != null && TryGetHandRay(cam, out Ray r) && useCollider.Raycast(r, out RaycastHit hit, headsetMaxDistance))
            {
                hover = true;
                click = trigger.WasPressedThisFrame();
            }
        }
        else if (cam != null && Mouse.current != null && useCollider != null)
        {
            Ray r = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (useCollider.Raycast(r, out RaycastHit hit, 100f))
            {
                hover = true;
                click = Mouse.current.leftButton.wasPressedThisFrame;
            }
        }
        // Enter on the laptop, only with an open door and nothing else using Enter right now (also not on the frame after)
        if (!ComboHints.Headset && State == DoorState.Open && stageIdle && idlePrev && Time.frameCount > enterBlockedUntilFrame && enter != null && enter.WasPressedThisFrame()) click = true;
        idlePrev = stageIdle;
    }

    private bool TryGetHandRay(Camera cam, out Ray ray)
    {
        ray = default(Ray);
        Vector3 p = rightPos.ReadValue<Vector3>();
        Quaternion q = rightRot.ReadValue<Quaternion>();
        if (p.sqrMagnitude < 1e-6f) return false;   // not tracked
        Transform space = cam != null ? cam.transform.parent : null;   // the rig's "Camera Offset" (tracking space)
        Vector3 wp = space != null ? space.TransformPoint(p) : p;
        Quaternion wr = space != null ? space.rotation * q : q;
        ray = new Ray(wp, wr * Vector3.forward);
        return true;
    }

    // ---------------------------------------------------------------- visuals

    private void ApplyVisuals(float e)
    {
        bool open = State == DoorState.Open;
        bool hc = ComboTheme.HighContrast;
        Color doorGreen = hc ? ComboTheme.White : Green, doorRed = hc ? ComboTheme.Yellow : Red;
        Color c = open ? doorGreen : doorRed;
        float pulse = open ? 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 4f) : 0.8f;
        SetColor(lightMat, c, pulse * 2.5f);
        if (open)
        {
            float a = Mathf.Lerp(0.22f, 0.55f, hoverBlend) * e;
            if (glowMat != null)
            {
                Color g = doorGreen; g.a = a;
                if (glowMat.HasProperty("_BaseColor")) glowMat.SetColor("_BaseColor", g);
                if (glowMat.HasProperty("_Color")) glowMat.SetColor("_Color", g);
            }
            if (doorLight != null) { doorLight.color = doorGreen; doorLight.intensity = (0.8f + 1.4f * hoverBlend) * e; }
        }
        else
        {
            if (glowMat != null)
            {
                Color g = doorRed; g.a = 0f;
                if (glowMat.HasProperty("_BaseColor")) glowMat.SetColor("_BaseColor", g);
                if (glowMat.HasProperty("_Color")) glowMat.SetColor("_Color", g);
            }
            if (doorLight != null) doorLight.intensity = Mathf.MoveTowards(doorLight.intensity, 0f, Time.unscaledDeltaTime * 3f);
        }
        if (glow != null) glow.enabled = open || openT > 0.001f;

        if (sign != null)
        {
            sign.text = open ? OpenSign : "LOCKED";
            sign.color = hc ? ComboTheme.Yellow : open ? Green : Red;
        }
        if (hint != null)
        {
            string h = "";
            if (!open) h = ComboText.T("door.locked", "Clear the level goals to open");
            else if (hoverBlend > 0.01f) h = ComboHints.DoorHint;
            if (hintOverride != null) h = hintOverride;
            hint.text = WrapHint(h);
            float sc = ComboTheme.Scale;
            hint.characterSize = 0.028f * sc;
            hint.transform.localPosition = hintLocalPosition + Vector3.up * HintLift;
            if (hintBack != null) { hintBack.localPosition = hintLocalPosition + new Vector3(0f, HintLift, 0.02f); hintBack.localScale = new Vector3(2.1f * Mathf.Min(sc, 1.1f), 0.22f * sc * (sc > 1.1f ? 2f : 1f), 1f); }
            sign.characterSize = 0.03f * sc;
            if (signBack != null) signBack.localScale = new Vector3(1.5f * sc, 0.36f * sc, 1f);
            hint.color = hc ? new Color(1f, 1f, 1f, 1f) : open ? new Color(1f, 1f, 1f, Mathf.Clamp01(hoverBlend * 1.5f)) : new Color(0.85f, 0.85f, 0.9f, 1f);
            if (hintBack != null) hintBack.gameObject.SetActive(hc && h.Length > 0 && (!open || hoverBlend > 0.01f || hintOverride != null));
            if (signBack != null) signBack.gameObject.SetActive(hc);
        }
    }

    private static void SetColor(Material m, Color c, float emissionScale)
    {
        if (m == null) return;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * emissionScale); }
    }

    private void PlayChime()
    {
        if (audioSource == null) return;
        if (chime == null)
        {
            const int rate = 44100;
            int n = (int)(rate * 0.9f);
            var data = new float[n];
            float[] notes = { 523.25f, 659.25f, 783.99f };   // C5 E5 G5
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float s = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float tk = t - k * 0.14f;
                    if (tk < 0f) continue;
                    s += Mathf.Sin(2f * Mathf.PI * notes[k] * tk) * Mathf.Exp(-4.5f * tk) * Mathf.Min(1f, tk * 400f);
                }
                data[i] = s * 0.22f;
            }
            chime = AudioClip.Create("DoorChime", n, 1, rate, false);
            chime.SetData(data, 0);
        }
        audioSource.PlayOneShot(chime, ComboAudio.SfxVolume);   // SFX volume from the pause menu
    }
}

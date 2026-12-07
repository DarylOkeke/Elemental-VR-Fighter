using System;
using UnityEngine;

public enum FaceExpressionId { Neutral, Smug, Ouch, BigPain, Worried, Terrified, Nervous, Shock, Laugh, Defeated, Sly }

/// <summary>Everything the face can show. All values lerp toward the target expression.</summary>
[Serializable]
public struct FaceExpression
{
    public float eyeOpenL, eyeOpenR, eyeSize, pupilScale;
    public float browAngleL, browAngleR;     // degrees, + = inner end raised (worried), - = inner end lowered (angry)
    public float browHeightL, browHeightR;   // metres
    public float mouthCurve;                 // +1 smile .. -1 frown
    public float mouthOpen;                  // 0 line .. 1 wide open
    public float mouthWidth, mouthSkew, mouthWobble;
    public float shake, bounce;
    public float sweat;                      // 0 / 1
    public float mark;                       // 0 normal eyes .. 1 drawn eyes (happy arc / X)
    public int markKind;                     // 1 happy arc, 2 X
    public Color tint;

    public static FaceExpression Lerp(FaceExpression a, FaceExpression b, float t)
    {
        FaceExpression r = a;
        r.eyeOpenL = Mathf.Lerp(a.eyeOpenL, b.eyeOpenL, t); r.eyeOpenR = Mathf.Lerp(a.eyeOpenR, b.eyeOpenR, t);
        r.eyeSize = Mathf.Lerp(a.eyeSize, b.eyeSize, t); r.pupilScale = Mathf.Lerp(a.pupilScale, b.pupilScale, t);
        r.browAngleL = Mathf.Lerp(a.browAngleL, b.browAngleL, t); r.browAngleR = Mathf.Lerp(a.browAngleR, b.browAngleR, t);
        r.browHeightL = Mathf.Lerp(a.browHeightL, b.browHeightL, t); r.browHeightR = Mathf.Lerp(a.browHeightR, b.browHeightR, t);
        r.mouthCurve = Mathf.Lerp(a.mouthCurve, b.mouthCurve, t); r.mouthOpen = Mathf.Lerp(a.mouthOpen, b.mouthOpen, t);
        r.mouthWidth = Mathf.Lerp(a.mouthWidth, b.mouthWidth, t); r.mouthSkew = Mathf.Lerp(a.mouthSkew, b.mouthSkew, t);
        r.mouthWobble = Mathf.Lerp(a.mouthWobble, b.mouthWobble, t);
        r.shake = Mathf.Lerp(a.shake, b.shake, t); r.bounce = Mathf.Lerp(a.bounce, b.bounce, t);
        r.sweat = Mathf.Lerp(a.sweat, b.sweat, t); r.mark = Mathf.Lerp(a.mark, b.mark, t);
        r.markKind = b.mark > 0.01f ? b.markKind : a.markKind;
        r.tint = Color.Lerp(a.tint, b.tint, t);
        return r;
    }

    private static readonly Color Skin = new Color(1f, 0.84f, 0.35f);

    private static FaceExpression Base()
    {
        return new FaceExpression
        {
            eyeOpenL = 1f, eyeOpenR = 1f, eyeSize = 1f, pupilScale = 1f, mouthWidth = 1f, tint = Skin
        };
    }

    public static FaceExpression Get(FaceExpressionId id)
    {
        FaceExpression e = Base();
        switch (id)
        {
            case FaceExpressionId.Smug:       // one brow up, lazy eyes, lopsided smirk
                e.eyeOpenL = 0.55f; e.eyeOpenR = 0.8f; e.browAngleL = 12f; e.browHeightL = 0.1f; e.browAngleR = -12f; e.browHeightR = -0.03f;
                e.mouthCurve = 0.7f; e.mouthWidth = 0.75f; e.mouthSkew = 1f; break;
            case FaceExpressionId.Sly:        // quick one-brow-up look
                e.eyeOpenL = 0.75f; e.eyeOpenR = 0.75f; e.pupilScale = 0.9f; e.browAngleL = 6f; e.browHeightL = 0.13f; e.browAngleR = -8f;
                e.mouthCurve = 0.35f; e.mouthWidth = 0.6f; e.mouthSkew = 0.8f; break;
            case FaceExpressionId.Ouch:       // small wince
                e.eyeOpenL = e.eyeOpenR = 0.55f; e.browAngleL = e.browAngleR = 16f; e.browHeightL = e.browHeightR = -0.02f;
                e.mouthCurve = -0.45f; e.mouthWidth = 0.55f; e.mouthOpen = 0.12f; e.tint = new Color(1f, 0.75f, 0.55f); break;
            case FaceExpressionId.BigPain:    // squeezed eyes, open mouth, red
                e.eyeOpenL = e.eyeOpenR = 0.1f; e.browAngleL = e.browAngleR = -22f; e.browHeightL = e.browHeightR = -0.07f;
                e.mouthCurve = -0.2f; e.mouthWidth = 0.95f; e.mouthOpen = 0.85f; e.shake = 0.02f; e.tint = new Color(1f, 0.38f, 0.32f); break;
            case FaceExpressionId.Worried:    // brows up and together, small frown, sweat
                e.pupilScale = 0.85f; e.browAngleL = e.browAngleR = 26f; e.browHeightL = e.browHeightR = 0.09f;
                e.mouthCurve = -0.5f; e.mouthWidth = 0.5f; e.sweat = 1f; e.tint = new Color(1f, 0.9f, 0.55f); break;
            case FaceExpressionId.Terrified:  // huge eyes, tiny pupils, wobbling mouth, shake
                e.eyeSize = 1.35f; e.pupilScale = 0.35f; e.browAngleL = e.browAngleR = 32f; e.browHeightL = e.browHeightR = 0.16f;
                e.mouthCurve = -0.3f; e.mouthWidth = 0.9f; e.mouthOpen = 0.35f; e.mouthWobble = 1f; e.shake = 0.03f; e.sweat = 1f;
                e.tint = new Color(0.78f, 0.95f, 0.8f); break;
            case FaceExpressionId.Nervous:    // sweat drop, wobbly smile
                e.pupilScale = 0.8f; e.browAngleL = e.browAngleR = 14f; e.browHeightL = e.browHeightR = 0.05f;
                e.mouthCurve = 0.4f; e.mouthWidth = 0.65f; e.mouthWobble = 0.7f; e.sweat = 1f; break;
            case FaceExpressionId.Shock:      // round open mouth, wide eyes
                e.eyeSize = 1.25f; e.pupilScale = 0.5f; e.browHeightL = e.browHeightR = 0.17f; e.mouthWidth = 0.4f; e.mouthOpen = 1f; break;
            case FaceExpressionId.Laugh:      // closed happy eyes, big grin, bounce
                e.eyeOpenL = e.eyeOpenR = 0f; e.mark = 1f; e.markKind = 1; e.browHeightL = e.browHeightR = 0.06f;
                e.mouthCurve = 1f; e.mouthWidth = 1.1f; e.mouthOpen = 0.7f; e.bounce = 0.05f; e.tint = new Color(1f, 0.88f, 0.45f); break;
            case FaceExpressionId.Defeated:   // X eyes, drooping mouth, grey
                e.eyeOpenL = e.eyeOpenR = 0f; e.mark = 1f; e.markKind = 2; e.browAngleL = e.browAngleR = 20f; e.browHeightL = e.browHeightR = -0.03f;
                e.mouthCurve = -0.85f; e.mouthWidth = 0.7f; e.tint = new Color(0.6f, 0.6f, 0.66f); break;
            default: e.mouthCurve = 0.05f; e.mouthWidth = 0.6f; break;   // Neutral
        }
        return e;
    }
}

/// <summary>Materials of the face (unlit URP): the plate colour is changed per frame through a property block.</summary>
public class FaceMaterials
{
    public Material plate, outline, dark, white, sweat;

    public static Material Make(string name, Color c)
    {
        var m = ComboMaterials.Unlit(c);
        m.name = name;
        return m;
    }

    public static FaceMaterials CreateRuntime()
    {
        return new FaceMaterials
        {
            plate = Make("Face_Plate", Color.white), outline = Make("Face_Outline", new Color(0.08f, 0.06f, 0.1f)),
            dark = Make("Face_Dark", new Color(0.07f, 0.05f, 0.09f)), white = Make("Face_White", Color.white),
            sweat = Make("Face_Sweat", new Color(0.45f, 0.8f, 1f))
        };
    }
}

/// <summary>
/// A cartoon face of primitives and LineRenderers on a head plate above the dummy. One expression struct drives every feature;
/// features lerp toward the target in about 0.15 s. Reactions come from the existing events (hit, combo, ultimate, lure, level);
/// a stronger reaction interrupts a weaker one. F9 cycles every expression (preview). Everything is optional: a scene without a
/// tracker, meter, lure spawner or level controller just stays calm.
/// </summary>
[DisallowMultipleComponent]
public class ComboFace : MonoBehaviour
{
    public const float PlateWidth = 1.4f, PlateHeight = 0.9f, LerpTime = 0.14f;
    public static string CurrentName { get; private set; } = "-";

    // ---------------------------------------------------------------- hierarchy (builder and runtime fallback)

    public static void Build(Transform root, FaceMaterials m)
    {
        // neck: joins the floating head plate to the dummy cube below (root is 1.35 m above the cube centre)
        Prim("Neck", root, PrimitiveType.Cylinder, new Vector3(0f, -0.62f, 0f), new Vector3(0.3f, 0.22f, 0.3f), m.outline);
        var head = new GameObject("Head").transform; head.SetParent(root, false);
        Prim("Outline", head, PrimitiveType.Sphere, new Vector3(0f, 0f, -0.02f), new Vector3(PlateWidth + 0.1f, PlateHeight + 0.1f, 0.34f), m.outline);
        Prim("Plate", head, PrimitiveType.Sphere, Vector3.zero, new Vector3(PlateWidth, PlateHeight, 0.34f), m.plate);
        for (int s = 0; s < 2; s++)
        {
            string n = s == 0 ? "L" : "R"; float x = s == 0 ? -0.33f : 0.33f;
            var eye = new GameObject("Eye" + n).transform; eye.SetParent(head, false); eye.localPosition = new Vector3(x, 0.04f, 0.17f);
            Prim("White", eye, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.36f, 0.36f, 0.1f), m.white);
            Prim("Pupil", eye, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.05f), new Vector3(0.15f, 0.15f, 0.05f), m.dark);
            Line("Mark", eye, 5, 0.045f, m.dark).transform.localPosition = new Vector3(0f, 0f, 0.07f);
            var brow = new GameObject("Brow" + n).transform; brow.SetParent(head, false); brow.localPosition = new Vector3(x, 0.27f, 0.18f);
            var bar = Prim("Bar", brow, PrimitiveType.Capsule, Vector3.zero, new Vector3(0.1f, 0.18f, 0.1f), m.dark);
            bar.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
        var mouth = Line("Mouth", head, 17, 0.055f, m.dark); mouth.transform.localPosition = new Vector3(0f, -0.2f, 0.18f);
        var sweat = new GameObject("Sweat").transform; sweat.SetParent(head, false); sweat.localPosition = new Vector3(0.55f, 0.2f, 0.2f);
        Prim("Drop", sweat, PrimitiveType.Sphere, new Vector3(0f, -0.04f, 0f), new Vector3(0.12f, 0.12f, 0.05f), m.sweat);
        var tip = Prim("Tip", sweat, PrimitiveType.Cube, new Vector3(0f, 0.05f, 0f), new Vector3(0.085f, 0.085f, 0.04f), m.sweat);
        tip.localRotation = Quaternion.Euler(0f, 0f, 45f);
    }

    private static Transform Prim(string name, Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Collider c = g.GetComponent<Collider>(); if (c != null) DestroyImmediate(c);
        g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = scale;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return g.transform;
    }

    private static LineRenderer Line(string name, Transform parent, int points, float width, Material mat)
    {
        var g = new GameObject(name); g.transform.SetParent(parent, false);
        var l = g.AddComponent<LineRenderer>();
        l.useWorldSpace = false; l.positionCount = points; l.widthMultiplier = width; l.numCapVertices = 4; l.numCornerVertices = 3;
        l.sharedMaterial = mat; l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.receiveShadows = false;
        l.alignment = LineAlignment.View;
        return l;
    }

    // ---------------------------------------------------------------- runtime

    private struct Held { public bool on; public FaceExpressionId id; public int prio; }

    private Transform head, eyeL, eyeR, whiteL, whiteR, pupilL, pupilR, browL, browR, sweat;
    private LineRenderer mouth, markL, markR;
    private Renderer plate;
    private MaterialPropertyBlock block;
    private TextMesh label;
    private float labelUnitHeight;
    /// <summary>Just under the head plate (plate bottom is at -0.5 with the outline).</summary>
    private const float LabelY = -0.55f;
    /// <summary>Text height in metres: 0.8 m at 7.5 m = 6.1 degrees from the standing head.</summary>
    private const float LabelHeight = 0.8f;

    private FaceExpression current, target;
    private FaceExpressionId targetId = FaceExpressionId.Neutral;
    private float timedUntil = -1f; private int timedPrio; private FaceExpressionId timedId;
    private bool defeated;
    private Color flashColor; private float flashAmt;
    private float nextBlink, blinkStart = -1f;
    private int preview = -1;
    private bool shown = true;
    private Transform neck;
    private GameObject anchor;   // the dummy the face floats above; the neck is hidden while it is switched off (sequences on)

    /// <summary>The face is a scene root (not a child of the dummy, which the sequence runner switches off); this is the dummy it belongs to.</summary>
    public void SetAnchor(GameObject dummy) { anchor = dummy; }
    private ComboProgression progression;
    private AudioSource audioSource;
    private static AudioClip grunt, chuckle, gasp;

    private ComboTracker tracker; private UltimateMeter meter; private ComboLureSpawner lures; private ComboLevelController level;
    private UnityEngine.InputSystem.InputAction previewKey;

    private void Awake()
    {
        if (transform.Find("Head") == null) Build(transform, FaceMaterials.CreateRuntime());
        head = transform.Find("Head");
        neck = transform.Find("Neck");
        plate = head.Find("Plate").GetComponent<Renderer>();
        eyeL = head.Find("EyeL"); eyeR = head.Find("EyeR");
        whiteL = eyeL.Find("White"); whiteR = eyeR.Find("White"); pupilL = eyeL.Find("Pupil"); pupilR = eyeR.Find("Pupil");
        markL = eyeL.Find("Mark").GetComponent<LineRenderer>(); markR = eyeR.Find("Mark").GetComponent<LineRenderer>();
        browL = head.Find("BrowL"); browR = head.Find("BrowR"); sweat = head.Find("Sweat");
        mouth = head.Find("Mouth").GetComponent<LineRenderer>();
        current = target = FaceExpression.Get(FaceExpressionId.Neutral);
        nextBlink = Time.time + UnityEngine.Random.Range(2f, 5f);
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false; audioSource.spatialBlend = 0f;
    }

    private void OnEnable()
    {
        previewKey = new UnityEngine.InputSystem.InputAction(type: UnityEngine.InputSystem.InputActionType.Button, binding: "<Keyboard>/f9");
        previewKey.performed += c => CyclePreview();
        previewKey.Enable();
    }

    private void OnDisable()
    {
        if (previewKey != null) { previewKey.Disable(); previewKey.Dispose(); previewKey = null; }
        CurrentName = "-";
    }

    private void Start()
    {
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            meter = tracker.GetComponent<UltimateMeter>();
            tracker.OnHitCounted += OnHit;
            tracker.OnComboReset += OnComboReset;
            if (meter != null) meter.OnUltimateActivated += OnUltimate;
        }
        progression = FindAnyObjectByType<ComboProgression>();
        lures = FindAnyObjectByType<ComboLureSpawner>();
        if (lures != null) { lures.OnLureTaken += OnLureTaken; lures.OnLureSpawned += OnLureSpawned; }
        level = ComboLevelController.Instance;
        if (level != null) { level.OnLevelCompleted += OnLevelCompleted; React(FaceExpressionId.Smug, 1.5f, 30); }   // level start
    }

    private void OnDestroy()
    {
        if (tracker != null) { tracker.OnHitCounted -= OnHit; tracker.OnComboReset -= OnComboReset; }
        if (meter != null) meter.OnUltimateActivated -= OnUltimate;
        if (lures != null) { lures.OnLureTaken -= OnLureTaken; lures.OnLureSpawned -= OnLureSpawned; }
        if (level != null) level.OnLevelCompleted -= OnLevelCompleted;
    }

    // ---------------------------------------------------------------- reactions

    /// <summary>Priority: Defeated 100 (held), Shock 80, Big Pain 70, Laugh 60, Ouch 45/50, Terrified 40 (held), Worried 35 (held), Smug 30, Sly 25, Nervous 20 (held).</summary>
    public void React(FaceExpressionId id, float seconds, int prio)
    {
        if (Time.time < timedUntil && prio < timedPrio) return;     // a stronger reaction is still showing
        timedId = id; timedPrio = prio; timedUntil = Time.time + seconds;
    }

    private void OnHit(HitEvent hit, HitJudgement j)
    {
        switch (j)
        {
            case HitJudgement.Perfect: React(FaceExpressionId.BigPain, 0.7f, 70); Play(0); break;
            case HitJudgement.Good: React(FaceExpressionId.Ouch, 0.45f, 50); break;
            default: React(FaceExpressionId.Ouch, 0.3f, 45); break;
        }
        flashColor = ElementColor(hit.Element); flashAmt = 0.85f;
    }

    private static Color ElementColor(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return new Color(1f, 0.5f, 0.1f);
            case ElementType.Water: return new Color(0.3f, 0.6f, 1f);
            case ElementType.Earth: return new Color(0.55f, 0.35f, 0.15f);
            default: return Color.white;
        }
    }

    private void OnComboReset(int length) { if (length >= 3) React(FaceExpressionId.Smug, 1.2f, 30); }
    private void OnUltimate(ElementType e) { React(FaceExpressionId.Shock, 1f, 80); Play(2); }
    private void OnLureTaken(LureType t) { React(FaceExpressionId.Laugh, 1.2f, 60); Play(1); }
    private void OnLureSpawned(LureType t) { React(FaceExpressionId.Sly, 0.6f, 25); }
    private void OnLevelCompleted(ComboLevelStats s) { defeated = true; }

    private Held HeldState()
    {
        if (defeated) return new Held { on = true, id = FaceExpressionId.Defeated, prio = 100 };
        int combo = tracker != null ? tracker.CurrentCombo : 0;
        if (combo >= 10) return new Held { on = true, id = FaceExpressionId.Terrified, prio = 40 };
        if (combo >= 5) return new Held { on = true, id = FaceExpressionId.Worried, prio = 35 };
        if (meter != null && meter.Normalized >= 0.999f) return new Held { on = true, id = FaceExpressionId.Nervous, prio = 20 };
        return new Held { on = false, id = FaceExpressionId.Neutral, prio = 0 };
    }

    private bool StageCardUp()
    {
        if (ComboScoreScreen.IsOpen || ComboStartCard.IsOpen) return true;
        if (level != null && (level.IntroOpen || level.CardVisible)) return true;
        return progression != null && progression.Stage != ProgressionStage.Idle;
    }

    // ---------------------------------------------------------------- preview (F9)

    private void CyclePreview()
    {
        int count = Enum.GetValues(typeof(FaceExpressionId)).Length;
        preview = preview + 1 >= count ? -1 : preview + 1;
        if (preview >= 0) ShowLabel(true); else ShowLabel(false);
    }

    private void ShowLabel(bool on)
    {
        if (on && label == null)
        {
            var g = new GameObject("PreviewLabel"); g.transform.SetParent(transform, false); g.transform.localPosition = new Vector3(0f, LabelY, 0.25f);   // child of the root (positive scale, no flip); its rotation is set world-space every frame
            label = g.AddComponent<TextMesh>();
            label.font = ComboUiKit.Font; label.fontSize = 100; label.characterSize = 0.12f; label.anchor = TextAnchor.UpperCenter;
            label.alignment = TextAlignment.Center; label.color = Color.white; labelUnitHeight = 0f;
            g.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
        }
        if (label != null) label.gameObject.SetActive(on);
    }

    // ---------------------------------------------------------------- sounds (tiny procedural clips at the SFX volume)

    private void Play(int which)
    {
        if (audioSource == null) return;
        if (grunt == null)
        {
            grunt = ComboUiKit.MakeClip("FaceGrunt", 0.2f, t => (Mathf.Sin(2f * Mathf.PI * (150f - 120f * t) * t) * 0.7f + (UnityEngine.Random.value - 0.5f) * 0.5f) * Mathf.Exp(-9f * t) * Mathf.Min(1f, t * 200f));
            chuckle = ComboUiKit.MakeClip("FaceChuckle", 0.45f, t =>
            {
                float pulse = Mathf.Max(0f, Mathf.Sin(t * 2f * Mathf.PI * 7f));
                return Mathf.Sin(2f * Mathf.PI * (330f + 40f * Mathf.Sin(t * 20f)) * t) * pulse * pulse * Mathf.Exp(-3.5f * t) * 0.6f;
            });
            gasp = ComboUiKit.MakeClip("FaceGasp", 0.3f, t => (UnityEngine.Random.value - 0.5f) * 1.2f * Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI) * (0.4f + 0.6f * t / 0.3f));
        }
        AudioClip c = which == 0 ? grunt : which == 1 ? chuckle : gasp;
        audioSource.PlayOneShot(c, 0.45f * ComboAudio.SfxVolume);
    }

    // ---------------------------------------------------------------- per frame

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        Camera cam = Camera.main;
        if (cam != null)   // yaw only
        {
            Vector3 d = cam.transform.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
        }
        // the face sits where the stage cards (intro, reveal, sandbox, score) appear in the view: it steps aside while one is up
        bool hide = StageCardUp();
        if (hide == shown) { shown = !hide; for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(shown); }
        if (neck != null)
        {
            bool wantNeck = shown && (anchor == null || anchor.activeInHierarchy);
            if (neck.gameObject.activeSelf != wantNeck) neck.gameObject.SetActive(wantNeck);
        }
        if (dt <= 0f) return;                       // paused: the face freezes

        // choose the target expression
        Held held = HeldState();
        bool timed = Time.time < timedUntil;
        FaceExpressionId id = FaceExpressionId.Neutral; int prio = 0;
        if (held.on) { id = held.id; prio = held.prio; }
        if (timed && timedPrio >= prio) { id = timedId; prio = timedPrio; }
        if (preview >= 0) id = (FaceExpressionId)preview;
        targetId = id; target = FaceExpression.Get(id);
        CurrentName = preview >= 0 ? "PREVIEW " + id : id.ToString();
        if (label != null && preview >= 0) { label.text = id.ToString(); labelUnitHeight = 0f; }
        UpdateLabel(cam);

        current = FaceExpression.Lerp(current, target, 1f - Mathf.Exp(-dt / LerpTime));
        flashAmt = Mathf.MoveTowards(flashAmt, 0f, dt * 3.5f);
        Apply(cam, dt);
    }

    // Billboard, yaw only: TextMesh text reads from its -Z side, so the transform's forward must point AWAY from the camera.
    private void UpdateLabel(Camera cam)
    {
        if (label == null || !label.gameObject.activeSelf || cam == null) return;
        Transform lt = label.transform;
        Vector3 away = lt.position - cam.transform.position; away.y = 0f;
        if (away.sqrMagnitude > 0.001f) lt.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        if (labelUnitHeight <= 0f)      // measure once per text at scale 1, then scale to the wanted height
        {
            lt.localScale = Vector3.one;
            float h = label.GetComponent<MeshRenderer>().bounds.size.y;
            if (h > 0.0001f) labelUnitHeight = h;
        }
        if (labelUnitHeight > 0f) lt.localScale = Vector3.one * (LabelHeight / labelUnitHeight);
    }

    private void Apply(Camera cam, float dt)
    {
        float t = Time.time;
        // blink
        float blink = 1f;
        if (blinkStart < 0f && t >= nextBlink) blinkStart = t;
        if (blinkStart >= 0f)
        {
            float p = (t - blinkStart) / 0.14f;
            if (p >= 1f) { blinkStart = -1f; nextBlink = t + UnityEngine.Random.Range(2f, 5f); }
            else blink = Mathf.Abs(p * 2f - 1f);
        }
        // head: breathing, bounce, shake
        Vector3 hp = new Vector3(0f, Mathf.Sin(t * 1.3f) * 0.02f + Mathf.Abs(Mathf.Sin(t * 14f)) * current.bounce, 0f);
        hp += new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f), 0f) * current.shake;
        head.localPosition = hp;
        // plate tint with the element flash
        Color c = Color.Lerp(current.tint, flashColor, flashAmt);
        if (block == null) block = new MaterialPropertyBlock();
        plate.GetPropertyBlock(block); block.SetColor("_BaseColor", c); block.SetColor("_Color", c); plate.SetPropertyBlock(block);
        // look at the camera, limited range
        Vector2 look = Vector2.zero;
        if (cam != null)
        {
            Vector3 dir = head.InverseTransformPoint(cam.transform.position).normalized;
            look = new Vector2(Mathf.Clamp(dir.x, -1f, 1f), Mathf.Clamp(dir.y - 0.1f, -1f, 1f)) * 0.07f;
        }
        bool marks = current.mark > 0.5f;
        Eye(eyeL, whiteL, pupilL, markL, current.eyeOpenL * blink, look, marks);
        Eye(eyeR, whiteR, pupilR, markR, current.eyeOpenR * blink, look, marks);
        Brow(browL, current.browAngleL, current.browHeightL, 1f);
        Brow(browR, current.browAngleR, current.browHeightR, -1f);
        DrawMouth(t);
        // sweat drop slides a little
        float s = Mathf.Clamp01(current.sweat);
        sweat.gameObject.SetActive(s > 0.05f);
        sweat.localScale = Vector3.one * s;
        sweat.localPosition = new Vector3(0.55f, 0.2f - 0.05f * Mathf.Repeat(t * 0.6f, 1f), 0.2f);
    }

    private void Eye(Transform eye, Transform white, Transform pupil, LineRenderer mark, float open, Vector2 look, bool marks)
    {
        float size = current.eyeSize;
        float h = Mathf.Max(0.03f, open);
        white.gameObject.SetActive(!marks && open > 0.02f);
        white.localScale = new Vector3(0.36f * size, 0.36f * size * h, 0.1f);
        bool showPupil = !marks && open > 0.2f;
        pupil.gameObject.SetActive(showPupil);
        float ps = 0.15f * current.pupilScale * size;
        pupil.localScale = new Vector3(ps, ps * Mathf.Min(1f, h * 1.2f), 0.05f);
        pupil.localPosition = new Vector3(look.x * size, look.y * h * size, 0.05f);
        mark.gameObject.SetActive(marks);
        if (marks)
        {
            if (current.markKind == 2)
            {
                mark.positionCount = 5;
                mark.SetPositions(new[] { new Vector3(-0.13f, -0.13f, 0f), new Vector3(0.13f, 0.13f, 0f), Vector3.zero, new Vector3(-0.13f, 0.13f, 0f), new Vector3(0.13f, -0.13f, 0f) });
            }
            else
            {
                mark.positionCount = 7;
                for (int i = 0; i < 7; i++) { float x = Mathf.Lerp(-0.16f, 0.16f, i / 6f); mark.SetPosition(i, new Vector3(x, 0.09f * (1f - (x / 0.16f) * (x / 0.16f)) - 0.03f, 0f)); }
            }
        }
    }

    private static void Brow(Transform brow, float angle, float height, float side)
    {
        brow.localPosition = new Vector3(-0.33f * side, 0.27f + height * 0.8f, 0.18f);
        brow.localRotation = Quaternion.Euler(0f, 0f, angle * side);   // + = inner end up (left brow rotates CCW, right CW)
    }

    private void DrawMouth(float t)
    {
        const int N = 17;
        float halfW = 0.4f * current.mouthWidth, H = current.mouthOpen * 0.3f;
        for (int i = 0; i < N; i++)
        {
            bool lower = i <= 8;
            float u = lower ? -1f + i * 0.25f : 1f - (i - 8) * 0.25f;
            float y = current.mouthCurve * 0.14f * (u * u - 0.5f) + current.mouthSkew * 0.09f * u;
            float round = Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
            y += (lower ? -1f : 1f) * H * 0.5f * round;
            y += current.mouthWobble * 0.03f * Mathf.Sin(t * 25f + i * 1.3f);
            mouth.SetPosition(i, new Vector3(u * halfW, y, 0f));
        }
    }
}

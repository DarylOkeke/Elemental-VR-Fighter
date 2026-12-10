using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Makes the teammates' combo system (ComboTracker + UltimateMeter) drive the ultimates in ElementalArena.
///  - finds the combo system the bootstrap/scene created (or builds one if none shows up)
///  - the meter only charges during the Fighting state and is cleared when a round starts / the match returns to Waiting
///  - UltimateState.Gate: an ultimate can only start when the meter is full, and starting one empties it
///  - draws a small head-following HUD with the meter, the combo count and "ready" feedback
/// Goes on the local rig root (FighterRig adds it). Deliberately NOT named "Combo*" / "*Ultimate*" so FighterRig never pauses it.
/// </summary>
public class ArenaMeter : MonoBehaviour
{
    public static ArenaMeter Instance { get; private set; }

    public bool showHud = false;   // the scene's combo HUD already shows everything; set true for the extra bar
    public float distance = 1.7f;
    public float azimuthDeg = 30f;      // + = right of where you face (the combo HUD from the scene sits on the left)
    public float pitchDownDeg = 14f;
    public float follow = 12f;
    public float createAfterSeconds = 8f;

    ComboTracker tracker;
    UltimateMeter meter;
    ComboResources resources;

    Canvas canvas;
    Image fill, windowFill;
    TextMeshProUGUI title, comboText, hint;
    float nextFind, born, flashUntil, consumeAt = -1f;
    bool warned, ultWasActive, placed;
    MatchState? lastState;
    Vector3 yawForward = Vector3.forward;

    void OnEnable()
    {
        Instance = this;
        born = Time.unscaledTime;
        UltimateState.Gate = Allow;
    }

    void OnDisable()
    {
        if (Instance == this) { Instance = null; UltimateState.Gate = null; }
    }

    void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    // ------------------------------------------------------------------ gate

    static bool Allow(ElementType element)
    {
        ArenaMeter a = Instance;
        if (a == null || a.meter == null) return true;          // no combo system: never lock the player out
        if (a.meter.Unlocked && a.meter.IsFull) { a.consumeAt = Time.unscaledTime + 0.15f; return true; }
        a.flashUntil = Time.unscaledTime + 1.6f;
        return false;
    }

    // ------------------------------------------------------------------ system

    void FindSystem()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>(FindObjectsInactive.Include);
        if (tracker != null)
        {
            if (meter == null) meter = tracker.GetComponent<UltimateMeter>();
            if (resources == null) resources = tracker.GetComponent<ComboResources>();
            if (tracker.Owner != gameObject) tracker.Owner = gameObject;   // hits by this rig count
        }
        else if (Time.unscaledTime - born > createAfterSeconds) BuildSystem();
    }

    void BuildSystem()
    {
        if (GameObject.Find("Suhaas_ComboGame") != null) return;
        GameObject root = new GameObject("Suhaas_ComboGame");
        ComboTuning tuning = root.AddComponent<ComboTuning>();
        tuning.SetToleranceScale(2f);
        root.AddComponent<ComboJudge>();
        ComboTracker t = root.AddComponent<ComboTracker>();
        t.Owner = gameObject;
        root.AddComponent<UltimateMeter>();
        root.AddComponent<ComboResources>();
        root.AddComponent<ComboStateHolder>();
        Debug.Log("[ArenaMeter] No combo system in the scene - built one.");
    }

    void ResetAll()
    {
        if (resources != null) resources.ResetAll();
        else
        {
            if (tracker != null) tracker.ResetAll();
            if (meter != null) meter.ResetMeter();
        }
    }

    // ------------------------------------------------------------------ update

    void Update()
    {
        if (Time.unscaledTime >= nextFind && (tracker == null || meter == null))
        {
            nextFind = Time.unscaledTime + 0.5f;
            FindSystem();
        }
        else if (tracker != null && tracker.Owner != gameObject) tracker.Owner = gameObject;

        MatchManager mm = MatchManager.Instance;
        MatchState? state = mm != null && PhotonNetwork.InRoom ? mm.State : (MatchState?)null;

        if (meter != null)
        {
            meter.Unlocked = state == MatchState.Fighting;          // the meter only charges in a live round
            if (state != lastState && (state == MatchState.Countdown || state == MatchState.Waiting)) ResetAll();
        }
        lastState = state;

        // an ultimate was allowed: make sure the meter ends up empty even if the watcher script is missing
        bool active = UltimateState.IsAnyUltimateActive;
        if (consumeAt > 0f && Time.unscaledTime >= consumeAt)
        {
            consumeAt = -1f;
            if (meter != null && meter.IsFull && UltimateState.IsAnyUltimateActive) meter.ResetMeter();
        }
        ultWasActive = active;

        if (!warned && meter == null && Time.unscaledTime - born > createAfterSeconds + 3f)
        {
            warned = true;
            Debug.LogWarning("[ArenaMeter] Still no ComboTracker/UltimateMeter - ultimates are NOT gated.");
        }
    }

    void LateUpdate()
    {
        if (!showHud) { if (canvas != null) canvas.enabled = false; return; }
        if (canvas == null) BuildHud();

        MatchManager mm = MatchManager.Instance;
        bool inMatch = mm != null && PhotonNetwork.InRoom &&
                       (mm.State == MatchState.Fighting || mm.State == MatchState.Countdown || mm.State == MatchState.RoundOver);
        canvas.enabled = inMatch && meter != null;
        if (!canvas.enabled) return;

        Follow();

        float n = Mathf.Clamp01(meter.Normalized);
        fill.rectTransform.anchorMax = new Vector2(n, 1f);
        bool full = meter.IsFull;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f);
        fill.color = full ? Color.Lerp(new Color(1f, 0.75f, 0.1f), new Color(1f, 0.95f, 0.5f), pulse) : Color.Lerp(new Color(0.2f, 0.55f, 1f), new Color(0.55f, 0.3f, 1f), n);

        title.text = full ? "ULTIMATE READY" : "ULTIMATE  " + Mathf.FloorToInt(n * 100f) + "%";
        int combo = tracker != null ? tracker.CurrentCombo : 0;
        comboText.text = combo > 0 ? "COMBO  x" + combo : "";
        windowFill.rectTransform.anchorMax = new Vector2(tracker != null ? tracker.WindowRemaining01 : 0f, 1f);

        if (Time.unscaledTime < flashUntil) hint.text = "NOT CHARGED YET - land hits to fill the meter";
        else hint.text = full ? "Press both triggers with full orbs" : "";
    }

    // ------------------------------------------------------------------ hud

    static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    TextMeshProUGUI NewText(string name, Transform parent, float size, TextAlignmentOptions align, float y, float h)
    {
        RectTransform rt = NewRect(name, parent);
        Place(rt, 0f, y, 560f, h);
        TextMeshProUGUI t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.alignment = align;
        t.raycastTarget = false;
        t.color = Color.black;
        t.outlineColor = Color.white;
        t.outlineWidth = 0.22f;
        return t;
    }

    Image NewBar(string name, Transform parent, float y, float h, Color back, Color front, out Image frontImg)
    {
        RectTransform bg = NewRect(name, parent);
        Place(bg, 0f, y, 520f, h);
        Image bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.color = back;
        bgImg.raycastTarget = false;
        RectTransform f = NewRect("Fill", bg);
        f.anchorMin = Vector2.zero; f.anchorMax = new Vector2(0f, 1f);
        f.offsetMin = f.offsetMax = Vector2.zero;
        frontImg = f.gameObject.AddComponent<Image>();
        frontImg.color = front;
        frontImg.raycastTarget = false;
        return bgImg;
    }

    void BuildHud()
    {
        GameObject go = new GameObject("ArenaMeterHud", typeof(RectTransform));
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(560f, 190f);
        rt.localScale = Vector3.one * 0.0016f;

        title = NewText("Title", rt, 34f, TextAlignmentOptions.Center, 0f, 44f);
        Image back = NewBar("Meter", rt, -50f, 40f, new Color(0.88f, 0.88f, 0.88f, 0.92f), Color.white, out fill);
        comboText = NewText("Combo", rt, 32f, TextAlignmentOptions.Center, -96f, 40f);
        Image wback = NewBar("Window", rt, -138f, 10f, new Color(0.88f, 0.88f, 0.88f, 0.7f), new Color(0.2f, 0.8f, 0.3f), out windowFill);
        hint = NewText("Hint", rt, 24f, TextAlignmentOptions.Center, -152f, 34f);
        canvas.enabled = false;
    }

    void Follow()
    {
        LocalRigReferences rig = LocalRigReferences.Instance;
        if (rig == null || rig.head == null) return;
        Transform head = rig.head;

        Vector3 f = head.forward; f.y = 0f;
        if (f.sqrMagnitude > 0.01f) yawForward = f.normalized;

        Vector3 dir = Quaternion.LookRotation(yawForward) * (Quaternion.Euler(pitchDownDeg, azimuthDeg, 0f) * Vector3.forward);
        Vector3 target = head.position + dir * distance;
        Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
        Transform t = canvas.transform;
        if (!placed) { t.SetPositionAndRotation(target, targetRot); placed = true; }
        else
        {
            float k = 1f - Mathf.Exp(-follow * Time.unscaledDeltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, target, k), Quaternion.Slerp(t.rotation, targetRot, k));
        }
    }
}
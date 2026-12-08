using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public enum ThresholdCondition { ComboAtLeast, PerfectHitsAtLeast, ScoreAtLeast, AllElementsInOneCombo }
public enum ThresholdUnlock { Ultimate, Water, Earth, Air, Sequences }
public enum SandboxKind { StokeTheFire, SteamTest, StoneStack, GustFlurry, FirstKata }
public enum ProgressionStage { Idle, Reveal, Sandbox, SandboxDone }

[Serializable]
public class SandboxDef
{
    public SandboxKind kind;
    public string title;
    public string instruction;
    [Tooltip("Gain multiplier (StokeTheFire) or hit count (StoneStack, GustFlurry).")]
    public float amount;
    [Tooltip("Seconds (SteamTest: Fire then Water; GustFlurry: two Air hits).")]
    public float window;
    public string successMessage;
}

[Serializable]
public class ThresholdDef
{
    public string id;
    public string title;
    public string goalText;
    public ThresholdCondition condition;
    public float value;
    public ThresholdUnlock unlock;
    public string revealTitle;
    [TextArea(2, 4)] public string revealBody;
    public SandboxDef sandbox;
}

/// <summary>
/// Mastery-gated progression for ComboTest: five thresholds cleared in order, each followed by a reveal card and a
/// sandbox. Lives on its own "Progression" object (not on the combo prefab) so the core system is ungated elsewhere.
/// </summary>
[DisallowMultipleComponent]
public class ComboProgression : MonoBehaviour
{
    [SerializeField] private ThresholdDef[] thresholds;
    [SerializeField, Min(0.5f)] private float revealSeconds = 6f;
    [SerializeField, Min(0.5f)] private float sandboxDoneSeconds = 2.5f;
    [SerializeField, Min(0.5f)] private float lockedHintSeconds = 3.5f;
    [Tooltip("Reveal card position relative to the player rig root (eye level, 2 m ahead).")]
    [SerializeField] private Vector3 revealLocalPosition = new Vector3(0f, 1.9f, 2f);

    public event Action<int> OnThresholdCleared;
    public event Action<int> OnPhaseChanged;
    public event Action<int> OnRevealShown;
    public event Action<int> OnRevealClosed;
    public event Action<int> OnSandboxStarted;
    public event Action<int> OnSandboxCompleted;
    public event Action<int> OnSandboxSkipped;
    public event Action<ThresholdUnlock> OnLockedAttempt;
    /// <summary>Raised by NotifyLockedMessage (a locked-style hint that is not tied to an unlock).</summary>
    public event Action OnLockedMessage;

    public int ThresholdCount { get { return thresholds != null ? thresholds.Length : 0; } }
    public IReadOnlyList<ThresholdDef> Thresholds { get { return thresholds; } }
    /// <summary>Thresholds whose condition has been met (incremented when the reveal starts).</summary>
    public int ClearedCount { get; private set; }
    /// <summary>Unlocks actually applied (incremented when the reveal card closes). 0..5.</summary>
    public int Phase { get; private set; }
    public int SandboxesCompleted { get; private set; }
    public ProgressionStage Stage { get; private set; }
    public int RevealIndex { get; private set; } = -1;
    public int SandboxIndex { get; private set; } = -1;
    /// <summary>Seconds (unscaled) since the current stage began.</summary>
    public float StageTime { get { return ComboPause.UnscaledNow - stageStart; } }
    private string lockedText = "";
    private int lockedIndex = -1;
    /// <summary>"LOCKED - <goal>" in the current text mode (rebuilt on every read, so Simplified text applies live).</summary>
    public string LockedHint
    {
        get
        {
            if (lockedIndex >= 0 && thresholds != null && lockedIndex < thresholds.Length)
                return "LOCKED - " + ComboText.Goal(lockedIndex, thresholds[lockedIndex].goalText);
            return string.IsNullOrEmpty(lockedText) ? "" : "LOCKED - " + ComboText.Auto(lockedText);
        }
    }
    public float LockedHintRemaining01 { get { return Mathf.Clamp01(1f - (ComboPause.UnscaledNow - hintStart) / lockedHintSeconds); } }
    private bool messageShown;
    public string SandboxMessage
    {
        get
        {
            SandboxDef sd = ActiveSandbox;
            return messageShown && sd != null ? ComboText.T("sandbox.S" + (SandboxIndex + 1) + ".done", sd.successMessage) : "";
        }
    }

    /// <summary>All four elements were used within one combo (latched; level objective).</summary>
    public bool AllFourSeen { get { return allFourSeen; } }
    public bool IsUltimateUnlocked { get { return unlocked.Contains(ThresholdUnlock.Ultimate); } }
    public bool AreSequencesUnlocked { get { return unlocked.Contains(ThresholdUnlock.Sequences); } }
    public bool IsElementUnlocked(ElementType e)
    {
        switch (e)
        {
            case ElementType.Water: return unlocked.Contains(ThresholdUnlock.Water);
            case ElementType.Earth: return unlocked.Contains(ThresholdUnlock.Earth);
            case ElementType.Air: return unlocked.Contains(ThresholdUnlock.Air);
            default: return true; // Fire is always available
        }
    }

    public static ThresholdUnlock UnlockFor(ElementType e)
    {
        switch (e)
        {
            case ElementType.Water: return ThresholdUnlock.Water;
            case ElementType.Earth: return ThresholdUnlock.Earth;
            default: return ThresholdUnlock.Air;
        }
    }

    /// <summary>Goal text of the next goal, or "" when everything is cleared.</summary>
    public string CurrentGoalText
    {
        get { return thresholds != null && ClearedCount < thresholds.Length ? ComboText.Goal(ClearedCount, thresholds[ClearedCount].goalText) : ""; }
    }

    // sandbox display state
    public string SandboxTitle { get { return ActiveSandbox != null ? ComboText.T("sandbox.S" + (SandboxIndex + 1) + ".title", ActiveSandbox.title) : ""; } }
    public string SandboxInstruction { get { return ActiveSandbox != null ? ComboText.T("sandbox.S" + (SandboxIndex + 1) + ".text", ActiveSandbox.instruction) : ""; } }
    public float SandboxProgress01 { get; private set; }
    public string SandboxProgressText { get; private set; } = "";
    private SandboxDef ActiveSandbox
    {
        get { return SandboxIndex >= 0 && thresholds != null && SandboxIndex < thresholds.Length ? thresholds[SandboxIndex].sandbox : null; }
    }

    private readonly HashSet<ThresholdUnlock> unlocked = new HashSet<ThresholdUnlock>();
    private ComboTracker tracker;
    private ComboResources resources;
    private UltimateMeter meter;
    private ComboSequenceRunner runner;

    private float stageStart;
    private float hintStart = -99f;
    private int elementMask;        // elements used in the current combo (bit per ElementType)
    private bool allFourSeen;       // all four used within one combo at some point

    // sandbox working state
    private bool hasPrev; private ElementType prevElement; private float prevTime;
    private int stoneCount;
    private float lastAirTime = -99f;

    private InputAction advance, debugClear, resetKey;
    private AudioSource audioSource;
    private AudioClip chime;

    // reveal card
    private GameObject card;
    private Text cardTitle, cardBody;
    private RectTransform cardTimerFill;
    private Text cardHint;

    private void Reset() { thresholds = DefaultThresholds(); }

    private void Awake()
    {
        if (thresholds == null || thresholds.Length == 0) thresholds = DefaultThresholds();
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            resources = tracker.GetComponent<ComboResources>();
            meter = tracker.GetComponent<UltimateMeter>();
            runner = tracker.GetComponent<ComboSequenceRunner>();
        }
        DestroyStaleCards();
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        ApplyStartState();
    }

    private void OnEnable()
    {
        ComboAccessibility.Changed += OnAccessibilityChanged;
        if (tracker != null)
        {
            tracker.OnHitCounted += HandleHit;
            tracker.OnComboReset += HandleComboReset;
        }
        if (meter != null) meter.OnUltimateActivated += HandleUltimate;
        if (runner != null) runner.OnSequenceCompleted += HandleSequenceCompleted;

        advance = new InputAction(type: InputActionType.Button);
        advance.AddBinding("<Keyboard>/enter");
        advance.AddBinding("<Keyboard>/numpadEnter");
        advance.AddBinding("<Keyboard>/space");
        advance.AddBinding("<XRController>{RightHand}/secondaryButton");   // right B = Continue (grips are reserved for grabbing)
        advance.performed += OnAdvance;
        advance.Enable();
        debugClear = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/k");
        debugClear.performed += c => { if (!ComboPause.IsPaused) DebugClearNext(); };
        debugClear.Enable();
        resetKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/home");
        resetKey.performed += c => { if (!ComboPause.IsPaused && ComboLevelController.Instance == null) ResetProgression(); };   // in a level, Home resets the whole course (ComboLevelController)
        resetKey.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        if (tracker != null)
        {
            tracker.OnHitCounted -= HandleHit;
            tracker.OnComboReset -= HandleComboReset;
        }
        if (meter != null) meter.OnUltimateActivated -= HandleUltimate;
        if (runner != null) runner.OnSequenceCompleted -= HandleSequenceCompleted;
        foreach (InputAction a in new[] { advance, debugClear, resetKey })
        {
            if (a == null) continue;
            a.Disable();
            a.Dispose();
        }
        advance = debugClear = resetKey = null;
        if (meter != null) meter.GainMultiplier = 1f;
    }

    // ---------------------------------------------------------------- defaults

    private static ThresholdDef[] DefaultThresholds()
    {
        return new[]
        {
            new ThresholdDef
            {
                id = "T1", title = "Warm Embers", goalText = "Reach a 5-combo",
                condition = ThresholdCondition.ComboAtLeast, value = 5, unlock = ThresholdUnlock.Ultimate,
                revealTitle = "ULTIMATE METER",
                revealBody = "Every clean hit stokes your inner fire. Fill it, then unleash a finisher.",
                sandbox = new SandboxDef
                {
                    kind = SandboxKind.StokeTheFire, title = "Stoke the Fire",
                    instruction = "Meter gain is x3. Fill it, then press U / left trigger.",
                    amount = 3f, successMessage = "The fire answers you!"
                }
            },
            new ThresholdDef
            {
                id = "T2", title = "Rising Tide", goalText = "Reach an 8-combo",
                condition = ThresholdCondition.ComboAtLeast, value = 8, unlock = ThresholdUnlock.Water,
                revealTitle = "WATER",
                revealBody = "Flow around your opponent. Water pairs with fire to make steam.",
                sandbox = new SandboxDef
                {
                    kind = SandboxKind.SteamTest, title = "Steam Test",
                    instruction = "Hit Fire (1), then Water (2) within 3 seconds.",
                    window = 3f, successMessage = "Steam rises - fire and water meet!"
                }
            },
            new ThresholdDef
            {
                id = "T3", title = "Perfect Form", goalText = "Land 5 Perfect hits",
                condition = ThresholdCondition.PerfectHitsAtLeast, value = 5, unlock = ThresholdUnlock.Earth,
                revealTitle = "EARTH",
                revealBody = "Heavy and steady. Perfect timing makes the stone hold.",
                sandbox = new SandboxDef
                {
                    kind = SandboxKind.StoneStack, title = "Stone Stack",
                    instruction = "Land 3 Earth hits (3) in a row.",
                    amount = 3f, successMessage = "The stone holds firm!"
                }
            },
            new ThresholdDef
            {
                id = "T4", title = "Rising Wind", goalText = "Score 500 points",
                condition = ThresholdCondition.ScoreAtLeast, value = 500, unlock = ThresholdUnlock.Air,
                revealTitle = "AIR",
                revealBody = "Quick and light. Chain gusts to build momentum.",
                sandbox = new SandboxDef
                {
                    kind = SandboxKind.GustFlurry, title = "Gust Flurry",
                    instruction = "Land 2 Air hits (4) within 1 second.",
                    amount = 2f, window = 1f, successMessage = "The wind carries you!"
                }
            },
            new ThresholdDef
            {
                id = "T5", title = "Elemental Harmony", goalText = "Use all four elements in one combo",
                condition = ThresholdCondition.AllElementsInOneCombo, value = 4, unlock = ThresholdUnlock.Sequences,
                revealTitle = "CHALLENGE SEQUENCES",
                revealBody = "Hit the right element on the right target in order, like a martial-arts kata.",
                sandbox = new SandboxDef
                {
                    kind = SandboxKind.FirstKata, title = "First Kata",
                    instruction = "Complete any sequence once. Arrows pick a target, Tab a sequence.",
                    successMessage = "A kata, well performed!"
                }
            }
        };
    }

    // ---------------------------------------------------------------- state

    private void ApplyStartState()
    {
        unlocked.Clear();
        ClearedCount = 0; Phase = 0; SandboxesCompleted = 0;
        Stage = ProgressionStage.Idle;
        RevealIndex = SandboxIndex = -1;
        messageShown = false; lockedText = ""; lockedIndex = -1;
        elementMask = 0; allFourSeen = false;
        if (card != null) card.SetActive(false);
        ApplyGating();
    }

    private void ApplyGating()
    {
        if (meter != null)
        {
            meter.Unlocked = IsUltimateUnlocked;
            if (Stage != ProgressionStage.Sandbox) meter.GainMultiplier = 1f;
        }
        if (runner != null) runner.Enabled = AreSequencesUnlocked;
    }

    /// <summary>Back to the start state: nothing unlocked, stats zeroed (so no peak re-clears a threshold at once).</summary>
    public void ResetProgression()
    {
        ApplyStartState();
        if (resources != null) resources.ResetAll();
        stageStart = ComboPause.UnscaledNow;
        OnPhaseChanged?.Invoke(Phase);
    }

    /// <summary>
    /// Silent start for a level: applies the first n thresholds' unlocks, phase and gating without reveal cards or
    /// sandboxes (stats are not touched; conditions of the remaining thresholds are measured from now on).
    /// </summary>
    public void StartFromCleared(int n)
    {
        ApplyStartState();
        n = Mathf.Clamp(n, 0, ThresholdCount);
        for (int i = 0; i < n; i++) unlocked.Add(thresholds[i].unlock);
        ClearedCount = n; Phase = n;
        stageStart = ComboPause.UnscaledNow;
        ApplyGating();
        OnPhaseChanged?.Invoke(Phase);
    }

    private void SetStage(ProgressionStage s) { Stage = s; stageStart = ComboPause.UnscaledNow; }

    // A "RevealCard" saved into a scene (it is built at runtime) would be an always-visible stale card.
    private void DestroyStaleCards()
    {
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            if (c != null && c.gameObject != card && c.name == "RevealCard") Destroy(c.gameObject);
    }

    private void Update()
    {
        // the card exists only while the reveal is showing
        if (card != null && card.activeSelf != (Stage == ProgressionStage.Reveal)) card.SetActive(Stage == ProgressionStage.Reveal);
        if (ComboPause.IsPaused || ComboScoreScreen.IsOpen) return;   // reveal auto-close, conditions and sandbox all freeze
        if (Stage == ProgressionStage.Idle)
        {
            if (thresholds != null && ClearedCount < thresholds.Length && ConditionMet(thresholds[ClearedCount]))
                ClearThreshold(ClearedCount);
        }
        else if (Stage == ProgressionStage.Reveal)
        {
            if (cardHint != null) cardHint.text = ComboHints.ContinueHint;   // controller or key label
            if (cardTimerFill != null) cardTimerFill.anchorMax = new Vector2(Mathf.Clamp01(1f - StageTime / revealSeconds), 1f);
            if (StageTime >= revealSeconds) CloseReveal();
        }
        else if (Stage == ProgressionStage.Sandbox)
        {
            UpdateSandboxProgress();
        }
        else if (Stage == ProgressionStage.SandboxDone)
        {
            if (StageTime >= sandboxDoneSeconds) SetStage(ProgressionStage.Idle);
        }
    }

    private bool ConditionMet(ThresholdDef d)
    {
        if (tracker == null) return false;
        switch (d.condition)
        {
            case ThresholdCondition.ComboAtLeast: return tracker.MaxCombo >= d.value; // peak since the game started
            case ThresholdCondition.PerfectHitsAtLeast:
                return (resources != null ? resources.Get(ResourceId.PerfectHits) : 0f) >= d.value;
            case ThresholdCondition.ScoreAtLeast:
                return (resources != null ? resources.Get(ResourceId.Score) : 0f) >= d.value;
            case ThresholdCondition.AllElementsInOneCombo: return allFourSeen;
            default: return false;
        }
    }

    private void ClearThreshold(int index)
    {
        ClearedCount = index + 1;
        RevealIndex = index;
        OnThresholdCleared?.Invoke(index);
        ShowReveal(index);
    }

    // ---------------------------------------------------------------- reveal card

    private void ShowReveal(int index)
    {
        ThresholdDef d = thresholds[index];
        SetStage(ProgressionStage.Reveal);
        if (card == null) BuildCard();
        RefreshRevealText();
        if (cardTimerFill != null) cardTimerFill.anchorMax = new Vector2(1f, 1f);
        card.SetActive(true);
        OnRevealShown?.Invoke(index);
    }

    // the open card follows the Simplified text setting live
    private void RefreshRevealText()
    {
        if (card == null || RevealIndex < 0 || thresholds == null || RevealIndex >= thresholds.Length) return;
        ThresholdDef d = thresholds[RevealIndex];
        cardTitle.text = d.revealTitle;
        cardBody.text = ComboText.T("reveal." + d.id + ".body", d.revealBody);
    }

    private void OnAccessibilityChanged() { if (Stage == ProgressionStage.Reveal) RefreshRevealText(); }

    private void CloseReveal()
    {
        int index = RevealIndex;
        if (card != null) card.SetActive(false);
        OnRevealClosed?.Invoke(index);

        // new content only appears now that the card is gone
        unlocked.Add(thresholds[index].unlock);
        Phase = Mathf.Max(Phase, index + 1);
        ApplyGating();
        OnPhaseChanged?.Invoke(Phase);
        StartSandbox(index);
    }

    private void BuildCard()
    {
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        card = new GameObject("RevealCard", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        card.transform.SetParent(parent, false);
        card.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        card.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var rt = (RectTransform)card.transform;
        rt.sizeDelta = new Vector2(1100f, 420f);
        rt.localScale = Vector3.one * 0.001f;   // 1.1 m x 0.42 m
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = revealLocalPosition; // RectTransform: localPosition would be ignored
        rt.localRotation = Quaternion.identity;

        MakeImage("Border", rt, 0, 0, 1100, 420, new Color(1f, 0.82f, 0.2f, 0.95f));
        MakeImage("Background", rt, 6, 6, 1088, 408, new Color(0.03f, 0.04f, 0.09f, 0.96f));
        cardTitle = MakeText("Title", rt, 30, 24, 1040, 80, 64, TextAnchor.MiddleCenter, "", new Color(1f, 0.82f, 0.2f), font, true);
        cardBody = MakeText("Body", rt, 60, 120, 980, 190, 40, TextAnchor.MiddleCenter, "", Color.white, font, false);
        cardBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        cardHint = MakeText("Hint", rt, 30, 322, 1040, 40, 28, TextAnchor.MiddleCenter, ComboHints.ContinueHint,
                 new Color(0.7f, 0.8f, 1f), font, false);
        RectTransform back = MakeImage("TimerBack", rt, 60, 384, 980, 10, new Color(1f, 1f, 1f, 0.15f));
        cardTimerFill = MakeImage("TimerFill", back, 0, 0, 980, 10, new Color(1f, 0.82f, 0.2f, 0.9f));
        cardTimerFill.anchorMin = Vector2.zero; cardTimerFill.anchorMax = Vector2.one;
        cardTimerFill.offsetMin = cardTimerFill.offsetMax = Vector2.zero;
        ComboHeightAdjust.Follow(rt);
        ComboUiKit.Finish(rt, ComboCard.Mode.Flow);
        card.SetActive(false);
    }

    private static RectTransform MakeImage(string name, Transform parent, float x, float y, float w, float h, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var img = go.AddComponent<UnityEngine.UI.Image>();
        img.color = c; img.raycastTarget = false;
        return r;
    }

    private static Text MakeText(string name, Transform parent, float x, float y, float w, float h, int size,
                                 TextAnchor a, string text, Color c, Font font, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var t = go.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = a; t.text = text; t.color = c;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    // ---------------------------------------------------------------- sandboxes

    private void StartSandbox(int index)
    {
        SandboxIndex = index;
        SandboxDef sb = ActiveSandbox;
        SetStage(ProgressionStage.Sandbox);
        hasPrev = false; stoneCount = 0; lastAirTime = -99f;
        messageShown = false;
        if (sb != null && sb.kind == SandboxKind.StokeTheFire && meter != null) meter.GainMultiplier = Mathf.Max(1f, sb.amount);
        UpdateSandboxProgress();
        OnSandboxStarted?.Invoke(index);
    }

    private void UpdateSandboxProgress()
    {
        SandboxDef sb = ActiveSandbox;
        if (sb == null) return;
        switch (sb.kind)
        {
            case SandboxKind.StokeTheFire:
                SandboxProgress01 = meter != null ? meter.Normalized : 0f;
                SandboxProgressText = "Meter " + Mathf.FloorToInt(SandboxProgress01 * 100f) + "%" +
                                      (meter != null && meter.IsFull ? " - press U / left trigger!" : "");
                break;
            case SandboxKind.SteamTest:
            {
                bool armed = hasPrev && prevElement == ElementType.Fire && Time.time - prevTime <= sb.window;
                SandboxProgress01 = armed ? 0.5f : 0f;
                SandboxProgressText = (armed ? 1 : 0) + "/2";
                break;
            }
            case SandboxKind.StoneStack:
                SandboxProgress01 = Mathf.Clamp01(stoneCount / Mathf.Max(1f, sb.amount));
                SandboxProgressText = stoneCount + "/" + Mathf.RoundToInt(sb.amount);
                break;
            case SandboxKind.GustFlurry:
            {
                bool armed = Time.time - lastAirTime <= sb.window;
                SandboxProgress01 = armed ? 0.5f : 0f;
                SandboxProgressText = (armed ? 1 : 0) + "/" + Mathf.RoundToInt(sb.amount);
                break;
            }
            default:
                SandboxProgress01 = 0f;
                SandboxProgressText = "0/1";
                break;
        }
    }

    private void HandleHit(HitEvent hit, HitJudgement judgement)
    {
        // all-four-in-one-combo tracking runs always
        elementMask |= 1 << (int)hit.Element;
        if (elementMask == 15) allFourSeen = true;

        if (Stage != ProgressionStage.Sandbox) return;
        SandboxDef sb = ActiveSandbox;
        if (sb == null) return;
        float now = Time.time;
        bool success = false;
        switch (sb.kind)
        {
            case SandboxKind.SteamTest:
                success = hit.Element == ElementType.Water && hasPrev && prevElement == ElementType.Fire && now - prevTime <= sb.window;
                break;
            case SandboxKind.StoneStack:
                stoneCount = hit.Element == ElementType.Earth ? stoneCount + 1 : 0; // a wrong element only restarts the count
                success = stoneCount >= Mathf.RoundToInt(sb.amount);
                break;
            case SandboxKind.GustFlurry:
                if (hit.Element == ElementType.Air)
                {
                    success = now - lastAirTime <= sb.window;
                    lastAirTime = now;
                }
                break;
        }
        hasPrev = true; prevElement = hit.Element; prevTime = now;
        if (success) CompleteSandbox();
        else UpdateSandboxProgress();
    }

    private void HandleComboReset(int finalCount) { elementMask = 0; }

    private void HandleUltimate(ElementType element)
    {
        if (Stage == ProgressionStage.Sandbox && ActiveSandbox != null && ActiveSandbox.kind == SandboxKind.StokeTheFire) CompleteSandbox();
    }

    private void HandleSequenceCompleted(ChartSequence seq)
    {
        if (Stage == ProgressionStage.Sandbox && ActiveSandbox != null && ActiveSandbox.kind == SandboxKind.FirstKata) CompleteSandbox();
    }

    private void CompleteSandbox()
    {
        int index = SandboxIndex;
        messageShown = true;
        SandboxProgress01 = 1f;
        SandboxesCompleted++;
        if (meter != null) meter.GainMultiplier = 1f;
        SetStage(ProgressionStage.SandboxDone);
        PlayChime();
        OnSandboxCompleted?.Invoke(index);
    }

    private void SkipSandbox()
    {
        int index = SandboxIndex;
        if (meter != null) meter.GainMultiplier = 1f;
        SetStage(ProgressionStage.Idle);
        OnSandboxSkipped?.Invoke(index);
    }

    private void PlayChime()
    {
        if (audioSource == null) return;
        if (chime == null)
        {
            const int rate = 44100;
            int n = (int)(rate * 0.6f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                bool second = t >= 0.18f;
                float f = second ? 880f : 659.25f;                 // E5 then A5
                float env = Mathf.Exp(-5f * (second ? t - 0.18f : t));
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.35f;
            }
            chime = AudioClip.Create("SandboxChime", n, 1, rate, false);
            chime.SetData(data, 0);
        }
        audioSource.PlayOneShot(chime, ComboAudio.SfxVolume);   // SFX volume from the pause menu
    }

    // ---------------------------------------------------------------- input / debug / hints

    private void OnAdvance(InputAction.CallbackContext c)
    {
        if (ComboPause.IsPaused) return;
        // the score screen and the level intro own Enter / right B: one press never also advances this stage
        if (ComboScoreScreen.IsOpen || ComboStartCard.IsOpen) return;
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc != null && lc.IntroOpen) return;
        // decided by the device path, not the control name (the Quest reports right B under another name): only Space is excluded
        string path = c.control != null ? c.control.path : "";
        bool isSpace = path.IndexOf("/space", System.StringComparison.OrdinalIgnoreCase) >= 0;
        if (Stage == ProgressionStage.Reveal) CloseReveal();                  // Enter / Space / right B
        else if (Stage == ProgressionStage.Sandbox && !isSpace) SkipSandbox(); // Enter / right B, not Space
    }

    /// <summary>Debug (K): finishes whatever is showing, otherwise clears the next threshold immediately.</summary>
    public void DebugClearNext()
    {
        switch (Stage)
        {
            case ProgressionStage.Reveal: CloseReveal(); break;
            case ProgressionStage.Sandbox: SkipSandbox(); break;
            case ProgressionStage.SandboxDone: SetStage(ProgressionStage.Idle); break;
            default:
                if (thresholds != null && ClearedCount < thresholds.Length) ClearThreshold(ClearedCount);
                break;
        }
    }

    /// <summary>Shows the locked-style HUD hint "[LOCKED] text" for a custom message (e.g. the lure debug key).</summary>
    public void NotifyLockedMessage(string text)
    {
        lockedText = text; lockedIndex = -1;
        hintStart = ComboPause.UnscaledNow;
        OnLockedMessage?.Invoke();
    }

    /// <summary>Called by the trainer when the player tries something that is still locked.</summary>
    public void NotifyLocked(ThresholdUnlock what)
    {
        lockedIndex = -1; lockedText = "";
        for (int i = 0; i < thresholds.Length; i++) if (thresholds[i].unlock == what) { lockedIndex = i; break; }
        hintStart = ComboPause.UnscaledNow;
        OnLockedAttempt?.Invoke(what);
    }
}

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

/// <summary>Playable training attacker for ComboTest: keyboard + XR controller input. The F1 / Show Resources readout is ComboResourcesPanel.</summary>
public class ComboTrainer : MonoBehaviour
{
    [Header("Scene")]
    public GameObject owner;   // the player rig root
    public GameObject enemy;
    public float damage = 10f;
    public ElementType currentElement = ElementType.Fire;

    [Header("System (auto-found if empty)")]
    public ComboTracker tracker;
    public UltimateMeter meter;
    public ComboResources resources;
    public ComboJudge judge;
    public ComboSequenceRunner runner;
    [Tooltip("Optional: gates elements, the ultimate and sequences. Auto-found; absent = everything unlocked.")]
    public ComboProgression progression;

    [Header("Aiming")]
    public float aimMaxAngle = 20f;
    [Tooltip("With a headset, a manual selection change overrides gaze aiming for this long.")]
    public float selectionHoldSeconds = 2f;
    [Range(0.2f, 0.95f)] public float stickThreshold = 0.6f;

    [Header("Resources readout")]
    [Tooltip("Resources panel visibility (ComboResourcesPanel); toggled with F1 or the pause menu Show Resources toggle.")]
    public bool showDebug = false;
    [Tooltip("Unused since the readout moved to ComboResourcesPanel (kept so the serialized scenes stay valid).")]
    public bool showWorldReadout = true;
    [Tooltip("Unused (kept so the serialized scenes stay valid).")]
    public Vector3 readoutLocalPosition = new Vector3(1.04f, 1.95f, 2.24f);
    [Tooltip("Unused (kept so the serialized scenes stay valid).")]
    public float readoutScale = 0.43f;
    [Tooltip("Unused (kept so the serialized scenes stay valid).")]
    public float readoutRefreshInterval = 0.1f;

    private InputAction fire, water, earth, air, whiff, ultimate, reset, enemyHit, xrHit, xrCycle, nextChart, prevTarget, nextTarget, toggleDebug, stick, cycleSeq, stickClick;
    private bool stickLatched;
    private float lastSelectionChange = -999f;
    private ComboTarget selected;
    private bool selectedIsLure;
    private ComboLureSpawner lures;
    private readonly System.Collections.Generic.List<ComboTarget> candidates = new System.Collections.Generic.List<ComboTarget>();
    private string lastUltimate = "(none yet)";

    public const string KeyHelp =
        "Keys: 1-4 hit Fire/Water/Earth/Air\n" +
        "W whiff | U ultimate | R reset\n" +
        "C next chart | Left/Right select\n" +
        "Tab / Shift+Tab sequence | R-stick click\n" +
        "F1 toggle this panel\n" +
        "Esc / Left Y: pause menu (mouse / right laser)\n" +
        "Controller labels: pause menu > Show controller hints\n" +
        "Enter/Space close reveal | Enter skip sandbox\n" +
        "Pause menu: Next Chart, Restart, sliders, Quit\n" +
        "K debug: clear next threshold | Home reset\n" +
        "Levels: J complete level | Home restart course\n" +
        "Levels: Enter / click on the open door\n" +
        "F5 score screen preview | Enter: skip the tally\n" +
        "F6 toast preview | F7 dump achievements/highlights | F8 save path\n" +
        "F9 cycle dummy face expressions\n" +
        "F10 accessibility: contrast / text size / simple text\n" +
        "L debug lure | M mute music\n" +
        "E enemy hits you (ignored)\n" +
        "VR: R-trigger hit | R-A element\n" +
        "R-B continue / skip | L-trigger ultimate";

    private void Awake()
    {
        ComboScoreScreen.Ensure();   // F5 preview works in every scene that has the combo system
        ComboAchievements.Ensure();  // achievements, highlights, toasts and the viewer panels (F6 / F7)
        if (progression == null) progression = FindAnyObjectByType<ComboProgression>();
        if (lures == null) lures = FindAnyObjectByType<ComboLureSpawner>();
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            if (meter == null) meter = tracker.GetComponent<UltimateMeter>();
            if (resources == null) resources = tracker.GetComponent<ComboResources>();
            if (judge == null) judge = tracker.GetComponent<ComboJudge>();
            if (runner == null) runner = tracker.GetComponent<ComboSequenceRunner>();
        }
    }

    private void OnEnable()
    {
        fire = Make("<Keyboard>/1"); water = Make("<Keyboard>/2"); earth = Make("<Keyboard>/3"); air = Make("<Keyboard>/4");
        whiff = Make("<Keyboard>/w");   // test-only; right B is Continue now
        ultimate = Make("<Keyboard>/u", "<XRController>{LeftHand}/triggerPressed");
        reset = Make("<Keyboard>/r");
        enemyHit = Make("<Keyboard>/e");
        xrHit = Make("<XRController>{RightHand}/triggerPressed");
        xrCycle = Make("<XRController>{RightHand}/primaryButton");
        nextChart = Make("<Keyboard>/c");
        prevTarget = Make("<Keyboard>/leftArrow");
        nextTarget = Make("<Keyboard>/rightArrow");
        toggleDebug = Make("<Keyboard>/f1");
        cycleSeq = Make("<Keyboard>/tab");
        stickClick = Make("<XRController>{RightHand}/{Primary2DAxisClick}");
        cycleSeq.performed += OnCycleSequenceKey; stickClick.performed += OnCycleSequenceStick;
        stick = new InputAction(type: InputActionType.Value);
        stick.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
        stick.Enable();
        nextChart.performed += OnNextChart; prevTarget.performed += OnPrevTarget;
        nextTarget.performed += OnNextTarget; toggleDebug.performed += OnToggleDebug;
        if (runner != null) { runner.OnChartLoaded += OnChartLoaded; runner.OnEnabledChanged += OnRunnerEnabledChanged; SelectDefault(); }

        fire.performed += OnFire; water.performed += OnWater; earth.performed += OnEarth; air.performed += OnAir;
        xrHit.performed += OnXrHit; xrCycle.performed += OnXrCycle;
        whiff.performed += OnWhiff; ultimate.performed += OnUltimate; reset.performed += OnReset; enemyHit.performed += OnEnemyHit;
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { fire, water, earth, air, whiff, ultimate, reset, enemyHit, xrHit, xrCycle, nextChart, prevTarget, nextTarget, toggleDebug, stick, cycleSeq, stickClick })
        {
            if (a == null) continue;
            a.Disable();
            a.Dispose();
        }
        fire = water = earth = air = whiff = ultimate = reset = enemyHit = xrHit = xrCycle = null;
        nextChart = prevTarget = nextTarget = toggleDebug = stick = cycleSeq = stickClick = null;
        if (runner != null) { runner.OnChartLoaded -= OnChartLoaded; runner.OnEnabledChanged -= OnRunnerEnabledChanged; }
    }

    private bool SequencesOn { get { return runner != null && runner.Enabled; } }

    private void OnRunnerEnabledChanged(bool on)
    {
        if (on) { selected = null; SelectDefault(); }
        else if (selected != null) { selected.Deselect(); selected = null; }
    }

    /// <summary>Returns true (and shows "LOCKED - goal") when the progression still gates this feature.</summary>
    private bool IsLocked(ThresholdUnlock what, bool unlockedNow)
    {
        if (progression == null || unlockedNow) return false;
        progression.NotifyLocked(what);
        return true;
    }

    private static InputAction Make(params string[] paths)
    {
        var a = new InputAction(type: InputActionType.Button);
        foreach (string p in paths) a.AddBinding(p);
        a.Enable();
        return a;
    }

    private void OnFire(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; Hit(ElementType.Fire); }
    private void OnWater(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; Hit(ElementType.Water); }
    private void OnEarth(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; Hit(ElementType.Earth); }
    private void OnAir(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; Hit(ElementType.Air); }
    private void OnXrHit(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; Hit(currentElement); }
    private void OnXrCycle(InputAction.CallbackContext c)
    { if (ComboPause.IsPaused) return;
        // skip locked elements
        for (int i = 0; i < 4; i++)
        {
            currentElement = (ElementType)(((int)currentElement + 1) % 4);
            if (progression == null || progression.IsElementUnlocked(currentElement)) break;
        }
    }
    // Lobby practice run with the bending rig running: real orbs raise the hits and Giovanni's ultimates run, so the simulated
    // hits / whiffs / ultimate are off (the same trigger or key would otherwise count a second time).
    private static bool SimulatedOff { get { return PracticeSession.RealHitsActive; } }

    private void OnWhiff(InputAction.CallbackContext c) { if (ComboPause.IsPaused || SimulatedOff) return; if (tracker != null) tracker.RegisterWhiff(); }
    private void OnUltimate(InputAction.CallbackContext c) { if (ComboPause.IsPaused || SimulatedOff) return; TryUltimate(); }
    private void OnReset(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; DoReset(); }
    private void OnEnemyHit(InputAction.CallbackContext c)
    { if (ComboPause.IsPaused) return;
        CombatEvents.RaiseHit(new HitEvent(enemy, owner, ElementType.Fire, damage)); // must NOT count
    }

    private void OnCycleSequenceKey(InputAction.CallbackContext c)
    { if (ComboPause.IsPaused) return;
        if (runner == null || IsLocked(ThresholdUnlock.Sequences, SequencesOn)) return;
        Keyboard kb = Keyboard.current;
        bool shift = kb != null && kb.shiftKey.isPressed;
        runner.CycleFocus(shift ? -1 : 1);
    }
    private void OnCycleSequenceStick(InputAction.CallbackContext c)
    { if (ComboPause.IsPaused) return;
        if (runner != null && !IsLocked(ThresholdUnlock.Sequences, SequencesOn)) runner.CycleFocus(1);
    }
    private void OnNextChart(InputAction.CallbackContext c)
    { if (ComboPause.IsPaused) return;
        if (runner != null && !IsLocked(ThresholdUnlock.Sequences, SequencesOn)) runner.NextChart();
    }
    private void OnPrevTarget(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; StepSelection(-1); }
    private void OnNextTarget(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; StepSelection(1); }
    private void OnToggleDebug(InputAction.CallbackContext c)
    {
        if (ComboResourcesPanel.IsOpen) { SetShowDebug(false); return; }
        ComboPauseMenu menu = FindAnyObjectByType<ComboPauseMenu>();
        if (ComboPause.IsPaused && (menu == null || !menu.IsOpen)) return;   // paused by a card or the score screen, not by the menu
        SetShowDebug(true);
    }

    /// <summary>
    /// Shows / hides the resources panel (F1 and the pause menu Show Resources toggle). It is always the world-space panel: no
    /// headset detection. From the menu it replaces the menu, which comes back when the panel closes.
    /// </summary>
    public void SetShowDebug(bool on)
    {
        showDebug = on;
        if (!on) { ComboResourcesPanel.CloseIfOpen(); return; }
        if (ComboResourcesPanel.IsOpen) return;
        ComboPauseMenu menu = FindAnyObjectByType<ComboPauseMenu>();
        if (menu != null && menu.IsOpen) { menu.ShowResources(); return; }
        ComboResourcesPanel.Ensure().Open(null, null);
    }
    private void OnChartLoaded(ChartData data) { selected = null; SelectDefault(); }

    private void SelectDefault()
    {
        if (SequencesOn && runner.Targets.Count > 0) SetSelected(runner.Targets[0]);
    }

    private void SetSelected(ComboTarget t)
    {
        if (selected != null && selected != t) selected.Deselect();
        selected = t;
        selectedIsLure = t is ComboLure;
        if (selected != null) selected.Select();
    }

    // Selectable targets: the chart targets (while sequences are on) plus the active lure, if any.
    private void BuildCandidates()
    {
        candidates.Clear();
        if (SequencesOn) foreach (ComboTarget t in runner.Targets) if (t != null) candidates.Add(t);
        ComboLure lure = lures != null ? lures.Current : null;
        if (lure != null && lure.IsHittable) candidates.Add(lure);
    }

    private void StepSelection(int dir)
    {
        BuildCandidates();
        // With sequences off the enemy dummy is a selectable slot (null) so a lure can be deselected again.
        var entries = new System.Collections.Generic.List<ComboTarget>();
        if (!SequencesOn) entries.Add(null);
        entries.AddRange(candidates);
        int n = entries.Count;
        if (n <= 1) return;
        int i = -1;
        for (int k = 0; k < n; k++) if (entries[k] == selected) { i = k; break; }
        SetSelected(entries[((i + dir) % n + n) % n]);
        lastSelectionChange = Time.unscaledTime; // only manual changes pause gaze aiming
    }

    private static bool HeadsetPresent()
    {
        // XRHMD.current does not exist in this Input System version.
        return InputSystem.GetDevice<XRHMD>() != null;
    }

    private bool SelectionIsRecent { get { return Time.unscaledTime - lastSelectionChange < selectionHoldSeconds; } }

    /// <summary>Why the current hit goes where it does (for the debug readout).</summary>
    private string AimMode()
    {
        if (!HeadsetPresent()) return "selected (no headset: arrow keys only)";
        return SelectionIsRecent ? "selected (changed < " + selectionHoldSeconds.ToString("0.#") + "s ago)" : "gaze, else selected";
    }

    /// <summary>
    /// No headset: always the selected target. Headset: the ComboTarget closest to the gaze (within aimMaxAngle),
    /// unless the selection changed in the last selectionHoldSeconds; then the selected one.
    /// </summary>
    private GameObject ResolveTarget()
    {
        BuildCandidates();
        if (candidates.Count == 0) return enemy; // sequences locked and no lure: the dummy is the target
        bool useSelected = !HeadsetPresent() || SelectionIsRecent;
        Camera cam = Camera.main;
        ComboTarget best = null;
        if (!useSelected && cam != null)
        {
            float bestAngle = aimMaxAngle;
            foreach (ComboTarget t in candidates)
            {
                float a = Vector3.Angle(cam.transform.forward, t.transform.position - cam.transform.position);
                if (a < bestAngle) { bestAngle = a; best = t; }
            }
        }
        if (best == null) best = selected;
        return best != null ? best.gameObject : enemy;
    }

    private void PollStick()
    {
        if (stick == null || ComboPause.IsPaused) return;
        float x = stick.ReadValue<Vector2>().x;
        if (Mathf.Abs(x) < stickThreshold * 0.5f) { stickLatched = false; return; }
        if (stickLatched || Mathf.Abs(x) < stickThreshold) return;
        stickLatched = true;
        StepSelection(x > 0f ? 1 : -1);
    }

    private void Hit(ElementType e)
    {
        if (SimulatedOff) return;
        // locked elements raise no hit; the HUD shows "LOCKED - <goal>"
        if (progression != null && !progression.IsElementUnlocked(e))
        {
            progression.NotifyLocked(ComboProgression.UnlockFor(e));
            return;
        }
        currentElement = e;
        GameObject target = ResolveTarget();
        ComboTarget ct = target != null ? target.GetComponent<ComboTarget>() : null;
        // lures are not real hits: the lure decides what its hit does (see ComboLureSpawner)
        if (!(ct is ComboLure)) CombatEvents.RaiseHit(new HitEvent(owner, target, e, damage));
        if (ct != null) ct.TakeDamage(damage, e, owner);
    }

    private void TryUltimate()
    {
        if (IsLocked(ThresholdUnlock.Ultimate, progression == null || progression.IsUltimateUnlocked))
        {
            lastUltimate = "LOCKED";
            return;
        }
        bool ok = meter != null && meter.TryActivateUltimate();
        lastUltimate = ok ? "ACTIVATED (t=" + Time.time.ToString("F1") + ")" : "REFUSED - meter not full";
    }

    private void DoReset()
    {
        if (resources != null) resources.ResetAll();
        else if (tracker != null)
        {
            if (runner != null) runner.ResetState();
            tracker.ResetAll();
            if (meter != null) meter.ResetMeter();
            if (judge != null) judge.ResetStats();
        }
        lastUltimate = "(reset)";
    }

    private void Update()
    {
        PollStick();
        if (selectedIsLure && (selected == null || !((ComboLure)selected).IsHittable))
        {
            selectedIsLure = false; selected = null; // the lure expired: back to the default target
            SelectDefault();
        }
    }
}

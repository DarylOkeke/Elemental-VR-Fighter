using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

/// <summary>Playable training attacker for ComboTest: keyboard + XR controller input, world-space and OnGUI readouts.</summary>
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

    [Header("World-space readout")]
    public bool showWorldReadout = true;
    [Tooltip("Debug panel visibility; toggled with F1.")]
    public bool showDebug = false;
    [Tooltip("Unused since the headset panel is placed by WorldPanelPosition / WorldPanelSize (kept so the serialized scenes stay valid).")]
    public Vector3 readoutLocalPosition = new Vector3(1.04f, 1.95f, 2.24f);
    [Tooltip("Unused (see WorldPanelSize); kept so the serialized scenes stay valid.")]
    public float readoutScale = 0.43f;

    /// <summary>
    /// Headset panel (rig-local, metres): 14 resources in two columns plus one progression line, 0.04 m text (about 3 cm letters
    /// at 2.3 m). Right of the stage cards, above the targets, left of the door hint; also read by the layout audit.
    /// </summary>
    public static readonly Vector3 WorldPanelPosition = new Vector3(1.0f, 1.95f, 2.3f);
    public static readonly Vector2 WorldPanelSize = new Vector2(0.70f, 0.50f);
    private const float WorldFont = 0.42f;   // TMP size units (1 = 0.1 m): about 0.05 m line pitch, 3 cm letters
    public float readoutRefreshInterval = 0.1f;

    private InputAction fire, water, earth, air, whiff, ultimate, reset, enemyHit, xrHit, xrCycle, nextChart, prevTarget, nextTarget, toggleDebug, stick, cycleSeq, stickClick;
    private bool stickLatched;
    private float lastSelectionChange = -999f;
    private ComboTarget selected;
    private bool selectedIsLure;
    private ComboLureSpawner lures;
    private readonly System.Collections.Generic.List<ComboTarget> candidates = new System.Collections.Generic.List<ComboTarget>();
    private GameObject worldPanel;
    private string lastUltimate = "(none yet)";
    private TextMeshPro worldLeft, worldRight, worldLine;
    private float nextRefresh;
    private readonly StringBuilder sb = new StringBuilder(512);

    private const string KeyHelp =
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
    private void OnWhiff(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; if (tracker != null) tracker.RegisterWhiff(); }
    private void OnUltimate(InputAction.CallbackContext c) { if (ComboPause.IsPaused) return; TryUltimate(); }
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
    { if (ComboPause.IsPaused) return;
        SetShowDebug(!showDebug);
    }

    /// <summary>Shows / hides the F1 debug panel (also driven by the pause menu Show Resources toggle).</summary>
    public void SetShowDebug(bool on)
    {
        showDebug = on;
        if (worldPanel != null) worldPanel.SetActive(showDebug && ComboHints.Headset);
        nextRefresh = 0f;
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
        // one readout at a time: with a tracked headset (real or simulated) only the world panel, otherwise only the OnGUI overlay
        bool wantWorld = showDebug && showWorldReadout && ComboHints.Headset;
        if (worldPanel != null && worldPanel.activeSelf != wantWorld) worldPanel.SetActive(wantWorld);
        if (!wantWorld || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + readoutRefreshInterval;
        if (worldLeft == null) BuildWorldReadout();
        if (worldLeft != null) FillWorldPanel();
    }

    // Short labels for the headset panel (the OnGUI overlay keeps the long names)
    private static string ShortName(ResourceId id)
    {
        switch (id)
        {
            case ResourceId.MaxCombo: return "Max combo";
            case ResourceId.UltimateMeter: return "Ultimate %";
            case ResourceId.DamageDealt: return "Damage";
            case ResourceId.HitsLanded: return "Hits";
            case ResourceId.PerfectHits: return "Perfect";
            case ResourceId.ComboMultiplier: return "Multiplier";
            case ResourceId.UltimatesUsed: return "Ultimates";
            case ResourceId.FireCharge: return ComboTheme.ElementLabel(0);
            case ResourceId.WaterCharge: return ComboTheme.ElementLabel(1);
            case ResourceId.EarthCharge: return ComboTheme.ElementLabel(2);
            case ResourceId.AirCharge: return ComboTheme.ElementLabel(3);
            case ResourceId.SequencesCompleted: return "Sequences";
            default: return id.ToString();
        }
    }

    private void FillWorldPanel()
    {
        if (resources == null) return;
        var left = new StringBuilder(); var right = new StringBuilder();
        int i = 0;
        foreach (ResourceId id in resources.All)
        {
            float v = resources.Get(id);
            string val = id == ResourceId.ComboMultiplier ? "x" + v.ToString("F1")
                       : v.ToString(Mathf.Approximately(v, Mathf.Round(v)) ? "F0" : "F1");
            int col = i < 7 ? 0 : 1, idx = i < 7 ? i : i - 7;
            if (idx < WorldRows) (col == 0 ? left : right).Append(ShortName(id)).Append(": ").Append(val).Append('\n');
            i++;
        }
        worldLeft.text = left.ToString();
        worldRight.text = right.ToString();
        worldLine.text = (progression != null
            ? "Mastery " + progression.ClearedCount + "/" + progression.ThresholdCount + "  |  " + progression.Stage
            : "") + "\n" + WorldAccessLine();
        ApplyWorldTheme();
    }


    /// <summary>Lines per column of the headset readout: the panel keeps its size, so a bigger text shows fewer lines (the laptop overlay shows all).</summary>
    public static int WorldRows { get { float s = ComboTheme.Scale; return s > 1.4f ? 4 : s > 1.1f ? 5 : 7; } }

    private static string WorldAccessLine()
    {
        return "Access: " + (ComboAccessibility.HighContrast ? "contrast" : "-") + ", " + ComboAccessibility.SizeName + ", " + (ComboAccessibility.SimplifiedText ? "simple" : "-") + " (F10)";
    }

    private Material worldBackMat;

    // text size and high contrast for the headset panel: bigger letters in the same panel, solid black background in high contrast
    private void ApplyWorldTheme()
    {
        float s = ComboTheme.Scale;
        bool hc = ComboTheme.HighContrast;
        foreach (TextMeshPro t in new[] { worldLeft, worldRight, worldLine })
            if (t != null) t.fontSize = WorldFont * s;
        if (worldLeft != null) { worldLeft.color = ComboTheme.White; worldRight.color = ComboTheme.White; worldLine.color = hc ? ComboTheme.Yellow : new Color(1f, 0.82f, 0.2f); }
        if (worldBackMat != null)
        {
            Color c = hc ? Color.black : new Color(0.02f, 0.03f, 0.07f, 0.8f);
            if (worldBackMat.HasProperty("_BaseColor")) worldBackMat.SetColor("_BaseColor", c);
        }
    }

    private Transform cameraOffset;

    // F1: where the head really is, to spot a camera under the floor or a wrong Camera Offset at a glance.
    private void AppendHeadLines()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 hp = cam.transform.position;
            float pitch = -Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);   // degrees, up is positive
            sb.Append("Head: world (").Append(hp.x.ToString("0.00")).Append(", ").Append(hp.y.ToString("0.00")).Append(", ")
              .Append(hp.z.ToString("0.00")).Append(")  pitch ").Append(pitch.ToString("0")).Append(" deg").Append('\n');
        }
        else sb.Append("Head: no main camera").Append('\n');
        if (cameraOffset == null)
        {
            GameObject go = GameObject.Find("Camera Offset");
            if (go != null) cameraOffset = go.transform;
        }
        sb.Append("Camera Offset Y: ").Append(cameraOffset != null ? cameraOffset.localPosition.y.ToString("0.000") : "-")
          .Append("  height adj ").Append(ComboHeightAdjust.Offset.ToString("+0.00;-0.00;+0.00")).Append('\n');
    }

    private string BuildText()
    {
        sb.Clear();
        if (resources != null)
        {
            foreach (ResourceId id in resources.All)
            {
                float v = resources.Get(id);
                string val = id == ResourceId.ComboMultiplier ? "x" + v.ToString("F1")
                           : v.ToString(Mathf.Approximately(v, Mathf.Round(v)) ? "F0" : "F1");
                sb.Append(resources.DisplayName(id)).Append(": ").Append(val).Append('\n');
            }
        }
        sb.Append("Last judgement: ").Append(judge != null && judge.HasJudgement ? judge.LastJudgement.ToString() : "-");
        if (judge != null) sb.Append("  (misses ").Append(judge.MissCount).Append(')');
        sb.Append('\n');
        sb.Append("Element: ").Append(currentElement).Append('\n');
        sb.Append("Face: ").Append(ComboFace.CurrentName).Append('\n');
        sb.Append(ComboAccessibility.StateLine()).Append('\n');
        sb.Append("Selected target: ");
        if (selected != null) sb.Append('#').Append(selected.index + 1).Append(' ').Append(selected.label).Append(" (index ").Append(selected.index).Append(')');
        else sb.Append('-');
        sb.Append('\n').Append("Aim: ").Append(AimMode()).Append('\n');
        AppendHeadLines();
        if (progression != null)
        {
            sb.Append("Progression: cleared ").Append(progression.ClearedCount).Append('/').Append(progression.ThresholdCount)
              .Append("  phase ").Append(progression.Phase).Append("  stage ").Append(progression.Stage)
              .Append("  sandboxes ").Append(progression.SandboxesCompleted).Append('\n');
        }
        sb.Append("Last ultimate: ").Append(lastUltimate).Append("\n\n").Append(KeyHelp);
        return sb.ToString();
    }

    private TextMeshPro MakeWorldText(Transform parent, string name, Vector2 pos, Vector2 size, TextAlignmentOptions align, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var t = go.AddComponent<TextMeshPro>();
        if (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
        {
            // TMP Essential Resources are not imported in this project: build a font from the built-in one.
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f != null) t.font = TMP_FontAsset.CreateFontAsset(f);
        }
        t.fontSize = WorldFont;
        t.enableAutoSizing = false;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.color = c;
        t.rectTransform.sizeDelta = size;
        return t;
    }

    private void BuildWorldReadout()
    {
        Transform parent = owner != null ? owner.transform : transform;
        var panel = new GameObject("ComboReadoutPanel");
        worldPanel = panel;
        panel.SetActive(false);
        panel.transform.SetParent(parent, false);
        panel.transform.localPosition = WorldPanelPosition;
        panel.transform.localScale = Vector3.one;
        panel.transform.localRotation = Quaternion.identity; // faces the player looking along +Z
        ComboHeightAdjust.Follow(panel.transform);

        float w = WorldPanelSize.x, h = WorldPanelSize.y, col = (w - 0.06f) * 0.5f, rows = 0.36f;
        worldLeft = MakeWorldText(panel.transform, "Left", new Vector2(-w * 0.5f + 0.03f + col * 0.5f, h * 0.5f - 0.03f - rows * 0.5f),
                                  new Vector2(col, rows), TextAlignmentOptions.TopLeft, Color.white);
        worldRight = MakeWorldText(panel.transform, "Right", new Vector2(0.03f + col * 0.5f, h * 0.5f - 0.03f - rows * 0.5f),
                                   new Vector2(col, rows), TextAlignmentOptions.TopLeft, Color.white);
        worldLine = MakeWorldText(panel.transform, "Progress", new Vector2(0f, -h * 0.5f + 0.08f),
                                  new Vector2(w - 0.06f, 0.1f), TextAlignmentOptions.Center, new Color(1f, 0.82f, 0.2f));

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null)
        {
            GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(bg.GetComponent<Collider>());
            bg.name = "Background";
            bg.transform.SetParent(panel.transform, false);
            bg.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            bg.transform.localScale = new Vector3(w, h, 1f);
            var m = new Material(sh);
            m.SetColor("_BaseColor", new Color(0.02f, 0.03f, 0.07f, 0.8f));   // dark, semi-transparent
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 2990;   // before the (3000) TextMeshPro text, so the text is never covered by it
            bg.GetComponent<Renderer>().sharedMaterial = m;
            worldBackMat = m;
        }
        panel.SetActive(true);
    }

    private void OnGUI()
    {
        if (!showDebug || ComboHints.Headset || tracker == null || meter == null) return;   // laptop only: the headset has the world panel
        string text = BuildText();
        const float width = 380f, pad = 6f, lineHeight = 15f;
        float height = lineHeight * (text.Split('\n').Length + 1) + pad * 2f;
        var box = new Rect(10f, 10f, width, height);
        Matrix4x4 oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(10f, 10f, 0f), Quaternion.identity, Vector3.one * ComboTheme.Scale) * Matrix4x4.TRS(new Vector3(-10f, -10f, 0f), Quaternion.identity, Vector3.one);
        Color old = GUI.color, oldContent = GUI.contentColor;
        GUI.color = ComboTheme.HighContrast ? Color.black : new Color(0f, 0f, 0f, 0.6f);   // semi-transparent background, solid black in high contrast
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = old;
        GUI.contentColor = ComboTheme.HighContrast ? Color.white : oldContent;
        GUI.Label(new Rect(box.x + pad, box.y + pad, width - pad * 2f, height - pad * 2f), text);
        GUI.contentColor = oldContent;
        GUI.matrix = oldMatrix;
    }
}

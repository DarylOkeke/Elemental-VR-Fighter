using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// World-space pause menu for ComboTest (Esc / left Y). Opening sets ComboPause + Time.timeScale = 0 and ducks the music.
/// The widgets are built in the Suhaas_PauseMenu prefab; ComboPointer drives them (no EventSystem). Also hosts the
/// settings sliders (timing tolerance, audio, height) which are saved through ComboSettings.
/// </summary>
[DisallowMultipleComponent]
public class ComboPauseMenu : MonoBehaviour
{
    [Header("Wired in the prefab")]
    [SerializeField] private GameObject canvasRoot;
    [SerializeField] private ComboMenuButton resumeButton, restartButton, nextChartButton, resetToleranceButton, quitButton;
    [SerializeField] private ComboMenuSlider toleranceSlider;
    [SerializeField] private ComboMenuToggle showResourcesToggle;
    [SerializeField] private ComboMenuToggle hintsToggle;
    [SerializeField] private Text toleranceLabel;
    [SerializeField] private Text footerText;
    [SerializeField] private ComboMenuSlider masterSlider, musicSlider, sfxSlider;
    [SerializeField] private Text masterLabel, musicLabel, sfxLabel;
    [SerializeField] private ComboMenuButton resetAudioButton;
    [SerializeField] private ComboMenuSlider heightSlider;
    [SerializeField] private Text heightLabel;
    [SerializeField] private ComboMenuButton seatedButton, standingButton;

    [Header("Behaviour")]
    [SerializeField, Min(0.5f)] private float distanceFromHead = 1.5f;
    [SerializeField, Range(0f, 1f)] private float duckedMusic = 0.3f;
    [SerializeField, Min(0.5f)] private float quitConfirmSeconds = 2f;
    [SerializeField, Min(0.5f)] private float toastSeconds = 1.5f;
    [SerializeField] private Vector3 toastLocalPosition = new Vector3(0f, 1.75f, 2f);
    [SerializeField] private float seatedOffset = -0.3f;
    [Tooltip("Menu centre above the head (m). Keeps the bottom edge above -8 degrees so Daryl's head-locked Health HUD bar (about -13..-9 degrees) is never drawn over it.")]
    [SerializeField] private float verticalOffset = 0.22f;

    /// <summary>Panel size in pixels at <see cref="PanelScale"/> (1.5 x 0.86 m); also read by the layout audit.</summary>
    public static readonly Vector2 PanelPixels = new Vector2(1500f, 860f);
    public const float PanelScale = 0.001f;
    private const float Gap = 10f, RowH = 60f, LabelH = 40f, SliderH = 52f, SmallBtnH = 56f, ColW = 680f, LeftX = 40f, RightX = 780f;

    public bool IsOpen { get; private set; }
    public event Action<bool> OnPauseChanged;

    private ComboTracker tracker;
    private ComboTuning tuning;
    private ComboResources resources;
    private ComboProgression progression;
    private ComboSequenceRunner runner;
    private ComboMusic music;
    private ComboLureSpawner lures;
    private ComboTrainer trainer;
    private ComboPointer pointer;
    private InputAction pauseKey;
    private readonly List<ComboMenuWidget> widgets = new List<ComboMenuWidget>();

    private bool quitArmed;
    private float quitDeadline;
    private string message = "";
    private Color messageColor;
    private float messageDeadline;
    private GameObject toast;
    private Text toastText;
    private float toastEnd;
    private AudioSource beepSource;
    private AudioClip beepClip;
    private float nextBeep;
    private bool loaded;
    private ComboCard menuCard;
    private ComboAccessibilityPanel accessPanel;
    private ComboMenuButton accessibilityButton;

    private static readonly Color FooterWarn = new Color(1f, 0.45f, 0.2f);
    private static readonly Color FooterInfo = new Color(0.7f, 0.9f, 1f);
    private static readonly Color FooterHint = new Color(0.7f, 0.75f, 0.85f);

    private void Awake() { EnsureReady(); }

    private void Start()
    {
        EnsureReady();
        if (!loaded) { loaded = true; ComboSettings.Load(tuning); }   // saved tolerance, volumes and height
    }

    // Idempotent: also re-run from OnEnable / Open, because a script reload or an inactive instantiate can leave the
    // non-serialized references and the widget list empty.
    private void EnsureReady()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            if (tuning == null) tuning = tracker.GetComponent<ComboTuning>();
            if (resources == null) resources = tracker.GetComponent<ComboResources>();
            if (runner == null) runner = tracker.GetComponent<ComboSequenceRunner>();
        }
        if (progression == null) progression = FindAnyObjectByType<ComboProgression>();
        if (music == null) music = FindAnyObjectByType<ComboMusic>();
        if (lures == null) lures = FindAnyObjectByType<ComboLureSpawner>();
        if (trainer == null) trainer = FindAnyObjectByType<ComboTrainer>();
        if (pointer == null) pointer = GetComponent<ComboPointer>();
        if (pointer == null) pointer = gameObject.AddComponent<ComboPointer>();
        if (GetComponent<ComboHeightAdjust>() == null) gameObject.AddComponent<ComboHeightAdjust>();
        if (beepSource == null)
        {
            beepSource = gameObject.AddComponent<AudioSource>();
            beepSource.playOnAwake = false; beepSource.spatialBlend = 0f; beepSource.ignoreListenerPause = true;
        }

        if (widgets.Count == 0) BuildWidgetList();
        if (canvasRoot != null && menuCard == null)
        {
            var crt = (RectTransform)canvasRoot.transform;
            crt.sizeDelta = PanelPixels; crt.localScale = Vector3.one * PanelScale;
            ComboTheme.TagTree(crt);
            menuCard = ComboCard.Setup(crt, ComboCard.Mode.Zoom);
            menuCard.manualPosition = true;      // Place() positions the menu
            menuCard.basePixels = PanelPixels; menuCard.baseScale = PanelScale;
        }
        if (canvasRoot != null && !IsOpen) canvasRoot.SetActive(false);
    }

    // Up / Down order = top to bottom, left column then right column (the optional "Show level goals" only in level scenes).
    private void BuildWidgetList()
    {
        widgets.Clear();
        widgets.AddRange(new ComboMenuWidget[]
        {
            resumeButton, restartButton, SkipActive ? skipButton : null, nextChartButton,
            goalsButton != null && goalsButton.gameObject.activeSelf ? goalsButton : null,
            showResourcesToggle, hintsToggle, achievementsButton, highlightsButton, accessibilityButton, quitButton,
            masterSlider, musicSlider, sfxSlider, resetAudioButton,
            toleranceSlider, resetToleranceButton,
            heightSlider, seatedButton, standingButton
        });
        widgets.RemoveAll(w => w == null);
    }

    private void OnEnable()
    {
        EnsureReady();
        pauseKey = new InputAction(type: InputActionType.Button);
        pauseKey.AddBinding("<Keyboard>/escape");
        pauseKey.AddBinding("<XRController>{LeftHand}/secondaryButton");    // left Y
        pauseKey.performed += OnPauseKey;
        pauseKey.Enable();
        Subscribe(true);
        ComboAccessibility.Changed += OnAccessibilityChanged;
    }

    private void OnAccessibilityChanged()
    {
        if (!IsOpen) return;
        UpdateLabels(); UpdateLevelFooter(); UpdateSaveFooter(); RefreshFooter();
        ApplyLayout();
        Place();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        if (IsOpen) Close();
        if (pauseKey != null) { pauseKey.Disable(); pauseKey.Dispose(); pauseKey = null; }
        Subscribe(false);
        if (toast != null) Destroy(toast);
    }

    private void Subscribe(bool on)
    {
        Sub(resumeButton, Close, on);
        Sub(restartButton, DoRestart, on);
        Sub(nextChartButton, DoNextChart, on);
        Sub(quitButton, DoQuit, on);
        Sub(resetToleranceButton, DoResetTolerance, on);
        Sub(resetAudioButton, DoResetAudio, on);
        Sub(seatedButton, DoSeated, on);
        Sub(standingButton, DoStanding, on);
        Sub(toleranceSlider, OnToleranceChanged, on);
        Sub(masterSlider, OnMasterChanged, on);
        Sub(musicSlider, OnMusicChanged, on);
        Sub(sfxSlider, OnSfxChanged, on);
        Sub(heightSlider, OnHeightChanged, on);
        if (showResourcesToggle != null)
        {
            if (on) showResourcesToggle.Changed += OnShowResources; else showResourcesToggle.Changed -= OnShowResources;
        }
        if (hintsToggle != null)
        {
            if (on) hintsToggle.Changed += OnHintsToggled; else hintsToggle.Changed -= OnHintsToggled;
        }
    }

    private void Sub(ComboMenuButton b, Action a, bool on)
    {
        if (b == null) return;
        if (on) b.Clicked += a; else b.Clicked -= a;
    }

    private void Sub(ComboMenuSlider s, Action<float> a, bool on)
    {
        if (s == null) return;
        if (on) { s.Changed += a; s.Released += OnSliderReleased; }
        else { s.Changed -= a; s.Released -= OnSliderReleased; }
    }

    private void OnPauseKey(InputAction.CallbackContext c)
    {
        // Esc / left Y inside an achievements or highlights panel go back to the menu, they do not close it
        if (ComboStartCard.IsOpen || PracticeEndChoice.IsOpen) return;   // the start card / the end-of-course choice owns the screen
        if (ComboResourcesPanel.IsOpen) { ComboResourcesPanel.CloseIfOpen(); return; }   // back to the menu (or just closed)
        if (ComboCollectionsPanel.IsOpen) { if (panels != null) panels.Close(); return; }
        if (ComboAccessibilityPanel.IsOpen) { if (accessPanel != null) accessPanel.Close(); return; }
        Toggle();
    }

    public void Toggle() { if (IsOpen) Close(); else Open(); }

    // ---------------------------------------------------------------- open / close

    public void Open()
    {
        EnsureReady();
        if (IsOpen || canvasRoot == null || ComboStartCard.IsOpen) return;
        EnsureGoalsButton();
        EnsureSkipButton();
        EnsureCollectionButtons();
        UpdateLevelFooter();
        UpdateSaveFooter();
        BuildWidgetList();
        ApplyLayout();
        Place();
        canvasRoot.SetActive(true);
        SyncSliders();
        if (showResourcesToggle != null && trainer != null) showResourcesToggle.SetValueWithoutNotify(trainer.showDebug);
        if (hintsToggle != null) hintsToggle.SetValueWithoutNotify(ComboHints.ShowControllerHints);
        UpdateLevelFooter();
        ResetQuit();
        SetFooter("", FooterInfo, 0f);

        IsOpen = true;
        ComboPause.Set(true);
        if (music != null) music.DuckFactor = duckedMusic;
        if (pointer != null) pointer.Begin(canvasRoot.transform, widgets);
        OnPauseChanged?.Invoke(true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (ComboCollectionsPanel.IsOpen && panels != null) panels.Close();   // its callback re-shows the menu canvas, closed just below
        if (ComboAccessibilityPanel.IsOpen && accessPanel != null) accessPanel.Close();
        if (ComboResourcesPanel.IsOpen) { onResourcesClosedOverride = true; ComboResourcesPanel.CloseIfOpen(); onResourcesClosedOverride = false; }
        IsOpen = false;
        if (pointer != null) pointer.End();
        if (canvasRoot != null) canvasRoot.SetActive(false);
        ComboPause.Set(false);
        if (music != null) music.DuckFactor = 1f;
        ResetQuit();
        ResetSkip();
        ComboSettings.Save(tuning);                 // also covers keyboard changes
        OnPauseChanged?.Invoke(false);
    }

    /// <summary>
    /// Distance and height of the menu centre for the current text size: the menu grows with the text, so it steps back a little
    /// (to keep its width inside the 35 degree cone) and rises so its bottom edge stays above -8 degrees (Daryl's Health HUD bar).
    /// </summary>
    public static void Placement(float baseDistance, float baseOffset, out float distance, out float yOffset)
    {
        float s = ComboTheme.Scale;
        distance = baseDistance + (s - 1f) * 0.4f;
        float h = PanelPixels.y * PanelScale * s;
        yOffset = Mathf.Max(baseOffset, h * 0.5f - distance * Mathf.Tan(8f * Mathf.Deg2Rad));
    }

    // Placed again on every open: 1.5 m in front of the head, centred horizontally and raised by verticalOffset so the bottom
    // edge stays above -8 degrees (Daryl's Health HUD bar sits at about -13..-9 degrees), facing the player.
    private void Place()
    {
        if (canvasRoot == null) return;
        Camera cam = Camera.main;
        Vector3 head = cam != null ? cam.transform.position : transform.position;
        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 flat = new Vector3(fwd.x, 0f, fwd.z);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.ProjectOnPlane(cam != null ? cam.transform.up : Vector3.up, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        flat.Normalize();
        Transform t = canvasRoot.transform;
        float d, yOff;
        Placement(distanceFromHead, verticalOffset, out d, out yOff);
        t.position = head + flat * d + Vector3.up * yOff;
        t.rotation = Quaternion.LookRotation(flat, Vector3.up);   // canvas forward = the player's viewing direction
    }

    private void SyncSliders()
    {
        if (tuning != null && toleranceSlider != null) toleranceSlider.SetValueWithoutNotify(tuning.ToleranceScale);
        if (masterSlider != null) masterSlider.SetValueWithoutNotify(ComboAudio.MasterVolume);
        if (musicSlider != null) musicSlider.SetValueWithoutNotify(ComboAudio.MusicVolume);
        if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(ComboAudio.SfxVolume);
        if (heightSlider != null) heightSlider.SetValueWithoutNotify(ComboHeightAdjust.Offset);
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        if (toleranceLabel != null && toleranceSlider != null)
            toleranceLabel.text = ComboText.F("menu.tolerance", toleranceSlider.Value.ToString("0.0", CultureInfo.InvariantCulture));
        SetPercent(masterLabel, "Master volume", ComboAudio.MasterVolume);
        SetPercent(musicLabel, "Music volume", ComboAudio.MusicVolume);
        SetPercent(sfxLabel, "Effects volume", ComboAudio.SfxVolume);
        if (heightLabel != null)
            heightLabel.text = "Height offset: " + ComboHeightAdjust.Offset.ToString("+0.00;-0.00;+0.00", CultureInfo.InvariantCulture) + " m";
    }

    private static void SetPercent(Text t, string name, float v)
    {
        if (t != null) t.text = name + ": " + Mathf.RoundToInt(v * 100f) + "%";
    }

    // ---------------------------------------------------------------- actions

    private void DoRestart()
    {
        if (ComboLevelController.Instance != null)
        {
            // level scenes: reload this level from its starting state (settings are saved by Close and kept)
            Close();
            ComboLevelController.Instance.RestartLevel();
            return;
        }
        // settings (tolerance, volumes, height) are deliberately left alone
        if (resources != null) resources.ResetAll();    // tracker, meter, judge stats, runner state, score, charges
        else if (tracker != null)
        {
            tracker.ResetAll();
            UltimateMeter meter = tracker.GetComponent<UltimateMeter>();
            if (meter != null) meter.ResetMeter();
            ComboJudge judge = tracker.GetComponent<ComboJudge>();
            if (judge != null) judge.ResetStats();
            if (runner != null) runner.ResetState();
        }
        if (progression != null) progression.ResetProgression();   // start state; music falls back to the base layer
        if (lures != null) lures.ResetState();
        Close();
        ShowToast("Restarted");
    }

    // ---- level scenes: "Show level goals" is cloned from Next Chart at runtime (the prefab is unchanged); ApplyLayout places it
    private ComboMenuButton goalsButton;

    private void EnsureGoalsButton()
    {
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc == null || nextChartButton == null) { if (goalsButton != null) goalsButton.gameObject.SetActive(false); return; }
        if (goalsButton == null)
        {
            goalsButton = Instantiate(nextChartButton, nextChartButton.transform.parent);
            goalsButton.name = "ShowGoals";
            goalsButton.Text = "Show level goals";
            goalsButton.Clicked += DoShowGoals;
        }
        goalsButton.gameObject.SetActive(true);
    }

    // ---- lobby practice run: "Skip Level" is cloned from Next Chart at runtime (a separate button: Next Chart changes the sequence chart)
    private ComboMenuButton skipButton;
    private bool skipArmed;
    private float skipDeadline;
    private bool SkipActive { get { return skipButton != null && skipButton.gameObject.activeSelf; } }

    private void EnsureSkipButton()
    {
        bool wanted = PracticeSession.FromLobby && ComboLevelController.Instance != null && nextChartButton != null;
        if (!wanted) { if (skipButton != null) skipButton.gameObject.SetActive(false); return; }
        if (skipButton == null)
        {
            skipButton = Instantiate(nextChartButton, nextChartButton.transform.parent);
            skipButton.name = "SkipLevel";
            skipButton.Clicked += DoSkipLevel;
        }
        skipButton.gameObject.SetActive(true);
        ResetSkip();
    }

    // Two steps like Quit: the first click arms it ("Skip? Click again"), the second within quitConfirmSeconds skips.
    private void DoSkipLevel()
    {
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc == null) return;
        if (!skipArmed)
        {
            skipArmed = true;
            skipDeadline = Time.unscaledTime + quitConfirmSeconds;
            skipButton.Text = "Skip? Click again";
            return;
        }
        ResetSkip();
        Close();                 // timeScale and the pause flag back to normal before the level changes
        lc.SkipLevel();
    }

    private void ResetSkip()
    {
        skipArmed = false;
        if (skipButton != null) skipButton.Text = "Skip Level";
    }

    // ---- part 7A: "Achievements" / "Highlights" share one row of the left column (cloned from Next Chart at runtime)
    private ComboMenuButton achievementsButton, highlightsButton;
    private ComboCollectionsPanel panels;

    private void EnsureCollectionButtons()
    {
        if (nextChartButton == null || achievementsButton != null) return;
        achievementsButton = Instantiate(nextChartButton, nextChartButton.transform.parent);
        achievementsButton.name = "Achievements"; achievementsButton.Text = "Achievements";
        achievementsButton.Clicked += () => ShowCollection(ComboCollectionsPanel.Achievements);
        highlightsButton = Instantiate(nextChartButton, nextChartButton.transform.parent);
        highlightsButton.name = "Highlights"; highlightsButton.Text = "Highlights";
        highlightsButton.Clicked += () => ShowCollection(ComboCollectionsPanel.Highlights);
        accessibilityButton = Instantiate(nextChartButton, nextChartButton.transform.parent);
        accessibilityButton.name = "Accessibility"; accessibilityButton.Text = "Accessibility";
        accessibilityButton.Clicked += ShowAccessibility;
    }

    private void ShowAccessibility()
    {
        if (!IsOpen || ComboCollectionsPanel.IsOpen || ComboAccessibilityPanel.IsOpen) return;
        if (accessPanel == null) accessPanel = FindAnyObjectByType<ComboAccessibilityPanel>();
        if (accessPanel == null) accessPanel = new GameObject("AccessibilityPanel").AddComponent<ComboAccessibilityPanel>();
        if (pointer != null) pointer.End();
        canvasRoot.SetActive(false);
        accessPanel.Open(pointer, OnCollectionClosed);
    }

    /// <summary>Hides the menu canvas, shows the modal panel (the game stays paused); closing it brings the menu back.</summary>
    private void ShowCollection(int kind)
    {
        if (!IsOpen || ComboCollectionsPanel.IsOpen) return;
        panels = FindAnyObjectByType<ComboCollectionsPanel>();
        if (panels == null) { ComboAchievements.Ensure(); panels = FindAnyObjectByType<ComboCollectionsPanel>(); }
        if (panels == null) return;
        if (pointer != null) pointer.End();
        canvasRoot.SetActive(false);
        panels.Open(kind, pointer, OnCollectionClosed);
    }

    private void OnCollectionClosed()
    {
        if (!IsOpen) return;
        canvasRoot.SetActive(true);
        if (pointer != null) pointer.Begin(canvasRoot.transform, widgets);
    }

    // ---- layout: every row is computed here (fixed rows, 12 px gaps, no overlap whatever is added or hidden)
    private static RectTransform Child(Transform root, string n) { return root != null ? root.Find(n) as RectTransform : null; }

    private static void Row(RectTransform r, float x, float y, float w, float h)
    {
        if (r == null) return;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        // the button / toggle label fills its row
        foreach (Text t in r.GetComponentsInChildren<Text>(true))
        {
            var lr = (RectTransform)t.transform;
            if (lr == r) continue;
            if (r.GetComponent<ComboMenuToggle>() != null) { lr.anchoredPosition = new Vector2(80f, 0f); lr.sizeDelta = new Vector2(w - 90f, h); }
            else { lr.anchoredPosition = Vector2.zero; lr.sizeDelta = new Vector2(w, h); }
            t.fontSize = Mathf.Max(t.fontSize, 32);
            t.resizeTextForBestFit = false;
        }
        var box = r.Find("Box") as RectTransform;
        if (box != null) box.anchoredPosition = new Vector2(20f, -(h - box.sizeDelta.y) * 0.5f);
    }

    private static void SliderRow(Text label, ComboMenuSlider sl, float x, float y, float w)
    {
        if (label != null)
        {
            Row((RectTransform)label.transform, x, y, w, LabelH);
            label.fontSize = Mathf.Max(label.fontSize, 32);
        }
        if (sl == null) return;
        Row(sl.RectTransform, x, y + LabelH, w, SliderH);
        var track = sl.RectTransform.Find("Track") as RectTransform;   // stretches with the row (24 px side padding)
        if (track != null)
        {
            track.anchorMin = new Vector2(0f, 1f); track.anchorMax = new Vector2(1f, 1f); track.pivot = new Vector2(0f, 1f);
            track.anchoredPosition = new Vector2(24f, -(SliderH - 14f) * 0.5f);
            track.sizeDelta = new Vector2(-48f, 14f);
        }
    }

    private void ApplyLayout()
    {
        if (canvasRoot == null) return;
        Transform c = canvasRoot.transform;
        var cr = (RectTransform)c;
        cr.sizeDelta = PanelPixels;
        cr.localScale = Vector3.one * PanelScale;
        if (menuCard != null) menuCard.Apply();
        var border = Child(c, "Border");
        var panel = Child(c, "Panel");
        if (border != null) { border.anchoredPosition = Vector2.zero; border.sizeDelta = PanelPixels; }
        if (panel != null) { panel.anchoredPosition = new Vector2(6f, -6f); panel.sizeDelta = PanelPixels - new Vector2(12f, 12f); }
        var title = Child(c, "Title");
        if (title != null) { title.anchoredPosition = new Vector2(20f, -12f); title.sizeDelta = new Vector2(PanelPixels.x - 40f, 76f); }

        // left column, top to bottom
        float y = 100f;
        bool goals = goalsButton != null && goalsButton.gameObject.activeSelf;
        foreach (ComboMenuWidget w in new ComboMenuWidget[] { resumeButton, restartButton, nextChartButton, goals ? goalsButton : null, showResourcesToggle, hintsToggle })
        {
            if (w == null) continue;
            if (w == restartButton && SkipActive)
            {
                // lobby practice run: "Restart" and "Skip Level" share one row, so the column does not grow
                float skipHalf = (ColW - Gap) * 0.5f;
                Row(w.RectTransform, LeftX, y, skipHalf, RowH);
                Row(skipButton.RectTransform, LeftX + skipHalf + Gap, y, skipHalf, RowH);
            }
            else Row(w.RectTransform, LeftX, y, ColW, RowH);
            y += RowH + Gap;
        }
        if (achievementsButton != null && highlightsButton != null)
        {
            float halfW = (ColW - Gap) * 0.5f;
            Row(achievementsButton.RectTransform, LeftX, y, halfW, RowH);
            Row(highlightsButton.RectTransform, LeftX + halfW + Gap, y, halfW, RowH);
            y += RowH + Gap;
        }
        if (accessibilityButton != null) { Row(accessibilityButton.RectTransform, LeftX, y, ColW, RowH); y += RowH + Gap; }
        if (quitButton != null) { Row(quitButton.RectTransform, LeftX, y, ColW, RowH); y += RowH + Gap; }
        float leftEnd = y;

        // right column
        y = 100f;
        SliderRow(masterLabel, masterSlider, RightX, y, ColW); y += LabelH + SliderH + Gap;
        SliderRow(musicLabel, musicSlider, RightX, y, ColW); y += LabelH + SliderH + Gap;
        SliderRow(sfxLabel, sfxSlider, RightX, y, ColW); y += LabelH + SliderH + Gap;
        Row(resetAudioButton != null ? resetAudioButton.RectTransform : null, RightX, y, ColW, SmallBtnH); y += SmallBtnH + Gap;
        SliderRow(toleranceLabel, toleranceSlider, RightX, y, 380f);
        if (toleranceLabel != null) ((RectTransform)toleranceLabel.transform).sizeDelta = new Vector2(ColW, LabelH);
        Row(resetToleranceButton != null ? resetToleranceButton.RectTransform : null, RightX + 400f, y + LabelH, ColW - 400f, SliderH);
        y += LabelH + SliderH + Gap;
        SliderRow(heightLabel, heightSlider, RightX, y, ColW); y += LabelH + SliderH + Gap;
        float half = (ColW - Gap) * 0.5f;
        Row(seatedButton != null ? seatedButton.RectTransform : null, RightX, y, half, SmallBtnH);
        Row(standingButton != null ? standingButton.RectTransform : null, RightX + half + Gap, y, half, SmallBtnH);
        y += SmallBtnH + Gap;

        // footers at the bottom
        float footY = Mathf.Max(y, leftEnd) + 4f;   // the longer of the two columns
        var foot = footerText != null ? (RectTransform)footerText.transform : null;
        if (foot != null) { Row(foot, 40f, PanelPixels.y - 96f, PanelPixels.x - 80f, 44f); footerText.fontSize = Mathf.Max(footerText.fontSize, 32); }
        if (levelFooter != null)
        {
            Row((RectTransform)levelFooter.transform, 40f, PanelPixels.y - 52f, PanelPixels.x - 80f, 40f);
            levelFooter.fontSize = 32;
        }
        if (footY > PanelPixels.y - 96f) Debug.LogWarning("ComboPauseMenu: content (" + footY + " px) reaches the footer; enlarge PanelPixels.");
    }

    private void DoShowGoals()
    {
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc == null) return;
        if (!lc.CanShowGoals(out string reason)) { SetFooter(ComboText.Auto(reason), FooterWarn, 3f); return; }
        Close();
        lc.ShowGoals();
    }

    private void DoNextChart()
    {
        if (runner == null) return;
        if (progression != null && !progression.AreSequencesUnlocked)
        {
            progression.NotifyLocked(ThresholdUnlock.Sequences);
            SetFooter(progression.LockedHint, FooterWarn, 3f);
            return;
        }
        runner.NextChart();
        SetFooter(runner.Chart != null ? "Chart: " + runner.Chart.name : "", FooterInfo, 3f);
    }

    private void DoResetTolerance()
    {
        if (toleranceSlider != null) toleranceSlider.SetValue(1f);
        ComboSettings.Save(tuning);
    }

    private void DoResetAudio()
    {
        ComboAudio.ResetAudio();
        SyncSliders();
        ComboSettings.Save(tuning);
        PlayBeep();
    }

    private void DoSeated() { if (heightSlider != null) heightSlider.SetValue(seatedOffset); ComboSettings.Save(tuning); }
    private void DoStanding() { if (heightSlider != null) heightSlider.SetValue(0f); ComboSettings.Save(tuning); }

    private void OnToleranceChanged(float v)
    {
        if (tuning != null) tuning.SetToleranceScale(v);   // live
        UpdateLabels();
    }

    private void OnMasterChanged(float v) { ComboAudio.MasterVolume = v; UpdateLabels(); }
    private void OnMusicChanged(float v) { ComboAudio.MusicVolume = v; UpdateLabels(); }
    private void OnSfxChanged(float v) { ComboAudio.SfxVolume = v; UpdateLabels(); PlayBeep(); }
    private void OnHeightChanged(float v) { ComboHeightAdjust.SetOffset(v); UpdateLabels(); }
    private void OnSliderReleased(ComboMenuWidget w) { ComboSettings.Save(tuning); }

    private void OnHintsToggled(bool on) { ComboHints.ShowControllerHints = on; }

    private void OnShowResources(bool on) { if (trainer != null) trainer.SetShowDebug(on); }

    // ---- Show Resources: the world-space resources panel replaces the menu; closing it brings the menu back
    private ComboResourcesPanel resourcesPanel;
    private bool onResourcesClosedOverride;

    /// <summary>Hides the menu behind the resources panel (no headset detection involved). Called by ComboTrainer.SetShowDebug.</summary>
    public void ShowResources()
    {
        if (!IsOpen || canvasRoot == null || ComboResourcesPanel.IsOpen) return;
        if (resourcesPanel == null) resourcesPanel = ComboResourcesPanel.Ensure();
        if (pointer != null) pointer.End();
        canvasRoot.SetActive(false);
        resourcesPanel.Open(pointer, OnResourcesClosed);
    }

    private void OnResourcesClosed()
    {
        if (!IsOpen || onResourcesClosedOverride) return;   // the menu itself is closing
        canvasRoot.SetActive(true);
        if (showResourcesToggle != null) showResourcesToggle.SetValueWithoutNotify(false);
        if (pointer != null) pointer.Begin(canvasRoot.transform, widgets);
    }

    // Short test beep so the Effects slider can be judged by ear (the menu is paused, so this uses unscaled time).
    private void PlayBeep()
    {
        if (beepSource == null || Time.unscaledTime < nextBeep) return;
        nextBeep = Time.unscaledTime + 0.12f;
        if (beepClip == null)
        {
            const int rate = 44100;
            int n = rate / 6;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Min(1f, i / 200f) * Mathf.Min(1f, (n - i) / 400f);   // short fades: no click
                data[i] = Mathf.Sin(2f * Mathf.PI * 880f * t) * env * 0.5f;
            }
            beepClip = AudioClip.Create("MenuBeep", n, 1, rate, false);
            beepClip.SetData(data, 0);
        }
        beepSource.PlayOneShot(beepClip, ComboAudio.SfxVolume);
    }

    private void DoQuit()
    {
        if (!quitArmed)
        {
            quitArmed = true;
            quitDeadline = Time.unscaledTime + quitConfirmSeconds;
            if (quitButton != null) quitButton.Text = PracticeSession.FromLobby ? "Back to Lobby - click again" : ComboText.T("menu.quitAgain");
            return;
        }
        ComboSettings.Save(tuning);
        if (PracticeSession.FromLobby)
        {
            // lobby practice run: never quits the app; fades out and loads the lobby (Photon stays connected)
            ResetQuit();
            Close();
            PracticeSession.ReturnToLobby();
            return;
        }
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void ResetQuit()
    {
        quitArmed = false;
        if (quitButton != null) quitButton.Text = PracticeSession.FromLobby ? "Back to Lobby" : "Quit";
    }

    private void SetFooter(string text, Color c, float seconds)
    {
        message = text; messageColor = c;
        messageDeadline = seconds > 0f && !string.IsNullOrEmpty(text) ? Time.unscaledTime + seconds : 0f;
        RefreshFooter();
    }

    // The footer shows the latest message, otherwise the hint for the current input (controller or keyboard).
    private void RefreshFooter()
    {
        if (footerText == null) return;
        bool showMessage = !string.IsNullOrEmpty(message);
        footerText.text = showMessage ? message : ComboHints.MenuFooter;
        footerText.color = showMessage ? messageColor : FooterHint;
    }

    // ---------------------------------------------------------------- toast ("Restarted")

    private void ShowToast(string text)
    {
        if (toast == null) BuildToast();
        toastText.text = text;
        toast.SetActive(true);
        toastEnd = Time.unscaledTime + toastSeconds;
    }

    private void BuildToast()
    {
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        toast = new GameObject("MenuToast", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        toast.transform.SetParent(parent, false);
        toast.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        toast.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var rt = (RectTransform)toast.transform;
        rt.sizeDelta = new Vector2(700f, 120f);
        rt.localScale = Vector3.one * 0.001f;
        rt.anchoredPosition3D = toastLocalPosition;
        rt.localRotation = Quaternion.identity;
        ComboHeightAdjust.Follow(rt);
        var bg = new GameObject("Bg", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        bg.transform.SetParent(rt, false);
        var br = (RectTransform)bg.transform;
        br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
        bg.GetComponent<UnityEngine.UI.Image>().color = new Color(0.03f, 0.04f, 0.09f, 0.95f);
        var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        tgo.transform.SetParent(rt, false);
        var tr = (RectTransform)tgo.transform;
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        toastText = tgo.GetComponent<Text>();
        toastText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        toastText.fontSize = 64; toastText.fontStyle = FontStyle.Bold;
        toastText.alignment = TextAnchor.MiddleCenter;
        toastText.color = new Color(1f, 0.82f, 0.2f);
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom);
        toast.SetActive(false);
    }

    // Level scenes: an extra line under the footer, "Level 2/3 - Tides".
    private Text levelFooter, saveFooter;

    // part 7B: "Saved 3 min ago - session 4" on the left of the level footer row
    private void UpdateSaveFooter()
    {
        if (footerText == null) return;
        if (saveFooter == null)
        {
            saveFooter = Instantiate(footerText, footerText.transform.parent);
            saveFooter.name = "SaveFooter";
            saveFooter.fontSize = 32;
            saveFooter.alignment = TextAnchor.MiddleLeft;
            saveFooter.color = new Color(0.7f, 0.9f, 0.75f);
            Row((RectTransform)saveFooter.transform, 40f, PanelPixels.y - 52f, 800f, 40f);
        }
        saveFooter.gameObject.SetActive(true);
        saveFooter.text = ComboSave.StatusLine;
    }

    private void UpdateLevelFooter()
    {
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc == null || footerText == null) { if (levelFooter != null) levelFooter.gameObject.SetActive(false); return; }
        if (levelFooter == null)
        {
            levelFooter = Instantiate(footerText, footerText.transform.parent);
            levelFooter.name = "LevelFooter";
            levelFooter.fontSize = 32;
            levelFooter.alignment = TextAnchor.MiddleRight;
            levelFooter.color = new Color(0.35f, 0.9f, 1f);
        }
        levelFooter.gameObject.SetActive(true);
        levelFooter.text = lc.FooterText;
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (quitArmed && now >= quitDeadline) ResetQuit();
        if (skipArmed && now >= skipDeadline) ResetSkip();
        if (messageDeadline > 0f && now >= messageDeadline) SetFooter("", FooterInfo, 0f);
        else if (IsOpen) RefreshFooter();
        if (toast != null && toast.activeSelf && now >= toastEnd) toast.SetActive(false);
    }
}

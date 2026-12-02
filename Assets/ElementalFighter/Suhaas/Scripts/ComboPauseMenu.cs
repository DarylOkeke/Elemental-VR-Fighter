using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// World-space pause menu for ComboTest (Esc / left Y). Opening sets ComboPause + Time.timeScale = 0 and ducks the music.
/// The widgets are built in the Suhaas_PauseMenu prefab; ComboPointer drives them (no EventSystem).
/// </summary>
[DisallowMultipleComponent]
public class ComboPauseMenu : MonoBehaviour
{
    [Header("Wired in the prefab")]
    [SerializeField] private GameObject canvasRoot;
    [SerializeField] private ComboMenuButton resumeButton, restartButton, nextChartButton, resetToleranceButton, quitButton;
    [SerializeField] private ComboMenuSlider toleranceSlider;
    [SerializeField] private ComboMenuToggle showResourcesToggle;
    [SerializeField] private Text toleranceLabel;
    [SerializeField] private Text footerText;

    [Header("Behaviour")]
    [SerializeField, Min(0.5f)] private float distanceFromHead = 1.5f;
    [SerializeField, Range(0f, 1f)] private float duckedMusic = 0.3f;
    [SerializeField, Min(0.5f)] private float quitConfirmSeconds = 2f;
    [SerializeField, Min(0.5f)] private float toastSeconds = 1.5f;
    [SerializeField] private Vector3 toastLocalPosition = new Vector3(0f, 1.75f, 2f);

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
    private float footerDeadline;
    private GameObject toast;
    private Text toastText;
    private float toastEnd;

    private static readonly Color FooterWarn = new Color(1f, 0.45f, 0.2f);
    private static readonly Color FooterInfo = new Color(0.7f, 0.9f, 1f);

    private void Awake() { EnsureReady(); }

    // Idempotent: also re-run from OnEnable / Open, because a script reload or an inactive instantiate can leave the
    // non-serialized references and the widget list empty.
    private void EnsureReady()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            tuning = tracker.GetComponent<ComboTuning>();
            resources = tracker.GetComponent<ComboResources>();
            runner = tracker.GetComponent<ComboSequenceRunner>();
        }
        if (progression == null) progression = FindAnyObjectByType<ComboProgression>();
        if (music == null) music = FindAnyObjectByType<ComboMusic>();
        if (lures == null) lures = FindAnyObjectByType<ComboLureSpawner>();
        if (trainer == null) trainer = FindAnyObjectByType<ComboTrainer>();
        if (pointer == null) pointer = GetComponent<ComboPointer>();
        if (pointer == null) pointer = gameObject.AddComponent<ComboPointer>();

        if (widgets.Count == 0)
        {
            widgets.AddRange(new ComboMenuWidget[]
            {
                resumeButton, restartButton, nextChartButton,
                toleranceSlider, resetToleranceButton, showResourcesToggle, quitButton
            });
        }
        if (canvasRoot != null && !IsOpen) canvasRoot.SetActive(false);
    }

    private void OnEnable()
    {
        EnsureReady();
        pauseKey = new InputAction(type: InputActionType.Button);
        pauseKey.AddBinding("<Keyboard>/escape");
        pauseKey.AddBinding("<XRController>{LeftHand}/secondaryButton");    // left Y
        pauseKey.performed += OnPauseKey;
        pauseKey.Enable();

        if (resumeButton != null) resumeButton.Clicked += Close;
        if (restartButton != null) restartButton.Clicked += DoRestart;
        if (nextChartButton != null) nextChartButton.Clicked += DoNextChart;
        if (quitButton != null) quitButton.Clicked += DoQuit;
        if (resetToleranceButton != null) resetToleranceButton.Clicked += DoResetTolerance;
        if (toleranceSlider != null) toleranceSlider.Changed += OnToleranceChanged;
        if (showResourcesToggle != null) showResourcesToggle.Changed += OnShowResources;
    }

    private void OnDisable()
    {
        if (IsOpen) Close();
        if (pauseKey != null) { pauseKey.Disable(); pauseKey.Dispose(); pauseKey = null; }
        if (resumeButton != null) resumeButton.Clicked -= Close;
        if (restartButton != null) restartButton.Clicked -= DoRestart;
        if (nextChartButton != null) nextChartButton.Clicked -= DoNextChart;
        if (quitButton != null) quitButton.Clicked -= DoQuit;
        if (resetToleranceButton != null) resetToleranceButton.Clicked -= DoResetTolerance;
        if (toleranceSlider != null) toleranceSlider.Changed -= OnToleranceChanged;
        if (showResourcesToggle != null) showResourcesToggle.Changed -= OnShowResources;
        if (toast != null) Destroy(toast);
    }

    private void OnPauseKey(InputAction.CallbackContext c) { Toggle(); }

    public void Toggle() { if (IsOpen) Close(); else Open(); }

    // ---------------------------------------------------------------- open / close

    public void Open()
    {
        EnsureReady();
        if (IsOpen || canvasRoot == null) return;
        Place();
        canvasRoot.SetActive(true);
        if (tuning != null && toleranceSlider != null) toleranceSlider.SetValueWithoutNotify(tuning.ToleranceScale);
        UpdateToleranceLabel();
        if (showResourcesToggle != null && trainer != null) showResourcesToggle.SetValueWithoutNotify(trainer.showDebug);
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
        IsOpen = false;
        if (pointer != null) pointer.End();
        if (canvasRoot != null) canvasRoot.SetActive(false);
        ComboPause.Set(false);
        if (music != null) music.DuckFactor = 1f;
        ResetQuit();
        OnPauseChanged?.Invoke(false);
    }

    // Placed again on every open: 1.5 m in front of the head (level), facing the player.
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
        t.position = head + flat * distanceFromHead;
        t.rotation = Quaternion.LookRotation(flat, Vector3.up);   // canvas forward = the player's viewing direction
    }

    // ---------------------------------------------------------------- actions

    private void DoRestart()
    {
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
    }

    private void OnToleranceChanged(float v)
    {
        if (tuning != null) tuning.SetToleranceScale(v);   // live
        UpdateToleranceLabel();
    }

    private void UpdateToleranceLabel()
    {
        if (toleranceLabel == null || toleranceSlider == null) return;
        toleranceLabel.text = "Timing tolerance: " + toleranceSlider.Value.ToString("0.0", CultureInfo.InvariantCulture) + "x (Strict <-> Forgiving)";
    }

    private void OnShowResources(bool on) { if (trainer != null) trainer.SetShowDebug(on); }

    private void DoQuit()
    {
        if (!quitArmed)
        {
            quitArmed = true;
            quitDeadline = Time.unscaledTime + quitConfirmSeconds;
            if (quitButton != null) quitButton.Text = "Press again to quit";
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
        if (quitButton != null) quitButton.Text = "Quit";
    }

    private void SetFooter(string text, Color c, float seconds)
    {
        if (footerText == null) return;
        footerText.text = text;
        footerText.color = c;
        footerDeadline = seconds > 0f ? Time.unscaledTime + seconds : 0f;
    }

    // ---------------------------------------------------------------- toast ("Restarted")

    private void ShowToast(string message)
    {
        if (toast == null) BuildToast();
        toastText.text = message;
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
        var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(rt, false);
        var br = (RectTransform)bg.transform;
        br.anchorMin = Vector2.zero; br.anchorMax = Vector2.one; br.offsetMin = br.offsetMax = Vector2.zero;
        bg.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.09f, 0.95f);
        var tgo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        tgo.transform.SetParent(rt, false);
        var tr = (RectTransform)tgo.transform;
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        toastText = tgo.GetComponent<Text>();
        toastText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        toastText.fontSize = 64; toastText.fontStyle = FontStyle.Bold;
        toastText.alignment = TextAnchor.MiddleCenter;
        toastText.color = new Color(1f, 0.82f, 0.2f);
        toast.SetActive(false);
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (quitArmed && now >= quitDeadline) ResetQuit();
        if (footerDeadline > 0f && now >= footerDeadline) { SetFooter("", FooterInfo, 0f); }
        if (toast != null && toast.activeSelf && now >= toastEnd) toast.SetActive(false);
    }
}

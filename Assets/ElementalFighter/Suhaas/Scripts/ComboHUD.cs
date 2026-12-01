using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>World-space combo HUD. Binds to the ComboSystem and only reads its state; no game logic.</summary>
public class ComboHUD : MonoBehaviour
{
    [Header("Source (auto-found if empty)")]
    [SerializeField] private ComboTracker tracker;

    [Header("Combo")]
    [SerializeField] private Text comboText;
    [SerializeField] private Text multiplierText;
    [SerializeField] private RectTransform windowFill;
    [SerializeField] private Text judgementText;
    [SerializeField] private Text missText;

    [Header("Ultimate / elements")]
    [SerializeField] private RectTransform ultimateFill;
    [SerializeField] private Text ultimatePercentText;
    [SerializeField] private Text ultimateReadyText;
    [SerializeField] private RectTransform[] chargeFills = new RectTransform[4]; // Fire, Water, Earth, Air

    [Header("Sequence")]
    [SerializeField] private Text chartText;
    [SerializeField] private Text sequenceNameText;
    [SerializeField] private Text[] stepTexts;
    [SerializeField] private RectTransform stepTimeFill;
    [SerializeField] private Text sequenceCompleteText;

    [Header("Sequence list (one row per sequence in the chart)")]
    [SerializeField] private Text[] listNameTexts;
    [SerializeField] private Text[] listStatusTexts;

    [Header("Score")]
    [SerializeField] private Text scoreText;

    [Header("Feel")]
    [SerializeField] private float punchDuration = 0.2f;
    [SerializeField] private float punchScale = 0.45f;
    [SerializeField] private float popupDuration = 0.6f;
    [SerializeField] private float completeFlashDuration = 1.2f;

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Grey = new Color(0.65f, 0.65f, 0.65f);
    private static readonly Color Red = new Color(1f, 0.25f, 0.25f);

    private ComboJudge judge;
    private UltimateMeter meter;
    private ComboResources resources;
    private ComboSequenceRunner runner;

    private int lastCombo;
    private float punchT = 99f;
    private float judgeT = 99f, missT = 99f, completeT = 99f;
    private ChartSequence completedSeq;
    private readonly StringBuilder sb = new StringBuilder(64);
    private bool listDirty = true;
    private string tick = "OK";

    private static readonly Color Focus = new Color(0.35f, 0.9f, 1f);
    private static readonly Color Done = new Color(0.4f, 1f, 0.5f);

    private void OnEnable()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker == null) return;
        judge = tracker.GetComponent<ComboJudge>();
        meter = tracker.GetComponent<UltimateMeter>();
        resources = tracker.GetComponent<ComboResources>();
        runner = tracker.GetComponent<ComboSequenceRunner>();

        tracker.OnComboChanged += OnComboChanged;
        if (judge != null) { judge.OnJudged += OnJudged; judge.OnMiss += OnMiss; }
        if (runner != null)
        {
            runner.OnSequenceCompleted += OnSequenceCompleted;
            runner.OnSequenceProgress += OnSequenceProgress;
            runner.OnSequenceFailed += OnSequenceFailed;
            runner.OnChartLoaded += OnChartLoaded;
            runner.OnFocusChanged += OnFocusChanged;
        }
        PickTickGlyph();
        listDirty = true;

        lastCombo = tracker.CurrentCombo;
        SetAlpha(judgementText, 0f); SetAlpha(missText, 0f);
        if (sequenceCompleteText != null) sequenceCompleteText.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (tracker != null) tracker.OnComboChanged -= OnComboChanged;
        if (judge != null) { judge.OnJudged -= OnJudged; judge.OnMiss -= OnMiss; }
        if (runner != null)
        {
            runner.OnSequenceCompleted -= OnSequenceCompleted;
            runner.OnSequenceProgress -= OnSequenceProgress;
            runner.OnSequenceFailed -= OnSequenceFailed;
            runner.OnChartLoaded -= OnChartLoaded;
            runner.OnFocusChanged -= OnFocusChanged;
        }
    }

    private void OnSequenceProgress(ChartSequence seq, int stepIndex) { listDirty = true; }
    private void OnSequenceFailed(ChartSequence seq) { listDirty = true; }
    private void OnChartLoaded(ChartData data) { listDirty = true; completeT = 99f; }
    private void OnFocusChanged(ChartSequence seq) { listDirty = true; }

    // Prefer a real tick; fall back to a square-root sign, then plain text, depending on what the font can draw.
    private void PickTickGlyph()
    {
        Font f = listStatusTexts != null && listStatusTexts.Length > 0 && listStatusTexts[0] != null ? listStatusTexts[0].font : null;
        if (f == null) return;
        if (f.HasCharacter('✓')) tick = "✓";
        else if (f.HasCharacter('√')) tick = "√";
        else tick = "OK";
    }

    private void RefreshList()
    {
        listDirty = false;
        if (listNameTexts == null || runner == null) return;
        var states = runner.ActiveSequences;
        for (int i = 0; i < listNameTexts.Length; i++)
        {
            Text name = listNameTexts[i];
            Text status = listStatusTexts != null && i < listStatusTexts.Length ? listStatusTexts[i] : null;
            bool exists = i < states.Count;
            if (name != null) name.gameObject.SetActive(exists);
            if (status != null) status.gameObject.SetActive(exists);
            if (!exists) continue;

            ComboSequenceRunner.SequenceState st = states[i];
            int len = st.Sequence.steps.Length;
            bool focused = st.Sequence == runner.FocusSequence;
            Color c = focused ? Focus : st.Progress > 0 ? Color.white : st.Completed ? Done : Grey;
            if (name != null)
            {
                name.text = (focused ? "> " : "  ") + st.Sequence.name + " (" + len + ")";
                name.color = c;
            }
            if (status != null)
            {
                status.text = st.Progress > 0 ? st.Progress + "/" + len : st.Completed ? tick : "";
                status.color = st.Progress > 0 && !focused ? Gold : st.Progress > 0 ? Focus : Done;
            }
        }
    }

    private void OnComboChanged(int combo)
    {
        if (combo > lastCombo) punchT = 0f;
        lastCombo = combo;
    }

    private void OnJudged(HitJudgement j, int combo)
    {
        if (judgementText == null) return;
        judgementText.text = j.ToString().ToUpper();
        judgementText.color = j == HitJudgement.Perfect ? Gold : j == HitJudgement.Good ? Color.white : Grey;
        judgeT = 0f;
    }

    private void OnMiss(MissReason r)
    {
        if (missText == null) return;
        missText.text = "MISS";
        missText.color = Red;
        missT = 0f;
    }

    private void OnSequenceCompleted(ChartSequence seq) { completedSeq = seq; completeT = 0f; }

    private void Update()
    {
        if (tracker == null) return;
        UpdateCombo();
        UpdatePopups();
        UpdateUltimate();
        UpdateSequence();
        if (scoreText != null && resources != null)
            scoreText.text = "Score " + Mathf.RoundToInt(resources.Get(ResourceId.Score)) +
                             "    Hits " + Mathf.RoundToInt(resources.Get(ResourceId.HitsLanded));
    }

    private void UpdateCombo()
    {
        if (comboText != null)
        {
            comboText.text = tracker.CurrentCombo.ToString();
            punchT += Time.deltaTime;
            float k = Mathf.Clamp01(punchT / punchDuration);
            comboText.rectTransform.localScale = Vector3.one * (1f + punchScale * (1f - k) * (1f - k));
        }
        if (multiplierText != null)
            multiplierText.text = resources != null ? "x" + resources.Get(ResourceId.ComboMultiplier).ToString("F1") : "";
        SetFill(windowFill, tracker.WindowRemaining01);
    }

    private void UpdatePopups()
    {
        judgeT += Time.deltaTime; missT += Time.deltaTime;
        FadePopup(judgementText, judgeT);
        FadePopup(missText, missT);
    }

    private void FadePopup(Text t, float elapsed)
    {
        if (t == null) return;
        float a = 1f - Mathf.Clamp01(elapsed / popupDuration);
        SetAlpha(t, a);
        t.rectTransform.localScale = Vector3.one * (1f + 0.15f * a);
    }

    private void UpdateUltimate()
    {
        if (meter == null) return;
        float n = meter.Normalized;
        SetFill(ultimateFill, n);
        if (ultimatePercentText != null) ultimatePercentText.text = Mathf.FloorToInt(n * 100f) + "%";
        if (ultimateReadyText != null)
        {
            ultimateReadyText.gameObject.SetActive(meter.IsFull);
            if (meter.IsFull) SetAlpha(ultimateReadyText, 0.7f + 0.3f * Mathf.Sin(Time.time * 8f));
        }
        if (resources != null && chargeFills != null)
            for (int i = 0; i < chargeFills.Length; i++)
                SetFill(chargeFills[i], resources.Get(ResourceId.FireCharge + i) / ComboResources.MaxCharge);
    }

    private void UpdateSequence()
    {
        if (runner == null || runner.Chart == null) return;
        completeT += Time.deltaTime;
        bool flash = completeT < completeFlashDuration;

        if (chartText != null) chartText.text = runner.Chart.name + "    C: next chart    Tab: next sequence";
        if (listDirty) RefreshList();

        ChartSequence seq = runner.FocusSequence;
        if (sequenceNameText != null) sequenceNameText.text = seq != null ? seq.name : "-";
        bool showDone = flash && seq == completedSeq; // all steps ticked during the "complete" flash
        int progress = seq != null ? (showDone ? seq.steps.Length : runner.GetProgress(seq)) : 0;

        if (stepTexts != null)
        {
            for (int i = 0; i < stepTexts.Length; i++)
            {
                Text t = stepTexts[i];
                if (t == null) continue;
                bool exists = seq != null && i < seq.steps.Length;
                t.gameObject.SetActive(exists);
                if (!exists) continue;
                bool done = i < progress, current = i == progress;
                t.text = DescribeStep(seq.steps[i], i, done, current);
                t.color = done ? new Color(0.4f, 1f, 0.5f) : current ? Color.white : Grey;
            }
        }
        SetFill(stepTimeFill, seq != null && !showDone ? runner.GetStepTime01(seq) : 0f);

        if (sequenceCompleteText != null)
        {
            sequenceCompleteText.gameObject.SetActive(flash);
            if (flash) SetAlpha(sequenceCompleteText, 1f - Mathf.Clamp01((completeT - 0.6f) / (completeFlashDuration - 0.6f)));
        }
    }

    private string DescribeStep(ChartStep s, int i, bool done, bool current)
    {
        sb.Clear();
        sb.Append(done ? "[X] " : current ? "[>] " : "[ ] ");
        sb.Append(s.IsAnyElement ? "Any" : s.element);
        if (s.target >= 0) sb.Append(" -> ").Append(TargetLabel(s.target));
        if (i > 0 && s.timeLimit > 0f) sb.Append("  (").Append(s.timeLimit.ToString("0.#")).Append("s)");
        return sb.ToString();
    }

    private string TargetLabel(int index)
    {
        if (runner.Chart.targets != null)
            foreach (ChartTarget t in runner.Chart.targets)
                if (t.index == index) return (index + 1) + ":" + t.label;
        return "T" + (index + 1);
    }

    private static void SetFill(RectTransform fill, float v)
    {
        if (fill == null) return;
        fill.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
    }

    private static void SetAlpha(Graphic g, float a)
    {
        if (g == null) return;
        Color c = g.color; c.a = a; g.color = c;
    }
}

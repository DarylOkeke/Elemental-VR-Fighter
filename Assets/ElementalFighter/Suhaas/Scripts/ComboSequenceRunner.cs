using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Loads JSON combo charts (targets + sequences) and tracks every sequence's progress independently.
/// Step N's timeLimit is the max time allowed between step N-1 and step N (step 1 has no limit).
/// </summary>
[RequireComponent(typeof(ComboTracker))]
public class ComboSequenceRunner : MonoBehaviour
{
    public class SequenceState
    {
        public ChartSequence Sequence;
        public int Progress;          // number of steps completed (0 = idle)
        public float LastAdvanceTime;
        public bool Completed;        // completed at least once since this chart was loaded (or ResetState)
    }

    private static readonly Color[] Palette =
    {
        new Color(1f, 0.45f, 0.2f), new Color(0.3f, 0.6f, 1f), new Color(0.55f, 0.8f, 0.3f),
        new Color(0.8f, 0.9f, 1f), new Color(0.9f, 0.4f, 0.9f)
    };

    [SerializeField] private TextAsset[] charts;
    [SerializeField] private Transform targetsRoot;
    [Tooltip("Used when a chart has no targets (Enemy_DummyTarget).")]
    [SerializeField] private GameObject fallbackTarget;
    [SerializeField] private bool loadFirstChartOnStart = true;

    public event Action<ChartSequence, int> OnSequenceProgress;
    public event Action<ChartSequence> OnSequenceFailed;
    public event Action<ChartSequence> OnSequenceCompleted;
    public event Action<ChartData> OnChartLoaded;
    /// <summary>Raised when CycleFocus changes the focused sequence by hand.</summary>
    public event Action<ChartSequence> OnFocusChanged;
    public event Action<bool> OnEnabledChanged;

    private bool sequencesEnabled = true;

    /// <summary>
    /// Progression gating (default true). While false, hits are ignored and the chart's targets stay hidden; the
    /// single fallback dummy stays visible as the early target.
    /// </summary>
    public bool Enabled
    {
        get { return sequencesEnabled; }
        set
        {
            if (sequencesEnabled == value) return;
            sequencesEnabled = value;
            ApplyVisibility();
            OnEnabledChanged?.Invoke(value);
        }
    }

    private void ApplyVisibility()
    {
        bool chartHasTargets = Chart != null && Chart.targets != null && Chart.targets.Length > 0;
        foreach (ComboTarget t in targets)
            if (t != null && t.gameObject != fallbackTarget) t.gameObject.SetActive(sequencesEnabled);
        if (fallbackTarget != null && chartHasTargets) fallbackTarget.SetActive(!sequencesEnabled);
    }

    public ChartData Chart { get; private set; }
    public int ChartIndex { get; private set; } = -1;
    public int CompletedCount { get; private set; }
    public IReadOnlyList<SequenceState> ActiveSequences => states;
    public IReadOnlyList<ComboTarget> Targets => targets;
    /// <summary>The sequence that most recently progressed, failed or completed (for display).</summary>
    public ChartSequence FocusSequence { get; private set; }
    public int ChartCount => charts != null ? charts.Length : 0;

    private readonly List<SequenceState> states = new List<SequenceState>();
    private readonly List<ComboTarget> targets = new List<ComboTarget>();
    private ComboTracker tracker;
    private UltimateMeter meter;
    private ComboTuning tuning;

    private void Awake()
    {
        tracker = GetComponent<ComboTracker>();
        meter = GetComponent<UltimateMeter>();
        tuning = GetComponent<ComboTuning>();
    }

    private void OnEnable() { CombatEvents.OnHit += HandleHit; }
    private void OnDisable() { CombatEvents.OnHit -= HandleHit; }

    private void Start()
    {
        if (loadFirstChartOnStart && ChartCount > 0 && Chart == null) LoadChart(0);
    }

    private float Scale { get { return tuning != null ? tuning.ToleranceScale : 1f; } }

    public void NextChart()
    {
        if (ChartCount == 0) return;
        LoadChart((ChartIndex + 1) % ChartCount);
    }

    public void LoadChart(int index)
    {
        if (ChartCount == 0) return;
        index = ((index % ChartCount) + ChartCount) % ChartCount;
        TextAsset asset = charts[index];
        if (asset == null) { Debug.LogWarning("ComboSequenceRunner: chart " + index + " is null"); return; }
        ChartData data = JsonUtility.FromJson<ChartData>(asset.text);
        if (data == null) { Debug.LogWarning("ComboSequenceRunner: chart " + asset.name + " is not valid JSON"); return; }

        ChartIndex = index;
        Chart = data;
        ClearTargets();
        SpawnTargets(data);

        states.Clear();
        if (data.sequences != null)
            foreach (ChartSequence s in data.sequences)
                if (s != null && s.steps != null && s.steps.Length > 0) states.Add(new SequenceState { Sequence = s });
        FocusSequence = states.Count > 0 ? states[0].Sequence : null;
        OnChartLoaded?.Invoke(data);
    }

    private void ClearTargets()
    {
        foreach (ComboTarget t in targets)
        {
            if (t == null) continue;
            if (t.gameObject == fallbackTarget) { t.Deselect(); continue; }
            t.gameObject.SetActive(false);
            Destroy(t.gameObject);
        }
        targets.Clear();
    }

    private void SpawnTargets(ChartData data)
    {
        if (data.targets == null || data.targets.Length == 0)
        {
            if (fallbackTarget == null) fallbackTarget = GameObject.Find("Enemy_DummyTarget");
            if (fallbackTarget != null)
            {
                fallbackTarget.SetActive(true);
                ComboTarget ct = fallbackTarget.GetComponent<ComboTarget>();
                if (ct == null) ct = fallbackTarget.AddComponent<ComboTarget>();
                ct.enabled = true;
                ct.Configure(0, "Dummy", null);
                targets.Add(ct);
            }
            return;
        }

        if (fallbackTarget != null) fallbackTarget.SetActive(!sequencesEnabled);
        if (targetsRoot == null) targetsRoot = new GameObject("Targets").transform;
        Transform rig = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;

        foreach (ChartTarget t in data.targets)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.GetComponent<Renderer>().sharedMaterial = ComboMaterials.Unlit(Color.white);
            go.name = "ComboTarget_" + t.index;
            go.transform.SetParent(targetsRoot, true);
            Vector3 local = t.position != null && t.position.Length >= 3
                ? new Vector3(t.position[0], t.position[1], t.position[2]) : new Vector3(0f, 1.4f, 3f);
            go.transform.position = rig.TransformPoint(local);
            go.transform.localScale = Vector3.one * 0.4f;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            ComboTarget ct = go.AddComponent<ComboTarget>();
            ct.tintRenderer = go.GetComponent<Renderer>();
            ct.Configure(t.index, t.label, Palette[Mathf.Abs(t.index) % Palette.Length]);
            targets.Add(ct);
            go.SetActive(sequencesEnabled); // hidden until the progression enables sequences
        }
    }

    private bool BelongsToOwner(GameObject attacker)
    {
        GameObject owner = tracker != null ? tracker.Owner : null;
        if (owner == null || attacker == null) return false;
        if (attacker == owner) return true;
        return attacker.transform.IsChildOf(owner.transform) || owner.transform.IsChildOf(attacker.transform);
    }

    private static bool StepMatches(ChartStep step, ElementType element, int targetIndex)
    {
        return step.MatchesElement(element) && (step.target < 0 || step.target == targetIndex);
    }

    private void HandleHit(HitEvent hit)
    {
        if (!sequencesEnabled || Chart == null || !BelongsToOwner(hit.Attacker)) return;
        ComboTarget ct = hit.Target != null ? hit.Target.GetComponentInParent<ComboTarget>() : null;
        int targetIndex = ct != null ? ct.index : -1;

        // When one hit moves several sequences, the display focus goes to the furthest along (a completion wins).
        ChartSequence pick = null;
        int pickScore = -1;
        for (int i = 0; i < states.Count; i++)
        {
            SequenceState st = states[i];
            ChartStep[] steps = st.Sequence.steps;
            int score = -1;

            if (st.Progress > 0)
            {
                if (StepMatches(steps[st.Progress], hit.Element, targetIndex))
                {
                    score = Advance(st);
                    if (score > pickScore) { pickScore = score; pick = st.Sequence; }
                    continue;
                }
                Fail(st); // a non-matching hit breaks it, but it may restart below
                if (pickScore < 0) { pickScore = 0; pick = st.Sequence; }
            }
            if (StepMatches(steps[0], hit.Element, targetIndex))
            {
                score = Advance(st);
                if (score > pickScore) { pickScore = score; pick = st.Sequence; }
            }
        }
        if (pick != null) FocusSequence = pick;
    }

    /// <summary>Advances a sequence; returns a score for focus picking (steps done, or 1000 on completion).</summary>
    private int Advance(SequenceState st)
    {
        int stepIndex = st.Progress;
        st.Progress++;
        st.LastAdvanceTime = Time.time;
        FocusSequence = st.Sequence;
        OnSequenceProgress?.Invoke(st.Sequence, stepIndex);
        if (st.Progress < st.Sequence.steps.Length) return st.Progress;

        st.Progress = 0;
        st.Completed = true;
        CompletedCount++;
        if (tracker != null && st.Sequence.bonusCombo != 0) tracker.AddComboBonus(st.Sequence.bonusCombo);
        if (meter != null && st.Sequence.bonusMeter > 0f) meter.AddMeter(st.Sequence.bonusMeter);
        OnSequenceCompleted?.Invoke(st.Sequence);
        return 1000;
    }

    private void Fail(SequenceState st)
    {
        st.Progress = 0;
        FocusSequence = st.Sequence;
        OnSequenceFailed?.Invoke(st.Sequence);
    }

    private void Update()
    {
        if (ComboPause.IsPaused) return;
        for (int i = 0; i < states.Count; i++)
        {
            SequenceState st = states[i];
            if (st.Progress <= 0) continue;
            float limit = st.Sequence.steps[st.Progress].timeLimit * Scale;
            if (limit > 0f && Time.time - st.LastAdvanceTime > limit) Fail(st);
        }
    }

    /// <summary>
    /// Moves the focused (displayed) sequence by dir (+1 next, -1 previous, wraps). Purely a display choice; it is
    /// overridden whenever any sequence progresses, fails or completes.
    /// </summary>
    public void CycleFocus(int dir)
    {
        int n = states.Count;
        if (n == 0) return;
        int i = 0;
        for (int k = 0; k < n; k++) if (states[k].Sequence == FocusSequence) { i = k; break; }
        FocusSequence = states[(((i + dir) % n) + n) % n].Sequence;
        OnFocusChanged?.Invoke(FocusSequence);
    }

    public SequenceState GetState(ChartSequence seq)
    {
        for (int i = 0; i < states.Count; i++) if (states[i].Sequence == seq) return states[i];
        return null;
    }

    /// <summary>Steps completed for a sequence (0 when idle).</summary>
    public int GetProgress(ChartSequence seq)
    {
        SequenceState st = GetState(seq);
        return st != null ? st.Progress : 0;
    }

    /// <summary>Fraction (0..1) of the current step's time limit that is left; 0 when idle or unlimited.</summary>
    public float GetStepTime01(ChartSequence seq)
    {
        SequenceState st = GetState(seq);
        if (st == null || st.Progress <= 0) return 0f;
        float limit = seq.steps[st.Progress].timeLimit * Scale;
        if (limit <= 0f) return 1f;
        return Mathf.Clamp01(1f - (Time.time - st.LastAdvanceTime) / limit);
    }

    /// <summary>Fails every sequence that is part-way through (raises OnSequenceFailed for each). Used by the Mirror lure.</summary>
    public void FailActiveSequences()
    {
        for (int i = 0; i < states.Count; i++) if (states[i].Progress > 0) Fail(states[i]);
    }

    /// <summary>Resets all sequence progress without raising events. Also clears the completed count.</summary>
    public void ResetState()
    {
        foreach (SequenceState st in states) { st.Progress = 0; st.Completed = false; }
        CompletedCount = 0;
        FocusSequence = states.Count > 0 ? states[0].Sequence : null;
    }
}

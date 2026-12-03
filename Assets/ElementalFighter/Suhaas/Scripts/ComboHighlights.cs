using System;
using System.Collections.Generic;
using UnityEngine;

public enum ComboHighlightType { ComboPeak, PerfectStreak, FourElements, FullMeterFinisher, SequenceClear, CoolHead, Comeback }

/// <summary>One recorded highlight (plain data, JsonUtility-friendly; the newest 30 live in ComboSession).</summary>
[Serializable]
public class ComboHighlightData
{
    public int typeIndex;            // ComboHighlightType
    public string type;              // its name
    public string title;
    public string detail;
    public int level;                // 0 = ComboTest
    public string levelName;
    public float activeSeconds;      // active play time of the level when it happened
    public float sessionTime;        // Time.realtimeSinceStartup
    public int comboLength;
    public string element;
    public string judgement;
    public string sequence;
    public int weight;               // ranks the "best" highlight of a level
    public int session;              // save session number it was recorded in (older sessions are never dropped by a restart)
}

/// <summary>
/// Logs notable moments from the existing events (OnHitCounted, OnComboChanged, OnComboReset, OnUltimateActivated,
/// OnSequenceCompleted, OnLureAvoided). Records only; no gameplay or judging change.
/// </summary>
[DisallowMultipleComponent]
public class ComboHighlights : MonoBehaviour
{
    public const int PeakLength = 5, StreakLength = 3, CoolHeadCombo = 5;
    public const float ComebackSeconds = 5f;

    private static readonly string[] Titles = { "Combo Peak", "Perfect Streak", "Four Elements", "Full-Meter Finisher", "Sequence Clear", "Cool Head", "Comeback" };
    private static readonly Color[] Colors =
    {
        new Color(1f, 0.6f, 0.2f), new Color(1f, 0.85f, 0.2f), new Color(0.7f, 0.45f, 1f), new Color(1f, 0.35f, 0.3f),
        new Color(0.4f, 1f, 0.5f), new Color(0.35f, 0.9f, 1f), new Color(1f, 0.5f, 0.8f)
    };

    public static string TypeTitle(int type) { return Titles[Mathf.Clamp(type, 0, Titles.Length - 1)]; }
    public static Color TypeColor(int type) { return Colors[Mathf.Clamp(type, 0, Colors.Length - 1)]; }

    private ComboTracker tracker;
    private UltimateMeter meter;
    private ComboSequenceRunner runner;
    private ComboLureSpawner lures;

    private int elementMask, perfectStreak;
    private bool fourLogged;
    private float comebackUntil = -1f, comebackLostAt;
    private readonly Dictionary<ChartSequence, float> sequenceStart = new Dictionary<ChartSequence, float>();

    private void Start()
    {
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker == null) return;
        meter = tracker.GetComponent<UltimateMeter>();
        runner = tracker.GetComponent<ComboSequenceRunner>();
        lures = FindAnyObjectByType<ComboLureSpawner>();
        tracker.OnHitCounted += OnHit;
        tracker.OnComboChanged += OnComboChanged;
        tracker.OnComboReset += OnComboReset;
        if (meter != null) meter.OnUltimateActivated += OnUltimate;
        if (runner != null) { runner.OnSequenceProgress += OnSequenceProgress; runner.OnSequenceCompleted += OnSequenceCompleted; runner.OnSequenceFailed += OnSequenceFailed; }
        if (lures != null) lures.OnLureAvoided += OnLureAvoided;
    }

    private void OnDestroy()
    {
        if (tracker != null) { tracker.OnHitCounted -= OnHit; tracker.OnComboChanged -= OnComboChanged; tracker.OnComboReset -= OnComboReset; }
        if (meter != null) meter.OnUltimateActivated -= OnUltimate;
        if (runner != null) { runner.OnSequenceProgress -= OnSequenceProgress; runner.OnSequenceCompleted -= OnSequenceCompleted; runner.OnSequenceFailed -= OnSequenceFailed; }
        if (lures != null) lures.OnLureAvoided -= OnLureAvoided;
    }

    // ---------------------------------------------------------------- events

    private void OnHit(HitEvent hit, HitJudgement j)
    {
        // Perfect Streak: 3 Perfect hits in a row (a non-Perfect hit or the end of the combo breaks it)
        if (j == HitJudgement.Perfect)
        {
            perfectStreak++;
            if (perfectStreak == StreakLength)
                Record(ComboHighlightType.PerfectStreak, StreakLength + " Perfect hits in a row", hit.Element, j, null);
        }
        else perfectStreak = 0;

        // Four Elements: all four used in the current combo (once per combo)
        elementMask |= 1 << (int)hit.Element;
        if (!fourLogged && (elementMask & 15) == 15)
        {
            fourLogged = true;
            Record(ComboHighlightType.FourElements, "Combo of " + tracker.CurrentCombo + " with 4 elements", hit.Element, j, null);
        }
    }

    private void OnComboChanged(int combo)
    {
        // Comeback: a 5-combo rebuilt within 5 s after losing a combo of 5 or more
        if (combo >= PeakLength && comebackUntil > 0f && Time.time <= comebackUntil)
        {
            comebackUntil = -1f;
            Record(ComboHighlightType.Comeback, "Rebuilt a " + PeakLength + "-combo in " + (Time.time - comebackLostAt).ToString("0.0") + " s", tracker.LastElement, null, null);
        }
    }

    private void OnComboReset(int length)
    {
        elementMask = 0; perfectStreak = 0; fourLogged = false;
        if (length >= PeakLength)
        {
            Record(ComboHighlightType.ComboPeak, "Combo of " + length + ", ended on " + tracker.LastElement, tracker.LastElement, null, null, length);
            comebackLostAt = Time.time;
            comebackUntil = Time.time + ComebackSeconds;
        }
    }

    private void OnUltimate(ElementType element)
    {
        // the meter only fires at 100 %, so every ultimate is a full-meter finisher
        Record(ComboHighlightType.FullMeterFinisher, "Ultimate at 100%, combo " + tracker.CurrentCombo, element, null, null);
    }

    private void OnSequenceProgress(ChartSequence s, int step)
    {
        if (s != null && !sequenceStart.ContainsKey(s)) sequenceStart[s] = Time.time;
    }

    private void OnSequenceFailed(ChartSequence s) { if (s != null) sequenceStart.Remove(s); }

    private void OnSequenceCompleted(ChartSequence s)
    {
        if (s == null) return;
        float took = sequenceStart.TryGetValue(s, out float t0) ? Time.time - t0 : -1f;
        sequenceStart.Remove(s);
        string name = string.IsNullOrEmpty(s.name) ? "Sequence" : (s.name.Length > 12 ? s.name.Substring(0, 12) : s.name);
        Record(ComboHighlightType.SequenceClear, took >= 0f ? name + " in " + took.ToString("0.0") + " s" : name, tracker.LastElement, null, s.name);
    }

    private void OnLureAvoided(LureType t)
    {
        if (tracker.CurrentCombo >= CoolHeadCombo)
            Record(ComboHighlightType.CoolHead, "Avoided " + t + ", combo " + tracker.CurrentCombo, tracker.LastElement, null, null);
    }

    // ---------------------------------------------------------------- recording

    private static int Weight(ComboHighlightType type, int combo)
    {
        switch (type)
        {
            case ComboHighlightType.FullMeterFinisher: return 90;
            case ComboHighlightType.FourElements: return 80;
            case ComboHighlightType.SequenceClear: return 70;
            case ComboHighlightType.Comeback: return 60;
            case ComboHighlightType.ComboPeak: return 40 + combo;
            case ComboHighlightType.PerfectStreak: return 30;
            default: return 20;   // Cool Head
        }
    }

    private void Record(ComboHighlightType type, string detail, ElementType? element, HitJudgement? judgement, string sequence, int combo = -1)
    {
        ComboLevelController lc = ComboLevelController.Instance;
        int level = lc != null ? lc.Def.levelIndex : 0;
        var h = new ComboHighlightData
        {
            typeIndex = (int)type, type = type.ToString(), title = TypeTitle((int)type), detail = detail,
            level = level, levelName = ComboSession.LevelNameOf(level),
            activeSeconds = lc != null ? lc.ActiveSeconds : Time.timeSinceLevelLoad,
            sessionTime = Time.realtimeSinceStartup,
            comboLength = combo >= 0 ? combo : (tracker != null ? tracker.CurrentCombo : 0),
            element = element.HasValue ? element.Value.ToString() : "",
            judgement = judgement.HasValue ? judgement.Value.ToString() : "",
            sequence = sequence ?? "",
        };
        h.weight = Weight(type, h.comboLength);
        h.session = ComboSave.SessionCount;
        ComboSession.AddHighlight(h);
    }
}

using System;
using UnityEngine;

public enum HitJudgement { Perfect, Good, Late }
public enum MissReason { WindowExpired, Whiff }

/// <summary>Grades each counted hit by the time since the previous hit of the combo. Windows come from ComboTuning.</summary>
public class ComboJudge : MonoBehaviour
{
    private const float DefaultPerfect = 1f;
    private const float DefaultGood = 2f;

    [SerializeField] private float perfectMultiplier = 1.5f;
    [SerializeField] private float goodMultiplier = 1f;
    [SerializeField] private float lateMultiplier = 0.5f;

    public event Action<HitJudgement, int> OnJudged;
    public event Action<MissReason> OnMiss;

    public HitJudgement LastJudgement { get; private set; }
    public bool HasJudgement { get; private set; }
    public int PerfectCount { get; private set; }
    public int GoodCount { get; private set; }
    public int LateCount { get; private set; }
    public int MissCount { get; private set; }

    private ComboTuning tuning;

    /// <summary>Judges a counted hit. <paramref name="combo"/> is the combo including this hit; the first hit of a combo is Good.</summary>
    public HitJudgement Judge(float elapsedSincePreviousHit, int combo)
    {
        if (tuning == null) tuning = GetComponent<ComboTuning>();
        float perfect = tuning != null ? tuning.ScaledPerfectWindow : DefaultPerfect;
        float good = tuning != null ? tuning.ScaledGoodWindow : DefaultGood;

        HitJudgement j;
        if (combo <= 1) j = HitJudgement.Good;
        else if (elapsedSincePreviousHit <= perfect) j = HitJudgement.Perfect;
        else if (elapsedSincePreviousHit <= good) j = HitJudgement.Good;
        else j = HitJudgement.Late;

        switch (j)
        {
            case HitJudgement.Perfect: PerfectCount++; break;
            case HitJudgement.Good: GoodCount++; break;
            default: LateCount++; break;
        }
        LastJudgement = j;
        HasJudgement = true;
        OnJudged?.Invoke(j, combo);
        return j;
    }

    public void RegisterMiss(MissReason reason)
    {
        MissCount++;
        OnMiss?.Invoke(reason);
    }

    public float GetMultiplier(HitJudgement j)
    {
        switch (j)
        {
            case HitJudgement.Perfect: return perfectMultiplier;
            case HitJudgement.Late: return lateMultiplier;
            default: return goodMultiplier;
        }
    }

    public void ResetStats()
    {
        PerfectCount = GoodCount = LateCount = MissCount = 0;
        HasJudgement = false;
        LastJudgement = HitJudgement.Good;
    }
}

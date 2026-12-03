using System;
using System.Globalization;
using UnityEngine;

public enum ObjectiveStat { ActiveSeconds, PerfectHits, MaxCombo, UltimatesUsed, LuresTaken, SequencesCompleted, AllFourElements, Score, Hits }
public enum ObjectiveCompare { AtLeast, AtMost, LessThan }

/// <summary>Result of one bonus objective, stored in the level stats for the score screen.</summary>
[Serializable]
public class ObjectiveResult
{
    public string label;
    public string valueText;
    public bool passed;
    public int points;
}

/// <summary>A bonus objective (separate from the mastery goals that open the door): a stat, a comparison, a target, points.</summary>
[Serializable]
public class ComboObjective
{
    public string label = "";
    public ObjectiveStat stat;
    public ObjectiveCompare compare;
    public float target;
    public int points = 25;
    [Tooltip("Short name used in the value text, e.g. \"Perfect hits\" gives \"Perfect hits 7/6\".")]
    public string valueLabel = "";

    public float Read(ComboLevelStats s)
    {
        switch (stat)
        {
            case ObjectiveStat.ActiveSeconds: return s.activeSeconds;
            case ObjectiveStat.PerfectHits: return s.perfectHits;
            case ObjectiveStat.MaxCombo: return s.maxCombo;
            case ObjectiveStat.UltimatesUsed: return s.ultimatesUsed;
            case ObjectiveStat.LuresTaken: return s.luresTaken;
            case ObjectiveStat.SequencesCompleted: return s.sequencesCompleted;
            case ObjectiveStat.AllFourElements: return s.allFourSeen ? 1f : 0f;
            case ObjectiveStat.Score: return s.score;
            default: return s.hits;
        }
    }

    public bool IsMet(float v)
    {
        switch (compare)
        {
            case ObjectiveCompare.AtMost: return v <= target;
            case ObjectiveCompare.LessThan: return v < target;
            default: return v >= target;
        }
    }

    public ObjectiveResult Evaluate(ComboLevelStats s)
    {
        float v = Read(s);
        bool ok = IsMet(v);
        string text;
        if (stat == ObjectiveStat.AllFourElements) text = valueLabel + ": " + (v > 0f ? "yes" : "no");
        else if (stat == ObjectiveStat.ActiveSeconds) text = valueLabel + " " + Mathf.RoundToInt(v) + "/" + Mathf.RoundToInt(target) + " s";
        else text = valueLabel + " " + Mathf.RoundToInt(v) + "/" + Mathf.RoundToInt(target);
        return new ObjectiveResult { label = label, valueText = text, passed = ok, points = ok ? points : 0 };
    }

    private static ComboObjective Make(string label, ObjectiveStat stat, ObjectiveCompare cmp, float target, string valueLabel)
    {
        return new ComboObjective { label = label, stat = stat, compare = cmp, target = target, points = 25, valueLabel = valueLabel };
    }

    /// <summary>Default list of a level (also written into the level scenes by the builder).</summary>
    public static ComboObjective[] Defaults(int level)
    {
        switch (level)
        {
            case 2:
                return new[]
                {
                    Make("Finish in under 120 s", ObjectiveStat.ActiveSeconds, ObjectiveCompare.LessThan, 120f, "Time"),
                    Make("Take no more than 1 lure", ObjectiveStat.LuresTaken, ObjectiveCompare.AtMost, 1f, "Lures taken"),
                    Make("Reach a 12-combo", ObjectiveStat.MaxCombo, ObjectiveCompare.AtLeast, 12f, "Max combo"),
                    Make("Use all four elements in one combo", ObjectiveStat.AllFourElements, ObjectiveCompare.AtLeast, 1f, "All four elements")
                };
            case 3:
                return new[]
                {
                    Make("Finish in under 150 s", ObjectiveStat.ActiveSeconds, ObjectiveCompare.LessThan, 150f, "Time"),
                    Make("Complete 2 sequences", ObjectiveStat.SequencesCompleted, ObjectiveCompare.AtLeast, 2f, "Sequences"),
                    Make("Land 8 Perfect hits", ObjectiveStat.PerfectHits, ObjectiveCompare.AtLeast, 8f, "Perfect hits"),
                    Make("Take no more than 1 lure", ObjectiveStat.LuresTaken, ObjectiveCompare.AtMost, 1f, "Lures taken")
                };
            default:
                return new[]
                {
                    Make("Finish in under 90 s", ObjectiveStat.ActiveSeconds, ObjectiveCompare.LessThan, 90f, "Time"),
                    Make("Land 6 Perfect hits", ObjectiveStat.PerfectHits, ObjectiveCompare.AtLeast, 6f, "Perfect hits"),
                    Make("Reach a 10-combo", ObjectiveStat.MaxCombo, ObjectiveCompare.AtLeast, 10f, "Max combo"),
                    Make("Use the ultimate at least once", ObjectiveStat.UltimatesUsed, ObjectiveCompare.AtLeast, 1f, "Ultimates used")
                };
        }
    }
}

/// <summary>Objectives ranking: rank points -> S / A / B / C / D, and the course rank.</summary>
public static class ComboRank
{
    public const int S = 4, A = 3, B = 2, C = 1, D = 0;
    public const float ScoreForFullFactor = 500f;
    public const float MaxScoreFactor = 10f;

    public static string Letter(int rank) { return rank >= 4 ? "S" : rank == 3 ? "A" : rank == 2 ? "B" : rank == 1 ? "C" : "D"; }

    public static Color Color(int rank)
    {
        switch (rank)
        {
            case 4: return new Color(1f, 0.82f, 0.2f);      // gold
            case 3: return new Color(0.4f, 1f, 0.5f);       // green
            case 2: return new Color(0.4f, 0.7f, 1f);       // blue
            case 1: return new Color(1f, 0.6f, 0.2f);       // orange
            default: return new Color(1f, 0.3f, 0.3f);      // red
        }
    }

    public static int FromPoints(float points)
    {
        if (points >= 90f) return S;
        if (points >= 75f) return A;
        if (points >= 55f) return B;
        if (points >= 35f) return C;
        return D;
    }

    /// <summary>Small score factor: 0..10 points (level score / 500, capped).</summary>
    public static int ScoreFactor(float score) { return Mathf.RoundToInt(Mathf.Clamp01(score / ScoreForFullFactor) * MaxScoreFactor); }

    /// <summary>Rank points 0..100 = objective points (0..100) + the score factor, capped at 100.</summary>
    public static int RankPoints(int objectivePoints, float score) { return Mathf.Min(100, objectivePoints + ScoreFactor(score)); }
}

/// <summary>Liquidation of the leftover resources.</summary>
public static class ComboLiquidation
{
    public const int MeterMultiplier = 10;    // per percent point of the ultimate meter
    public const int ChargeMultiplier = 25;   // per element charge point
    public static readonly string[] ElementNames = { "Fire", "Water", "Earth", "Air" };

    public static int MeterPoints(float meterPercent) { return Mathf.RoundToInt(Mathf.Max(0f, meterPercent) * MeterMultiplier); }
    public static int ChargePoints(float charge) { return Mathf.RoundToInt(Mathf.Max(0f, charge) * ChargeMultiplier); }

    public static int Total(ComboLevelStats s)
    {
        int t = MeterPoints(s.meterLeftPercent);
        for (int i = 0; i < 4 && s.chargesLeft != null && i < s.chargesLeft.Length; i++) t += ChargePoints(s.chargesLeft[i]);
        return t;
    }

    public static string N0(float v) { return Mathf.RoundToInt(v).ToString("N0", CultureInfo.InvariantCulture); }
}

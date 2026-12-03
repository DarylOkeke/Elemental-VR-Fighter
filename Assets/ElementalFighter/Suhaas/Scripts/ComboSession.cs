using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Stats of one finished level (frozen when the level completes; used by the score screen in part 6B).</summary>
[Serializable]
public class ComboLevelStats
{
    public int levelIndex;
    public float timeSeconds;
    public float score;
    public int hits;
    public int perfectHits;
    public int maxCombo;
    public int ultimatesUsed;
    public int sequencesCompleted;
    public float meterLeftPercent;
    public int luresTaken;
    public int luresAvoided;
    // part 6B
    public float activeSeconds;                 // play time without pauses, reveal cards and sandboxes
    public float[] chargesLeft = new float[4];  // Fire, Water, Earth, Air (taken when the score screen opens)
    public bool allFourSeen;
    public ObjectiveResult[] objectives = new ObjectiveResult[0];
    public int objectivePoints;                 // 0..100
    public int scoreFactor;                     // 0..10
    public int rankPoints;                      // objective points + score factor, max 100
    public int rank;                            // 0 = D .. 4 = S
    public int liquidationBonus;
    /// <summary>Level score + objective points + liquidation bonus.</summary>
    public float LevelTotal { get { return score + objectivePoints + liquidationBonus; } }
}

/// <summary>
/// Course state carried between the level scenes (static, reset on every domain / scene-less start). Cumulative values are
/// the sum of the stored stats of the finished levels, so restarting a level never double-counts.
/// </summary>
public static class ComboSession
{
    public const int LevelCount = 3;
    /// <summary>Mastery thresholds that must be cleared in total to finish level 1, 2, 3.</summary>
    public static readonly int[] Goals = { 2, 4, 5 };

    private static readonly ComboLevelStats[] stats = new ComboLevelStats[LevelCount];

    public static int CurrentLevel { get; private set; } = 1;
    /// <summary>Thresholds already cleared when the current level starts (0, 2, 4).</summary>
    public static int ClearedCount { get; private set; }
    /// <summary>True when a loader (door / restart) prepared the next scene; false for a scene opened directly.</summary>
    public static bool Pending { get; private set; }
    public static bool CourseComplete { get; set; }

    public static readonly string[] LevelNames = { "Embers", "Tides", "Storm" };
    private static readonly int[] bestRank = { -1, -1, -1 };

    /// <summary>Cumulative score: level scores + objective points + liquidation bonuses of the finished levels.</summary>
    public static float TotalScore { get { return Sum(s => s.LevelTotal); } }
    public static float TotalLevelScore { get { return Sum(s => s.score); } }
    public static int TotalObjectivePoints { get { return (int)Sum(s => s.objectivePoints); } }
    public static int TotalLiquidation { get { return (int)Sum(s => s.liquidationBonus); } }
    /// <summary>Average of the three level rank points (a level not finished counts as 0).</summary>
    public static float CourseRankPoints { get { return Sum(s => s.rankPoints) / LevelCount; } }
    public static int CourseRank { get { return ComboRank.FromPoints(CourseRankPoints); } }

    /// <summary>Best rank reached per level in this session (-1 = none). Session only, kept across Reset().</summary>
    public static int BestRank(int level) { return level >= 1 && level <= LevelCount ? bestRank[level - 1] : -1; }
    public static void RecordRank(int level, int rank)
    {
        if (level >= 1 && level <= LevelCount && rank > bestRank[level - 1]) bestRank[level - 1] = rank;
    }
    public static int TotalHits { get { return (int)Sum(s => s.hits); } }
    public static int TotalPerfectHits { get { return (int)Sum(s => s.perfectHits); } }
    public static int TotalUltimatesUsed { get { return (int)Sum(s => s.ultimatesUsed); } }
    public static int TotalSequencesCompleted { get { return (int)Sum(s => s.sequencesCompleted); } }
    public static float TotalTime { get { return Sum(s => s.timeSeconds); } }

    // ---------------------------------------------------------------- part 7A: achievements and highlights (session only)
    public const int MaxHighlights = 30;
    private static ComboAchievementData[] achievements;
    private static readonly List<ComboHighlightData> highlights = new List<ComboHighlightData>();
    private static readonly Dictionary<int, ComboHighlightData> bestHighlights = new Dictionary<int, ComboHighlightData>();
    private static readonly Dictionary<int, int> highlightCounts = new Dictionary<int, int>();

    /// <summary>Raised when an achievement unlocks / a highlight is recorded (the toasts listen).</summary>
    public static event Action<ComboAchievementData> AchievementUnlocked;
    public static event Action<ComboHighlightData> HighlightRecorded;

    /// <summary>The six achievements with their live progress (a later Saves step can persist this array).</summary>
    public static ComboAchievementData[] Achievements
    {
        get { if (achievements == null) achievements = ComboAchievements.CreateDefaults(); return achievements; }
    }

    public static int AchievementsUnlocked
    {
        get { int n = 0; foreach (ComboAchievementData a in Achievements) if (a.unlocked) n++; return n; }
    }

    /// <summary>The most recent highlights, oldest first, at most <see cref="MaxHighlights"/>.</summary>
    public static IReadOnlyList<ComboHighlightData> Highlights { get { return highlights; } }

    public static string LevelNameOf(int level) { return level >= 1 && level <= LevelCount ? LevelNames[level - 1] : "Test"; }

    public static void RaiseAchievementUnlocked(ComboAchievementData a) { if (AchievementUnlocked != null) AchievementUnlocked(a); }

    public static void AddHighlight(ComboHighlightData h)
    {
        highlights.Add(h);
        while (highlights.Count > MaxHighlights) highlights.RemoveAt(0);
        highlightCounts[h.level] = (highlightCounts.TryGetValue(h.level, out int n) ? n : 0) + 1;
        if (!bestHighlights.TryGetValue(h.level, out ComboHighlightData b) || h.weight >= b.weight) bestHighlights[h.level] = h;
        if (HighlightRecorded != null) HighlightRecorded(h);
    }

    /// <summary>Highlights recorded in a level this attempt (the best-slot title is <see cref="BestHighlight"/>).</summary>
    public static int HighlightCount(int level) { return highlightCounts.TryGetValue(level, out int n) ? n : 0; }
    public static ComboHighlightData BestHighlight(int level) { return bestHighlights.TryGetValue(level, out ComboHighlightData b) ? b : null; }

    /// <summary>Achievements that unlocked while playing the given level.</summary>
    public static List<ComboAchievementData> UnlockedIn(int level)
    {
        var l = new List<ComboAchievementData>();
        foreach (ComboAchievementData a in Achievements) if (a.unlocked && a.unlockLevel == level) l.Add(a);
        return l;
    }

    /// <summary>A level (re)start: highlights of that level and of later ones are dropped; achievements are kept.</summary>
    private static void DropHighlightsFrom(int level)
    {
        highlights.RemoveAll(h => h.level >= level);
        foreach (int k in new List<int>(bestHighlights.Keys)) if (k >= level) bestHighlights.Remove(k);
        foreach (int k in new List<int>(highlightCounts.Keys)) if (k >= level) highlightCounts.Remove(k);
    }

    public static int StartCountFor(int level) { return level <= 1 ? 0 : Goals[Mathf.Clamp(level, 1, LevelCount) - 2]; }

    /// <summary>Stats of a finished level (1..3) or null.</summary>
    public static ComboLevelStats GetLevelStats(int level)
    {
        return level >= 1 && level <= LevelCount ? stats[level - 1] : null;
    }

    public static void StoreLevelStats(ComboLevelStats s)
    {
        if (s != null && s.levelIndex >= 1 && s.levelIndex <= LevelCount) stats[s.levelIndex - 1] = s;
    }

    public static void Reset()
    {
        for (int i = 0; i < stats.Length; i++) stats[i] = null;
        CurrentLevel = 1; ClearedCount = 0; Pending = false; CourseComplete = false;
        achievements = null;                          // both lists start empty again
        highlights.Clear(); bestHighlights.Clear(); highlightCounts.Clear();
    }

    /// <summary>Called by the loader before a level scene is loaded: that level (and later ones) start from their carry-over.</summary>
    public static void PrepareLevel(int level)
    {
        level = Mathf.Clamp(level, 1, LevelCount);
        CurrentLevel = level;
        ClearedCount = StartCountFor(level);
        for (int i = level - 1; i < LevelCount; i++) stats[i] = null;
        DropHighlightsFrom(level);                    // a restart removes the highlights of the abandoned attempt
        CourseComplete = false;
        Pending = true;
    }

    /// <summary>Called by the level controller on start. A scene opened directly begins at its own level with the implied carry-over.</summary>
    public static void Enter(int level)
    {
        if (Pending && CurrentLevel == level) { Pending = false; return; }
        Reset();
        PrepareLevel(level);
        Pending = false;
    }

    private static float Sum(Func<ComboLevelStats, float> f)
    {
        float t = 0f;
        foreach (ComboLevelStats s in stats) if (s != null) t += f(s);
        return t;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Reset(); for (int i = 0; i < bestRank.Length; i++) bestRank[i] = -1;
        AchievementUnlocked = null; HighlightRecorded = null;
    }
}

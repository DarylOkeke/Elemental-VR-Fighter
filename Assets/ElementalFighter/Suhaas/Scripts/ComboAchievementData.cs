using System;
using UnityEngine;

/// <summary>
/// One achievement (plain data, JsonUtility-friendly so the later Saves step can persist the array held by ComboSession).
/// Times: unlockSessionTime = Time.realtimeSinceStartup when it unlocked; unlockLevel 0 = the ComboTest scene.
/// </summary>
[Serializable]
public class ComboAchievementData
{
    public string id;
    public string title;
    public string description;
    /// <summary>Short noun for the progress text ("Perfect hits" gives "Perfect hits 7/15").</summary>
    public string progressLabel;
    public float goal = 1f;
    public float progress;
    public bool unlocked;
    public float unlockSessionTime;
    public int unlockLevel;
    public string unlockLevelName = "";
    /// <summary>Helper bits (Trial Master: which levels were completed).</summary>
    public int mask;

    public float Progress01 { get { return goal <= 0f ? (unlocked ? 1f : 0f) : Mathf.Clamp01(progress / goal); } }

    public string ProgressText
    {
        get { return ComboText.Auto(progressLabel) + " " + Mathf.FloorToInt(Mathf.Min(progress, goal)) + "/" + Mathf.RoundToInt(goal); }
    }
}

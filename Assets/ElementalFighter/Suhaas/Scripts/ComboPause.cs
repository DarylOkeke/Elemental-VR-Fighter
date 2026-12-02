using UnityEngine;

/// <summary>Global pause flag for the combo test (set by ComboPauseMenu together with Time.timeScale).</summary>
public static class ComboPause
{
    public static bool IsPaused { get; private set; }

    private static float pausedAt;
    private static float pausedTotal;

    /// <summary>
    /// Unscaled time that does not advance while paused. Use it instead of Time.unscaledTime for timers that must freeze
    /// (reveal card auto-close, hint timers).
    /// </summary>
    public static float UnscaledNow
    {
        get { return (IsPaused ? pausedAt : Time.unscaledTime) - pausedTotal; }
    }

    public static void Set(bool paused)
    {
        if (paused == IsPaused) return;
        if (paused) pausedAt = Time.unscaledTime;
        else pausedTotal += Time.unscaledTime - pausedAt;
        IsPaused = paused;
        Time.timeScale = paused ? 0f : 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPaused = false; pausedAt = 0f; pausedTotal = 0f;
    }
}

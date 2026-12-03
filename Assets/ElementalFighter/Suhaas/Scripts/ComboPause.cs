using UnityEngine;

/// <summary>
/// Global pause flag for the combo test. Two sources set it: the pause menu (<see cref="Set"/>) and a "hold" used while
/// the level intro card is open (<see cref="SetHold"/>). Either one freezes gameplay (Time.timeScale = 0, trainer input
/// ignored, timers stop); <see cref="MenuOpen"/> tells whether the pause menu itself is open.
/// </summary>
public static class ComboPause
{
    public static bool IsPaused { get { return menu || hold; } }
    /// <summary>True only while the pause menu is open.</summary>
    public static bool MenuOpen { get { return menu; } }
    /// <summary>True while the level intro card holds the game.</summary>
    public static bool IsHeld { get { return hold; } }

    private static bool menu, hold, applied;
    private static float pausedAt;
    private static float pausedTotal;

    /// <summary>
    /// Unscaled time that does not advance while paused. Use it instead of Time.unscaledTime for timers that must freeze
    /// (reveal card auto-close, hint timers).
    /// </summary>
    public static float UnscaledNow
    {
        get { return (applied ? pausedAt : Time.unscaledTime) - pausedTotal; }
    }

    /// <summary>Pause menu open / closed.</summary>
    public static void Set(bool paused) { menu = paused; Apply(); }

    /// <summary>Level intro card open / closed.</summary>
    public static void SetHold(bool held) { hold = held; Apply(); }

    private static void Apply()
    {
        bool now = menu || hold;
        if (now != applied)
        {
            if (now) pausedAt = Time.unscaledTime;
            else pausedTotal += Time.unscaledTime - pausedAt;
            applied = now;
        }
        Time.timeScale = now ? 0f : 1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        menu = hold = applied = false; pausedAt = 0f; pausedTotal = 0f;
    }
}

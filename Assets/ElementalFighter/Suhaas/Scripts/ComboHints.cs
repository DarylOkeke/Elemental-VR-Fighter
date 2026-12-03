using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

/// <summary>
/// Input labels for on-screen hints, defined once. With a tracked headset (a real one or the XR Device Simulator) hints
/// name controller buttons; otherwise they name keys.
/// </summary>
public static class ComboHints
{
    /// <summary>Same check as ComboTrainer / ComboPointer: an XRHMD device exists.</summary>
    public static bool Headset { get { return InputSystem.GetDevice<XRHMD>() != null; } }

    public static string Continue { get { return Headset ? "Right B" : "Enter"; } }
    public static string ContinueHint { get { return Continue + " to continue"; } }
    public static string SkipHint { get { return Continue + " = skip"; } }
    public static string Menu { get { return Headset ? "Left Y: menu" : "Esc: menu"; } }
    public static string Hit { get { return Headset ? "Right trigger: hit" : "1-4: hit"; } }
    public static string Ultimate { get { return Headset ? "left trigger" : "U"; } }
    public static string NextSequence { get { return Headset ? "R-stick click" : "Tab"; } }
    public static string NextChart { get { return Headset ? "Menu" : "C"; } }

    /// <summary>Level intro card footer ("Enter to start" / "Right B to start"; closing a re-opened card says "close").</summary>
    public static string StartHint { get { return Continue + " to start"; } }
    public static string CloseHint { get { return Continue + " to close"; } }

    /// <summary>Score screen footer while the tally is animating.</summary>
    public static string TallySkipHint { get { return Continue + " = skip the tally"; } }

    /// <summary>Hint above an open level door (hover).</summary>
    public static string DoorHint { get { return Headset ? "Point and press the trigger" : "Click or press Enter"; } }

    private const string HintsKey = "EVF.combo.hints";
    private static int hintsOn = -1;

    /// <summary>Pause-menu toggle "Show controller hints" (default on, saved in PlayerPrefs).</summary>
    public static bool ShowControllerHints
    {
        get
        {
            if (hintsOn < 0) hintsOn = UnityEngine.PlayerPrefs.GetInt(HintsKey, 1);
            return hintsOn != 0;
        }
        set
        {
            hintsOn = value ? 1 : 0;
            UnityEngine.PlayerPrefs.SetInt(HintsKey, hintsOn);
        }
    }

    /// <summary>Floating labels next to the controllers (the headset wording, defined once here).</summary>
    public static string RightHandLabels
    {
        get { return "Trigger: hit\nA: change element\nB: continue\nStick: choose target"; }
    }

    public static string LeftHandLabels
    {
        get { return "Trigger: ultimate\nY: menu"; }
    }

    /// <summary>Footer of the pause menu when no message is showing.</summary>
    public static string MenuFooter
    {
        get { return Headset ? "Right trigger: click    Left Y: close menu" : "Mouse or Up/Down + Enter    Esc: close menu"; }
    }

    /// <summary>
    /// Rewrites the key names inside authored hint texts (sandbox instructions and so on) for the current input. Keyboard
    /// text is returned unchanged.
    /// </summary>
    public static string Adapt(string text)
    {
        if (string.IsNullOrEmpty(text) || !Headset) return text;
        return text
            .Replace("press U / left trigger", "pull the left trigger")
            .Replace("U / left trigger", "left trigger")
            .Replace(" (1)", "").Replace(" (2)", "").Replace(" (3)", "").Replace(" (4)", "")
            .Replace("Arrows pick a target, Tab a sequence.", "Right stick picks a target, stick click a sequence.")
            .Replace("Enter: skip", "Right B: skip");
    }
}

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
    public static string ContinueHint { get { return ComboText.F("hint.continue", Continue); } }
    public static string SkipHint { get { return ComboText.F("hint.skip", Continue); } }
    public static string Menu { get { return Headset ? "Left Y: menu" : "Esc: menu"; } }
    public static string Hit { get { return Headset ? "Right trigger: hit" : "1-4: hit"; } }
    public static string Ultimate { get { return Headset ? "left trigger" : "U"; } }
    public static string NextSequence { get { return Headset ? "R-stick click" : "Tab"; } }
    public static string NextChart { get { return Headset ? "Menu" : "C"; } }

    /// <summary>Level intro card footer ("Enter to start" / "Right B to start"; closing a re-opened card says "close").</summary>
    public static string StartHint { get { return ComboText.F("hint.start", Continue); } }
    public static string CloseHint { get { return ComboText.F("hint.close", Continue); } }

    /// <summary>Score screen footer while the tally is animating.</summary>
    public static string TallySkipHint { get { return ComboText.F("hint.tally", Continue); } }

    /// <summary>Hint above an open level door (hover).</summary>
    public static string DoorHint { get { return ComboText.T(Headset ? "hint.doorHeadset" : "hint.doorKeys"); } }

    /// <summary>Pause-menu toggle "Show controller hints" (default on, stored in the save file).</summary>
    public static bool ShowControllerHints
    {
        get { return ComboSave.Data.settings.showControllerHints; }
        set
        {
            if (ComboSave.Data.settings.showControllerHints == value) return;
            ComboSave.Data.settings.showControllerHints = value;
            ComboSave.Data.settings.hasValues = true;
            ComboSave.RequestSave("settings");
        }
    }

    /// <summary>Floating labels next to the controllers (the headset wording, defined once here).</summary>
    public static string RightHandLabels
    {
        get { return ComboText.T("hint.rightHand"); }
    }

    public static string LeftHandLabels
    {
        get { return ComboText.T("hint.leftHand"); }
    }

    /// <summary>Footer of the pause menu when no message is showing.</summary>
    public static string MenuFooter
    {
        get { return ComboText.T(Headset ? "hint.menuHeadset" : "hint.menuKeys"); }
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
            .Replace("Enter: skip", "Right B: skip")
            .Replace("Finish one sequence. Arrows pick a target, Tab a sequence.", "Finish one sequence. Right stick picks a target, stick click a sequence.");
    }
}

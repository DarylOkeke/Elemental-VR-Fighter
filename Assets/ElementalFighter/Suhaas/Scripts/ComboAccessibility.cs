using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum ComboTextSize { Normal = 0, Large = 1, ExtraLarge = 2 }

/// <summary>
/// The three accessibility settings in one place: High contrast, Text size (1.0 / 1.25 / 1.5) and Simplified text. They are stored in
/// the save file (ComboSettingsData) and every UI listens to <see cref="Changed"/> and refreshes live (no restart).
/// </summary>
public static class ComboAccessibility
{
    public static readonly float[] Scales = { 1f, 1.25f, 1.5f };
    public static readonly string[] SizeNames = { "Normal", "Large", "Extra large" };

    /// <summary>Raised when any of the three settings changes (including the load from the save file).</summary>
    public static event Action Changed;

    private static bool highContrast, simplified;
    private static int size;

    public static bool HighContrast { get { return highContrast; } set { if (highContrast == value) return; highContrast = value; Commit(); } }
    public static bool SimplifiedText { get { return simplified; } set { if (simplified == value) return; simplified = value; Commit(); } }
    public static ComboTextSize TextSize { get { return (ComboTextSize)size; } set { int v = Mathf.Clamp((int)value, 0, 2); if (v == size) return; size = v; Commit(); } }
    public static float TextScale { get { return Scales[size]; } }
    public static string SizeName { get { return SizeNames[size]; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { highContrast = simplified = false; size = 0; Changed = null; cycleStep = 0; }

    /// <summary>Layout audit only: sets the size without saving or raising Changed.</summary>
    public static void SetSizeForAudit(ComboTextSize s) { size = Mathf.Clamp((int)s, 0, 2); }

    private static void Commit()
    {
        Persist();
        if (Changed != null) Changed();
    }

    /// <summary>Copies the values into the save (does not touch hasValues, so an old save without them still loads with defaults).</summary>
    private static void Persist()
    {
        ComboSettingsData s = ComboSave.Data.settings;
        if (s.highContrast == highContrast && s.textSizeIndex == size && s.simplifiedText == simplified) return;
        s.highContrast = highContrast; s.textSizeIndex = size; s.simplifiedText = simplified;
        ComboSave.RequestSave("settings");
    }

    /// <summary>Loaded from the save at start (ComboSettings.ApplyStartup / Load); raises Changed only when something differs.</summary>
    public static void LoadFrom(ComboSettingsData s)
    {
        if (s == null) return;
        int sz = Mathf.Clamp(s.textSizeIndex, 0, 2);
        if (highContrast == s.highContrast && simplified == s.simplifiedText && size == sz) return;
        highContrast = s.highContrast; simplified = s.simplifiedText; size = sz;
        if (Changed != null) Changed();
    }

    // ---------------------------------------------------------------- F10 (video prep)

    private static int cycleStep;
    private static readonly string[] StepNames = { "high contrast", "text size", "simplified text" };

    /// <summary>F10: one setting per press, in the order high contrast, text size, simplified text.</summary>
    public static void DebugCycle()
    {
        switch (cycleStep % 3)
        {
            case 0: HighContrast = !HighContrast; break;
            case 1: TextSize = (ComboTextSize)(((int)TextSize + 1) % 3); break;
            default: SimplifiedText = !SimplifiedText; break;
        }
        cycleStep++;
    }

    /// <summary>Line for the F1 panel.</summary>
    public static string StateLine()
    {
        return "Access: contrast " + (highContrast ? "ON" : "off") + " | text " + SizeName + " " + TextScale.ToString("0.00") +
               "x | simple " + (simplified ? "ON" : "off") + "   (F10: " + StepNames[cycleStep % 3] + ")";
    }
}

/// <summary>Hidden always-on object: the F10 key. Created before the first scene.</summary>
public class ComboAccessibilityDriver : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        var go = new GameObject("ComboAccessibilityDriver");
        DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        go.AddComponent<ComboAccessibilityDriver>();
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.f10Key.wasPressedThisFrame) ComboAccessibility.DebugCycle();
    }
}

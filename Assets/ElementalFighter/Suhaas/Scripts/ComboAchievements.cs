using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Tracks the six achievements from existing events (OnHitCounted, OnComboChanged, OnComboReset, OnUltimateActivated,
/// OnLevelCompleted). The live state is ComboSession.Achievements (survives level changes). Added at runtime to the level /
/// progression object (or its own object) by <see cref="Ensure"/>, which also adds the highlight recorder, the toasts and the
/// viewer panels. Debug: F7 dumps both lists to the Console.
/// </summary>
[DisallowMultipleComponent]
public class ComboAchievements : MonoBehaviour
{
    public const string FirstSpark = "first_spark", OnFire = "on_fire", Elementalist = "elementalist",
                        Pinpoint = "pinpoint", Finisher = "finisher", TrialMaster = "trial_master";

    /// <summary>The default six (title, description, goal, progress text). Descriptions fit one toast line.</summary>
    public static ComboAchievementData[] CreateDefaults()
    {
        return new[]
        {
            New(FirstSpark, "First Spark", "Land your first hit", "Hits", 1f),
            New(OnFire, "On Fire", "Reach a 10-combo", "Best combo", 10f),
            New(Elementalist, "Elementalist", "All four elements, one combo", "Elements", 4f),
            New(Pinpoint, "Pinpoint", "Land 15 Perfect hits", "Perfect hits", 15f),
            New(Finisher, "Finisher", "Fire an ultimate", "Ultimates", 1f),
            New(TrialMaster, "Trial Master", "Complete all three levels", "Levels", 3f),
        };
    }

    private static ComboAchievementData New(string id, string title, string desc, string label, float goal)
    {
        return new ComboAchievementData { id = id, title = title, description = desc, progressLabel = label, goal = goal };
    }

    /// <summary>Adds the achievement tracker, highlight recorder, toasts and panels once per scene (no scene edit needed).</summary>
    public static void Ensure()
    {
        GameObject host = null;
        var lc = FindAnyObjectByType<ComboLevelController>();
        if (lc != null) host = lc.gameObject;
        if (host == null) { var p = FindAnyObjectByType<ComboProgression>(); if (p != null) host = p.gameObject; }
        if (host == null) host = new GameObject("ComboAchievements");
        if (FindAnyObjectByType<ComboAchievements>() == null) host.AddComponent<ComboAchievements>();
        if (FindAnyObjectByType<ComboHighlights>() == null) host.AddComponent<ComboHighlights>();
        if (FindAnyObjectByType<ComboToasts>() == null) host.AddComponent<ComboToasts>();
        if (FindAnyObjectByType<ComboCollectionsPanel>() == null) host.AddComponent<ComboCollectionsPanel>();
        if (FindAnyObjectByType<ComboFaceSpawner>() == null) host.AddComponent<ComboFaceSpawner>();
        if (FindAnyObjectByType<ComboSavedTag>() == null) host.AddComponent<ComboSavedTag>();
        if (FindAnyObjectByType<ComboStartCard>() == null) host.AddComponent<ComboStartCard>();
    }

    private ComboTracker tracker;
    private UltimateMeter meter;
    private ComboLevelController level;
    private int elementMask;
    private InputAction dumpKey;

    private void OnEnable()
    {
        dumpKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/f7");
        dumpKey.performed += c => Dump();
        dumpKey.Enable();
    }

    private void OnDisable()
    {
        if (dumpKey != null) { dumpKey.Disable(); dumpKey.Dispose(); dumpKey = null; }
    }

    private void Start()
    {
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            meter = tracker.GetComponent<UltimateMeter>();
            tracker.OnHitCounted += OnHit;
            tracker.OnComboChanged += OnComboChanged;
            tracker.OnComboReset += OnComboReset;
            if (meter != null) meter.OnUltimateActivated += OnUltimate;
        }
        level = ComboLevelController.Instance;
        if (level != null) level.OnLevelCompleted += OnLevelCompleted;
    }

    private void OnDestroy()
    {
        if (tracker != null) { tracker.OnHitCounted -= OnHit; tracker.OnComboChanged -= OnComboChanged; tracker.OnComboReset -= OnComboReset; }
        if (meter != null) meter.OnUltimateActivated -= OnUltimate;
        if (level != null) level.OnLevelCompleted -= OnLevelCompleted;
    }

    // ---------------------------------------------------------------- events

    private void OnHit(HitEvent hit, HitJudgement judgement)
    {
        Advance(FirstSpark, 1f);
        if (judgement == HitJudgement.Perfect) Add(Pinpoint, 1f);          // total across levels
        elementMask |= 1 << (int)hit.Element;
        Advance(Elementalist, PopCount(elementMask & 15));                 // best number of different elements in one combo
    }

    private void OnComboChanged(int combo) { if (combo > 0) Advance(OnFire, combo); }

    private void OnComboReset(int length) { elementMask = 0; }

    private void OnUltimate(ElementType element) { Advance(Finisher, 1f); }

    private void OnLevelCompleted(ComboLevelStats s)
    {
        ComboAchievementData a = Find(TrialMaster);
        if (a == null || a.unlocked || s == null || s.levelIndex < 1) return;
        a.mask |= 1 << (s.levelIndex - 1);
        Advance(TrialMaster, PopCount(a.mask));
    }

    // ---------------------------------------------------------------- progress

    private static int PopCount(int v) { int n = 0; while (v != 0) { n += v & 1; v >>= 1; } return n; }

    private static ComboAchievementData Find(string id)
    {
        foreach (ComboAchievementData a in ComboSession.Achievements) if (a.id == id) return a;
        return null;
    }

    private static void Add(string id, float delta)
    {
        ComboAchievementData a = Find(id);
        if (a != null && !a.unlocked) Advance(id, a.progress + delta);
    }

    /// <summary>Sets progress to the larger of the current and the given value; unlocks at the goal.</summary>
    private static void Advance(string id, float value)
    {
        ComboAchievementData a = Find(id);
        if (a == null || a.unlocked) return;
        a.progress = Mathf.Min(a.goal, Mathf.Max(a.progress, value));
        if (a.progress < a.goal) return;
        a.unlocked = true;
        a.unlockSessionTime = Time.realtimeSinceStartup;
        ComboLevelController lc = ComboLevelController.Instance;
        a.unlockLevel = lc != null ? lc.Def.levelIndex : 0;
        a.unlockLevelName = ComboSession.LevelNameOf(a.unlockLevel);
        ComboSession.RaiseAchievementUnlocked(a);
    }

    /// <summary>F7: both lists to the Console.</summary>
    public static void Dump()
    {
        var sb = new StringBuilder("[ComboAchievements] ACHIEVEMENTS " + ComboSession.AchievementsUnlocked + "/" + ComboSession.Achievements.Length + "\n");
        foreach (ComboAchievementData a in ComboSession.Achievements)
            sb.Append(a.unlocked ? "  [x] " : "  [ ] ").Append(a.title).Append(" - ").Append(a.ProgressText)
              .Append(a.unlocked ? "  (unlocked in level " + a.unlockLevel + " " + a.unlockLevelName + " at " + a.unlockSessionTime.ToString("0.0") + " s)" : "").Append('\n');
        sb.Append("HIGHLIGHTS " + ComboSession.Highlights.Count + " (newest 30, oldest first)\n");
        foreach (ComboHighlightData h in ComboSession.Highlights)
            sb.Append("  ").Append(h.title).Append(" | ").Append(h.detail).Append(" | L").Append(h.level).Append(' ').Append(h.levelName)
              .Append(" | active ").Append(h.activeSeconds.ToString("0.0")).Append(" s | combo ").Append(h.comboLength)
              .Append(string.IsNullOrEmpty(h.element) ? "" : " | " + h.element)
              .Append(string.IsNullOrEmpty(h.judgement) ? "" : " | " + h.judgement)
              .Append(string.IsNullOrEmpty(h.sequence) ? "" : " | seq " + h.sequence).Append('\n');
        Debug.Log(sb.ToString());
    }
}

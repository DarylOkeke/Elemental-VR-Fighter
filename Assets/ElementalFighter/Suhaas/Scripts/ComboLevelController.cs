using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>One level of the course (plain serializable data, lives on the ComboLevelController).</summary>
[Serializable]
public class ComboLevelDef
{
    [Range(1, 3)] public int levelIndex = 1;
    public string levelName = "Embers";
    public string subtitle = "";
    [Tooltip("Mastery thresholds that must be cleared in total to finish this level (2, 4, 5).")]
    public int goalClearedCount = 2;
    [Tooltip("Level 3: sequences that must be completed in this level.")]
    public int requireSequences;
    [Tooltip("Scene asset path of the next level (empty on the last level).")]
    public string nextScenePath = "";
}

/// <summary>
/// Level logic for the three course scenes (object "Level"): silent start from the session carry-over, intro and
/// "LEVEL COMPLETE" banners, completion check, door, debug key J and Home (whole course back to level 1).
/// A scene without this component (ComboTest) behaves exactly as before.
/// </summary>
[DisallowMultipleComponent]
public class ComboLevelController : MonoBehaviour
{
    public static ComboLevelController Instance { get; private set; }

    [SerializeField] private ComboLevelDef def = new ComboLevelDef();
    [SerializeField] private ComboDoor door;
    [Tooltip("Chart to load at start (-1 = leave the runner's default).")]
    [SerializeField] private int chartIndex = -1;
    [SerializeField] private bool luresEnabled = true;
    [Tooltip("Banner position relative to the player rig (same place as the reveal card).")]
    [SerializeField] private Vector3 bannerLocalPosition = new Vector3(0f, 1.9f, 2f);
    [SerializeField, Min(0.5f)] private float introSeconds = 3f;
    [SerializeField, Min(0.5f)] private float completeSeconds = 2.5f;
    [SerializeField, Min(0.05f)] private float bannerFadeSeconds = 0.4f;

    public ComboLevelDef Def { get { return def; } }
    public bool IsComplete { get; private set; }
    public ComboLevelStats Stats { get; private set; }
    public event Action<ComboLevelStats> OnLevelCompleted;

    /// <summary>"LEVEL 1/3 EMBERS" (HUD header).</summary>
    public string HeaderText { get { return "LEVEL " + def.levelIndex + "/" + ComboSession.LevelCount + " " + def.levelName.ToUpperInvariant(); } }
    /// <summary>"Level 2/3 - Tides" (pause-menu footer).</summary>
    public string FooterText { get { return "Level " + def.levelIndex + "/" + ComboSession.LevelCount + " - " + def.levelName; } }
    public int GoalsTotal { get { return def.goalClearedCount + (def.requireSequences > 0 ? 1 : 0); } }
    public int GoalsDone
    {
        get
        {
            int d = progression != null ? Mathf.Min(progression.ClearedCount, def.goalClearedCount) : 0;
            if (def.requireSequences > 0 && SequencesDone) d++;
            return d;
        }
    }
    private bool SequencesDone { get { return sequencesCompleted >= def.requireSequences || forced; } }

    private ComboTracker tracker;
    private ComboResources resources;
    private ComboProgression progression;
    private ComboSequenceRunner runner;
    private ComboLureSpawner lures;
    private InputAction jKey, homeKey;
    private float startTime;
    private int sequencesCompleted;
    private bool forced, courseDone;

    // banner card
    private GameObject card;
    private CanvasGroup cardGroup;
    private Text cardTitle, cardBody;
    private float cardStart, cardSeconds;     // cardSeconds <= 0: stays until replaced
    private bool cardWanted;

    private void Awake() { Instance = this; }

    private void Start()
    {
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            resources = tracker.GetComponent<ComboResources>();
            runner = tracker.GetComponent<ComboSequenceRunner>();
        }
        progression = FindAnyObjectByType<ComboProgression>();
        lures = FindAnyObjectByType<ComboLureSpawner>();
        if (door == null) door = FindAnyObjectByType<ComboDoor>();

        ComboSession.Enter(def.levelIndex);
        ComboLevelLoader.NotifyLoaded();
        if (progression != null) progression.StartFromCleared(ComboSession.ClearedCount);
        if (runner != null)
        {
            if (chartIndex >= 0) runner.LoadChart(chartIndex);
            runner.OnSequenceCompleted += HandleSequence;
        }
        if (lures != null) lures.enabled = luresEnabled;
        startTime = ComboPause.UnscaledNow;

        if (door != null)
        {
            door.SetLocked();
            door.Used += HandleDoorUsed;
            door.LockedTouched += HandleLockedTouched;
            door.KeyAllowed = () => progression == null || progression.Stage == ProgressionStage.Idle;
        }

        ShowCard("LEVEL " + def.levelIndex + " - " + def.levelName.ToUpperInvariant(), IntroBody(), introSeconds);
        ComboFade.FadeIn(ComboLevelLoader.FadeSeconds);
    }

    private void OnEnable()
    {
        jKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/j");
        jKey.performed += c => { if (!ComboPause.IsPaused && !ComboLevelLoader.Loading) DebugCompleteLevel(); };
        jKey.Enable();
        homeKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/home");
        homeKey.performed += c => { if (!ComboPause.IsPaused) ResetCourse(); };
        homeKey.Enable();
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { jKey, homeKey }) if (a != null) { a.Disable(); a.Dispose(); }
        jKey = homeKey = null;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (runner != null) runner.OnSequenceCompleted -= HandleSequence;
        if (door != null) { door.Used -= HandleDoorUsed; door.LockedTouched -= HandleLockedTouched; }
    }

    private void HandleSequence(ChartSequence s) { sequencesCompleted++; }

    private string IntroBody()
    {
        string goals = "Goal: clear " + def.goalClearedCount + " mastery goals";
        if (def.requireSequences > 0) goals += "\nGoal: complete " + def.requireSequences + " sequence" + (def.requireSequences > 1 ? "s" : "");
        return def.subtitle + "\n" + goals;
    }

    // ---------------------------------------------------------------- completion

    private void Update()
    {
        UpdateCard();
        if (ComboPause.IsPaused || IsComplete || progression == null) return;
        if (progression.ClearedCount >= def.goalClearedCount && progression.Stage == ProgressionStage.Idle && SequencesDone)
            Complete();
    }

    private void Complete()
    {
        IsComplete = true;
        Stats = BuildStats();
        ComboSession.StoreLevelStats(Stats);
        if (OnLevelCompleted != null) OnLevelCompleted(Stats);
        ShowCard("LEVEL COMPLETE", def.levelName + " cleared\nThe door is open", completeSeconds);
        if (door != null) door.SetOpen(def.levelIndex >= ComboSession.LevelCount ? "FINISH" : "NEXT LEVEL");
    }

    private ComboLevelStats BuildStats()
    {
        var s = new ComboLevelStats { levelIndex = def.levelIndex, timeSeconds = ComboPause.UnscaledNow - startTime, sequencesCompleted = sequencesCompleted };
        if (resources != null)
        {
            s.score = resources.Get(ResourceId.Score);
            s.hits = Mathf.RoundToInt(resources.Get(ResourceId.HitsLanded));
            s.perfectHits = Mathf.RoundToInt(resources.Get(ResourceId.PerfectHits));
            s.maxCombo = Mathf.RoundToInt(resources.Get(ResourceId.MaxCombo));
            s.ultimatesUsed = Mathf.RoundToInt(resources.Get(ResourceId.UltimatesUsed));
            s.meterLeftPercent = resources.Get(ResourceId.UltimateMeter);
        }
        if (lures != null) { s.luresTaken = lures.TakenCount; s.luresAvoided = lures.AvoidedCount; }
        return s;
    }

    /// <summary>Debug (J): clears the remaining thresholds (skipping reveals and sandboxes) so the level completes at once.</summary>
    public void DebugCompleteLevel()
    {
        if (IsComplete || progression == null) return;
        forced = true;
        for (int i = 0; i < 40; i++)
        {
            if (progression.ClearedCount >= def.goalClearedCount && progression.Stage == ProgressionStage.Idle) break;
            progression.DebugClearNext();
        }
    }

    // ---------------------------------------------------------------- door

    private void HandleLockedTouched()
    {
        if (progression == null) return;
        int left = Mathf.Max(0, def.goalClearedCount - progression.ClearedCount);
        string msg = left > 0 ? "Clear " + left + " more mastery goal" + (left > 1 ? "s" : "") + " to open the door" : "Finish the reveal / sandbox to open the door";
        if (left == 0 && def.requireSequences > 0 && !SequencesDone) msg = "Complete " + def.requireSequences + " sequence to open the door";
        else if (left > 0 && def.requireSequences > 0 && !SequencesDone) msg += " and complete a sequence";
        progression.NotifyLockedMessage(msg);
    }

    private void HandleDoorUsed()
    {
        if (!IsComplete || ComboLevelLoader.Loading) return;
        if (courseDone) { ResetCourse(); return; }   // "Play again"
        if (def.levelIndex < ComboSession.LevelCount)
        {
            ComboLevelLoader.Load(def.levelIndex + 1, string.IsNullOrEmpty(def.nextScenePath) ? null : def.nextScenePath);
            return;
        }
        // last level: placeholder end screen (the score screen comes in part 6B)
        courseDone = true;
        ComboSession.CourseComplete = true;
        ShowCard("COURSE COMPLETE", "All three levels cleared\nUse the door to play again", 0f);
        if (door != null) door.SetOpenSign("PLAY AGAIN");
    }

    /// <summary>Pause-menu Restart: the current level again from its starting state (settings are kept).</summary>
    public void RestartLevel()
    {
        ComboLevelLoader.Load(def.levelIndex, gameObject.scene.path);
    }

    /// <summary>Home: the whole course from scratch.</summary>
    public void ResetCourse() { ComboLevelLoader.LoadCourseStart(); }

    // ---------------------------------------------------------------- banner card (same place and size as the reveal card)

    private void ShowCard(string title, string body, float seconds)
    {
        if (card == null) BuildCard();
        cardTitle.text = title;
        cardBody.text = body;
        cardStart = ComboPause.UnscaledNow;
        cardSeconds = seconds;
        cardWanted = true;
    }

    private void UpdateCard()
    {
        if (card == null) return;
        bool idle = progression == null || progression.Stage == ProgressionStage.Idle;   // the reveal / sandbox cards use the same place
        float age = ComboPause.UnscaledNow - cardStart;
        float alpha = 1f;
        if (cardSeconds > 0f)
        {
            if (age >= cardSeconds) cardWanted = false;
            alpha = Mathf.Clamp01((cardSeconds - age) / bannerFadeSeconds);
        }
        bool show = cardWanted && idle;
        if (card.activeSelf != show) card.SetActive(show);
        if (show) cardGroup.alpha = alpha;
    }

    private void BuildCard()
    {
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        card = new GameObject("LevelCard", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        card.transform.SetParent(parent, false);
        card.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        card.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        cardGroup = card.GetComponent<CanvasGroup>();
        cardGroup.interactable = false; cardGroup.blocksRaycasts = false;
        var rt = (RectTransform)card.transform;
        rt.sizeDelta = new Vector2(1100f, 420f);
        rt.localScale = Vector3.one * 0.001f;   // 1.1 m x 0.42 m, like the reveal card
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = bannerLocalPosition;
        rt.localRotation = Quaternion.identity;
        MakeImage("Border", rt, 0, 0, 1100, 420, new Color(0.35f, 0.9f, 1f, 0.95f));
        MakeImage("Background", rt, 6, 6, 1088, 408, new Color(0.03f, 0.04f, 0.09f, 0.96f));
        cardTitle = MakeText("Title", rt, 30, 30, 1040, 90, 70, new Color(0.35f, 0.9f, 1f), font, true);
        cardBody = MakeText("Body", rt, 60, 140, 980, 240, 40, Color.white, font, false);
        ComboHeightAdjust.Follow(rt);
        card.SetActive(false);
    }

    private static RectTransform MakeImage(string name, Transform parent, float x, float y, float w, float h, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var img = go.AddComponent<Image>();
        img.color = c; img.raycastTarget = false;
        return r;
    }

    private static Text MakeText(string name, Transform parent, float x, float y, float w, float h, int size, Color c, Font font, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var t = go.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = TextAnchor.UpperCenter; t.color = c;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }
}

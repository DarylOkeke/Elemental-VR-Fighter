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
/// Level logic for the three course scenes (object "Level"): silent start from the session carry-over, the level intro card
/// (stays until Enter / right B, holds the game while open), the "LEVEL COMPLETE" banner, completion check, bonus objectives
/// and rank, the score screen, the door, debug key J and Home (whole course back to level 1). A scene without this
/// component (ComboTest) behaves exactly as before.
/// </summary>
[DisallowMultipleComponent]
public class ComboLevelController : MonoBehaviour
{
    public static ComboLevelController Instance { get; private set; }

    /// <summary>Card position relative to the player rig and its size in pixels (0.001 scale); also read by the layout audit.</summary>
    public static readonly Vector3 CardLocalPosition = new Vector3(0f, 1.92f, 2f);
    public static readonly Vector2 CardPixels = new Vector2(1100f, 470f);
    public const float CardScale = 0.001f;

    [SerializeField] private ComboLevelDef def = new ComboLevelDef();
    [SerializeField] private ComboDoor door;
    [Tooltip("Four bonus objectives (25 points each), separate from the mastery goals. Empty = the defaults of this level.")]
    [SerializeField] private ComboObjective[] objectives;
    [Tooltip("Chart to load at start (-1 = leave the runner's default).")]
    [SerializeField] private int chartIndex = -1;
    [SerializeField] private bool luresEnabled = true;
    [Tooltip("Failsafe: the intro card closes by itself after this many seconds (menu time not counted).")]
    [SerializeField, Min(5f)] private float introFailsafeSeconds = 20f;
    [SerializeField, Min(0.5f)] private float completeSeconds = 2.5f;
    [SerializeField, Min(0.05f)] private float bannerFadeSeconds = 0.4f;

    public ComboLevelDef Def { get { return def; } }
    public bool IsComplete { get; private set; }
    public bool ScoreScreenClosed { get; private set; }
    public ComboLevelStats Stats { get; private set; }
    /// <summary>True while the intro card (or the re-opened goals card) is open; the game is held meanwhile.</summary>
    public bool IntroOpen { get; private set; }
    /// <summary>Active play time so far (no pauses, intro card, reveals or sandboxes; frozen at completion).</summary>
    public float ActiveSeconds { get { return activeSeconds; } }
    /// <summary>True while the intro / goals / LEVEL COMPLETE card is on screen.</summary>
    public bool CardVisible { get { return card != null && card.activeSelf; } }
    /// <summary>Raised at completion (stats include objectives and rank; the liquidation bonus is added when the score screen opens).</summary>
    public event Action<ComboLevelStats> OnLevelCompleted;
    /// <summary>Raised when the player dismisses the score screen (the door opens right after).</summary>
    public event Action<ComboLevelStats> OnScoreScreenClosed;

    public ComboObjective[] Objectives
    {
        get { return objectives != null && objectives.Length > 0 ? objectives : ComboObjective.Defaults(def.levelIndex); }
    }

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
    private ComboScoreScreen scoreScreen;
    private InputAction jKey, homeKey, skipKey;
    private float startTime, activeSeconds;
    private int sequencesCompleted;
    private bool forced, scorePending, waitingForScreen;
    private float completedAt;

    // card (intro / goals / level complete)
    private GameObject card;
    private CanvasGroup cardGroup;
    private Text cardTitle, cardSubtitle, cardGoals, cardHeader, cardHint;
    private readonly Text[] cardObjectives = new Text[4];
    private RectTransform cardBarFill;
    private GameObject introParts;                 // goals, bonus objectives, hint, bar (hidden on the LEVEL COMPLETE banner)
    private float cardStart, cardSeconds;          // timed banner: cardSeconds > 0
    private bool cardWanted, completeBannerShown;
    private float introRemaining;
    private bool introFirst;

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
        scoreScreen = ComboScoreScreen.Ensure();
        scoreScreen.Closed += HandleScoreClosed;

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

        if (ComboStartCard.Claim()) introDeferred = true;   // the "Welcome back" card comes first
        else OpenIntro(true);
        ComboFade.FadeIn(ComboLevelLoader.FadeSeconds);
    }

    private void OnEnable()
    {
        ComboAccessibility.Changed += OnAccessibilityChanged;
        jKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/j");
        jKey.performed += c => { if (!ComboPause.IsPaused && !ComboLevelLoader.Loading && !ComboScoreScreen.IsOpen) DebugCompleteLevel(); };
        jKey.Enable();
        homeKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/home");
        homeKey.performed += c => { if (!ComboPause.MenuOpen) ResetCourse(); };
        homeKey.Enable();
        // Enter / right B: close the intro card, skip the LEVEL COMPLETE banner
        skipKey = new InputAction(type: InputActionType.Button);
        skipKey.AddBinding("<Keyboard>/enter");
        skipKey.AddBinding("<Keyboard>/numpadEnter");
        skipKey.AddBinding("<XRController>{RightHand}/secondaryButton");
        skipKey.performed += OnSkipKey;
        skipKey.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        foreach (InputAction a in new[] { jKey, homeKey, skipKey }) if (a != null) { a.Disable(); a.Dispose(); }
        jKey = homeKey = skipKey = null;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (IntroOpen) { IntroOpen = false; ComboPause.SetHold(false); }   // never leave the game held
        if (runner != null) runner.OnSequenceCompleted -= HandleSequence;
        if (scoreScreen != null) scoreScreen.Closed -= HandleScoreClosed;
        if (door != null) { door.Used -= HandleDoorUsed; door.LockedTouched -= HandleLockedTouched; }
    }

    private void HandleSequence(ChartSequence s) { sequencesCompleted++; }

    private void OnSkipKey(InputAction.CallbackContext c)
    {
        if (ComboPause.MenuOpen || ComboLevelLoader.Loading) return;
        if (IntroOpen) { CloseIntro(); return; }
        if (completeBannerShown && cardWanted) { cardWanted = false; completedAt = float.NegativeInfinity; }   // skip the banner, the score screen follows at once
    }

    // ---------------------------------------------------------------- intro card

    private string GoalsLine()
    {
        string g = ComboText.F("level.goals", def.goalClearedCount);
        if (def.requireSequences > 0) g += ComboText.F("level.goalsSeq", def.requireSequences, def.requireSequences > 1 ? "s" : "");
        return g;
    }

    /// <summary>The intro card can be (re)opened when nothing else uses its place.</summary>
    public bool CanShowGoals(out string reason)
    {
        reason = "";
        if (IntroOpen) return true;
        if (ComboScoreScreen.IsOpen || scorePending || (waitingForScreen && !ScoreScreenClosed)) { reason = "Not while the score screen is coming"; return false; }
        if (progression != null && progression.Stage != ProgressionStage.Idle) { reason = "Finish the reveal / sandbox first"; return false; }
        return true;
    }

    /// <summary>Pause menu "Show level goals": the same card again, without touching the timers (the game is held while it is open).</summary>
    public void ShowGoals() { if (CanShowGoals(out string r)) OpenIntro(false); }

    private void OpenIntro(bool first)
    {
        if (card == null) BuildCard();
        FillIntro();
        introParts.SetActive(true);
        cardSeconds = 0f;
        completeBannerShown = false;
        cardWanted = true;
        introRemaining = introFailsafeSeconds;
        introFirst = first;
        IntroOpen = true;
        ComboPause.SetHold(true);
        cardGroup.alpha = 1f;
        card.SetActive(true);
    }

    private void FillIntro()
    {
        cardTitle.text = "LEVEL " + def.levelIndex + " - " + def.levelName.ToUpperInvariant();
        cardSubtitle.text = ComboText.Subtitle(def.subtitle);
        cardGoals.text = GoalsLine();
        ComboObjective[] o = Objectives;
        cardHeader.text = ComboText.F("level.header", o.Length > 0 ? o[0].points : 25);
        for (int i = 0; i < cardObjectives.Length; i++) cardObjectives[i].text = i < o.Length ? "- " + ComboText.Auto(o[i].label) : "";
    }

    private void OnAccessibilityChanged()
    {
        if (card == null) return;
        if (IntroOpen) FillIntro();
        else if (completeBannerShown) { cardTitle.text = ComboText.T("level.complete", "LEVEL COMPLETE"); cardSubtitle.text = ComboText.Simple ? def.levelName + " done" : def.levelName + " cleared"; }
    }

    private void CloseIntro()
    {
        IntroOpen = false;
        cardWanted = false;
        ComboPause.SetHold(false);
        if (card != null) card.SetActive(false);
    }

    private void UpdateIntro()
    {
        if (!IntroOpen) return;
        card.SetActive(true);
        if (ComboPause.MenuOpen) return;                          // reading in the pause menu does not use up the failsafe
        introRemaining -= Time.unscaledDeltaTime;
        cardHint.text = introFirst ? ComboHints.StartHint : ComboHints.CloseHint;
        cardBarFill.anchorMax = new Vector2(Mathf.Clamp01(introRemaining / introFailsafeSeconds), 1f);
        if (introRemaining <= 0f) CloseIntro();
    }

    // ---------------------------------------------------------------- completion

    private bool introDeferred;

    private void Update()
    {
        if (introDeferred && !ComboStartCard.IsOpen && !ComboStartCard.Waiting) { introDeferred = false; OpenIntro(true); }
        UpdateIntro();
        UpdateCard();
        if (IntroOpen || ComboPause.IsPaused) return;
        // active play time: no pauses, no intro card, no reveal cards, no sandboxes
        if (!IsComplete && (progression == null || progression.Stage == ProgressionStage.Idle)) activeSeconds += Time.deltaTime;
        if (IsComplete)
        {
            // score screen after the LEVEL COMPLETE banner (or Enter), once nothing else is on screen
            if (scorePending && ComboPause.UnscaledNow - completedAt >= completeSeconds + 0.2f &&
                (progression == null || progression.Stage == ProgressionStage.Idle)) OpenScoreScreen();
            return;
        }
        if (progression == null) return;
        if (progression.ClearedCount >= def.goalClearedCount && progression.Stage == ProgressionStage.Idle && SequencesDone)
            Complete();
    }

    private void Complete()
    {
        IsComplete = true;
        Stats = BuildStats();
        ComboSession.StoreLevelStats(Stats);
        if (OnLevelCompleted != null) OnLevelCompleted(Stats);
        ShowBanner(ComboText.T("level.complete", "LEVEL COMPLETE"), ComboText.Simple ? def.levelName + " done" : def.levelName + " cleared", completeSeconds);
        completedAt = ComboPause.UnscaledNow;
        scorePending = true;
    }

    private ComboLevelStats BuildStats()
    {
        var s = new ComboLevelStats
        {
            levelIndex = def.levelIndex, timeSeconds = ComboPause.UnscaledNow - startTime, activeSeconds = activeSeconds,
            sequencesCompleted = sequencesCompleted, allFourSeen = progression != null && progression.AllFourSeen
        };
        if (resources != null)
        {
            s.score = resources.Get(ResourceId.Score);
            s.hits = Mathf.RoundToInt(resources.Get(ResourceId.HitsLanded));
            s.perfectHits = Mathf.RoundToInt(resources.Get(ResourceId.PerfectHits));
            s.maxCombo = Mathf.RoundToInt(resources.Get(ResourceId.MaxCombo));
            s.ultimatesUsed = Mathf.RoundToInt(resources.Get(ResourceId.UltimatesUsed));
            ReadLeftovers(s);
        }
        if (lures != null) { s.luresTaken = lures.TakenCount; s.luresAvoided = lures.AvoidedCount; }

        // bonus objectives, rank
        ComboObjective[] defs = Objectives;
        s.objectives = new ObjectiveResult[defs.Length];
        int pts = 0;
        for (int i = 0; i < defs.Length; i++) { s.objectives[i] = defs[i].Evaluate(s); pts += s.objectives[i].points; }
        s.objectivePoints = pts;
        s.scoreFactor = ComboRank.ScoreFactor(s.score);
        s.rankPoints = ComboRank.RankPoints(pts, s.score);
        s.rank = ComboRank.FromPoints(s.rankPoints);
        s.liquidationBonus = ComboLiquidation.Total(s);
        return s;
    }

    private void ReadLeftovers(ComboLevelStats s)
    {
        s.meterLeftPercent = resources.Get(ResourceId.UltimateMeter);
        s.chargesLeft = new[]
        {
            resources.Get(ResourceId.FireCharge), resources.Get(ResourceId.WaterCharge),
            resources.Get(ResourceId.EarthCharge), resources.Get(ResourceId.AirCharge)
        };
    }

    private void OpenScoreScreen()
    {
        scorePending = false;
        waitingForScreen = true;
        cardWanted = false;
        if (resources != null)
        {
            ReadLeftovers(Stats);                                  // what the bars show now is what gets liquidated
            Stats.liquidationBonus = ComboLiquidation.Total(Stats);
        }
        ComboSession.StoreLevelStats(Stats);
        ComboSession.RecordLevel(Stats);
        scoreScreen.ShowLevel(Stats, ComboSession.BestRank(def.levelIndex), def.levelIndex >= ComboSession.LevelCount);
    }

    private void HandleScoreClosed()
    {
        if (!waitingForScreen || ScoreScreenClosed || Stats == null) return;   // also fires for F5 previews: ignored
        ScoreScreenClosed = true;
        ComboSave.RequestSave("level");
        if (OnScoreScreenClosed != null) OnScoreScreenClosed(Stats);
        if (door != null) door.SetOpen(def.levelIndex >= ComboSession.LevelCount ? "PLAY AGAIN" : "NEXT LEVEL");
        // lobby practice run: the end of the course is the "Practice again / Back to lobby" choice
        if (PracticeSession.FromLobby && def.levelIndex >= ComboSession.LevelCount) PracticeEndChoice.Show();
    }

    /// <summary>Debug (J): clears the remaining thresholds (skipping reveals and sandboxes); the score screen follows as usual.</summary>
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
        if (IsComplete && !ScoreScreenClosed) { progression.NotifyLockedMessage(ComboText.Simple ? "Finish the score screen first" : "Finish the score screen to open the door"); return; }
        int left = Mathf.Max(0, def.goalClearedCount - progression.ClearedCount);
        string msg = left > 0 ? ComboText.F("door.lockedHud", left, left > 1 ? "s" : "") : ComboText.T("door.finish");
        if (left == 0 && def.requireSequences > 0 && !SequencesDone) msg = ComboText.Simple ? ComboText.T("door.lockedSeq") : "Complete " + def.requireSequences + " sequence to open the door";
        else if (left > 0 && def.requireSequences > 0 && !SequencesDone) msg += ComboText.Simple ? " and finish a sequence" : " and complete a sequence";
        progression.NotifyLockedMessage(msg);
    }

    private void HandleDoorUsed()
    {
        if (!IsComplete || !ScoreScreenClosed || ComboLevelLoader.Loading) return;
        if (def.levelIndex < ComboSession.LevelCount)
            ComboLevelLoader.Load(def.levelIndex + 1, string.IsNullOrEmpty(def.nextScenePath) ? null : def.nextScenePath);
        else
        {
            ComboSession.CourseComplete = true;
            if (PracticeSession.FromLobby) PracticeEndChoice.Show();   // lobby practice run: choice instead of the automatic restart
            else ResetCourse();   // last level: "Play again"
        }
    }

    /// <summary>
    /// Pause menu "Skip Level" (lobby practice run): goes on to the next level without finishing this one. Nothing is recorded for the
    /// skipped level (no stats, score, rank or achievement); the loader prepares the next level's normal carry-over. After level 3 the
    /// end-of-course choice opens instead. Not the pause menu's "Next Chart" (which changes the sequence chart).
    /// </summary>
    public void SkipLevel()
    {
        if (ComboLevelLoader.Loading || ComboScoreScreen.IsOpen) return;
        if (def.levelIndex < ComboSession.LevelCount)
            ComboLevelLoader.Load(def.levelIndex + 1, string.IsNullOrEmpty(def.nextScenePath) ? null : def.nextScenePath);
        else PracticeEndChoice.Show();
    }

    /// <summary>Pause-menu Restart: the current level again from its starting state (settings are kept).</summary>
    public void RestartLevel()
    {
        ComboLevelLoader.Load(def.levelIndex, gameObject.scene.path);
    }

    /// <summary>Home: the whole course from scratch.</summary>
    public void ResetCourse() { ComboLevelLoader.LoadCourseStart(); }

    // ---------------------------------------------------------------- LEVEL COMPLETE banner (same card, timed, skipped by Enter)

    private void ShowBanner(string title, string body, float seconds)
    {
        if (card == null) BuildCard();
        introParts.SetActive(false);
        cardTitle.text = title;
        cardSubtitle.text = body;
        cardStart = ComboPause.UnscaledNow;
        cardSeconds = seconds;
        cardWanted = true;
        completeBannerShown = true;
    }

    private void UpdateCard()
    {
        if (card == null || IntroOpen) return;
        bool idle = (progression == null || progression.Stage == ProgressionStage.Idle) && !ComboScoreScreen.IsOpen;   // reveal / sandbox / score card use the same place
        float alpha = 1f;
        if (cardSeconds > 0f)
        {
            float age = ComboPause.UnscaledNow - cardStart;
            if (age >= cardSeconds) cardWanted = false;
            alpha = Mathf.Clamp01((cardSeconds - age) / bannerFadeSeconds);
        }
        bool show = cardWanted && idle;
        if (card.activeSelf != show) card.SetActive(show);
        if (show) cardGroup.alpha = alpha;
    }

    // ---------------------------------------------------------------- card construction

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
        rt.sizeDelta = CardPixels;
        rt.localScale = Vector3.one * CardScale;   // 1.1 m x 0.47 m
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = CardLocalPosition;
        rt.localRotation = Quaternion.identity;
        Color cyan = new Color(0.35f, 0.9f, 1f);
        MakeImage("Border", rt, 0, 0, CardPixels.x, CardPixels.y, new Color(0.35f, 0.9f, 1f, 0.95f));
        MakeImage("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 0.97f));
        cardTitle = MakeText("Title", rt, 30, 14, 1040, 64, 56, TextAnchor.MiddleCenter, cyan, font, true);
        cardSubtitle = MakeText("Subtitle", rt, 30, 78, 1040, 42, 36, TextAnchor.MiddleCenter, Color.white, font, false);

        introParts = new GameObject("IntroParts", typeof(RectTransform));
        introParts.transform.SetParent(rt, false);
        var ip = (RectTransform)introParts.transform;
        ip.anchorMin = Vector2.zero; ip.anchorMax = Vector2.one; ip.offsetMin = ip.offsetMax = Vector2.zero;
        cardGoals = MakeText("Goals", ip, 30, 122, 1040, 42, 36, TextAnchor.MiddleCenter, new Color(1f, 0.82f, 0.2f), font, true);
        cardHeader = MakeText("BonusHeader", ip, 60, 170, 980, 42, 36, TextAnchor.MiddleLeft, new Color(0.7f, 0.8f, 1f), font, true);
        for (int i = 0; i < cardObjectives.Length; i++)
            cardObjectives[i] = MakeText("Bonus" + i, ip, 60, 212 + 42 * i, 980, 42, 36, TextAnchor.MiddleLeft, Color.white, font, false);
        cardHint = MakeText("Hint", ip, 30, 384, 1040, 42, 36, TextAnchor.MiddleCenter, new Color(0.7f, 0.8f, 1f), font, false);
        RectTransform back = MakeImage("TimerBack", ip, 60, 440, 980, 10, new Color(1f, 1f, 1f, 0.15f));
        cardBarFill = MakeImage("TimerFill", back, 0, 0, 980, 10, new Color(0.35f, 0.9f, 1f, 0.9f));
        cardBarFill.anchorMin = Vector2.zero; cardBarFill.anchorMax = Vector2.one;
        cardBarFill.offsetMin = cardBarFill.offsetMax = Vector2.zero;
        ComboHeightAdjust.Follow(rt);
        ComboUiKit.Finish(rt, ComboCard.Mode.Flow);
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

    private static Text MakeText(string name, Transform parent, float x, float y, float w, float h, int size, TextAnchor a, Color c, Font font, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var t = go.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = a; t.color = c;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }
}

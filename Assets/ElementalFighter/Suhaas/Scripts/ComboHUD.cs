using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>World-space combo HUD. Binds to the ComboSystem and only reads its state; no game logic.</summary>
public class ComboHUD : MonoBehaviour
{
    [Header("Source (auto-found if empty)")]
    [SerializeField] private ComboTracker tracker;

    [Header("Combo")]
    [SerializeField] private Text comboText;
    [SerializeField] private Text multiplierText;
    [SerializeField] private RectTransform windowFill;
    [SerializeField] private Text judgementText;
    [SerializeField] private Text missText;

    [Header("Ultimate / elements")]
    [SerializeField] private RectTransform ultimateFill;
    [SerializeField] private Text ultimatePercentText;
    [SerializeField] private Text ultimateReadyText;
    [SerializeField] private RectTransform[] chargeFills = new RectTransform[4]; // Fire, Water, Earth, Air

    [Header("Sequence")]
    [SerializeField] private Text chartText;
    [SerializeField] private Text sequenceNameText;
    [SerializeField] private Text[] stepTexts;
    [SerializeField] private RectTransform stepTimeFill;
    [SerializeField] private Text sequenceCompleteText;

    [Header("Sequence list (one row per sequence in the chart)")]
    [SerializeField] private Text[] listNameTexts;
    [SerializeField] private Text[] listStatusTexts;

    [Header("Progression gating (everything shows when the scene has no ComboProgression)")]
    [SerializeField] private GameObject ultimateSection;
    [SerializeField] private GameObject[] chargeSections = new GameObject[4];   // Fire (never hidden), Water, Earth, Air
    [SerializeField] private GameObject sequenceSection;

    [Header("Mastery board")]
    [SerializeField] private GameObject masteryBoard;
    [SerializeField] private Text masteryText;
    [SerializeField] private UnityEngine.UI.Image[] masteryPips;
    [SerializeField] private Text goalText;

    [Header("Sandbox banner")]
    [SerializeField] private GameObject sandboxBanner;
    [SerializeField] private UnityEngine.UI.Image sandboxBannerBg;
    [SerializeField] private Text sandboxTitleText;
    [SerializeField] private Text sandboxInstructionText;
    [SerializeField] private Text sandboxProgressText;
    [SerializeField] private RectTransform sandboxProgressFill;
    [SerializeField] private UnityEngine.UI.Image flashOverlay;
    [SerializeField] private Text lockedHintText;
    [Tooltip("Dark strip behind the locked hint; it is shown only while the hint is, and flashes on every locked press.")]
    [SerializeField] private UnityEngine.UI.Image lockedHintStrip;
    [SerializeField] private float lockedFlashSeconds = 0.15f;

    [Header("Lures (hidden when the scene has no ComboLureSpawner)")]
    [SerializeField] private Text lureText;
    [SerializeField] private Text lureCounterText;

    [Header("Score")]
    [SerializeField] private Text scoreText;

    [Header("Feel")]
    [SerializeField] private float punchDuration = 0.2f;
    [SerializeField] private float punchScale = 0.45f;
    [SerializeField] private float popupDuration = 0.6f;
    [SerializeField] private float completeFlashDuration = 1.2f;

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Grey = new Color(0.65f, 0.65f, 0.65f);
    private static readonly Color Red = new Color(1f, 0.25f, 0.25f);

    private ComboJudge judge;
    private UltimateMeter meter;
    private ComboResources resources;
    private ComboSequenceRunner runner;
    private ComboProgression progression;
    private ComboLureSpawner lureSpawner;

    [Header("Sandbox card (world space, built at runtime like the reveal card)")]
    [Tooltip("Card position relative to the player rig: centred, a little below the reveal card.")]
    [SerializeField] private Vector3 sandboxCardLocalPosition = new Vector3(0f, 1.9f, 2f);
    [SerializeField, Min(0.1f)] private float completeHoldSeconds = 1.2f;
    [SerializeField, Min(0.05f)] private float completeFadeSeconds = 0.4f;

    private GameObject sCard;
    private CanvasGroup sGroup;
    private UnityEngine.UI.Image sBorder, sBack;
    private Text sTitle, sInstruction, sProgressText, sMessage, sSkip;
    private RectTransform sFill;
    private UnityEngine.UI.Image sFillImage;

    private int lastCombo;
    private float punchT = 99f;
    private float judgeT = 99f, missT = 99f, completeT = 99f;
    private ChartSequence completedSeq;
    private readonly StringBuilder sb = new StringBuilder(64);
    private bool listDirty = true;
    private string tick = "OK";
    private float lockedFlashT = 99f;
    private CanvasGroup lockedHintGroup;

    private static readonly Color LockedStripColor = new Color(0.06f, 0.03f, 0.03f, 0.9f);
    private static readonly Color LockedFlashColor = new Color(1f, 0.3f, 0.1f, 0.95f);

    private static readonly Color Focus = new Color(0.35f, 0.9f, 1f);
    private static readonly Color Done = new Color(0.4f, 1f, 0.5f);

    private void OnEnable()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker == null) return;
        judge = tracker.GetComponent<ComboJudge>();
        meter = tracker.GetComponent<UltimateMeter>();
        resources = tracker.GetComponent<ComboResources>();
        runner = tracker.GetComponent<ComboSequenceRunner>();
        progression = FindAnyObjectByType<ComboProgression>();
        lureSpawner = FindAnyObjectByType<ComboLureSpawner>();
        ComboHeightAdjust.Follow(transform);
        SetupAccessibility();
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Include))   // runtime cards saved into a scene by accident
            if (c != null && c.gameObject != sCard && (c.name == "SandboxCard" || c.name == "MenuToast")) Destroy(c.gameObject);
        if (progression != null) { progression.OnLockedAttempt += OnLockedAttempt; progression.OnLockedMessage += OnLockedMessage; }

        tracker.OnComboChanged += OnComboChanged;
        if (judge != null) { judge.OnJudged += OnJudged; judge.OnMiss += OnMiss; }
        if (runner != null)
        {
            runner.OnSequenceCompleted += OnSequenceCompleted;
            runner.OnSequenceProgress += OnSequenceProgress;
            runner.OnSequenceFailed += OnSequenceFailed;
            runner.OnChartLoaded += OnChartLoaded;
            runner.OnFocusChanged += OnFocusChanged;
        }
        PickTickGlyph();
        listDirty = true;
        ComboScoreScreen.OnLiquidated += OnLiquidated;

        lastCombo = tracker.CurrentCombo;
        SetAlpha(judgementText, 0f); SetAlpha(missText, 0f);
        if (sequenceCompleteText != null) sequenceCompleteText.gameObject.SetActive(false);
    }

    // ---------------------------------------------------------------- accessibility (part 9)

    /// <summary>The HUD canvas grows with the text size up to this factor (the free space left of the centre cards); the rest of the size goes into the fonts.</summary>
    public const float HudMaxZoom = 1.07f;
    private ComboCard hudCard;
    private Transform strip;
    private Vector3 stripLocal0;
    private Vector2 stripBaseSize;
    private Image judgeStrip, missStrip;
    private readonly System.Collections.Generic.Dictionary<Text, string> baseLabels = new System.Collections.Generic.Dictionary<Text, string>();

    // ---------------------------------------------------------------- text layout (no two text rects overlap at any text size)

    /// <summary>Panel height (px) of the prefab; the layout below grows it.</summary>
    public const float BasePanelHeight = 900f;
    /// <summary>Height of the mastery band in the prefab (title row + goal row). The band now stacks its rows and everything below moves down by the growth.</summary>
    public const float BaseBandHeight = 70f;

    public struct HudRow { public string name; public float x, y, w, h; }

    /// <summary>
    /// The rows that are laid out by code, in panel pixels (top left origin, y down), for the font factor <paramref name="f"/>
    /// (HUD canvas zoom is capped, the rest of the text size goes into the fonts). Texts are at least 28 px at Normal and grow with f;
    /// every row is high enough for its line(s) at that font: 1.2 x font per line. Both the HUD and the layout audit use this one table.
    /// </summary>
    public sealed class HudLayout
    {
        public readonly System.Collections.Generic.List<HudRow> rows = new System.Collections.Generic.List<HudRow>();
        public float dy;            // how far everything below the band moves down
        public float height;        // panel height
        public float pipX, pipY;    // first mastery pip
        public HudRow Get(string n) { foreach (HudRow r in rows) if (r.name == n) return r; return default(HudRow); }
    }

    public static float FontFactorFor(float scale) { return scale / Mathf.Min(scale, HudMaxZoom); }

    public static HudLayout ComputeLayout(float f, bool level)
    {
        var l = new HudLayout();
        float line = 34f * f;                                  // one 28 px line (1.2 x) at the current factor
        float y = 4f;
        float a = Mathf.Ceil(36f * f);
        float masteryW = Mathf.Ceil(270f * f);                 // "MASTERY 5/5" in bold 28 px x f
        l.rows.Add(new HudRow { name = "MasteryText", x = 20f, y = y, w = masteryW, h = a });
        l.pipX = 20f + masteryW + 12f; l.pipY = y + (a - 24f) * 0.5f;
        y += a + 2f;
        if (level)
        {
            float b = Mathf.Ceil(36f * f);
            l.rows.Add(new HudRow { name = "LevelHeader", x = 20f, y = y, w = 450f, h = b });     // "LEVEL 1/3 EMBERS"
            l.rows.Add(new HudRow { name = "LevelGoals", x = 470f, y = y, w = 210f, h = b });     // "Goals 2/5"
            y += b + 2f;
        }
        float c = Mathf.Ceil(2f * line);                       // "Next goal: ..." wraps to at most two lines
        l.rows.Add(new HudRow { name = "GoalText", x = 20f, y = y, w = 660f, h = c });
        y += c + 6f;
        l.dy = Mathf.Max(0f, y - BaseBandHeight);

        // combo number: the prefab rect (70..210) touched the COMBO label (204); it ends at 204 now
        l.rows.Add(new HudRow { name = "ComboNumber", x = 20f, y = 74f + l.dy, w = 220f, h = 130f });

        // score / hits, lure line, lure counter: stacked one under the other in the (unused) sandbox banner space
        float r = Mathf.Ceil(36f * f);
        float yy = 728f + l.dy;
        l.rows.Add(new HudRow { name = "Score", x = 20f, y = yy, w = 660f, h = r }); yy += r + 4f;
        l.rows.Add(new HudRow { name = "LureLine", x = 20f, y = yy, w = 660f, h = r }); yy += r + 4f;
        l.rows.Add(new HudRow { name = "LureCounter", x = 20f, y = yy, w = 660f, h = r }); yy += r;
        l.height = Mathf.Max(BasePanelHeight + l.dy, yy + 8f);
        return l;
    }

    /// <summary>Panel growth (px) the layout adds at the current text size (the layout audit uses it in edit mode).</summary>
    public static float PanelHeightFor(bool level) { return ComputeLayout(FontFactorFor(ComboTheme.Scale), level).height; }

    private static readonly string[] ShiftSkip = { "Background", "FlashOverlay", "MasteryBoard", "LockedHintStrip", "SandboxBanner", "ComboNumber", "Score", "LureLine", "LureCounter" };
    private readonly System.Collections.Generic.Dictionary<RectTransform, Vector2> shiftBase = new System.Collections.Generic.Dictionary<RectTransform, Vector2>();
    private int layoutKey = -1;

    private static void Place(Text t, HudRow r, TextAnchor anchor, bool wrap)
    {
        if (t == null) return;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(r.x, -r.y); rt.sizeDelta = new Vector2(r.w, r.h);
        t.alignment = anchor;
        t.resizeTextForBestFit = false;                         // best fit shrank the text below 28 px
        t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
    }

    private void ApplyHudLayout()
    {
        if (hudCard == null) return;
        bool level = ComboLevelController.Instance != null && masteryBoard != null;
        float f = hudCard.FontFactor;
        int key = Mathf.RoundToInt(f * 1000f) * 4 + (level ? 1 : 0) + (levelHeaderText != null ? 2 : 0);
        if (key == layoutKey) return;
        layoutKey = key;
        HudLayout l = ComputeLayout(f, level);
        var root = (RectTransform)transform;
        root.sizeDelta = new Vector2(root.sizeDelta.x, l.height);

        foreach (Transform ch in transform)
        {
            var r = ch as RectTransform;
            if (r == null) continue;
            if (r.name == "Background" || r.name == "FlashOverlay" || r.name == "MasteryBoard") { r.sizeDelta = new Vector2(r.sizeDelta.x, l.height); continue; }
            if (System.Array.IndexOf(ShiftSkip, r.name) >= 0) continue;
            Vector2 b;
            if (!shiftBase.TryGetValue(r, out b)) { b = r.anchoredPosition; shiftBase[r] = b; }
            r.anchoredPosition = new Vector2(b.x, b.y - l.dy);
        }
        Place(masteryText, l.Get("MasteryText"), TextAnchor.MiddleLeft, false);
        Place(goalText, l.Get("GoalText"), TextAnchor.UpperLeft, true);
        Place(levelHeaderText, l.Get("LevelHeader"), TextAnchor.MiddleLeft, false);
        Place(levelGoalsText, l.Get("LevelGoals"), TextAnchor.MiddleRight, false);
        Place(comboText, l.Get("ComboNumber"), TextAnchor.MiddleCenter, false);
        Place(scoreText, l.Get("Score"), TextAnchor.MiddleLeft, false);
        Place(lureText, l.Get("LureLine"), TextAnchor.MiddleLeft, false);
        Place(lureCounterText, l.Get("LureCounter"), TextAnchor.MiddleLeft, false);
        if (masteryPips != null)
            for (int i = 0; i < masteryPips.Length; i++)
                if (masteryPips[i] != null)
                {
                    var pr = masteryPips[i].rectTransform;
                    pr.anchorMin = pr.anchorMax = new Vector2(0f, 1f); pr.pivot = new Vector2(0f, 1f);
                    pr.anchoredPosition = new Vector2(l.pipX + i * 36f, -l.pipY);
                }
    }

    private void SetupAccessibility()
    {
        if (hudCard != null) return;
        if (lockedHintStrip != null) { strip = lockedHintStrip.transform; stripLocal0 = strip.localPosition; stripBaseSize = ((RectTransform)strip).sizeDelta; }
        ComboTheme.TagTree(transform);
        ComboTheme.Tag(missText, ComboThemeRole.Warning);
        ComboTheme.Tag(lockedHintText, ComboThemeRole.Warning);
        hudCard = ComboCard.Setup((RectTransform)transform, ComboCard.Mode.Zoom, false, HudMaxZoom);
        judgeStrip = MakePopupStrip(judgementText, "JudgeStrip");
        missStrip = MakePopupStrip(missText, "MissStrip");
        if (masteryPips != null)
            foreach (Image pip in masteryPips) { ComboThemeTag t = ComboTheme.TagOf(pip); if (t != null && pip != null) t.Role = ComboThemeRole.BarTrack; }
        ApplyHudLayout();
    }

    // high contrast: judgement popups and MISS sit on a solid black strip
    private Image MakePopupStrip(Text popup, string name)
    {
        if (popup == null) return null;
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(popup.transform.parent, false);
        go.transform.SetSiblingIndex(popup.transform.GetSiblingIndex());
        var r = (RectTransform)go.transform;
        var pr = popup.rectTransform;
        r.anchorMin = pr.anchorMin; r.anchorMax = pr.anchorMax; r.pivot = pr.pivot;
        r.anchoredPosition = pr.anchoredPosition; r.sizeDelta = pr.sizeDelta;
        var img = go.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f); img.raycastTarget = false;
        return img;
    }

    private void UpdateStrips()
    {
        bool hc = ComboTheme.HighContrast;
        SetStrip(judgeStrip, judgementText, hc);
        SetStrip(missStrip, missText, hc);
        if (strip != null && hudCard != null)
        {
            float z = hudCard.CurrentZoom;
            ((RectTransform)strip).sizeDelta = stripBaseSize * hudCard.FontFactor;   // the strip grows with its (larger) text
            strip.localPosition = stripLocal0 / Mathf.Max(0.01f, z);   // keeps its place in the view while the canvas grows
            strip.position += Vector3.up * StripLift;                    // and rises a little so a bigger strip clears the targets below it
        }
    }

    /// <summary>Metres the locked hint strip rises at the current text size (also read by the layout audit).</summary>
    public static float StripLift { get { return 0.06f * (ComboTheme.Scale - 1f); } }

    // with a bigger text the strip needs the band of the stage cards: it waits while one of them is showing
    private static bool StageCardBusy(ComboProgression p)
    {
        if (ComboTheme.Scale <= 1.001f) return false;
        ComboLevelController lc = ComboLevelController.Instance;
        return (lc != null && (lc.IntroOpen || lc.CardVisible)) || (p != null && p.Stage != ProgressionStage.Idle) || ComboScoreScreen.IsOpen;
    }

    private static void SetStrip(Image strip, Text popup, bool hc)
    {
        if (strip == null || popup == null) return;
        float a = hc ? popup.color.a : 0f;
        strip.color = new Color(0f, 0f, 0f, a);
        strip.rectTransform.localScale = popup.rectTransform.localScale;
    }

    // element letters (F W E A) next to the charge bars in high contrast
    private void UpdateElementLetters()
    {
        for (int i = 0; i < 4; i++)
        {
            if (chargeSections == null || i >= chargeSections.Length || chargeSections[i] == null) continue;
            Transform lt = chargeSections[i].transform.Find("ChargeLabel_" + ComboTheme.ElementNames[i].ToUpperInvariant());
            if (lt == null) continue;
            Text t = lt.GetComponent<Text>();
            if (t == null) continue;
            string b;
            if (!baseLabels.TryGetValue(t, out b)) { b = t.text; baseLabels[t] = b; }
            string want = ComboTheme.HighContrast ? ComboTheme.ElementLetters[i] + "  " + b : b;
            if (t.text != want && (t.text == b || t.text.EndsWith(b))) t.text = want;
        }
    }

    private CanvasGroup hudGroup;

    // the score screen is modal: the HUD (and the sandbox card) are invisible while it shows and come back as they were (alpha only)
    private void HideForScoreScreen()
    {
        if (hudGroup == null) { hudGroup = GetComponent<CanvasGroup>(); if (hudGroup == null) hudGroup = gameObject.AddComponent<CanvasGroup>(); hudGroup.interactable = false; hudGroup.blocksRaycasts = false; }
        bool hide = ComboScoreScreen.IsOpen;
        hudGroup.alpha = hide ? 0f : 1f;
        if (hide && sGroup != null) sGroup.alpha = 0f;
    }

    private void LateUpdate() { ApplyHudLayout(); UpdateStrips(); HideForScoreScreen(); }

    private void OnLockedMessage() { lockedFlashT = 0f; }
    private void OnLockedAttempt(ThresholdUnlock what) { lockedFlashT = 0f; } // every locked press restarts the flash

    private void OnDisable()
    {
        if (hudGroup != null) hudGroup.alpha = 1f;
        ComboScoreScreen.OnLiquidated -= OnLiquidated;
        if (progression != null) { progression.OnLockedAttempt -= OnLockedAttempt; progression.OnLockedMessage -= OnLockedMessage; }
        if (tracker != null) tracker.OnComboChanged -= OnComboChanged;
        if (judge != null) { judge.OnJudged -= OnJudged; judge.OnMiss -= OnMiss; }
        if (runner != null)
        {
            runner.OnSequenceCompleted -= OnSequenceCompleted;
            runner.OnSequenceProgress -= OnSequenceProgress;
            runner.OnSequenceFailed -= OnSequenceFailed;
            runner.OnChartLoaded -= OnChartLoaded;
            runner.OnFocusChanged -= OnFocusChanged;
        }
    }

    private void OnSequenceProgress(ChartSequence seq, int stepIndex) { listDirty = true; }
    private void OnSequenceFailed(ChartSequence seq) { listDirty = true; }
    private void OnChartLoaded(ChartData data) { listDirty = true; completeT = 99f; }
    private void OnFocusChanged(ChartSequence seq) { listDirty = true; }

    // Prefer a real tick; fall back to a square-root sign, then plain text, depending on what the font can draw.
    private void PickTickGlyph()
    {
        Font f = listStatusTexts != null && listStatusTexts.Length > 0 && listStatusTexts[0] != null ? listStatusTexts[0].font : null;
        if (f == null) return;
        if (f.HasCharacter('✓')) tick = "✓";
        else if (f.HasCharacter('√')) tick = "√";
        else tick = "OK";
    }

    private void RefreshList()
    {
        listDirty = false;
        if (listNameTexts == null || runner == null) return;
        var states = runner.ActiveSequences;
        for (int i = 0; i < listNameTexts.Length; i++)
        {
            Text name = listNameTexts[i];
            Text status = listStatusTexts != null && i < listStatusTexts.Length ? listStatusTexts[i] : null;
            bool exists = i < states.Count;
            if (name != null) name.gameObject.SetActive(exists);
            if (status != null) status.gameObject.SetActive(exists);
            if (!exists) continue;

            ComboSequenceRunner.SequenceState st = states[i];
            int len = st.Sequence.steps.Length;
            bool focused = st.Sequence == runner.FocusSequence;
            Color c = focused ? Focus : st.Progress > 0 ? Color.white : st.Completed ? Done : Grey;
            if (name != null)
            {
                name.text = (focused ? "> " : "  ") + st.Sequence.name + " (" + len + ")";
                name.color = c;
            }
            if (status != null)
            {
                status.text = st.Progress > 0 ? st.Progress + "/" + len : st.Completed ? tick : "";
                status.color = st.Progress > 0 && !focused ? Gold : st.Progress > 0 ? Focus : Done;
            }
        }
    }

    private void OnComboChanged(int combo)
    {
        if (combo > lastCombo) punchT = 0f;
        lastCombo = combo;
    }

    private void OnJudged(HitJudgement j, int combo)
    {
        if (judgementText == null) return;
        judgementText.text = ComboText.T("judge." + j, j.ToString().ToUpper());
        judgementText.color = j == HitJudgement.Perfect ? Gold : j == HitJudgement.Good ? Color.white : Grey;
        judgeT = 0f;
    }

    private void OnMiss(MissReason r)
    {
        if (missText == null) return;
        missText.text = "MISS";
        missText.color = Red;
        missT = 0f;
    }

    private void OnSequenceCompleted(ChartSequence seq) { completedSeq = seq; completeT = 0f; }

    // ---- "LIQUIDATED" flash on the ultimate bar and the charge bars (after the score screen consumed the leftovers)
    private readonly System.Collections.Generic.List<Text> liquidTexts = new System.Collections.Generic.List<Text>();
    private float liquidT = 99f;
    private const float LiquidSeconds = 1.6f;

    private void OnLiquidated()
    {
        if (liquidTexts.Count == 0)
        {
            var bars = new System.Collections.Generic.List<RectTransform>();
            if (ultimateFill != null && ultimateFill.parent != null) bars.Add((RectTransform)ultimateFill.parent);
            if (chargeFills != null)
                foreach (RectTransform f in chargeFills) if (f != null && f.parent != null) bars.Add((RectTransform)f.parent);
            foreach (RectTransform bar in bars)
            {
                var go = new GameObject("LiquidatedFlash", typeof(RectTransform));
                go.transform.SetParent(bar, false);
                var r = (RectTransform)go.transform;
                r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                var t = go.AddComponent<Text>();
                t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter;
                t.resizeTextForBestFit = true; t.resizeTextMinSize = 8; t.resizeTextMaxSize = 22;
                t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
                t.text = "LIQUIDATED"; t.raycastTarget = false;
                liquidTexts.Add(t);
            }
        }
        liquidT = 0f;
    }

    private void UpdateLiquidated()
    {
        if (liquidTexts.Count == 0) return;
        liquidT += Time.unscaledDeltaTime;
        float a = liquidT >= LiquidSeconds ? 0f : Mathf.Clamp01((LiquidSeconds - liquidT) / 0.5f) * (0.6f + 0.4f * Mathf.Sin(liquidT * 24f));
        foreach (Text t in liquidTexts)
        {
            if (t == null) continue;
            t.color = ComboTheme.HighContrast ? new Color(1f, 0.92f, 0f, a) : new Color(1f, 0.82f, 0.2f, a);
            t.gameObject.SetActive(a > 0.01f);
        }
    }

    private void Update()
    {
        if (tracker == null) return;
        UpdateLiquidated();
        UpdateElementLetters();
        UpdateCombo();
        UpdatePopups();
        UpdateUltimate();
        UpdateSequence();
        UpdateProgression();
        UpdateLure();
        if (scoreText != null && resources != null)
            scoreText.text = "Score " + Mathf.RoundToInt(resources.Get(ResourceId.Score)) +
                             "    Hits " + Mathf.RoundToInt(resources.Get(ResourceId.HitsLanded));
    }

    private void UpdateCombo()
    {
        if (comboText != null)
        {
            comboText.text = tracker.CurrentCombo.ToString();
            punchT += Time.deltaTime;
            float k = Mathf.Clamp01(punchT / punchDuration);
            comboText.rectTransform.localScale = Vector3.one * (1f + punchScale * (1f - k) * (1f - k));
        }
        if (multiplierText != null)
            multiplierText.text = resources != null ? "x" + resources.Get(ResourceId.ComboMultiplier).ToString("F1") : "";
        SetFill(windowFill, tracker.WindowRemaining01);
    }

    private void UpdatePopups()
    {
        judgeT += Time.deltaTime; missT += Time.deltaTime;
        FadePopup(judgementText, judgeT);
        FadePopup(missText, missT);
    }

    private void FadePopup(Text t, float elapsed)
    {
        if (t == null) return;
        float a = 1f - Mathf.Clamp01(elapsed / popupDuration);
        SetAlpha(t, a);
        t.rectTransform.localScale = Vector3.one * (1f + 0.15f * a);
    }

    private void UpdateUltimate()
    {
        if (meter == null) return;
        float n = meter.Normalized;
        SetFill(ultimateFill, n);
        if (ultimatePercentText != null) ultimatePercentText.text = Mathf.FloorToInt(n * 100f) + "%";
        if (ultimateReadyText != null)
        {
            ultimateReadyText.gameObject.SetActive(meter.IsFull);
            if (meter.IsFull) ultimateReadyText.text = ComboText.F("hud.ready", ComboHints.Ultimate);
            if (meter.IsFull) SetAlpha(ultimateReadyText, 0.7f + 0.3f * Mathf.Sin(Time.time * 8f));
        }
        if (resources != null && chargeFills != null)
            for (int i = 0; i < chargeFills.Length; i++)
                SetFill(chargeFills[i], resources.Get(ResourceId.FireCharge + i) / ComboResources.MaxCharge);
    }

    private void UpdateSequence()
    {
        if (runner == null || runner.Chart == null) return;
        completeT += Time.deltaTime;
        bool flash = completeT < completeFlashDuration;

        if (chartText != null) chartText.text = runner.Chart.name + "    " + ComboText.F("hud.chartKeys", ComboHints.NextChart, ComboHints.NextSequence);
        if (listDirty) RefreshList();

        ChartSequence seq = runner.FocusSequence;
        if (sequenceNameText != null) sequenceNameText.text = seq != null ? seq.name : "-";
        bool showDone = flash && seq == completedSeq; // all steps ticked during the "complete" flash
        int progress = seq != null ? (showDone ? seq.steps.Length : runner.GetProgress(seq)) : 0;

        if (stepTexts != null)
        {
            for (int i = 0; i < stepTexts.Length; i++)
            {
                Text t = stepTexts[i];
                if (t == null) continue;
                bool exists = seq != null && i < seq.steps.Length;
                t.gameObject.SetActive(exists);
                if (!exists) continue;
                bool done = i < progress, current = i == progress;
                t.text = DescribeStep(seq.steps[i], i, done, current);
                t.color = done ? new Color(0.4f, 1f, 0.5f) : current ? Color.white : Grey;
            }
        }
        SetFill(stepTimeFill, seq != null && !showDone ? runner.GetStepTime01(seq) : 0f);

        if (sequenceCompleteText != null)
        {
            sequenceCompleteText.gameObject.SetActive(flash);
            if (flash) SetAlpha(sequenceCompleteText, 1f - Mathf.Clamp01((completeT - 0.6f) / (completeFlashDuration - 0.6f)));
        }
    }

    private void UpdateLure()
    {
        bool on = lureSpawner != null && progression != null && progression.ClearedCount > 0;
        SetActive(lureText != null ? lureText.gameObject : null, on);
        SetActive(lureCounterText != null ? lureCounterText.gameObject : null, on);
        if (!on) return;
        ComboLure l = lureSpawner.Current;
        if (lureText != null)
        {
            if (l != null && l.IsHittable)
            {
                lureText.text = ComboText.F("hud.lure", ComboLureSpawner.DisplayName(l.Type), l.TimeLeft.ToString("0.0"));
                lureText.color = Gold;
            }
            else { lureText.text = ComboText.T("hud.lureNone"); lureText.color = Grey; }
        }
        if (lureCounterText != null)
            lureCounterText.text = ComboText.F("hud.lureCount", lureSpawner.AvoidedCount, lureSpawner.TakenCount);
    }

    // Reads ComboProgression only: section visibility, mastery board, sandbox banner, flash and locked hint.
    private void UpdateProgression()
    {
        ComboProgression p = progression;
        bool gated = p != null;

        SetActive(ultimateSection, !gated || p.IsUltimateUnlocked);
        if (chargeSections != null)
            for (int i = 0; i < chargeSections.Length; i++)
                SetActive(chargeSections[i], i == 0 || !gated || p.IsElementUnlocked((ElementType)i));
        SetActive(sequenceSection, !gated || p.AreSequencesUnlocked);
        SetActive(masteryBoard, gated);

        if (!gated)
        {
            SetActive(sandboxBanner, false);
            if (sCard != null) sCard.SetActive(false);
            SetAlpha(flashOverlay, 0f);
            if (lockedHintText != null) lockedHintText.text = "";
            SetActive(lockedHintStrip != null ? lockedHintStrip.gameObject : null, false);
            return;
        }

        UpdateLevelHeader();

        // mastery board
        int total = p.ThresholdCount;
        bool all = total > 0 && p.ClearedCount >= total;
        if (masteryText != null) masteryText.text = "MASTERY " + p.ClearedCount + "/" + total;
        if (masteryPips != null)
            for (int i = 0; i < masteryPips.Length; i++)
                if (masteryPips[i] != null)
                {
                    masteryPips[i].color = i < p.ClearedCount ? Gold : new Color(0.22f, 0.26f, 0.34f, 1f);
                    ComboThemeTag pt = ComboTheme.TagOf(masteryPips[i]);
                    if (pt != null) pt.Role = i < p.ClearedCount ? ComboThemeRole.BarFill : ComboThemeRole.BarTrack;
                }
        if (goalText != null)
        {
            goalText.text = all ? ComboText.T("goal.all", "ALL MASTERY CLEARED") : "Next goal: " + p.CurrentGoalText;
            goalText.color = all ? Gold : new Color(0.7f, 0.8f, 1f);
        }

        // sandbox banner: a centred world-space card (the old banner inside the panel is hidden)
        bool inSandbox = p.Stage == ProgressionStage.Sandbox;
        bool done = p.Stage == ProgressionStage.SandboxDone;
        SetActive(sandboxBanner, false);
        UpdateSandboxCard(p, inSandbox, done, all);

        // colour flash over the whole HUD when the sandbox target state is reached
        float flash = done ? Mathf.Clamp01(1f - p.StageTime / 0.6f) : 0f;
        if (flashOverlay != null)
        {
            Color fc = Done; fc.a = 0.35f * flash;
            flashOverlay.color = fc;
        }

        // "LOCKED - <goal>" hint after trying something that is still locked
        UpdateLockedHint(p);
    }

    // Level scenes only: "LEVEL 1/3 EMBERS" and "Goals 1/2" in the free top-right corner of the mastery band (the panel does not grow).
    private Text levelHeaderText, levelGoalsText;

    private void UpdateLevelHeader()
    {
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc == null || masteryBoard == null)
        {
            if (levelHeaderText != null) levelHeaderText.gameObject.SetActive(false);
            if (levelGoalsText != null) levelGoalsText.gameObject.SetActive(false);
            return;
        }
        if (levelHeaderText == null)
        {
            levelHeaderText = MakeLevelText("LevelHeader", 2f, new Color(0.35f, 0.9f, 1f));
            levelGoalsText = MakeLevelText("LevelGoals", 20f, Gold);
            layoutKey = -1;   // the layout places them (ApplyHudLayout in LateUpdate)
        }
        levelHeaderText.gameObject.SetActive(true);
        levelGoalsText.gameObject.SetActive(true);
        if (ComboTheme.TagOf(levelHeaderText) == null) { ComboTheme.Tag(levelHeaderText, ComboThemeRole.Accent); ComboTheme.Tag(levelGoalsText, ComboThemeRole.Accent); }
        levelHeaderText.text = lc.HeaderText;
        levelGoalsText.text = "Goals " + lc.GoalsDone + "/" + lc.GoalsTotal;
        levelGoalsText.color = lc.IsComplete ? Done : Gold;
    }

    private Text MakeLevelText(string name, float y, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(masteryBoard.transform, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(470f, -y); r.sizeDelta = new Vector2(210f, 18f);
        var t = go.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = 28; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleLeft; t.color = c;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    // "[LOCKED] <goal>" on a dark strip under the combo number; the strip flashes briefly on every locked press.
    private void UpdateLockedHint(ComboProgression p)
    {
        float rem = p.LockedHintRemaining01;
        bool show = rem > 0f && !string.IsNullOrEmpty(p.LockedHint) && !StageCardBusy(p);
        GameObject strip = lockedHintStrip != null ? lockedHintStrip.gameObject : (lockedHintText != null ? lockedHintText.gameObject : null);
        SetActive(strip, show);
        if (!show) { if (lockedHintText != null) lockedHintText.text = ""; return; }

        if (lockedHintText != null)
        {
            const string prefix = "LOCKED - ";
            string goal = p.LockedHint.StartsWith(prefix) ? p.LockedHint.Substring(prefix.Length) : p.LockedHint;
            lockedHintText.text = ComboTheme.HighContrast ? "[LOCKED] " + goal : "<color=#FF4A1E>[LOCKED]</color> " + goal;
            lockedHintText.color = Color.white;
        }

        lockedFlashT += Time.deltaTime;
        if (lockedHintStrip != null)
        {
            float f = Mathf.Clamp01(1f - lockedFlashT / lockedFlashSeconds);
            lockedHintStrip.color = Color.Lerp(LockedStripColor, LockedFlashColor, f);
            if (lockedHintGroup == null) lockedHintGroup = lockedHintStrip.GetComponent<CanvasGroup>();
            if (lockedHintGroup != null) lockedHintGroup.alpha = Mathf.Clamp01(rem * 4f); // fade out over the last quarter second
        }
    }


    // ---------------------------------------------------------------- sandbox card

    private void BuildSandboxCard()
    {
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        sCard = new GameObject("SandboxCard", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        sCard.transform.SetParent(parent, false);
        sCard.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        sCard.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        sGroup = sCard.GetComponent<CanvasGroup>();
        sGroup.interactable = false; sGroup.blocksRaycasts = false;
        var rt = (RectTransform)sCard.transform;
        rt.sizeDelta = new Vector2(1000f, 340f);
        rt.localScale = Vector3.one * 0.001f;               // 1.0 m x 0.34 m
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = sandboxCardLocalPosition;
        rt.localRotation = Quaternion.identity;

        sBorder = CardImage("Border", rt, 0, 0, 1000, 340, Gold);
        sBack = CardImage("Background", rt, 6, 6, 988, 328, new Color(0.03f, 0.04f, 0.09f, 0.96f));
        sTitle = CardText("Title", rt, 20, 10, 960, 70, 54, TextAnchor.MiddleCenter, true, font);
        sInstruction = CardText("Instruction", rt, 40, 82, 920, 84, 30, TextAnchor.MiddleCenter, false, font);
        sInstruction.horizontalOverflow = HorizontalWrapMode.Wrap;
        RectTransform back = CardImage("BarBack", rt, 40, 176, 920, 16, new Color(1f, 1f, 1f, 0.15f)).rectTransform;
        sFillImage = CardImage("BarFill", back, 0, 0, 920, 16, Gold);
        sFill = sFillImage.rectTransform;
        sFill.anchorMin = Vector2.zero; sFill.anchorMax = Vector2.one; sFill.offsetMin = sFill.offsetMax = Vector2.zero;
        sProgressText = CardText("ProgressText", rt, 40, 198, 620, 34, 26, TextAnchor.MiddleLeft, false, font);
        sSkip = CardText("SkipHint", rt, 640, 198, 320, 34, 26, TextAnchor.MiddleRight, false, font);
        sSkip.text = ComboHints.SkipHint;
        ComboHeightAdjust.Follow(rt);
        sMessage = CardText("Message", rt, 40, 244, 920, 70, 34, TextAnchor.MiddleCenter, true, font);
        sMessage.horizontalOverflow = HorizontalWrapMode.Wrap;
        ComboUiKit.Finish(rt, ComboCard.Mode.Flow);
        sCard.SetActive(false);
    }

    private static UnityEngine.UI.Image CardImage(string name, Transform parent, float x, float y, float w, float h, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var img = go.AddComponent<UnityEngine.UI.Image>();
        img.color = c; img.raycastTarget = false;
        return img;
    }

    private static Text CardText(string name, Transform parent, float x, float y, float w, float h, int size, TextAnchor a, bool bold, Font font)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var t = go.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = a; t.color = Color.white;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private void UpdateSandboxCard(ComboProgression p, bool inSandbox, bool done, bool allCleared)
    {
        float alpha = inSandbox ? 1f : 0f;
        if (done) alpha = 1f - Mathf.Clamp01((p.StageTime - completeHoldSeconds) / completeFadeSeconds); // hold, then fade
        bool show = alpha > 0.001f;
        if (!show) { if (sCard != null && sCard.activeSelf) sCard.SetActive(false); return; }
        if (sCard == null) BuildSandboxCard();
        if (!sCard.activeSelf) sCard.SetActive(true);
        sGroup.alpha = alpha;

        Color accent = done ? Done : Gold;
        sBorder.color = accent;
        sFillImage.color = accent;
        sBack.color = done ? new Color(0.05f, 0.22f, 0.11f, 0.96f) : new Color(0.03f, 0.04f, 0.09f, 0.96f);
        sTitle.text = done ? ComboText.T("sandbox.complete", "COMPLETE") : "SANDBOX: " + p.SandboxTitle;
        sTitle.color = accent;
        sInstruction.text = done ? p.SandboxTitle : ComboHints.Adapt(p.SandboxInstruction);
        if (sSkip != null) sSkip.text = ComboHints.SkipHint;
        sMessage.text = p.SandboxMessage;
        sProgressText.text = done ? (allCleared ? ComboText.T("goal.all", "ALL MASTERY CLEARED") : "Next goal: " + p.CurrentGoalText) : ComboHints.Adapt(p.SandboxProgressText);
        SetFill(sFill, done ? 1f : p.SandboxProgress01);
    }

    private static void SetActive(GameObject go, bool on)
    {
        if (go != null && go.activeSelf != on) go.SetActive(on);
    }

    private string DescribeStep(ChartStep s, int i, bool done, bool current)
    {
        sb.Clear();
        sb.Append(done ? "[X] " : current ? "[>] " : "[ ] ");
        sb.Append(s.IsAnyElement ? "Any" : ElementLabelOf(s.element));
        if (s.target >= 0) sb.Append(" -> ").Append(TargetLabel(s.target));
        if (i > 0 && s.timeLimit > 0f) sb.Append("  (").Append(s.timeLimit.ToString("0.#")).Append("s)");
        return sb.ToString();
    }

    private static string ElementLabelOf(string element)
    {
        for (int i = 0; i < 4; i++) if (string.Equals(ComboTheme.ElementNames[i], element, System.StringComparison.OrdinalIgnoreCase)) return ComboTheme.ElementLabel(i);
        return element;
    }

    private string TargetLabel(int index)
    {
        if (runner.Chart.targets != null)
            foreach (ChartTarget t in runner.Chart.targets)
                if (t.index == index) return (index + 1) + ":" + t.label;
        return "T" + (index + 1);
    }

    private static void SetFill(RectTransform fill, float v)
    {
        if (fill == null) return;
        fill.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
    }

    private static void SetAlpha(Graphic g, float a)
    {
        if (g == null) return;
        Color c = g.color; c.a = a; g.color = c;
    }
}

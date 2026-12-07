using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Modal world-space score card (1.2 x 0.75 m, 2.2 m ahead, centred): objectives, the animated liquidation tally, level
/// total and the rank stamp; on the last level a course summary follows. Enter / right B first fast-forwards the animation,
/// then continues. F5 shows a preview with sample S-rank numbers (debug, never touches ComboSession).
/// </summary>
[DisallowMultipleComponent]
public class ComboScoreScreen : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    /// <summary>Raised when the leftovers were consumed (meter and charges are 0): the HUD flashes "LIQUIDATED".</summary>
    public static event Action OnLiquidated;

    /// <summary>Card centre relative to the player rig (also read by the layout audit).</summary>
    public static readonly Vector3 LocalPosition = new Vector3(0f, 1.7f, 2.2f);
    public static readonly Vector2 CardPixels = new Vector2(1200f, 750f);
    public const float CardScale = 0.001f;

    public event Action Closed;

    public static ComboScoreScreen Ensure()
    {
        ComboScoreScreen s = FindAnyObjectByType<ComboScoreScreen>();
        if (s == null) s = new GameObject("ScoreScreen").AddComponent<ComboScoreScreen>();
        return s;
    }

    // ---------------------------------------------------------------- timeline
    private const float ObjStart = 0.4f, ObjStep = 0.35f;
    private const int LiqLines = 5;

    private struct LiqLine { public string label; public int points; }

    private ComboLevelStats stats;
    private ComboLevelStats[] courseStats;
    private bool courseFollows, consume, onCoursePage;
    private int bestRank = -1;
    private readonly LiqLine[] lines = new LiqLine[LiqLines];
    private readonly float[] liqStart = new float[LiqLines], liqDur = new float[LiqLines];
    private float bonusT, totalT, stampT, endT, consumeT;
    private float elapsed, openedAt, nextTick;
    private int objShown;
    private bool consumed, stampPlayed;

    // ---------------------------------------------------------------- scene references / audio
    private ComboTracker tracker;
    private ComboResources resources;
    private UltimateMeter meter;
    private InputAction advance, previewKey;
    private AudioSource audioSource;
    private AudioClip tickClip, dingClip, buzzClip, whooshClip, fanfareS, fanfareA;

    // ---------------------------------------------------------------- UI
    private GameObject card;
    private CanvasGroup group;
    private Font font;
    private string tickGlyph = "OK", crossGlyph = "X";
    private Text title, footer;
    private GameObject levelPage, coursePage;
    private readonly Text[] objIcon = new Text[4], objLabel = new Text[4], objValue = new Text[4];
    private readonly Text[] liqLabel = new Text[LiqLines], liqPts = new Text[LiqLines];
    private Text hlLine, trophyLine, objHeaderText;
    private Text liqHeader, bonusLabel, bonusPts, objSummary, rankText, rankInfo, totalsLine, totalText;
    private RectTransform rankRect;
    private readonly Text[] cName = new Text[3], cRank = new Text[3], cTotal = new Text[3];
    private Text cTotals, cAverage, cBigRank;
    private RectTransform cBigRect;

    private void Awake()
    {
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null) { resources = tracker.GetComponent<ComboResources>(); meter = tracker.GetComponent<UltimateMeter>(); }
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false; audioSource.spatialBlend = 0f;
    }

    private void OnAccessibilityChanged()
    {
        if (!IsOpen || stats == null) return;
        BuildLines();
        if (onCoursePage) FillCourse(); else FillLevelStatic();
        Render(elapsed, true);
    }

    private void OnEnable()
    {
        ComboAccessibility.Changed += OnAccessibilityChanged;
        advance = new InputAction(type: InputActionType.Button);
        advance.AddBinding("<Keyboard>/enter");
        advance.AddBinding("<Keyboard>/numpadEnter");
        advance.AddBinding("<XRController>{RightHand}/secondaryButton");   // right B
        advance.performed += OnAdvance;
        advance.Enable();
        previewKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/f5");
        previewKey.performed += c => { if (!IsOpen && !ComboPause.IsPaused) ShowPreview(); };
        previewKey.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        foreach (InputAction a in new[] { advance, previewKey }) if (a != null) { a.Disable(); a.Dispose(); }
        advance = previewKey = null;
        if (IsOpen) { IsOpen = false; }
    }

    // ---------------------------------------------------------------- opening

    /// <summary>Real score screen of a finished level (stats must already hold objectives, rank and the liquidation bonus).</summary>
    public void ShowLevel(ComboLevelStats s, int best, bool followWithCourse)
    {
        stats = s; bestRank = best; courseFollows = followWithCourse; consume = true;
        courseStats = new[] { ComboSession.GetLevelStats(1), ComboSession.GetLevelStats(2), ComboSession.GetLevelStats(3) };
        Begin();
    }

    /// <summary>Debug (F5): sample S-rank numbers, no changes to the session or the resources.</summary>
    public void ShowPreview()
    {
        if (IsOpen) return;
        Debug.Log("[ComboScoreScreen] DEBUG PREVIEW with sample S-rank numbers (ComboSession is not changed).");
        stats = SampleStats(1, 1240f, 71f, 9, 14, 2, 62.4f, new[] { 3.5f, 2f, 4.5f, 1f });
        bestRank = ComboRank.S; courseFollows = true; consume = false;
        courseStats = new[]
        {
            stats,
            SampleStats(2, 1820f, 98f, 11, 15, 3, 40f, new[] { 2f, 4f, 3f, 2f }),
            SampleStats(3, 2310f, 120f, 12, 18, 3, 75f, new[] { 1.5f, 3f, 2.5f, 5f })
        };
        Begin();
    }

    private static ComboLevelStats SampleStats(int level, float score, float time, int perfect, int combo, int ults, float meterLeft, float[] charges)
    {
        var s = new ComboLevelStats
        {
            levelIndex = level, score = score, timeSeconds = time, activeSeconds = time, hits = 60 + level * 10, perfectHits = perfect, maxCombo = combo,
            ultimatesUsed = ults, sequencesCompleted = level == 3 ? 3 : 0, meterLeftPercent = meterLeft, chargesLeft = charges, allFourSeen = true
        };
        ComboObjective[] defs = ComboObjective.Defaults(level);
        var res = new ObjectiveResult[defs.Length];
        int pts = 0;
        for (int i = 0; i < defs.Length; i++) { res[i] = defs[i].Evaluate(s); pts += res[i].points; }
        s.objectives = res; s.objectivePoints = pts;
        s.scoreFactor = ComboRank.ScoreFactor(score);
        s.rankPoints = ComboRank.RankPoints(pts, score);
        s.rank = ComboRank.FromPoints(s.rankPoints);
        s.liquidationBonus = ComboLiquidation.Total(s);
        return s;
    }

    private void Begin()
    {
        if (card == null) BuildCard();
        onCoursePage = false;
        BuildLines();
        IsOpen = true;
        openedAt = Time.unscaledTime;
        card.SetActive(true);
        StartPage();
    }

    private void BuildLines()
    {
        lines[0] = new LiqLine { label = "Meter " + Mathf.RoundToInt(stats.meterLeftPercent) + "% x" + ComboLiquidation.MeterMultiplier, points = ComboLiquidation.MeterPoints(stats.meterLeftPercent) };
        for (int i = 0; i < 4; i++)
        {
            float c = stats.chargesLeft != null && i < stats.chargesLeft.Length ? stats.chargesLeft[i] : 0f;
            lines[i + 1] = new LiqLine { label = ComboTheme.ElementLabel(i) + " " + c.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " x" + ComboLiquidation.ChargeMultiplier, points = ComboLiquidation.ChargePoints(c) };
        }
        float t = ObjStart + 4 * ObjStep + 0.5f;
        for (int i = 0; i < LiqLines; i++)
        {
            liqStart[i] = t;
            liqDur[i] = lines[i].points == 0 ? 0.2f : 0.6f;
            t += liqDur[i] + 0.15f;
        }
        bonusT = t + 0.1f; consumeT = bonusT; totalT = bonusT + 0.6f; stampT = totalT + 0.8f; endT = stampT + 0.5f;
    }

    private void StartPage()
    {
        elapsed = 0f; nextTick = 0f; objShown = 0; consumed = false; stampPlayed = false;
        levelPage.SetActive(!onCoursePage);
        coursePage.SetActive(onCoursePage);
        if (onCoursePage)
        {
            title.text = "COURSE COMPLETE";
            FillCourse();
            consumeT = 99f; stampT = 0.4f; endT = 1.1f;
        }
        else
        {
            title.text = "LEVEL " + stats.levelIndex + " - " + LevelName(stats.levelIndex).ToUpperInvariant() + " COMPLETE";
            FillLevelStatic();
        }
        Render(0f);
    }

    private static string LevelName(int level) { return ComboSession.LevelNames[Mathf.Clamp(level, 1, ComboSession.LevelCount) - 1]; }

    // ---------------------------------------------------------------- per frame

    private void Update()
    {
        if (!IsOpen) return;
        if (card != null && group != null) group.alpha = Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.25f);
        if (ComboPause.IsPaused) return;   // the animation freezes while the pause menu is open
        elapsed += Time.unscaledDeltaTime;
        Render(elapsed);
    }

    private void OnAdvance(InputAction.CallbackContext c)
    {
        if (!IsOpen || ComboPause.IsPaused || Time.unscaledTime - openedAt < 0.3f) return;
        if (elapsed < endT)
        {
            elapsed = endT;      // first press: fast-forward to the end
            Render(elapsed, true);
            return;
        }
        if (!onCoursePage && courseFollows) { onCoursePage = true; StartPage(); return; }
        Close();
    }

    private void Close()
    {
        IsOpen = false;
        if (card != null) card.SetActive(false);
        if (Closed != null) Closed();
    }

    private void Render(float t, bool silent = false)
    {
        if (onCoursePage) { RenderCourse(t, silent); return; }
        RenderLevel(t, silent);
    }

    private void RenderLevel(float t, bool silent)
    {
        // objectives, one after another
        int n = t < ObjStart ? 0 : Mathf.Min(stats.objectives.Length, 1 + Mathf.FloorToInt((t - ObjStart) / ObjStep));
        for (int i = 0; i < 4; i++)
        {
            bool on = i < n;
            objIcon[i].gameObject.SetActive(on); objLabel[i].gameObject.SetActive(on); objValue[i].gameObject.SetActive(on);
        }
        if (n > objShown)
        {
            if (!silent) Play(stats.objectives[n - 1].passed ? dingClip : buzzClip, 0.6f, 1f);
            objShown = n;
        }
        bool objDone = n >= stats.objectives.Length && stats.objectives.Length > 0;
        objSummary.gameObject.SetActive(objDone);
        hlLine.gameObject.SetActive(objDone);
        trophyLine.gameObject.SetActive(objDone && trophyLine.text.Length > 0);

        // liquidation lines
        bool counting = false;
        float progress = 0f;
        liqHeader.gameObject.SetActive(t >= liqStart[0] - 0.2f);
        for (int i = 0; i < LiqLines; i++)
        {
            bool on = t >= liqStart[i];
            liqLabel[i].gameObject.SetActive(on); liqPts[i].gameObject.SetActive(on);
            if (!on) continue;
            float p = Mathf.Clamp01((t - liqStart[i]) / liqDur[i]);
            liqPts[i].text = "+" + ComboLiquidation.N0(lines[i].points * p);
            if (p < 1f && lines[i].points > 0) { counting = true; progress = p; }
        }
        bool bonusOn = t >= bonusT;
        bonusLabel.gameObject.SetActive(bonusOn); bonusPts.gameObject.SetActive(bonusOn);
        if (bonusOn)
        {
            float p = Mathf.Clamp01((t - bonusT) / 0.4f);
            bonusPts.text = "+" + ComboLiquidation.N0(stats.liquidationBonus * p);
            if (p < 1f) { counting = true; progress = p; }
        }
        bool totalOn = t >= totalT;
        totalsLine.gameObject.SetActive(totalOn); totalText.gameObject.SetActive(totalOn);
        if (totalOn)
        {
            float p = Mathf.Clamp01((t - totalT) / 0.6f);
            totalText.text = ComboText.F("score.levelTotal", ComboLiquidation.N0(stats.LevelTotal * p));
            if (p < 1f) { counting = true; progress = p; }
        }
        if (!silent && counting && t >= nextTick)
        {
            Play(tickClip, 0.35f, 0.9f + 0.7f * progress);
            nextTick = t + 0.055f;
        }

        // the leftovers are really consumed once the lines are done
        if (!consumed && t >= consumeT) { consumed = true; Consume(); }

        // rank stamp
        bool stamp = t >= stampT;
        rankText.gameObject.SetActive(stamp); rankInfo.gameObject.SetActive(stamp);
        if (stamp)
        {
            float u = Mathf.Clamp01((t - stampT) / 0.3f);
            float scale = 1f + 1.6f * (1f - u) * (1f - u);
            rankRect.localScale = Vector3.one * scale;
            Color rc = ComboRank.Color(stats.rank); rc.a = Mathf.Clamp01(u * 2f);
            rankText.color = rc;
            if (!stampPlayed) { stampPlayed = true; PlayStamp(stats.rank); }
        }
        footer.text = t >= endT ? ComboHints.ContinueHint : ComboHints.TallySkipHint;
    }

    private void RenderCourse(float t, bool silent)
    {
        bool stamp = t >= stampT;
        cBigRank.gameObject.SetActive(stamp);
        if (stamp)
        {
            float u = Mathf.Clamp01((t - stampT) / 0.3f);
            cBigRect.localScale = Vector3.one * (1f + 1.6f * (1f - u) * (1f - u));
            Color rc = ComboRank.Color(CourseRankOf()); rc.a = Mathf.Clamp01(u * 2f);
            cBigRank.color = rc;
            if (!stampPlayed) { stampPlayed = true; PlayStamp(CourseRankOf()); }
        }
        footer.text = t >= endT ? ComboHints.ContinueHint : ComboHints.TallySkipHint;
    }

    private void Consume()
    {
        if (!consume) return;
        if (meter != null) meter.ResetMeter();
        if (resources != null) resources.ClearCharges();
        if (OnLiquidated != null) OnLiquidated();
    }

    // ---------------------------------------------------------------- content

    private void FillLevelStatic()
    {
        for (int i = 0; i < 4; i++)
        {
            bool has = i < stats.objectives.Length;
            if (!has) continue;
            ObjectiveResult r = stats.objectives[i];
            objIcon[i].text = r.passed ? tickGlyph : crossGlyph;
            objIcon[i].color = r.passed ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.35f, 0.3f);
            objLabel[i].text = ComboText.Auto(r.label);
            objLabel[i].color = Color.white;
            objValue[i].text = ComboText.Value(r.valueText) + "    " + (r.passed ? "+" + r.points : "+0");
            objValue[i].color = r.passed ? new Color(1f, 0.82f, 0.2f) : new Color(0.65f, 0.68f, 0.75f);
        }
        objHeaderText.text = ComboText.T("score.objHeader");
        liqHeader.text = ComboText.T("score.liqHeader");
        objSummary.text = ComboText.F("score.objectives", stats.objectivePoints, ObjectiveTotal());
        FillExtras();
        for (int i = 0; i < LiqLines; i++) liqLabel[i].text = lines[i].label;
        bonusLabel.text = ComboText.T("score.liqBonus");
        totalsLine.text = ComboText.F("score.totals", ComboLiquidation.N0(stats.score), stats.objectivePoints, ComboLiquidation.N0(stats.liquidationBonus));
        rankText.text = ComboRank.Letter(stats.rank);
        string best = bestRank >= 0 ? ComboText.F("score.best", ComboRank.Letter(bestRank)) : "";
        rankInfo.text = ComboText.F("score.rankPoints", stats.rankPoints) + best;
    }

    // part 7A: one highlights line (count + best title) and the achievements unlocked during the level
    private void FillExtras()
    {
        int count; string best; var trophies = new System.Collections.Generic.List<string>();
        if (!consume)        // F5 preview: sample values, nothing read from the session
        {
            count = 4; best = "Combo Peak"; trophies.Add("Elementalist");
        }
        else
        {
            count = ComboSession.HighlightCount(stats.levelIndex);
            ComboHighlightData b = ComboSession.BestHighlight(stats.levelIndex);
            best = b != null ? b.title : "";
            foreach (ComboAchievementData a in ComboSession.UnlockedIn(stats.levelIndex)) trophies.Add(a.title);
        }
        hlLine.text = ComboText.F("score.highlights", count) + (best.Length > 0 ? " - " + ComboText.HighlightTitle(best) : "");
        trophyLine.text = trophies.Count == 0 ? "" : trophies.Count == 1 ? "Trophy: " + trophies[0] : "Trophies: " + trophies.Count + " new";
    }

    private int ObjectiveTotal() { return Mathf.Max(100, stats.objectives.Length * 25); }

    private void FillCourse()
    {
        float total = 0f, rp = 0f;
        for (int i = 0; i < 3; i++)
        {
            ComboLevelStats s = courseStats != null && i < courseStats.Length ? courseStats[i] : null;
            cName[i].text = "Level " + (i + 1) + "  " + ComboSession.LevelNames[i];
            if (s == null)
            {
                cRank[i].text = "-"; cRank[i].color = new Color(0.65f, 0.68f, 0.75f); cTotal[i].text = ComboText.T("score.notPlayed");
                continue;
            }
            cRank[i].text = ComboRank.Letter(s.rank); cRank[i].color = ComboRank.Color(s.rank);
            cTotal[i].text = ComboLiquidation.N0(s.LevelTotal);
            total += s.LevelTotal; rp += s.rankPoints;
        }
        cTotals.text = ComboText.F("score.courseTotal", ComboLiquidation.N0(total));
        cAverage.text = ComboText.F("score.coursePoints", Mathf.RoundToInt(rp / 3f));
        cBigRank.text = ComboRank.Letter(CourseRankOf());
    }

    private int CourseRankOf()
    {
        float rp = 0f;
        if (courseStats != null) foreach (ComboLevelStats s in courseStats) if (s != null) rp += s.rankPoints;
        return ComboRank.FromPoints(rp / 3f);
    }

    // ---------------------------------------------------------------- sounds (procedural, SFX volume)

    private void Play(AudioClip clip, float gain, float pitch)
    {
        if (clip == null || audioSource == null) return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, gain * ComboAudio.SfxVolume);
    }

    private void PlayStamp(int rank)
    {
        Play(whooshClip, 0.8f, 1f);
        if (rank >= ComboRank.S) Play(fanfareS, 0.8f, 1f);
        else if (rank == ComboRank.A) Play(fanfareA, 0.8f, 1f);
    }

    private static AudioClip MakeClip(string name, float seconds, Func<float, float> f)
    {
        const int rate = 44100;
        int n = (int)(rate * seconds);
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = f(i / (float)rate);
        var c = AudioClip.Create(name, n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    private static float Tone(float hz, float t, float decay) { return Mathf.Sin(2f * Mathf.PI * hz * t) * Mathf.Exp(-decay * t) * Mathf.Min(1f, t * 600f); }

    private static AudioClip MakeFanfare(string name, float[] notes, float spacing)
    {
        return MakeClip(name, spacing * notes.Length + 0.9f, t =>
        {
            float s = 0f;
            for (int k = 0; k < notes.Length; k++)
            {
                float tk = t - k * spacing;
                if (tk < 0f) continue;
                s += Tone(notes[k], tk, 3.5f) * 0.5f + Tone(notes[k] * 2f, tk, 6f) * 0.15f;
            }
            return s * 0.35f;
        });
    }

    private void BuildSounds()
    {
        tickClip = MakeClip("ScoreTick", 0.03f, t => Tone(1400f, t, 80f) * 0.6f);
        dingClip = MakeClip("ScoreDing", 0.35f, t => (Tone(880f, t, 9f) + Tone(1320f, t, 9f)) * 0.3f);
        buzzClip = MakeClip("ScoreBuzz", 0.18f, t => (Mathf.Repeat(t * 150f, 1f) * 2f - 1f) * Mathf.Exp(-12f * t) * 0.25f);
        uint seed = 12345;
        float lp = 0f;
        whooshClip = MakeClip("ScoreWhoosh", 0.45f, t =>
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            float noise = (seed & 0xFFFF) / 32768f - 1f;
            float k = Mathf.Lerp(0.02f, 0.5f, t / 0.45f);      // cutoff sweeps up
            lp += (noise - lp) * k;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.45f));
            return lp * env * 1.1f;
        });
        fanfareS = MakeFanfare("ScoreFanfareS", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.12f);
        fanfareA = MakeFanfare("ScoreFanfareA", new[] { 523.25f, 659.25f, 783.99f }, 0.12f);
    }

    // ---------------------------------------------------------------- card

    private void BuildCard()
    {
        BuildSounds();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font.HasCharacter('\u2713')) tickGlyph = "\u2713";
        if (font.HasCharacter('\u2717')) crossGlyph = "\u2717";
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        card = new GameObject("ScoreCard", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        card.transform.SetParent(parent, false);
        card.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        card.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        group = card.GetComponent<CanvasGroup>();
        group.interactable = false; group.blocksRaycasts = false;
        var rt = (RectTransform)card.transform;
        rt.sizeDelta = CardPixels;
        rt.localScale = Vector3.one * CardScale;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = LocalPosition;
        rt.localRotation = Quaternion.identity;
        ComboHeightAdjust.Follow(rt);

        Color gold = new Color(1f, 0.82f, 0.2f);
        Img("Border", rt, 0, 0, CardPixels.x, CardPixels.y, new Color(1f, 0.82f, 0.2f, 0.95f));
        Img("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 0.97f));
        title = Txt("Title", rt, 30, 16, 1140, 60, 50, TextAnchor.MiddleCenter, gold, true);
        footer = Txt("Footer", rt, 30, 706, 1140, 40, 36, TextAnchor.MiddleCenter, new Color(0.7f, 0.8f, 1f), false);

        // ---- level page
        levelPage = Group("LevelPage", rt);
        var lp = (RectTransform)levelPage.transform;
        objHeaderText = Txt("ObjHeader", lp, 30, 84, 660, 42, 36, TextAnchor.MiddleLeft, new Color(0.7f, 0.8f, 1f), true);
        objHeaderText.text = "BONUS OBJECTIVES";
        for (int i = 0; i < 4; i++)
        {
            float y = 130 + 92 * i;
            objIcon[i] = Txt("ObjIcon" + i, lp, 30, y, 60, 46, 40, TextAnchor.MiddleCenter, Color.white, true);
            objLabel[i] = Txt("ObjLabel" + i, lp, 95, y, 610, 46, 36, TextAnchor.MiddleLeft, Color.white, true);
            objValue[i] = Txt("ObjValue" + i, lp, 95, y + 44, 610, 44, 36, TextAnchor.MiddleLeft, Color.white, false);
        }
        objSummary = Txt("ObjSummary", lp, 30, 526, 660, 44, 36, TextAnchor.MiddleLeft, gold, true);
        hlLine = Txt("HighlightsLine", lp, 30, 570, 670, 42, 36, TextAnchor.MiddleLeft, new Color(0.9f, 0.5f, 1f), false);
        trophyLine = Txt("TrophyLine", lp, 330, 526, 370, 44, 36, TextAnchor.MiddleRight, new Color(0.4f, 1f, 0.5f), true);
        liqHeader = Txt("LiqHeader", lp, 730, 84, 440, 42, 36, TextAnchor.MiddleLeft, new Color(0.7f, 0.8f, 1f), true);
        liqHeader.text = "LIQUIDATION";
        for (int i = 0; i < LiqLines; i++)
        {
            float y = 130 + 46 * i;
            liqLabel[i] = Txt("LiqLabel" + i, lp, 730, y, 290, 44, 36, TextAnchor.MiddleLeft, Color.white, false);
            liqPts[i] = Txt("LiqPts" + i, lp, 1020, y, 150, 44, 36, TextAnchor.MiddleRight, gold, true);
        }
        Img("LiqRule", lp, 730, 366, 440, 3, new Color(1f, 1f, 1f, 0.35f));
        bonusLabel = Txt("BonusLabel", lp, 730, 372, 290, 44, 36, TextAnchor.MiddleLeft, Color.white, true);
        bonusPts = Txt("BonusPts", lp, 1020, 372, 150, 44, 36, TextAnchor.MiddleRight, gold, true);
        rankText = Txt("Rank", lp, 730, 418, 440, 150, 140, TextAnchor.MiddleCenter, gold, true);
        rankRect = (RectTransform)rankText.transform;
        rankRect.pivot = new Vector2(0.5f, 0.5f);
        rankRect.anchoredPosition = new Vector2(730 + 220, -(418 + 75));
        rankInfo = Txt("RankInfo", lp, 730, 566, 440, 44, 36, TextAnchor.MiddleCenter, Color.white, false);
        totalsLine = Txt("TotalsLine", lp, 30, 614, 1140, 42, 36, TextAnchor.MiddleCenter, Color.white, false);
        totalText = Txt("TotalText", lp, 30, 656, 1140, 52, 48, TextAnchor.MiddleCenter, gold, true);

        // ---- course page
        coursePage = Group("CoursePage", rt);
        var cp = (RectTransform)coursePage.transform;
        for (int i = 0; i < 3; i++)
        {
            float y = 100 + 110 * i;
            cName[i] = Txt("CName" + i, cp, 40, y, 560, 90, 48, TextAnchor.MiddleLeft, Color.white, true);
            cRank[i] = Txt("CRank" + i, cp, 600, y, 120, 90, 80, TextAnchor.MiddleCenter, gold, true);
            cTotal[i] = Txt("CTotal" + i, cp, 740, y, 430, 90, 44, TextAnchor.MiddleRight, gold, true);
        }
        Img("CRule", cp, 40, 440, 1120, 3, new Color(1f, 1f, 1f, 0.35f));
        cTotals = Txt("CTotals", cp, 40, 470, 700, 56, 44, TextAnchor.MiddleLeft, Color.white, true);
        cAverage = Txt("CAverage", cp, 40, 536, 700, 48, 38, TextAnchor.MiddleLeft, new Color(0.7f, 0.8f, 1f), false);
        cBigRank = Txt("CBigRank", cp, 760, 450, 400, 230, 190, TextAnchor.MiddleCenter, gold, true);
        cBigRect = (RectTransform)cBigRank.transform;
        cBigRect.pivot = new Vector2(0.5f, 0.5f);
        cBigRect.anchoredPosition = new Vector2(760 + 200, -(450 + 115));
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, true);
        card.SetActive(false);
    }

    private static GameObject Group(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        return go;
    }

    private static RectTransform Img(string name, Transform parent, float x, float y, float w, float h, Color c)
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

    private Text Txt(string name, Transform parent, float x, float y, float w, float h, int size, TextAnchor a, Color c, bool bold)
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

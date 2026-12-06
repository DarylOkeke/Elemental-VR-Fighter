using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Central text table for all instructional strings: id -> normal string, simple string. Simple strings use plain words, short
/// sentences (under about 8 words), no jargon, and keep the numbers. To add a string: add one line to <see cref="Table"/> (id,
/// normal, simple) and call <c>ComboText.T(id, authoredNormal)</c> where the text is shown; for texts that are stored (objective
/// labels, achievements) call <c>ComboText.Auto(normal)</c>; for texts with numbers use a {0} template with <c>ComboText.F(id, args)</c>.
/// </summary>
public static class ComboText
{
    public static bool Simple { get { return ComboAccessibility.SimplifiedText; } }

    // id | normal | simple
    private static readonly string[] Table =
    {
        // reveal cards (titles keep their names)
        "reveal.T1.body", "Every clean hit stokes your inner fire. Fill it, then unleash a finisher.", "Hits fill the meter. When it is full, use your finisher.",
        "reveal.T2.body", "Flow around your opponent. Water pairs with fire to make steam.", "Water is now unlocked. Fire then water makes steam.",
        "reveal.T3.body", "Heavy and steady. Perfect timing makes the stone hold.", "Earth is now unlocked. Good timing makes it strong.",
        "reveal.T4.body", "Quick and light. Chain gusts to build momentum.", "Air is now unlocked. Hit fast to build speed.",
        "reveal.T5.body", "Hit the right element on the right target in order, like a martial-arts kata.", "Hit the right element on the right target. Do it in order.",
        // sandbox titles / instructions / messages
        "sandbox.S1.title", "Stoke the Fire", "Fill the Meter",
        "sandbox.S2.title", "Steam Test", "Fire then Water",
        "sandbox.S3.title", "Stone Stack", "Three Earth Hits",
        "sandbox.S4.title", "Gust Flurry", "Two Air Hits",
        "sandbox.S5.title", "First Kata", "Your First Sequence",
        "sandbox.S1.text", "Meter gain is x3. Fill it, then press U / left trigger.", "The meter fills 3 times faster. Fill it, then press U / left trigger.",
        "sandbox.S2.text", "Hit Fire (1), then Water (2) within 3 seconds.", "Hit Fire (1). Then hit Water (2). You have 3 seconds.",
        "sandbox.S3.text", "Land 3 Earth hits (3) in a row.", "Hit Earth (3) three times in a row.",
        "sandbox.S4.text", "Land 2 Air hits (4) within 1 second.", "Hit Air (4) twice in 1 second.",
        "sandbox.S5.text", "Complete any sequence once. Arrows pick a target, Tab a sequence.", "Finish one sequence. Arrows pick a target, Tab a sequence.",
        "sandbox.S1.done", "The fire answers you!", "Well done!",
        "sandbox.S2.done", "Steam rises - fire and water meet!", "Fire and water make steam!",
        "sandbox.S3.done", "The stone holds firm!", "The stone is strong!",
        "sandbox.S4.done", "The wind carries you!", "The wind helps you!",
        "sandbox.S5.done", "A kata, well performed!", "Sequence done!",
        "sandbox.complete", "COMPLETE", "DONE",
        // mastery goals (HUD, locked hints, level card)
        "goal.T1", "Reach a 5-combo", "Get 5 hits in a row",
        "goal.T2", "Reach an 8-combo", "Get 8 hits in a row",
        "goal.T3", "Land 5 Perfect hits", "Get 5 hits with great timing",
        "goal.T4", "Score 500 points", "Get 500 points",
        "goal.T5", "Use all four elements in one combo", "Use all 4 elements in a row",
        "goal.all", "ALL MASTERY CLEARED", "ALL GOALS DONE",
        // level intro and banners
        "level.header", "BONUS OBJECTIVES ({0} pts each)", "BONUS GOALS ({0} points each)",
        "level.goals", "Goals: clear {0} mastery goals", "Goal: finish {0} goals",
        "level.goalsSeq", " + complete {0} sequence{1}", " + finish {0} sequence{1}",
        "level.complete", "LEVEL COMPLETE", "LEVEL DONE",
        "level.sub1", "Theme: Fire and the ultimate", "Fire and your finisher",
        "level.sub2", "Theme: Water and Earth", "Water and Earth",
        "level.sub3", "Theme: Air and sequences", "Air and sequences",
        "level.notNow", "Not while the score screen is coming", "Wait for the score screen",
        "level.finishFirst", "Finish the reveal / sandbox first", "Finish the card first",
        // bonus objectives
        "obj.t90", "Finish in under 90 s", "Finish in 90 seconds",
        "obj.t120", "Finish in under 120 s", "Finish in 120 seconds",
        "obj.t150", "Finish in under 150 s", "Finish in 150 seconds",
        "obj.p6", "Land 6 Perfect hits", "Get 6 hits with great timing",
        "obj.p8", "Land 8 Perfect hits", "Get 8 hits with great timing",
        "obj.c10", "Reach a 10-combo", "Get 10 hits in a row",
        "obj.c12", "Reach a 12-combo", "Get 12 hits in a row",
        "obj.ult", "Use the ultimate at least once", "Use your finisher once",
        "obj.lure", "Take no more than 1 lure", "Hit at most 1 decoy",
        "obj.four", "Use all four elements in one combo", "Use all 4 elements in a row",
        "obj.seq2", "Complete 2 sequences", "Finish 2 sequences",
        // score screen
        "score.objHeader", "BONUS OBJECTIVES", "BONUS GOALS",
        "score.liqHeader", "LIQUIDATION", "BONUS FOR LEFTOVERS",
        "score.liqBonus", "Liquidation bonus", "Bonus for leftovers",
        "score.levelTotal", "LEVEL TOTAL  {0}", "TOTAL  {0}",
        "score.objectives", "Objectives {0}/{1}", "Goals {0}/{1}",
        "score.totals", "Score {0}  +  Objectives {1}  +  Liquidation {2}", "Score {0}  +  Goals {1}  +  Leftovers {2}",
        "score.rankPoints", "Rank points {0}", "Rank score {0}",
        "score.best", "   Best: {0}", "   Best: {0}",
        "score.highlights", "Highlights {0}", "Highlights {0}",
        "score.coursePoints", "Average rank points  {0}", "Average rank score  {0}",
        "score.courseTotal", "Course total score  {0}", "All levels score  {0}",
        "score.notPlayed", "not played", "not played",
        "value.Time", "Time", "Time",
        "value.Perfect hits", "Perfect hits", "Great-timing hits",
        "value.Max combo", "Max combo", "Best streak",
        "value.Ultimates used", "Ultimates used", "Finishers used",
        "value.Lures taken", "Lures taken", "Decoys hit",
        "value.Sequences", "Sequences", "Sequences",
        "value.All four elements", "All four elements", "All 4 elements",
        // controller / key hints
        "hint.continue", "{0} to continue", "Press {0}",
        "hint.skip", "{0} = skip", "{0}: skip",
        "hint.start", "{0} to start", "Press {0} to start",
        "hint.close", "{0} to close", "Press {0} to close",
        "hint.tally", "{0} = skip the tally", "{0}: skip counting",
        "hint.doorHeadset", "Point and press the trigger", "Aim and press the trigger",
        "hint.doorKeys", "Click or press Enter", "Click or press Enter",
        "hint.rightHand", "Trigger: hit\nA: change element\nB: continue\nStick: choose target", "Trigger: hit\nA: switch element\nB: next\nStick: pick a target",
        "hint.leftHand", "Trigger: ultimate\nY: menu", "Trigger: finisher\nY: menu",
        "hint.menuHeadset", "Right trigger: click    Left Y: close menu", "Trigger: click    Y: close menu",
        "hint.menuKeys", "Mouse or Up/Down + Enter    Esc: close menu", "Mouse, or Up/Down and Enter. Esc closes.",
        "hint.startCardHeadset", "Point and press the trigger", "Aim and press the trigger",
        "hint.startCardKeys", "Up / Down + Enter, or click", "Up / Down and Enter, or click",
        "hint.scrollHeadset", "Stick: scroll    Right B: back", "Stick: scroll    Right B: back",
        "hint.scrollKeys", "Up / Down or wheel: scroll    Esc: back", "Up / Down or wheel: scroll    Esc: back",
        "hint.accHeadset", "Right B: back", "Right B: back",
        "hint.accKeys", "Up / Down + Enter    Left / Right: size    Esc: back", "Up / Down and Enter    Left / Right: size    Esc: back",
        // HUD
        "hud.ready", "READY - press {0}", "Full! Press {0}",
        "hud.locked", "LOCKED - {0}", "LOCKED - {0}",
        "hud.lureNone", "LURE: none", "DECOY: none",
        "hud.lure", "LURE: {0}  {1}s", "DECOY: {0}  {1}s",
        "hud.lureCount", "Lures avoided {0} / taken {1}", "Decoys avoided {0} / hit {1}",
        "hud.chartKeys", "{0}: next chart    {1}: next sequence", "{0}: next chart    {1}: next sequence",
        "judge.Perfect", "PERFECT", "GREAT TIMING",
        "judge.Good", "GOOD", "GOOD",
        "judge.Late", "LATE", "TOO SLOW",
        "door.locked", "Clear the level goals to open", "Finish the goals to open",
        "door.lockedHud", "Clear {0} more mastery goal{1} to open the door", "Finish {0} more goal{1} to open the door",
        "door.lockedSeq", "Complete a sequence to open the door", "Finish a sequence to open the door",
        "door.finish", "Finish the reveal / sandbox to open the door", "Finish the card to open the door",
        // pause menu and start card
        "menu.tolerance", "Tolerance: {0}x (strict <-> forgiving)", "Timing help: {0}x (hard <-> easy)",
        "menu.quitAgain", "Press again to quit", "Press again to quit",
        "start.welcome", "Welcome back - Level {0}: {1}", "Level {0}: {1}",
        "start.erase1", "Progress, ranks and trophies are deleted.", "Your progress will be deleted.",
        "start.erase2", "Settings are kept.", "Your settings stay.",
        "start.ranks", "Best ranks: ", "Best ranks: ",
        // achievements (title, description, progress label)
        "ach.first_spark.desc", "Land your first hit", "Make your first hit",
        "ach.on_fire.desc", "Reach a 10-combo", "Get 10 hits in a row",
        "ach.elementalist.desc", "All four elements, one combo", "Use all 4 elements in a row",
        "ach.pinpoint.desc", "Land 15 Perfect hits", "Get 15 hits with great timing",
        "ach.finisher.desc", "Fire an ultimate", "Use your finisher",
        "ach.trial_master.desc", "Complete all three levels", "Finish all 3 levels",
        "achlabel.Best combo", "Best combo", "Best streak",
        "achlabel.Perfect hits", "Perfect hits", "Great-timing hits",
        "achlabel.Ultimates", "Ultimates", "Finishers",
        // highlights
        "hl.Combo Peak", "Combo Peak", "Big Streak",
        "hl.Perfect Streak", "Perfect Streak", "Great Timing Streak",
        "hl.Four Elements", "Four Elements", "All 4 Elements",
        "hl.Full-Meter Finisher", "Full-Meter Finisher", "Full Meter Finisher",
        "hl.Sequence Clear", "Sequence Clear", "Sequence Done",
        "hl.Cool Head", "Cool Head", "Stayed Calm",
        "hl.Comeback", "Comeback", "Comeback",
        "hl.empty", "Nothing yet - play a combo!", "Nothing yet. Play and hit!",
    };

    private static Dictionary<string, string[]> byId;
    private static Dictionary<string, string> byNormal;

    private static void Init()
    {
        if (byId != null) return;
        byId = new Dictionary<string, string[]>();
        byNormal = new Dictionary<string, string>();
        for (int i = 0; i + 2 < Table.Length; i += 3)
        {
            byId[Table[i]] = new[] { Table[i + 1], Table[i + 2] };
            if (!byNormal.ContainsKey(Table[i + 1])) byNormal[Table[i + 1]] = Table[i + 2];
        }
    }

    public static int Count { get { Init(); return byId.Count; } }

    /// <summary>The string of an id. Normal mode returns <paramref name="authored"/> (the text stored in the scene / code) when given.</summary>
    public static string T(string id, string authored = null)
    {
        Init();
        string[] e;
        if (!byId.TryGetValue(id, out e)) return authored ?? id;
        if (Simple) return e[1];
        return string.IsNullOrEmpty(authored) ? e[0] : authored;
    }

    /// <summary>A {0} template of an id, formatted.</summary>
    public static string F(string id, params object[] args)
    {
        Init();
        string[] e;
        string tpl = byId.TryGetValue(id, out e) ? e[Simple ? 1 : 0] : id;
        return string.Format(tpl, args);
    }

    /// <summary>Simple version of a stored normal string (objective labels, achievement texts); unknown strings are returned unchanged.</summary>
    public static string Auto(string normal)
    {
        if (!Simple || string.IsNullOrEmpty(normal)) return normal;
        Init();
        string s;
        return byNormal.TryGetValue(normal, out s) ? s : normal;
    }

    /// <summary>"Perfect hits 7/6" -> "Great-timing hits 7/6" (the value text of an objective).</summary>
    public static string Value(string valueText)
    {
        if (!Simple || string.IsNullOrEmpty(valueText)) return valueText;
        Init();
        foreach (string label in new[] { "Perfect hits", "Max combo", "Ultimates used", "Lures taken", "All four elements" })
            if (valueText.StartsWith(label)) return T("value." + label) + valueText.Substring(label.Length);
        return valueText;
    }

    /// <summary>Highlight title in the current mode.</summary>
    public static string HighlightTitle(string normal) { return Simple ? T("hl." + normal, normal) : normal; }

    /// <summary>Highlight detail line: numbers kept, wording simplified.</summary>
    public static string Detail(string normal)
    {
        if (!Simple || string.IsNullOrEmpty(normal)) return normal;
        Match m = Regex.Match(normal, @"^(\d+) Perfect hits in a row$");
        if (m.Success) return m.Groups[1].Value + " great-timing hits in a row";
        m = Regex.Match(normal, @"^Combo of (\d+) with 4 elements$");
        if (m.Success) return m.Groups[1].Value + " hits with all 4 elements";
        m = Regex.Match(normal, @"^Rebuilt a (\d+)-combo in ([\d\.,]+) s$");
        if (m.Success) return "Back to " + m.Groups[1].Value + " hits in " + m.Groups[2].Value + " s";
        m = Regex.Match(normal, @"^Combo of (\d+), ended on (\w+)$");
        if (m.Success) return m.Groups[1].Value + " hits in a row, ended on " + m.Groups[2].Value;
        m = Regex.Match(normal, @"^Ultimate at 100%, combo (\d+)$");
        if (m.Success) return "Finisher at full meter, " + m.Groups[1].Value + " hits";
        m = Regex.Match(normal, @"^Avoided (\w+), combo (\d+)$");
        if (m.Success) return "Skipped a decoy, " + m.Groups[2].Value + " hits";
        return normal;
    }

    /// <summary>Level subtitle ("Theme: ...") by its stored text.</summary>
    public static string Subtitle(string normal) { return Auto(normal); }

    /// <summary>Mastery goal text by the stored goal (thresholds keep their authored text in normal mode).</summary>
    public static string Goal(int thresholdIndex, string authored) { return T("goal.T" + (thresholdIndex + 1), authored); }
}

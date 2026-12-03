using NUnit.Framework;

public class PracticeTrialStatsTests
{
    [Test]
    public void FreePracticeDashDoesNotSpendStamina()
    {
        var trial = new PracticeTrialStats();
        Assert.That(trial.TrySpendDash(), Is.True);
        Assert.That(trial.Stamina, Is.EqualTo(PracticeTrialStats.MaxStamina));
        Assert.That(trial.DashesUsed, Is.Zero);
    }

    [Test]
    public void DashStaminaRecoversAfterDelayAndCanBeSpentAgain()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        Assert.That(trial.TrySpendDash(), Is.True);
        Assert.That(trial.TrySpendDash(), Is.True);
        Assert.That(trial.TrySpendDash(), Is.False);
        Assert.That(trial.Stamina, Is.EqualTo(20f));
        trial.Tick(1f);
        Assert.That(trial.Stamina, Is.EqualTo(20f));
        trial.Tick(1f);
        Assert.That(trial.Stamina, Is.EqualTo(42f));
        Assert.That(trial.CanAffordDash, Is.True);
        Assert.That(trial.TrySpendDash(), Is.True);
        Assert.That(trial.DashesUsed, Is.EqualTo(3));
    }

    [Test]
    public void DodgeGoalClearsAndLocksTheTrial()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        trial.RecordHit(25f);
        trial.RecordHit(float.NaN);
        for (int i = 0; i < PracticeTrialStats.DodgeGoal; i++) trial.RecordDodge();
        trial.RecordDodge();
        trial.RecordKO();
        Assert.That(trial.Result, Is.EqualTo(PracticeTrialResult.Cleared));
        Assert.That(trial.Dodges, Is.EqualTo(PracticeTrialStats.DodgeGoal));
        Assert.That(trial.Hits, Is.EqualTo(1));
        Assert.That(trial.DamageTaken, Is.EqualTo(25f));
        Assert.That(trial.TrySpendDash(), Is.False);
    }

    [Test]
    public void KnockoutAndTimeoutStopUntilReset()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        trial.RecordKO();
        trial.Tick(100f);
        Assert.That(trial.Result, Is.EqualTo(PracticeTrialResult.KnockedOut));
        Assert.That(trial.TimeLeft, Is.EqualTo(PracticeTrialStats.Duration));
        trial.StartRun();
        trial.Tick(100f);
        Assert.That(trial.Result, Is.EqualTo(PracticeTrialResult.TimedOut));
        Assert.That(trial.TimeLeft, Is.Zero);
        trial.Reset();
        Assert.That(trial.Result, Is.EqualTo(PracticeTrialResult.Ready));
        Assert.That(trial.TimeLeft, Is.EqualTo(PracticeTrialStats.Duration));
        Assert.That(trial.TrySpendDash(), Is.True);
    }
    [Test]
    public void WardKitsAndFocusHaveIndependentCosts()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        Assert.IsTrue(trial.TryBlock());
        Assert.IsTrue(trial.TryBlock());
        Assert.IsFalse(trial.TryBlock());
        Assert.AreEqual(30f, trial.Ward);
        trial.Tick(1.5f);
        Assert.AreEqual(30f, trial.Ward);
        trial.Tick(.5f);
        Assert.AreEqual(39f, trial.Ward);

        Assert.IsFalse(trial.TryUseKit(false));
        Assert.IsTrue(trial.TryUseKit(true));
        Assert.IsFalse(trial.TryTradeFocus());
        trial.RecordDodge();
        Assert.AreEqual(1, trial.Focus);
        Assert.IsTrue(trial.TryTradeFocus());
        Assert.AreEqual(0, trial.Focus);
        Assert.AreEqual(PracticeTrialStats.MaxKits, trial.RepairKits);
        Assert.AreEqual(1, trial.Dodges);
        trial.RecordKO();
        Assert.IsFalse(trial.TryUseKit(true));
        Assert.IsFalse(trial.TryBlock());
    }

    [Test]
    public void CountdownCrossesFiveDistinctNumbersWithoutRepeatedFrames()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        Assert.That(AdvanceCountdown(trial, 24.7f), Is.Zero);
        for (int second = 5; second >= 1; second--)
        {
            Assert.That(AdvanceCountdown(trial, .4f), Is.EqualTo(second));
            Assert.That(AdvanceCountdown(trial, .6f), Is.Zero);
            Assert.That(trial.CountdownSecond(trial.TimeLeft), Is.Zero);
        }
        Assert.That(AdvanceCountdown(trial, 1f), Is.Zero);
        Assert.That(trial.Result, Is.EqualTo(PracticeTrialResult.TimedOut));
    }

    [Test]
    public void SkippedFramesNeverQueueEarlierTicks()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        Assert.That(AdvanceCountdown(trial, 27.6f), Is.EqualTo(3));
        Assert.That(AdvanceCountdown(trial, .2f), Is.Zero);
        Assert.That(AdvanceCountdown(trial, .3f), Is.EqualTo(2));
        Assert.That(AdvanceCountdown(trial, 10f), Is.Zero);
    }

    [Test]
    public void CountdownStopsWhenResetClearedOrKnockedOut()
    {
        var trial = new PracticeTrialStats();
        trial.StartRun();
        Assert.That(AdvanceCountdown(trial, 25.2f), Is.EqualTo(5));
        trial.Reset();
        Assert.That(trial.CountdownSecond(10f), Is.Zero);

        trial.StartRun();
        Assert.That(AdvanceCountdown(trial, 25.2f), Is.EqualTo(5));
        for (int i = 0; i < PracticeTrialStats.DodgeGoal; i++) trial.RecordDodge();
        Assert.That(AdvanceCountdown(trial, 1f), Is.Zero);
        Assert.That(trial.CountdownSecond(10f), Is.Zero);

        trial.StartRun();
        Assert.That(AdvanceCountdown(trial, 25.2f), Is.EqualTo(5));
        trial.RecordKO();
        Assert.That(AdvanceCountdown(trial, 1f), Is.Zero);
        Assert.That(trial.CountdownSecond(10f), Is.Zero);
    }

    static int AdvanceCountdown(PracticeTrialStats trial, float seconds)
    {
        float previous = trial.TimeLeft;
        trial.Tick(seconds);
        return trial.CountdownSecond(previous);
    }
}

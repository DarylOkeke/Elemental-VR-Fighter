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
}

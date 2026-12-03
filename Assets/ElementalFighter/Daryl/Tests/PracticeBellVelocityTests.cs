using NUnit.Framework;

public class PracticeBellVelocityTests
{
    [Test]
    public void GentleAndFastHeldStrikesMapToDifferentImpulses()
    {
        Assert.That(PracticeRange.BellImpulseForSpeed(.6f), Is.EqualTo(.3f).Within(.001f));
        Assert.That(PracticeRange.BellImpulseForSpeed(1.0f), Is.LessThan(PracticeRange.BellImpulseForSpeed(2.5f)));
        Assert.That(PracticeRange.BellImpulseForSpeed(3.8f), Is.EqualTo(1.55f).Within(.001f));
    }

    [Test]
    public void SlowTouchesAndInvalidSamplesDoNotRing()
    {
        Assert.That(PracticeRange.BellImpulseForSpeed(.59f), Is.Zero);
        Assert.That(PracticeRange.BellImpulseForSpeed(float.NaN), Is.Zero);
        Assert.That(PracticeRange.BellImpulseForSpeed(float.PositiveInfinity), Is.Zero);
    }

    [Test]
    public void SpeedSpikesCannotIncreaseTheImpulsePastTheCap()
    {
        Assert.That(PracticeRange.BellImpulseForSpeed(30f), Is.EqualTo(PracticeRange.BellImpulseForSpeed(3.8f)));
    }
}

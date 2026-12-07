using NUnit.Framework;
using UnityEngine;

public class PracticeBellVelocityTests
{
    [Test]
    public void BellClipLoadsFromPracticeResources()
    {
        var clip = Resources.Load<AudioClip>("PracticeStations/TargetBayBell");
        Assert.That(clip, Is.Not.Null);
        Assert.That(clip.channels, Is.EqualTo(1));
        Assert.That(clip.length, Is.EqualTo(.82f).Within(.01f));
    }

    [Test]
    public void GentleAndFastHeldStrikesHaveClearlyDifferentKicks()
    {
        Assert.That(PracticeRange.BellKickForSpeed(.6f), Is.EqualTo(.45f).Within(.001f));
        float gentle = PracticeRange.BellKickForSpeed(1.5f);
        float fast = PracticeRange.BellKickForSpeed(4f);
        Assert.That(gentle, Is.LessThan(.7f));
        Assert.That(fast, Is.GreaterThan(gentle * 5f));
        Assert.That(PracticeRange.BellKickForSpeed(5f), Is.EqualTo(5.2f).Within(.001f));
    }

    [Test]
    public void SlowTouchesAndInvalidSamplesDoNotRing()
    {
        Assert.That(PracticeRange.BellKickForSpeed(.59f), Is.Zero);
        Assert.That(PracticeRange.BellKickForSpeed(float.NaN), Is.Zero);
        Assert.That(PracticeRange.BellKickForSpeed(float.PositiveInfinity), Is.Zero);
    }

    [Test]
    public void SpeedSpikesCannotIncreaseTheKickPastTheCap()
    {
        Assert.That(PracticeRange.BellKickForSpeed(30f), Is.EqualTo(PracticeRange.BellKickForSpeed(5f)));
    }

    [Test]
    public void RepeatedKinematicPoseDoesNotInflateTheNextMeasuredSpeed()
    {
        float elapsed = 0f;
        Assert.That(PracticeRange.SampleBellSpeed(0f, .01f, ref elapsed), Is.Zero);
        Assert.That(PracticeRange.SampleBellSpeed(0f, .01f, ref elapsed), Is.Zero);
        Assert.That(PracticeRange.SampleBellSpeed(.06f, .01f, ref elapsed), Is.EqualTo(2f).Within(.001f));
        Assert.That(elapsed, Is.Zero);
        Assert.That(PracticeRange.SampleBellSpeed(.03f, .01f, ref elapsed), Is.EqualTo(3f).Within(.001f));
    }
}

using UnityEngine;

// visible stats for each training-station prefab
public sealed class PracticeStationState : MonoBehaviour
{
    [SerializeField, Min(1)] int initialIntegrity = 3;
    public int Rings { get; private set; }
    public float Swing { get; private set; }
    public float RailTravel { get; private set; }
    public int RailTrips { get; private set; }
    public float TetherOffset { get; private set; }
    public int Integrity { get; private set; }
    public int OrbsLaunched { get; private set; }
    public float Refill { get; private set; }
    public float Resonance { get; private set; }
    public float DriveRecovery { get; private set; }
    bool railWasOut;

    void Awake() => Integrity = initialIntegrity;

    public void Ring()
    {
        Rings++;
        Resonance = 1f;
    }

    public bool TryDrive()
    {
        if (DriveRecovery > 0f) return false;
        DriveRecovery = .8f;
        return true;
    }
    public void TrackSwing(float zDegrees) => Swing = Mathf.Abs(Mathf.DeltaAngle(0f, zDegrees));

    public void TrackRail(float displacement)
    {
        RailTravel = Mathf.Abs(displacement);
        if (RailTravel >= .17f && !railWasOut)
        {
            RailTrips++;
            railWasOut = true;
        }
        if (RailTravel < .10f) railWasOut = false;
    }

    public void TrackTether(float offset) => TetherOffset = offset;

    public bool TakeStrike()
    {
        Integrity = Mathf.Max(0, Integrity - 1);
        return Integrity == 0;
    }

    public bool TryFeed()
    {
        if (Refill > 0f) return false;
        Refill = 1.5f;
        OrbsLaunched++;
        return true;
    }

    void Update()
    {
        Refill = Mathf.Max(0f, Refill - Time.deltaTime);
        Resonance = Mathf.Max(0f, Resonance - .75f * Time.deltaTime);
        DriveRecovery = Mathf.Max(0f, DriveRecovery - Time.deltaTime);
    }
}

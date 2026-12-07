using UnityEngine;

/// <summary>Snapshot/restore of combo + meter + score state for networking. No UI dependency.</summary>
[RequireComponent(typeof(ComboTracker), typeof(UltimateMeter))]
public class ComboStateHolder : MonoBehaviour
{
    private ComboTracker tracker;
    private UltimateMeter meter;
    private ComboResources resources;

    private void Cache()
    {
        if (tracker == null) tracker = GetComponent<ComboTracker>();
        if (meter == null) meter = GetComponent<UltimateMeter>();
        if (resources == null) resources = GetComponent<ComboResources>();
    }

    public ComboState GetState()
    {
        Cache();
        return new ComboState
        {
            combo = tracker.CurrentCombo,
            maxCombo = tracker.MaxCombo,
            meter = meter.Meter,
            totalDamage = tracker.TotalDamageDealt,
            score = resources != null ? resources.Get(ResourceId.Score) : 0f
        };
    }

    public void ApplyState(ComboState state)
    {
        Cache();
        tracker.ApplyState(state.combo, state.maxCombo, state.totalDamage);
        meter.ApplyMeter(state.meter);
        if (resources != null) resources.ApplyScore(state.score);
    }
}

using UnityEngine;

/// <summary>
/// Display only. Giovanni's ultimates fire on a double trigger press and are tracked in UltimateState; this watches that
/// flag and, when an ultimate starts, empties the meter and raises OnUltimateActivated for the active element so the HUD,
/// the "ultimates used" resource and any listener see it. It gates and blocks nothing and never changes the enabled flag
/// of any component.
/// </summary>
public class ComboUltimateWatcher : MonoBehaviour
{
    private UltimateMeter meter;
    private bool wasActive;

    private void OnEnable()
    {
        meter = GetComponent<UltimateMeter>();
        wasActive = UltimateState.IsAnyUltimateActive;   // an ultimate already running is not "a new one"
    }

    private void Update()
    {
        bool active = UltimateState.IsAnyUltimateActive;
        if (active && !wasActive && meter != null)
            meter.NotifyUltimateUsed(UltimateState.ActiveElement);
        wasActive = active;
    }
}

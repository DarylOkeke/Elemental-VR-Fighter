using System;
using UnityEngine;

[RequireComponent(typeof(ComboTracker))]
public class UltimateMeter : MonoBehaviour
{
    [SerializeField, Min(1f)] private float maxMeter = 100f;
    [SerializeField, Min(0f)] private float baseGain = 5f;
    [SerializeField] private ElementSelectionMenu elementMenu;
    [SerializeField] private GestureRecognizer gestureRecognizer;

    public event Action<float> OnMeterChanged;
    public event Action OnMeterFull;
    public event Action<ElementType> OnUltimateActivated;

    /// <summary>When false the meter gains nothing and the ultimate cannot be activated (progression gating). Default true.</summary>
    public bool Unlocked { get; set; } = true;
    /// <summary>Multiplier on meter gained from counted hits (a progression sandbox uses 3). Default 1.</summary>
    public float GainMultiplier { get; set; } = 1f;

    public float Meter { get; private set; }
    public float MaxMeter => maxMeter;
    public float Normalized => Meter / maxMeter;
    public bool IsFull => Meter >= maxMeter;

    private ComboTracker tracker;
    private ComboJudge judge;
    private GestureRecognizer subscribedRecognizer;

    private void OnEnable()
    {
        tracker = GetComponent<ComboTracker>();
        judge = GetComponent<ComboJudge>();
        tracker.OnHitCounted += HandleHitCounted;
        if (gestureRecognizer != null)
        {
            subscribedRecognizer = gestureRecognizer;
            subscribedRecognizer.OnGestureRecognized += HandleGesture;
        }
    }

    private void OnDisable()
    {
        if (tracker != null) tracker.OnHitCounted -= HandleHitCounted;
        if (subscribedRecognizer != null)
        {
            subscribedRecognizer.OnGestureRecognized -= HandleGesture;
            subscribedRecognizer = null;
        }
    }

    private void HandleGesture(GestureType gesture)
    {
        if (gesture == GestureType.Ultimate) TryActivateUltimate();
    }

    // Runs after the tracker has counted the hit, so CurrentCombo already includes it.
    private void HandleHitCounted(HitEvent hit, HitJudgement judgement)
    {
        if (!Unlocked || IsFull) return;
        float mult = judge != null ? judge.GetMultiplier(judgement) : 1f;
        SetMeter(Meter + baseGain * (1f + 0.1f * tracker.CurrentCombo) * mult * GainMultiplier, true);
    }

    private void SetMeter(float value, bool checkFull)
    {
        bool wasFull = IsFull;
        Meter = Mathf.Clamp(value, 0f, maxMeter);
        OnMeterChanged?.Invoke(Normalized);
        if (checkFull && !wasFull && IsFull) OnMeterFull?.Invoke();
    }

    public bool TryActivateUltimate()
    {
        if (!Unlocked || !IsFull) return false;
        ElementType element = elementMenu != null ? elementMenu.currentElement : tracker.LastElement;
        SetMeter(0f, false);
        OnUltimateActivated?.Invoke(element);
        return true;
    }

    /// <summary>
    /// Display hook for an ultimate fired by another system (the multiplayer arena): empties the meter and raises
    /// OnUltimateActivated(element). Not gated by Unlocked or by the meter being full.
    /// </summary>
    public void NotifyUltimateUsed(ElementType element)
    {
        SetMeter(0f, false);
        OnUltimateActivated?.Invoke(element);
    }

    /// <summary>Adds meter directly (e.g. a sequence bonus). No-op when full.</summary>
    public void AddMeter(float amount)
    {
        if (!Unlocked || amount <= 0f || IsFull) return;
        SetMeter(Meter + amount, true);
    }

    public void ResetMeter() { if (Meter != 0f) SetMeter(0f, false); }

    /// <summary>Applies a replicated meter value (absolute, not normalized).</summary>
    public void ApplyMeter(float value)
    {
        bool wasFull = IsFull;
        SetMeter(value, false);
        if (!wasFull && IsFull) OnMeterFull?.Invoke();
    }
}

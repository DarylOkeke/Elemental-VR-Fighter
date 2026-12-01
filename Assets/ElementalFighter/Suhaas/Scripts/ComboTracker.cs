using System;
using UnityEngine;

public class ComboTracker : MonoBehaviour
{
    [SerializeField] private GameObject owner;
    [SerializeField, Min(0.01f)] private float comboWindow = 3f;

    public event Action<int> OnComboChanged;
    public event Action<int> OnComboReset;
    /// <summary>Raised after a counted hit has updated combo/damage/element (used by UltimateMeter).</summary>
    public event Action<HitEvent> OnHitCounted;

    public GameObject Owner { get => owner; set => owner = value; }
    public float ComboWindow => comboWindow;
    public int CurrentCombo { get; private set; }
    public int MaxCombo { get; private set; }
    public float TotalDamageDealt { get; private set; }
    public ElementType LastElement { get; private set; }
    public bool HasHit { get; private set; }

    private float windowEndTime;

    private void OnEnable() { CombatEvents.OnHit += HandleHit; }
    private void OnDisable() { CombatEvents.OnHit -= HandleHit; }

    private void Update()
    {
        if (CurrentCombo > 0 && Time.time >= windowEndTime)
        {
            ResetCombo();
        }
    }

    private bool BelongsToOwner(GameObject attacker)
    {
        if (owner == null || attacker == null) return false;
        if (attacker == owner) return true;
        Transform a = attacker.transform;
        Transform o = owner.transform;
        return a.IsChildOf(o) || o.IsChildOf(a);
    }

    private void HandleHit(HitEvent hit)
    {
        if (!BelongsToOwner(hit.Attacker)) return;

        CurrentCombo++;
        if (CurrentCombo > MaxCombo) MaxCombo = CurrentCombo;
        TotalDamageDealt += hit.Damage;
        LastElement = hit.Element;
        HasHit = true;
        windowEndTime = Time.time + comboWindow;

        OnComboChanged?.Invoke(CurrentCombo);
        OnHitCounted?.Invoke(hit);
    }

    /// <summary>Ends the current combo (raises OnComboReset if one was active). Other stats are kept.</summary>
    public void ResetCombo()
    {
        int final = CurrentCombo;
        if (final == 0) return;
        CurrentCombo = 0;
        OnComboReset?.Invoke(final);
        OnComboChanged?.Invoke(0);
    }

    /// <summary>Clears everything (combo, max, damage, last element). Used by debug reset / new round.</summary>
    public void ResetAll()
    {
        ResetCombo();
        MaxCombo = 0;
        TotalDamageDealt = 0f;
        HasHit = false;
        LastElement = default;
    }

    /// <summary>Applies replicated state. The combo window restarts when combo &gt; 0.</summary>
    public void ApplyState(int combo, int maxCombo, float totalDamage)
    {
        bool changed = combo != CurrentCombo;
        CurrentCombo = Mathf.Max(0, combo);
        MaxCombo = Mathf.Max(maxCombo, CurrentCombo);
        TotalDamageDealt = totalDamage;
        if (CurrentCombo > 0) windowEndTime = Time.time + comboWindow;
        if (changed) OnComboChanged?.Invoke(CurrentCombo);
    }
}

using System;
using UnityEngine;

public class ComboTracker : MonoBehaviour
{
    [SerializeField] private GameObject owner;
    [Tooltip("Fallback combo window; ignored when a ComboTuning is on the same object.")]
    [SerializeField, Min(0.01f)] private float comboWindow = 3f;

    public event Action<int> OnComboChanged;
    public event Action<int> OnComboReset;
    /// <summary>Raised after a counted hit has updated combo/damage/element and been judged.</summary>
    public event Action<HitEvent, HitJudgement> OnHitCounted;

    public GameObject Owner { get => owner; set => owner = value; }
    public float ComboWindow => tuning != null ? tuning.ScaledComboWindow : comboWindow;
    public int CurrentCombo { get; private set; }
    public int MaxCombo { get; private set; }
    public float TotalDamageDealt { get; private set; }
    public ElementType LastElement { get; private set; }
    public bool HasHit { get; private set; }

    private ComboTuning tuning;
    private ComboJudge judge;
    private float windowEndTime;
    private float lastHitTime;

    private void OnEnable()
    {
        tuning = GetComponent<ComboTuning>();
        judge = GetComponent<ComboJudge>();
        CombatEvents.OnHit += HandleHit;
    }

    private void OnDisable() { CombatEvents.OnHit -= HandleHit; }

    private void Update()
    {
        if (CurrentCombo > 0 && Time.time >= windowEndTime)
        {
            ResetCombo();
            if (judge != null) judge.RegisterMiss(MissReason.WindowExpired);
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

        float elapsed = CurrentCombo > 0 ? Time.time - lastHitTime : 0f;
        CurrentCombo++;
        if (CurrentCombo > MaxCombo) MaxCombo = CurrentCombo;
        TotalDamageDealt += hit.Damage;
        LastElement = hit.Element;
        HasHit = true;
        lastHitTime = Time.time;
        windowEndTime = Time.time + ComboWindow;

        HitJudgement judgement = judge != null ? judge.Judge(elapsed, CurrentCombo) : HitJudgement.Good;

        OnComboChanged?.Invoke(CurrentCombo);
        OnHitCounted?.Invoke(hit, judgement);
    }

    /// <summary>0..1 of the combo window still left (0 when no combo is active).</summary>
    public float WindowRemaining01
    {
        get { return CurrentCombo > 0 ? Mathf.Clamp01((windowEndTime - Time.time) / ComboWindow) : 0f; }
    }

    /// <summary>Adds bonus combo (e.g. a completed sequence) and refreshes the window. Not judged or counted as a hit.</summary>
    public void AddComboBonus(int amount)
    {
        if (amount <= 0) return;
        CurrentCombo += amount;
        if (CurrentCombo > MaxCombo) MaxCombo = CurrentCombo;
        lastHitTime = Time.time;
        windowEndTime = Time.time + ComboWindow;
        OnComboChanged?.Invoke(CurrentCombo);
    }

    /// <summary>Registers a miss/whiff: ends the active combo and raises OnMiss(Whiff). No-op without an active combo.</summary>
    public void RegisterWhiff()
    {
        if (CurrentCombo == 0) return;
        ResetCombo();
        if (judge != null) judge.RegisterMiss(MissReason.Whiff);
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
        if (CurrentCombo > 0)
        {
            lastHitTime = Time.time;
            windowEndTime = Time.time + ComboWindow;
        }
        if (changed) OnComboChanged?.Invoke(CurrentCombo);
    }
}

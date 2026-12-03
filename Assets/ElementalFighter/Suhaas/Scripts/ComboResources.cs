using System;
using System.Collections.Generic;
using UnityEngine;

public enum ResourceId
{
    Combo, MaxCombo, UltimateMeter, DamageDealt, HitsLanded, PerfectHits, ComboMultiplier,
    Score, UltimatesUsed, FireCharge, WaterCharge, EarthCharge, AirCharge,
    SequencesCompleted
}

/// <summary>Named values mirrored from the tracker, meter and judge, plus the ones it owns. No UI.</summary>
[RequireComponent(typeof(ComboTracker), typeof(UltimateMeter))]
public class ComboResources : MonoBehaviour
{
    public const float MaxCharge = 10f;
    [SerializeField, Min(0f)] private float chargeDecayPerSecond = 0.25f;

    public event Action<ResourceId, float> OnResourceChanged;

    private static readonly ResourceId[] AllIds = (ResourceId[])Enum.GetValues(typeof(ResourceId));
    public IReadOnlyList<ResourceId> All => AllIds;

    private ComboTracker tracker;
    private UltimateMeter meter;
    private ComboJudge judge;
    private ComboSequenceRunner runner;

    private int hitsLanded;
    private float score;
    private int ultimatesUsed;
    private readonly float[] charges = new float[4]; // indexed by ElementType
    private readonly float[] published = new float[AllIds.Length];
    private bool publishedValid;

    private void Cache()
    {
        if (tracker == null) tracker = GetComponent<ComboTracker>();
        if (meter == null) meter = GetComponent<UltimateMeter>();
        if (judge == null) judge = GetComponent<ComboJudge>();
        if (runner == null) runner = GetComponent<ComboSequenceRunner>();
    }

    private void OnEnable()
    {
        Cache();
        tracker.OnHitCounted += HandleHit;
        meter.OnUltimateActivated += HandleUltimate;
    }

    private void OnDisable()
    {
        if (tracker != null) tracker.OnHitCounted -= HandleHit;
        if (meter != null) meter.OnUltimateActivated -= HandleUltimate;
    }

    private void Update()
    {
        float decay = chargeDecayPerSecond * Time.deltaTime;
        for (int i = 0; i < charges.Length; i++)
            if (charges[i] > 0f) charges[i] = Mathf.Max(0f, charges[i] - decay);
        Publish();
    }

    private void HandleHit(HitEvent hit, HitJudgement judgement)
    {
        hitsLanded++;
        float jm = judge != null ? judge.GetMultiplier(judgement) : 1f;
        score += hit.Damage * GetComboMultiplier() * jm;
        int e = (int)hit.Element;
        charges[e] = Mathf.Min(MaxCharge, charges[e] + 1f);
        Publish();
    }

    private void HandleUltimate(ElementType element) { ultimatesUsed++; Publish(); }

    private float GetComboMultiplier() { return 1f + 0.1f * tracker.CurrentCombo; }

    public float Get(ResourceId id)
    {
        Cache();
        switch (id)
        {
            case ResourceId.Combo: return tracker.CurrentCombo;
            case ResourceId.MaxCombo: return tracker.MaxCombo;
            case ResourceId.UltimateMeter: return meter.Normalized * 100f;
            case ResourceId.DamageDealt: return tracker.TotalDamageDealt;
            case ResourceId.HitsLanded: return hitsLanded;
            case ResourceId.PerfectHits: return judge != null ? judge.PerfectCount : 0;
            case ResourceId.ComboMultiplier: return GetComboMultiplier();
            case ResourceId.Score: return score;
            case ResourceId.UltimatesUsed: return ultimatesUsed;
            case ResourceId.FireCharge: return charges[(int)ElementType.Fire];
            case ResourceId.WaterCharge: return charges[(int)ElementType.Water];
            case ResourceId.EarthCharge: return charges[(int)ElementType.Earth];
            case ResourceId.AirCharge: return charges[(int)ElementType.Air];
            case ResourceId.SequencesCompleted: return runner != null ? runner.CompletedCount : 0;
            default: return 0f;
        }
    }

    public string DisplayName(ResourceId id)
    {
        switch (id)
        {
            case ResourceId.Combo: return "Combo";
            case ResourceId.MaxCombo: return "Max Combo";
            case ResourceId.UltimateMeter: return "Ultimate Meter %";
            case ResourceId.DamageDealt: return "Damage Dealt";
            case ResourceId.HitsLanded: return "Hits Landed";
            case ResourceId.PerfectHits: return "Perfect Hits";
            case ResourceId.ComboMultiplier: return "Combo Multiplier";
            case ResourceId.Score: return "Score";
            case ResourceId.UltimatesUsed: return "Ultimates Used";
            case ResourceId.FireCharge: return "Fire Charge";
            case ResourceId.WaterCharge: return "Water Charge";
            case ResourceId.EarthCharge: return "Earth Charge";
            case ResourceId.AirCharge: return "Air Charge";
            case ResourceId.SequencesCompleted: return "Sequences Completed";
            default: return id.ToString();
        }
    }

    /// <summary>Resets the tracker, meter, judge stats and everything owned here.</summary>
    public void ResetAll()
    {
        Cache();
        tracker.ResetAll();
        meter.ResetMeter();
        if (judge != null) judge.ResetStats();
        if (runner != null) runner.ResetState();
        hitsLanded = 0;
        score = 0f;
        ultimatesUsed = 0;
        for (int i = 0; i < charges.Length; i++) charges[i] = 0f;
        Publish();
    }

    /// <summary>Sets every element charge to 0 (level liquidation).</summary>
    public void ClearCharges()
    {
        for (int i = 0; i < charges.Length; i++) charges[i] = 0f;
        Publish();
    }

    /// <summary>Applies a replicated score (see ComboStateHolder).</summary>
    public void ApplyScore(float value) { score = value; Publish(); }

    private void Publish()
    {
        for (int i = 0; i < AllIds.Length; i++)
        {
            float v = Get(AllIds[i]);
            if (!publishedValid || !Mathf.Approximately(v, published[i]))
            {
                published[i] = v;
                if (publishedValid) OnResourceChanged?.Invoke(AllIds[i], v);
            }
        }
        publishedValid = true;
    }
}

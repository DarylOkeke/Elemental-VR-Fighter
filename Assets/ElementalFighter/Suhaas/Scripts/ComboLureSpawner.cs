using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum LureType { Decoy, GreedyOrb, Mirror, LateBloom, SafeBait }

/// <summary>
/// Spawns bait targets ("lures") that tempt the player into a bad move. Lives on the Progression object of ComboTest.
/// One lure type is introduced per cleared threshold; lures only appear in free play (ProgressionStage.Idle).
/// </summary>
[DisallowMultipleComponent]
public class ComboLureSpawner : MonoBehaviour
{
    [Tooltip("Fixed spawn slots, local to the player rig (z = forward). Chosen to stay clear of the chart targets and the HUD.")]
    [SerializeField] private Vector3[] slots =
    {
        new Vector3(-1.6f, 3.0f, 3.4f), new Vector3(2.5f, 1.0f, 3.3f),
        new Vector3(-2.4f, 2.8f, 3.6f), new Vector3(3.2f, 0.6f, 4.5f)
    };
    [SerializeField, Min(1f)] private float lifetime = 6f;
    [SerializeField, Min(0f)] private float minGapSeconds = 8f;
    [Tooltip("Calm-down after a reveal / sandbox before the first lure of free play.")]
    [SerializeField, Min(0f)] private float settleSeconds = 4f;
    [SerializeField, Min(0.05f)] private float fadeSeconds = 0.5f;
    [SerializeField, Range(0.01f, 1f)] private float lateBloomDamageScale = 0.1f;
    [SerializeField, Range(0.05f, 0.5f)] private float lateBloomWindowFraction = 0.25f;

    public event Action<LureType> OnLureSpawned;
    public event Action<LureType> OnLureTaken;
    /// <summary>Raised when a lure expired untouched.</summary>
    public event Action<LureType> OnLureAvoided;

    /// <summary>The lure that is alive and hittable, or null.</summary>
    public ComboLure Current { get { return current != null && current.IsHittable ? current : null; } }
    public int AvoidedCount { get; private set; }
    public int TakenCount { get; private set; }

    private ComboProgression progression;
    private ComboTracker tracker;
    private ComboSequenceRunner runner;
    private ComboLure current;
    private float nextAllowed;
    private float nextMirrorRefresh;
    private int cursor;
    private int slotCursor = -1;
    private ProgressionStage prevStage = ProgressionStage.Idle;
    private InputAction debugKey;
    private Material baseMaterial;

    public static string DisplayName(LureType t)
    {
        switch (t)
        {
            case LureType.Decoy: return "Decoy";
            case LureType.GreedyOrb: return "Greedy Orb";
            case LureType.Mirror: return "Mirror";
            case LureType.LateBloom: return "Late Bloom";
            default: return "Safe Bait";
        }
    }

    /// <summary>Type introduced by clearing threshold thresholdIndex (0-based); the last type is reused after 5.</summary>
    public static LureType LureTypeFor(int thresholdIndex)
    {
        return (LureType)Mathf.Clamp(thresholdIndex, 0, 4);
    }

    private void Awake()
    {
        progression = FindAnyObjectByType<ComboProgression>();
        tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null) runner = tracker.GetComponent<ComboSequenceRunner>();
    }

    private void OnEnable()
    {
        if (progression != null)
        {
            progression.OnThresholdCleared += HandleThresholdCleared;
            progression.OnPhaseChanged += HandlePhaseChanged;
        }
        debugKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/l");
        debugKey.performed += OnDebugKey;
        debugKey.Enable();
    }

    private void OnDisable()
    {
        if (progression != null)
        {
            progression.OnThresholdCleared -= HandleThresholdCleared;
            progression.OnPhaseChanged -= HandlePhaseChanged;
        }
        if (debugKey != null) { debugKey.Disable(); debugKey.Dispose(); debugKey = null; }
        DespawnNow();
    }

    private void OnDebugKey(InputAction.CallbackContext c) { if (!ComboPause.IsPaused) DebugSpawnNext(); }
    private void HandleThresholdCleared(int index) { DespawnNow(); }

    private void HandlePhaseChanged(int phase)
    {
        if (progression != null && progression.ClearedCount == 0) ResetState();
    }

    /// <summary>Removes the lure and zeroes the counters and the type cycle (used by Restart / Home).</summary>
    public void ResetState()
    {
        DespawnNow();
        AvoidedCount = TakenCount = 0;
        cursor = 0;
        nextAllowed = 0f;
    }

    // ---------------------------------------------------------------- loop

    private void Update()
    {
        if (progression == null || tracker == null || ComboPause.IsPaused) return;
        if (ComboScoreScreen.IsOpen) { if (current != null) DespawnNow(); return; }   // nothing behind the modal score card
        ProgressionStage stage = progression.Stage;
        if (stage != prevStage)
        {
            if (stage != ProgressionStage.Idle) DespawnNow();                    // never during a reveal or sandbox
            else nextAllowed = Mathf.Max(nextAllowed, Time.time + settleSeconds); // free play again
            prevStage = stage;
        }
        if (stage != ProgressionStage.Idle) return;

        if (current != null && current.IsHittable)
        {
            if (current.Type == LureType.Mirror && Time.time >= nextMirrorRefresh)
            {
                nextMirrorRefresh = Time.time + 0.2f;
                current.SetShown(Opposite(NeededElement()));
            }
            if (current.TimeLeft <= 0f) Expire();
            return;
        }
        if (progression.ClearedCount > 0 && Time.time >= nextAllowed) TryAutoSpawn();
    }

    private List<LureType> Pool()
    {
        var pool = new List<LureType>();
        int n = Mathf.Min(progression.ClearedCount, progression.ThresholdCount);
        for (int i = 0; i < n; i++)
        {
            LureType t = LureTypeFor(i);
            if (!pool.Contains(t)) pool.Add(t);
        }
        return pool;
    }

    private bool Eligible(LureType t)
    {
        switch (t)
        {
            case LureType.GreedyOrb: return tracker.CurrentCombo >= 2;                       // appears mid-combo
            case LureType.LateBloom: return tracker.CurrentCombo > 0 && tracker.WindowRemaining01 < lateBloomWindowFraction;
            case LureType.Mirror: return AnySequenceInProgress();
            default: return true;
        }
    }

    private bool AnySequenceInProgress()
    {
        if (runner == null || !runner.Enabled) return false;
        foreach (ComboSequenceRunner.SequenceState st in runner.ActiveSequences) if (st.Progress > 0) return true;
        return false;
    }

    private void TryAutoSpawn()
    {
        List<LureType> pool = Pool();
        for (int k = 0; k < pool.Count; k++)
        {
            int idx = (cursor + k) % pool.Count;
            if (!Eligible(pool[idx])) continue;
            cursor = idx + 1;
            Spawn(pool[idx]);
            return;
        }
    }

    /// <summary>Debug (L): spawns the next lure type at once, ignoring the gap and the per-type conditions.</summary>
    public void DebugSpawnNext()
    {
        if (progression == null || tracker == null) return;
        if (progression.ClearedCount <= 0) { progression.NotifyLockedMessage("Clear a mastery threshold first"); return; }
        if (progression.Stage != ProgressionStage.Idle) { progression.NotifyLockedMessage("Finish the reveal / sandbox first"); return; }
        List<LureType> pool = Pool();
        if (pool.Count == 0) return;
        LureType t = pool[cursor % pool.Count];
        cursor++;
        DespawnNow();
        Spawn(t);
    }

    // ---------------------------------------------------------------- spawn / despawn

    private void Spawn(LureType type)
    {
        Transform rig = tracker.Owner != null ? tracker.Owner.transform : transform;
        if (slots == null || slots.Length == 0) slots = new[] { new Vector3(0f, 2f, 3f) };
        slotCursor = (slotCursor + 1) % slots.Length;

        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Lure_" + type;
        go.transform.SetParent(rig, false);
        go.transform.localPosition = slots[slotCursor];
        go.transform.localScale = Vector3.one * 0.45f;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.GetComponent<Renderer>().sharedMaterial = GetBaseMaterial();

        ElementType shown = ElementType.Fire;
        Color body, outline;
        switch (type)
        {
            case LureType.Decoy: body = new Color(1f, 0.82f, 0.15f); outline = new Color(1f, 0.2f, 0.1f); break;
            case LureType.GreedyOrb: body = new Color(1f, 0.6f, 0.1f); outline = new Color(1f, 1f, 0.5f); break;
            case LureType.Mirror:
                shown = Opposite(NeededElement()); body = ComboLure.ElementColor(shown); outline = new Color(0.4f, 1f, 1f); break;
            case LureType.LateBloom: body = new Color(0.95f, 0.45f, 0.85f); outline = new Color(1f, 0.2f, 0.8f); break;
            default: body = new Color(1f, 0.78f, 0.2f); outline = new Color(1f, 0.45f, 0.15f); break; // Safe Bait looks like a Decoy
        }
        current = go.AddComponent<ComboLure>();
        current.Begin(this, type, lifetime, body, outline, shown);
        nextMirrorRefresh = Time.time + 0.2f;
        nextAllowed = Time.time + lifetime + minGapSeconds;
        OnLureSpawned?.Invoke(type);
    }

    private Material GetBaseMaterial()
    {
        if (baseMaterial != null) return baseMaterial;
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) { baseMaterial = new Material(Shader.Find("Sprites/Default")); return baseMaterial; }
        baseMaterial = new Material(sh);
        baseMaterial.SetFloat("_Surface", 1f);
        baseMaterial.SetFloat("_Blend", 0f);
        baseMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        baseMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        baseMaterial.SetFloat("_ZWrite", 0f);
        baseMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        baseMaterial.SetOverrideTag("RenderType", "Transparent");
        baseMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return baseMaterial;
    }

    /// <summary>Removes the current lure with a quick fade and no avoided / taken count.</summary>
    private void DespawnNow()
    {
        if (current != null) current.BeginFade(0.2f);
        current = null;
    }

    private void Expire()
    {
        LureType t = current.Type;
        current.BeginFade(fadeSeconds);
        current = null;
        nextAllowed = Time.time + minGapSeconds;
        AvoidedCount++;
        OnLureAvoided?.Invoke(t);
    }

    // ---------------------------------------------------------------- hits

    /// <summary>Called by a lure when the player hits it (via the trainer, or any IDamageable source).</summary>
    public void HandleLureHit(ComboLure lure, ElementType element, float amount)
    {
        if (lure != current || tracker == null) return;
        LureType t = lure.Type;
        bool taken = true;
        switch (t)
        {
            case LureType.Decoy:
                tracker.RegisterWhiff();                    // counts as a whiff, breaks the combo
                break;
            case LureType.GreedyOrb:
                tracker.ResetCombo();                       // ends the combo, gives nothing
                break;
            case LureType.Mirror:
                if (element != NeededElement() && runner != null) runner.FailActiveSequences();
                else taken = false;                         // the right element is harmless
                break;
            case LureType.LateBloom:                        // a real but low-value hit
                CombatEvents.RaiseHit(new HitEvent(tracker.Owner, lure.gameObject, element, amount * lateBloomDamageScale));
                break;
            default:
                taken = false;                              // Safe Bait: harmless
                break;
        }
        lure.BeginFade(0.3f);
        current = null;
        nextAllowed = Time.time + minGapSeconds;
        if (!taken) return;
        TakenCount++;
        OnLureTaken?.Invoke(t);
    }

    // ---------------------------------------------------------------- helpers

    public static ElementType Opposite(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return ElementType.Water;
            case ElementType.Water: return ElementType.Fire;
            case ElementType.Earth: return ElementType.Air;
            default: return ElementType.Earth;
        }
    }

    /// <summary>Element the active sequence step wants (the tracker's last element when no step names one).</summary>
    public ElementType NeededElement()
    {
        ElementType fallback = tracker != null ? tracker.LastElement : ElementType.Fire;
        if (runner == null || !runner.Enabled || runner.ActiveSequences.Count == 0) return fallback;
        ComboSequenceRunner.SequenceState best = null;
        foreach (ComboSequenceRunner.SequenceState st in runner.ActiveSequences)
            if (st.Progress > 0 && (best == null || st.Progress > best.Progress)) best = st;
        ChartStep step = null;
        if (best != null) step = best.Sequence.steps[best.Progress];
        else if (runner.FocusSequence != null && runner.FocusSequence.steps.Length > 0) step = runner.FocusSequence.steps[0];
        if (step == null || step.IsAnyElement) return fallback;
        ElementType parsed;
        return Enum.TryParse(step.element, true, out parsed) ? parsed : fallback;
    }

    private void OnDestroy() { if (baseMaterial != null) Destroy(baseMaterial); }
}

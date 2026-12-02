using System;

public enum PracticeTrialResult
{
    Ready,
    Running,
    Cleared,
    KnockedOut,
    TimedOut
}

public sealed class PracticeTrialStats
{
    public const float MaxStamina = 100f;
    public const float DashCost = 40f;
    public const float Duration = 30f;
    public const int DodgeGoal = 4;
    private const float RecoveryDelay = 1f;
    private const float RecoveryPerSecond = 22f;

    private float recoveryWait;

    public PracticeTrialResult Result { get; private set; }
    public bool IsRunning => Result == PracticeTrialResult.Running;
    public float TimeLeft { get; private set; } = Duration;
    public float Stamina { get; private set; } = MaxStamina;
    public bool CanAffordDash => Stamina >= DashCost;
    public int Dodges { get; private set; }
    public int Hits { get; private set; }
    public int DashesUsed { get; private set; }
    public float DamageTaken { get; private set; }

    public void Reset()
    {
        Result = PracticeTrialResult.Ready;
        TimeLeft = Duration;
        Stamina = MaxStamina;
        recoveryWait = 0f;
        Dodges = 0;
        Hits = 0;
        DashesUsed = 0;
        DamageTaken = 0f;
    }

    public void StartRun()
    {
        Reset();
        Result = PracticeTrialResult.Running;
    }

    public void Tick(float deltaTime)
    {
        if (!IsRunning || !(deltaTime > 0f) || float.IsInfinity(deltaTime)) return;

        float step = Math.Min(deltaTime, TimeLeft);
        TimeLeft -= step;
        float recoveringFor = Math.Max(0f, step - recoveryWait);
        recoveryWait = Math.Max(0f, recoveryWait - step);
        Stamina = Math.Min(MaxStamina, Stamina + recoveringFor * RecoveryPerSecond);

        if (TimeLeft <= 0f) Result = PracticeTrialResult.TimedOut;
    }

    public bool TrySpendDash()
    {
        // free practice keeps the original dash behavior
        if (Result == PracticeTrialResult.Ready) return true;
        if (!IsRunning || !CanAffordDash) return false;

        Stamina -= DashCost;
        recoveryWait = RecoveryDelay;
        DashesUsed++;
        return true;
    }

    public void RecordHit(float damage)
    {
        if (!IsRunning || !(damage > 0f) || float.IsInfinity(damage)) return;
        Hits++;
        DamageTaken += damage;
    }

    public void RecordDodge()
    {
        if (!IsRunning) return;
        Dodges++;
        if (Dodges >= DodgeGoal) Result = PracticeTrialResult.Cleared;
    }

    public void RecordKO()
    {
        if (IsRunning) Result = PracticeTrialResult.KnockedOut;
    }
}

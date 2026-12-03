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
    public const int CountdownStart = 5;
    public const int DodgeGoal = 4;
    private const float RecoveryDelay = 1f;
    private const float RecoveryPerSecond = 22f;
    public const float MaxWard = 100f;
    public const float BlockCost = 35f;
    public const int MaxKits = 2;
    private float wardWait;

    private float recoveryWait;

    public PracticeTrialResult Result { get; private set; }
    public bool IsRunning => Result == PracticeTrialResult.Running;
    public float TimeLeft { get; private set; } = Duration;
    public float Stamina { get; private set; } = MaxStamina;
    public bool CanAffordDash => Stamina >= DashCost;
    public int Dodges { get; private set; }
    public int Hits { get; private set; }
    public float Ward { get; private set; } = MaxWard;
    public int RepairKits { get; private set; } = MaxKits;
    public int Focus { get; private set; }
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
        Ward = MaxWard;
        wardWait = 0f;
        RepairKits = MaxKits;
        Focus = 0;
        DashesUsed = 0;
        DamageTaken = 0f;
    }

    public void StartRun()
    {
        Reset();
        Result = PracticeTrialResult.Running;
    }

    public int CountdownSecond(float previousTime)
    {
        if (!IsRunning || !(TimeLeft > 0f) || TimeLeft > CountdownStart) return 0;
        int second = (int)Math.Ceiling(TimeLeft);
        // if a frame skips a number, play only the one currently on screen
        return previousTime > second ? second : 0;
    }


    public void Tick(float deltaTime)
    {
        if (!IsRunning || !(deltaTime > 0f) || float.IsInfinity(deltaTime)) return;

        float step = Math.Min(deltaTime, TimeLeft);
        TimeLeft -= step;
        float recoveringFor = Math.Max(0f, step - recoveryWait);
        recoveryWait = Math.Max(0f, recoveryWait - step);
        Stamina = Math.Min(MaxStamina, Stamina + recoveringFor * RecoveryPerSecond);

        float wardRecovery = Math.Max(0f, step - wardWait);
        wardWait = Math.Max(0f, wardWait - step);
        Ward = Math.Min(MaxWard, Ward + wardRecovery * 18f);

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

    public bool TryBlock()
    {
        if (!IsRunning || Ward < BlockCost) return false;
        Ward -= BlockCost;
        wardWait = 1.5f;
        return true;
    }

    public bool TryUseKit(bool needsHealing)
    {
        if (!IsRunning || !needsHealing || RepairKits == 0) return false;
        RepairKits--;
        return true;
    }

    public bool TryTradeFocus()
    {
        if (!IsRunning || Focus == 0 || RepairKits >= MaxKits) return false;
        Focus--;
        RepairKits++;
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
        Focus++;
        if (Dodges >= DodgeGoal) Result = PracticeTrialResult.Cleared;
    }

    public void RecordKO()
    {
        if (IsRunning) Result = PracticeTrialResult.KnockedOut;
    }
}

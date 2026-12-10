public static class UltimateState
{
    public static bool IsAnyUltimateActive { get; private set; }
    public static bool IsBendingDisabled { get; private set; }
    public static ElementType ActiveElement { get; private set; }

    /// <summary>Optional permission check. The multiplayer arena sets it so an ultimate needs a full ultimate meter. Null = always allowed.</summary>
    public static System.Func<ElementType, bool> Gate;

    public static bool TryBeginUltimate(ElementType element, bool disableBendingImmediately = true)
    {
        if (IsAnyUltimateActive)
        {
            return false;
        }

        if (Gate != null && !Gate(element))
        {
            return false;
        }

        IsAnyUltimateActive = true;
        IsBendingDisabled = disableBendingImmediately;
        ActiveElement = element;
        return true;
    }

    public static void SetBendingDisabled(bool disabled)
    {
        if (IsAnyUltimateActive)
        {
            IsBendingDisabled = disabled;
        }
    }

    public static void EndUltimate(ElementType element)
    {
        if (IsAnyUltimateActive && ActiveElement == element)
        {
            IsAnyUltimateActive = false;
            IsBendingDisabled = false;
        }
    }

    public static void ForceReset()
    {
        IsAnyUltimateActive = false;
        IsBendingDisabled = false;
    }
}
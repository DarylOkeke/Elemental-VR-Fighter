using System;

/// <summary>Plain serializable snapshot of the combo/ultimate state, for syncing over the network.</summary>
[Serializable]
public struct ComboState
{
    public int combo;
    public int maxCombo;
    public float meter;
    public float totalDamage;
    public float score;
}

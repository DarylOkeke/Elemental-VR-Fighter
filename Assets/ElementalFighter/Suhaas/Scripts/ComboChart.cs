using System;

/// <summary>Plain data classes for JsonUtility. See Charts/*.json.</summary>
[Serializable]
public class ChartData
{
    public string name;
    public ChartTarget[] targets;
    public ChartSequence[] sequences;
}

[Serializable]
public class ChartTarget
{
    public int index;
    public string label;
    /// <summary>[x, y, z] in the player rig's local space (z = forward).</summary>
    public float[] position;
}

[Serializable]
public class ChartSequence
{
    public string name;
    public int bonusCombo;
    public float bonusMeter;
    public ChartStep[] steps;
}

[Serializable]
public class ChartStep
{
    /// <summary>Fire, Water, Earth, Air or Any.</summary>
    public string element;
    /// <summary>Target index, or -1 for any target.</summary>
    public int target = -1;
    /// <summary>Max seconds allowed since the previous step (ignored for step 1). 0 = no limit.</summary>
    public float timeLimit;

    public bool IsAnyElement
    {
        get { return string.IsNullOrEmpty(element) || string.Equals(element, "Any", StringComparison.OrdinalIgnoreCase); }
    }

    public bool MatchesElement(ElementType e)
    {
        if (IsAnyElement) return true;
        ElementType parsed;
        return Enum.TryParse(element, true, out parsed) && parsed == e;
    }
}

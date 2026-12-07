using System;
using UnityEngine;

/// <summary>Timing windows for combos and hit judgement. A larger toleranceScale makes every window more forgiving.</summary>
public class ComboTuning : MonoBehaviour
{
    public const float MinScale = 0.5f;
    public const float MaxScale = 2f;

    [SerializeField, Min(0.01f)] private float comboWindow = 3f;
    [SerializeField, Min(0.01f)] private float perfectWindow = 1f;
    [SerializeField, Min(0.01f)] private float goodWindow = 2f;
    [SerializeField, Range(MinScale, MaxScale)] private float toleranceScale = 1f;

    public event Action OnChanged;

    public float ToleranceScale => toleranceScale;
    public float ScaledComboWindow => comboWindow * toleranceScale;
    public float ScaledPerfectWindow => perfectWindow * toleranceScale;
    public float ScaledGoodWindow => goodWindow * toleranceScale;

    public void SetToleranceScale(float scale)
    {
        scale = Mathf.Clamp(scale, MinScale, MaxScale);
        if (Mathf.Approximately(scale, toleranceScale)) return;
        toleranceScale = scale;
        OnChanged?.Invoke();
    }

    private void OnValidate()
    {
        toleranceScale = Mathf.Clamp(toleranceScale, MinScale, MaxScale);
    }
}

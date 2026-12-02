using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A pause-menu on/off switch with a check box.</summary>
public class ComboMenuToggle : ComboMenuWidget
{
    [SerializeField] private Image checkMark;

    public event Action<bool> Changed;
    public bool Value { get; private set; }

    public void SetValueWithoutNotify(bool v) { Value = v; ShowMark(); }

    public override void Activate()
    {
        Value = !Value;
        ShowMark();
        Changed?.Invoke(Value);
    }

    protected override void OnEnable() { base.OnEnable(); ShowMark(); }

    private void ShowMark() { if (checkMark != null) checkMark.enabled = Value; }
}

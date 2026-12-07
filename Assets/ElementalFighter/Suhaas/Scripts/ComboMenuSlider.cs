using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A pause-menu slider. The widget rect is the whole row; the handle follows the pointer's x position.</summary>
public class ComboMenuSlider : ComboMenuWidget
{
    [SerializeField] private float min = 0.5f;
    [SerializeField] private float max = 2f;
    [SerializeField] private float step = 0.1f;
    [SerializeField] private RectTransform fill;      // anchored 0..t of the track
    [SerializeField] private RectTransform handle;    // anchored at t
    [SerializeField] private float edgePadding = 24f;

    public event Action<float> Changed;
    public float Value { get; private set; }
    public float Min { get { return min; } }
    public float Max { get { return max; } }
    public override bool IsDraggable { get { return true; } }

    public void SetValueWithoutNotify(float v)
    {
        Value = Snap(v);
        UpdateVisual();
    }

    public void SetValue(float v)
    {
        float s = Snap(v);
        if (Mathf.Approximately(s, Value)) return;
        Value = s;
        UpdateVisual();
        Changed?.Invoke(Value);
    }

    public override void DragTo(Vector3 worldPoint)
    {
        Rect r = RectTransform.rect;
        float x = RectTransform.InverseTransformPoint(worldPoint).x;
        float t = Mathf.InverseLerp(r.xMin + edgePadding, r.xMax - edgePadding, x);
        SetValue(Mathf.Lerp(min, max, t));
    }

    public override void Nudge(float fraction) { SetValue(Value + fraction * (max - min)); }

    private float Snap(float v)
    {
        v = Mathf.Clamp(v, min, max);
        if (step > 0f) v = Mathf.Clamp(Mathf.Round((v - min) / step) * step + min, min, max);
        return v;
    }

    protected override void OnEnable() { base.OnEnable(); UpdateVisual(); }

    private void UpdateVisual()
    {
        float t = Mathf.InverseLerp(min, max, Value);
        if (fill != null) fill.anchorMax = new Vector2(t, fill.anchorMax.y);
        if (handle != null) handle.anchorMin = handle.anchorMax = new Vector2(t, handle.anchorMin.y);
    }
}

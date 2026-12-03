using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Base of the pause-menu widgets. There is no EventSystem: ComboPointer intersects its ray with the menu plane and
/// asks each widget's RectTransform whether it contains the hit point.
/// </summary>
public abstract class ComboMenuWidget : MonoBehaviour
{
    [SerializeField] protected Image background;
    [SerializeField] protected Text label;
    [SerializeField] protected Color normalColor = new Color(0.12f, 0.14f, 0.22f, 1f);
    [SerializeField] protected Color highlightColor = new Color(0.16f, 0.42f, 0.95f, 1f);
    [SerializeField] protected Color pressedColor = new Color(1f, 0.78f, 0.15f, 1f);

    public RectTransform RectTransform { get { return (RectTransform)transform; } }
    public bool IsHighlighted { get; private set; }
    public bool IsPressed { get; private set; }
    /// <summary>True for widgets that follow the pointer while the button is held (sliders).</summary>
    public virtual bool IsDraggable { get { return false; } }

    /// <summary>Wires a widget built in code (the panels of part 7A): background image and label text.</summary>
    public void Setup(Image bg, Text lbl) { background = bg; label = lbl; ApplyVisual(); }

    public virtual void Activate() { }
    public virtual void DragTo(Vector3 worldPoint) { }
    /// <summary>Keyboard Left / Right: fraction of the range (sliders only).</summary>
    public virtual void Nudge(float fraction) { }

    public void SetHighlight(bool on) { if (IsHighlighted != on) { IsHighlighted = on; ApplyVisual(); } }
    /// <summary>Raised when a pressed widget is released (sliders use it to save their value).</summary>
    public event Action<ComboMenuWidget> Released;

    public void SetPressed(bool on)
    {
        if (IsPressed == on) return;
        IsPressed = on;
        ApplyVisual();
        if (!on) Released?.Invoke(this);
    }

    protected virtual void OnEnable() { ApplyVisual(); }

    protected virtual void ApplyVisual()
    {
        if (background != null) background.color = IsPressed ? pressedColor : IsHighlighted ? highlightColor : normalColor;
        if (label != null) label.color = IsPressed ? Color.black : Color.white;
    }
}

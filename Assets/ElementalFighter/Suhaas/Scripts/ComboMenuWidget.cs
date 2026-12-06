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

    /// <summary>True for the background / label graphics this widget colours itself (the theme tags skip them).</summary>
    public bool OwnsVisual(Graphic g) { return g != null && (g == background || g == label); }
    /// <summary>A selected option of a group (the text size buttons): drawn differently from the hover highlight.</summary>
    public bool Selected { get { return selected; } set { if (selected == value) return; selected = value; ApplyVisual(); } }
    private bool selected;
    private Outline outline;
    public RectTransform RectTransform { get { return (RectTransform)transform; } }
    public bool IsHighlighted { get; private set; }
    public bool IsPressed { get; private set; }
    /// <summary>True for widgets that follow the pointer while the button is held (sliders).</summary>
    public virtual bool IsDraggable { get { return false; } }

    /// <summary>Wires a widget built in code (the panels of part 7A): background image and label text.</summary>
    public void Setup(Image bg, Text lbl) { background = bg; label = lbl; ApplyVisual(); }

    public virtual void Activate() { }
    /// <summary>Keyboard Left / Right on a non-slider widget (the text size selector).</summary>
    public virtual void Step(int dir) { }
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

    protected virtual void OnEnable() { ComboAccessibility.Changed += ApplyVisual; ApplyVisual(); }
    protected virtual void OnDisable() { ComboAccessibility.Changed -= ApplyVisual; }

    protected virtual void ApplyVisual()
    {
        if (ComboTheme.HighContrast)
        {
            // black button, bright yellow border; hover = yellow with black text; pressed = white; selected = cyan
            Color bg = IsPressed ? ComboTheme.White : IsHighlighted ? ComboTheme.Yellow : selected ? ComboTheme.Cyan : ComboTheme.Black;
            bool dark = IsPressed || IsHighlighted || selected;
            if (background != null)
            {
                background.color = bg;
                if (outline == null) { outline = background.GetComponent<Outline>(); if (outline == null) outline = background.gameObject.AddComponent<Outline>(); }
                outline.effectColor = ComboTheme.Yellow; outline.effectDistance = new Vector2(3f, -3f); outline.enabled = true;
            }
            if (label != null) label.color = dark ? Color.black : Color.white;
            return;
        }
        if (outline != null) outline.enabled = false;
        if (background != null) background.color = IsPressed ? pressedColor : IsHighlighted ? highlightColor : selected ? new Color(0.14f, 0.55f, 0.3f, 1f) : normalColor;
        if (label != null) label.color = IsPressed ? Color.black : Color.white;
    }
}

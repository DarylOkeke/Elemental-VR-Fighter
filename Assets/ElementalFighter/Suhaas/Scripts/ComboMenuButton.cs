using System;

/// <summary>A pause-menu button: fires Clicked when the pointer is released over it (or Enter on the highlighted one).</summary>
public class ComboMenuButton : ComboMenuWidget
{
    public event Action Clicked;

    public string Text
    {
        get { return label != null ? label.text : ""; }
        set { if (label != null) label.text = value; }
    }

    public override void Activate() { Clicked?.Invoke(); }
}

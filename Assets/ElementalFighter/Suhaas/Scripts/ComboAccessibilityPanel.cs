using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Modal ACCESSIBILITY panel opened from the pause menu (same style and place as the Achievements panel): High contrast toggle,
/// Text size (three buttons, the active one highlighted), Simplified text toggle and Close. Mouse, keyboard (Up / Down + Enter,
/// Left / Right on the size buttons) and the headset laser all work; Esc / right B go back to the menu. The game stays paused.
/// </summary>
[DisallowMultipleComponent]
public class ComboAccessibilityPanel : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    // 1.2 x 0.64 m at 1.6 m from the head: about 41 degrees wide (the Achievements panel is 30 at 2.2 m), top edge under 14.5 degrees
    public static readonly Vector3 LocalPosition = new Vector3(0f, 1.7f, 1.6f);
    public static readonly Vector2 CardPixels = new Vector2(1200f, 640f);
    public const float CardScale = 0.001f;
    public const float MaxZoom = 1.25f;   // a bigger text size grows the fonts beyond this, not the panel

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Soft = new Color(0.7f, 0.8f, 1f);

    private GameObject card;
    private CanvasGroup group;
    private Text header, sizeLabel, sample, footer;
    private ComboMenuButton contrastBtn, simpleBtn, closeBtn;
    private readonly ComboMenuButton[] sizeBtns = new ComboMenuButton[3];
    private readonly List<ComboMenuWidget> widgets = new List<ComboMenuWidget>();
    private ComboTracker tracker;
    private ComboPointer pointer;
    private Action onClosed;
    private InputAction backKey;

    private void Start() { if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>(); }

    private void OnEnable()
    {
        ComboAccessibility.Changed += Refresh;
        backKey = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/secondaryButton");   // right B
        backKey.performed += c => { if (IsOpen) Close(); };
        backKey.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= Refresh;
        if (backKey != null) { backKey.Disable(); backKey.Dispose(); backKey = null; }
        if (IsOpen) { IsOpen = false; if (pointer != null) pointer.End(); if (card != null) card.SetActive(false); }
    }

    public void Open(ComboPointer menuPointer, Action closed)
    {
        if (card == null) Build();
        pointer = menuPointer; onClosed = closed;
        IsOpen = true;
        card.SetActive(true);
        group.alpha = 1f;
        Refresh();
        if (pointer != null) { pointer.Begin(card.transform, widgets); pointer.ArrowNavigation = true; pointer.Highlight(contrastBtn); }
    }

    /// <summary>Close button / Esc / right B: back to the pause menu.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        if (pointer != null) pointer.End();
        if (card != null) card.SetActive(false);
        Action cb = onClosed; onClosed = null;
        if (cb != null) cb();
    }

    // ---------------------------------------------------------------- content

    private static string Check(bool on) { return on ? "[X] " : "[  ] "; }

    private void Refresh()
    {
        if (card == null) return;
        header.text = "ACCESSIBILITY";
        contrastBtn.Text = Check(ComboAccessibility.HighContrast) + "High contrast: " + (ComboAccessibility.HighContrast ? "ON" : "OFF");
        simpleBtn.Text = Check(ComboAccessibility.SimplifiedText) + "Simplified text: " + (ComboAccessibility.SimplifiedText ? "ON" : "OFF");
        sizeLabel.text = "Text size";
        for (int i = 0; i < 3; i++)
        {
            bool active = (int)ComboAccessibility.TextSize == i;
            sizeBtns[i].Selected = active;
            sizeBtns[i].Text = (active ? "> " : "") + ComboAccessibility.SizeNames[i] + (active ? " <" : "");
        }
        sample.text = ComboText.Simple ? "Sample: Hit fire, then water." : "Sample: Land a Perfect hit to build your combo.";
        footer.text = ComboText.T(ComboHints.Headset ? "hint.accHeadset" : "hint.accKeys");
    }

    private void SetSize(int i) { ComboAccessibility.TextSize = (ComboTextSize)Mathf.Clamp(i, 0, 2); }

    // ---------------------------------------------------------------- construction

    private ComboMenuButton MakeButton(string name, Transform parent, float x, float y, float w, float h, int size)
    {
        RectTransform rt = ComboUiKit.Img(name, parent, x, y, w, h, new Color(0.12f, 0.14f, 0.22f, 1f));
        Text t = ComboUiKit.Txt("Label", rt, 0, 0, w, h, size, TextAnchor.MiddleCenter, Color.white, true);
        ComboMenuButton b = rt.gameObject.AddComponent<ComboMenuButton>();
        b.Setup(rt.GetComponent<Image>(), t);
        return b;
    }

    private void Build()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();   // Start has not run when the menu creates this panel and opens it at once
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        RectTransform rt = ComboUiKit.Card("AccessibilityPanel", parent, CardPixels, CardScale, LocalPosition, out group);
        card = rt.gameObject;
        ComboUiKit.Img("Border", rt, 0, 0, CardPixels.x, CardPixels.y, Gold);
        ComboUiKit.Img("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 0.97f));
        header = ComboUiKit.Txt("Header", rt, 24, 20, 1152, 60, 52, TextAnchor.MiddleCenter, Gold, true);

        // rows: 100 px buttons, 16 px gaps
        contrastBtn = MakeButton("HighContrast", rt, 24, 96, 1152, 100, 44);
        sizeLabel = ComboUiKit.Txt("SizeLabel", rt, 24, 212, 220, 100, 44, TextAnchor.MiddleLeft, Color.white, true);
        float[] sw = { 230f, 230f, 380f };
        float sx = 260f;
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            sizeBtns[i] = MakeButton("Size" + i, rt, sx, 212, sw[i], 100, 44);
            sx += sw[i] + 16f;
            sizeBtns[i].Clicked += () => SetSize(idx);
            sizeBtns[i].Stepped += dir => SetSize((int)ComboAccessibility.TextSize + dir);
        }
        simpleBtn = MakeButton("SimplifiedText", rt, 24, 328, 1152, 100, 44);
        sample = ComboUiKit.Txt("Sample", rt, 24, 444, 1152, 56, 36, TextAnchor.MiddleCenter, Soft, false);
        closeBtn = MakeButton("Close", rt, 24, 516, 260, 100, 44);
        closeBtn.Text = "Close";
        footer = ComboUiKit.Txt("Footer", rt, 300, 516, 876, 100, 36, TextAnchor.MiddleRight, Soft, false);

        contrastBtn.Clicked += () => ComboAccessibility.HighContrast = !ComboAccessibility.HighContrast;
        simpleBtn.Clicked += () => ComboAccessibility.SimplifiedText = !ComboAccessibility.SimplifiedText;
        closeBtn.Clicked += Close;

        widgets.Add(contrastBtn);
        foreach (ComboMenuButton b in sizeBtns) widgets.Add(b);
        widgets.Add(simpleBtn); widgets.Add(closeBtn);
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, true, MaxZoom);
        card.SetActive(false);
    }
}

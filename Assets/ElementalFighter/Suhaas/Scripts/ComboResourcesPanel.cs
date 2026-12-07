using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// "Show Resources" / F1: the 14 resources on one world-space card (1.5 x 0.9 m) 1.7 m in front of the head, in the comfort cone.
/// It is always built and shown, whatever input is in use: there is deliberately NO headset detection here (the old panel was
/// shown only when an XRHMD device was found, and the old OnGUI overlay does not render in a headset, so a headset that was
/// detected late, or not as an XRHMD, got nothing). Opened from the pause menu it replaces the menu (hidden behind it) and closing
/// it brings the menu back; opened with F1 outside the menu it just floats in front of the player.
/// Close: Close button (laser / mouse), F1, Esc, left Y or right B.
/// </summary>
[DisallowMultipleComponent]
public class ComboResourcesPanel : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    /// <summary>1.5 x 0.9 m, centred 1.7 m in front of the head and 0.05 m below it: top edge +13 degrees, bottom edge -16 degrees, width 48 degrees (read by the layout audit).</summary>
    public const float Distance = 1.7f, CenterBelowHead = 0.05f, CardScale = 0.001f;
    public static readonly Vector2 CardPixels = new Vector2(1500f, 900f);
    public const int SortingOrder = 500;   // above every other world canvas

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Soft = new Color(0.7f, 0.8f, 1f);
    private const int RowFont = 40, LineFont = 30, SmallFont = 28;

    private GameObject card;
    private Canvas canvas;
    private Text header, progress, access, debug;
    private ComboMenuButton closeBtn;
    private readonly Text[] names = new Text[14];
    private readonly Text[] values = new Text[14];
    private readonly List<ComboMenuWidget> widgets = new List<ComboMenuWidget>();
    private ComboResources resources;
    private ComboProgression progression;
    private ComboPointer pointer;
    private Action onClosed;
    private InputAction backKey;
    private float nextRefresh;

    /// <summary>The panel of this scene (created on first use).</summary>
    public static ComboResourcesPanel Ensure()
    {
        var p = FindAnyObjectByType<ComboResourcesPanel>(FindObjectsInactive.Include);
        if (p == null) p = new GameObject("ResourcesPanel").AddComponent<ComboResourcesPanel>();
        return p;
    }

    /// <summary>Closes the panel if it is open (Esc / left Y while it is showing).</summary>
    public static bool CloseIfOpen()
    {
        if (!IsOpen) return false;
        var p = FindAnyObjectByType<ComboResourcesPanel>();
        if (p != null) p.Close();
        return true;
    }

    private void OnEnable()
    {
        backKey = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/secondaryButton");   // right B
        backKey.performed += c => { if (IsOpen) Close(); };
        backKey.Enable();
    }

    private void OnDisable()
    {
        if (backKey != null) { backKey.Disable(); backKey.Dispose(); backKey = null; }
        if (IsOpen) { IsOpen = false; if (pointer != null) pointer.End(); if (card != null) card.SetActive(false); }
    }

    private void OnDestroy() { if (card != null) Destroy(card); }

    /// <summary>Shows the card. <paramref name="menuPointer"/> (optional) makes the laser / mouse work on the Close button; <paramref name="closed"/> runs after Close.</summary>
    public void Open(ComboPointer menuPointer, Action closed)
    {
        if (resources == null) resources = FindAnyObjectByType<ComboResources>();
        if (progression == null) progression = FindAnyObjectByType<ComboProgression>();
        if (card == null) Build();
        pointer = menuPointer; onClosed = closed;
        IsOpen = true;
        Place();
        card.SetActive(true);
        nextRefresh = 0f;
        Refresh();
        if (pointer != null) { pointer.Begin(card.transform, widgets); pointer.ArrowNavigation = false; pointer.Highlight(closeBtn); }
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        if (pointer != null) pointer.End();
        if (card != null) card.SetActive(false);
        ComboTrainer t = FindAnyObjectByType<ComboTrainer>();
        if (t != null) t.showDebug = false;
        Action cb = onClosed; onClosed = null;
        if (cb != null) cb();
    }

    private void Update()
    {
        if (!IsOpen || card == null) return;
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.1f;
        Refresh();
    }

    // In front of the head (yaw only), every time it opens; the head, not the rig, so it is right whichever way the player faces.
    private void Place()
    {
        Camera cam = Camera.main;
        Vector3 head = cam != null ? cam.transform.position : new Vector3(0f, ComboTheme.HeadLocal.y, 0f);
        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
        Vector3 flat = new Vector3(fwd.x, 0f, fwd.z);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.ProjectOnPlane(cam != null ? cam.transform.up : Vector3.up, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
        flat.Normalize();
        Transform t = card.transform;
        t.position = head + flat * Distance + Vector3.down * CenterBelowHead;
        t.rotation = Quaternion.LookRotation(flat, Vector3.up);
    }

    // ---------------------------------------------------------------- content

    public static string ShortName(ResourceId id)
    {
        switch (id)
        {
            case ResourceId.MaxCombo: return "Max combo";
            case ResourceId.UltimateMeter: return "Ultimate %";
            case ResourceId.DamageDealt: return "Damage";
            case ResourceId.HitsLanded: return "Hits";
            case ResourceId.PerfectHits: return "Perfect";
            case ResourceId.ComboMultiplier: return "Multiplier";
            case ResourceId.UltimatesUsed: return "Ultimates";
            case ResourceId.FireCharge: return ComboTheme.ElementLabel(0);
            case ResourceId.WaterCharge: return ComboTheme.ElementLabel(1);
            case ResourceId.EarthCharge: return ComboTheme.ElementLabel(2);
            case ResourceId.AirCharge: return ComboTheme.ElementLabel(3);
            case ResourceId.SequencesCompleted: return "Sequences";
            default: return id.ToString();
        }
    }

    private void Refresh()
    {
        if (card == null) return;
        header.text = "RESOURCES";
        var all = (ResourceId[])Enum.GetValues(typeof(ResourceId));
        for (int i = 0; i < names.Length && i < all.Length; i++)
        {
            ResourceId id = all[i];
            names[i].text = ShortName(id);
            if (resources == null) { values[i].text = "-"; continue; }
            float v = resources.Get(id);
            values[i].text = id == ResourceId.ComboMultiplier ? "x" + v.ToString("F1")
                           : v.ToString(Mathf.Approximately(v, Mathf.Round(v)) ? "F0" : "F1");
        }
        progress.text = progression != null ? "Mastery " + progression.ClearedCount + "/" + progression.ThresholdCount + "   |   " + progression.Stage : "";
        access.text = "Access: " + (ComboAccessibility.HighContrast ? "contrast" : "-") + ", " + ComboAccessibility.SizeName + ", " + (ComboAccessibility.SimplifiedText ? "simple" : "-") + " (F10)";
        Camera cam = Camera.main;
        debug.text = "Face: " + ComboFace.CurrentName + "    Head y " + (cam != null ? cam.transform.position.y.ToString("0.00") : "-");
        closeBtn.Text = "Close";
    }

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
        var go = new GameObject("ResourcesCard", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;           // drawn after the other world canvases
        canvas.sortingOrder = SortingOrder;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var group = go.GetComponent<CanvasGroup>();
        group.interactable = false; group.blocksRaycasts = false;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = CardPixels;
        rt.localScale = Vector3.one * CardScale;
        rt.pivot = new Vector2(0.5f, 0.5f);
        card = go;

        ComboUiKit.Img("Border", rt, 0, 0, CardPixels.x, CardPixels.y, Gold);
        ComboUiKit.Img("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 1f));
        header = ComboUiKit.Txt("Header", rt, 24, 14, 1452, 70, 52, TextAnchor.MiddleCenter, Gold, true);

        // two columns of seven rows: name left, value right (rows 80 px high on an 84 px pitch: the biggest text size still fits)
        for (int i = 0; i < 14; i++)
        {
            int col = i < 7 ? 0 : 1, row = i < 7 ? i : i - 7;
            float x = col == 0 ? 40f : 780f, y = 96f + row * 84f;
            names[i] = ComboUiKit.Txt("Name" + i, rt, x, y, 400, 80, RowFont, TextAnchor.MiddleLeft, Color.white, false);
            values[i] = ComboUiKit.Txt("Value" + i, rt, x + 400, y, 280, 80, RowFont, TextAnchor.MiddleRight, Gold, true);
        }
        progress = ComboUiKit.Txt("Progress", rt, 40, 690, 1420, 60, LineFont, TextAnchor.MiddleLeft, Gold, false);
        access = ComboUiKit.Txt("Access", rt, 40, 752, 1020, 54, SmallFont, TextAnchor.MiddleLeft, Soft, false);
        debug = ComboUiKit.Txt("Debug", rt, 40, 806, 1020, 54, SmallFont, TextAnchor.MiddleLeft, Soft, false);
        closeBtn = MakeButton("Close", rt, 1080, 756, 380, 104, 44);
        closeBtn.Clicked += Close;
        widgets.Add(closeBtn);

        ComboCard c = ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, false, 1f);   // no zoom: the fonts grow inside the same 1.5 x 0.9 m
        c.manualPosition = true;                                                // Place() positions it
        card.SetActive(false);
    }
}

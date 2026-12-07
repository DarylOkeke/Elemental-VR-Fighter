using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Modal world-space panels opened from the pause menu: ACHIEVEMENTS (six rows with trophy / lock, progress bar, unlock level)
/// and HIGHLIGHTS (newest first, 8 rows visible, scroll with Up / Down, the mouse wheel or the thumbstick, or the arrow
/// buttons). Same style and place as the score card (1.2 x 0.75 m, 2.2 m ahead). Close button, Esc or right B return to the
/// menu. The game stays paused the whole time (the menu owns the pause).
/// </summary>
[DisallowMultipleComponent]
public class ComboCollectionsPanel : MonoBehaviour
{
    public const int Achievements = 0, Highlights = 1;
    public static bool IsOpen { get; private set; }

    public static readonly Vector3 LocalPosition = new Vector3(0f, 1.7f, 2.2f);
    public static readonly Vector2 CardPixels = new Vector2(1200f, 750f);
    public const float CardScale = 0.001f;
    private const int VisibleRows = 8, AchRows = 6;

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Locked = new Color(0.35f, 0.38f, 0.48f);
    private static readonly Color Soft = new Color(0.7f, 0.8f, 1f);

    private sealed class AchRow
    {
        public GameObject root;
        public RectTransform trophy;
        public Text lockText, title, desc, progress, level;
        public RectTransform barFill;
        public Image[] trophyParts;
    }

    private sealed class HlRow
    {
        public GameObject root;
        public RectTransform block;
        public Text title, detail, level, time;
    }

    private GameObject card;
    private CanvasGroup group;
    private Text header, footer, emptyText;
    private ComboMenuButton closeBtn, upBtn, downBtn;
    private readonly List<ComboMenuWidget> widgets = new List<ComboMenuWidget>();
    private readonly AchRow[] achRows = new AchRow[AchRows];
    private readonly HlRow[] hlRows = new HlRow[VisibleRows];
    private GameObject achPage, hlPage;

    private ComboTracker tracker;
    private ComboPointer pointer;
    private Action onClosed;
    private int kind, scroll;
    private InputAction backKey, scrollStick;
    private float nextStick;

    private void OnAccessibilityChanged() { if (IsOpen) { Refresh(); SetFooter(); } }

    private void OnEnable()
    {
        ComboAccessibility.Changed += OnAccessibilityChanged;
        backKey = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/secondaryButton");   // right B
        backKey.performed += c => { if (IsOpen) Close(); };
        backKey.Enable();
        scrollStick = new InputAction(type: InputActionType.Value);
        scrollStick.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
        scrollStick.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
        scrollStick.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        foreach (InputAction a in new[] { backKey, scrollStick }) if (a != null) { a.Disable(); a.Dispose(); }
        backKey = scrollStick = null;
        if (IsOpen) { IsOpen = false; if (pointer != null) pointer.End(); if (card != null) card.SetActive(false); }
    }

    private void Start() { tracker = FindAnyObjectByType<ComboTracker>(); }

    // ---------------------------------------------------------------- open / close

    /// <summary>Shows one panel; the pause menu hides its own canvas first and gets <paramref name="closed"/> back.</summary>
    public void Open(int panelKind, ComboPointer menuPointer, Action closed)
    {
        if (card == null) Build();
        kind = panelKind; scroll = 0; pointer = menuPointer; onClosed = closed;
        achPage.SetActive(kind == Achievements);
        hlPage.SetActive(kind == Highlights);
        upBtn.gameObject.SetActive(kind == Highlights);
        downBtn.gameObject.SetActive(kind == Highlights);
        IsOpen = true;
        SetFooter();
        card.SetActive(true);
        group.alpha = 1f;
        Refresh();
        if (pointer != null) { pointer.Begin(card.transform, widgets); pointer.ArrowNavigation = false; }
    }

    private void SetFooter()
    {
        footer.text = kind == Highlights
            ? ComboText.T(ComboHints.Headset ? "hint.scrollHeadset" : "hint.scrollKeys")
            : (ComboHints.Headset ? "Right B: back" : "Esc: back");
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

    // ---------------------------------------------------------------- scrolling

    private int MaxScroll { get { return Mathf.Max(0, ComboSession.Highlights.Count - VisibleRows); } }

    private void Scroll(int delta)
    {
        int s = Mathf.Clamp(scroll + delta, 0, MaxScroll);
        if (s == scroll) return;
        scroll = s;
        Refresh();
    }

    private void Update()
    {
        if (!IsOpen || kind != Highlights) return;
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.wasPressedThisFrame) Scroll(-1);
            if (kb.downArrowKey.wasPressedThisFrame) Scroll(1);
            if (kb.pageUpKey.wasPressedThisFrame) Scroll(-VisibleRows);
            if (kb.pageDownKey.wasPressedThisFrame) Scroll(VisibleRows);
        }
        Mouse m = Mouse.current;
        if (m != null)
        {
            float w = m.scroll.ReadValue().y;
            if (Mathf.Abs(w) > 0.1f) Scroll(w > 0f ? -1 : 1);       // wheel up = towards the newest
        }
        if (scrollStick != null && Time.unscaledTime >= nextStick)
        {
            float y = scrollStick.ReadValue<Vector2>().y;
            if (Mathf.Abs(y) > 0.6f) { Scroll(y > 0f ? -1 : 1); nextStick = Time.unscaledTime + 0.2f; }
        }
    }

    // ---------------------------------------------------------------- content

    private void Refresh()
    {
        if (kind == Achievements) RefreshAchievements(); else RefreshHighlights();
        upBtn.Text = "^"; downBtn.Text = "v";
    }

    private void RefreshAchievements()
    {
        ComboAchievementData[] list = ComboSession.Achievements;
        header.text = "ACHIEVEMENTS  " + ComboSession.AchievementsUnlocked + "/" + list.Length;
        for (int i = 0; i < AchRows; i++)
        {
            AchRow r = achRows[i];
            bool has = i < list.Length;
            r.root.SetActive(has);
            if (!has) continue;
            ComboAchievementData a = list[i];
            Color c = a.unlocked ? Gold : Locked;
            foreach (Image img in r.trophyParts) img.color = img.name.StartsWith("Handle") || img.name == "Neck" || img.name == "Plinth" ? new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f, 1f) : c;
            r.lockText.gameObject.SetActive(!a.unlocked);
            r.title.text = a.title; r.title.color = a.unlocked ? Gold : new Color(0.8f, 0.83f, 0.9f);
            r.desc.text = ComboText.Auto(a.description); r.desc.color = a.unlocked ? Color.white : new Color(0.65f, 0.68f, 0.75f);
            r.progress.text = a.ProgressText;
            r.progress.color = a.unlocked ? new Color(0.4f, 1f, 0.5f) : Soft;
            r.barFill.anchorMax = new Vector2(a.Progress01, 1f);
            r.barFill.GetComponent<Image>().color = a.unlocked ? new Color(0.4f, 1f, 0.5f) : Gold;
            r.level.text = a.unlocked ? "Level " + a.unlockLevel + " " + a.unlockLevelName : "Locked";
            if (a.unlocked && a.unlockLevel == 0) r.level.text = "ComboTest";
            r.level.color = a.unlocked ? Color.white : new Color(0.65f, 0.68f, 0.75f);
        }
    }

    private void RefreshHighlights()
    {
        IReadOnlyList<ComboHighlightData> list = ComboSession.Highlights;
        header.text = "HIGHLIGHTS  " + list.Count;
        scroll = Mathf.Clamp(scroll, 0, MaxScroll);
        emptyText.gameObject.SetActive(list.Count == 0);
        emptyText.text = ComboText.T("hl.empty");
        for (int i = 0; i < VisibleRows; i++)
        {
            HlRow r = hlRows[i];
            int idx = list.Count - 1 - (scroll + i);                // newest first
            bool has = idx >= 0 && idx < list.Count;
            r.root.SetActive(has);
            if (!has) continue;
            ComboHighlightData h = list[idx];
            ComboUiKit.SetColor(r.block, ComboHighlights.TypeColor(h.typeIndex));
            r.title.text = ComboText.HighlightTitle(h.title);
            r.detail.text = ComboText.Detail(h.detail);
            r.level.text = h.level > 0 ? "L" + h.level + " " + h.levelName : h.levelName;
            int secs = Mathf.RoundToInt(h.activeSeconds);
            r.time.text = secs < 100 ? secs + " s" : (secs / 60) + ":" + (secs % 60).ToString("00");
        }
        upBtn.gameObject.SetActive(scroll > 0 || MaxScroll > 0);
        downBtn.gameObject.SetActive(scroll > 0 || MaxScroll > 0);
    }

    // ---------------------------------------------------------------- construction

    private ComboMenuButton MakeButton(string name, Transform parent, float x, float y, float w, float h, string text, int size)
    {
        RectTransform rt = ComboUiKit.Img(name, parent, x, y, w, h, new Color(0.12f, 0.14f, 0.22f, 1f));
        Text t = ComboUiKit.Txt("Label", rt, 0, 0, w, h, size, TextAnchor.MiddleCenter, Color.white, true);
        t.text = text;
        ComboMenuButton b = rt.gameObject.AddComponent<ComboMenuButton>();
        b.Setup(rt.GetComponent<Image>(), t);
        return b;
    }

    private void Build()
    {
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        RectTransform rt = ComboUiKit.Card("CollectionsPanel", parent, CardPixels, CardScale, LocalPosition, out group);
        card = rt.gameObject;
        ComboUiKit.Img("Border", rt, 0, 0, CardPixels.x, CardPixels.y, Gold);
        ComboUiKit.Img("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 0.97f));
        header = ComboUiKit.Txt("Header", rt, 30, 16, 1140, 60, 50, TextAnchor.MiddleCenter, Gold, true);

        // ---- achievements page: 6 rows of 88 px
        achPage = Page("AchievementsPage", rt);
        for (int i = 0; i < AchRows; i++)
        {
            float y = 94 + 90 * i;
            var r = new AchRow();
            RectTransform row = ComboUiKit.Img("Row" + i, achPage.transform, 30, y, 1140, 84, new Color(1f, 1f, 1f, 0.05f));
            r.root = row.gameObject;
            r.trophy = ComboUiKit.Trophy(row, 14, 6, 0.85f, Gold);
            r.trophyParts = r.trophy.GetComponentsInChildren<Image>();
            r.lockText = ComboUiKit.Txt("Lock", row, 14, 22, 68, 40, 32, TextAnchor.MiddleCenter, new Color(0.05f, 0.05f, 0.1f), true);
            r.lockText.text = "?";
            r.title = ComboUiKit.Txt("Title", row, 96, 2, 460, 42, 36, TextAnchor.MiddleLeft, Gold, true);
            r.desc = ComboUiKit.Txt("Desc", row, 96, 42, 470, 38, 32, TextAnchor.MiddleLeft, Color.white, false);
            RectTransform back = ComboUiKit.Img("BarBack", row, 580, 12, 300, 22, new Color(1f, 1f, 1f, 0.18f));
            r.barFill = ComboUiKit.Img("BarFill", back, 0, 0, 300, 22, Gold);
            r.barFill.anchorMin = new Vector2(0f, 0f); r.barFill.anchorMax = new Vector2(1f, 1f);
            r.barFill.offsetMin = r.barFill.offsetMax = Vector2.zero;
            r.progress = ComboUiKit.Txt("Progress", row, 580, 42, 310, 38, 32, TextAnchor.MiddleLeft, Soft, false);
            r.level = ComboUiKit.Txt("Level", row, 890, 22, 240, 40, 32, TextAnchor.MiddleRight, Color.white, false);
            achRows[i] = r;
        }

        // ---- highlights page: 8 rows of 66 px
        hlPage = Page("HighlightsPage", rt);
        emptyText = ComboUiKit.Txt("Empty", hlPage.transform, 30, 300, 1140, 60, 40, TextAnchor.MiddleCenter, new Color(0.65f, 0.68f, 0.75f), false);
        emptyText.text = "Nothing yet - play a combo!";
        for (int i = 0; i < VisibleRows; i++)
        {
            float y = 94 + 68 * i;
            var r = new HlRow();
            RectTransform row = ComboUiKit.Img("Row" + i, hlPage.transform, 30, y, 1050, 62, new Color(1f, 1f, 1f, 0.05f));
            r.root = row.gameObject;
            r.block = ComboUiKit.Img("Block", row, 10, 8, 20, 46, Gold);
            r.title = ComboUiKit.Txt("Title", row, 44, 10, 340, 42, 32, TextAnchor.MiddleLeft, Color.white, true);
            r.detail = ComboUiKit.Txt("Detail", row, 390, 10, 420, 42, 32, TextAnchor.MiddleLeft, new Color(0.8f, 0.85f, 0.95f), false);
            r.level = ComboUiKit.Txt("Level", row, 815, 10, 170, 42, 32, TextAnchor.MiddleLeft, Soft, false);
            r.time = ComboUiKit.Txt("Time", row, 975, 10, 68, 42, 32, TextAnchor.MiddleRight, Gold, false);
            hlRows[i] = r;
        }
        upBtn = MakeButton("ScrollUp", hlPage.transform, 1100, 94, 70, 70, "^", 44);
        downBtn = MakeButton("ScrollDown", hlPage.transform, 1100, 568, 70, 70, "v", 44);
        upBtn.Clicked += () => Scroll(-1);
        downBtn.Clicked += () => Scroll(1);

        closeBtn = MakeButton("Close", rt, 30, 664, 260, 70, "Close", 40);
        closeBtn.Clicked += Close;
        footer = ComboUiKit.Txt("Footer", rt, 310, 672, 860, 54, 32, TextAnchor.MiddleRight, Soft, false);

        widgets.Add(closeBtn); widgets.Add(upBtn); widgets.Add(downBtn);
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, true);
        card.SetActive(false);
    }

    private static GameObject Page(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        return go;
    }
}

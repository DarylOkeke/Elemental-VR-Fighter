using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>What a graphic is for. The theme decides its colour from the role (normal or high contrast).</summary>
public enum ComboThemeRole { None, PanelBackground, PanelBorder, Text, BarFill, BarTrack, Accent, Warning }

/// <summary>
/// Central colour and size rules of the combo UI.
/// Role table (high contrast): PanelBackground = black, PanelBorder = bright yellow, Text = white, BarFill = bright yellow,
/// BarTrack = black with a white outline, Accent = cyan (text: bright yellow), Warning = white (text: bright yellow).
/// Normal mode never changes a colour: the owner of the graphic keeps its own.
/// </summary>
public static class ComboTheme
{
    public static readonly Color Black = new Color(0f, 0f, 0f, 1f);
    public static readonly Color White = new Color(1f, 1f, 1f, 1f);
    public static readonly Color Yellow = new Color(1f, 0.92f, 0f, 1f);
    public static readonly Color Cyan = new Color(0f, 1f, 1f, 1f);

    public static bool HighContrast { get { return ComboAccessibility.HighContrast; } }
    public static float Scale { get { return ComboAccessibility.TextScale; } }
    public static int Font(int basePixels) { return Mathf.RoundToInt(basePixels * Scale); }

    /// <summary>Border thickness in canvas pixels (0.001 scale) used by outlines in high contrast.</summary>
    public const float BorderPixels = 4f;

    /// <summary>The colour of a role. In normal mode this is the colour passed in (the owner's).</summary>
    public static Color Resolve(ComboThemeRole role, bool isText, Color normal)
    {
        if (!HighContrast || role == ComboThemeRole.None) return normal;
        if (isText)
        {
            Color t = role == ComboThemeRole.Accent || role == ComboThemeRole.Warning ? Yellow : White;
            t.a = normal.a;
            return t;
        }
        if (normal.a < 0.02f) return normal;      // invisible overlays stay invisible
        switch (role)
        {
            case ComboThemeRole.PanelBackground: return Black;
            case ComboThemeRole.PanelBorder: return Yellow;
            case ComboThemeRole.BarFill: return Yellow;
            case ComboThemeRole.BarTrack: return Black;
            case ComboThemeRole.Accent: return Cyan;
            case ComboThemeRole.Warning: return White;
            default: return White;
        }
    }

    /// <summary>Colour helper for code that builds a colour itself: the high-contrast colour of a role, else <paramref name="normal"/>.</summary>
    public static Color Col(ComboThemeRole role, bool isText, Color normal) { return Resolve(role, isText, normal); }

    // element identity is never carried by colour alone: a letter next to every element name / bar
    public static readonly string[] ElementLetters = { "F", "W", "E", "A" };
    public static readonly string[] ElementNames = { "Fire", "Water", "Earth", "Air" };

    /// <summary>"F Fire" in high contrast, "Fire" otherwise.</summary>
    public static string ElementLabel(int i)
    {
        i = Mathf.Clamp(i, 0, 3);
        return HighContrast ? ElementLetters[i] + " " + ElementNames[i] : ElementNames[i];
    }

    // ---------------------------------------------------------------- tagging

    public static ComboThemeTag Tag(Graphic g, ComboThemeRole role)
    {
        if (g == null) return null;
        ComboThemeTag t = g.GetComponent<ComboThemeTag>();
        if (t == null) t = g.gameObject.AddComponent<ComboThemeTag>();
        t.Role = role;
        return t;
    }

    public static ComboThemeTag Tag(TMP_Text g, ComboThemeRole role)
    {
        if (g == null) return null;
        ComboThemeTag t = g.GetComponent<ComboThemeTag>();
        if (t == null) t = g.gameObject.AddComponent<ComboThemeTag>();
        t.Role = role;
        return t;
    }

    /// <summary>Tags every Graphic / TMP text below <paramref name="root"/> that has no tag yet, deciding the role from its name and colour.</summary>
    public static void TagTree(Transform root)
    {
        if (root == null) return;
        foreach (Graphic g in root.GetComponentsInChildren<Graphic>(true))
        {
            if (g.GetComponent<ComboThemeTag>() != null) continue;
            if (g.GetComponentInParent<ComboMenuWidget>(true) is ComboMenuWidget w && w.OwnsVisual(g)) continue;   // widgets colour themselves
            ComboThemeRole role = Classify(g);
            if (role == ComboThemeRole.None) continue;
            Tag(g, role);
        }
    }

    private static float Saturation(Color c)
    {
        float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
        return max - min;
    }

    public static ComboThemeRole Classify(Graphic g)
    {
        string n = g.name;
        if (g is Text || g is TMP_Text)
            return Saturation(g.color) > 0.35f ? ComboThemeRole.Accent : ComboThemeRole.Text;
        if (n == "FlashOverlay" || n == "LiquidatedFlash") return ComboThemeRole.None;
        Transform p = g.transform.parent;
        if (p != null && p.name == "Trophy") return ComboThemeRole.Accent;
        if (n.Contains("Border")) return ComboThemeRole.PanelBorder;
        if (n.Contains("Fill")) return ComboThemeRole.BarFill;
        if (n == "Mark") return ComboThemeRole.BarFill;
        if (n.StartsWith("Pip")) return ComboThemeRole.BarTrack;
        if (n.Contains("Track") || n.Contains("BarBack") || n.EndsWith("Bar") || n.StartsWith("Charge_") || n == "Box") return ComboThemeRole.BarTrack;
        if (n == "Handle") return ComboThemeRole.Accent;
        if (n.Contains("Divider") || n.Contains("Separator") || n.Contains("Rule")) return ComboThemeRole.PanelBorder;
        if (n.Contains("Block")) return ComboThemeRole.Accent;
        if (n.Contains("Background") || n == "Panel" || n == "Bg" || n.Contains("Bg") || n.StartsWith("Row") || n == "LockedHintStrip" || n == "BannerBg" || n == "MasteryBoard")
            return ComboThemeRole.PanelBackground;
        RectTransform r = g.rectTransform;
        if (r.rect.width * r.rect.height > 20000f && g.color.a >= 0.5f) return ComboThemeRole.PanelBackground;
        return Saturation(g.color) > 0.35f ? ComboThemeRole.Accent : ComboThemeRole.BarTrack;
    }

    /// <summary>The tag of a graphic (null when it has none).</summary>
    public static ComboThemeTag TagOf(Graphic g) { return g != null ? g.GetComponent<ComboThemeTag>() : null; }

    // ---------------------------------------------------------------- cone fitting

    public static readonly Vector3 HeadLocal = new Vector3(0f, 1.6f, 0f);

    /// <summary>
    /// Local Y of a panel of height <paramref name="h"/> (m) at distance <paramref name="d"/> (m) that keeps its top edge below
    /// <paramref name="topDeg"/> and its bottom above <paramref name="bottomDeg"/>, starting from <paramref name="y"/>. The top limit wins.
    /// </summary>
    public static float FitY(float y, float d, float h, float topDeg, float bottomDeg)
    {
        float half = h * 0.5f;
        float minY = HeadLocal.y + d * Mathf.Tan(bottomDeg * Mathf.Deg2Rad) + half;
        float maxY = HeadLocal.y + d * Mathf.Tan(topDeg * Mathf.Deg2Rad) - half;
        y = Mathf.Max(y, minY);
        y = Mathf.Min(y, maxY);
        return y;
    }
}

/// <summary>
/// Attach to every Graphic / TMP text of the combo UI. Normal mode: it only remembers the owner's colour. High contrast: it writes the
/// role colour (re-applied every frame, so animated colours of the owner are overridden, and a new colour written by the owner is
/// remembered as the normal one). It also scales uGUI fonts by the text size and (for tracks) adds a white outline.
/// </summary>
[DisallowMultipleComponent]
public class ComboThemeTag : MonoBehaviour
{
    [SerializeField] private ComboThemeRole role = ComboThemeRole.Text;
    public ComboThemeRole Role { get { return role; } set { if (role == value) return; role = value; Refresh(); } }

    private Graphic graphic;
    private TMP_Text tmp;
    private Text uiText;
    private ComboCard card;
    private Color normal, applied;
    private bool hcApplied, cached;
    private int baseFont = -1, appliedFont = -1;
    private Outline outline;

    private bool IsText { get { return uiText != null || tmp != null; } }
    private Color Cur
    {
        get { return tmp != null ? tmp.color : graphic.color; }
        set { if (tmp != null) tmp.color = value; else graphic.color = value; }
    }

    private void Cache()
    {
        if (cached) return;
        cached = true;
        graphic = GetComponent<Graphic>();
        tmp = GetComponent<TMP_Text>();
        uiText = graphic as Text;
        card = GetComponentInParent<ComboCard>(true);
    }

    private void OnEnable()
    {
        Cache();
        ComboAccessibility.Changed += Refresh;
        card = GetComponentInParent<ComboCard>(true);
        Refresh();
    }

    private void OnDisable() { ComboAccessibility.Changed -= Refresh; }

    private void OnTransformParentChanged() { card = GetComponentInParent<ComboCard>(true); }

    /// <summary>Re-reads the card (for tags created before their card component).</summary>
    public void Rebind() { card = GetComponentInParent<ComboCard>(true); Refresh(); }

    private void Refresh()
    {
        Cache();
        if (graphic == null && tmp == null) return;
        ApplyColour();
        ApplyFont();
        ApplyOutline();
    }

    private void LateUpdate()
    {
        if (graphic == null && tmp == null) return;
        if (ComboTheme.HighContrast) ApplyColour();
        ApplyFont();
    }

    private void ApplyColour()
    {
        if (role == ComboThemeRole.None) return;
        if (!ComboTheme.HighContrast)
        {
            if (hcApplied) { Cur = normal; hcApplied = false; }
            return;
        }
        Color cur = Cur;
        if (!hcApplied) normal = cur;
        else if (cur != applied) normal = cur;          // the owner wrote a new colour: remember it as the normal one
        Color t = ComboTheme.Resolve(role, IsText, normal);
        if (cur != t) Cur = t;
        applied = t; hcApplied = true;
    }

    // uGUI fonts follow the text size, except inside a canvas that is zoomed as a whole (ComboCard in Zoom mode)
    private void ApplyFont()
    {
        if (uiText == null) return;
        float s = card != null ? card.FontFactor : ComboTheme.Scale;
        if (baseFont < 0 || uiText.fontSize != appliedFont) baseFont = uiText.fontSize;   // set by the owner: new base size
        int f = Mathf.RoundToInt(baseFont * s);
        if (uiText.fontSize != f) uiText.fontSize = f;
        appliedFont = f;
        if (uiText.resizeTextForBestFit) uiText.resizeTextMaxSize = Mathf.Max(uiText.resizeTextMaxSize, f);
    }

    private void ApplyOutline()
    {
        bool want = ComboTheme.HighContrast && role == ComboThemeRole.BarTrack && !IsText;
        if (want && outline == null)
        {
            outline = GetComponent<Outline>();
            if (outline == null) outline = gameObject.AddComponent<Outline>();
            outline.effectColor = ComboTheme.White;
            outline.effectDistance = new Vector2(2f, -2f);
            outline.useGraphicAlpha = false;
        }
        if (outline != null) outline.enabled = want;
    }
}

/// <summary>
/// A world-space card whose size follows the text size. Zoom: the whole canvas is scaled (text and layout together; used by the
/// modal panels and the HUD), then kept inside the comfort cone. Flow: the width stays, the fonts grow (through the tags), the
/// text wraps and the rows are pushed down, so the card grows in height only (stage cards, toasts).
/// </summary>
[DisallowMultipleComponent]
public class ComboCard : MonoBehaviour
{
    public enum Mode { Zoom, Flow }
    public Mode mode = Mode.Zoom;
    public Vector3 basePos;           // anchoredPosition3D at text size Normal (without the height offset)
    public float baseScale = 0.001f;
    public Vector2 basePixels;
    public float maxZoom = 99f;       // upper limit of the zoom (HUD)
    public bool fitCone;              // Zoom: keep the top edge below 14.5 degrees
    public float bottomLimit = -24f;  // Zoom + fitCone: and the bottom edge above this
    public bool manualPosition;       // the owner places it (pause menu): only the scale is applied

    private RectTransform rt;
    private bool initialised;
    private sealed class Row { public RectTransform r; public Text text; public float y, h; public bool stretch; public Vector2 size; }
    private readonly List<Row> rows = new List<Row>();
    private bool captured;
    private int lastHash;

    public static ComboCard Setup(RectTransform rt, Mode mode, bool fit = false, float maxZoom = 99f)
    {
        ComboCard c = rt.GetComponent<ComboCard>();
        if (c == null) c = rt.gameObject.AddComponent<ComboCard>();
        c.mode = mode; c.fitCone = fit; c.maxZoom = maxZoom;
        if (c.initialised) { c.rt = rt; c.Apply(); return c; }
        c.initialised = true;
        c.baseScale = rt.localScale.x;
        c.basePixels = rt.sizeDelta;
        c.basePos = rt.anchoredPosition3D - new Vector3(0f, ComboHeightAdjust.Offset, 0f);
        c.rt = rt;
        c.captured = false;
        foreach (ComboThemeTag t in rt.GetComponentsInChildren<ComboThemeTag>(true)) t.Rebind();
        c.Apply();
        return c;
    }

    private void OnEnable()
    {
        rt = (RectTransform)transform;
        ComboAccessibility.Changed += Apply;
        Apply();
    }

    private void OnDisable() { ComboAccessibility.Changed -= Apply; }

    /// <summary>Panel size in metres at the current text size (the layout audit reads this for Zoom cards).</summary>
    public static Vector2 ZoomedMetres(Vector2 pixels, float scale, float maxZoom = 99f)
    {
        float z = Mathf.Min(ComboTheme.Scale, maxZoom);
        return pixels * scale * z;
    }

    /// <summary>Zoom factor applied to the canvas (Zoom cards).</summary>
    public float CurrentZoom { get { return mode == Mode.Zoom ? Mathf.Min(ComboTheme.Scale, maxZoom) : 1f; } }
    /// <summary>Extra font factor for the texts of this card: Flow cards scale all of it, a capped Zoom card the part the zoom could not.</summary>
    public float FontFactor { get { return mode == Mode.Flow ? ComboTheme.Scale : ComboTheme.Scale / CurrentZoom; } }

    public void Apply()
    {
        if (!initialised) return;      // AddComponent runs OnEnable before Setup has captured the layout
        if (rt == null) rt = (RectTransform)transform;
        if (mode == Mode.Zoom) ApplyZoom(); else { lastHash = 0; ApplyFlow(); }
    }

    private void ApplyZoom()
    {
        float z = Mathf.Min(ComboTheme.Scale, maxZoom);
        rt.localScale = Vector3.one * (baseScale * z);
        if (manualPosition) return;
        Vector3 p = basePos;
        if (fitCone)
        {
            float h = basePixels.y * baseScale * z;
            p.y = ComboTheme.FitY(p.y, p.z, h, 14.5f, bottomLimit);
        }
        rt.anchoredPosition3D = p + new Vector3(0f, ComboHeightAdjust.Offset, 0f);
    }

    // ---------------------------------------------------------------- flow

    private void Capture()
    {
        rows.Clear();
        foreach (Graphic g in rt.GetComponentsInChildren<Graphic>(true))
        {
            var r = g.rectTransform;
            if (r == rt) continue;
            if (r.anchorMin != new Vector2(0f, 1f) || r.anchorMax != new Vector2(0f, 1f)) continue;   // stretched children follow their parent
            Row row = new Row { r = r, text = g as Text, y = -r.anchoredPosition.y, h = r.sizeDelta.y, size = r.sizeDelta };
            if (g.name == "Border" || g.name == "Background") row.stretch = true;
            rows.Add(row);
        }
        rows.Sort((a, b) => a.y.CompareTo(b.y));
        captured = true;
    }

    private void LateUpdate()
    {
        if (mode != Mode.Flow || ComboTheme.Scale <= 1.001f) return;
        int h = 17;
        foreach (Row r in rows) if (r.text != null) h = h * 31 + (r.text.text != null ? r.text.text.GetHashCode() : 0) + r.text.fontSize;
        if (h != lastHash) ApplyFlow();
    }

    private void ApplyFlow()
    {
        if (!captured) Capture();
        float s = ComboTheme.Scale;
        rt.localScale = Vector3.one * baseScale;
        rt.anchoredPosition3D = basePos + new Vector3(0f, ComboHeightAdjust.Offset, 0f);
        if (s <= 1.001f)
        {
            foreach (Row r in rows) { r.r.anchoredPosition = new Vector2(r.r.anchoredPosition.x, -r.y); r.r.sizeDelta = r.size; if (r.text != null) r.text.horizontalOverflow = HorizontalWrapMode.Overflow; }
            rt.sizeDelta = basePixels;
            return;
        }
        foreach (ComboThemeTag t in rt.GetComponentsInChildren<ComboThemeTag>(true)) t.Rebind();
        Canvas.ForceUpdateCanvases();
        float cum = 0f, groupY = -1f, groupExtra = 0f;
        var group = new List<Row>();
        var shifts = new Dictionary<Row, float>();
        var heights = new Dictionary<Row, float>();
        foreach (Row r in rows)
        {
            if (r.stretch) continue;
            if (group.Count > 0 && r.y > groupY + 6f)
            {
                cum += groupExtra; group.Clear(); groupExtra = 0f;
            }
            if (group.Count == 0) groupY = r.y;
            float need = r.h;
            if (r.text != null)
            {
                r.text.horizontalOverflow = HorizontalWrapMode.Wrap;
                r.text.verticalOverflow = VerticalWrapMode.Overflow;
                r.r.sizeDelta = new Vector2(r.size.x, r.h);
                need = Mathf.Max(r.h, Mathf.Ceil(r.text.preferredHeight));
            }
            group.Add(r);
            groupExtra = Mathf.Max(groupExtra, need - r.h);
            shifts[r] = cum;
            heights[r] = need;
        }
        cum += groupExtra;
        float total = cum;
        foreach (Row r in rows)
        {
            if (r.stretch)
            {
                r.r.sizeDelta = new Vector2(r.size.x, r.size.y + total);
                continue;
            }
            // rows of one group share the group's shift: texts keep their top, the group grows downwards
            r.r.anchoredPosition = new Vector2(r.r.anchoredPosition.x, -(r.y + shifts[r]));
            r.r.sizeDelta = new Vector2(r.size.x, heights[r]);
        }
        rt.sizeDelta = new Vector2(basePixels.x, basePixels.y + total);
        // the card grows upwards (its bottom edge stays), but its centre never rises above 14 degrees
        float y = basePos.y + total * baseScale * 0.5f;
        y = Mathf.Min(y, Mathf.Max(basePos.y, ComboTheme.HeadLocal.y + basePos.z * Mathf.Tan(14f * Mathf.Deg2Rad)));
        rt.anchoredPosition3D = new Vector3(basePos.x, y + ComboHeightAdjust.Offset, basePos.z);
        lastHash = 17;
        foreach (Row r in rows) if (r.text != null) lastHash = lastHash * 31 + (r.text.text != null ? r.text.text.GetHashCode() : 0) + r.text.fontSize;
    }

    /// <summary>Card height in metres at the current text size (Flow cards; the layout audit reads it in edit mode too).</summary>
    public float HeightMetres { get { return rt.sizeDelta.y * baseScale; } }
}

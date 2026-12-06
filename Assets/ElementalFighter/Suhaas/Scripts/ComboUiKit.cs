using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Small helpers for the world-space cards of part 7A (toasts and the achievements / highlights panels).</summary>
public static class ComboUiKit
{
    public static Font Font { get { return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } }

    /// <summary>A world-space canvas card, centred at a rig-local position (pixels at 0.001 scale), following the head height.</summary>
    public static RectTransform Card(string name, Transform parent, Vector2 pixels, float scale, Vector3 localPos, out CanvasGroup group)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        go.transform.SetParent(parent, false);
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        group = go.GetComponent<CanvasGroup>();
        group.interactable = false; group.blocksRaycasts = false;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = pixels;
        rt.localScale = Vector3.one * scale;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = localPos;
        rt.localRotation = Quaternion.identity;
        ComboHeightAdjust.Follow(rt);
        return rt;
    }

    public static RectTransform Img(string name, Transform parent, float x, float y, float w, float h, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var img = go.AddComponent<Image>();
        img.color = c; img.raycastTarget = false;
        return r;
    }

    public static Text Txt(string name, Transform parent, float x, float y, float w, float h, int size, TextAnchor a, Color c, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        var t = go.AddComponent<Text>();
        t.font = Font; t.fontSize = size; t.alignment = a; t.color = c;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    public static void SetColor(RectTransform r, Color c) { r.GetComponent<Image>().color = c; }

    /// <summary>Last step of every card builder: tags all graphics for the theme and registers the card for the text size.</summary>
    public static ComboCard Finish(RectTransform card, ComboCard.Mode mode, bool fitCone = false, float maxZoom = 99f)
    {
        ComboTheme.TagTree(card);
        return ComboCard.Setup(card, mode, fitCone, maxZoom);
    }

    /// <summary>A trophy built from rectangles (cup, handles, stem, plinth); base size 80 x 90 px, scaled by s. Returns its root.</summary>
    public static RectTransform Trophy(Transform parent, float x, float y, float s, Color c)
    {
        var root = new GameObject("Trophy", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        var rr = (RectTransform)root.transform;
        rr.anchorMin = rr.anchorMax = new Vector2(0f, 1f); rr.pivot = new Vector2(0f, 1f);
        rr.anchoredPosition = new Vector2(x, -y); rr.sizeDelta = new Vector2(80f * s, 90f * s);
        Color dark = new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f, c.a);
        Img("HandleL", rr, 0f, 6f * s, 14f * s, 24f * s, dark);
        Img("HandleR", rr, 66f * s, 6f * s, 14f * s, 24f * s, dark);
        Img("Cup", rr, 12f * s, 0f, 56f * s, 46f * s, c);
        Img("Neck", rr, 34f * s, 46f * s, 12f * s, 18f * s, dark);
        Img("Stem", rr, 22f * s, 64f * s, 36f * s, 8f * s, c);
        Img("Plinth", rr, 10f * s, 72f * s, 60f * s, 16f * s, dark);
        return rr;
    }

    // ---------------------------------------------------------------- procedural sounds

    public static AudioClip MakeClip(string name, float seconds, Func<float, float> f)
    {
        const int rate = 44100;
        int n = (int)(rate * seconds);
        var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = f(i / (float)rate);
        var c = AudioClip.Create(name, n, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    public static float Tone(float hz, float t, float decay)
    {
        return Mathf.Sin(2f * Mathf.PI * hz * t) * Mathf.Exp(-decay * t) * Mathf.Min(1f, t * 600f);
    }

    /// <summary>Bright two-note chime (achievement).</summary>
    public static AudioClip Chime()
    {
        return MakeClip("AchievementChime", 0.9f, t =>
        {
            float s = Tone(1046.5f, t, 5f) * 0.5f + Tone(2093f, t, 8f) * 0.12f;
            float t2 = t - 0.14f;
            if (t2 > 0f) s += Tone(1568f, t2, 4.5f) * 0.5f + Tone(3136f, t2, 8f) * 0.1f;
            return s * 0.45f;
        });
    }

    /// <summary>Short rising blip (highlight).</summary>
    public static AudioClip Blip()
    {
        return MakeClip("HighlightBlip", 0.28f, t =>
        {
            float hz = 660f + 660f * Mathf.Clamp01(t / 0.12f);
            return Mathf.Sin(2f * Mathf.PI * hz * t) * Mathf.Exp(-9f * t) * 0.4f * Mathf.Min(1f, t * 500f);
        });
    }
}

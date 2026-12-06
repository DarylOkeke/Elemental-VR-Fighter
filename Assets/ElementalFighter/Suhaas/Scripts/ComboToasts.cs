using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Unlock / highlight toasts: small world-space cards at the top of the comfort zone, one at a time from a queue (fade in,
/// 3 s, fade out). They wait while anything else owns that place: the pause menu or intro hold, the intro / banner / reveal /
/// sandbox cards, the score card and the viewer panels. F6 previews one of each with sample text (no data changes).
/// </summary>
[DisallowMultipleComponent]
public class ComboToasts : MonoBehaviour
{
    /// <summary>Rig-local centres and sizes in pixels (0.001 scale); also read by the layout audit.</summary>
    public static readonly Vector3 AchievementPosition = new Vector3(0f, 2.05f, 2.1f);
    public static readonly Vector2 AchievementPixels = new Vector2(700f, 140f);
    public static readonly Vector3 HighlightPosition = new Vector3(0f, 1.9f, 2.1f);
    public static readonly Vector2 HighlightPixels = new Vector2(660f, 140f);
    public const float Scale = 0.001f, ShowSeconds = 3f, FadeIn = 0.2f, FadeOut = 0.4f;

    private struct Toast { public bool highlight; public string title, line, tag; public Color accent; }

    private readonly Queue<Toast> queue = new Queue<Toast>();
    private bool showing;
    private Toast current;
    private float age;

    private ComboTracker tracker;
    private ComboProgression progression;
    private AudioSource audioSource;
    private AudioClip chime, blip;
    private InputAction previewKey;

    private GameObject achCard, hlCard;
    private CanvasGroup achGroup, hlGroup;
    private Text achTitle, achLine, hlTag, hlTitle, hlLine, hlIcon;
    private RectTransform hlBlock;

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Magenta = new Color(0.9f, 0.35f, 1f);

    private void OnAccessibilityChanged() { if (showing) Fill(); }

    private void OnEnable()
    {
        ComboAccessibility.Changed += OnAccessibilityChanged;
        ComboSession.AchievementUnlocked += OnAchievement;
        ComboSession.HighlightRecorded += OnHighlight;
        previewKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/f6");
        previewKey.performed += c => { if (!ComboPause.IsPaused) Preview(); };
        previewKey.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        ComboSession.AchievementUnlocked -= OnAchievement;
        ComboSession.HighlightRecorded -= OnHighlight;
        if (previewKey != null) { previewKey.Disable(); previewKey.Dispose(); previewKey = null; }
    }

    private void Start()
    {
        tracker = FindAnyObjectByType<ComboTracker>();
        progression = FindAnyObjectByType<ComboProgression>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false; audioSource.spatialBlend = 0f;
        chime = ComboUiKit.Chime(); blip = ComboUiKit.Blip();
    }

    private void OnAchievement(ComboAchievementData a)
    {
        queue.Enqueue(new Toast { highlight = false, title = a.title, line = a.description, accent = Gold });
    }

    private void OnHighlight(ComboHighlightData h)
    {
        queue.Enqueue(new Toast { highlight = true, tag = "HIGHLIGHT!", title = h.title, line = h.detail, accent = ComboHighlights.TypeColor(h.typeIndex) });
    }

    /// <summary>F6: one achievement toast and one highlight toast with sample text; nothing is recorded.</summary>
    public void Preview()
    {
        Debug.Log("[ComboToasts] DEBUG PREVIEW: sample achievement + highlight toasts (no data changed).");
        queue.Enqueue(new Toast { highlight = false, title = "Elementalist", line = "All four elements, one combo", accent = Gold });
        queue.Enqueue(new Toast { highlight = true, tag = "HIGHLIGHT!", title = "Full-Meter Finisher", line = "Ultimate at 100%, combo 7", accent = ComboHighlights.TypeColor((int)ComboHighlightType.FullMeterFinisher) });
    }

    // ---------------------------------------------------------------- state

    /// <summary>True while another card / menu owns the toast place (the queue waits, a visible toast pauses).</summary>
    private bool Blocked()
    {
        if (ComboPause.IsPaused || ComboScoreScreen.IsOpen || ComboCollectionsPanel.IsOpen || ComboLevelLoader.Loading) return true;
        ComboLevelController lc = ComboLevelController.Instance;
        if (lc != null && (lc.IntroOpen || lc.CardVisible)) return true;
        if (progression != null && progression.Stage != ProgressionStage.Idle) return true;
        return false;
    }

    private void Update()
    {
        bool blocked = Blocked();
        if (!showing)
        {
            if (blocked || queue.Count == 0) { SetCards(false, false, 0f); return; }
            current = queue.Dequeue();
            if (achCard == null) Build();
            showing = true; age = 0f;
            Play(current.highlight ? blip : chime, current.highlight ? 0.7f : 0.9f);
            Fill();
        }
        if (!blocked) age += Time.unscaledDeltaTime;
        float total = FadeIn + ShowSeconds + FadeOut;
        float alpha = Mathf.Clamp01(age / FadeIn) * Mathf.Clamp01((total - age) / FadeOut);
        if (age >= total) { showing = false; SetCards(false, false, 0f); return; }
        SetCards(!current.highlight && !blocked, current.highlight && !blocked, alpha);
    }

    private void SetCards(bool ach, bool hl, float alpha)
    {
        if (achCard == null) return;
        if (achCard.activeSelf != ach) achCard.SetActive(ach);
        if (hlCard.activeSelf != hl) hlCard.SetActive(hl);
        achGroup.alpha = alpha; hlGroup.alpha = alpha;
    }

    private void Play(AudioClip clip, float gain)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, gain * ComboAudio.SfxVolume);
    }

    private void Fill()
    {
        if (current.highlight)
        {
            hlTag.text = current.tag; hlTag.color = current.accent;
            hlTitle.text = ComboText.HighlightTitle(current.title); hlLine.text = ComboText.Detail(current.line);
            ComboUiKit.SetColor(hlBlock, current.accent);
        }
        else { achTitle.text = current.title; achLine.text = ComboText.Auto(current.line); }
    }

    // ---------------------------------------------------------------- cards

    private void Build()
    {
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;

        // achievement toast: gold border, trophy, title + description (36 px and more at 0.001 scale)
        RectTransform a = ComboUiKit.Card("AchievementToast", parent, AchievementPixels, Scale, AchievementPosition, out achGroup);
        achCard = a.gameObject;
        ComboUiKit.Img("Border", a, 0, 0, AchievementPixels.x, AchievementPixels.y, Gold);
        ComboUiKit.Img("Background", a, 5, 5, AchievementPixels.x - 10, AchievementPixels.y - 10, new Color(0.04f, 0.04f, 0.08f, 0.96f));
        ComboUiKit.Trophy(a, 24f, 24f, 1.0f, Gold);
        achTitle = ComboUiKit.Txt("Title", a, 125, 14, 560, 56, 44, TextAnchor.MiddleLeft, Gold, true);
        achLine = ComboUiKit.Txt("Line", a, 125, 74, 560, 50, 36, TextAnchor.MiddleLeft, Color.white, false);
        ComboUiKit.Finish(a, ComboCard.Mode.Flow);
        achCard.SetActive(false);

        // highlight toast: smaller, magenta border, coloured type block, "HIGHLIGHT!" tag, title, one detail line
        RectTransform h = ComboUiKit.Card("HighlightToast", parent, HighlightPixels, Scale, HighlightPosition, out hlGroup);
        hlCard = h.gameObject;
        ComboUiKit.Img("Border", h, 0, 0, HighlightPixels.x, HighlightPixels.y, Magenta);
        ComboUiKit.Img("Background", h, 5, 5, HighlightPixels.x - 10, HighlightPixels.y - 10, new Color(0.06f, 0.03f, 0.09f, 0.96f));
        hlBlock = ComboUiKit.Img("TypeBlock", h, 22, 28, 84, 84, Magenta);
        hlIcon = ComboUiKit.Txt("Bang", hlBlock, 0, 0, 84, 84, 64, TextAnchor.MiddleCenter, new Color(0.05f, 0.05f, 0.1f), true);
        hlIcon.text = "!";
        hlTag = ComboUiKit.Txt("Tag", h, 126, 10, 510, 38, 32, TextAnchor.MiddleLeft, Magenta, true);
        hlTitle = ComboUiKit.Txt("Title", h, 126, 48, 510, 46, 38, TextAnchor.MiddleLeft, Color.white, true);
        hlLine = ComboUiKit.Txt("Line", h, 126, 92, 510, 40, 32, TextAnchor.MiddleLeft, new Color(0.8f, 0.85f, 0.95f), false);
        ComboUiKit.Finish(h, ComboCard.Mode.Flow);
        hlCard.SetActive(false);
    }
}

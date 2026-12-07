using UnityEngine;
using UnityEngine.UI;

/// <summary>Small "Saved" tag low in the centre, under the health HUD: 1.5 s, never blocks anything (no raycasts, no pause).</summary>
[DisallowMultipleComponent]
public class ComboSavedTag : MonoBehaviour
{
    public static readonly Vector3 LocalPosition = new Vector3(0f, 0.9f, 2.1f);
    public static readonly Vector2 Pixels = new Vector2(300f, 70f);
    public const float Scale = 0.001f, ShowSeconds = 1.5f, Fade = 0.25f, BottomLimit = -18.5f;

    private GameObject card;
    private CanvasGroup group;
    private float until;

    private void OnEnable() { ComboSave.Saved += OnSaved; }
    private void OnDisable() { ComboSave.Saved -= OnSaved; }

    private void OnSaved(string reason)
    {
        if (reason == "session" || reason == "pause" || reason == "focus" || reason == "quit") return;   // not on screen / not interesting
        if (card == null) Build();
        until = Time.unscaledTime + ShowSeconds;
        card.SetActive(true);
    }

    private void Update()
    {
        if (card == null || !card.activeSelf) return;
        float left = until - Time.unscaledTime;
        if (left <= 0f) { card.SetActive(false); return; }
        group.alpha = Mathf.Clamp01(left / Fade);
    }

    private void Build()
    {
        var tracker = FindAnyObjectByType<ComboTracker>();
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        RectTransform rt = ComboUiKit.Card("SavedTag", parent, Pixels, Scale, LocalPosition, out group);
        card = rt.gameObject;
        ComboUiKit.Img("Border", rt, 0, 0, Pixels.x, Pixels.y, new Color(0.4f, 0.95f, 0.55f));
        ComboUiKit.Img("Background", rt, 4, 4, Pixels.x - 8, Pixels.y - 8, new Color(0.03f, 0.08f, 0.05f, 0.92f));
        Text t = ComboUiKit.Txt("Text", rt, 0, 0, Pixels.x, Pixels.y, 40, TextAnchor.MiddleCenter, new Color(0.7f, 1f, 0.75f), true);
        t.text = "Saved";
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, true).bottomLimit = BottomLimit;   // stays above the hands rest zone
        card.SetActive(false);
    }
}

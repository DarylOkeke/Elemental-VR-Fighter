using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// End of the practice course (after Level 3, finished or skipped), lobby run only: a card with two buttons, PRACTICE AGAIN
/// (ComboLevelLoader.LoadCourseStart) and BACK TO LOBBY (fade, then the lobby). Same style as the other cards: built in code with
/// ComboUiKit, driven by the pause menu's ComboPointer (laser + trigger, mouse, Up / Down + Enter). The game is held while it is open.
/// </summary>
[DisallowMultipleComponent]
public class PracticeEndChoice : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    public static readonly Vector3 LocalPosition = new Vector3(0f, 1.7f, 2f);
    public static readonly Vector2 CardPixels = new Vector2(1000f, 520f);
    public const float CardScale = 0.001f;

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Soft = new Color(0.75f, 0.85f, 1f);

    private static PracticeEndChoice instance;

    private GameObject card;
    private CanvasGroup group;
    private ComboMenuButton againBtn, lobbyBtn;
    private readonly List<ComboMenuWidget> widgets = new List<ComboMenuWidget>();
    private ComboPointer pointer;
    private float openedAt;

    /// <summary>Opens the choice (once). Safe to call from anywhere in a Level scene; does nothing outside the lobby run.</summary>
    public static void Show()
    {
        if (!PracticeSession.FromLobby || IsOpen) return;
        if (instance == null)
        {
            var go = new GameObject("Suhaas_PracticeEndChoice");
            instance = go.AddComponent<PracticeEndChoice>();
        }
        instance.Open();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (IsOpen) { IsOpen = false; ComboPause.SetHold(false); if (pointer != null) pointer.End(); }
    }

    private void Open()
    {
        if (card == null) Build();
        if (pointer == null)
        {
            ComboPauseMenu menu = FindAnyObjectByType<ComboPauseMenu>();
            if (menu != null) pointer = menu.GetComponent<ComboPointer>();
            if (pointer == null) pointer = gameObject.AddComponent<ComboPointer>();
        }
        IsOpen = true;
        openedAt = Time.unscaledTime;
        ComboPause.SetHold(true);            // the door and the trainer ignore input while it is open
        card.SetActive(true);
        group.alpha = 1f;
        pointer.Begin(card.transform, widgets);
        pointer.ArrowNavigation = true;
        pointer.Highlight(againBtn);
    }

    private void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        if (pointer != null) pointer.End();
        if (card != null) card.SetActive(false);
        ComboPause.SetHold(false);
    }

    private void OnAgain()
    {
        if (Time.unscaledTime - openedAt < 0.3f) return;   // the click that closed the score screen must not choose
        Close();
        ComboLevelLoader.LoadCourseStart();
    }

    private void OnLobby()
    {
        if (Time.unscaledTime - openedAt < 0.3f) return;
        Close();
        PracticeSession.ReturnToLobby();
    }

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
        ComboTracker tracker = FindAnyObjectByType<ComboTracker>();
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        RectTransform rt = ComboUiKit.Card("PracticeEndChoice", parent, CardPixels, CardScale, LocalPosition, out group);
        group.interactable = true;
        card = rt.gameObject;
        ComboUiKit.Img("Border", rt, 0, 0, CardPixels.x, CardPixels.y, Gold);
        ComboUiKit.Img("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 0.97f));
        ComboUiKit.Txt("Title", rt, 30, 24, 940, 70, 56, TextAnchor.MiddleCenter, Gold, true).text = "COURSE COMPLETE";
        ComboUiKit.Txt("Subtitle", rt, 30, 104, 940, 52, 40, TextAnchor.MiddleCenter, Soft, false).text = "What next?";
        againBtn = MakeButton("PracticeAgain", rt, 200, 190, 600, 100, "PRACTICE AGAIN", 48);
        lobbyBtn = MakeButton("BackToLobby", rt, 200, 316, 600, 100, "BACK TO LOBBY", 48);
        ComboUiKit.Txt("Hint", rt, 30, 440, 940, 52, 32, TextAnchor.MiddleCenter, new Color(0.65f, 0.7f, 0.8f), false).text =
            ComboHints.Headset ? "Point the right controller and pull the trigger" : "Up / Down + Enter, or click";
        againBtn.Clicked += OnAgain;
        lobbyBtn.Clicked += OnLobby;
        widgets.Add(againBtn);
        widgets.Add(lobbyBtn);
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, true);
        card.SetActive(false);
    }
}

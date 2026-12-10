using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// "Welcome back" card, once per session in the first level scene that opens, when the save has progress. Continue loads the
/// highest level reached (through ComboLevelLoader, with the carry-over state); New game asks "Erase your save?" and on Yes
/// deletes the progress and starts Level 1. Mouse, Up / Down + Enter and the headset laser all work. The level's intro card
/// waits until this card is gone. The game is held while it is open.
/// </summary>
[DisallowMultipleComponent]
public class ComboStartCard : MonoBehaviour
{
    public static readonly Vector3 LocalPosition = new Vector3(0f, 1.7f, 2.1f);
    public static readonly Vector2 CardPixels = new Vector2(1000f, 540f);
    public const float CardScale = 0.001f;

    public static bool IsOpen { get; private set; }
    /// <summary>True from the claim by the level controller until the card has been shown and closed.</summary>
    public static bool Waiting { get; private set; }
    private static bool shownThisSession;

    private static readonly Color Gold = new Color(1f, 0.82f, 0.2f);
    private static readonly Color Soft = new Color(0.75f, 0.85f, 1f);

    /// <summary>Called by the level controller at start: true when the card will be shown before the level intro.</summary>
    public static bool Claim()
    {
        if (PracticeSession.FromLobby) return false;   // lobby practice run: always starts at Level 1, no "Welcome back / Continue"
        if (shownThisSession || !ComboSave.HasProgress) return false;
        shownThisSession = true;
        ComboAchievements.Ensure();
        Waiting = true;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { IsOpen = false; Waiting = false; shownThisSession = false; }

    private GameObject card;
    private CanvasGroup group;
    private Text title, line1, line2, line3, hint;
    private ComboMenuButton continueBtn, newBtn, yesBtn, noBtn;
    private readonly System.Collections.Generic.List<ComboMenuWidget> mainWidgets = new System.Collections.Generic.List<ComboMenuWidget>();
    private readonly System.Collections.Generic.List<ComboMenuWidget> confirmWidgets = new System.Collections.Generic.List<ComboMenuWidget>();
    private ComboPointer pointer;
    private bool confirming;
    private float openedAt;
    private InputAction escKey, backKey;

    private void OnAccessibilityChanged() { if (IsOpen) Refresh(); }

    private void OnEnable()
    {
        ComboAccessibility.Changed += OnAccessibilityChanged;
        escKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/escape");
        escKey.performed += c => OnBack();
        escKey.Enable();
        backKey = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/secondaryButton");
        backKey.performed += c => OnBack();
        backKey.Enable();
    }

    private void OnDisable()
    {
        ComboAccessibility.Changed -= OnAccessibilityChanged;
        foreach (InputAction a in new[] { escKey, backKey }) if (a != null) { a.Disable(); a.Dispose(); }
        escKey = backKey = null;
        if (IsOpen) { IsOpen = false; ComboPause.SetHold(false); if (pointer != null) pointer.End(); }
        if (card != null) Destroy(card);
    }

    private void Update()
    {
        if (!Waiting || IsOpen) return;
        if (ComboLevelLoader.Loading) return;
        if (pointer == null)
        {
            var pm = FindAnyObjectByType<ComboPauseMenu>();
            if (pm == null) return;                       // retry next frame (the menu builds its pointer lazily)
            pointer = pm.GetComponent<ComboPointer>();
            if (pointer == null) pointer = pm.gameObject.AddComponent<ComboPointer>();
        }
        Open();
    }

    private void Open()
    {
        if (card == null) Build();
        confirming = false;
        Refresh();
        IsOpen = true;
        openedAt = Time.unscaledTime;
        ComboPause.SetHold(true);
        card.SetActive(true);
        group.alpha = 1f;
        pointer.Begin(card.transform, mainWidgets);
        pointer.ArrowNavigation = true;
    }

    private void CloseCard()
    {
        IsOpen = false; Waiting = false;
        pointer.End();
        card.SetActive(false);
        ComboPause.SetHold(false);
    }

    // ---------------------------------------------------------------- content

    private void Refresh()
    {
        ComboSaveData unused = ComboSave.Data;
        int lvl = Mathf.Clamp(ComboSession.HighestLevelReached, 1, ComboSession.LevelCount);
        title.text = confirming ? "ERASE YOUR SAVE?" : "WELCOME BACK";
        if (confirming)
        {
            line1.text = ComboText.T("start.erase1");
            line2.text = ComboText.T("start.erase2");
            line3.text = "";
        }
        else
        {
            line1.text = ComboText.F("start.welcome", lvl, ComboSession.LevelNameOf(lvl));
            var sb = new StringBuilder("Best ranks: ");
            for (int l = 1; l <= ComboSession.LevelCount; l++)
            {
                int r = ComboSession.BestRank(l);
                sb.Append('L').Append(l).Append(' ').Append(r >= 0 ? ComboRank.Letter(r) : "-");
                if (l < ComboSession.LevelCount) sb.Append(", ");
            }
            line2.text = sb.ToString();
            line3.text = "Achievements " + ComboSession.AchievementsUnlocked + "/" + ComboSession.Achievements.Length;
        }
        continueBtn.gameObject.SetActive(!confirming); newBtn.gameObject.SetActive(!confirming);
        yesBtn.gameObject.SetActive(confirming); noBtn.gameObject.SetActive(confirming);
        hint.text = ComboText.T(ComboHints.Headset ? "hint.startCardHeadset" : "hint.startCardKeys");
    }

    // ---------------------------------------------------------------- actions

    private void OnContinue()
    {
        int lvl = Mathf.Clamp(ComboSession.HighestLevelReached, 1, ComboSession.LevelCount);
        CloseCard();
        ComboLevelLoader.Load(lvl);
    }

    private void OnNewGame()
    {
        confirming = true;
        Refresh();
        pointer.Begin(card.transform, confirmWidgets);
        pointer.ArrowNavigation = true;
        pointer.Highlight(noBtn);              // the safe button is the default
    }

    private void OnNo()
    {
        confirming = false;
        Refresh();
        pointer.Begin(card.transform, mainWidgets);
        pointer.ArrowNavigation = true;
    }

    private void OnYes()
    {
        CloseCard();
        ComboSave.Erase();
        ComboLevelLoader.LoadCourseStart();
    }

    private void OnBack()
    {
        if (!IsOpen || Time.unscaledTime - openedAt < 0.3f) return;
        if (confirming) OnNo();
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
        var tracker = FindAnyObjectByType<ComboTracker>();
        Transform parent = tracker != null && tracker.Owner != null ? tracker.Owner.transform : transform;
        RectTransform rt = ComboUiKit.Card("StartCard", parent, CardPixels, CardScale, LocalPosition, out group);
        group.interactable = true;
        card = rt.gameObject;
        ComboUiKit.Img("Border", rt, 0, 0, CardPixels.x, CardPixels.y, Gold);
        ComboUiKit.Img("Background", rt, 6, 6, CardPixels.x - 12, CardPixels.y - 12, new Color(0.03f, 0.04f, 0.09f, 0.97f));
        title = ComboUiKit.Txt("Title", rt, 30, 16, 940, 64, 50, TextAnchor.MiddleCenter, Gold, true);
        line1 = ComboUiKit.Txt("Line1", rt, 30, 88, 940, 56, 44, TextAnchor.MiddleCenter, Color.white, true);
        line2 = ComboUiKit.Txt("Line2", rt, 30, 148, 940, 52, 40, TextAnchor.MiddleCenter, Soft, false);
        line3 = ComboUiKit.Txt("Line3", rt, 30, 202, 940, 52, 40, TextAnchor.MiddleCenter, Soft, false);
        continueBtn = MakeButton("Continue", rt, 250, 272, 500, 80, "Continue", 44);
        newBtn = MakeButton("NewGame", rt, 250, 364, 500, 80, "New game", 44);
        yesBtn = MakeButton("Yes", rt, 250, 272, 500, 80, "Yes, erase", 44);
        noBtn = MakeButton("No", rt, 250, 364, 500, 80, "No", 44);
        hint = ComboUiKit.Txt("Hint", rt, 30, 462, 940, 52, 32, TextAnchor.MiddleCenter, new Color(0.65f, 0.7f, 0.8f), false);
        continueBtn.Clicked += OnContinue; newBtn.Clicked += OnNewGame; yesBtn.Clicked += OnYes; noBtn.Clicked += OnNo;
        mainWidgets.Add(continueBtn); mainWidgets.Add(newBtn);
        confirmWidgets.Add(yesBtn); confirmWidgets.Add(noBtn);
        ComboUiKit.Finish(rt, ComboCard.Mode.Zoom, true);
        card.SetActive(false);
    }
}

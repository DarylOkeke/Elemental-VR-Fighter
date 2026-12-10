using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Adds a "PRACTICE" button to the lobby at runtime (LobbyScene.unity is not edited). The lobby's Host Lobby and Quick Join
/// buttons are plain UI Buttons on the world-space LobbyCanvas (TrackedDeviceGraphicRaycaster); this clones one of them, so the clone
/// keeps whatever lets a close controller touch / ray press it, swaps the click action for PracticeSession.Begin(), tints it amber
/// and renames the label. The three buttons are then scaled and re-spaced in one centred row. Nothing else of the lobby is touched.
/// </summary>
public static class PracticeLobbyBootstrap
{
    public const string LobbySceneName = "LobbyScene";
    public const string PracticeButtonName = "Practice Button";
    public const string Label = "PRACTICE";

    // ---- layout (canvas units; the original buttons are 360 x 80 at x = -220 / +220) ----
    /// <summary>All three buttons are scaled by this so the row fits the 900 px wide panel; the look stays the same, just smaller.</summary>
    public const float ButtonScale = 0.75f;
    /// <summary>Distance between the button centres: x = -ButtonSpacing, 0, +ButtonSpacing (Host, Quick Join, Practice).</summary>
    public const float ButtonSpacing = 300f;
    /// <summary>Amber tint of the Practice button (the originals are blue).</summary>
    public static readonly Color PracticeColor = new Color(0.95f, 0.62f, 0.08f, 1f);

    private const string HostMethod = "HostLobby";
    private const string JoinMethod = "JoinRandom";
    private const int RetryFrames = 180;   // about 3 s: the lobby builds its UI in Awake, this only covers a slow first frame

    // AfterSceneLoad only runs for the first scene of the app; the lobby is also reached from the Level scenes and the arena,
    // so every later scene load is watched as well.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Begin(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Begin(scene); }

    private static void Begin(Scene scene)
    {
        if (!scene.IsValid() || scene.name != LobbySceneName) return;
        var go = new GameObject("Suhaas_PracticeLobbyBootstrap");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<Runner>();
    }

    private sealed class Runner : MonoBehaviour
    {
        private IEnumerator Start()
        {
            for (int i = 0; i < RetryFrames; i++)
            {
                if (TryBuild()) { Destroy(gameObject); yield break; }
                yield return null;
            }
            Debug.LogWarning("[Suhaas] No lobby button (Host Lobby / Quick Join) found to clone; the Practice button was not added.");
            Destroy(gameObject);
        }
    }

    private static bool TryBuild()
    {
        Button host = null, join = null;
        foreach (Button b in Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (b == null) continue;
            if (b.gameObject.name == PracticeButtonName) return true;   // already there (second scene load / second run)
            string m = FirstPersistentMethod(b);
            if (m == HostMethod && host == null) host = b;
            else if (m == JoinMethod && join == null) join = b;
        }
        if (host == null) host = FindByName("Host Lobby Button");
        if (join == null) join = FindByName("Quick Join Button");

        Button source = join != null ? join : host;
        if (source == null) return false;
        if (source.transform.parent == null) { Debug.LogWarning("[Suhaas] The lobby button has no parent; the Practice button was not added."); return true; }

        GameObject clone = Object.Instantiate(source.gameObject, source.transform.parent, false);
        clone.name = PracticeButtonName;
        clone.SetActive(true);

        var cloneBtn = clone.GetComponent<Button>();
        if (cloneBtn != null)
        {
            // Button.onClick.RemoveAllListeners() would only clear runtime listeners; the cloned persistent call to LobbyManager lives
            // in the serialized part of the event, so the whole event object is replaced.
            cloneBtn.onClick = new Button.ButtonClickedEvent();
            cloneBtn.onClick.AddListener(OnPracticePressed);
            cloneBtn.interactable = true;
        }
        else Debug.LogWarning("[Suhaas] The cloned lobby button has no Button component; it will not react.");

        var img = clone.GetComponent<Image>();
        if (img != null) img.color = PracticeColor;
        SetLabel(clone, Label);

        Layout(host, join, clone.GetComponent<RectTransform>());
        Debug.Log("[Suhaas] Practice button added to the lobby (cloned from '" + source.name + "').");
        return true;
    }

    private static Button FindByName(string objectName)
    {
        GameObject go = GameObject.Find(objectName);
        return go != null ? go.GetComponent<Button>() : null;
    }

    private static string FirstPersistentMethod(Button b)
    {
        return b.onClick.GetPersistentEventCount() > 0 ? b.onClick.GetPersistentMethodName(0) : "";
    }

    private static void SetLabel(GameObject root, string text)
    {
        TMP_Text tmp = root.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null) { tmp.text = text; return; }
        Text legacy = root.GetComponentInChildren<Text>(true);
        if (legacy != null) legacy.text = text;
        else Debug.LogWarning("[Suhaas] The cloned lobby button has no text child; its label was not changed.");
    }

    // One centred row, same y as the originals: Host Lobby, Quick Join, Practice. Only anchoredPosition and localScale change.
    private static void Layout(Button host, Button join, RectTransform practice)
    {
        RectTransform h = host != null ? host.GetComponent<RectTransform>() : null;
        RectTransform j = join != null ? join.GetComponent<RectTransform>() : null;
        RectTransform reference = h != null ? h : j;
        float y = reference != null ? reference.anchoredPosition.y : 0f;

        Place(h, -ButtonSpacing, y);
        Place(j, 0f, y);
        Place(practice, ButtonSpacing, y);
        if (h == null || j == null) Debug.LogWarning("[Suhaas] Only one original lobby button was found; the row may look uneven.");
    }

    private static void Place(RectTransform rt, float x, float y)
    {
        if (rt == null) return;
        rt.anchoredPosition = new Vector2(x, y);
        rt.localScale = Vector3.one * ButtonScale;
    }

    private static void OnPracticePressed() { PracticeSession.Begin(); }
}

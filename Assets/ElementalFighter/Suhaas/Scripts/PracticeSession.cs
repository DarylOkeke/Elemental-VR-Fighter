using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// State of the lobby "Practice" run (Combo Trials played by one player, started from the lobby). Static: <see cref="FromLobby"/>
/// is true from <see cref="Begin"/> until the player is back in the lobby. Scenes opened directly in the editor (ComboTest, the
/// Level scenes, ElementalArena) never set it, so they behave exactly as before.
/// </summary>
public static class PracticeSession
{
    public const string LobbySceneName = "LobbyScene";

    /// <summary>True while the player came from the lobby's Practice button and has not gone back yet.</summary>
    public static bool FromLobby { get; private set; }

    /// <summary>
    /// True once the bending rig is running in the current Level scene (set by PracticeRigSpawner). Only then are the trainer's
    /// simulated hits switched off; if the rig prefab is missing the trainer keeps working so the run is still playable.
    /// </summary>
    public static bool RealHitsActive { get; internal set; }

    private static bool returning;

    /// <summary>Lobby Practice button: Level 1 of the course, from scratch.</summary>
    public static void Begin()
    {
        if (ComboLevelLoader.Loading || returning) return;
        FromLobby = true;
        RealHitsActive = false;
        Debug.Log("[Suhaas] Practice started from the lobby.");
        ComboLevelLoader.LoadCourseStart();
    }

    /// <summary>Fade out, clear every pause / timescale / loader flag, load the lobby. Photon is not touched.</summary>
    public static void ReturnToLobby()
    {
        if (returning) return;
        returning = true;
        ComboFade.FadeOut(ComboLevelLoader.FadeSeconds, GoToLobbyNow);
    }

    private static void GoToLobbyNow()
    {
        ResetRunState();
        returning = false;
        Debug.Log("[Suhaas] Back to the lobby.");
        SceneManager.LoadScene(LobbySceneName);
    }

    // Everything a Level scene may have left behind: pause flags, timescale, loader, ultimate flag, course carry-over.
    private static void ResetRunState()
    {
        FromLobby = false;
        RealHitsActive = false;
        ComboPause.Set(false);
        ComboPause.SetHold(false);
        Time.timeScale = 1f;
        ComboLevelLoader.NotifyLoaded();     // Loading = false
        ComboSession.Reset();
        UltimateState.ForceReset();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        FromLobby = false; RealHitsActive = false; returning = false;
    }

    // Any arrival in the lobby ends the practice run (also covers a lobby opened some other way).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == LobbySceneName && FromLobby) ResetRunState();
    }
}

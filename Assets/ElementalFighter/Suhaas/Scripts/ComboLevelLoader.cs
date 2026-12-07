using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Loads the level scenes with a 0.4 s fade. In the editor it uses EditorSceneManager.LoadSceneInPlayMode with the asset
/// path (no Build Settings entry needed); in a player build it uses SceneManager.LoadScene with the scene NAME, so the
/// three scenes must be added to Build Settings at integration.
/// </summary>
public static class ComboLevelLoader
{
    public const string SceneFolder = "Assets/ElementalFighter/Suhaas/Scenes/";
    public static readonly string[] SceneNames = { "Level1_Embers", "Level2_Tides", "Level3_Storm" };
    public const float FadeSeconds = 0.4f;

    public static bool Loading { get; private set; }

    public static string ScenePath(int level)
    {
        return SceneFolder + SceneNames[Mathf.Clamp(level, 1, SceneNames.Length) - 1] + ".unity";
    }

    /// <summary>Fades out and loads a level; the session carry-over for that level is prepared first.</summary>
    public static void Load(int level, string scenePath = null)
    {
        if (Loading) return;
        Loading = true;
        ComboSession.PrepareLevel(level);
        if (string.IsNullOrEmpty(scenePath)) scenePath = ScenePath(level);
        ComboFade.FadeOut(FadeSeconds, () => LoadNow(scenePath));
    }

    /// <summary>Whole course back to Level 1 from scratch.</summary>
    public static void LoadCourseStart()
    {
        ComboSession.Reset();
        Load(1);
    }

    private static void LoadNow(string scenePath)
    {
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(Path.GetFileNameWithoutExtension(scenePath));
#endif
    }

    /// <summary>Called by the level controller once the new scene is running.</summary>
    public static void NotifyLoaded() { Loading = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Loading = false; }
}

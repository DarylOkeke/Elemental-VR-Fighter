using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Per-level bests (one entry per level 1..3).</summary>
[Serializable]
public class ComboLevelBest
{
    public int level;
    /// <summary>0 = D .. 4 = S, -1 = never finished.</summary>
    public int bestRank = -1;
    public string rankLetter = "-";
    public int bestRankPoints;
    /// <summary>Best level total (score + objective points + liquidation bonus).</summary>
    public float bestScore;
    /// <summary>Fastest active play time in seconds (0 = none).</summary>
    public float bestActiveSeconds;
    /// <summary>Per bonus objective: met at least once.</summary>
    public bool[] objectivesMet = new bool[4];
}

/// <summary>Settings stored in the save (they replace the old PlayerPrefs keys "EVF.combo.*").</summary>
[Serializable]
public class ComboSettingsData
{
    public bool hasValues;
    public bool migratedPrefs;
    public float tolerance = 1f;
    public float master = ComboAudio.DefaultMaster;
    public float music = ComboAudio.DefaultMusic;
    public float sfx = ComboAudio.DefaultSfx;
    public float height;
    public bool showControllerHints = true;
    // accessibility (part 9); old saves without these fields load with the defaults
    public bool highContrast;
    public int textSizeIndex;
    public bool simplifiedText;
}

/// <summary>The whole save file (JsonUtility).</summary>
[Serializable]
public class ComboSaveData
{
    public int version = ComboSave.CurrentVersion;
    public string savedAtUtc = "";
    public int sessionCount;
    public float totalPlaySeconds;
    public int highestLevelReached = 1;
    public int courseClearedCount;
    public float cumulativeScore;
    public ComboLevelBest[] levels = new ComboLevelBest[0];
    public ComboAchievementData[] achievements = new ComboAchievementData[0];
    public ComboHighlightData[] highlights = new ComboHighlightData[0];
    public ComboSettingsData settings = new ComboSettingsData();
}

/// <summary>
/// Inter-session save: one JSON file in Application.persistentDataPath (works on Quest without permissions). Writes go to a
/// .tmp file that is verified, then replace the real file (the previous one becomes .bak). Loading falls back to the .bak and
/// finally to a new save; a bad file is copied to .corrupt, never silently overwritten by an empty one. Autosave requests are
/// coalesced to at most one write per second and wait while a level loads.
/// </summary>
public static class ComboSave
{
    public const int CurrentVersion = 1;
    public const string FileName = "evf_combo_save.json", TmpName = "evf_combo_save.tmp", BakName = "evf_combo_save.bak", CorruptName = "evf_combo_save.corrupt";
    public const float MinInterval = 1f;

    /// <summary>Raised after a successful write (reason: "level", "achievement", "settings", "session", "quit"...).</summary>
    public static event Action<string> Saved;

    private static ComboSaveData data;
    private static bool dirty, loaded, sessionStarted;
    private static float lastWrite = -10f, sessionStart, baseSeconds;
    private static DateTime lastSavedUtc = DateTime.MinValue;
    private static string pendingReason = "";

    public static string Dir { get { return Application.persistentDataPath; } }
    public static string FilePath { get { return Path.Combine(Dir, FileName); } }
    private static string TmpPath { get { return Path.Combine(Dir, TmpName); } }
    private static string BakPath { get { return Path.Combine(Dir, BakName); } }
    private static string CorruptPath { get { return Path.Combine(Dir, CorruptName); } }

    public static ComboSaveData Data { get { EnsureLoaded(); return data; } }
    public static bool IsLoaded { get { return loaded; } }
    public static DateTime LastSavedUtc { get { return lastSavedUtc; } }
    public static int SessionCount { get { return Data.sessionCount; } }

    /// <summary>Highest level reached beyond 1, any achievement, or any best rank.</summary>
    public static bool HasProgress
    {
        get
        {
            if (ComboSession.HighestLevelReached > 1 || ComboSession.AchievementsUnlocked > 0) return true;
            for (int l = 1; l <= ComboSession.LevelCount; l++) if (ComboSession.BestRank(l) >= 0) return true;
            return false;
        }
    }

    /// <summary>"Saved 3 min ago - session 4" for the pause menu footer.</summary>
    public static string StatusLine
    {
        get
        {
            int session = Data.sessionCount;
            if (lastSavedUtc == DateTime.MinValue) return "Not saved yet - session " + session;
            double s = (DateTime.UtcNow - lastSavedUtc).TotalSeconds;
            string ago = s < 60 ? "just now" : s < 3600 ? Mathf.FloorToInt((float)s / 60f) + " min ago" : s < 86400 ? Mathf.FloorToInt((float)s / 3600f) + " h ago" : Mathf.FloorToInt((float)s / 86400f) + " d ago";
            return "Saved " + ago + " - session " + session;
        }
    }

    // ---------------------------------------------------------------- startup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        data = null; dirty = false; loaded = false; sessionStarted = false; lastWrite = -10f; lastSavedUtc = DateTime.MinValue; Saved = null; pendingReason = "";
    }

    /// <summary>Before the first scene (after the static resets of the session classes): load the file and fill the session.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadAtStartup()
    {
        EnsureLoaded();
        if (!sessionStarted)
        {
            sessionStarted = true;
            data.sessionCount++;
            RequestSave("session");
        }
        ComboSession.AchievementUnlocked += OnAchievement;
        var go = new GameObject("ComboSaveDriver");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        go.AddComponent<ComboSaveDriver>();
    }

    private static void OnAchievement(ComboAchievementData a) { RequestSave("achievement"); }

    public static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        sessionStart = Time.realtimeSinceStartup;
        data = Read();
        baseSeconds = data.totalPlaySeconds;
        DateTime t;
        if (DateTime.TryParse(data.savedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) lastSavedUtc = t.ToUniversalTime();
        ComboSession.ApplySave(data);
        ComboSettings.MigratePrefsOnce(data.settings);
        ComboSettings.ApplyStartup();
    }

    // ---------------------------------------------------------------- reading

    private static ComboSaveData Read()
    {
        try
        {
            ComboSaveData d;
            string why;
            if (!File.Exists(FilePath))
            {
                // an interrupted write may have left only the backup
                if (File.Exists(BakPath) && TryParse(BakPath, out d, out why))
                {
                    Debug.LogWarning("[ComboSave] Save file missing, restored from the backup " + BakPath);
                    return d;
                }
                Debug.Log("[ComboSave] No save file yet, starting a new save (" + FilePath + ").");
                return new ComboSaveData();
            }
            if (TryParse(FilePath, out d, out why)) return d;
            Debug.LogWarning("[ComboSave] Save file unusable (" + why + "). Keeping a copy as " + CorruptName + ", trying the backup.");
            try { File.Copy(FilePath, CorruptPath, true); } catch (Exception e) { Debug.LogWarning("[ComboSave] Could not copy the bad file: " + e.Message); }
            if (File.Exists(BakPath) && TryParse(BakPath, out d, out why))
            {
                Debug.LogWarning("[ComboSave] Restored from the backup " + BakPath);
                return d;
            }
            Debug.LogWarning("[ComboSave] No usable backup, starting a new save. The bad file is kept as " + CorruptPath);
        }
        catch (Exception e) { Debug.LogWarning("[ComboSave] Could not read the save, starting a new save: " + e.Message); }
        return new ComboSaveData();
    }

    private static bool TryParse(string path, out ComboSaveData d, out string why)
    {
        d = null; why = "";
        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) { why = "empty file"; return false; }
            d = JsonUtility.FromJson<ComboSaveData>(json);
            if (d == null) { why = "no data"; return false; }
            if (d.version != CurrentVersion) { why = "unknown version " + d.version; d = null; return false; }
            if (d.settings == null) d.settings = new ComboSettingsData();
            if (d.levels == null) d.levels = new ComboLevelBest[0];
            if (d.achievements == null) d.achievements = new ComboAchievementData[0];
            if (d.highlights == null) d.highlights = new ComboHighlightData[0];
            return true;
        }
        catch (Exception e) { why = e.Message; d = null; return false; }
    }

    // ---------------------------------------------------------------- writing

    /// <summary>Marks the save dirty; the driver writes it at most once per second and never while a level loads.</summary>
    public static void RequestSave(string reason)
    {
        EnsureLoaded();
        dirty = true;
        pendingReason = string.IsNullOrEmpty(pendingReason) || reason == "achievement" || reason == "level" ? reason : pendingReason;
    }

    /// <summary>Called every frame by the driver.</summary>
    public static void Tick()
    {
        if (!dirty || ComboLevelLoader.Loading) return;
        if (Time.realtimeSinceStartup - lastWrite < MinInterval) return;
        WriteNow(pendingReason);
    }

    /// <summary>Pause / focus loss / quit: writes at once (a write less than a second ago with nothing new is skipped).</summary>
    public static void Flush(string reason)
    {
        if (!loaded) return;
        if (!dirty && Time.realtimeSinceStartup - lastWrite < MinInterval) return;
        WriteNow(reason);
    }

    private static void WriteNow(string reason)
    {
        if (!loaded || data == null) return;
        try
        {
            ComboSession.FillSave(data);
            data.version = CurrentVersion;
            data.savedAtUtc = DateTime.UtcNow.ToString("o");
            data.totalPlaySeconds = baseSeconds + Mathf.Max(0f, Time.realtimeSinceStartup - sessionStart);
            string json = JsonUtility.ToJson(data, true);
            Directory.CreateDirectory(Dir);
            File.WriteAllText(TmpPath, json);
            ComboSaveData check; string why;
            if (!TryParse(TmpPath, out check, out why)) { Debug.LogWarning("[ComboSave] The new save did not verify (" + why + "); the old file is untouched."); return; }
            if (File.Exists(FilePath))
            {
                try { File.Replace(TmpPath, FilePath, BakPath); }
                catch (Exception)
                {
                    // File.Replace is not available everywhere: copy the old file to .bak, then move the new one in
                    File.Copy(FilePath, BakPath, true);
                    File.Delete(FilePath);
                    File.Move(TmpPath, FilePath);
                }
            }
            else File.Move(TmpPath, FilePath);
            dirty = false; pendingReason = "";
            lastWrite = Time.realtimeSinceStartup;
            lastSavedUtc = DateTime.UtcNow;
            if (Saved != null) Saved(reason);
        }
        catch (Exception e)
        {
            lastWrite = Time.realtimeSinceStartup;   // do not retry every frame
            Debug.LogWarning("[ComboSave] Could not write the save file " + FilePath + ": " + e.Message);
        }
    }

    // ---------------------------------------------------------------- erase

    /// <summary>"New game": deletes the progress (the settings are kept) and the old files, then writes a fresh, empty save.</summary>
    public static void Erase()
    {
        EnsureLoaded();
        ComboSettingsData keep = data.settings;
        ComboSession.EraseProgress();
        data = new ComboSaveData { sessionCount = data.sessionCount, settings = keep };
        baseSeconds = 0f; sessionStart = Time.realtimeSinceStartup;
        DeleteFiles();
        dirty = true;
        WriteNow("new game");
    }

    public static void DeleteFiles()
    {
        foreach (string p in new[] { FilePath, TmpPath, BakPath, CorruptPath })
        {
            try { if (File.Exists(p)) File.Delete(p); }
            catch (Exception e) { Debug.LogWarning("[ComboSave] Could not delete " + p + ": " + e.Message); }
        }
    }

    // ---------------------------------------------------------------- debug

    public static string InfoLine()
    {
        long size = 0; try { if (File.Exists(FilePath)) size = new FileInfo(FilePath).Length; } catch (Exception) { }
        string when = lastSavedUtc == DateTime.MinValue ? "never" : lastSavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        return FilePath + "  (" + size + " bytes, last saved " + when + ", session " + (data != null ? data.sessionCount : 0) + ")";
    }
}

/// <summary>Hidden driver: coalesced autosave, Quest sleep / focus loss / quit flush, and the F8 save-info key.</summary>
public sealed class ComboSaveDriver : MonoBehaviour
{
    private InputAction infoKey;
    private string line = "";
    private float lineUntil;

    private void OnEnable()
    {
        infoKey = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/f8");
        infoKey.performed += c =>
        {
            string info = ComboSave.InfoLine();
            Debug.Log("[ComboSave] " + info);
            if (!ComboHints.Headset) { line = "Saved to " + ComboSave.FilePath; lineUntil = Time.unscaledTime + 4f; }   // laptop only
        };
        infoKey.Enable();
    }

    private void OnDisable() { if (infoKey != null) { infoKey.Disable(); infoKey.Dispose(); infoKey = null; } }

    private void Update() { ComboSave.Tick(); }

    private void OnApplicationPause(bool paused) { if (paused) ComboSave.Flush("pause"); }
    private void OnApplicationFocus(bool focus) { if (!focus) ComboSave.Flush("focus"); }
    private void OnApplicationQuit() { ComboSave.Flush("quit"); }

    private void OnGUI()
    {
        if (Time.unscaledTime >= lineUntil || string.IsNullOrEmpty(line)) return;
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(new Rect(10f, Screen.height - 34f, Mathf.Min(Screen.width - 20f, 900f), 24f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(16f, Screen.height - 32f, Screen.width - 32f, 22f), line);
    }
}

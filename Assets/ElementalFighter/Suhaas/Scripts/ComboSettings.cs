using UnityEngine;

/// <summary>
/// Menu settings, stored in the save file (ComboSave.Data.settings). The old PlayerPrefs keys ("EVF.combo.*") are read once to
/// migrate an existing player's values (<see cref="MigratePrefsOnce"/>) and never written again. Restart never touches them.
/// </summary>
public static class ComboSettings
{
    private const string Prefix = "EVF.combo.";
    private const string KeyTolerance = Prefix + "tolerance", KeyMaster = Prefix + "master", KeyMusic = Prefix + "music",
                         KeySfx = Prefix + "sfx", KeyHeight = Prefix + "height", KeyHints = Prefix + "hints";

    /// <summary>One time: copies old PlayerPrefs values into the save (only if the save has no settings yet).</summary>
    public static void MigratePrefsOnce(ComboSettingsData s)
    {
        if (s == null || s.migratedPrefs) return;
        s.migratedPrefs = true;
        if (s.hasValues) { ComboSave.RequestSave("settings"); return; }
        bool any = false;
        if (PlayerPrefs.HasKey(KeyTolerance)) { s.tolerance = PlayerPrefs.GetFloat(KeyTolerance); any = true; }
        if (PlayerPrefs.HasKey(KeyMaster)) { s.master = PlayerPrefs.GetFloat(KeyMaster); any = true; }
        if (PlayerPrefs.HasKey(KeyMusic)) { s.music = PlayerPrefs.GetFloat(KeyMusic); any = true; }
        if (PlayerPrefs.HasKey(KeySfx)) { s.sfx = PlayerPrefs.GetFloat(KeySfx); any = true; }
        if (PlayerPrefs.HasKey(KeyHeight)) { s.height = PlayerPrefs.GetFloat(KeyHeight); any = true; }
        if (PlayerPrefs.HasKey(KeyHints)) { s.showControllerHints = PlayerPrefs.GetInt(KeyHints, 1) != 0; any = true; }
        if (any) { s.hasValues = true; Debug.Log("[ComboSettings] Migrated the old PlayerPrefs settings into the save file."); }
        ComboSave.RequestSave("settings");
    }

    /// <summary>Before the first scene: audio and height from the save (tolerance needs the scene's ComboTuning, see <see cref="Load"/>).</summary>
    public static void ApplyStartup()
    {
        ComboSettingsData s = ComboSave.Data.settings;
        ComboAccessibility.LoadFrom(s);                 // independent of hasValues
        if (!s.hasValues) return;
        ComboAudio.SetAll(s.master, s.music, s.sfx);
        ComboHeightAdjust.SetOffset(s.height);
    }

    public static void Load(ComboTuning tuning)
    {
        ComboSettingsData s = ComboSave.Data.settings;
        ComboAccessibility.LoadFrom(s);
        if (!s.hasValues) return;
        if (tuning != null) tuning.SetToleranceScale(s.tolerance);
        ComboAudio.SetAll(s.master, s.music, s.sfx);
        ComboHeightAdjust.SetOffset(s.height);
    }

    public static void Save(ComboTuning tuning)
    {
        ComboSettingsData s = ComboSave.Data.settings;
        float tol = tuning != null ? tuning.ToleranceScale : s.tolerance;
        bool changed = !s.hasValues || !Mathf.Approximately(s.tolerance, tol) || !Mathf.Approximately(s.master, ComboAudio.MasterVolume)
                       || !Mathf.Approximately(s.music, ComboAudio.MusicVolume) || !Mathf.Approximately(s.sfx, ComboAudio.SfxVolume)
                       || !Mathf.Approximately(s.height, ComboHeightAdjust.Offset);
        s.tolerance = tol; s.master = ComboAudio.MasterVolume; s.music = ComboAudio.MusicVolume; s.sfx = ComboAudio.SfxVolume;
        s.height = ComboHeightAdjust.Offset;
        s.hasValues = true;
        if (changed) ComboSave.RequestSave("settings");
    }
}

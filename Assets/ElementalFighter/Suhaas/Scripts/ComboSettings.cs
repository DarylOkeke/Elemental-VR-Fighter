using UnityEngine;

/// <summary>Persists the menu settings in PlayerPrefs (keys prefixed "EVF.combo."). Restart never touches them.</summary>
public static class ComboSettings
{
    private const string Prefix = "EVF.combo.";
    private const string KeyTolerance = Prefix + "tolerance";
    private const string KeyMaster = Prefix + "master";
    private const string KeyMusic = Prefix + "music";
    private const string KeySfx = Prefix + "sfx";
    private const string KeyHeight = Prefix + "height";

    public static void Load(ComboTuning tuning)
    {
        if (tuning != null && PlayerPrefs.HasKey(KeyTolerance)) tuning.SetToleranceScale(PlayerPrefs.GetFloat(KeyTolerance));
        if (PlayerPrefs.HasKey(KeyMaster) || PlayerPrefs.HasKey(KeyMusic) || PlayerPrefs.HasKey(KeySfx))
        {
            ComboAudio.SetAll(PlayerPrefs.GetFloat(KeyMaster, ComboAudio.DefaultMaster),
                              PlayerPrefs.GetFloat(KeyMusic, ComboAudio.DefaultMusic),
                              PlayerPrefs.GetFloat(KeySfx, ComboAudio.DefaultSfx));
        }
        if (PlayerPrefs.HasKey(KeyHeight)) ComboHeightAdjust.SetOffset(PlayerPrefs.GetFloat(KeyHeight));
    }

    public static void Save(ComboTuning tuning)
    {
        if (tuning != null) PlayerPrefs.SetFloat(KeyTolerance, tuning.ToleranceScale);
        PlayerPrefs.SetFloat(KeyMaster, ComboAudio.MasterVolume);
        PlayerPrefs.SetFloat(KeyMusic, ComboAudio.MusicVolume);
        PlayerPrefs.SetFloat(KeySfx, ComboAudio.SfxVolume);
        PlayerPrefs.SetFloat(KeyHeight, ComboHeightAdjust.Offset);
        PlayerPrefs.Save();
    }
}

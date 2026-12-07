using System;
using UnityEngine;

/// <summary>
/// Volume settings for ComboTest. Master = AudioListener.volume, music = ComboMusic.MusicVolume, SFX = a multiplier for
/// every non-music sound the combo system plays (sandbox chime, music stingers, lure pulse, the slider test beep).
/// </summary>
public static class ComboAudio
{
    public const float DefaultMaster = 1f, DefaultMusic = 0.5f, DefaultSfx = 0.8f;

    private static float master = DefaultMaster, music = DefaultMusic, sfx = DefaultSfx;
    private static ComboMusic musicSource;

    public static event Action Changed;

    public static float MasterVolume { get { return master; } set { Set(ref master, value); } }
    public static float MusicVolume { get { return music; } set { Set(ref music, value); } }
    public static float SfxVolume { get { return sfx; } set { Set(ref sfx, value); } }

    private static void Set(ref float field, float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Approximately(field, value)) return;
        field = value;
        Apply();
        Changed?.Invoke();
    }

    /// <summary>Pushes the values to AudioListener and the music component.</summary>
    public static void Apply()
    {
        AudioListener.volume = master;
        if (musicSource != null) musicSource.MusicVolume = music;
    }

    public static void ResetAudio()
    {
        master = DefaultMaster; music = DefaultMusic; sfx = DefaultSfx;
        Apply();
        Changed?.Invoke();
    }

    /// <summary>Loads all three without raising Changed per value (ComboSettings).</summary>
    public static void SetAll(float masterValue, float musicValue, float sfxValue)
    {
        master = Mathf.Clamp01(masterValue); music = Mathf.Clamp01(musicValue); sfx = Mathf.Clamp01(sfxValue);
        Apply();
        Changed?.Invoke();
    }

    public static void RegisterMusic(ComboMusic m)
    {
        musicSource = m;
        Apply();
    }

    public static void UnregisterMusic(ComboMusic m) { if (musicSource == m) musicSource = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        master = DefaultMaster; music = DefaultMusic; sfx = DefaultSfx; musicSource = null; Changed = null;
    }
}

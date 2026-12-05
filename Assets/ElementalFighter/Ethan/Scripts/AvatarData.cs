using System;
using Photon.Pun;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// Keys used in Photon Player custom properties (these sync to everyone automatically, incl. late joiners).
public static class PropKeys
{
    public const string Avatar = "av", Hat = "hat", Glasses = "gls", Hair = "hair", Clothes = "clo",
                        Sliders = "sld", Role = "role", Team = "team";
}

/// 13 sliders -> max points for "Avatar Slider Content". All values stored normalized 0..1.
public enum AvatarSliderId
{
    Height, BodyWidth, HeadSize, HandSize,
    SkinHue, SkinBrightness, HairHue,
    ClothesHue, ClothesBrightness,
    HatSize, HatHeight, GlassesSize, EyeSize
}

[Serializable]
public class AvatarData
{
    public const int SliderCount = 13;
    public int avatar;          // which avatar prefab
    public int hat = -1;        // -1 = none
    public int glasses = -1;    // -1 = none
    public int hair;
    public int clothes;
    public float[] sliders = Defaults();

    public static float[] Defaults()
    {
        var s = new float[SliderCount];
        for (int i = 0; i < s.Length; i++) s[i] = 0.5f;
        return s;
    }

    public Hashtable ToHashtable() => new Hashtable
    {
        { PropKeys.Avatar, avatar }, { PropKeys.Hat, hat }, { PropKeys.Glasses, glasses },
        { PropKeys.Hair, hair }, { PropKeys.Clothes, clothes }, { PropKeys.Sliders, (float[])sliders.Clone() }
    };

    public static AvatarData FromProps(Hashtable p)
    {
        var d = new AvatarData();
        if (p == null) return d;
        if (p.TryGetValue(PropKeys.Avatar, out var a)) d.avatar = Convert.ToInt32(a);
        if (p.TryGetValue(PropKeys.Hat, out var h)) d.hat = Convert.ToInt32(h);
        if (p.TryGetValue(PropKeys.Glasses, out var g)) d.glasses = Convert.ToInt32(g);
        if (p.TryGetValue(PropKeys.Hair, out var hr)) d.hair = Convert.ToInt32(hr);
        if (p.TryGetValue(PropKeys.Clothes, out var c)) d.clothes = Convert.ToInt32(c);
        if (p.TryGetValue(PropKeys.Sliders, out var s) && s is float[] arr && arr.Length == SliderCount) d.sliders = arr;
        return d;
    }
}

/// The local player's chosen look. Static so it survives the lobby -> game scene change; saved in PlayerPrefs.
public static class AvatarProfile
{
    const string PrefKey = "avatar_profile_v1";
    static bool loaded;
    public static AvatarData Current { get; private set; } = new AvatarData();
    public static event Action Changed;     // local preview listens to this

    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        var json = PlayerPrefs.GetString(PrefKey, "");
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            Current = JsonUtility.FromJson<AvatarData>(json);
            if (Current.sliders == null || Current.sliders.Length != AvatarData.SliderCount) Current.sliders = AvatarData.Defaults();
        }
        catch { Current = new AvatarData(); }
    }

    public static void NotifyChanged() { Changed?.Invoke(); }

    /// Save + publish to the network. Everyone's AvatarAppearance reacts to OnPlayerPropertiesUpdate.
    public static void Push()
    {
        PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(Current));
        if (PhotonNetwork.LocalPlayer != null) PhotonNetwork.LocalPlayer.SetCustomProperties(Current.ToHashtable());
    }
}

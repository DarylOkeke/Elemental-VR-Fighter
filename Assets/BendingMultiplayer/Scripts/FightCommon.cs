using Photon.Pun;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// <summary>Photon property keys used by the fight flow (room + player custom properties).</summary>
public static class FightKeys
{
    // player props
    public const string Element = "elem";
    public const string Ready = "rdy";
    public const string Dealt = "dealt";
    // room props
    public const string State = "ms";
    public const string Round = "mr";
    public const string StateTime = "mt";
    public const string Seq = "msq";
    public const string Winner = "mwin";
    public const string WinsPrefix = "w"; // "w<actorNumber>"
}

/// <summary>Local per-match stats (published to a player property at round/match end).</summary>
public static class MatchStats
{
    public static float DamageDealt;
}

/// <summary>The element this player picked in the lobby. Survives scene loads via PlayerPrefs + Photon player props.</summary>
public static class FightProfile
{
    const string PrefKey = "fight_element";
    static bool loaded;

    public static ElementMenuSelector.BendingElement Element { get; private set; } = ElementMenuSelector.BendingElement.Fire;

    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        Element = (ElementMenuSelector.BendingElement)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 2), 0, 4);
    }

    public static void SetElement(int index)
    {
        loaded = true;
        Element = (ElementMenuSelector.BendingElement)Mathf.Clamp(index, 0, 4);
        PlayerPrefs.SetInt(PrefKey, (int)Element);
        Push();
    }

    public static void Push()
    {
        Load();
        if (PhotonNetwork.LocalPlayer != null)
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { FightKeys.Element, (int)Element } });
    }
}

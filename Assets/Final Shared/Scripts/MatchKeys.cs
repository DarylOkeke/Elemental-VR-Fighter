using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public enum MatchPhase
{
    WaitingForPlayers = 0,
    WaitingReady = 1,
    Countdown = 2,
    Fighting = 3,
    RoundEnd = 4,
    Summary = 5
}

/// <summary>Property keys + tiny helpers shared by lobby, arena and HUD scripts.</summary>
public static class MatchKeys
{
    // ---- Player custom properties ----
    public const string Element = "el";        // int (ElementType), set in the lobby
    public const string Ready = "rdy";         // bool
    public const string InArena = "arena";     // bool, set after the avatar was spawned
    public const string Seat = "seat";         // int 0/1, fixed when the arena loads
    public const string DamageTaken = "dt";    // float, published when the match ends

    // ---- Room custom properties (owned by the master client) ----
    public const string Phase = "ph";          // int (MatchPhase)
    public const string PhaseStart = "pt";     // double, PhotonNetwork.Time when the phase began
    public const string Round = "rd";          // int, 1-based
    public const string Wins0 = "w0";
    public const string Wins1 = "w1";
    public const string LastRoundWinner = "lw";// -1 = draw
    public const string RoundLog = "rl";       // "0,1,-1" winners per finished round
    public const string MatchWinner = "mw";    // seat
    public const string Forfeit = "ff";        // bool

    public static void SetLocal(string key, object value)
    {
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { key, value } });
    }

    public static bool Has(Player p, string key) => p != null && p.CustomProperties.ContainsKey(key);

    public static bool HasElement(Player p) => Has(p, Element);

    public static ElementType GetElement(Player p)
    {
        if (p != null && p.CustomProperties.ContainsKey(Element))
        {
            return (ElementType)System.Convert.ToInt32(p.CustomProperties[Element]);
        }
        return ElementType.Fire;
    }

    public static bool GetBool(Player p, string key)
    {
        return p != null && p.CustomProperties.ContainsKey(key) && (bool)p.CustomProperties[key];
    }

    public static float GetFloat(Player p, string key)
    {
        return p != null && p.CustomProperties.ContainsKey(key) ? System.Convert.ToSingle(p.CustomProperties[key]) : 0f;
    }

    public static int SeatOf(Player p)
    {
        return p != null && p.CustomProperties.ContainsKey(Seat) ? System.Convert.ToInt32(p.CustomProperties[Seat]) : -1;
    }

    public static Player PlayerAtSeat(int seat)
    {
        Player[] list = PhotonNetwork.PlayerList;
        for (int i = 0; i < list.Length; i++)
        {
            if (SeatOf(list[i]) == seat)
            {
                return list[i];
            }
        }
        return null;
    }

    public static string NameOfSeat(int seat)
    {
        Player p = PlayerAtSeat(seat);
        if (p == null)
        {
            return "Player " + (seat + 1);
        }
        return string.IsNullOrEmpty(p.NickName) ? "Player " + (seat + 1) : p.NickName;
    }
}

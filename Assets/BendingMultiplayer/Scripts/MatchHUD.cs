using Photon.Pun;
using TMPro;
using UnityEngine;

/// <summary>
/// Arena scene. One world-space (or head-locked) canvas with up to four TMP texts.
/// Reads everything from MatchManager / PlayerHealth, owns no state.
/// </summary>
public class MatchHUD : MonoBehaviour
{
    public TMP_Text statusText;          // big centre message: waiting / ready / countdown / round result
    public TMP_Text scoreText;           // "Alice 1 - 0 Bob"
    public TMP_Text myHealthText;
    public TMP_Text opponentHealthText;

    [Tooltip("If set, this HUD is only shown to the player in that seat (one canvas per seat).")]
    public Canvas canvas;
    public int onlySeat = -1;

    private void Update()
    {
        MatchManager m = MatchManager.Instance;
        if (m == null || !PhotonNetwork.InRoom)
        {
            return;
        }

        if (canvas != null)
        {
            bool mine = onlySeat < 0 || m.LocalSeat == onlySeat;
            if (canvas.enabled != mine) canvas.enabled = mine;
        }

        int mySeat = m.LocalSeat;
        int oppSeat = mySeat == 0 ? 1 : 0;

        if (statusText != null) statusText.text = BuildStatus(m, mySeat, oppSeat);

        if (scoreText != null)
        {
            scoreText.text = MatchKeys.NameOfSeat(0) + "  " + m.Wins[0] + " - " + m.Wins[1] + "  " + MatchKeys.NameOfSeat(1);
        }

        if (myHealthText != null) myHealthText.text = "HP " + HealthOf(mySeat);
        if (opponentHealthText != null) opponentHealthText.text = MatchKeys.NameOfSeat(oppSeat) + "  HP " + HealthOf(oppSeat);
    }

    private static string HealthOf(int seat)
    {
        for (int i = 0; i < PlayerHealth.All.Count; i++)
        {
            PlayerHealth h = PlayerHealth.All[i];
            if (h != null && MatchKeys.SeatOf(h.photonView.Owner) == seat)
            {
                return Mathf.CeilToInt(h.Health).ToString();
            }
        }
        return "--";
    }

    private static string BuildStatus(MatchManager m, int mySeat, int oppSeat)
    {
        switch (m.Phase)
        {
            case MatchPhase.WaitingForPlayers:
                return "Waiting for opponent...";

            case MatchPhase.WaitingReady:
                bool me = MatchKeys.GetBool(PhotonNetwork.LocalPlayer, MatchKeys.Ready);
                bool opp = MatchKeys.GetBool(MatchKeys.PlayerAtSeat(oppSeat), MatchKeys.Ready);
                return "Press READY\nYou: " + (me ? "READY" : "not ready") + "   Opponent: " + (opp ? "READY" : "not ready");

            case MatchPhase.Countdown:
                return "Round " + m.Round + "\n" + Mathf.CeilToInt(m.CountdownRemaining);

            case MatchPhase.Fighting:
                return (PhotonNetwork.Time - m.PhaseStart) < 1.5 ? "FIGHT!" : "";

            case MatchPhase.RoundEnd:
                return m.LastRoundWinner < 0
                    ? "Double KO - round replays"
                    : MatchKeys.NameOfSeat(m.LastRoundWinner) + " wins the round";

            case MatchPhase.Summary:
                return "Match over";
        }
        return "";
    }
}

using Photon.Pun;
using Photon.Realtime;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Arena scene. Panel shown in the same scene once the phase is Summary. Place it between the two spawn
/// points at eye height (both players face the arena centre). Wire the "Back to lobby" PokeButton to
/// MatchManager.ReturnToLobby.
/// </summary>
public class SummaryPanel : MonoBehaviour
{
    public GameObject root;
    public TMP_Text titleText;
    public TMP_Text scoreText;
    public TMP_Text roundsText;
    public TMP_Text statsText;

    [Tooltip("-1 = everyone, 0/1 = only the player in that seat (one panel per seat).")]
    public int onlySeat = -1;
    [Tooltip("Extra objects shown only during the summary, e.g. the Back to lobby button.")]
    public GameObject[] extraObjects;

    private float nextRefresh;

    private void Start()
    {
        if (root != null) root.SetActive(false);
        if (extraObjects != null)
        {
            for (int i = 0; i < extraObjects.Length; i++)
            {
                if (extraObjects[i] != null) extraObjects[i].SetActive(false);
            }
        }
    }

    private void Update()
    {
        MatchManager m = MatchManager.Instance;
        if (m == null || root == null)
        {
            return;
        }

        bool show = m.Phase == MatchPhase.Summary && (onlySeat < 0 || m.LocalSeat == onlySeat);
        if (root.activeSelf != show)
        {
            root.SetActive(show);
        }
        if (extraObjects != null)
        {
            for (int i = 0; i < extraObjects.Length; i++)
            {
                if (extraObjects[i] != null && extraObjects[i].activeSelf != show)
                {
                    extraObjects[i].SetActive(show);
                }
            }
        }
        if (!show || Time.time < nextRefresh)
        {
            return;
        }
        nextRefresh = Time.time + 0.25f;   // damage stats arrive a moment after the phase change

        string winner = MatchKeys.NameOfSeat(m.MatchWinner);
        if (titleText != null)
        {
            titleText.text = m.Forfeit ? winner + " wins (opponent left)" : winner + " wins!";
        }
        if (scoreText != null)
        {
            scoreText.text = MatchKeys.NameOfSeat(0) + "  " + m.Wins[0] + " - " + m.Wins[1] + "  " + MatchKeys.NameOfSeat(1);
        }
        if (roundsText != null)
        {
            roundsText.text = BuildRounds(m);
        }
        if (statsText != null)
        {
            statsText.text = BuildStats();
        }
    }

    private static string BuildRounds(MatchManager m)
    {
        if (string.IsNullOrEmpty(m.RoundLog))
        {
            return "";
        }

        StringBuilder sb = new StringBuilder();
        string[] parts = m.RoundLog.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            int seat = int.Parse(parts[i]);
            sb.Append("Round ").Append(i + 1).Append(": ")
              .AppendLine(seat < 0 ? "draw" : MatchKeys.NameOfSeat(seat));
        }
        return sb.ToString();
    }

    private static string BuildStats()
    {
        Player a = MatchKeys.PlayerAtSeat(0);
        Player b = MatchKeys.PlayerAtSeat(1);

        // Damage dealt = what the opponent actually lost (the owner's number is the authoritative one).
        float takenA = MatchKeys.GetFloat(a, MatchKeys.DamageTaken);
        float takenB = MatchKeys.GetFloat(b, MatchKeys.DamageTaken);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine(Line(0, a, takenB, takenA));
        sb.AppendLine(Line(1, b, takenA, takenB));
        return sb.ToString();
    }

    private static string Line(int seat, Player p, float dealt, float taken)
    {
        string element = p != null ? MatchKeys.GetElement(p).ToString() : "-";
        return MatchKeys.NameOfSeat(seat) + " (" + element + ")  dealt " + Mathf.RoundToInt(dealt) + "  taken " + Mathf.RoundToInt(taken);
    }
}

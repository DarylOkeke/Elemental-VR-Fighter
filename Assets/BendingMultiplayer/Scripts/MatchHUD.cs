using System.Linq;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;

/// <summary>World-space HUD that floats in front of the local head: countdown, health, rounds, results.</summary>
public class MatchHUD : MonoBehaviour
{
    public TMP_Text banner, info, score;
    public float distance = 2.2f;
    public float heightOffset = -0.05f;
    public float follow = 6f;

    void LateUpdate()
    {
        FollowHead();

        MatchManager m = MatchManager.Instance;
        if (m == null || !PhotonNetwork.InRoom) { Set("", "", ""); return; }

        Player me = PhotonNetwork.LocalPlayer;
        Player opp = m.Fighters().FirstOrDefault(p => p.ActorNumber != me.ActorNumber);
        int myW = m.Wins(me.ActorNumber);
        int opW = opp != null ? m.Wins(opp.ActorNumber) : 0;
        string rounds = "Rounds  You " + myW + " - " + opW + " Opp   (first to " + m.RoundsToWin + ")";
        string hp = "HP  You " + Mathf.CeilToInt(m.HealthOf(me)) + (opp != null ? "   |   Opp " + Mathf.CeilToInt(m.HealthOf(opp)) : "");
        double age = m.StateAge;

        switch (m.State)
        {
            case MatchState.Waiting:
            {
                int f = m.Fighters().Count;
                int ready = m.Fighters().Count(MatchManager.IsReady);
                Set(f < m.MinFighters ? "Waiting for opponent..." : "Touch READY when set",
                    "Ready " + ready + "/" + f + "   -   warm up, nobody can be hurt yet",
                    "");
                break;
            }
            case MatchState.Countdown:
            {
                int left = Mathf.CeilToInt(m.CountdownSeconds - (float)age);
                Set(left > 0 ? left.ToString() : "FIGHT!", "Round " + m.Round, rounds);
                break;
            }
            case MatchState.Fighting:
            {
                float t = Mathf.Max(0f, m.RoundSeconds - (float)age);
                Set(age < 1.0 ? "FIGHT!" : "", Mathf.FloorToInt(t / 60f) + ":" + Mathf.FloorToInt(t % 60f).ToString("00"), hp + "\n" + rounds);
                break;
            }
            case MatchState.RoundOver:
            {
                string b = m.LastRoundWinner < 0 ? "DRAW" : (m.LastRoundWinner == me.ActorNumber ? "ROUND WON" : "ROUND LOST");
                Set(b, "Next round starting...", rounds);
                break;
            }
            case MatchState.MatchOver:
            {
                bool won = m.LastRoundWinner == me.ActorNumber;
                string stats = "Damage dealt   You " + Mathf.RoundToInt(m.Dealt(me)) +
                               (opp != null ? "   |   Opp " + Mathf.RoundToInt(m.Dealt(opp)) : "");
                Set(won ? "VICTORY" : "DEFEAT", stats + "\n" + rounds, "Touch REMATCH, or leave to the lobby");
                break;
            }
        }
    }

    void Set(string b, string i, string s)
    {
        if (banner != null) banner.text = b;
        if (info != null) info.text = i;
        if (score != null) score.text = s;
    }

    void FollowHead()
    {
        LocalRigReferences rig = LocalRigReferences.Instance;
        if (rig == null || rig.head == null) return;
        Vector3 f = rig.head.forward; f.y = 0f;
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        f.Normalize();
        Vector3 target = rig.head.position + f * distance + Vector3.up * heightOffset;
        transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-follow * Time.deltaTime));
        Vector3 look = transform.position - rig.head.position;
        if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look);
    }
}

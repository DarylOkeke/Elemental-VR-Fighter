using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// <summary>
/// Arena scene. Best-of-3 state machine.
/// - All match state lives in ROOM custom properties (survives master migration / late joiners).
/// - Every client polls those properties and applies the local side effects of a phase change.
/// - Only the master client advances the state machine. Deaths are reported by the dying player's own client.
/// Needs a PhotonView on the same GameObject (for the death RPC).
/// </summary>
[RequireComponent(typeof(PhotonView))]
public class MatchManager : MonoBehaviourPunCallbacks
{
    public static MatchManager Instance { get; private set; }

    [Header("Rules")]
    public int roundsToWin = 2;               // best of 3
    public float countdownSeconds = 3f;
    public float roundEndSeconds = 4f;
    public float simultaneousDeathWindow = 0.25f;
    public string lobbySceneName = "Lobby";

    [Header("Scene references")]
    public ArenaSpawner spawner;
    public LocalBendingLoadout loadout;

    public event Action<MatchPhase> PhaseChanged;

    public MatchPhase Phase { get; private set; } = MatchPhase.WaitingForPlayers;
    public double PhaseStart { get; private set; }
    public int Round { get; private set; } = 1;
    public int[] Wins { get; } = new int[2];
    public int LastRoundWinner { get; private set; } = -1;
    public int MatchWinner { get; private set; } = -1;
    public bool Forfeit { get; private set; }
    public string RoundLog { get; private set; } = "";

    public int LocalSeat => MatchKeys.SeatOf(PhotonNetwork.LocalPlayer);
    public float CountdownRemaining =>
        Mathf.Max(0f, countdownSeconds - (float)(PhotonNetwork.Time - PhaseStart));

    private bool hasApplied;
    private MatchPhase appliedPhase;
    private double appliedStart = -1;

    private int pendingDeathMask;      // master only: bit = seat that died
    private float firstDeathTime;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            Debug.LogWarning("[MatchManager] Not in a room - match logic disabled.");
            enabled = false;
            return;
        }

        if (loadout != null)
        {
            loadout.Configure(MatchKeys.GetElement(PhotonNetwork.LocalPlayer));
        }

        if (PhotonNetwork.IsMasterClient && !PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(MatchKeys.Phase))
        {
            MasterSetPhase(MatchPhase.WaitingForPlayers, new Hashtable
            {
                { MatchKeys.Round, 1 }, { MatchKeys.Wins0, 0 }, { MatchKeys.Wins1, 0 },
                { MatchKeys.RoundLog, "" }, { MatchKeys.LastRoundWinner, -1 },
                { MatchKeys.MatchWinner, -1 }, { MatchKeys.Forfeit, false }
            });
        }
    }

    private void Update()
    {
        if (!PhotonNetwork.InRoom)
        {
            return;
        }

        ReadRoomState();
        if (PhotonNetwork.IsMasterClient)
        {
            MasterTick();
        }
    }

    // ------------------------------------------------------------------ shared (all clients)

    private void ReadRoomState()
    {
        Hashtable p = PhotonNetwork.CurrentRoom.CustomProperties;
        if (!p.ContainsKey(MatchKeys.Phase))
        {
            return;
        }

        Phase = (MatchPhase)Convert.ToInt32(p[MatchKeys.Phase]);
        PhaseStart = p.ContainsKey(MatchKeys.PhaseStart) ? Convert.ToDouble(p[MatchKeys.PhaseStart]) : 0.0;
        Round = GetInt(p, MatchKeys.Round, 1);
        Wins[0] = GetInt(p, MatchKeys.Wins0, 0);
        Wins[1] = GetInt(p, MatchKeys.Wins1, 0);
        LastRoundWinner = GetInt(p, MatchKeys.LastRoundWinner, -1);
        MatchWinner = GetInt(p, MatchKeys.MatchWinner, -1);
        Forfeit = p.ContainsKey(MatchKeys.Forfeit) && (bool)p[MatchKeys.Forfeit];
        RoundLog = p.ContainsKey(MatchKeys.RoundLog) ? (string)p[MatchKeys.RoundLog] : "";

        if (!hasApplied || appliedPhase != Phase || appliedStart != PhaseStart)
        {
            hasApplied = true;
            appliedPhase = Phase;
            appliedStart = PhaseStart;
            ApplyPhase();
        }
    }

    private static int GetInt(Hashtable h, string key, int fallback)
    {
        return h.ContainsKey(key) ? Convert.ToInt32(h[key]) : fallback;
    }

    private void ApplyPhase()
    {
        PlayerHealth hp = PlayerHealth.Local;

        // Thumbstick walking only while fighting; everyone stays at their spawn for ready/countdown/summary.
        if (loadout != null) loadout.SetMovementEnabled(Phase == MatchPhase.Fighting);

        switch (Phase)
        {
            case MatchPhase.WaitingForPlayers:
            case MatchPhase.WaitingReady:
                if (loadout != null) loadout.SetFightingEnabled(false);
                if (hp != null) hp.SetAcceptingDamage(false);
                break;

            case MatchPhase.Countdown:
                // Start of every round: clean slate, back to the spawn, full health, bending still locked.
                if (loadout != null) loadout.HardReset();
                if (spawner != null) spawner.TeleportToSeat(LocalSeat);
                if (hp != null)
                {
                    hp.ResetForRound();
                    hp.SetAcceptingDamage(false);
                }
                break;

            case MatchPhase.Fighting:
                if (loadout != null) loadout.SetFightingEnabled(true);
                if (hp != null) hp.SetAcceptingDamage(true);
                break;

            case MatchPhase.RoundEnd:
            case MatchPhase.Summary:
                if (hp != null) hp.SetAcceptingDamage(false);
                if (loadout != null) loadout.HardReset();
                if (Phase == MatchPhase.Summary && hp != null)
                {
                    MatchKeys.SetLocal(MatchKeys.DamageTaken, hp.DamageTakenThisMatch);
                }
                break;
        }

        PhaseChanged?.Invoke(Phase);
    }

    /// <summary>Wire the Ready poke-button to this. Only works while waiting for ready.</summary>
    public void ToggleLocalReady()
    {
        if (Phase != MatchPhase.WaitingReady)
        {
            return;
        }
        bool current = MatchKeys.GetBool(PhotonNetwork.LocalPlayer, MatchKeys.Ready);
        MatchKeys.SetLocal(MatchKeys.Ready, !current);
    }

    /// <summary>Wire the Summary panel's button to this.</summary>
    public void ReturnToLobby()
    {
        if (loadout != null) loadout.HardReset();
        PhotonNetwork.LeaveRoom();
    }

    public override void OnLeftRoom()
    {
        SceneManager.LoadScene(lobbySceneName);
    }

    // ------------------------------------------------------------------ death reporting

    /// <summary>Called by the local PlayerHealth when its owner reaches 0 HP.</summary>
    public void ReportLocalDeath()
    {
        photonView.RPC(nameof(RPC_PlayerDied), RpcTarget.MasterClient, LocalSeat);
    }

    [PunRPC]
    private void RPC_PlayerDied(int seat)
    {
        if (!PhotonNetwork.IsMasterClient || Phase != MatchPhase.Fighting || seat < 0 || seat > 1)
        {
            return;
        }
        if (pendingDeathMask == 0)
        {
            firstDeathTime = Time.unscaledTime;
        }
        pendingDeathMask |= 1 << seat;
    }

    // ------------------------------------------------------------------ master only

    private void MasterSetPhase(MatchPhase phase, Hashtable extra = null)
    {
        Hashtable h = extra ?? new Hashtable();
        h[MatchKeys.Phase] = (int)phase;
        h[MatchKeys.PhaseStart] = PhotonNetwork.Time;
        PhotonNetwork.CurrentRoom.SetCustomProperties(h);
    }

    private void MasterTick()
    {
        double elapsed = PhotonNetwork.Time - PhaseStart;

        switch (Phase)
        {
            case MatchPhase.WaitingForPlayers:
                if (AllPlayersInArena())
                {
                    MasterSetPhase(MatchPhase.WaitingReady);
                }
                break;

            case MatchPhase.WaitingReady:
                if (AllPlayersInArena() && AllReady())
                {
                    MasterSetPhase(MatchPhase.Countdown);
                }
                break;

            case MatchPhase.Countdown:
                if (elapsed >= countdownSeconds)
                {
                    pendingDeathMask = 0;
                    MasterSetPhase(MatchPhase.Fighting);
                }
                break;

            case MatchPhase.Fighting:
                if (pendingDeathMask != 0 && Time.unscaledTime - firstDeathTime >= simultaneousDeathWindow)
                {
                    ResolveRound();
                }
                break;

            case MatchPhase.RoundEnd:
                if (elapsed >= roundEndSeconds)
                {
                    int next = Round + (LastRoundWinner >= 0 ? 1 : 0);   // a drawn round is replayed
                    MasterSetPhase(MatchPhase.Countdown, new Hashtable { { MatchKeys.Round, next } });
                }
                break;
        }
    }

    private bool AllPlayersInArena()
    {
        Player[] players = PhotonNetwork.PlayerList;
        if (players.Length != 2)
        {
            return false;
        }
        for (int i = 0; i < players.Length; i++)
        {
            if (!MatchKeys.GetBool(players[i], MatchKeys.InArena) || MatchKeys.SeatOf(players[i]) < 0)
            {
                return false;
            }
        }
        return true;
    }

    private bool AllReady()
    {
        Player[] players = PhotonNetwork.PlayerList;
        for (int i = 0; i < players.Length; i++)
        {
            if (!MatchKeys.GetBool(players[i], MatchKeys.Ready))
            {
                return false;
            }
        }
        return true;
    }

    private void ResolveRound()
    {
        int mask = pendingDeathMask;
        pendingDeathMask = 0;

        // bit0 = seat 0 died, bit1 = seat 1 died, both = simultaneous KO -> draw, round is replayed
        int winner = mask == 3 ? -1 : (mask == 1 ? 1 : 0);

        int w0 = Wins[0] + (winner == 0 ? 1 : 0);
        int w1 = Wins[1] + (winner == 1 ? 1 : 0);

        Hashtable h = new Hashtable
        {
            { MatchKeys.Wins0, w0 },
            { MatchKeys.Wins1, w1 },
            { MatchKeys.LastRoundWinner, winner },
            { MatchKeys.RoundLog, RoundLog.Length == 0 ? winner.ToString() : RoundLog + "," + winner }
        };

        if (w0 >= roundsToWin || w1 >= roundsToWin)
        {
            h[MatchKeys.MatchWinner] = w0 >= roundsToWin ? 0 : 1;
            MasterSetPhase(MatchPhase.Summary, h);
        }
        else
        {
            MasterSetPhase(MatchPhase.RoundEnd, h);
        }
    }

    public override void OnPlayerLeftRoom(Player otherPlayer) => CheckForfeit();
    public override void OnMasterClientSwitched(Player newMasterClient) => CheckForfeit();

    private void CheckForfeit()
    {
        if (!PhotonNetwork.IsMasterClient || PhotonNetwork.PlayerList.Length >= 2)
        {
            return;
        }
        if (Phase == MatchPhase.Summary || Phase == MatchPhase.WaitingForPlayers)
        {
            return;
        }

        MasterSetPhase(MatchPhase.Summary, new Hashtable
        {
            { MatchKeys.MatchWinner, LocalSeat },
            { MatchKeys.Forfeit, true }
        });
    }
}
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public enum MatchState { Waiting = 0, Countdown = 1, Fighting = 2, RoundOver = 3, MatchOver = 4 }

/// <summary>
/// The game-flow state machine. State lives in Photon ROOM properties so late joiners / master switches just work.
/// The master client drives transitions; every client reacts to them locally (teleport, reset, gate bending).
///
///   Waiting  --(all fighters ready)--> Countdown --> Fighting --(death/timeout)--> RoundOver --> Countdown ...
///   ... first to roundsToWin --> MatchOver --(rematch)--> Waiting
///
/// Fighters = the 2 lowest actor numbers in the room. Extra players just spectate.
/// </summary>
[RequireComponent(typeof(PhotonView))]
public class MatchManager : MonoBehaviourPunCallbacks
{
    public static MatchManager Instance { get; private set; }
    public static float FloorY { get { return Instance != null ? Instance.floorY : 0f; } }

    [SerializeField] Transform[] fighterSpawns;   // [0] = fighter 1, [1] = fighter 2 (facing each other)
    [SerializeField] Transform[] waitingSpawns;   // where fighters stand while waiting / on rematch
    [SerializeField] float floorY = 0f;
    [SerializeField] int minFighters = 2;         // set to 1 for solo testing
    [SerializeField] int roundsToWin = 2;         // best of 3
    [SerializeField] float countdownSeconds = 3f;
    [SerializeField] float roundSeconds = 90f;
    [SerializeField] float roundOverSeconds = 4f;
    [SerializeField] string lobbySceneName = "LobbyScene";

    public event Action Changed;

    public MatchState State { get; private set; }
    public int Round { get; private set; }
    public int LastRoundWinner { get; private set; }
    public bool FightingNow { get { return State == MatchState.Fighting; } }
    public int RoundsToWin { get { return roundsToWin; } }
    public int MinFighters { get { return minFighters; } }
    public float CountdownSeconds { get { return countdownSeconds; } }
    public float RoundSeconds { get { return roundSeconds; } }
    public double StateAge { get { return PhotonNetwork.Time - stateTime; } }

    double stateTime;
    int appliedSeq = -1;
    bool firstApply = true;

    void Awake() { Instance = this; State = MatchState.Waiting; Round = 1; LastRoundWinner = -1; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Start()
    {
        FightProfile.Load();
        FightProfile.Push();
        if (PhotonNetwork.InRoom) { SetLocalReady(false); Sync(); }
    }

    public override void OnJoinedRoom() { SetLocalReady(false); Sync(); }
    public override void OnRoomPropertiesUpdate(Hashtable changed) { Sync(); Raise(); }
    public override void OnPlayerPropertiesUpdate(Player target, Hashtable changed) { Raise(); }
    public override void OnPlayerEnteredRoom(Player p) { Raise(); }

    public override void OnPlayerLeftRoom(Player p)
    {
        Raise();
        if (!PhotonNetwork.IsMasterClient || minFighters < 2) return;
        if (State == MatchState.Countdown || State == MatchState.Fighting || State == MatchState.RoundOver)
        {
            List<Player> f = Fighters();
            if (f.Count < 2)
            {
                if (f.Count == 1)
                {
                    Hashtable extra = new Hashtable { { FightKeys.WinsPrefix + f[0].ActorNumber, roundsToWin } };
                    Transition(MatchState.MatchOver, Round, f[0].ActorNumber, extra);
                }
                else Transition(MatchState.Waiting, 1, -1, null);
            }
        }
    }

    void Raise() { if (Changed != null) Changed(); }

    // ------------------------------------------------------------------ queries (used by HUD / button)

    public List<Player> Fighters()
    {
        return PhotonNetwork.PlayerList.OrderBy(p => p.ActorNumber).Take(2).ToList();
    }

    public int FighterIndex(Player p)
    {
        List<Player> f = Fighters();
        for (int i = 0; i < f.Count; i++) if (f[i].ActorNumber == p.ActorNumber) return i;
        return -1;
    }

    public int Wins(int actor)
    {
        return PhotonNetwork.CurrentRoom == null ? 0 : Geti(PhotonNetwork.CurrentRoom.CustomProperties, FightKeys.WinsPrefix + actor, 0);
    }

    /// <summary>
    /// "Ready" is stamped with the room's state-change counter, so it only counts for the state it was pressed in.
    /// A stale ready flag from an earlier state (or a disconnected player) can never auto-start anything.
    /// </summary>
    public static bool IsReady(Player p)
    {
        object o;
        return p != null && p.CustomProperties.TryGetValue(FightKeys.Ready, out o) && o is int && (int)o == CurSeq();
    }

    static int CurSeq()
    {
        Room room = PhotonNetwork.CurrentRoom;
        return room == null ? 0 : Geti(room.CustomProperties, FightKeys.Seq, 0);
    }

    public float Dealt(Player p)
    {
        object o;
        return p != null && p.CustomProperties.TryGetValue(FightKeys.Dealt, out o) ? Convert.ToSingle(o) : 0f;
    }

    public float HealthOf(Player p)
    {
        foreach (PlayerHealth h in PlayerHealth.All)
            if (h != null && h.photonView.Owner != null && h.photonView.Owner.ActorNumber == p.ActorNumber) return h.Current;
        return 100f;
    }

    // ------------------------------------------------------------------ player actions

    /// <summary>Same ready system before the first fight AND before a rematch.</summary>
    public void ToggleReady()
    {
        if (State != MatchState.Waiting && State != MatchState.MatchOver) return;
        if (FighterIndex(PhotonNetwork.LocalPlayer) < 0) return;
        SetLocalReady(!IsReady(PhotonNetwork.LocalPlayer));
    }

    public void RequestRematch() { ToggleReady(); }

    bool leaving;

    /// <summary>Leaves the room and goes back to the lobby scene.</summary>
    public void LeaveToLobby()
    {
        // prefer the project's own GameSceneManager.LeaveToLobby() if it exists in this scene
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != "GameSceneManager") continue;
            MethodInfo mi = mb.GetType().GetMethod("LeaveToLobby", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (mi != null && mi.GetParameters().Length == 0) { mi.Invoke(mb, null); return; }
        }
        SpellNet.ClearLocal();
        if (PhotonNetwork.InRoom) { leaving = true; PhotonNetwork.LeaveRoom(); }
        else UnityEngine.SceneManagement.SceneManager.LoadScene(lobbySceneName);
    }

    public override void OnLeftRoom()
    {
        if (leaving) { leaving = false; UnityEngine.SceneManagement.SceneManager.LoadScene(lobbySceneName); }
    }

    public string DebugLine()
    {
        Player me = PhotonNetwork.LocalPlayer;
        PlayerHealth h = PlayerHealth.Local;
        return State + "  seq " + appliedSeq + "  me#" + me.ActorNumber + " idx " + FighterIndex(me) +
               "  players " + PhotonNetwork.PlayerList.Length +
               "  alive " + (h != null && h.IsAlive) + "  inv " + (h != null && h.Invulnerable) +
               "  spells mine " + SpellProxy.MineCount + " remote " + SpellProxy.RemoteCount + "  ult remote " + UltNetProxy.RemoteCount;
    }

    /// <summary>Called by the local PlayerHealth when we hit 0.</summary>
    public void ReportDeath()
    {
        photonView.RPC(nameof(RPC_Died), RpcTarget.MasterClient, PhotonNetwork.LocalPlayer.ActorNumber);
    }

    static void SetLocalReady(bool r)
    {
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { FightKeys.Ready, r ? CurSeq() : -1 } });
    }

    // ------------------------------------------------------------------ master logic

    float nextSync;

    void Update()
    {
        // safety net: if a room-property callback was ever missed (rejoin, master switch) catch up within 0.5s
        if (PhotonNetwork.InRoom && Time.time >= nextSync) { nextSync = Time.time + 0.5f; Sync(); }

        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;
        double age = StateAge;
        switch (State)
        {
            case MatchState.Waiting:
                {
                    List<Player> f = Fighters();
                    if (f.Count >= minFighters && f.All(IsReady)) StartMatch();
                    break;
                }
            case MatchState.Countdown:
                if (age >= countdownSeconds) Transition(MatchState.Fighting, Round, -1, null);
                break;
            case MatchState.Fighting:
                if (age >= roundSeconds) TimeUp();
                break;
            case MatchState.RoundOver:
                if (age >= roundOverSeconds) Transition(MatchState.Countdown, Round + 1, -1, null);
                break;
            case MatchState.MatchOver:
                {
                    // rematch uses the same ready system: both fighters must press REMATCH,
                    // and the result screen stays up for at least 3 seconds first
                    List<Player> f = Fighters();
                    if (age >= 3.0 && f.Count >= minFighters && f.All(IsReady)) StartMatch();
                    break;
                }
        }
    }

    void StartMatch()
    {
        Transition(MatchState.Countdown, 1, -1, ZeroWins());
    }

    Hashtable ZeroWins()
    {
        Hashtable h = new Hashtable();
        foreach (Player p in PhotonNetwork.PlayerList) h[FightKeys.WinsPrefix + p.ActorNumber] = 0;
        return h;
    }

    void TimeUp()
    {
        List<Player> f = Fighters();
        Player best = null; float bestHp = -1f; bool tie = false;
        foreach (Player p in f)
        {
            float hp = HealthOf(p);
            if (hp > bestHp + 0.01f) { bestHp = hp; best = p; tie = false; }
            else if (Mathf.Abs(hp - bestHp) <= 0.01f) tie = true;
        }
        EndRound(best != null && !tie && f.Count > 1 ? best.ActorNumber : -1);
    }

    void EndRound(int winnerActor)
    {
        Hashtable extra = new Hashtable();
        bool matchOver = false;
        if (winnerActor > 0)
        {
            int w = Wins(winnerActor) + 1;
            extra[FightKeys.WinsPrefix + winnerActor] = w;
            matchOver = w >= roundsToWin;
        }
        Transition(matchOver ? MatchState.MatchOver : MatchState.RoundOver, Round, winnerActor, extra);
    }

    [PunRPC]
    void RPC_Died(int actor)
    {
        if (!PhotonNetwork.IsMasterClient || State != MatchState.Fighting) return;
        Player winner = Fighters().FirstOrDefault(p => p.ActorNumber != actor);
        EndRound(winner != null ? winner.ActorNumber : -1);
    }

    [PunRPC]
    void RPC_Rematch()
    {
        if (!PhotonNetwork.IsMasterClient || State != MatchState.MatchOver) return;
        Transition(MatchState.Waiting, 1, -1, ZeroWins());
    }

    void Transition(MatchState s, int round, int winner, Hashtable extra)
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (room == null) return;
        Hashtable h = new Hashtable
        {
            { FightKeys.State, (int)s },
            { FightKeys.Round, round },
            { FightKeys.Winner, winner },
            { FightKeys.StateTime, PhotonNetwork.Time },
            { FightKeys.Seq, Geti(room.CustomProperties, FightKeys.Seq, 0) + 1 }
        };
        if (extra != null) foreach (DictionaryEntry kv in extra) h[kv.Key] = kv.Value;
        room.SetCustomProperties(h);
    }

    // ------------------------------------------------------------------ every client

    void Sync()
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (room == null) return;
        Hashtable p = room.CustomProperties;
        int seq = Geti(p, FightKeys.Seq, 0);
        if (seq == appliedSeq) return;
        appliedSeq = seq;

        State = (MatchState)Geti(p, FightKeys.State, 0);
        Round = Geti(p, FightKeys.Round, 1);
        LastRoundWinner = Geti(p, FightKeys.Winner, -1);
        object t;
        stateTime = p.TryGetValue(FightKeys.StateTime, out t) ? Convert.ToDouble(t) : PhotonNetwork.Time;

        EnterState(State);
        firstApply = false;
    }

    void EnterState(MatchState s)
    {
        switch (s)
        {
            case MatchState.Waiting:
                FighterRig.Request(true); // free warm-up; PlayerHealth ignores damage outside Fighting
                SetLocalReady(false);
                SpellNet.ClearLocal();
                if (firstApply) SpellPurge.Mark(); else SpellPurge.Purge();
                ResetHealth();
                if (!firstApply) MoveTo(waitingSpawns);
                break;

            case MatchState.Countdown:
                FighterRig.Request(false);
                if (Round == 1) MatchStats.DamageDealt = 0f;
                SpellNet.ClearLocal();
                SpellPurge.Purge(); // kill ultimates / effects left over from the last round
                ResetHealth();
                MoveTo(fighterSpawns);
                break;

            case MatchState.Fighting:
                FighterRig.Request(true);
                ResetHealth(); // clean slate: full health, not dead, not invulnerable
                SpellPurge.Mark();
                break;

            case MatchState.RoundOver:
            case MatchState.MatchOver:
                FighterRig.Request(false);
                SpellNet.ClearLocal();
                SpellPurge.Purge(); // the round is over: remove every ultimate / effect still running
                if (s == MatchState.MatchOver) SetLocalReady(false); // everyone must press REMATCH again
                PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { FightKeys.Dealt, MatchStats.DamageDealt } });
                break;
        }
    }

    static void ResetHealth()
    {
        if (PlayerHealth.Local != null) PlayerHealth.Local.ResetForRound();
    }

    void MoveTo(Transform[] spawns)
    {
        if (spawns == null || spawns.Length == 0 || FighterRig.Instance == null) return;
        int idx = FighterIndex(PhotonNetwork.LocalPlayer);
        if (idx < 0) return;
        Transform sp = spawns[idx % spawns.Length];
        if (sp != null) FighterRig.Instance.TeleportTo(sp);
    }

    static int Geti(Hashtable h, string key, int def)
    {
        object o;
        return h != null && h.TryGetValue(key, out o) ? Convert.ToInt32(o) : def;
    }
}
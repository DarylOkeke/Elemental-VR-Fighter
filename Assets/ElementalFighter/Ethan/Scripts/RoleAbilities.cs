using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;

public enum Ability { Fireball, Heal, EarthWall, AirGust }

/// On the NetworkedPlayer prefab. Each role gets exactly ONE affordance; other roles' abilities are refused:
///   Firebender  -> Fireball  (damages the other team)
///   Waterbender -> Heal      (heals a teammate near your hand)
///   Earthbender -> EarthWall (spends TEAM essence + mana, spawns a networked wall)
///   Airbender   -> AirGust   (shoves networked grabbables, taking ownership of them)
/// Hook your real bending gesture to Use(hand), or bind the two input actions for quick testing.
[RequireComponent(typeof(PlayerStats), typeof(NetworkedAvatar))]
public class RoleAbilities : MonoBehaviourPun
{
    [SerializeField] InputActionProperty useRightHand;      // e.g. right trigger
    [SerializeField] InputActionProperty useLeftHand;       // e.g. left trigger

    [Header("Costs (mana)")]
    public float fireCost = 10, healCost = 20, wallCost = 15, gustCost = 10;
    [Header("Earth wall")]
    public float wallEssenceCost = 25;
    public string wallPrefab = "EarthWall";
    [Header("Fire")] public string fireballPrefab = "Fireball";
    [Header("Heal")] public float healRange = 3f, healAmount = 25f;
    [Header("Air")] public float gustRadius = 2.5f, gustDistance = 2f, gustForce = 4f;

    PlayerStats stats;
    NetworkedAvatar avatar;
    InputAction rightFallback, leftFallback;   // used automatically; works with no setup (trigger or F / G keys)

    public static Ability AbilityFor(PlayerRole role)
    {
        switch (role)
        {
            case PlayerRole.Firebender: return Ability.Fireball;
            case PlayerRole.Waterbender: return Ability.Heal;
            case PlayerRole.Earthbender: return Ability.EarthWall;
            default: return Ability.AirGust;
        }
    }

    void Awake()
    {
        stats = GetComponent<PlayerStats>();
        avatar = GetComponent<NetworkedAvatar>();
        rightFallback = new InputAction("UseRight", InputActionType.Button);
        rightFallback.AddBinding("<XRController>{RightHand}/triggerPressed");
        rightFallback.AddBinding("<Keyboard>/f");
        leftFallback = new InputAction("UseLeft", InputActionType.Button);
        leftFallback.AddBinding("<XRController>{LeftHand}/triggerPressed");
        leftFallback.AddBinding("<Keyboard>/g");
    }

    void OnEnable()
    {
        if (useRightHand.action != null) useRightHand.action.Enable();
        if (useLeftHand.action != null) useLeftHand.action.Enable();
        rightFallback.Enable(); leftFallback.Enable();
    }

    void OnDisable() { rightFallback.Disable(); leftFallback.Disable(); }

    void Update()
    {
        if (!photonView.IsMine) return;
        if (rightFallback.WasPressedThisFrame() || (useRightHand.action != null && useRightHand.action.WasPressedThisFrame())) Use(avatar.rightHand);
        if (leftFallback.WasPressedThisFrame() || (useLeftHand.action != null && useLeftHand.action.WasPressedThisFrame())) Use(avatar.leftHand);
    }

    /// True only if THIS player's role grants that ability (use it to gate your own bending VFX/gestures too).
    public bool Can(Ability a)
    {
        var role = RoleManager.GetRole(photonView.Owner);
        return role.HasValue && AbilityFor(role.Value) == a;
    }

    public void Use(Transform hand)
    {
        if (!photonView.IsMine) return;
        var role = RoleManager.GetRole(photonView.Owner);
        if (!role.HasValue) return;                              // not assigned yet

        switch (AbilityFor(role.Value))
        {
            case Ability.Fireball:
                if (stats.TrySpendMana(fireCost))
                    PhotonNetwork.Instantiate(fireballPrefab, hand.position + hand.forward * 0.2f, hand.rotation);
                break;

            case Ability.Heal:
                var ally = FindAlly(hand.position);
                if (ally != null && stats.TrySpendMana(healCost)) ally.Heal(healAmount);
                break;

            case Ability.EarthWall:
                if (stats.Mana < wallCost || SharedResources.Instance == null) break;
                Vector3 p = hand.position + Vector3.ProjectOnPlane(hand.forward, Vector3.up).normalized * 1.5f;
                p.y = 0f;
                Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(hand.forward, Vector3.up), Vector3.up);
                int team = RoleManager.GetTeam(photonView.Owner);
                SharedResources.Instance.RequestSpend(team, wallEssenceCost, ok =>
                {
                    if (ok && stats.TrySpendMana(wallCost)) PhotonNetwork.Instantiate(wallPrefab, p, rot);
                });
                break;

            case Ability.AirGust:
                if (!stats.TrySpendMana(gustCost)) break;
                Vector3 center = hand.position + hand.forward * gustDistance;
                var seen = new HashSet<NetworkedGrabbable>();
                foreach (var c in Physics.OverlapSphere(center, gustRadius))
                {
                    var g = c.GetComponentInParent<NetworkedGrabbable>();
                    if (g != null && seen.Add(g)) g.PushWithOwnership(hand.forward * gustForce);
                }
                break;
        }
    }

    PlayerStats FindAlly(Vector3 handPos)
    {
        int myTeam = RoleManager.GetTeam(photonView.Owner);
        PlayerStats best = null;
        float bestDist = healRange;
        foreach (var s in PlayerStats.All)
        {
            if (s == stats || RoleManager.GetTeam(s.photonView.Owner) != myTeam) continue;
            var av = s.GetComponent<NetworkedAvatar>();
            float d = Vector3.Distance(handPos, av.head.position);
            if (d < bestDist) { bestDist = d; best = s; }
        }
        return best;
    }
}

using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;

public enum Ability { Fireball, Heal, EarthWall, AirGust }

/// On the NetworkedPlayer prefab. Each role gets exactly ONE affordance; the trigger on either hand uses it:
///   Firebender  -> Fireball  (damages the other team)
///   Waterbender -> Heal      (heals a teammate near your hand)
///   Earthbender -> EarthWall (spends TEAM essence + mana, spawns a networked wall)
///   Airbender   -> AirGust   (shoves networked grabbables, taking ownership of them)
/// Inputs work out of the box: right/left trigger, or the F / G keys in the Editor.
[RequireComponent(typeof(PlayerStats), typeof(NetworkedAvatar))]
public class RoleAbilities : MonoBehaviourPun
{
    /// Feedback line for the LOCAL player; PlayerHUD shows it.
    public static event Action<string> Message;

    [SerializeField] InputActionProperty useRightHand;      // optional extra bindings
    [SerializeField] InputActionProperty useLeftHand;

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
    InputAction rightFallback, leftFallback;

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

    public string Describe(Ability a)
    {
        switch (a)
        {
            case Ability.Fireball: return $"Fireball. Shoots forward, hurts the OTHER team ({fireCost:0} mana)";
            case Ability.Heal: return $"Heal. Point at a teammate within {healRange:0} m ({healCost:0} mana)";
            case Ability.EarthWall: return $"Earth wall. Costs {wallCost:0} mana + {wallEssenceCost:0} team essence";
            default: return $"Air gust. Pushes props away from you ({gustCost:0} mana)";
        }
    }

    static void Say(string m) { Message?.Invoke(m); }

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

    /// True only if THIS player's role grants that ability.
    public bool Can(Ability a)
    {
        var role = RoleManager.GetRole(photonView.Owner);
        return role.HasValue && AbilityFor(role.Value) == a;
    }

    public void Use(Transform hand)
    {
        if (!photonView.IsMine) return;
        var role = RoleManager.GetRole(photonView.Owner);
        if (!role.HasValue) { Say("Your role isn't assigned yet"); return; }

        switch (AbilityFor(role.Value))
        {
            case Ability.Fireball:
            {
                if (!stats.TrySpendMana(fireCost)) { Say("Not enough mana"); break; }
                PhotonNetwork.Instantiate(fireballPrefab, hand.position + hand.forward * 0.2f, hand.rotation);
                Say("Fireball!");
                break;
            }
            case Ability.Heal:
            {
                var ally = FindAlly(hand.position);
                if (ally == null) { Say($"No teammate within {healRange:0} m"); break; }
                if (!stats.TrySpendMana(healCost)) { Say("Not enough mana"); break; }
                ally.Heal(healAmount);
                Say("Healed a teammate");
                break;
            }
            case Ability.EarthWall:
            {
                if (SharedResources.Instance == null) break;
                if (stats.Mana < wallCost) { Say("Not enough mana"); break; }
                Vector3 flat = Vector3.ProjectOnPlane(hand.forward, Vector3.up);
                if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
                Vector3 p = hand.position + flat.normalized * 1.5f;
                p.y = LocalRigReferences.Instance ? LocalRigReferences.Instance.transform.position.y : 0f;
                Quaternion rot = Quaternion.LookRotation(flat, Vector3.up);
                int team = RoleManager.GetTeam(photonView.Owner);
                SharedResources.Instance.RequestSpend(team, wallEssenceCost, ok =>
                {
                    if (!ok) { Say("Not enough team essence"); return; }
                    if (stats.TrySpendMana(wallCost)) { PhotonNetwork.Instantiate(wallPrefab, p, rot); Say("Earth wall!"); }
                });
                break;
            }
            default:
            {
                if (!stats.TrySpendMana(gustCost)) { Say("Not enough mana"); break; }
                Vector3 center = hand.position + hand.forward * gustDistance;
                var seen = new HashSet<NetworkedGrabbable>();
                foreach (var c in Physics.OverlapSphere(center, gustRadius))
                {
                    var g = c.GetComponentInParent<NetworkedGrabbable>();
                    if (g != null && seen.Add(g)) g.PushWithOwnership(hand.forward * gustForce);
                }
                Say(seen.Count > 0 ? $"Gust pushed {seen.Count} object(s)" : "Gust! (nothing in range)");
                break;
            }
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

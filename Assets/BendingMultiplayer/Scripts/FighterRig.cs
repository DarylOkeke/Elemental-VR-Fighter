using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Goes on the local XR rig root (same object that has LocalRigReferences).
///  - applies the element picked in the lobby to the ElementMenuSelector (and locks the menu unless "Avatar")
///  - lets MatchManager turn all bending on/off (benders, ultimates) without touching your teammates' scripts
///  - teleports the rig to a spawn point (handles the CharacterController)
/// </summary>
public class FighterRig : MonoBehaviour
{
    public static FighterRig Instance { get; private set; }

    static bool requested = true;
    public static void Request(bool bendingOn)
    {
        requested = bendingOn;
        if (Instance != null && Instance.ready) Instance.SetBendingAllowed(bendingOn);
    }

    public ElementMenuSelector selector;

    readonly List<MonoBehaviour> gated = new List<MonoBehaviour>();
    readonly Dictionary<MonoBehaviour, bool> snapshot = new Dictionary<MonoBehaviour, bool>();
    bool allowed = true;
    bool ready;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    IEnumerator Start()
    {
        if (GetComponent<SpellAutoTracker>() == null) gameObject.AddComponent<SpellAutoTracker>();
        if (GetComponent<ArenaBalance>() == null) gameObject.AddComponent<ArenaBalance>(); // tuning numbers
        if (GetComponent<ArenaMeter>() == null) gameObject.AddComponent<ArenaMeter>(); // combo meter drives the ultimates
        if (GetComponent<UltNetSender>() == null) gameObject.AddComponent<UltNetSender>(); // streams your ultimates to the opponent
        if (PhotonNetwork.SerializationRate < 20) PhotonNetwork.SerializationRate = 20; // smoother remote spells

        if (selector == null) selector = FindFirstObjectByType<ElementMenuSelector>(FindObjectsInactive.Include);
        // let ElementMenuSelector.Start() finish building its menu / bender lists first
        yield return null;
        yield return null;

        FightProfile.Load();
        if (selector != null)
        {
            selector.currentElement = FightProfile.Element;
            selector.ApplyActiveElement(FightProfile.Element);
            selector.enabled = FightProfile.Element == ElementMenuSelector.BendingElement.Avatar; // lock the radial menu
        }
        else Debug.LogWarning("[FighterRig] No ElementMenuSelector found - all benders will stay enabled.");

        gated.Clear();
        Collect("WaterHandBender"); Collect("AirHandBender"); Collect("FireHandBender"); Collect("EarthHandBender");
        Collect("WaterUltimateController"); Collect("AirUltimateController");
        Collect("FireUltimateController"); Collect("EarthUltimateController");
        // anything else that runs ultimates or combos is paused between rounds too
        CollectContaining("Ultimate"); CollectContaining("Combo");
        if (selector != null) gated.Add(selector);

        ready = true;
        SetBendingAllowed(requested);
        SpellPurge.Mark(); // baseline for round cleanup / effect mirroring
    }

    void Collect(string typeName)
    {
        // scene-wide: in ElementalArena the benders live in other prefabs, not under this rig
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == typeName && !gated.Contains(mb)) gated.Add(mb);
    }

    void CollectContaining(string part)
    {
        System.Reflection.Assembly mine = typeof(FighterRig).Assembly; // project scripts only
        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Assembly != mine || mb is FighterRig) continue;
            string n = mb.GetType().Name;
            if (n.StartsWith("Combo") || n == "UltimateMeter") continue; // the combo system keeps running all match (meter, HUD, report)
            if (n.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0 && !gated.Contains(mb)) gated.Add(mb);
        }
    }

    public void SetBendingAllowed(bool on)
    {
        if (on == allowed) return;
        allowed = on;
        if (!on)
        {
            snapshot.Clear();
            foreach (MonoBehaviour b in gated)
                if (b != null) { snapshot[b] = b.enabled; b.enabled = false; }
        }
        else
        {
            foreach (KeyValuePair<MonoBehaviour, bool> kv in snapshot)
                if (kv.Key != null) kv.Key.enabled = kv.Value;
        }
    }

    /// <summary>Moves the rig so the player's HEAD ends up at the spawn point, facing the spawn's forward.</summary>
    public void TeleportTo(Transform spawn)
    {
        LocalRigReferences refs = LocalRigReferences.Instance;
        if (refs == null || refs.head == null || spawn == null) return;

        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        float dyaw = Mathf.DeltaAngle(refs.head.eulerAngles.y, spawn.eulerAngles.y);
        transform.RotateAround(refs.head.position, Vector3.up, dyaw);

        Vector3 delta = spawn.position - refs.head.position;
        Vector3 p = transform.position + new Vector3(delta.x, 0f, delta.z);
        p.y = spawn.position.y;
        transform.position = p;

        if (cc != null) cc.enabled = true;
        Physics.SyncTransforms();
    }
}
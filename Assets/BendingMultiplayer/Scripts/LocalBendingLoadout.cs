using UnityEngine;

/// <summary>
/// Put on the LOCAL rig (the object that holds the hand benders), arena scene only.
/// - Locks the player to the element picked in the lobby (the radial ElementMenuSelector is switched off).
/// - Gates bending and thumbstick movement: both are only enabled while the phase is Fighting.
/// - HardReset() wipes every orb / shield / beam / ultimate between rounds.
/// Remote players have no benders at all - their spells are replicated through SpellNet.
/// </summary>
public class LocalBendingLoadout : MonoBehaviour
{
    public Transform rigRoot;   // defaults to transform.root

    public ElementType Chosen { get; private set; }

    private MonoBehaviour[] fireBenders, airBenders, earthBenders, waterBenders;
    private MonoBehaviour[] fireUltimates, airUltimates, earthUltimates, waterUltimates;
    private VRThumbstickLocomotion locomotion;
    private bool configured;

    private void Awake()
    {
        if (rigRoot == null)
        {
            rigRoot = transform.root;
        }

        // Disabled before its Start() runs, so the menu is never built and never touches the benders.
        ElementMenuSelector selector = rigRoot.GetComponentInChildren<ElementMenuSelector>(true);
        if (selector != null)
        {
            selector.enabled = false;
        }

        locomotion = rigRoot.GetComponentInChildren<VRThumbstickLocomotion>(true);

        fireBenders = Find<FireHandBender>();
        airBenders = Find<AirHandBender>();
        earthBenders = Find<EarthHandBender>();
        waterBenders = Find<WaterHandBender>();
        fireUltimates = Find<FireUltimateController>();
        airUltimates = Find<AirUltimateController>();
        earthUltimates = Find<EarthUltimateController>();
        waterUltimates = Find<WaterUltimateController>();

        SetAll(false);
    }

    private MonoBehaviour[] Find<T>() where T : MonoBehaviour
    {
        T[] found = rigRoot.GetComponentsInChildren<T>(true);
        MonoBehaviour[] result = new MonoBehaviour[found.Length];
        for (int i = 0; i < found.Length; i++)
        {
            result[i] = found[i];
        }
        return result;
    }

    public void Configure(ElementType element)
    {
        Chosen = element;
        configured = true;
        SetAll(false);
    }

    public void SetMovementEnabled(bool on)
    {
        if (locomotion != null)
        {
            locomotion.enabled = on;
        }
    }

    public void SetFightingEnabled(bool on)
    {
        if (!configured)
        {
            return;
        }

        MonoBehaviour[] benders = BendersOf(Chosen);
        MonoBehaviour[] ultimates = UltimatesOf(Chosen);

        if (!on)
        {
            // Drops any orb held in hand and releases any wall/shield (all four benders expose this).
            for (int i = 0; i < benders.Length; i++)
            {
                if (benders[i] != null)
                {
                    benders[i].SendMessage("ConsumeOrbForUltimate", SendMessageOptions.DontRequireReceiver);
                }
            }
        }

        Set(benders, on);
        Set(ultimates, on);   // disabling an ultimate controller runs its OnDisable cleanup (lighting, storm, ...)
    }

    /// <summary>Between rounds / on match end: stop bending and remove every spell object.</summary>
    public void HardReset()
    {
        SetFightingEnabled(false);

        DestroyAll<FireOrbMove>();
        DestroyAll<AirOrbMove>();
        DestroyAll<EarthOrbMove>();
        DestroyAll<WaterOrbMove>();
        DestroyAll<FireWallShield>();
        DestroyAll<AirShieldWall>();
        DestroyAll<EarthWallShield>();
        DestroyAll<WaterShieldWall>();
        DestroyAll<FireUltimateThunderBeam>();
        DestroyAll<AirUltimateTornado>();
        DestroyAll<EarthUltimateRockBeam>();
        DestroyAll<WaterUltimateIceBeam>();

        UltimateState.ForceReset();   // SetBendingDisabled(false) is a no-op unless an ultimate is active
        SpellNet.ClearMine();
        if (PlayerHealth.Local != null)
        {
            PlayerHealth.Local.Invulnerable = false;
        }
    }

    private MonoBehaviour[] BendersOf(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return fireBenders;
            case ElementType.Air: return airBenders;
            case ElementType.Earth: return earthBenders;
            default: return waterBenders;
        }
    }

    private MonoBehaviour[] UltimatesOf(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return fireUltimates;
            case ElementType.Air: return airUltimates;
            case ElementType.Earth: return earthUltimates;
            default: return waterUltimates;
        }
    }

    private void SetAll(bool on)
    {
        Set(fireBenders, on); Set(airBenders, on); Set(earthBenders, on); Set(waterBenders, on);
        Set(fireUltimates, on); Set(airUltimates, on); Set(earthUltimates, on); Set(waterUltimates, on);
    }

    private static void Set(MonoBehaviour[] group, bool on)
    {
        if (group == null)
        {
            return;
        }
        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] != null)
            {
                group[i].enabled = on;
            }
        }
    }

    private static void DestroyAll<T>() where T : Component
    {
        T[] all = FindObjectsByType<T>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            Destroy(all[i].gameObject);
        }
    }
}
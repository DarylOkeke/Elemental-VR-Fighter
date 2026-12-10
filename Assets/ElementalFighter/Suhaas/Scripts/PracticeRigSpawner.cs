using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Level scenes, practice run only (PracticeSession.FromLobby): spawns Giovanni's bending setup into the Daryl rig at runtime so real
/// orb hits drive the combo. Nothing happens when a Level scene is opened directly in the editor (FromLobby is false), and ComboTest
/// and ElementalArena are never touched.
///
/// What it does, in order:
///  1. makes sure an OVRManager exists (Giovanni's benders read OVRInput, which only updates through OVRManager; the Level scenes have none);
///  2. instantiates Resources/Suhaas_PracticeRig (built by the "Suhaas/Build Practice Rig Prefab" menu item) under the rig's Camera Offset,
///     INACTIVE, so no bender / ultimate runs a Start() before it is wired;
///  3. wires head, player root (= ComboTracker.Owner, which is what CombatEvents.RaiseHit gets as attacker), hands and ground;
///  4. activates it, gives the chart target spheres a collider (the runner destroys the primitive's collider) so orbs can hit them,
///     and adds ComboUltimateWatcher if the scene has none.
/// If the prefab is missing it logs a warning and the run continues with the trainer's simulated input.
/// </summary>
public static class PracticeRigSpawner
{
    public const string PrefabName = "Suhaas_PracticeRig";
    public const float WaitSeconds = 10f;
    private const float TargetColliderRadius = 0.75f;   // local radius of the 0.4 m target sphere: about 0.3 m in the world

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Begin(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Begin(scene); }

    private static bool IsLevelScene(string sceneName)
    {
        foreach (string n in ComboLevelLoader.SceneNames) if (n == sceneName) return true;
        return false;
    }

    private static void Begin(Scene scene)
    {
        if (!PracticeSession.FromLobby || !scene.IsValid() || !IsLevelScene(scene.name)) return;
        PracticeSession.RealHitsActive = false;
        var go = new GameObject("Suhaas_PracticeRigBootstrap");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<Runner>();
    }

    private sealed class Runner : MonoBehaviour
    {
        private IEnumerator Start()
        {
            float end = Time.unscaledTime + WaitSeconds;
            ComboTracker tracker = null;
            while (Time.unscaledTime < end)
            {
                tracker = FindAnyObjectByType<ComboTracker>(FindObjectsInactive.Include);
                if (tracker != null && Camera.main != null) break;
                yield return null;
            }
            if (tracker == null || Camera.main == null)
                Debug.LogWarning("[Suhaas] Practice rig: no ComboTracker or main camera within " + WaitSeconds + " s; the bending rig was not spawned.");
            else
            {
                try { Build(tracker); }
                catch (System.Exception e) { Debug.LogError("[Suhaas] Practice rig failed to build: " + e); }
            }
            Destroy(gameObject);
        }
    }

    private static void Build(ComboTracker tracker)
    {
        GameObject prefab = Resources.Load<GameObject>(PrefabName);
        if (prefab == null)
        {
            Debug.LogWarning("[Suhaas] practice rig prefab missing, run the menu item (Suhaas/Build Practice Rig Prefab). Continuing with the simulated input.");
            return;
        }

        Transform head = Camera.main.transform;

        // The attacker of every real hit is the benders' playerRoot. It must be ComboTracker.Owner (BelongsToOwner accepts the owner,
        // its children and its parents), so the owner is read from the tracker and only filled in when the scene left it empty.
        GameObject owner = tracker.Owner;
        if (owner == null)
        {
            owner = head.root.gameObject;
            tracker.Owner = owner;
            Debug.LogWarning("[Suhaas] ComboTracker.Owner was empty in this Level scene; set to '" + owner.name + "'.");
        }

        // Hands live in tracking space: under the rig's Camera Offset (the main camera's parent), which is inside the owner.
        Transform parent = head.parent != null && head.parent.IsChildOf(owner.transform) ? head.parent : owner.transform;

        EnsureOvrManager(tracker.gameObject.scene);

        GameObject rig = Object.Instantiate(prefab, parent, false);   // the prefab root is saved inactive: nothing runs yet
        rig.name = "Suhaas_PracticeRig";
        rig.transform.localPosition = Vector3.zero;
        rig.transform.localRotation = Quaternion.identity;
        rig.transform.localScale = Vector3.one;
        rig.SetActive(false);                                          // also covers a prefab that was saved active

        var host = rig.GetComponent<PracticeRigHost>();
        if (host == null || host.leftAnchor == null || host.rightAnchor == null)
        {
            Debug.LogWarning("[Suhaas] The practice rig prefab has no PracticeRigHost / hand anchors; run the menu item again. Rig discarded.");
            Object.Destroy(rig);
            return;
        }

        Wire(rig, host, head, owner, LevelIndex(tracker));

        UltimateState.ForceReset();
        rig.SetActive(true);
        PracticeSession.RealHitsActive = true;

        if (tracker.GetComponent<ComboUltimateWatcher>() == null) tracker.gameObject.AddComponent<ComboUltimateWatcher>();
        tracker.gameObject.AddComponent<TargetColliders>();

        Debug.Log("[Suhaas] Practice rig spawned under '" + parent.name + "'. Attacker / ComboTracker.Owner = '" + owner.name + "' (" +
                  (tracker.Owner == owner ? "same object" : "MISMATCH") + "). Simulated trainer hits are off.");
    }

    private static int LevelIndex(ComboTracker tracker)
    {
        ComboLevelController lc = ComboLevelController.Instance;
        return lc != null ? lc.Def.levelIndex : 1;
    }

    private static void EnsureOvrManager(Scene scene)
    {
        if (OVRManager.instance != null) return;
        var go = new GameObject("Suhaas_OVRManager");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<OVRManager>();
        Debug.Log("[Suhaas] Added an OVRManager so OVRInput updates in this Level scene (the benders read OVRInput).");
    }

    private static void Wire(GameObject rig, PracticeRigHost host, Transform head, GameObject owner, int level)
    {
        // Giovanni's own thumbstick locomotion would move the bending-system object, not the player: not wanted here.
        // (The selector would otherwise find it in Start.) DestroyImmediate is fine: the rig is still inactive.
        foreach (VRThumbstickLocomotion loco in rig.GetComponentsInChildren<VRThumbstickLocomotion>(true))
            Object.DestroyImmediate(loco);

        FireHandBender lf = host.leftAnchor.GetComponent<FireHandBender>(), rf = host.rightAnchor.GetComponent<FireHandBender>();
        WaterHandBender lw = host.leftAnchor.GetComponent<WaterHandBender>(), rw = host.rightAnchor.GetComponent<WaterHandBender>();
        EarthHandBender le = host.leftAnchor.GetComponent<EarthHandBender>(), re = host.rightAnchor.GetComponent<EarthHandBender>();
        AirHandBender la = host.leftAnchor.GetComponent<AirHandBender>(), ra = host.rightAnchor.GetComponent<AirHandBender>();

        foreach (FireHandBender b in new[] { lf, rf }) if (b != null) { b.headTransform = head; b.playerRoot = owner; }
        foreach (WaterHandBender b in new[] { lw, rw }) if (b != null) { b.headTransform = head; b.playerRoot = owner; }
        foreach (EarthHandBender b in new[] { le, re }) if (b != null) { b.headTransform = head; b.playerRoot = owner; }
        foreach (AirHandBender b in new[] { la, ra }) if (b != null) { b.headTransform = head; b.playerRoot = owner; }

        var left = host.leftAnchor.GetComponent<PracticeHandAnchor>();
        var right = host.rightAnchor.GetComponent<PracticeHandAnchor>();
        if (left != null) left.left = true;
        if (right != null) right.left = false;

        // The selector enables only the active element's benders (its own logic); the arrays are given so it does not search.
        ElementMenuSelector sel = rig.GetComponentInChildren<ElementMenuSelector>(true);
        if (sel != null)
        {
            sel.headTransform = head;
            sel.rightHandAnchor = host.rightAnchor;
            sel.locomotion = null;
            sel.fireBenders = new MonoBehaviour[] { lf, rf };
            sel.waterBenders = new MonoBehaviour[] { lw, rw };
            sel.earthBenders = new MonoBehaviour[] { le, re };
            sel.airBenders = new MonoBehaviour[] { la, ra };
            sel.currentElement = level == 1 ? ElementMenuSelector.BendingElement.Fire
                               : level == 2 ? ElementMenuSelector.BendingElement.Water
                                            : ElementMenuSelector.BendingElement.Air;   // the level's theme; the radial menu changes it
        }
        else Debug.LogWarning("[Suhaas] No ElementMenuSelector in the practice rig; all four elements' benders will be active.");

        Collider ground = FindGround(owner);
        var fire = rig.GetComponentInChildren<FireUltimateController>(true);
        if (fire != null) { fire.leftFireHand = lf; fire.rightFireHand = rf; fire.headTransform = head; fire.playerRoot = owner; fire.arenaGroundOverride = ground; }
        var water = rig.GetComponentInChildren<WaterUltimateController>(true);
        if (water != null) { water.leftWaterHand = lw; water.rightWaterHand = rw; water.headTransform = head; water.playerRoot = owner; water.arenaGroundOverride = ground; }
        var earth = rig.GetComponentInChildren<EarthUltimateController>(true);
        if (earth != null) { earth.leftEarthHand = le; earth.rightEarthHand = re; earth.headTransform = head; earth.playerRoot = owner; earth.arenaGroundOverride = ground; }
        var air = rig.GetComponentInChildren<AirUltimateController>(true);
        if (air != null) { air.leftAirHand = la; air.rightAirHand = ra; air.headTransform = head; air.playerRoot = owner; air.arenaGroundOverride = ground; }
        if (fire == null || water == null || earth == null || air == null)
            Debug.LogWarning("[Suhaas] The practice rig is missing an ultimate controller; run the menu item again.");
    }

    // The ultimates use a ground collider to place clouds / rock; the arena sets one by hand. The Level scenes have an object "Floor".
    private static Collider FindGround(GameObject owner)
    {
        GameObject floor = GameObject.Find("Floor");
        if (floor == null) return null;
        Collider c = floor.GetComponent<Collider>();
        return c != null && !c.transform.IsChildOf(owner.transform) ? c : null;
    }

    // The sequence runner builds its target spheres as primitives and destroys their colliders (the trainer fakes the hit). Orbs only
    // hit what has a solid (non-trigger) collider and an IDamageable (ComboTarget already is one: it just flashes, it does NOT raise
    // a hit, the orb raises it once). Added to every "ComboTarget_*" now and after each chart load. Lures are left as they are.
    private sealed class TargetColliders : MonoBehaviour
    {
        private ComboSequenceRunner runner;

        private void Start()
        {
            runner = GetComponent<ComboSequenceRunner>();
            if (runner == null) { Debug.LogWarning("[Suhaas] No ComboSequenceRunner next to the tracker; chart targets stay un-hittable."); return; }
            runner.OnChartLoaded += OnChart;
            StartCoroutine(AddNextFrame());
        }

        private void OnDestroy() { if (runner != null) runner.OnChartLoaded -= OnChart; }

        // Next frame: the runner's own Destroy(collider) of the primitive is still pending in the frame the chart loads.
        private void OnChart(ChartData data) { StartCoroutine(AddNextFrame()); }

        private IEnumerator AddNextFrame()
        {
            yield return null;
            AddColliders();
        }

        private void AddColliders()
        {
            if (runner == null) return;
            foreach (ComboTarget t in runner.Targets)
            {
                if (t == null || t is ComboLure || !t.name.StartsWith("ComboTarget_") || t.GetComponent<Collider>() != null) continue;
                var col = t.gameObject.AddComponent<SphereCollider>();
                col.radius = TargetColliderRadius;
                col.isTrigger = false;
            }
        }
    }
}

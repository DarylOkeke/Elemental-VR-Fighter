using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Menu "Suhaas/Build Practice Rig Prefab": builds Assets/ElementalFighter/Suhaas/Resources/Suhaas_PracticeRig.prefab, the holder that
/// PracticeRigSpawner instantiates into the Level scenes for the lobby practice run. Nothing is hand-written YAML: it is made with
/// PrefabUtility from Giovanni's existing assets (orb prefabs, shield materials, the ElementalBendingSystem prefab, which stays a
/// nested prefab instance so his later changes flow in). Idempotent: running it again overwrites the same asset (same GUID).
///
/// What the prefab contains (the same set ElementalArena has, minus the multiplayer rig):
///   Suhaas_PracticeRig (inactive root, PracticeRigHost)
///     LeftHandAnchor   PracticeHandAnchor + trigger SphereCollider + kinematic Rigidbody + Fire/Water/Earth/Air HandBender (controller = LTouch)
///     RightHandAnchor  PracticeHandAnchor + trigger SphereCollider + kinematic Rigidbody + Fire/Water/Earth/Air HandBender (controller = RTouch)
///     ElementalBendingSystem (nested Giovanni prefab): ElementMenuSelector, HipSatchels (the Water bender draws from the satchel),
///                      UltimateManager with the four ultimate controllers, VRThumbstickLocomotion (removed at runtime)
/// The scene-specific references (head, player root, hands for the selector and ultimates, ground) are set by PracticeRigSpawner.
/// </summary>
public static class PracticeRigBuilder
{
    private const string OutFolder = "Assets/ElementalFighter/Suhaas/Resources";
    private const string OutPath = OutFolder + "/Suhaas_PracticeRig.prefab";

    // Giovanni's assets, by GUID (the ones ElementalArena's benders reference).
    private const string SystemPrefab = "30d8cebfd7f070643988cd1720e63504";   // Giovanni/Prefabs/ElementalBendingSystem.prefab
    private const string FireOrb = "102c4992d7efd574daaea70b2cda9576";
    private const string WaterOrb = "cd9ba2080dce0654d9d354531fc31243";
    private const string EarthOrb = "9050d612b483f9a4782d438da1e5bd3f";
    private const string AirOrb = "ea6c5ca3b00044342a088c61fe0aaf5b";
    private const string FireWallMat = "048a6c3402ee7dd4fa8577760a0c7cc9";
    private const string WaterShieldMat = "1b4b8a8575613e545a85c4fb88fffc41";
    private const string EarthRockMat = "b892d608f48cdb9479f8272d7f80a601";
    private const string AirShieldMat = "d8497c5638aac04468f0ce79d8f18f32";

    [MenuItem("Suhaas/Build Practice Rig Prefab")]
    public static void Build()
    {
        GameObject system = Load<GameObject>(SystemPrefab, "ElementalBendingSystem prefab");
        GameObject fireOrb = Load<GameObject>(FireOrb, "FireOrb prefab");
        GameObject waterOrb = Load<GameObject>(WaterOrb, "WaterOrb prefab");
        GameObject earthOrb = Load<GameObject>(EarthOrb, "EarthOrb prefab");
        GameObject airOrb = Load<GameObject>(AirOrb, "AirOrb prefab");
        Material fireMat = Load<Material>(FireWallMat, "fire wall material");
        Material waterMat = Load<Material>(WaterShieldMat, "water shield material");
        Material earthMat = Load<Material>(EarthRockMat, "earth rock material");
        Material airMat = Load<Material>(AirShieldMat, "air shield material");
        if (system == null || fireOrb == null || waterOrb == null || earthOrb == null || airOrb == null)
        {
            Debug.LogError("[Suhaas] Practice rig NOT built: one of Giovanni's prefabs is missing (see the warnings above).");
            return;
        }

        var root = new GameObject("Suhaas_PracticeRig");
        try
        {
            var host = root.AddComponent<PracticeRigHost>();

            host.leftAnchor = MakeAnchor(root.transform, "LeftHandAnchor", true, OVRInput.Controller.LTouch, fireOrb, waterOrb, earthOrb, airOrb, fireMat, waterMat, earthMat, airMat);
            host.rightAnchor = MakeAnchor(root.transform, "RightHandAnchor", false, OVRInput.Controller.RTouch, fireOrb, waterOrb, earthOrb, airOrb, fireMat, waterMat, earthMat, airMat);

            var nested = (GameObject)PrefabUtility.InstantiatePrefab(system, root.transform);
            nested.transform.localPosition = Vector3.zero;
            nested.transform.localRotation = Quaternion.identity;
            host.bendingSystem = nested.transform;

            root.SetActive(false);   // the spawner wires the scene references first, then activates it

            Directory.CreateDirectory(OutFolder);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, OutPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (saved != null) Debug.Log("[Suhaas] Practice rig prefab saved: " + OutPath, saved);
            else Debug.LogError("[Suhaas] Practice rig prefab could not be saved to " + OutPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Transform MakeAnchor(Transform parent, string name, bool left, OVRInput.Controller controller,
        GameObject fireOrb, GameObject waterOrb, GameObject earthOrb, GameObject airOrb,
        Material fireMat, Material waterMat, Material earthMat, Material airMat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<PracticeHandAnchor>().left = left;

        // Same as the arena's hand anchors: a small trigger sphere + kinematic rigidbody, which the Water bender needs to touch the
        // hip satchel and the Gesture zones (OnTriggerEnter on the anchor).
        var col = go.AddComponent<SphereCollider>();
        col.isTrigger = true;
        col.radius = 0.1f;
        var rb = go.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true;

        var fire = go.AddComponent<FireHandBender>();
        fire.controller = controller; fire.fireOrbPrefab = fireOrb; fire.fireWallMaterial = fireMat;
        var water = go.AddComponent<WaterHandBender>();
        water.controller = controller; water.waterOrbPrefab = waterOrb; water.waterShieldMaterial = waterMat;
        var earth = go.AddComponent<EarthHandBender>();
        earth.controller = controller; earth.earthOrbPrefab = earthOrb; earth.earthRockMaterial = earthMat;
        var air = go.AddComponent<AirHandBender>();
        air.controller = controller; air.airOrbPrefab = airOrb; air.airShieldMaterial = airMat;
        return go.transform;
    }

    private static T Load<T>(string guid, string what) where T : Object
    {
        string path = AssetDatabase.GUIDToAssetPath(guid);
        T asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) Debug.LogWarning("[Suhaas] Missing " + what + " (guid " + guid + ").");
        return asset;
    }
}

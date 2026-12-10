
/**
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Photon.Pun;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// Bending > Match menu. One-click setup for the best-of-3 fighter:
///   0  Run project setup (1-3)           1  Create Resources/SpellReplica prefab
///   2  Patch NetworkedPlayer prefab      3  Patch spell scripts (backups in /FighterMatchBackup)
///   4  Set up the OPEN scene as Arena    5  Set up the OPEN scene as Lobby
///   6  Add open scene to Build Settings  7  Validate everything
///   8  Remove colliders from avatar prefabs (asks first)
/// Every step is idempotent: running it again skips what is already done.
/// </summary>
public static class FighterMatchSetup
{
    private const string Menu = "Bending/Match/";
    private const string PrefKeyArena = "FighterMatch.ArenaScene";
    private const string PrefKeyLobby = "FighterMatch.LobbyScene";
    private const string HandTag = "PlayerHand";

    // =====================================================================================================
    // 0 / 1  Project setup
    // =====================================================================================================

    [MenuItem(Menu + "0. Run Project Setup (1-3)", priority = 0)]
    public static void RunProjectSetup()
    {
        CreateSpellReplicaPrefab();
        PatchNetworkedPlayerPrefab();
        PatchSpellScripts();
        Debug.Log("[FighterMatch] Project setup done. Wait for the recompile, then open your Arena scene and run '4', and the Lobby scene and run '5'.");
    }

    [MenuItem(Menu + "1. Create SpellReplica Prefab", priority = 1)]
    public static void CreateSpellReplicaPrefab()
    {
        const string path = "Assets/Resources/SpellReplica.prefab";
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
        {
            Debug.Log("[FighterMatch] SpellReplica prefab already exists.");
            return;
        }

        GameObject go = new GameObject("SpellReplica");
        PhotonView pv = go.AddComponent<PhotonView>();
        NetSpellReplica replica = go.AddComponent<NetSpellReplica>();
        pv.Synchronization = ViewSynchronization.UnreliableOnChange;
        pv.OwnershipTransfer = OwnershipOption.Fixed;
        pv.ObservedComponents = new List<Component> { replica };

        PrefabUtility.SaveAsPrefabAsset(go, path);
        UnityEngine.Object.DestroyImmediate(go);
        AssetDatabase.SaveAssets();
        Debug.Log("[FighterMatch] Created " + path);
    }

    // =====================================================================================================
    // 2  NetworkedPlayer prefab
    // =====================================================================================================

    [MenuItem(Menu + "2. Patch NetworkedPlayer Prefab", priority = 2)]
    public static void PatchNetworkedPlayerPrefab()
    {
        List<string> paths = FindNetworkedPlayerPrefabs();
        if (paths.Count == 0)
        {
            Debug.LogError("[FighterMatch] No prefab with a NetworkedAvatar component found.");
            return;
        }

        foreach (string path in paths)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                PlayerHealth health = contents.GetComponent<PlayerHealth>();
                if (health == null) health = contents.AddComponent<PlayerHealth>();
                if (contents.GetComponent<RemotePlayerHitbox>() == null) contents.AddComponent<RemotePlayerHitbox>();

                PhotonView pv = contents.GetComponent<PhotonView>();
                if (pv == null)
                {
                    Debug.LogError("[FighterMatch] " + path + " has no PhotonView.");
                }
                else
                {
                    if (pv.ObservedComponents == null) pv.ObservedComponents = new List<Component>();
                    if (!pv.ObservedComponents.Contains(health)) pv.ObservedComponents.Add(health);
                }

                if (!path.Contains("/Resources/"))
                {
                    Debug.LogWarning("[FighterMatch] " + path + " is not inside a Resources folder; PhotonNetwork.Instantiate will not find it.");
                }

                Collider[] cols = contents.GetComponentsInChildren<Collider>(true);
                if (cols.Length > 0)
                {
                    Debug.LogWarning("[FighterMatch] " + path + " has " + cols.Length + " collider(s). Run 'Bending/Match/8' to remove them, otherwise your own spells hit your own avatar.");
                }

                PrefabUtility.SaveAsPrefabAsset(contents, path);
                Debug.Log("[FighterMatch] Patched " + path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }

    private static List<string> FindNetworkedPlayerPrefabs()
    {
        List<string> result = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go != null && go.GetComponent<NetworkedAvatar>() != null)
            {
                result.Add(path);
            }
        }
        return result;
    }

    [MenuItem(Menu + "8. Remove Colliders From Avatar Prefabs", priority = 8)]
    public static void RemoveAvatarColliders()
    {
        HashSet<string> targets = new HashSet<string>(FindNetworkedPlayerPrefabs());
        foreach (string path in new List<string>(targets))
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            AvatarAppearance app = go != null ? go.GetComponentInChildren<AvatarAppearance>(true) : null;
            if (app == null) continue;

            SerializedProperty list = new SerializedObject(app).FindProperty("variantPrefabs");
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                UnityEngine.Object variant = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (variant != null) targets.Add(AssetDatabase.GetAssetPath(variant));
            }
        }

        int total = 0;
        Dictionary<string, int> counts = new Dictionary<string, int>();
        foreach (string path in targets)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            int n = go != null ? go.GetComponentsInChildren<Collider>(true).Length : 0;
            if (n > 0) { counts[path] = n; total += n; }
        }

        if (total == 0)
        {
            Debug.Log("[FighterMatch] No colliders on the avatar prefabs. Nothing to do.");
            return;
        }

        if (!EditorUtility.DisplayDialog("Remove avatar colliders",
                total + " collider(s) in " + counts.Count + " prefab(s) will be removed (avatars only need to be visual here).\nContinue?",
                "Remove", "Cancel"))
        {
            return;
        }

        foreach (KeyValuePair<string, int> kv in counts)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(kv.Key);
            foreach (Collider c in contents.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(c);
            }
            PrefabUtility.SaveAsPrefabAsset(contents, kv.Key);
            PrefabUtility.UnloadPrefabContents(contents);
            Debug.Log("[FighterMatch] Removed " + kv.Value + " collider(s) from " + kv.Key);
        }
    }

    // =====================================================================================================
    // 3  Patch the teammates' scripts
    // =====================================================================================================

    private class PatchResult
    {
        public int applied, skipped, missing;
    }

    [MenuItem(Menu + "3. Patch Spell Scripts", priority = 3)]
    public static void PatchSpellScripts()
    {
        string backupDir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "FighterMatchBackup", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        PatchResult r = new PatchResult();

        // --- IShield on the four shield classes
        foreach (string name in new[] { "FireWallShield", "AirShieldWall", "EarthWallShield", "WaterShieldWall" })
        {
            Patch(name, backupDir, r, "IShield", (t, nl) =>
                Replace(t, @"(class\s+\w+\s*:\s*MonoBehaviour\s*,\s*IDamageable)(?!\s*,\s*IShield)", "$1, IShield", 1));
        }

        // --- magnets / target assist ignore every shield, not just a hard-coded list
        foreach (string element in new[] { "Fire", "Air", "Earth", "Water" })
        {
            foreach (string suffix in new[] { "OrbMove", "UltimateController" })
            {
                Patch(element + suffix, backupDir, r, "GetComponentInParent<IShield>", (t, nl) =>
                    Replace(t,
                        @"(\w+(?:\[\w+\])?)\.GetComponentInParent<WaterShieldWall>\(\)\s*!=\s*null",
                        "($1.GetComponentInParent<WaterShieldWall>() != null || $1.GetComponentInParent<IShield>() != null)", -1));
            }
        }

        // --- orb replicas (where each bender creates its orb)
        foreach (string element in new[] { "Fire", "Air", "Earth", "Water" })
        {
            Patch(element + "HandBender", backupDir, r, "SpellNet.TrackProjectile", (t, nl) =>
                Replace(t,
                    @"^([ \t]*)(activeOrb\s*=\s*orbObj\.GetComponent<(\w+?)OrbMove>\(\);)",
                    "$1$2" + nl + "$1SpellNet.TrackProjectile(orbObj.transform, ElementType.$3);", 1));
        }

        // --- shield replicas
        PatchShield("EarthHandBender", "activeWall", "Earth", "IsHardened", backupDir, r);
        PatchShield("FireHandBender", "activeWall", "Fire", "IsLockedWall", backupDir, r);
        PatchShield("AirHandBender", "activeShield", "Air", "IsCloudHardened", backupDir, r);
        PatchShield("WaterHandBender", "activeShield", "Water", "IsFrozen", backupDir, r);

        // --- beam getters
        Patch("FireUltimateThunderBeam", backupDir, r, "GroundTarget =>", (t, nl) =>
            Replace(t, @"^([ \t]*)(private\s+Vector3\s+currentGroundTarget\s*;[^\r\n]*)", "$1$2" + nl + "$1public Vector3 GroundTarget => currentGroundTarget;", 1));
        Patch("WaterUltimateIceBeam", backupDir, r, "GroundTarget =>", (t, nl) =>
            Replace(t, @"^([ \t]*)(private\s+Vector3\s+currentGroundTarget\s*;[^\r\n]*)", "$1$2" + nl + "$1public Vector3 GroundTarget => currentGroundTarget;", 1));
        Patch("EarthUltimateRockBeam", backupDir, r, "TargetPoint =>", (t, nl) =>
            Replace(t, @"^([ \t]*)(private\s+Vector3\s+currentTargetPoint\s*;[^\r\n]*)", "$1$2" + nl + "$1public Vector3 TargetPoint => currentTargetPoint;", 1));

        // --- ultimate zone replicas
        PatchZone("FireUltimateController", @"^([ \t]*)(beam\.Initialize\([^;]*\);)",
            "SpellNet.TrackZone(() => beam.GroundTarget, () => beam != null, ElementType.Fire, thunderGroundConeRadius + 0.45f);", backupDir, r);
        PatchZone("EarthUltimateController", @"^([ \t]*)(beam\.Initialize\([^;]*\);)",
            "SpellNet.TrackZone(() => beam.TargetPoint, () => beam != null, ElementType.Earth, beamImpactRadius + 0.45f);", backupDir, r);
        PatchZone("WaterUltimateController", @"^([ \t]*)(beam\.Initialize\([^;]*\);)",
            "SpellNet.TrackZone(() => beam.GroundTarget, () => beam != null, ElementType.Water, groundConeRadius + 0.35f);", backupDir, r);
        PatchZone("AirUltimateController", @"^([ \t]*)(activeTornado\.Initialize\([^;]*\);)",
            "{ var netTornado = activeTornado; SpellNet.TrackZone(() => netTornado.transform.position, () => netTornado != null, ElementType.Air, tornadoBaseRadius + 0.55f); }", backupDir, r);

        // --- Air ultimate invincibility -> PlayerHealth
        Patch("AirUltimateController", backupDir, r, "Invulnerable", (t, nl) =>
            Replace(t,
                @"(class\s+AirUltimateInvincibilityBarrier[^\{]*\{\s*private\s+GameObject\s+owner\s*;)",
                "$1" + nl + nl +
                "    private void OnEnable()" + nl + "    {" + nl +
                "        if (PlayerHealth.Local != null) PlayerHealth.Local.Invulnerable = true;" + nl + "    }" + nl + nl +
                "    private void OnDisable()" + nl + "    {" + nl +
                "        if (PlayerHealth.Local != null) PlayerHealth.Local.Invulnerable = false;" + nl + "    }", 1));

        AssetDatabase.Refresh();
        Debug.Log("[FighterMatch] Script patching: " + r.applied + " applied, " + r.skipped + " already done, " + r.missing +
                  " not found." + (r.applied > 0 ? " Originals backed up in " + backupDir : ""));
        if (r.missing > 0)
        {
            Debug.LogWarning("[FighterMatch] 'not found' means the code differs from what the patch expects. Apply that one by hand from README_Integration.md.");
        }
    }

    private static void PatchShield(string script, string field, string element, string hardenedProp, string backupDir, PatchResult r)
    {
        string line = "{ var netShield = " + field + "; SpellNet.TrackShield(netShield.transform, ElementType." + element +
                      ", netShield, () => netShield != null && netShield." + hardenedProp + "); }";
        Patch(script, backupDir, r, "SpellNet.TrackShield", (t, nl) =>
            Replace(t, @"^([ \t]*)(" + field + @"\.Initialize\([^;]*\);)", "$1$2" + nl + "$1" + line, 1));
    }

    private static void PatchZone(string script, string pattern, string line, string backupDir, PatchResult r)
    {
        Patch(script, backupDir, r, "SpellNet.TrackZone", (t, nl) =>
            Replace(t, pattern, "$1$2" + nl + "$1" + line, 1));
    }

    /// <summary>Returns null when the pattern does not match.</summary>
    private static string Replace(string text, string pattern, string replacement, int count)
    {
        Regex rx = new Regex(pattern, RegexOptions.Multiline);
        if (!rx.IsMatch(text)) return null;
        return count < 0 ? rx.Replace(text, replacement) : rx.Replace(text, replacement, count);
    }

    private static void Patch(string scriptName, string backupDir, PatchResult r, string alreadyMarker, Func<string, string, string> apply)
    {
        string path = FindScriptPath(scriptName);
        if (path == null)
        {
            Debug.LogWarning("[FighterMatch] Script not found: " + scriptName + ".cs");
            r.missing++;
            return;
        }

        string text = File.ReadAllText(path);
        if (text.Contains(alreadyMarker))
        {
            r.skipped++;
            return;
        }

        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        string patched = apply(text, nl);
        if (patched == null || patched == text)
        {
            Debug.LogWarning("[FighterMatch] Pattern not found in " + scriptName + ".cs (" + alreadyMarker + ")");
            r.missing++;
            return;
        }

        Directory.CreateDirectory(backupDir);
        string backup = Path.Combine(backupDir, Path.GetFileName(path));
        if (!File.Exists(backup)) File.Copy(path, backup);   // keep the FIRST original when a file gets several patches
        File.WriteAllText(path, patched, new UTF8Encoding(false));
        r.applied++;
        Debug.Log("[FighterMatch] Patched " + scriptName + ".cs (" + alreadyMarker + ")");
    }

    private static string FindScriptPath(string name)
    {
        foreach (string guid in AssetDatabase.FindAssets(name + " t:MonoScript"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == name && path.StartsWith("Assets/"))
            {
                return Path.GetFullPath(path);
            }
        }
        return null;
    }

    // =====================================================================================================
    // 4  Arena scene
    // =====================================================================================================

    [MenuItem(Menu + "4. Set Up Arena Scene (open scene)", priority = 4)]
    public static void SetUpArenaScene()
    {
        if (UnityEngine.Object.FindFirstObjectByType<MatchManager>() != null)
        {
            Debug.LogWarning("[FighterMatch] This scene already has a MatchManager. Delete the 'FighterMatch_Arena' object to redo the setup.");
            return;
        }

        // ---- the local rig
        VRThumbstickLocomotion loco = UnityEngine.Object.FindFirstObjectByType<VRThumbstickLocomotion>();
        Transform rig = loco != null ? loco.transform : (Selection.activeTransform != null ? Selection.activeTransform : null);
        if (rig == null)
        {
            Debug.LogError("[FighterMatch] No VRThumbstickLocomotion in this scene. Select your XR rig root in the Hierarchy and run this again.");
            return;
        }

        // ---- layout
        float floorY = 0f;
        if (Physics.Raycast(new Vector3(0f, 60f, 0f), Vector3.down, out RaycastHit hit, 200f))
        {
            floorY = hit.point.y;
        }
        float dist = 5f;
        Vector3[] spawnPos = { new Vector3(0f, floorY, -dist), new Vector3(0f, floorY, dist) };
        Quaternion[] spawnRot = { Quaternion.LookRotation(Vector3.forward), Quaternion.LookRotation(Vector3.back) };

        GameObject root = new GameObject("FighterMatch_Arena");
        Undo.RegisterCreatedObjectUndo(root, "FighterMatch Arena");

        Transform[] spawns = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            GameObject sp = new GameObject("SpawnPoint_" + i);
            sp.transform.SetParent(root.transform, false);
            sp.transform.SetPositionAndRotation(spawnPos[i], spawnRot[i]);
            spawns[i] = sp.transform;
        }

        // ---- spawner
        ArenaSpawner spawner = root.AddComponent<ArenaSpawner>();
        spawner.spawnPoints = spawns;
        spawner.localRig = rig;
        List<string> avatarPrefabs = FindNetworkedPlayerPrefabs();
        spawner.avatarPrefabName = avatarPrefabs.Count > 0 ? Path.GetFileNameWithoutExtension(avatarPrefabs[0]) : "NetworkedPlayer";

        // ---- loadout on the rig
        LocalBendingLoadout loadout = rig.GetComponent<LocalBendingLoadout>();
        if (loadout == null) loadout = Undo.AddComponent<LocalBendingLoadout>(rig.gameObject);

        // ---- match manager (RequireComponent adds the PhotonView)
        GameObject mmObj = new GameObject("MatchManager");
        mmObj.transform.SetParent(root.transform, false);
        MatchManager mm = mmObj.AddComponent<MatchManager>();
        mm.spawner = spawner;
        mm.loadout = loadout;
        string lobbyName = FindSceneNameContaining("lobby");
        if (lobbyName != null) mm.lobbySceneName = lobbyName;

        // ---- per-seat HUD, ready button, summary panel
        for (int seat = 0; seat < 2; seat++)
        {
            Vector3 fwd = spawnRot[seat] * Vector3.forward;
            Vector3 right = spawnRot[seat] * Vector3.right;
            Quaternion face = spawnRot[seat];

            // HUD, 4 m in front of the player, readable from their side
            Canvas hudCanvas = MakeWorldCanvas("HUD_Seat" + seat, root.transform,
                spawnPos[seat] + fwd * 4f + Vector3.up * 2.3f, face, new Vector2(800f, 400f), 0.0035f, false);
            MatchHUD hud = hudCanvas.gameObject.AddComponent<MatchHUD>();
            hud.canvas = hudCanvas;
            hud.onlySeat = seat;
            hud.statusText = MakeText(hudCanvas.transform, "Status", new Vector2(0f, 90f), new Vector2(780f, 200f), 56f, TextAlignmentOptions.Center);
            hud.scoreText = MakeText(hudCanvas.transform, "Score", new Vector2(0f, -40f), new Vector2(780f, 80f), 40f, TextAlignmentOptions.Center);
            hud.myHealthText = MakeText(hudCanvas.transform, "MyHealth", new Vector2(-200f, -130f), new Vector2(380f, 70f), 36f, TextAlignmentOptions.Center);
            hud.opponentHealthText = MakeText(hudCanvas.transform, "OpponentHealth", new Vector2(200f, -130f), new Vector2(380f, 70f), 36f, TextAlignmentOptions.Center);

            // READY poke button within arm's reach
            PokeButton ready = MakePokeButton("ReadyButton_Seat" + seat, root.transform,
                spawnPos[seat] + fwd * 0.55f + right * 0.2f + Vector3.up * 1.15f, face, "READY", seat);
            UnityEventTools.AddPersistentListener(ready.onPressed, mm.ToggleLocalReady);

            // Summary: big panel + Back button, both only visible in the Summary phase
            GameObject summaryHolder = new GameObject("Summary_Seat" + seat);
            summaryHolder.transform.SetParent(root.transform, false);
            SummaryPanel summary = summaryHolder.AddComponent<SummaryPanel>();
            summary.onlySeat = seat;

            Canvas sCanvas = MakeWorldCanvas("SummaryCanvas", summaryHolder.transform,
                spawnPos[seat] + fwd * 3.2f + Vector3.up * 1.9f, face, new Vector2(900f, 600f), 0.0035f, false);
            summary.root = sCanvas.gameObject;
            summary.titleText = MakeText(sCanvas.transform, "Title", new Vector2(0f, 230f), new Vector2(860f, 100f), 56f, TextAlignmentOptions.Center);
            summary.scoreText = MakeText(sCanvas.transform, "Score", new Vector2(0f, 140f), new Vector2(860f, 70f), 40f, TextAlignmentOptions.Center);
            summary.roundsText = MakeText(sCanvas.transform, "Rounds", new Vector2(0f, 20f), new Vector2(860f, 160f), 32f, TextAlignmentOptions.Center);
            summary.statsText = MakeText(sCanvas.transform, "Stats", new Vector2(0f, -150f), new Vector2(860f, 160f), 30f, TextAlignmentOptions.Center);

            PokeButton back = MakePokeButton("BackToLobbyButton_Seat" + seat, summaryHolder.transform,
                spawnPos[seat] + fwd * 0.55f + right * 0.2f + Vector3.up * 1.15f, face, "LOBBY", seat);
            UnityEventTools.AddPersistentListener(back.onPressed, mm.ReturnToLobby);
            summary.extraObjects = new[] { back.gameObject };
            back.gameObject.SetActive(false);
        }

        // ---- hands need the PlayerHand tag (same convention as GestureZoneCollider / SatchelGlowHighlight)
        EnsureTag(HandTag);
        TagHands();

        EditorPrefs.SetString(PrefKeyArena, SceneManager.GetActiveScene().name);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        AddOpenSceneToBuildSettings();
        Selection.activeGameObject = root;

        Debug.Log("[FighterMatch] Arena scene set up (floor Y " + floorY + ", spawns " + dist + " m from the centre). " +
                  "Move the two SpawnPoints onto your real arena if needed. " +
                  "If this scene still has an old spawner for NetworkedPlayer, disable it - ArenaSpawner spawns the avatar now.");
    }

    private static void TagHands()
    {
        int tagged = 0, noCollider = 0;
        List<MonoBehaviour> benders = new List<MonoBehaviour>();
        benders.AddRange(UnityEngine.Object.FindObjectsByType<FireHandBender>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        benders.AddRange(UnityEngine.Object.FindObjectsByType<AirHandBender>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        benders.AddRange(UnityEngine.Object.FindObjectsByType<EarthHandBender>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        benders.AddRange(UnityEngine.Object.FindObjectsByType<WaterHandBender>(FindObjectsInactive.Include, FindObjectsSortMode.None));

        foreach (MonoBehaviour b in benders)
        {
            if (b.gameObject.CompareTag(HandTag)) continue;
            Undo.RecordObject(b.gameObject, "Tag hand");
            b.gameObject.tag = HandTag;
            tagged++;
            if (b.GetComponent<Collider>() == null) noCollider++;
        }

        if (tagged > 0) Debug.Log("[FighterMatch] Tagged " + tagged + " hand object(s) '" + HandTag + "'.");
        if (noCollider > 0)
        {
            Debug.LogWarning("[FighterMatch] " + noCollider + " hand object(s) have no Collider, so they can't poke the Ready button. " +
                             "Add a small trigger SphereCollider (+ kinematic Rigidbody) to each hand, or call PokeButton.Press() from an XR interactable.");
        }
    }

    // =====================================================================================================
    // 5  Lobby scene
    // =====================================================================================================

    [MenuItem(Menu + "5. Set Up Lobby Scene (open scene)", priority = 5)]
    public static void SetUpLobbyScene()
    {
        if (UnityEngine.Object.FindFirstObjectByType<LobbyElementPicker>() != null)
        {
            Debug.LogWarning("[FighterMatch] This scene already has a LobbyElementPicker. Delete 'FighterMatch_Lobby' to redo the setup.");
            return;
        }

        GameObject root = new GameObject("FighterMatch_Lobby");
        Undo.RegisterCreatedObjectUndo(root, "FighterMatch Lobby");

        LobbyElementPicker picker = root.AddComponent<LobbyElementPicker>();
        LobbyMatchStarter starter = root.AddComponent<LobbyMatchStarter>();
        string arena = EditorPrefs.GetString(PrefKeyArena, "");
        if (string.IsNullOrEmpty(arena)) arena = FindSceneNameContaining("arena") ?? FindSceneNameContaining("game") ?? "Arena";
        starter.arenaSceneName = arena;

        // ---- where to put the menu: in front of the camera if there is one
        Vector3 pos = new Vector3(0f, 1.4f, 2f);
        Quaternion rot = Quaternion.identity;
        Camera cam = Camera.main;
        if (cam != null)
        {
            Vector3 f = cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.001f) f = Vector3.forward;
            f.Normalize();
            pos = cam.transform.position + f * 1.5f;
            rot = Quaternion.LookRotation(f);
        }

        Canvas canvas = MakeWorldCanvas("ElementPickerCanvas", root.transform, pos, rot, new Vector2(640f, 360f), 0.0016f, true);

        MakeText(canvas.transform, "Title", new Vector2(0f, 140f), new Vector2(600f, 60f), 40f, TextAlignmentOptions.Center).text = "Choose your bending";
        TMP_Text selected = MakeText(canvas.transform, "Selected", new Vector2(0f, -140f), new Vector2(600f, 60f), 34f, TextAlignmentOptions.Center);

        LobbyElementLabel label = canvas.gameObject.AddComponent<LobbyElementLabel>();
        label.label = selected;
        UnityEventTools.AddPersistentListener<ElementType>(picker.onElementChanged, label.Show);

        string[] names = { "FIRE", "WATER", "EARTH", "AIR" };
        Color[] colors =
        {
            new Color(1.00f, 0.35f, 0.10f), new Color(0.15f, 0.60f, 1.00f),
            new Color(0.45f, 0.72f, 0.28f), new Color(0.75f, 0.90f, 1.00f)
        };
        UnityEngine.Events.UnityAction[] actions = { picker.PickFire, picker.PickWater, picker.PickEarth, picker.PickAir };

        for (int i = 0; i < 4; i++)
        {
            Button b = MakeButton(canvas.transform, names[i], new Vector2(-225f + i * 150f, 0f), new Vector2(135f, 110f), colors[i]);
            UnityEventTools.AddPersistentListener(b.onClick, actions[i]);
        }

        EditorPrefs.SetString(PrefKeyLobby, SceneManager.GetActiveScene().name);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        AddOpenSceneToBuildSettings();
        Selection.activeGameObject = root;

        Debug.Log("[FighterMatch] Lobby set up. Arena scene name: '" + arena + "'. " +
                  "Make sure rooms are created with MaxPlayers = 2 (run 'Validate' to find where), and that this scene has an EventSystem with your XR UI input module.");
    }

    // =====================================================================================================
    // 6  Build settings
    // =====================================================================================================

    [MenuItem(Menu + "6. Add Open Scene To Build Settings", priority = 6)]
    public static void AddOpenSceneToBuildSettings()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path))
        {
            Debug.LogWarning("[FighterMatch] Save the scene first, then add it to the Build Settings.");
            return;
        }

        List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        foreach (EditorBuildSettingsScene s in list)
        {
            if (s.path == scene.path)
            {
                if (!s.enabled) { s.enabled = true; EditorBuildSettings.scenes = list.ToArray(); }
                return;
            }
        }

        list.Add(new EditorBuildSettingsScene(scene.path, true));
        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log("[FighterMatch] Added '" + scene.path + "' to the Build Settings.");
    }

    // =====================================================================================================
    // 7  Validate
    // =====================================================================================================

    [MenuItem(Menu + "7. Validate Setup", priority = 7)]
    public static void Validate()
    {
        StringBuilder sb = new StringBuilder("[FighterMatch] Validation\n");
        int problems = 0;

        Check(sb, ref problems, AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/SpellReplica.prefab") != null,
            "Resources/SpellReplica prefab", "run step 1");

        List<string> avatars = FindNetworkedPlayerPrefabs();
        Check(sb, ref problems, avatars.Count > 0, "NetworkedPlayer prefab found", "no prefab with NetworkedAvatar");
        foreach (string path in avatars)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            PlayerHealth h = go.GetComponent<PlayerHealth>();
            PhotonView pv = go.GetComponent<PhotonView>();
            Check(sb, ref problems, h != null && go.GetComponent<RemotePlayerHitbox>() != null, path + ": PlayerHealth + RemotePlayerHitbox", "run step 2");
            Check(sb, ref problems, h != null && pv != null && pv.ObservedComponents != null && pv.ObservedComponents.Contains(h), path + ": PlayerHealth observed by PhotonView", "run step 2");
            Check(sb, ref problems, path.Contains("/Resources/"), path + ": inside a Resources folder", "move it into Resources");
            Check(sb, ref problems, go.GetComponentsInChildren<Collider>(true).Length == 0, path + ": no colliders", "run step 8");
        }

        string[,] markers =
        {
            { "FireWallShield", "IShield" }, { "AirShieldWall", "IShield" }, { "EarthWallShield", "IShield" }, { "WaterShieldWall", "IShield" },
            { "FireOrbMove", "IShield" }, { "AirOrbMove", "IShield" }, { "EarthOrbMove", "IShield" }, { "WaterOrbMove", "IShield" },
            { "FireUltimateController", "IShield" }, { "AirUltimateController", "IShield" }, { "EarthUltimateController", "IShield" }, { "WaterUltimateController", "IShield" },
            { "FireHandBender", "TrackProjectile" }, { "AirHandBender", "TrackProjectile" }, { "EarthHandBender", "TrackProjectile" }, { "WaterHandBender", "TrackProjectile" },
            { "FireHandBender", "TrackShield" }, { "AirHandBender", "TrackShield" }, { "EarthHandBender", "TrackShield" }, { "WaterHandBender", "TrackShield" },
            { "FireUltimateController", "TrackZone" }, { "AirUltimateController", "TrackZone" }, { "EarthUltimateController", "TrackZone" }, { "WaterUltimateController", "TrackZone" },
            { "AirUltimateController", "Invulnerable" }
        };
        int patchedOk = 0, patchedTotal = markers.GetLength(0);
        for (int i = 0; i < patchedTotal; i++)
        {
            string p = FindScriptPath(markers[i, 0]);
            if (p != null && File.ReadAllText(p).Contains(markers[i, 1])) patchedOk++;
            else { sb.AppendLine("  MISSING patch: " + markers[i, 0] + " (" + markers[i, 1] + ")"); problems++; }
        }
        sb.AppendLine("  Script patches: " + patchedOk + "/" + patchedTotal);

        string arena = EditorPrefs.GetString(PrefKeyArena, "");
        string lobby = EditorPrefs.GetString(PrefKeyLobby, "");
        Check(sb, ref problems, !string.IsNullOrEmpty(arena) && InBuildSettings(arena), "Arena scene '" + arena + "' in Build Settings", "run step 4 in the arena scene");
        Check(sb, ref problems, !string.IsNullOrEmpty(lobby) && InBuildSettings(lobby), "Lobby scene '" + lobby + "' in Build Settings", "run step 5 in the lobby scene");

        Check(sb, ref problems, TagExists(HandTag), "Tag '" + HandTag + "' exists", "run step 4");

        List<string> maxPlayers = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".cs") || path.Contains("/Photon") || path.Contains("/Plugins/")) continue;
            foreach (string line in File.ReadAllLines(path))
            {
                if (line.Contains("MaxPlayers")) { maxPlayers.Add("    " + Path.GetFileName(path) + ": " + line.Trim()); break; }
            }
        }
        sb.AppendLine("  MaxPlayers settings found (must be 2 for the room the match uses):");
        foreach (string s in maxPlayers) sb.AppendLine(s);
        if (maxPlayers.Count == 0) sb.AppendLine("    none found - set RoomOptions.MaxPlayers = 2 when creating rooms");

        sb.AppendLine(problems == 0 ? "All good." : problems + " problem(s).");
        if (problems == 0) Debug.Log(sb.ToString()); else Debug.LogWarning(sb.ToString());
    }

    private static void Check(StringBuilder sb, ref int problems, bool ok, string what, string fix)
    {
        if (ok) { sb.AppendLine("  OK       " + what); return; }
        problems++;
        sb.AppendLine("  MISSING  " + what + "  -> " + fix);
    }

    private static bool InBuildSettings(string sceneName)
    {
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s.enabled && Path.GetFileNameWithoutExtension(s.path) == sceneName) return true;
        }
        return false;
    }

    // =====================================================================================================
    // helpers
    // =====================================================================================================

    private static string FindSceneNameContaining(string fragment)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }))
        {
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid));
            if (name.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) return name;
        }
        return null;
    }

    private static bool TagExists(string tag)
    {
        foreach (string t in UnityEditorInternal.InternalEditorUtility.tags)
        {
            if (t == tag) return true;
        }
        return false;
    }

    private static void EnsureTag(string tag)
    {
        if (TagExists(tag)) return;
        SerializedObject tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty tags = tagManager.FindProperty("tags");
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        tagManager.ApplyModifiedProperties();
    }

    private static Canvas MakeWorldCanvas(string name, Transform parent, Vector3 pos, Quaternion rot, Vector2 size, float scale, bool interactive)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 8f;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = size;
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = Vector3.one * scale;

        if (interactive)
        {
            // Same raycaster your avatar menu uses (XR Interaction Toolkit), found by name so there is no hard dependency.
            Type tracked = Type.GetType("UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster, Unity.XR.Interaction.Toolkit");
            if (tracked != null) go.AddComponent(tracked); else go.AddComponent<GraphicRaycaster>();
        }
        return canvas;
    }

    private static TMP_Text MakeText(Transform parent, string name, Vector2 anchoredPos, Vector2 size, float fontSize, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = fontSize;
        t.alignment = align;
        t.raycastTarget = false;
        t.text = name;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        return t;
    }

    private static Button MakeButton(Transform parent, string label, Vector2 anchoredPos, Vector2 size, Color color)
    {
        GameObject go = new GameObject("Button_" + label, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image img = go.AddComponent<Image>();
        img.color = color;
        Button b = go.AddComponent<Button>();
        b.targetGraphic = img;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        TMP_Text t = MakeText(go.transform, "Label", Vector2.zero, size, 28f, TextAlignmentOptions.Center);
        t.text = label;
        t.color = Color.black;
        return b;
    }

    private static PokeButton MakePokeButton(string name, Transform parent, Vector3 pos, Quaternion face, string label, int seat)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent, false);
        cube.transform.SetPositionAndRotation(pos, face);
        cube.transform.localScale = new Vector3(0.22f, 0.22f, 0.06f);

        PokeButton button = cube.AddComponent<PokeButton>();   // makes the collider a trigger + adds the kinematic rigidbody on Awake
        button.onlySeat = seat;
        button.onlyForSeat = seat;

        GameObject textObj = new GameObject("Label", typeof(RectTransform));
        textObj.transform.SetParent(cube.transform, false);
        textObj.transform.localPosition = new Vector3(0f, 0f, -0.6f);   // in front of the cube face, towards the player
        textObj.transform.localScale = new Vector3(1f / 0.22f, 1f / 0.22f, 1f / 0.06f) * 0.22f;
        TextMeshPro tmp = textObj.AddComponent<TextMeshPro>();
        tmp.text = label;
        tmp.fontSize = 1.1f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.rectTransform.sizeDelta = new Vector2(0.9f, 0.4f);
        return button;
    }
}
**/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Photon.Pun;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Put this file in any folder named "Editor". Adds a "Fighter Match" menu that does the whole setup for the
/// best-of-3 match scripts: prefabs, lobby element picker, arena scene, build settings.
/// Every step is safe to run again (it reuses what already exists). Not compiled against your project by me.
/// </summary>
public static class FighterMatchSetup
{
    const string HandTag = "PlayerHand";
    const string GenDir = "Assets/FighterMatch/Generated";
    const string SpellReplicaPath = "Assets/Resources/SpellReplica.prefab";
    const string DefaultArena = "Arena";
    const string DefaultLobby = "LobbyScene";
    const string Tag = "[FighterMatch] ";

    // =====================================================================================  MENU

    [MenuItem("Fighter Match/Run All Setup", false, 0)]
    public static void RunAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Fighter Match", "Stop Play mode first.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Fighter Match setup",
                "This will:\n- create the SpellReplica prefab and patch the NetworkedPlayer prefab\n" +
                "- set up your lobby scene (element picker + match starter)\n" +
                "- create/set up an Arena scene (copy of your GameScene)\n" +
                "- add the scenes to Build Settings\n" +
                "- offer to remove avatar colliders and patch LobbyManager\n\nScenes get saved. Continue?",
                "Run", "Cancel"))
        {
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        SetupPrefabs();

        string lobbyPath = FindLobbyScene();
        string arenaPath = EnsureArenaScene();
        string lobbyName = lobbyPath != null ? NameOf(lobbyPath) : DefaultLobby;
        string arenaName = arenaPath != null ? NameOf(arenaPath) : DefaultArena;

        if (lobbyPath != null)
        {
            EditorSceneManager.OpenScene(lobbyPath, OpenSceneMode.Single);
            SetupLobbyScene(arenaName);
            SaveActive();
        }
        else
        {
            Debug.LogWarning(Tag + "No lobby scene found (looked for LobbyScene / Lobby / *lobby*). Open it and run step 2.");
        }

        if (arenaPath != null)
        {
            EditorSceneManager.OpenScene(arenaPath, OpenSceneMode.Single);
            SetupArenaScene(lobbyName);
            SaveActive();
        }
        else
        {
            Debug.LogWarning(Tag + "No Arena or GameScene found. Open the scene that has your XR rig and run step 4.");
        }

        AddScenesToBuild();
        CleanAvatarColliders(true);
        PatchLobbyManager(true);
        AssetDatabase.SaveAssets();
        Debug.Log(Tag + "Run All finished. Read the warnings above, if any.");
    }

    [MenuItem("Fighter Match/1. Setup Prefabs (SpellReplica + NetworkedPlayer)", false, 20)]
    public static void SetupPrefabsMenu() { SetupPrefabs(); }

    [MenuItem("Fighter Match/2. Setup Lobby (open scene)", false, 21)]
    public static void SetupLobbyMenu()
    {
        string arena = FindArenaScene();
        SetupLobbyScene(arena != null ? NameOf(arena) : DefaultArena);
    }

    [MenuItem("Fighter Match/3. Create Arena Scene (copy of GameScene) + Setup", false, 22)]
    public static void CreateArenaMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string arenaPath = EnsureArenaScene();
        if (arenaPath == null)
        {
            EditorUtility.DisplayDialog("Fighter Match", "Could not find a GameScene to copy. Open the scene that has your XR rig and use step 4 instead.", "OK");
            return;
        }
        string lobby = FindLobbyScene();
        EditorSceneManager.OpenScene(arenaPath, OpenSceneMode.Single);
        SetupArenaScene(lobby != null ? NameOf(lobby) : DefaultLobby);
        SaveActive();
    }

    [MenuItem("Fighter Match/4. Setup Arena (open scene)", false, 23)]
    public static void SetupArenaMenu()
    {
        string lobby = FindLobbyScene();
        SetupArenaScene(lobby != null ? NameOf(lobby) : DefaultLobby);
    }

    [MenuItem("Fighter Match/5. Add Scenes To Build Settings", false, 24)]
    public static void AddScenesMenu() { AddScenesToBuild(); }

    [MenuItem("Fighter Match/6. Remove Colliders From Avatar Prefabs", false, 25)]
    public static void CleanCollidersMenu() { CleanAvatarColliders(true); }

    [MenuItem("Fighter Match/7. Patch LobbyManager (stop loading GameScene on join)", false, 26)]
    public static void PatchLobbyMenu() { PatchLobbyManager(true); }

    // =====================================================================================  PREFABS

    static void SetupPrefabs()
    {
        EnsureFolder("Assets/Resources");

        // ---- SpellReplica
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SpellReplicaPath) == null)
        {
            GameObject go = new GameObject("SpellReplica");
            PhotonView pv = go.AddComponent<PhotonView>();
            NetSpellReplica rep = go.AddComponent<NetSpellReplica>();
            pv.Synchronization = ViewSynchronization.Unreliable;
            pv.ObservedComponents = new List<Component> { rep };
            PrefabUtility.SaveAsPrefabAsset(go, SpellReplicaPath);
            Object.DestroyImmediate(go);
            Debug.Log(Tag + "Created " + SpellReplicaPath);
        }
        else
        {
            Debug.Log(Tag + "SpellReplica prefab already exists, left as is.");
        }

        // ---- NetworkedPlayer
        string path = FindPrefab("NetworkedPlayer");
        if (path == null)
        {
            Debug.LogError(Tag + "No prefab named NetworkedPlayer found. Put PlayerHealth + RemotePlayerHitbox on your networked avatar prefab by hand.");
            return;
        }
        if (!path.Contains("/Resources/"))
        {
            Debug.LogWarning(Tag + "NetworkedPlayer is not inside a Resources folder (" + path + "). PhotonNetwork.Instantiate needs that.");
        }

        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            NetworkedAvatar net = root.GetComponentInChildren<NetworkedAvatar>(true);
            PhotonView pv = root.GetComponentInChildren<PhotonView>(true);
            GameObject host = pv != null ? pv.gameObject : root;

            PlayerHealth health = host.GetComponent<PlayerHealth>();
            if (health == null) health = host.AddComponent<PlayerHealth>();

            RemotePlayerHitbox hitbox = host.GetComponent<RemotePlayerHitbox>();
            if (hitbox == null) hitbox = host.AddComponent<RemotePlayerHitbox>();
            if (net != null) SetObj(hitbox, "head", net.head, false);   // newer versions read it from NetworkedAvatar

            if (pv != null)
            {
                if (pv.ObservedComponents == null) pv.ObservedComponents = new List<Component>();
                if (!pv.ObservedComponents.Contains(health)) pv.ObservedComponents.Add(health);
            }
            else
            {
                Debug.LogWarning(Tag + "NetworkedPlayer has no PhotonView?");
            }

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log(Tag + "Patched " + path + " (PlayerHealth, RemotePlayerHitbox, observed components).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static List<string> AvatarPrefabPaths()
    {
        List<string> list = new List<string>();
        string np = FindPrefab("NetworkedPlayer");
        if (np != null) list.Add(np);

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.StartsWith("Packages/") || list.Contains(p)) continue;
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go != null && go.GetComponent<AvatarVariant>() != null) list.Add(p);
        }
        return list;
    }

    static void CleanAvatarColliders(bool ask)
    {
        List<string> paths = AvatarPrefabPaths();
        Dictionary<string, int> counts = new Dictionary<string, int>();
        foreach (string p in paths)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            int n = go != null ? go.GetComponentsInChildren<Collider>(true).Length : 0;
            if (n > 0) counts[p] = n;
        }

        if (counts.Count == 0)
        {
            Debug.Log(Tag + "No colliders on the NetworkedPlayer / avatar variant prefabs. Good.");
            return;
        }

        string list = string.Join("\n", counts.Select(kv => "- " + NameOf(kv.Key) + ": " + kv.Value));
        if (ask && !EditorUtility.DisplayDialog("Remove avatar colliders?",
                "The spell scripts destroy themselves on any solid collider, including your own avatar's. " +
                "These prefabs have colliders:\n\n" + list + "\n\nRemove them?", "Remove", "Keep"))
        {
            return;
        }

        foreach (string p in counts.Keys)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(p);
            try
            {
                int failed = 0;
                foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
                {
                    try { Object.DestroyImmediate(c, true); }
                    catch { failed++; }
                }
                int left = root.GetComponentsInChildren<Collider>(true).Length;
                PrefabUtility.SaveAsPrefabAsset(root, p);
                if (left > 0 || failed > 0)
                {
                    Debug.LogWarning(Tag + left + " collider(s) in " + p + " could not be removed (probably part of a nested prefab). Remove them in that prefab.");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
        Debug.Log(Tag + "Removed avatar colliders.");
    }

    // =====================================================================================  LOBBY

    static void SetupLobbyScene(string arenaSceneName)
    {
        LocalRigReferences rig = FindOrWireRig();
        if (rig == null)
        {
            Debug.LogError(Tag + "No XR rig found in the open scene, so I don't know where to put the element buttons. Is this the lobby scene?");
            return;
        }

        EnsureTag(HandTag);
        EnsureHandColliders(rig);

        GameObject root = GetOrCreateRoot("FighterMatch_Lobby");
        LobbyElementPicker picker = GetOrAdd<LobbyElementPicker>(root);
        LobbyMatchStarter starter = GetOrAdd<LobbyMatchStarter>(root);
        starter.autoStartWhenReady = true;
        SetStr(starter, "arenaSceneName", arenaSceneName);
        if (picker.onElementChanged == null) picker.onElementChanged = new LobbyElementPicker.ElementEvent();

        // existing lobby: rooms for exactly two players, no immediate scene load
        LobbyManager lm = Object.FindAnyObjectByType<LobbyManager>();
        if (lm != null)
        {
            SetInt(lm, "maxPlayers", 2);
            SetStr(lm, "gameSceneName", arenaSceneName);
        }
        else
        {
            Debug.LogWarning(Tag + "No LobbyManager in this scene. Rooms must be created with MaxPlayers = 2.");
        }

        // element buttons: a row of poke buttons in front of and to the left of the player
        Transform panel = root.transform.Find("ElementPickerPanel");
        if (panel == null)
        {
            Transform r = rig.transform;
            GameObject p = new GameObject("ElementPickerPanel");
            p.transform.SetParent(root.transform, false);
            p.transform.position = r.position + r.forward * 1.2f - r.right * 1.0f + Vector3.up * 1.3f;
            p.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(r.forward, Vector3.up).normalized, Vector3.up);
            panel = p.transform;
        }

        Text(panel, "Title", "PICK YOUR ELEMENT", new Vector3(0f, 0.32f, 0f), 3.2f, TextAlignmentOptions.Center, new Vector2(1.4f, 0.2f));
        TextMeshPro selected = Text(panel, "SelectedLabel", "Selected: -", new Vector3(0f, -0.26f, 0f), 2.6f, TextAlignmentOptions.Center, new Vector2(1.4f, 0.2f));

        var defs = new List<(ElementType element, string label, Color color, UnityAction pick)>
        {
            (ElementType.Fire,  "FIRE",  new Color(1.00f, 0.35f, 0.10f), picker.PickFire),
            (ElementType.Water, "WATER", new Color(0.15f, 0.60f, 1.00f), picker.PickWater),
            (ElementType.Earth, "EARTH", new Color(0.45f, 0.72f, 0.28f), picker.PickEarth),
            (ElementType.Air,   "AIR",   new Color(0.80f, 0.90f, 0.95f), picker.PickAir),
        };

        List<Transform> buttonTransforms = new List<Transform>();
        for (int i = 0; i < defs.Count; i++)
        {
            Vector3 local = new Vector3(-0.45f + i * 0.30f, 0f, 0f);
            PokeButton pb = MakeButton(panel, "Pick_" + defs[i].element, defs[i].label,
                panel.TransformPoint(local), panel.rotation, new Vector3(0.25f, 0.25f, 0.04f), defs[i].color, 2.4f, -1);
            ClearEvent(pb.onPressed);
            UnityEventTools.AddPersistentListener(pb.onPressed, defs[i].pick);
            EditorUtility.SetDirty(pb);
            buttonTransforms.Add(pb.transform);
        }

        ElementButtonHighlight highlight = GetOrAdd<ElementButtonHighlight>(panel.gameObject);
        highlight.label = selected;
        highlight.elements = defs.Select(d => d.element).ToArray();
        highlight.buttons = buttonTransforms.ToArray();
        ClearEvent(picker.onElementChanged);
        UnityEventTools.AddPersistentListener(picker.onElementChanged, new UnityAction<ElementType>(highlight.Show));

        EditorUtility.SetDirty(picker);
        EditorUtility.SetDirty(starter);
        EditorUtility.SetDirty(highlight);
        MarkDirty();
        Debug.Log(Tag + "Lobby set up. Move 'FighterMatch_Lobby/ElementPickerPanel' wherever it fits your lobby. The match starts when 2 players have picked.");
    }

    // =====================================================================================  ARENA

    static void SetupArenaScene(string lobbySceneName)
    {
        LocalRigReferences rig = FindOrWireRig();
        if (rig == null)
        {
            Debug.LogError(Tag + "No XR rig found in the open scene (looked for LocalRigReferences, XROrigin, XRRig, OVRCameraRig). " +
                           "The arena scene needs the XR rig that holds the benders. If your rig lives in another scene or is created at runtime " +
                           "(DontDestroyOnLoad), copy it into this scene and run this step again.");
            return;
        }

        Transform head = rig.head != null ? rig.head : (Camera.main != null ? Camera.main.transform : null);
        if (head == null)
        {
            Debug.LogError(Tag + "LocalRigReferences has no head and there is no Main Camera.");
            return;
        }

        EnsureTag(HandTag);
        EnsureHandColliders(rig);

        // the old GameSceneManager would spawn a second avatar
        Vector3[] oldSpawnPos = null;
        Quaternion[] oldSpawnRot = null;
        GameSceneManager gsm = Object.FindAnyObjectByType<GameSceneManager>();
        if (gsm != null)
        {
            SerializedObject gso = new SerializedObject(gsm);
            SerializedProperty sp = gso.FindProperty("spawnPoints");
            if (sp != null && sp.isArray && sp.arraySize >= 2)
            {
                oldSpawnPos = new Vector3[2];
                oldSpawnRot = new Quaternion[2];
                for (int i = 0; i < 2; i++)
                {
                    Transform t = sp.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                    if (t == null) { oldSpawnPos = null; break; }
                    oldSpawnPos[i] = t.position;
                    oldSpawnRot[i] = t.rotation;
                }
            }
            gsm.enabled = false;
            EditorUtility.SetDirty(gsm);
            Debug.Log(Tag + "Disabled GameSceneManager (ArenaSpawner spawns the avatar now). Its shared-props spawner is no longer called.");
        }

        GameObject root = GetOrCreateRoot("FighterMatch_Arena");

        // ---- spawn points, facing each other
        float floorY = rig.transform.position.y;
        Transform[] seats = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            string n = "Seat" + i + "_Spawn";
            Transform t = root.transform.Find(n);
            if (t == null)
            {
                GameObject s = new GameObject(n);
                s.transform.SetParent(root.transform, false);
                if (oldSpawnPos != null) s.transform.SetPositionAndRotation(oldSpawnPos[i], oldSpawnRot[i]);
                else s.transform.SetPositionAndRotation(new Vector3(0f, floorY, i == 0 ? -3f : 3f), Quaternion.Euler(0f, i == 0 ? 0f : 180f, 0f));
                t = s.transform;
            }
            seats[i] = t;
        }

        // ---- spawner
        ArenaSpawner spawner = GetOrAdd<ArenaSpawner>(root);
        SetStr(spawner, "avatarPrefabName", "NetworkedPlayer");
        SetObjArray(spawner, "spawnPoints", seats);
        SetObj(spawner, "localRig", rig.transform);
        SetObj(spawner, "rigCharacterController", rig.GetComponentInChildren<CharacterController>(true), false);

        // ---- local benders
        CheckBenders(rig.transform);
        LocalBendingLoadout loadout = GetOrAdd<LocalBendingLoadout>(rig.gameObject);
        SetObj(loadout, "rigRoot", rig.transform, false);
        AssignWaterUltimates(loadout, rig.transform);

        // ---- match manager (needs a PhotonView for the death RPC)
        MatchManager mm = GetOrAdd<MatchManager>(root);
        PhotonView mmView = mm.GetComponent<PhotonView>();
        if (mmView != null) mmView.Synchronization = ViewSynchronization.Off;
        SetObj(mm, "spawner", spawner);
        SetObj(mm, "loadout", loadout);
        SetStr(mm, "lobbySceneName", lobbySceneName);

        // ---- Ready buttons, one in front of each seat; only that seat can press its own
        for (int i = 0; i < 2; i++)
        {
            Transform sp = seats[i];
            Vector3 pos = sp.position + sp.forward * 0.65f + Vector3.up * 1.15f;
            PokeButton ready = MakeButton(root.transform, "ReadyButton_Seat" + i, "READY", pos, sp.rotation,
                new Vector3(0.32f, 0.16f, 0.04f), new Color(0.15f, 0.7f, 0.25f), 2.4f, i);
            ClearEvent(ready.onPressed);
            UnityEventTools.AddPersistentListener(ready.onPressed, mm.ToggleLocalReady);
            EditorUtility.SetDirty(ready);
        }

        // ---- head-locked HUD
        Transform hudT = head.Find("MatchHUD");
        if (hudT == null)
        {
            GameObject h = new GameObject("MatchHUD");
            h.transform.SetParent(head, false);
            h.transform.localPosition = new Vector3(0f, 0f, 1.6f);
            hudT = h.transform;
        }
        MatchHUD hud = GetOrAdd<MatchHUD>(hudT.gameObject);
        SetObj(hud, "statusText", Text(hudT, "Status", "", new Vector3(0f, 0.15f, 0f), 8f, TextAlignmentOptions.Center, new Vector2(3f, 1f)));
        SetObj(hud, "scoreText", Text(hudT, "Score", "", new Vector3(0f, 0.55f, 0f), 4f, TextAlignmentOptions.Center, new Vector2(3f, 0.3f)));
        SetObj(hud, "myHealthText", Text(hudT, "MyHealth", "", new Vector3(-0.75f, -0.55f, 0f), 3f, TextAlignmentOptions.Left, new Vector2(1.2f, 0.25f)));
        SetObj(hud, "opponentHealthText", Text(hudT, "OpponentHealth", "", new Vector3(0.75f, -0.55f, 0f), 3f, TextAlignmentOptions.Right, new Vector2(1.2f, 0.25f)));

        // ---- summary panel (head-locked too, so both players see it; hidden until the Summary phase)
        Transform sumT = head.Find("SummaryPanel");
        if (sumT == null)
        {
            GameObject s = new GameObject("SummaryPanel");
            s.transform.SetParent(head, false);
            s.transform.localPosition = new Vector3(0f, 0.05f, 1.5f);
            sumT = s.transform;
        }
        Transform panelRoot = sumT.Find("Root");
        if (panelRoot == null)
        {
            GameObject pr = new GameObject("Root");
            pr.transform.SetParent(sumT, false);
            panelRoot = pr.transform;

            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.transform.SetParent(panelRoot, false);
            plate.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            plate.transform.localScale = new Vector3(2.3f, 1.4f, 0.01f);
            plate.GetComponent<Renderer>().sharedMaterial = Mat("SummaryPlate", new Color(0.04f, 0.06f, 0.1f));
        }
        SummaryPanel summary = GetOrAdd<SummaryPanel>(sumT.gameObject);
        SetObj(summary, "root", panelRoot.gameObject);
        SetObj(summary, "titleText", Text(panelRoot, "Title", "", new Vector3(0f, 0.55f, 0f), 6f, TextAlignmentOptions.Center, new Vector2(2.2f, 0.3f)));
        SetObj(summary, "scoreText", Text(panelRoot, "Score", "", new Vector3(0f, 0.35f, 0f), 4.5f, TextAlignmentOptions.Center, new Vector2(2.2f, 0.25f)));
        SetObj(summary, "roundsText", Text(panelRoot, "Rounds", "", new Vector3(0f, 0.08f, 0f), 3f, TextAlignmentOptions.Center, new Vector2(2.2f, 0.4f)));
        SetObj(summary, "statsText", Text(panelRoot, "Stats", "", new Vector3(0f, -0.28f, 0f), 2.8f, TextAlignmentOptions.Center, new Vector2(2.2f, 0.3f)));

        PokeButton back = MakeButton(panelRoot, "BackToLobbyButton", "BACK TO LOBBY",
            panelRoot.TransformPoint(new Vector3(0f, -0.5f, -0.95f)), panelRoot.rotation,
            new Vector3(0.45f, 0.16f, 0.04f), new Color(0.75f, 0.2f, 0.15f), 2.2f, -1);
        ClearEvent(back.onPressed);
        UnityEventTools.AddPersistentListener(back.onPressed, mm.ReturnToLobby);
        EditorUtility.SetDirty(back);

        EditorUtility.SetDirty(spawner);
        EditorUtility.SetDirty(loadout);
        EditorUtility.SetDirty(mm);
        EditorUtility.SetDirty(hud);
        EditorUtility.SetDirty(summary);
        MarkDirty();
        Debug.Log(Tag + "Arena set up. Check the two Seat spawns face each other on the floor, then test with two builds/editors.");
    }

    // Returns the scene's LocalRigReferences. If there is none, finds the XR rig (by common type names) and adds it.
    static LocalRigReferences FindOrWireRig()
    {
        LocalRigReferences existing = Object.FindAnyObjectByType<LocalRigReferences>();
        if (existing != null) return existing;

        Transform origin = null;
        foreach (string typeName in new[] { "XROrigin", "XRRig", "OVRCameraRig" })
        {
            Type t = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => SafeTypes(a))
                .FirstOrDefault(x => x.Name == typeName && typeof(Component).IsAssignableFrom(x));
            if (t == null) continue;

            Object[] found = Object.FindObjectsByType(t, FindObjectsSortMode.None);
            if (found.Length > 0)
            {
                origin = ((Component)found[0]).transform;
                break;
            }
        }
        if (origin == null) return null;

        Camera cam = origin.GetComponentInChildren<Camera>(true);
        if (cam == null) cam = Camera.main;
        if (cam == null) return null;

        LocalRigReferences rig = origin.gameObject.AddComponent<LocalRigReferences>();
        rig.head = cam.transform;
        rig.leftHand = FindHand(origin, "left");
        rig.rightHand = FindHand(origin, "right");
        EditorUtility.SetDirty(rig);
        MarkDirty();

        Debug.Log(Tag + "Added LocalRigReferences to '" + origin.name + "'. head='" + rig.head.name + "', left hand='" +
                  (rig.leftHand != null ? rig.leftHand.name : "NONE") + "', right hand='" +
                  (rig.rightHand != null ? rig.rightHand.name : "NONE") + "'. Check these on the component; fix them by hand if wrong.");
        return rig;
    }

    // Best guess for a hand/controller transform under the rig: name contains the side plus "hand" or "controller".
    static Transform FindHand(Transform root, string side)
    {
        Transform best = null;
        int bestScore = 0;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLowerInvariant();
            if (!n.Contains(side)) continue;

            int score = 0;
            if (n.Contains("controller")) score += 2;
            if (n.Contains("hand")) score += 2;
            if (n.Contains("anchor")) score += 1;
            if (n.Contains("model") || n.Contains("visual") || n.Contains("interactor") || n.Contains("ray") ||
                n.Contains("poke") || n.Contains("grab") || n.Contains("teleport")) score -= 3;
            if (score > bestScore) { bestScore = score; best = t; }
        }
        return best;
    }

    static void CheckBenders(Transform rig)
    {
        int inside = 0, outside = 0;
        Count<FireHandBender>(rig, ref inside, ref outside);
        Count<AirHandBender>(rig, ref inside, ref outside);
        Count<EarthHandBender>(rig, ref inside, ref outside);
        Count<WaterHandBender>(rig, ref inside, ref outside);

        if (inside == 0)
        {
            Debug.LogError(Tag + "No hand benders under the local rig. They must live on the local rig (not the avatar prefab). Wire them with your Bending menu first.");
        }
        else if (outside > 0)
        {
            Debug.LogWarning(Tag + outside + " hand bender(s) are NOT under the local rig; LocalBendingLoadout will not control them.");
        }
    }

    static void Count<T>(Transform rig, ref int inside, ref int outside) where T : Component
    {
        foreach (T c in Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c.transform.IsChildOf(rig)) inside++; else outside++;
        }
    }

    static void AssignWaterUltimates(LocalBendingLoadout loadout, Transform rig)
    {
        SerializedObject so = new SerializedObject(loadout);
        SerializedProperty p = so.FindProperty("waterUltimates");
        if (p == null || p.arraySize > 0) return;

        Type type = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => SafeTypes(a))
            .FirstOrDefault(t => typeof(MonoBehaviour).IsAssignableFrom(t) && t.Name.StartsWith("WaterUltimate") && t.Name.EndsWith("Controller"));
        if (type == null)
        {
            Debug.LogWarning(Tag + "No WaterUltimate...Controller class found. Assign LocalBendingLoadout.waterUltimates by hand.");
            return;
        }

        MonoBehaviour[] found = rig.GetComponentsInChildren(type, true).OfType<MonoBehaviour>().ToArray();
        if (found.Length == 0)
        {
            Debug.LogWarning(Tag + type.Name + " exists but none is under the rig. Assign LocalBendingLoadout.waterUltimates by hand.");
            return;
        }
        SetObjArray(loadout, "waterUltimates", found);
    }

    static IEnumerable<Type> SafeTypes(Assembly a)
    {
        try { return a.GetTypes(); }
        catch { return Type.EmptyTypes; }
    }

    // =====================================================================================  SCENES / BUILD / LOBBYMANAGER

    static string[] AllScenes()
    {
        return AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }).Select(g => AssetDatabase.GUIDToAssetPath(g)).ToArray();
    }

    static string FindScene(string[] exactNames, string contains)
    {
        string[] all = AllScenes();
        foreach (string n in exactNames)
        {
            string hit = all.FirstOrDefault(p => NameOf(p) == n);
            if (hit != null) return hit;
        }
        return all.FirstOrDefault(p => NameOf(p).IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    static string FindLobbyScene() { return FindScene(new[] { "LobbyScene", "Lobby" }, "lobby"); }
    static string FindArenaScene() { return FindScene(new[] { "Arena" }, "arena"); }
    static string FindGameScene() { return FindScene(new[] { "GameScene", "Game" }, "game"); }

    static string EnsureArenaScene()
    {
        string existing = FindArenaScene();
        if (existing != null) return existing;

        string game = FindGameScene();
        if (game == null) return null;

        string dest = Path.GetDirectoryName(game).Replace('\\', '/') + "/" + DefaultArena + ".unity";
        if (!AssetDatabase.CopyAsset(game, dest))
        {
            Debug.LogError(Tag + "Could not copy " + game + " to " + dest);
            return null;
        }
        AssetDatabase.Refresh();
        Debug.Log(Tag + "Created " + dest + " as a copy of " + game);
        return dest;
    }

    static void AddScenesToBuild()
    {
        List<EditorBuildSettingsScene> list = EditorBuildSettings.scenes.ToList();
        foreach (string p in new[] { FindLobbyScene(), FindGameScene(), FindArenaScene() })
        {
            if (string.IsNullOrEmpty(p) || list.Any(s => s.path == p)) continue;
            list.Add(new EditorBuildSettingsScene(p, true));
            Debug.Log(Tag + "Added to Build Settings: " + p);
        }
        EditorBuildSettings.scenes = list.ToArray();
    }

    static void PatchLobbyManager(bool ask)
    {
        string path = AssetDatabase.FindAssets("LobbyManager t:MonoScript")
            .Select(g => AssetDatabase.GUIDToAssetPath(g)).FirstOrDefault(p => NameOf(p) == "LobbyManager");
        if (path == null)
        {
            Debug.LogWarning(Tag + "LobbyManager.cs not found.");
            return;
        }

        const string target = "if (PhotonNetwork.IsMasterClient) PhotonNetwork.LoadLevel(gameSceneName);";
        string text = File.ReadAllText(path);
        if (text.Contains("[FighterMatch]"))
        {
            Debug.Log(Tag + "LobbyManager already patched.");
            return;
        }
        if (!text.Contains(target))
        {
            Debug.LogWarning(Tag + "Could not find the LoadLevel line in LobbyManager.OnJoinedRoom. Delete that line by hand: LobbyMatchStarter loads the arena now.");
            return;
        }

        if (ask && !EditorUtility.DisplayDialog("Patch LobbyManager?",
                "LobbyManager.OnJoinedRoom loads the game scene as soon as the host creates a room, before anyone has picked an element. " +
                "I can comment out that one line (a backup is saved next to the file). LobbyMatchStarter loads the arena instead.\n\nPatch it?",
                "Patch", "Skip"))
        {
            return;
        }

        File.Copy(path, path + ".orig~", true);
        File.WriteAllText(path, text.Replace(target, "// [FighterMatch] disabled, LobbyMatchStarter loads the arena: " + target));
        AssetDatabase.ImportAsset(path);
        Debug.Log(Tag + "Patched " + path + " (backup: " + path + ".orig~). Unity will recompile.");
    }

    // =====================================================================================  HELPERS

    static PokeButton MakeButton(Transform parent, string name, string label, Vector3 worldPos, Quaternion worldRot,
                                 Vector3 size, Color color, float fontSize, int seat)
    {
        Transform existing = parent.Find(name);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, worldRot);

            BoxCollider box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(size.x, size.y, Mathf.Max(size.z, 0.12f));

            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            Object.DestroyImmediate(plate.GetComponent<Collider>());
            plate.transform.SetParent(go.transform, false);
            plate.transform.localScale = size;
            plate.GetComponent<Renderer>().sharedMaterial = Mat("Btn_" + name, color);

            Text(go.transform, "Label", label, new Vector3(0f, 0f, -size.z * 0.5f - 0.003f), fontSize,
                 TextAlignmentOptions.Center, new Vector2(size.x * 3f, size.y));
        }

        PokeButton pb = GetOrAdd<PokeButton>(go);
        pb.onlyForSeat = seat;
        if (pb.onPressed == null) pb.onPressed = new UnityEvent();
        return pb;
    }

    // 3D TextMeshPro (no canvas). Reads correctly when you look along the parent's +Z.
    static TextMeshPro Text(Transform parent, string name, string text, Vector3 localPos, float fontSize,
                            TextAlignmentOptions align, Vector2 box)
    {
        Transform t = parent.Find(name);
        TextMeshPro tmp;
        if (t == null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.color = Color.white;
            tmp.rectTransform.sizeDelta = box;
        }
        else
        {
            tmp = t.GetComponent<TextMeshPro>();
        }
        return tmp;
    }

    static Material Mat(string name, Color color)
    {
        EnsureFolder(GenDir);
        string path = GenDir + "/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Unlit/Color");
            if (s == null) s = Shader.Find("Standard");
            m = new Material(s);
            AssetDatabase.CreateAsset(m, path);
        }
        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void EnsureHandColliders(LocalRigReferences rig)
    {
        foreach (Transform hand in new[] { rig.leftHand, rig.rightHand })
        {
            if (hand == null) continue;
            if (hand.GetComponentsInChildren<Collider>(true).Any(c => c.gameObject.tag == HandTag)) continue;

            GameObject go = new GameObject("PokeHandTrigger");
            go.transform.SetParent(hand, false);
            try { go.tag = HandTag; }
            catch { Debug.LogWarning(Tag + "Could not set the PlayerHand tag. Add the tag in Project Settings > Tags and set it on " + hand.name + "/PokeHandTrigger."); }
            SphereCollider sc = go.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.05f;
        }
    }

    static void EnsureTag(string tag)
    {
        if (UnityEditorInternal.InternalEditorUtility.tags.Contains(tag)) return;

        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) return;

        SerializedObject so = new SerializedObject(assets[0]);
        SerializedProperty tags = so.FindProperty("tags");
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        Debug.Log(Tag + "Added tag '" + tag + "'.");
    }

    static GameObject GetOrCreateRoot(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go == null) go = new GameObject(name);
        return go;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        if (c == null) c = go.AddComponent<T>();
        return c;
    }

    static void ClearEvent(UnityEventBase e)
    {
        if (e == null) return;
        for (int i = e.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            UnityEventTools.RemovePersistentListener(e, i);
        }
    }

    // Field access goes through SerializedObject so a renamed/removed field only logs a warning.
    static bool SetObj(Object target, string field, Object value, bool warn = true)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null)
        {
            if (warn) Debug.LogWarning(Tag + target.GetType().Name + " has no field '" + field + "'. Assign it by hand.");
            return false;
        }
        p.objectReferenceValue = value;
        so.ApplyModifiedProperties();
        return true;
    }

    static void SetStr(Object target, string field, string value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogWarning(Tag + target.GetType().Name + " has no field '" + field + "'. Set it by hand."); return; }
        p.stringValue = value;
        so.ApplyModifiedProperties();
    }

    static void SetInt(Object target, string field, int value)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogWarning(Tag + target.GetType().Name + " has no field '" + field + "'. Set it by hand."); return; }
        p.intValue = value;
        so.ApplyModifiedProperties();
    }

    static void SetObjArray(Object target, string field, Object[] values)
    {
        SerializedObject so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null || !p.isArray) { Debug.LogWarning(Tag + target.GetType().Name + " has no array '" + field + "'. Assign it by hand."); return; }
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
        so.ApplyModifiedProperties();
    }

    static string FindPrefab(string name)
    {
        foreach (string guid in AssetDatabase.FindAssets(name + " t:Prefab"))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (NameOf(p) == name) return p;
        }
        return null;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static string NameOf(string path) { return Path.GetFileNameWithoutExtension(path); }

    static void MarkDirty() { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }

    static void SaveActive() { EditorSceneManager.SaveScene(SceneManager.GetActiveScene()); }
}
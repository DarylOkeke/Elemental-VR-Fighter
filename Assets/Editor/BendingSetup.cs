// Menu:  Bending > 1. Build Everything   (prefabs + LobbyScene + GameScene + Build Settings)
// Builds placeholder-art versions of everything so the whole multiplayer loop works; swap the art in later.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static BendingEditorUtil;

public static class BendingSetup
{
    public const string ResDir = "Assets/Resources";                      // PhotonNetwork.Instantiate looks here
    public const string GenDir = "Assets/BendingMultiplayer/Prefabs";
    public const string LobbyScenePath = "Assets/Scenes/LobbyScene.unity";
    public const string GameScenePath = "Assets/Scenes/GameScene.unity";

    static readonly string[] SliderLabels =
    {
        "Height", "Body Width", "Head Size", "Hand Size", "Skin Hue", "Skin Brightness", "Hair Hue",
        "Clothes Hue", "Clothes Brightness", "Hat Size", "Hat Height", "Glasses Size", "Eye Size"
    };

    // ======================================================================= menu
    [MenuItem("Bending/1. Build Everything (prefabs + both scenes)")]
    static void BuildAll()
    {
        if (!EditorUtility.DisplayDialog("Build everything",
            "Creates prefabs in Assets/Resources and Assets/BendingMultiplayer, and creates/OVERWRITES\n" +
            LobbyScenePath + " and " + GameScenePath + ".\n\nContinue?", "Build", "Cancel")) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Warnings.Clear();
        BuildPrefabs();
        BuildLobbyScene();
        BuildGameScene();
        SetBuildSettings();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Report("Bending setup finished",
            "Built prefabs, LobbyScene and GameScene, and added them to Build Settings.\n\n" +
            "Next: open GameScene and press Play to test offline, then use Bending > Avatars > Register Selected Avatar Models.");
    }

    [MenuItem("Bending/2. Rebuild Prefabs Only")]
    static void BuildPrefabsMenu()
    {
        Warnings.Clear();
        BuildPrefabs();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Report("Prefabs rebuilt", "Prefabs written to Assets/Resources and Assets/BendingMultiplayer/Prefabs.");
    }

    [MenuItem("Bending/3. Wire Selected XR Rig (adds LocalRigReferences)")]
    static void WireSelectedMenu()
    {
        Warnings.Clear();
        var go = Selection.activeGameObject;
        if (go == null) { EditorUtility.DisplayDialog("Wire XR rig", "Select your XR Origin in the Hierarchy first.", "OK"); return; }
        WireRig(go);
        Report("XR rig wired", "LocalRigReferences added to '" + go.name + "'. Check head / left hand / right hand in the Inspector.");
    }

    // ======================================================================= prefabs
    static void BuildPrefabs()
    {
        BuildPlayerPrefab();
        BuildGrabbable("Rock", PrimitiveType.Cube, new Vector3(0.14f, 0.1f, 0.12f), new Color(0.45f, 0.4f, 0.35f));
        BuildGrabbable("WaterOrb", PrimitiveType.Sphere, Vector3.one * 0.12f, new Color(0.2f, 0.5f, 1f));
        BuildGrabbable("Torch", PrimitiveType.Cylinder, new Vector3(0.05f, 0.15f, 0.05f), new Color(1f, 0.45f, 0.1f));
        BuildGrabbable("Feather", PrimitiveType.Capsule, new Vector3(0.04f, 0.12f, 0.04f), new Color(0.9f, 0.95f, 1f));
        BuildFireball();
        BuildWall();
        BuildRoomRow();
    }

    static void BuildPlayerPrefab()
    {
        var root = new GameObject("NetworkedPlayer");
        var pv = Add(root, "Photon.Pun.PhotonView");
        var net = Add(root, "NetworkedAvatar");
        var stats = Add(root, "PlayerStats");
        Add(root, "RoleAbilities");

        var skin = MakeMaterial("PlayerSkin", new Color(0.9f, 0.75f, 0.6f));
        var head = Prim(PrimitiveType.Sphere, "Head", root.transform, new Vector3(0, 1.6f, 0), Vector3.one * 0.25f, skin);
        var headCol = head.GetComponent<SphereCollider>();
        if (headCol) headCol.isTrigger = true;                     // fireballs hit this
        var left = Prim(PrimitiveType.Cube, "LeftHand", root.transform, new Vector3(-0.3f, 1.2f, 0.3f), Vector3.one * 0.1f, skin, false);
        var right = Prim(PrimitiveType.Cube, "RightHand", root.transform, new Vector3(0.3f, 1.2f, 0.3f), Vector3.one * 0.1f, skin, false);
        var modelRoot = new GameObject("ModelRoot");
        modelRoot.transform.SetParent(root.transform, false);

        SetRef(net, "head", head.transform);
        SetRef(net, "leftHand", left.transform);
        SetRef(net, "rightHand", right.transform);

        var app = Add(root, "AvatarAppearance");
        SetRef(app, "modelRoot", modelRoot.transform);

        // voice: 3D AudioSource + Speaker on the head, PhotonVoiceView on the root
        var src = head.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 1f;
        var speaker = Add(head, "Photon.Voice.Unity.Speaker");
        Add(root, "Photon.Voice.PUN.PhotonVoiceView");
        var vs = Add(root, "VoiceSetup");
        var icon = Prim(PrimitiveType.Sphere, "TalkingIcon", head.transform, new Vector3(0, 1.4f, 0), Vector3.one * 0.35f,
                        MakeMaterial("TalkingIcon", new Color(0.2f, 1f, 0.3f)), false);
        icon.SetActive(false);
        SetRef(vs, "speaker", speaker);
        SetRef(vs, "talkingIcon", icon);

        SetObserved(pv, net, stats);
        SavePrefab(root, ResDir + "/NetworkedPlayer.prefab");
    }

    static void BuildGrabbable(string name, PrimitiveType type, Vector3 scale, Color color)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = MakeMaterial(name, color);
        var rb = g.AddComponent<Rigidbody>();
        rb.mass = 1f;
        Add(g, "XRGrabInteractable");
        var pv = Add(g, "Photon.Pun.PhotonView");
        var tv = Add(g, "Photon.Pun.PhotonTransformView");
        var ng = Add(g, "NetworkedGrabbable");
        SetRef(ng, "transformSync", tv);
        SetObserved(pv, tv, ng);
        SavePrefab(g, $"{ResDir}/{name}.prefab");
    }

    static void BuildFireball()
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        g.name = "Fireball";
        g.transform.localScale = Vector3.one * 0.15f;
        g.GetComponent<Renderer>().sharedMaterial = MakeMaterial("Fireball", new Color(1f, 0.4f, 0.05f));
        g.GetComponent<SphereCollider>().isTrigger = true;
        var rb = g.AddComponent<Rigidbody>();
        rb.isKinematic = true; rb.useGravity = false;
        var pv = Add(g, "Photon.Pun.PhotonView");
        var tv = Add(g, "Photon.Pun.PhotonTransformView");
        Add(g, "NetworkedProjectile");
        SetObserved(pv, tv);
        SavePrefab(g, ResDir + "/Fireball.prefab");
    }

    static void BuildWall()
    {
        var root = new GameObject("EarthWall");
        Prim(PrimitiveType.Cube, "Mesh", root.transform, new Vector3(0, 0.75f, 0), new Vector3(2f, 1.5f, 0.3f),
             MakeMaterial("EarthWall", new Color(0.45f, 0.33f, 0.2f)));
        var pv = Add(root, "Photon.Pun.PhotonView");
        var tv = Add(root, "Photon.Pun.PhotonTransformView");
        SetObserved(pv, tv);
        SavePrefab(root, ResDir + "/EarthWall.prefab");
    }

    static void BuildRoomRow()
    {
        var go = new GameObject("RoomListItem", typeof(RectTransform));
        ((RectTransform)go.transform).sizeDelta = new Vector2(780, 60);
        var img = go.AddComponent<Image>();
        img.color = new Color(0.16f, 0.2f, 0.32f, 1f);
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        var le = go.AddComponent<LayoutElement>();
        le.minHeight = 60; le.preferredHeight = 60;
        var label = MakeText(go.transform, "Label", "Room", 30, Vector2.zero, Vector2.zero, TextAlignmentOptions.Left);
        Stretch(label.rectTransform, 24, 24, 0, 0);
        var item = Add(go, "RoomListItem");
        SetRef(item, "label", label);
        SetRef(item, "button", btn);
        SavePrefab(go, GenDir + "/RoomListItem.prefab");
    }

    // ======================================================================= lobby scene
    static void BuildLobbyScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AddLight();
        AddFloor();
        BuildRig();

        // ---- main lobby panel
        var canvas = MakeWorldCanvas("LobbyCanvas", new Vector3(0, 1.6f, 2.2f), new Vector2(900, 700), 0.001f);
        var t = canvas.transform;
        MakeText(t, "Title", "ELEMENTAL FIGHTER", 56, new Vector2(0, 300), new Vector2(800, 80));
        var status = MakeText(t, "Status", "Connecting...", 30, new Vector2(0, 230), new Vector2(800, 50));
        var host = MakeButton(t, "Host Lobby", new Vector2(-220, 150), new Vector2(360, 80));
        var quick = MakeButton(t, "Quick Join", new Vector2(220, 150), new Vector2(360, 80));
        MakeText(t, "ListHeader", "Open lobbies", 34, new Vector2(0, 75), new Vector2(800, 50));

        var list = new GameObject("RoomList", typeof(RectTransform));
        list.transform.SetParent(t, false);
        var lrt = (RectTransform)list.transform;
        lrt.anchoredPosition = new Vector2(0, -135); lrt.sizeDelta = new Vector2(800, 330);
        var vlg = list.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 8; vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
        var empty = MakeText(t, "EmptyListText", "No lobbies yet. Host one!", 30, new Vector2(0, -135), new Vector2(800, 60));

        // ---- LobbyManager
        var lmGo = new GameObject("LobbyManager");
        var lm = Add(lmGo, "LobbyManager");
        var row = AssetDatabase.LoadAssetAtPath<GameObject>(GenDir + "/RoomListItem.prefab");
        SetString(lm, "gameSceneName", "GameScene");
        SetRef(lm, "statusText", status);
        SetRef(lm, "roomListParent", list.transform);
        SetRef(lm, "emptyListText", empty);
        if (row != null) SetRef(lm, "roomListItemPrefab", row.GetComponent(FindType("RoomListItem")));
        else Warn("RoomListItem prefab missing; assign it on LobbyManager.");
        Wire(host, lm, "HostLobby");
        Wire(quick, lm, "JoinRandom");

        BuildAvatarMenu();
        BendingFixes.AddMirror();

        EnsureFolder("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, LobbyScenePath);
    }

    static void BuildAvatarMenu()
    {
        var pos = new Vector3(2.2f, 1.5f, 1.2f);
        var canvas = MakeWorldCanvas("AvatarMenuCanvas", pos, new Vector2(800, 1100), 0.001f);
        FaceOrigin(canvas.transform);
        var t = canvas.transform;
        var menu = Add(canvas, "AvatarCustomizationMenu");

        MakeText(t, "Title", "CUSTOMIZE AVATAR", 48, new Vector2(0, 505), new Vector2(760, 70));

        string[] selectors = { "Avatar", "Hat", "Glasses" };
        string[] prevNext = { "Avatar", "Hat", "Glasses" };
        for (int i = 0; i < selectors.Length; i++)
        {
            float y = 425 - i * 70;
            var prev = MakeButton(t, "<", new Vector2(-280, y), new Vector2(90, 56), 40);
            var next = MakeButton(t, ">", new Vector2(280, y), new Vector2(90, 56), 40);
            MakeText(t, selectors[i] + "Label", selectors[i], 36, new Vector2(0, y), new Vector2(400, 56));
            Wire(prev, menu, "Prev" + prevNext[i]);
            Wire(next, menu, "Next" + prevNext[i]);
        }

        var res = new DefaultControls.Resources
        {
            standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
            background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
            knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd")
        };
        var sliders = new List<UnityEngine.Object>();
        for (int i = 0; i < SliderLabels.Length; i++)
        {
            float y = 205 - i * 52;
            MakeText(t, SliderLabels[i] + "Label", SliderLabels[i], 28, new Vector2(-210, y), new Vector2(320, 44), TextAlignmentOptions.Left);
            var sg = DefaultControls.CreateSlider(res);
            sg.name = SliderLabels[i] + "Slider";
            sg.transform.SetParent(t, false);
            var rt = (RectTransform)sg.transform;
            rt.anchoredPosition = new Vector2(160, y);
            rt.sizeDelta = new Vector2(400, 28);
            var s = sg.GetComponent<Slider>();
            s.minValue = 0f; s.maxValue = 1f; s.value = 0.5f;
            sliders.Add(s);
        }
        SetRefArray(menu, "sliders", sliders);
        SetInt(menu, "avatarCount", 2);
        SetInt(menu, "hatCount", 3);
        SetInt(menu, "glassesCount", 2);
        SetInt(menu, "hairCount", 1);
        SetInt(menu, "clothesCount", 1);

        // mirror: a local-only preview of your avatar
        var mirror = new GameObject("AvatarMirror");
        mirror.transform.position = new Vector3(-1.3f, 0f, 2.0f);
        mirror.transform.rotation = Quaternion.LookRotation(-mirror.transform.position + Vector3.up * mirror.transform.position.y);
        var mr = new GameObject("ModelRoot");
        mr.transform.SetParent(mirror.transform, false);
        var app = Add(mirror, "AvatarAppearance");
        SetRef(app, "modelRoot", mr.transform);
        SetBool(app, "isLocalPreview", true);
    }

    // ======================================================================= game scene
    static void BuildGameScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AddLight();
        AddFloor();
        BuildRig();

        // table the props spawn on
        Prim(PrimitiveType.Cube, "PropTable", null, new Vector3(0, 0.4f, 1.3f), new Vector3(2.6f, 0.8f, 1.6f),
             MakeMaterial("Table", new Color(0.4f, 0.28f, 0.18f)));
        var center = new GameObject("PropSpawnCenter");
        center.transform.position = new Vector3(0, 0.85f, 0.8f);

        // spawn points (players face +Z, toward the table)
        var spawns = new List<UnityEngine.Object>();
        Vector3[] sp = { new Vector3(-1.0f, 0, 0f), new Vector3(1.0f, 0, 0f), new Vector3(-0.4f, 0, -0.5f), new Vector3(0.4f, 0, -0.5f) };
        for (int i = 0; i < sp.Length; i++)
        {
            var g = new GameObject("SpawnPoint" + (i + 1));
            g.transform.position = sp[i];
            spawns.Add(g.transform);
        }

        // 13 grabbable props -> max points for "Networked Object Content"
        var spGo = new GameObject("ObjectSpawner");
        var spawner = Add(spGo, "NetworkedObjectSpawner");
        string[] names = { "Rock", "WaterOrb", "Torch", "Feather" };
        int[] counts = { 4, 3, 3, 3 };
        SetRef(spawner, "center", center.transform);
        SetInt(spawner, "columns", 5);
        SetFloat(spawner, "spacing", 0.4f);
        SetFloat(spawner, "height", 0.25f);
        var so = new SerializedObject(spawner);
        var entries = so.FindProperty("entries");
        if (entries != null)
        {
            entries.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var e = entries.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("resourceName").stringValue = names[i];
                e.FindPropertyRelative("count").intValue = counts[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        else Warn("NetworkedObjectSpawner.entries not found; fill in the spawn list by hand.");

        // GameSceneManager
        var gmGo = new GameObject("GameSceneManager");
        var gm = Add(gmGo, "GameSceneManager");
        SetString(gm, "playerPrefabName", "NetworkedPlayer");
        SetString(gm, "lobbySceneName", "LobbyScene");
        SetRefArray(gm, "spawnPoints", spawns);
        SetRef(gm, "objectSpawner", spawner);

        // "Back to lobby" button
        var back = MakeWorldCanvas("BackCanvas", new Vector3(-2f, 1.3f, 0.5f), new Vector2(400, 140), 0.002f);
        FaceOrigin(back.transform);
        var backBtn = MakeButton(back.transform, "Back to Lobby", Vector2.zero, new Vector2(340, 90), 30);
        Wire(backBtn, gm, "LeaveToLobby");

        // roles + shared team resources (both need a PhotonView on the same object)
        var rmGo = new GameObject("RoleManager");
        Add(rmGo, "Photon.Pun.PhotonView");
        Add(rmGo, "RoleManager");

        var srGo = new GameObject("SharedResources");
        Add(srGo, "Photon.Pun.PhotonView");
        var sr = Add(srGo, "SharedResources");
        var hud = MakeWorldCanvas("TeamHUD", new Vector3(0, 2.2f, 3f), new Vector2(600, 140), 0.002f);
        var hudText = MakeText(hud.transform, "EssenceText", "Team Essence", 44, Vector2.zero, new Vector2(560, 100));
        SetRef(sr, "hudText", hudText);

        // voice
        var vGo = new GameObject("PunVoiceClient");
        var pvc = Add(vGo, "Photon.Voice.PUN.PunVoiceClient");
        var rec = Add(vGo, "Photon.Voice.Unity.Recorder");
        SetBoolOrProp(rec, "transmitEnabled", "TransmitEnabled", true);
        SetBoolOrProp(pvc, "usePrimaryRecorder", "UsePrimaryRecorder", false);
        SetRefOrProp(pvc, "primaryRecorder", "PrimaryRecorder", rec);

        BendingFixes.FixVoice();
        BendingFixes.AddWristHud();

        EnsureFolder("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, GameScenePath);
    }

    static void SetBuildSettings()
    {
        var list = EditorBuildSettings.scenes.Where(s => s.path != LobbyScenePath && s.path != GameScenePath).ToList();
        list.Insert(0, new EditorBuildSettingsScene(LobbyScenePath, true));
        list.Insert(1, new EditorBuildSettingsScene(GameScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
    }

    // ======================================================================= scene helpers
    static void AddLight()
    {
        var go = new GameObject("Directional Light");
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        go.transform.rotation = Quaternion.Euler(50, -30, 0);
    }

    static void AddFloor()
    {
        // a thick box (top surface at y = 0) so fast-moving objects can't tunnel through it
        var f = Prim(PrimitiveType.Cube, "Floor", null, new Vector3(0, -0.5f, 0), new Vector3(20f, 1f, 20f),
                     MakeMaterial("Floor", new Color(0.35f, 0.38f, 0.42f)));
        f.isStatic = true;
    }

    static GameObject BuildRig()
    {
        GameObject origin = null;
        var starter = FindStarterRigPrefab();                        // XRI Starter Assets rig: controllers + locomotion + gravity
        if (starter != null) PrefabUtility.InstantiatePrefab(starter);
        else EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (VR)");
        var originType = FindType("XROrigin");
        if (originType != null)
        {
            var found = Object.FindObjectsByType(originType);
            if (found.Length > 0) origin = ((Component)found[0]).gameObject;
        }
        if (origin == null)
        {
            Warn("Could not auto-create an XR Origin (menu GameObject > XR > XR Origin (VR) missing). A placeholder rig was added: " +
                 "replace it with a real XR Origin, then select it and run Bending > 3. Wire Selected XR Rig.");
            origin = BuildFallbackRig();
        }
        EnsureInteractionManager();
        EnsureEventSystem();
        WireRig(origin);
        BendingLocomotionTools.AddLocomotion(origin);
        BendingFixes.FixTracking();
        return origin;
    }

    static GameObject FindStarterRigPrefab()
    {
        foreach (var name in new[] { "Complete XR Origin Set Up", "XR Origin (XR Rig)" })
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("Starter Assets") && Path.GetFileNameWithoutExtension(path) == name)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
        return null;
    }

    static GameObject BuildFallbackRig()
    {
        var o = new GameObject("XR Origin (placeholder)");
        var offset = new GameObject("Camera Offset");
        offset.transform.SetParent(o.transform, false);
        var cam = new GameObject("Main Camera") { tag = "MainCamera" };
        cam.transform.SetParent(offset.transform, false);
        cam.transform.localPosition = new Vector3(0, 1.6f, 0);
        cam.AddComponent<Camera>();
        cam.AddComponent<AudioListener>();
        foreach (var side in new[] { "Left", "Right" })
        {
            var c = new GameObject(side + " Controller");
            c.transform.SetParent(offset.transform, false);
            c.transform.localPosition = new Vector3(side == "Left" ? -0.3f : 0.3f, 1.2f, 0.3f);
        }
        return o;
    }

    static void EnsureInteractionManager()
    {
        var t = FindType("XRInteractionManager");
        if (t == null) { Warn("XRInteractionManager type not found (is XR Interaction Toolkit installed?)."); return; }
        if (Object.FindObjectsByType(t).Length == 0)
        {
            var go = new GameObject("XR Interaction Manager");
            go.AddComponent(t);
        }
    }

    static void EnsureEventSystem()
    {
        if (Object.FindObjectsByType<EventSystem>().Length > 0) return;
        var go = new GameObject("EventSystem");
        go.AddComponent<EventSystem>();
        foreach (var name in new[] { "XRUIInputModule", "InputSystemUIInputModule" })
        {
            var t = FindType(name);
            if (t != null) { go.AddComponent(t); return; }
        }
        go.AddComponent<StandaloneInputModule>();
        Warn("No XR UI input module found; using StandaloneInputModule. Swap it for the XR UI Input Module.");
    }

    public static void WireRig(GameObject origin)
    {
        var cam = origin.GetComponentInChildren<Camera>(true);
        var left = FindController(origin.transform, "left");
        var right = FindController(origin.transform, "right");
        var lrr = Add(origin, "LocalRigReferences");
        SetRef(lrr, "head", cam != null ? cam.transform : null);
        SetRef(lrr, "leftHand", left);
        SetRef(lrr, "rightHand", right);
        if (cam == null || left == null || right == null)
            Warn("Could not find the camera and/or both controllers under the XR Origin. Fill in LocalRigReferences by hand.");
    }

    static Transform FindController(Transform root, string side)
    {
        string[] keys = { "controller", "hand" };
        foreach (var key in keys)
        {
            var queue = new Queue<Transform>();
            queue.Enqueue(root);
            while (queue.Count > 0)                    // breadth-first: shallowest match wins
            {
                var t = queue.Dequeue();
                string n = t.name.ToLowerInvariant().Replace(" ", "");
                if (t != root && n.Contains(side) && n.Contains(key) &&
                    !n.Contains("visual") && !n.Contains("model") && !n.Contains("interactor") && !n.Contains("teleport") && !n.Contains("tracking"))
                    return t;
                foreach (Transform c in t) queue.Enqueue(c);
            }
        }
        return null;
    }
}
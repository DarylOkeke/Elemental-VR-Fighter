#if UNITY_EDITOR
// PUT THIS FILE IN AN "Editor" FOLDER (e.g. Assets/Editor/BendingFightSetup.cs)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Photon.Pun;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static BendingEditorUtil; // only for the world-UI helpers: MakeWorldCanvas, MakeText, MakeButton, Wire, FaceOrigin

/// <summary>
/// One-stop setup for the networked fighting game. Bender / ultimate scripts are touched by TYPE NAME + reflection,
/// so this compiles even if your teammates rename fields; anything it can't resolve is reported at the end.
/// </summary>
public static class BendingFightSetup
{
    const int FighterCount = 2;
    static readonly List<string> notes = new List<string>();

    // ------------------------------------------------------------------ menu

    [MenuItem("Bending/Fight/1. Build Fight Prefabs (SpellProxy + patch NetworkedPlayer)")]
    static void Menu1() { notes.Clear(); BuildPrefabs(); Done("Fight prefabs"); }

    [MenuItem("Bending/Fight/2. Set Up OPEN Scene For Fighting")]
    static void Menu2() { notes.Clear(); SetupOpenScene(); Done("Fight scene setup"); }

    [MenuItem("Bending/Fight/3. Add Element Picker To LobbyScene")]
    static void Menu3() { notes.Clear(); if (OpenSceneByName("LobbyScene")) LobbyStep(); Done("Lobby element picker"); }

    [MenuItem("Bending/Fight/4. Do Everything (prefabs + GameScene + LobbyScene)")]
    static void Menu4()
    {
        notes.Clear();
        BuildPrefabs();
        if (OpenSceneByName("GameScene")) SetupOpenScene();
        if (OpenSceneByName("LobbyScene")) LobbyStep();
        Done("Fight setup");
    }

    [MenuItem("Bending/Fight/5. Validate Open Scene + Prefabs")]
    static void Menu5() { notes.Clear(); Validate(); Done("Fight validation"); }

    [MenuItem("Bending/Fight/6. Point Lobby At ElementalArena")]
    static void Menu6() { notes.Clear(); if (OpenSceneByName("LobbyScene")) RetargetLobby("ElementalArena"); Done("Lobby retarget"); }

    [MenuItem("Bending/Fight/7. Set Up ElementalArena For Multiplayer")]
    static void Menu7() { notes.Clear(); BuildPrefabs(); if (OpenSceneByName("ElementalArena")) { SetupArena(); BuildLibrary(); Validate(); } Done("ElementalArena setup"); }

    [MenuItem("Bending/Fight/8. Build Spell Visual Library (full-quality remote spells)")]
    static void Menu8() { notes.Clear(); BuildLibrary(); Done("Spell visual library"); }

    // ------------------------------------------------------------------ prefabs

    static void BuildPrefabs()
    {
        string npPath = AssetDatabase.FindAssets("NetworkedPlayer t:Prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        string dir = npPath != null ? Path.GetDirectoryName(npPath).Replace('\\', '/') : "Assets/Resources";
        Directory.CreateDirectory(dir);
        if (!dir.Contains("Resources")) notes.Add("WARNING: NetworkedPlayer.prefab is not under a Resources folder (" + dir + "); SpellProxy must be.");

        // SpellProxy
        GameObject go = new GameObject("SpellProxy");
        PhotonView pv = go.AddComponent<PhotonView>();
        SpellProxy sp = go.AddComponent<SpellProxy>();
        Observe(pv, sp, ViewSynchronization.Unreliable);

        // a material ASSET referenced by the prefab keeps its shader in device builds (Shader.Find alone can fail there)
        string matPath = dir + "/SpellProxyMat.mat";
        Material spellMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (spellMat == null)
        {
            Shader sh = Shader.Find("Sprites/Default");
            if (sh != null) { spellMat = new Material(sh); AssetDatabase.CreateAsset(spellMat, matPath); }
            else notes.Add("WARNING: shader 'Sprites/Default' not found; remote spells will use a fallback shader.");
        }
        sp.spellMaterial = spellMat;
        PrefabUtility.SaveAsPrefabAsset(go, dir + "/SpellProxy.prefab");
        UnityEngine.Object.DestroyImmediate(go);
        notes.Add("Built " + dir + "/SpellProxy.prefab");

        // NetworkedPlayer
        if (npPath == null) { notes.Add("WARNING: NetworkedPlayer.prefab not found - run your existing 'Build Player Prefab' step first, then re-run this."); return; }
        GameObject root = PrefabUtility.LoadPrefabContents(npPath);
        try
        {
            PhotonView rpv = root.GetComponent<PhotonView>();
            if (rpv == null) { notes.Add("WARNING: NetworkedPlayer has no PhotonView."); return; }

            PlayerHealth ph = Ensure<PlayerHealth>(root);
            Observe(rpv, ph, ViewSynchronization.UnreliableOnChange);

            Transform hb = root.transform.Find("Hurtbox");
            if (hb == null)
            {
                GameObject g = new GameObject("Hurtbox");
                g.transform.SetParent(root.transform, false);
                hb = g.transform;
            }
            CapsuleCollider cap = Ensure<CapsuleCollider>(hb.gameObject);
            cap.radius = 0.28f; cap.height = 1.7f; cap.direction = 1; cap.isTrigger = false;
            Rigidbody rb = Ensure<Rigidbody>(hb.gameObject);
            rb.isKinematic = true; rb.useGravity = false;
            Ensure<RemoteDamageable>(hb.gameObject);
            Ensure<FighterHurtbox>(hb.gameObject);

            // role fireballs would double-dip on damage; bending replaces them
            Type ra = FindType("RoleAbilities");
            if (ra != null) { Behaviour b = root.GetComponent(ra) as Behaviour; if (b != null) b.enabled = false; }

            PrefabUtility.SaveAsPrefabAsset(root, npPath);
            notes.Add("Patched NetworkedPlayer: PlayerHealth + Hurtbox (RoleAbilities disabled).");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
    }

    static void Observe(PhotonView pv, Component c, ViewSynchronization sync)
    {
        if (pv.ObservedComponents == null) pv.ObservedComponents = new List<Component>();
        if (!pv.ObservedComponents.Contains(c)) pv.ObservedComponents.Add(c);
        pv.Synchronization = sync;
    }

    // ------------------------------------------------------------------ game scene

    static void SetupOpenScene()
    {
        LocalRigReferences lrr = UnityEngine.Object.FindFirstObjectByType<LocalRigReferences>();
        if (lrr == null) { notes.Add("ERROR: no LocalRigReferences in the open scene (is this the game scene with the XR rig?)."); return; }
        if (lrr.head == null || lrr.leftHand == null || lrr.rightHand == null)
        { notes.Add("ERROR: LocalRigReferences is missing head/leftHand/rightHand."); return; }
        GameObject rig = lrr.gameObject;

        EnsureBending(rig, lrr);
        EnsureWaterGear(lrr);

        FighterRig fr = Ensure<FighterRig>(rig);
        fr.selector = rig.GetComponentInChildren<ElementMenuSelector>(true);
        EditorUtility.SetDirty(fr);

        BuildMatchObjects(false);

        Scene();
    }

    static void EnsureBending(GameObject rig, LocalRigReferences lrr)
    {
        // radial menu / element switching
        if (rig.GetComponentInChildren<ElementMenuSelector>(true) == null)
        {
            ElementMenuSelector sel = rig.AddComponent<ElementMenuSelector>();
            SetF(sel, "rightHandAnchor", lrr.rightHand);
            SetF(sel, "headTransform", lrr.head);
            notes.Add("Added ElementMenuSelector to rig.");
        }

        string[] elements = { "Water", "Air", "Fire", "Earth" };
        foreach (string el in elements)
        {
            Type benderT = FindType(el + "HandBender");
            if (benderT == null) { notes.Add("WARNING: type " + el + "HandBender not found."); continue; }

            Component left = null, right = null;
            foreach (bool isLeft in new[] { true, false })
            {
                Transform hand = isLeft ? lrr.leftHand : lrr.rightHand;
                string ctl = isLeft ? "LTouch" : "RTouch";
                EnsureHandPhysics(hand);

                Component b = rig.GetComponentsInChildren(benderT, true)
                    .FirstOrDefault(c => string.Equals(Convert.ToString(GetF(c, "controller")), ctl, StringComparison.OrdinalIgnoreCase));
                if (b == null)
                {
                    b = hand.gameObject.AddComponent(benderT);
                    SetF(b, "controller", ctl);
                    (b as Behaviour).enabled = false; // ElementMenuSelector / FighterRig enable the right ones
                    notes.Add("Added " + benderT.Name + " (" + ctl + ").");
                }
                SetF(b, "playerRoot", rig.transform);
                SetF(b, "headTransform", lrr.head);
                FillPrefabFields(b, el);
                if (isLeft) left = b; else right = b;
            }

            // ultimate controller sits on the rig and needs both hands + head + root
            Type ultT = FindType(el + "UltimateController");
            if (ultT == null) { notes.Add("WARNING: type " + el + "UltimateController not found."); continue; }
            Component ult = rig.GetComponent(ultT) ?? rig.AddComponent(ultT);
            int slot = 0;
            foreach (FieldInfo f in ultT.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (f.FieldType == benderT && slot < 2) { f.SetValue(ult, slot == 0 ? left : right); slot++; }
            if (slot < 2) notes.Add("WARNING: " + ultT.Name + " has fewer than 2 " + benderT.Name + " fields - check its hand references.");
            foreach (string n in new[] { "headTransform", "head" }) SetF(ult, n, lrr.head, true);
            foreach (string n in new[] { "playerRoot", "rigRoot" }) SetF(ult, n, rig.transform, true);
            EditorUtility.SetDirty(ult);
        }
    }

    static void FillPrefabFields(Component bender, string element)
    {
        foreach (FieldInfo f in bender.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (f.FieldType != typeof(GameObject)) continue;
            if (f.Name.IndexOf("prefab", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (f.GetValue(bender) as GameObject != null) continue;

            string guid = AssetDatabase.FindAssets(element + " Orb t:Prefab").FirstOrDefault();
            if (guid == null) guid = AssetDatabase.FindAssets(element + "Orb t:Prefab").FirstOrDefault();
            GameObject prefab = guid != null ? AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)) : null;
            if (prefab != null) { f.SetValue(bender, prefab); EditorUtility.SetDirty(bender); }
            else notes.Add("TODO: assign " + bender.GetType().Name + "." + f.Name + " (no prefab matching '" + element + "Orb' found).");
        }
    }

    static void EnsureHandPhysics(Transform hand)
    {
        // WaterHandBender uses OnTriggerEnter for satchel / chest zone -> hand needs a trigger + kinematic body
        if (hand.GetComponent<Collider>() == null)
        {
            SphereCollider sc = hand.gameObject.AddComponent<SphereCollider>();
            sc.radius = 0.06f; sc.isTrigger = true;
        }
        if (hand.GetComponent<Rigidbody>() == null)
        {
            Rigidbody rb = hand.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
        }
    }

    static void EnsureWaterGear(LocalRigReferences lrr)
    {
        EnsureTag("WaterSatchel");
        EnsureTag("ChestZone");
        Type follower = FindType("HipSatchelFollower");
        if (follower == null) { notes.Add("WARNING: HipSatchelFollower not found; water satchels not created."); return; }

        if (GameObject.FindGameObjectsWithTag("WaterSatchel").Length == 0)
        {
            GameObject root = new GameObject("WaterSatchels");
            Component f = root.AddComponent(follower);
            SetF(f, "headTransform", lrr.head);
            foreach (float x in new[] { -0.28f, 0.28f })
            {
                GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s.name = x < 0 ? "Satchel_L" : "Satchel_R";
                s.transform.SetParent(root.transform, false);
                s.transform.localPosition = new Vector3(x, 0f, 0f);
                s.transform.localScale = Vector3.one * 0.2f;
                SphereCollider col = s.GetComponent<SphereCollider>();
                col.isTrigger = true; col.radius = 0.9f;
                s.tag = "WaterSatchel";
                s.GetComponent<Renderer>().sharedMaterial = TempMat(new Color(0.2f, 0.5f, 1f));
            }
            notes.Add("Created WaterSatchels (hip) for water bending.");
        }
        if (GameObject.FindGameObjectsWithTag("ChestZone").Length == 0)
        {
            GameObject root = new GameObject("ChestZone");
            Component f = root.AddComponent(follower);
            SetF(f, "headTransform", lrr.head);
            SetF(f, "hipHeightOffset", 0.30f, true);
            GameObject z = new GameObject("ChestTrigger");
            z.transform.SetParent(root.transform, false);
            z.transform.localPosition = new Vector3(0f, 0f, 0.2f);
            BoxCollider bc = z.AddComponent<BoxCollider>();
            bc.isTrigger = true; bc.size = new Vector3(0.5f, 0.3f, 0.25f);
            z.tag = "ChestZone";
            notes.Add("Created ChestZone for water bending.");
        }
    }

    static void BuildMatchObjects(bool arena)
    {
        float fz = arena ? 3.5f : 6f;
        float fy = arena ? arenaFloorY : 0f;
        // ---- MatchManager
        MatchManager mm = UnityEngine.Object.FindFirstObjectByType<MatchManager>();
        if (mm == null) { mm = new GameObject("MatchManager").AddComponent<MatchManager>(); notes.Add("Created MatchManager."); }

        Transform s1 = GetOrMakeSpawn("FighterSpawn1", new Vector3(0f, fy, -fz), 0f);
        Transform s2 = GetOrMakeSpawn("FighterSpawn2", new Vector3(0f, fy, fz), 180f);
        SetF(mm, "fighterSpawns", new[] { s1, s2 });

        List<Transform> waits = new List<Transform>();
        if (arena)
        {
            // warm-up spot next to the ready button, in the middle of the arena
            waits.Add(GetOrMakeSpawn("WaitSpawn1", new Vector3(-0.8f, fy, -1.0f), 0f));
            waits.Add(GetOrMakeSpawn("WaitSpawn2", new Vector3(0.8f, fy, -1.0f), 0f));
        }
        else
        {
            for (int i = 1; i <= FighterCount; i++)
            {
                GameObject g = GameObject.Find("SpawnPoint" + i);
                if (g != null) waits.Add(g.transform);
            }
        }
        if (waits.Count > 0) SetF(mm, "waitingSpawns", waits.ToArray());
        else notes.Add("NOTE: no SpawnPoint1/2 found - waitingSpawns left empty (rematch won't move players).");
        SetF(mm, "minFighters", FighterCount);
        SetF(mm, "floorY", fy);

        // ---- Ready button
        if (UnityEngine.Object.FindFirstObjectByType<ReadyButton>() == null)
        {
            Vector3 pos = arena ? new Vector3(0f, fy + 1.1f, 0.2f) : new Vector3(0f, 1.15f, 0.55f);
            GameObject root = new GameObject("ReadyButton");
            root.transform.position = pos;
            GameObject vis = new GameObject("Visual");
            vis.transform.SetParent(root.transform, false);

            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Disc";
            UnityEngine.Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(vis.transform, false);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            disc.transform.localScale = new Vector3(0.34f, 0.03f, 0.34f);
            disc.GetComponent<Renderer>().sharedMaterial = TempMat(new Color(0.9f, 0.25f, 0.2f));

            GameObject canvas = MakeWorldCanvas("ReadyLabel", pos + new Vector3(0f, 0f, -0.03f), new Vector2(320, 160), 0.0012f);
            canvas.transform.SetParent(vis.transform, true);
            var label = MakeText(canvas.transform, "Label", "READY?", 40, Vector2.zero, new Vector2(300, 140));

            ReadyButton rb = root.AddComponent<ReadyButton>();
            rb.visual = vis; rb.body = disc.GetComponent<Renderer>(); rb.label = label;
            EditorUtility.SetDirty(rb);
            notes.Add("Created ReadyButton at (0, 1.15, 0.55) - move it wherever your players spawn.");
        }

        // ---- Back-to-lobby button (appears after the match, next to the ready button)
        if (UnityEngine.Object.FindFirstObjectByType<LobbyButton>() == null)
        {
            ReadyButton existingReady = UnityEngine.Object.FindFirstObjectByType<ReadyButton>();
            Vector3 lp = (existingReady != null ? existingReady.transform.position : new Vector3(0f, fy + 1.1f, 0.2f)) + new Vector3(0.5f, 0f, 0f);
            GameObject lroot = new GameObject("LobbyButton");
            lroot.transform.position = lp;
            GameObject lvis = new GameObject("Visual");
            lvis.transform.SetParent(lroot.transform, false);

            GameObject ldisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ldisc.name = "Disc";
            UnityEngine.Object.DestroyImmediate(ldisc.GetComponent<Collider>());
            ldisc.transform.SetParent(lvis.transform, false);
            ldisc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ldisc.transform.localScale = new Vector3(0.34f, 0.03f, 0.34f);
            ldisc.GetComponent<Renderer>().sharedMaterial = TempMat(new Color(0.25f, 0.5f, 0.95f));

            GameObject lcanvas = MakeWorldCanvas("LobbyLabel", lp + new Vector3(0f, 0f, -0.03f), new Vector2(320, 160), 0.0012f);
            lcanvas.transform.SetParent(lvis.transform, true);
            var llabel = MakeText(lcanvas.transform, "Label", "BACK TO\nLOBBY", 36, Vector2.zero, new Vector2(300, 140));

            LobbyButton lb = lroot.AddComponent<LobbyButton>();
            lb.visual = lvis; lb.body = ldisc.GetComponent<Renderer>(); lb.label = llabel;
            EditorUtility.SetDirty(lb);
            notes.Add("Created LobbyButton next to the ReadyButton (shows after the match).");
        }

        // ---- HUD
        if (UnityEngine.Object.FindFirstObjectByType<MatchHUD>() == null)
        {
            GameObject canvas = MakeWorldCanvas("MatchHUD", new Vector3(0f, 1.6f, 2f), new Vector2(1000, 520), 0.0016f);
            Transform t = canvas.transform;
            var banner = MakeText(t, "Banner", "", 84, new Vector2(0, 150), new Vector2(980, 130));
            var info = MakeText(t, "Info", "", 36, new Vector2(0, 30), new Vector2(980, 160));
            var score = MakeText(t, "Score", "", 40, new Vector2(0, -140), new Vector2(980, 200));
            MatchHUD hud = canvas.AddComponent<MatchHUD>();
            hud.banner = banner; hud.info = info; hud.score = score;
            EditorUtility.SetDirty(hud);
            notes.Add("Created MatchHUD (follows the head).");
        }
    }

    static Transform GetOrMakeSpawn(string name, Vector3 pos, float yaw)
    {
        GameObject g = GameObject.Find(name);
        if (g == null) { g = new GameObject(name); g.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f)); }
        return g.transform;
    }

    // ------------------------------------------------------------------ spell visual library

    /// <summary>
    /// Open the arena scene first. Collects every prefab asset that the project's scripts in this scene reference
    /// (orbs, walls, ultimates, effects), plus the prefabs those reference, and stores them in Resources so other
    /// players can show the same visuals.
    /// </summary>
    static void BuildLibrary()
    {
        Assembly projectAsm = typeof(SpellProxy).Assembly;
        Dictionary<string, GameObject> found = new Dictionary<string, GameObject>();
        Queue<GameObject> queue = new Queue<GameObject>();

        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Assembly != projectAsm) continue;
            CollectPrefabRefs(new SerializedObject(mb), found, queue);
        }
        int guard = 0;
        while (queue.Count > 0 && guard++ < 500)
        {
            GameObject p = queue.Dequeue();
            foreach (MonoBehaviour mb in p.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().Assembly != projectAsm) continue;
                CollectPrefabRefs(new SerializedObject(mb), found, null);
            }
        }

        string dir = ResDir();
        string path = dir + "/SpellVisualLibrary.asset";
        SpellVisualLibrary lib = AssetDatabase.LoadAssetAtPath<SpellVisualLibrary>(path);
        if (lib == null)
        {
            lib = ScriptableObject.CreateInstance<SpellVisualLibrary>();
            AssetDatabase.CreateAsset(lib, path);
        }
        lib.entries = found.Select(kv => new SpellVisualLibrary.Entry { key = kv.Key, prefab = kv.Value }).ToList();
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();

        notes.Add("SpellVisualLibrary: " + found.Count + " prefabs -> " + path);
        notes.Add("  " + string.Join(", ", found.Keys.Take(25).ToArray()) + (found.Count > 25 ? ", ..." : ""));
        if (found.Count == 0) notes.Add("WARNING: nothing found - open the arena scene (with the bending prefabs in it) before running this.");
    }

    static void CollectPrefabRefs(SerializedObject so, Dictionary<string, GameObject> found, Queue<GameObject> queue)
    {
        SerializedProperty it = so.GetIterator();
        bool enter = true;
        while (it.NextVisible(enter))
        {
            enter = true;
            if (it.propertyType != SerializedPropertyType.ObjectReference) continue;

            UnityEngine.Object o = it.objectReferenceValue;
            GameObject go = o as GameObject;
            if (go == null && o is Component) go = ((Component)o).gameObject;
            if (go == null) continue;

            string p = AssetDatabase.GetAssetPath(go);
            if (string.IsNullOrEmpty(p) || !p.StartsWith("Assets/")) continue;   // scene objects and packages
            GameObject root = go.transform.root.gameObject;
            if (!PrefabUtility.IsPartOfPrefabAsset(root)) continue;
            if (root.GetComponentInChildren<PhotonView>(true) != null) continue;          // networked prefabs (avatars, proxies)
            if (root.GetComponentInChildren<Canvas>(true) != null) continue;               // UI
            if (root.GetComponentInChildren<SkinnedMeshRenderer>(true) != null) continue;  // characters
            if (found.ContainsKey(root.name)) continue;

            found[root.name] = root;
            if (queue != null) queue.Enqueue(root);
        }
    }

    static string ResDir()
    {
        string npPath = AssetDatabase.FindAssets("NetworkedPlayer t:Prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        string dir = npPath != null ? Path.GetDirectoryName(npPath).Replace('\\', '/') : "Assets/Resources";
        Directory.CreateDirectory(dir);
        return dir;
    }

    // ------------------------------------------------------------------ retarget lobby + ElementalArena

    static float arenaFloorY;

    static string FindScenePath(string sceneName)
    {
        return AssetDatabase.FindAssets(sceneName + " t:Scene").Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == sceneName);
    }

    /// <summary>Open LobbyScene first. Points every "GameScene" scene-name field at the target and fixes Build Settings.</summary>
    static void RetargetLobby(string target)
    {
        string path = FindScenePath(target);
        if (path == null) { notes.Add("ERROR: scene '" + target + "' not found in the project."); return; }

        List<EditorBuildSettingsScene> list = EditorBuildSettings.scenes.ToList();
        EditorBuildSettingsScene existing = list.FirstOrDefault(s => s.path == path);
        if (existing == null) { list.Add(new EditorBuildSettingsScene(path, true)); notes.Add("Added " + target + " to Build Settings."); }
        else if (!existing.enabled) { existing.enabled = true; notes.Add("Enabled " + target + " in Build Settings."); }
        EditorBuildSettings.scenes = list.ToArray();

        int changed = 0;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            foreach (FieldInfo f in mb.GetType().GetFields(Flags))
            {
                if (f.FieldType != typeof(string)) continue;
                if ((f.GetValue(mb) as string) != "GameScene") continue;
                f.SetValue(mb, target);
                EditorUtility.SetDirty(mb);
                changed++;
                notes.Add("Set " + mb.GetType().Name + "." + f.Name + " = " + target);
            }
        }
        if (changed == 0)
            notes.Add("NOTE: no component in LobbyScene had a scene-name field equal to 'GameScene'. Either it is hard-coded in a script (search the project for \"GameScene\") or it lives on a prefab - change it to " + target + ".");
        Scene();
    }

    static Transform PropT(Component c, string name)
    {
        if (c == null) return null;
        Type t = c.GetType();
        PropertyInfo p = t.GetProperty(name, Flags | BindingFlags.Static);
        if (p != null) return p.GetValue(c, null) as Transform;
        FieldInfo f = t.GetField(name, Flags);
        return f != null ? f.GetValue(c) as Transform : null;
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static Transform Pick(Transform a, Transform b) { return a != null ? a : b; }

    /// <summary>Open ElementalArena first. Uses the existing Meta camera rig + bending; adds only the multiplayer glue.</summary>
    static void SetupArena()
    {
        Type camT = FindType("OVRCameraRig");
        Component cam = camT != null ? UnityEngine.Object.FindFirstObjectByType(camT) as Component : null;
        GameObject rig = cam != null ? cam.gameObject : GameObject.Find("[BuildingBlock] Camera Rig");
        if (rig == null) { notes.Add("ERROR: no OVRCameraRig / '[BuildingBlock] Camera Rig' in this scene."); return; }

        Transform head = Pick(PropT(cam, "centerEyeAnchor"), FindDeep(rig.transform, "CenterEyeAnchor"));
        Transform left = Pick(PropT(cam, "leftControllerAnchor"), Pick(PropT(cam, "leftHandAnchor"), FindDeep(rig.transform, "LeftHandAnchor")));
        Transform right = Pick(PropT(cam, "rightControllerAnchor"), Pick(PropT(cam, "rightHandAnchor"), FindDeep(rig.transform, "RightHandAnchor")));
        if (head == null || left == null || right == null) { notes.Add("ERROR: could not find the head / hand anchors under " + rig.name + "."); return; }

        // networked avatar follows these
        LocalRigReferences lrr = UnityEngine.Object.FindFirstObjectByType<LocalRigReferences>();
        if (lrr == null) { lrr = rig.AddComponent<LocalRigReferences>(); notes.Add("Added LocalRigReferences to " + rig.name + "."); }
        lrr.head = head; lrr.leftHand = left; lrr.rightHand = right;
        EditorUtility.SetDirty(lrr);

        arenaFloorY = rig.transform.position.y;

        FighterRig fr = Ensure<FighterRig>(rig);
        fr.selector = UnityEngine.Object.FindFirstObjectByType<ElementMenuSelector>(FindObjectsInactive.Include);
        EditorUtility.SetDirty(fr);
        if (fr.selector == null)
            notes.Add("NOTE: no ElementMenuSelector in this scene, so the lobby element choice can't be applied - whatever the arena enables by default stays on.");

        BuildMatchObjects(true);

        // avatar spawner
        Type gsmT = FindType("GameSceneManager");
        Component gsm = gsmT != null ? UnityEngine.Object.FindFirstObjectByType(gsmT) as Component : null;
        if (gsm == null)
            notes.Add("TODO: no GameSceneManager in ElementalArena, so nothing spawns your networked avatar. Copy the GameSceneManager object from GameScene (select it, Ctrl+C), paste it here, then run menu 7 again.");
        else
        {
            GameObject w1 = GameObject.Find("WaitSpawn1"), w2 = GameObject.Find("WaitSpawn2");
            if (w1 != null && w2 != null) SetF(gsm, "spawnPoints", new[] { w1.transform, w2.transform }, true);
            notes.Add("GameSceneManager found - spawn points set to WaitSpawn1/2.");
        }

        Scene();
    }

    // ------------------------------------------------------------------ lobby scene

    static void LobbyStep()
    {
        if (UnityEngine.Object.FindFirstObjectByType<ElementPicker>() == null)
        {
            GameObject canvas = MakeWorldCanvas("ElementCanvas", new Vector3(2.2f, 1.5f, -0.5f), new Vector2(760, 520), 0.001f);
            FaceOrigin(canvas.transform);
            Transform t = canvas.transform;
            MakeText(t, "Title", "CHOOSE YOUR ELEMENT", 44, new Vector2(0, 215), new Vector2(720, 70));
            var cur = MakeText(t, "Current", "Element: Fire", 40, new Vector2(0, 150), new Vector2(720, 60));

            ElementPicker picker = canvas.AddComponent<ElementPicker>();
            picker.currentLabel = cur;
            EditorUtility.SetDirty(picker);

            string[] names = { "Water", "Air", "Fire", "Earth", "Avatar (all)" };
            string[] methods = { "PickWater", "PickAir", "PickFire", "PickEarth", "PickAvatar" };
            Vector2[] pos = { new Vector2(-190, 60), new Vector2(190, 60), new Vector2(-190, -40), new Vector2(190, -40), new Vector2(0, -140) };
            for (int i = 0; i < names.Length; i++)
            {
                var b = MakeButton(t, names[i], pos[i], new Vector2(340, 80), 32);
                Wire(b, picker, methods[i]);
            }
            notes.Add("Added ElementPicker canvas to the lobby.");
        }

        // fighting is 1v1 -> cap rooms at 2
        Type lm = FindType("LobbyManager");
        if (lm != null)
        {
            UnityEngine.Object obj = UnityEngine.Object.FindFirstObjectByType(lm);
            Component c = obj as Component;
            if (c != null) { SetF(c, "maxPlayers", Convert.ChangeType(FighterCount, GetFieldType(c, "maxPlayers") ?? typeof(int))); }
        }
        Scene();
    }

    // ------------------------------------------------------------------ validation

    static void Validate()
    {
        string proxy = AssetDatabase.FindAssets("SpellProxy t:Prefab").FirstOrDefault();
        notes.Add(proxy != null ? "OK  SpellProxy prefab" : "MISSING SpellProxy prefab (menu 1)");

        string np = AssetDatabase.FindAssets("NetworkedPlayer t:Prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
        if (np != null)
        {
            GameObject p = AssetDatabase.LoadAssetAtPath<GameObject>(np);
            notes.Add(p.GetComponent<PlayerHealth>() != null ? "OK  NetworkedPlayer has PlayerHealth" : "MISSING PlayerHealth on NetworkedPlayer (menu 1)");
            notes.Add(p.GetComponentInChildren<RemoteDamageable>(true) != null ? "OK  NetworkedPlayer has hurtbox" : "MISSING hurtbox on NetworkedPlayer (menu 1)");
        }
        else notes.Add("MISSING NetworkedPlayer prefab");

        Count<MatchManager>("MatchManager", 1);
        Count<ReadyButton>("ReadyButton", 1);
        Count<MatchHUD>("MatchHUD", 1);
        Count<FighterRig>("FighterRig", 1);
        Count<ElementMenuSelector>("ElementMenuSelector", 1);
        Count<LocalRigReferences>("LocalRigReferences", 1);
        Type gsmT = FindType("GameSceneManager");
        int gsmN = gsmT == null ? 0 : UnityEngine.Object.FindObjectsByType(gsmT, FindObjectsSortMode.None).Length;
        notes.Add((gsmN == 1 ? "OK  " : "CHECK ") + "GameSceneManager x" + gsmN + " (want 1 - it spawns your networked avatar)");
        foreach (string el in new[] { "Water", "Air", "Fire", "Earth" })
        {
            Type t = FindType(el + "HandBender");
            int n = t == null ? 0 : UnityEngine.Object.FindObjectsByType(t, FindObjectsSortMode.None).Length;
            notes.Add((n == 2 ? "OK  " : "CHECK ") + el + "HandBender x" + n + " (want 2)");
            Type u = FindType(el + "UltimateController");
            int un = u == null ? 0 : UnityEngine.Object.FindObjectsByType(u, FindObjectsSortMode.None).Length;
            notes.Add((un == 1 ? "OK  " : "CHECK ") + el + "UltimateController x" + un + " (want 1)");
        }
        if (PhotonNetwork.PhotonServerSettings == null) notes.Add("CHECK Photon server settings asset missing");
    }

    static void Count<T>(string label, int want) where T : UnityEngine.Object
    {
        int n = UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None).Length;
        notes.Add((n == want ? "OK  " : "CHECK ") + label + " x" + n + " (want " + want + ")");
    }

    // ------------------------------------------------------------------ helpers

    static T Ensure<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    static Type FindType(string name)
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type t = a.GetType(name);
            if (t != null) return t;
        }
        return null;
    }

    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static Type GetFieldType(object o, string field)
    {
        FieldInfo f = o.GetType().GetField(field, Flags);
        return f != null ? f.FieldType : null;
    }

    static object GetF(object o, string field)
    {
        FieldInfo f = o.GetType().GetField(field, Flags);
        return f != null ? f.GetValue(o) : null;
    }

    static void SetF(object o, string field, object value, bool quiet = false)
    {
        if (o == null) return;
        FieldInfo f = o.GetType().GetField(field, Flags);
        if (f == null) { if (!quiet) notes.Add("NOTE: " + o.GetType().Name + "." + field + " not found (assign by hand if needed)."); return; }
        try
        {
            if (value is string && f.FieldType.IsEnum) value = Enum.Parse(f.FieldType, (string)value);
            else if (value is Transform[] && f.FieldType == typeof(List<Transform>)) value = new List<Transform>((Transform[])value);
            else if (value is Transform && f.FieldType == typeof(GameObject)) value = ((Transform)value).gameObject;
            else if (value is Transform && f.FieldType != typeof(Transform) && typeof(Component).IsAssignableFrom(f.FieldType))
                value = ((Transform)value).GetComponent(f.FieldType);
            if (value is Component) { /* already right type */ }
            f.SetValue(o, value);
            if (o is UnityEngine.Object) EditorUtility.SetDirty((UnityEngine.Object)o);
        }
        catch (Exception e) { notes.Add("NOTE: could not set " + o.GetType().Name + "." + field + ": " + e.Message); }
    }

    static Material TempMat(Color c)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");
        Material m = new Material(s);
        m.color = c;
        return m;
    }

    static void EnsureTag(string tag)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) return;
        SerializedObject tm = new SerializedObject(assets[0]);
        SerializedProperty tags = tm.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++) if (tags.GetArrayElementAtIndex(i).stringValue == tag) return;
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        tm.ApplyModifiedProperties();
    }

    static bool OpenSceneByName(string sceneName)
    {
        string path = AssetDatabase.FindAssets(sceneName + " t:Scene").Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == sceneName);
        if (path == null) { notes.Add("WARNING: scene '" + sceneName + "' not found - open it yourself and run menu 2 / 3."); return false; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        return true;
    }

    static void Scene()
    {
        var sc = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(sc);
        if (!string.IsNullOrEmpty(sc.path)) EditorSceneManager.SaveScene(sc);
    }

    static void Done(string title)
    {
        StringBuilder sb = new StringBuilder();
        foreach (string n in notes) sb.AppendLine("- " + n);
        Debug.Log("[" + title + "]\n" + sb);
        EditorUtility.DisplayDialog(title, sb.Length > 0 ? sb.ToString() : "Done.", "OK");
    }
}
#endif
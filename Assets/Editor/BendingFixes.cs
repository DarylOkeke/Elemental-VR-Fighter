// Menu:  Bending > 5. Fix Floor + Add Mirror + Wrist HUD + Rig Height (both scenes)
//  - Floor: gives the flat floor a thick collider so thrown objects can't tunnel through it
//  - Rig:   sets the XR Origin's tracking origin to Floor (fixes "I'm floating above my avatar")
//  - Lobby: adds a mirror so you can see your own avatar
//  - Game:  adds a wrist HUD (role, what the trigger does, health, mana, team essence, ability messages)
// Safe to run more than once. Also used by Bending > 1. Build Everything.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static BendingEditorUtil;

public static class BendingFixes
{
    [MenuItem("Bending/5. Fix Floor + Add Mirror + Wrist HUD + Rig Height (both scenes)")]
    static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Warnings.Clear();
        int done = 0;
        foreach (var path in new[] { BendingSetup.LobbyScenePath, BendingSetup.GameScenePath })
        {
            if (!File.Exists(path)) { Warn($"{path} not found; run Bending > 1. Build Everything first."); continue; }
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            FixFloor();
            FixTracking();
            FixVoice();
            var rig = BendingLocomotionTools.FindRigRoot();
            if (rig != null) BendingLocomotionTools.AddLocomotion(rig);
            else Warn($"No XR Origin found in {Path.GetFileName(path)}.");
            if (path == BendingSetup.LobbyScenePath) AddMirror(); else AddWristHud();
            EditorSceneManager.SaveScene(scene);
            done++;
        }
        Report("Fixes applied", $"Updated {done} scene(s).\n\nLobby: stand in front of the mirror to see your avatar. " +
               "Game: look at your left wrist for role, ability, health and mana.");
    }

    [MenuItem("Bending/8. Add Wrist HUD To Open Scene")]
    static void AddHudMenu()
    {
        Warnings.Clear();
        AddWristHud();
        var scene = EditorSceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(scene.path))
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        Report("Wrist HUD", "The wrist HUD is on your left controller (if one already existed it was left alone). " +
               "If it sits in the wrong place, select WristHUD in the Hierarchy and adjust its local position.");
    }

    // ------------------------------------------------------------------ floor
    public static void FixFloor()
    {
        var f = GameObject.Find("Floor");
        if (f == null) return;
        var mc = f.GetComponent<MeshCollider>();
        if (mc == null) return;                                   // already a box collider
        UnityEngine.Object.DestroyImmediate(mc);
        var bc = f.AddComponent<BoxCollider>();
        var mf = f.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "Plane")
        {
            bc.size = new Vector3(10f, 0.5f, 10f);                // flat 10x10 mesh: add depth below the surface
            bc.center = new Vector3(0f, -0.25f, 0f);
        }
    }

    // ------------------------------------------------------------------ tracking origin
    public static void FixTracking()
    {
        var ot = FindType("XROrigin");
        if (ot == null) { Warn("XROrigin type not found; set Tracking Origin Mode = Floor on your XR Origin by hand."); return; }
        foreach (var o in UnityEngine.Object.FindObjectsByType(ot))
        {
            var comp = (Component)o;
            var so = new SerializedObject(comp);
            var p = so.FindProperty("m_RequestedTrackingOriginMode");
            if (p != null) { p.enumValueIndex = 2; so.ApplyModifiedPropertiesWithoutUndo(); }      // 0 NotSpecified, 1 Device, 2 Floor
            // "No Camera Floor Offset GameObject specified": point it at the camera's parent so the height offset never moves the whole rig
            var fo = so.FindProperty("m_CameraFloorOffsetObject");
            var cam = comp.GetComponentInChildren<Camera>(true);
            if (fo != null && fo.objectReferenceValue == null && cam != null && cam.transform.parent != null && cam.transform.parent != comp.transform)
            {
                fo.objectReferenceValue = cam.transform.parent.gameObject;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                var pi = ot.GetProperty("RequestedTrackingOriginMode");
                if (pi != null && pi.CanWrite) pi.SetValue(o, Enum.Parse(pi.PropertyType, "Floor"));
                else Warn("Could not set the XR Origin's Tracking Origin Mode; set it to Floor by hand.");
            }
            EditorUtility.SetDirty(comp);
        }
    }

    // ------------------------------------------------------------------ voice
    /// PhotonVoiceView already picks up the Primary Recorder; leaving "Use Primary Recorder" on as well causes the
    /// "recorder already added" error. Also sets the mic to 48 kHz (Quest / PC mics), which removes the resampling warning.
    public static void FixVoice()
    {
        var pt = FindType("Photon.Voice.PUN.PunVoiceClient");
        if (pt == null) return;
        foreach (var o in UnityEngine.Object.FindObjectsByType(pt))
        {
            var c = (Component)o;
            SetBoolOrProp(c, "usePrimaryRecorder", "UsePrimaryRecorder", false);
            var rt = FindType("Photon.Voice.Unity.Recorder");
            var rec = rt != null ? c.GetComponent(rt) : null;
            if (rec == null) continue;
            var pi = rec.GetType().GetProperty("SamplingRate");
            if (pi != null && pi.CanWrite)
            {
                try { pi.SetValue(rec, Enum.Parse(pi.PropertyType, "Sampling48000")); EditorUtility.SetDirty(rec); }
                catch (Exception) { /* leave the default */ }
            }
        }
    }

    // ------------------------------------------------------------------ lobby mirror
    public static void AddMirror()
    {
        if (GameObject.Find("Mirror") != null) return;

        var root = new GameObject("Mirror");
        root.transform.position = new Vector3(-1.8f, 1.0f, 1.6f);
        FaceOrigin(root.transform);

        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "MirrorQuad";
        UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
        quad.transform.SetParent(root.transform, false);
        quad.transform.localScale = new Vector3(-1.0f, 1.5f, 1f);        // negative X flips the picture like a real mirror

        var camGo = new GameObject("MirrorCamera");
        camGo.transform.SetParent(root.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.depth = -10;

        var sm = Add(root, "SimpleMirror");
        SetRef(sm, "quadRenderer", quad.GetComponent<Renderer>());
        SetRef(sm, "mirrorCamera", cam);

        var canvas = MakeWorldCanvas("MirrorLabel", root.transform.position + new Vector3(0, 0.95f, 0), new Vector2(400, 70), 0.002f);
        canvas.transform.rotation = root.transform.rotation;
        canvas.transform.SetParent(root.transform, true);
        MakeText(canvas.transform, "Label", "YOUR AVATAR", 36, Vector2.zero, new Vector2(380, 60));
    }

    // ------------------------------------------------------------------ game wrist HUD
    public static void AddWristHud()
    {
        if (GameObject.Find("WristHUD") != null) return;

        var lrrType = FindType("LocalRigReferences");
        Transform left = null;
        if (lrrType != null)
        {
            var found = UnityEngine.Object.FindObjectsByType(lrrType);
            if (found.Length > 0) left = new SerializedObject((Component)found[0]).FindProperty("leftHand")?.objectReferenceValue as Transform;
        }
        if (left == null) { Warn("No left controller found for the wrist HUD. Run Bending > 3. Wire Selected XR Rig first."); return; }

        var canvas = MakeWorldCanvas("WristHUD", Vector3.zero, new Vector2(620, 430), 0.0005f);
        foreach (var rc in canvas.GetComponents<UnityEngine.UI.GraphicRaycaster>()) UnityEngine.Object.DestroyImmediate(rc);
        var tracked = canvas.GetComponent(FindType("TrackedDeviceGraphicRaycaster") ?? typeof(UnityEngine.UI.GraphicRaycaster));
        if (tracked != null) UnityEngine.Object.DestroyImmediate(tracked);

        canvas.transform.SetParent(left, false);
        canvas.transform.localPosition = new Vector3(0f, 0.07f, 0.05f);
        canvas.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // lies on top of the wrist, readable when you look down at it
        canvas.transform.localScale = Vector3.one * 0.0005f;

        var t = canvas.transform;
        var left_ = TMPro.TextAlignmentOptions.Left;
        var role = MakeText(t, "Role", "Role", 38, new Vector2(0, 165), new Vector2(580, 50), left_);
        var ability = MakeText(t, "Ability", "Ability", 24, new Vector2(0, 105), new Vector2(580, 70), left_);
        var health = MakeText(t, "Health", "Health", 32, new Vector2(0, 40), new Vector2(580, 44), left_);
        var mana = MakeText(t, "Mana", "Mana", 32, new Vector2(0, -10), new Vector2(580, 44), left_);
        var essence = MakeText(t, "Essence", "Team essence", 32, new Vector2(0, -60), new Vector2(580, 44), left_);
        var msg = MakeText(t, "Message", "", 30, new Vector2(0, -125), new Vector2(580, 50), left_);
        msg.color = new Color(1f, 0.9f, 0.3f);

        var hud = Add(canvas, "PlayerHUD");
        SetRef(hud, "roleText", role);
        SetRef(hud, "abilityText", ability);
        SetRef(hud, "healthText", health);
        SetRef(hud, "manaText", mana);
        SetRef(hud, "essenceText", essence);
        SetRef(hud, "messageText", msg);
    }
}
// Menu:  Bending > 7. Clean Up XR Rig (select your working XR Origin first)
// For when you added the XR Interaction Toolkit Starter Assets rig (controllers, locomotion, gravity) and now have
// two rigs, double movement, falling through the floor or jumping forever. Run it ONCE PER SCENE:
//   1. Select the XR Origin you want to keep (the one with working controllers + locomotion) in the Hierarchy.
//   2. Run this. It will:
//      - delete every OTHER XR Origin (un-nesting yours first if it was a child of one)
//      - remove my SimpleLocomotion (the toolkit's locomotion replaces it) and any stray LocalRigReferences
//      - remove plain colliders from the origin root and make sure it has a CharacterController, which is what the
//        toolkit's Gravity Provider needs to detect the floor (without it you fall through, or can jump forever)
//      - re-wire LocalRigReferences (head + both hands) and add RigHeightFix
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static BendingEditorUtil;

public static class BendingRigCleanup
{
    [MenuItem("Bending/7. Clean Up XR Rig (select your working XR Origin first)")]
    static void Run()
    {
        var ot = FindType("XROrigin");
        var sel = Selection.activeGameObject;
        if (ot == null || sel == null)
        {
            EditorUtility.DisplayDialog("Clean up XR rig", "Select your working XR Origin in the Hierarchy first (the object with the XR Origin component), then run this again.", "OK");
            return;
        }
        Component oc = sel.GetComponent(ot);
        if (oc == null) oc = sel.GetComponentInChildren(ot, true);
        if (oc == null) oc = sel.GetComponentInParent(ot, true);
        if (oc == null)
        {
            EditorUtility.DisplayDialog("Clean up XR rig", "No XR Origin component found on the selected object, its children or its parents.", "OK");
            return;
        }

        Warnings.Clear();
        var origin = oc.gameObject;
        int removedOrigins = 0;

        // 1) only one XR Origin may remain
        foreach (var o in Object.FindObjectsByType(ot))
        {
            if (o == null) continue;                                  // already destroyed with its parent
            var other = ((Component)o).gameObject;
            if (other == origin) continue;
            if (origin.transform.IsChildOf(other.transform)) origin.transform.SetParent(null, true);   // yours was nested inside it
            Object.DestroyImmediate(other);
            removedOrigins++;
        }

        // 2) my locomotion / duplicate references go away
        var simple = FindType("SimpleLocomotion");
        if (simple != null) foreach (var c in Object.FindObjectsByType(simple)) if (c != null) Object.DestroyImmediate(c);
        foreach (var name in new[] { "LocalRigReferences", "RigHeightFix" })
        {
            var t = FindType(name);
            if (t == null) continue;
            foreach (var c in Object.FindObjectsByType(t))
                if (c != null && ((Component)c).gameObject != origin) Object.DestroyImmediate(c);
        }

        // 3) CharacterController instead of plain colliders on the origin root
        foreach (var col in origin.GetComponents<Collider>().Where(c => !(c is CharacterController)).ToArray())
            Object.DestroyImmediate(col);
        if (origin.GetComponent<CharacterController>() == null)
        {
            var cc = origin.AddComponent<CharacterController>();
            cc.height = 1.7f; cc.radius = 0.15f; cc.center = new Vector3(0f, 0.9f, 0f); cc.stepOffset = 0.3f;
        }

        // 4) wire it up again
        BendingSetup.WireRig(origin);
        BendingLocomotionTools.AddLocomotion(origin);     // adds RigHeightFix + SimpleGravity; skips SimpleLocomotion because the toolkit's locomotion is present
        if (origin.scene.path == BendingSetup.GameScenePath) BendingFixes.AddWristHud();   // the old rig's HUD was deleted with it

        var gt = FindType("GravityProvider");
        if (gt == null || Object.FindObjectsByType(gt).Length == 0)
            Warn("No Gravity Provider found in the scene. Without it you will not fall, which is fine, but check that your locomotion prefab is in the scene.");

        if (!string.IsNullOrEmpty(origin.scene.path))
        {
            EditorSceneManager.MarkSceneDirty(origin.scene);
            EditorSceneManager.SaveScene(origin.scene);
        }
        Report("XR rig cleaned up",
            $"Kept '{origin.name}'. Removed {removedOrigins} extra XR Origin(s), plain colliders on the origin root, and SimpleLocomotion.\n" +
            "The origin has a CharacterController now. Run this once in each scene, then press Play and check you stand on the floor.");
    }
}
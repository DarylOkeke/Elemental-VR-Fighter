using UnityEngine;

/// <summary>
/// Root component of Resources/Suhaas_PracticeRig.prefab (built by the "Suhaas/Build Practice Rig Prefab" menu item). Only holds
/// references; PracticeRigSpawner wires the scene-specific ones (head, player root, ground) and then activates the rig.
/// </summary>
public class PracticeRigHost : MonoBehaviour
{
    [Tooltip("Left hand anchor: the four hand benders (controller = LTouch) and the pose follower.")]
    public Transform leftAnchor;
    [Tooltip("Right hand anchor: the four hand benders (controller = RTouch) and the pose follower.")]
    public Transform rightAnchor;
    [Tooltip("Nested Giovanni ElementalBendingSystem instance: element selector, hip satchels, UltimateManager with the four ultimate controllers.")]
    public Transform bendingSystem;
}

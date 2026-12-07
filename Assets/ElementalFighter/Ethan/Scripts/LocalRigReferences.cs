using UnityEngine;

/// Put this on your XR Origin. Everything else finds the local head/hands through it.
public class LocalRigReferences : MonoBehaviour
{
    public static LocalRigReferences Instance { get; private set; }
    public Transform head;       // Main Camera
    public Transform leftHand;   // Left controller / hand anchor
    public Transform rightHand;  // Right controller / hand anchor

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }
}

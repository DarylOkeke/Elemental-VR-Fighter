using UnityEngine;

/// "Magic mirror": a camera sitting at the mirror looks back into the room and its picture is shown, flipped, on the quad.
/// Hierarchy (built by Bending > 5):  Mirror (this, faces you) / MirrorQuad (scale X is NEGATIVE = flip) / MirrorCamera
public class SimpleMirror : MonoBehaviour
{
    public Renderer quadRenderer;
    public Camera mirrorCamera;
    public int textureWidth = 512, textureHeight = 768;
    public float fieldOfView = 55f;
    public float cameraOffset = 0.05f;

    RenderTexture rt;

    void Awake()
    {
        rt = new RenderTexture(textureWidth, textureHeight, 24) { name = "MirrorRT" };
        rt.Create();
        mirrorCamera.targetTexture = rt;
        mirrorCamera.fieldOfView = fieldOfView;
        mirrorCamera.aspect = (float)textureWidth / textureHeight;
        mirrorCamera.clearFlags = CameraClearFlags.SolidColor;
        mirrorCamera.backgroundColor = new Color(0.12f, 0.14f, 0.2f);
        mirrorCamera.depth = -10;
        mirrorCamera.transform.localPosition = new Vector3(0, 0, -cameraOffset);
        mirrorCamera.transform.localRotation = Quaternion.Euler(0, 180, 0);   // looks out toward the viewer
        var listener = mirrorCamera.GetComponent<AudioListener>();
        if (listener) Destroy(listener);

        quadRenderer.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = rt };
    }

    void OnDestroy() { if (rt) { rt.Release(); Destroy(rt); } }
}

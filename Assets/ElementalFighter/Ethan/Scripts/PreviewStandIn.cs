using UnityEngine;

/// Used in the lobby mirror when no avatar models are registered yet: a simple body that follows your real
/// head and hands, tinted by your skin / clothes sliders. Only the mirror camera can see it (layer 31).
public class PreviewStandIn : MonoBehaviour
{
    Transform head, left, right, body;
    Material skin, cloth;

    void Awake()
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        skin = new Material(tmp.GetComponent<Renderer>().sharedMaterial);
        Destroy(tmp);
        cloth = new Material(skin);
        head = Make(PrimitiveType.Sphere, skin, Vector3.one * 0.24f);
        left = Make(PrimitiveType.Cube, skin, Vector3.one * 0.1f);
        right = Make(PrimitiveType.Cube, skin, Vector3.one * 0.1f);
        body = Make(PrimitiveType.Capsule, cloth, new Vector3(0.35f, 0.5f, 0.25f));
    }

    Transform Make(PrimitiveType type, Material mat, Vector3 scale)
    {
        var g = GameObject.CreatePrimitive(type);
        Destroy(g.GetComponent<Collider>());
        g.GetComponent<Renderer>().sharedMaterial = mat;
        g.layer = AvatarAppearance.MirrorLayer;
        g.transform.SetParent(transform, false);
        g.transform.localScale = scale;
        return g.transform;
    }

    void Update()
    {
        var rig = LocalRigReferences.Instance;
        if (rig == null || rig.head == null) return;

        var s = AvatarProfile.Current.sliders;
        Tint(skin, Color.HSVToRGB(s[(int)AvatarSliderId.SkinHue], 0.45f, Mathf.Lerp(0.3f, 1f, s[(int)AvatarSliderId.SkinBrightness])));
        Tint(cloth, Color.HSVToRGB(s[(int)AvatarSliderId.ClothesHue], 0.7f, Mathf.Lerp(0.3f, 1f, s[(int)AvatarSliderId.ClothesBrightness])));

        head.position = rig.head.position;
        head.rotation = rig.head.rotation;
        if (rig.leftHand) left.SetPositionAndRotation(rig.leftHand.position, rig.leftHand.rotation);
        if (rig.rightHand) right.SetPositionAndRotation(rig.rightHand.position, rig.rightHand.rotation);

        float floorY = rig.transform.position.y;
        float h = Mathf.Max(0.4f, rig.head.position.y - floorY - 0.2f);
        Vector3 fwd = Vector3.ProjectOnPlane(rig.head.forward, Vector3.up);
        body.position = new Vector3(rig.head.position.x, floorY + h * 0.5f, rig.head.position.z);
        body.localScale = new Vector3(0.35f, h * 0.5f, 0.25f);
        if (fwd.sqrMagnitude > 0.001f) body.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
    }

    static void Tint(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }
}

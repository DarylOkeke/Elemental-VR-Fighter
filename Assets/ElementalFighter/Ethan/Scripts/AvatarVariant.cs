using UnityEngine;
using UnityEngine.Rendering;

/// Put on the ROOT of each avatar model prefab (Humanoid rig). Fill the arrays in the inspector.
/// Each customizable "element" is a list of child GameObjects; the avatar data just picks an index.
public class AvatarVariant : MonoBehaviour
{
    public Animator animator;
    [Header("Renderers that would block the owner's own view (head, hair, hats, glasses)")]
    public Renderer[] headRenderers;
    [Header("Tintable renderers (materials need _BaseColor or _Color)")]
    public Renderer[] skinRenderers, hairRenderers, clothesRenderers;
    [Header("Swappable elements")]
    public GameObject[] hats, glasses, hairStyles, clothesOptions;
    [Header("Anchors for scale/offset sliders")]
    public Transform hatAnchor, glassesAnchor, leftEye, rightEye;

    Vector3 baseScale, spineBase, headBase, lHandBase, rHandBase, hatScale, hatPos, glassesScale, eyeL, eyeR;
    Transform spine, head, lHand, rHand;
    MaterialPropertyBlock mpb;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    void Awake()
    {
        if (!animator) animator = GetComponentInChildren<Animator>();
        mpb = new MaterialPropertyBlock();
        baseScale = transform.localScale;
        spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        spineBase = spine ? spine.localScale : Vector3.one;
        headBase = head ? head.localScale : Vector3.one;
        lHandBase = lHand ? lHand.localScale : Vector3.one;
        rHandBase = rHand ? rHand.localScale : Vector3.one;
        if (hatAnchor) { hatScale = hatAnchor.localScale; hatPos = hatAnchor.localPosition; }
        if (glassesAnchor) glassesScale = glassesAnchor.localScale;
        if (leftEye) eyeL = leftEye.localScale;
        if (rightEye) eyeR = rightEye.localScale;
    }

    /// Moves head-ish renderers (head, hair, hats, glasses) to a layer. Used so only the lobby mirror camera sees them.
    public void SetHeadLayer(int layer)
    {
        foreach (var r in headRenderers) if (r) r.gameObject.layer = layer;
    }

    public void HideHeadFromOwner()
    {
        foreach (var r in headRenderers) if (r) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    public void Apply(AvatarData d)
    {
        Select(hats, d.hat); Select(glasses, d.glasses); Select(hairStyles, d.hair); Select(clothesOptions, d.clothes);
        float S(AvatarSliderId id) => d.sliders[(int)id];

        transform.localScale = baseScale * Mathf.Lerp(0.7f, 1.3f, S(AvatarSliderId.Height));
        if (spine) { float w = Mathf.Lerp(0.8f, 1.35f, S(AvatarSliderId.BodyWidth)); spine.localScale = Vector3.Scale(spineBase, new Vector3(w, 1, w)); }
        if (head) head.localScale = headBase * Mathf.Lerp(0.7f, 1.4f, S(AvatarSliderId.HeadSize));
        float hs = Mathf.Lerp(0.7f, 1.6f, S(AvatarSliderId.HandSize));
        if (lHand) lHand.localScale = lHandBase * hs;
        if (rHand) rHand.localScale = rHandBase * hs;
        if (hatAnchor)
        {
            hatAnchor.localScale = hatScale * Mathf.Lerp(0.6f, 1.6f, S(AvatarSliderId.HatSize));
            hatAnchor.localPosition = hatPos + Vector3.up * Mathf.Lerp(-0.05f, 0.05f, S(AvatarSliderId.HatHeight));
        }
        if (glassesAnchor) glassesAnchor.localScale = glassesScale * Mathf.Lerp(0.7f, 1.4f, S(AvatarSliderId.GlassesSize));
        float es = Mathf.Lerp(0.6f, 1.8f, S(AvatarSliderId.EyeSize));
        if (leftEye) leftEye.localScale = eyeL * es;
        if (rightEye) rightEye.localScale = eyeR * es;

        Tint(skinRenderers, Color.HSVToRGB(S(AvatarSliderId.SkinHue), 0.45f, Mathf.Lerp(0.3f, 1f, S(AvatarSliderId.SkinBrightness))));
        Tint(hairRenderers, Color.HSVToRGB(S(AvatarSliderId.HairHue), 0.7f, 0.8f));
        Tint(clothesRenderers, Color.HSVToRGB(S(AvatarSliderId.ClothesHue), 0.7f, Mathf.Lerp(0.3f, 1f, S(AvatarSliderId.ClothesBrightness))));
    }

    static void Select(GameObject[] list, int index)
    {
        if (list == null) return;
        for (int i = 0; i < list.Length; i++) if (list[i]) list[i].SetActive(i == index);   // index -1 => all off
    }

    void Tint(Renderer[] rs, Color c)
    {
        if (rs == null) return;
        foreach (var r in rs)
        {
            if (!r) continue;
            r.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColorId, c);   // URP/HDRP Lit
            mpb.SetColor(ColorId, c);       // Built-in Standard
            r.SetPropertyBlock(mpb);
        }
    }
}

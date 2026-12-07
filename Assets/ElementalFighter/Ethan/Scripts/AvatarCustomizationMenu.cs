using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// World-space VR menu (Canvas + TrackedDeviceGraphicRaycaster). Wire:
///  - 13 UI Sliders into `sliders` in AvatarSliderId order
///  - Prev/Next buttons -> PrevAvatar/NextAvatar, PrevHat/NextHat, etc.
/// Edits update the lobby mirror instantly (AvatarProfile.Changed) and are pushed to Photon (throttled),
/// so they also update live on remote clients when used in the game scene.
public class AvatarCustomizationMenu : MonoBehaviour
{
    [SerializeField] Slider[] sliders = new Slider[AvatarData.SliderCount];
    [SerializeField] TMP_Text[] sliderLabels;
    [SerializeField] int avatarCount = 3, hatCount = 4, glassesCount = 3, hairCount = 4, clothesCount = 3;
    [SerializeField] float pushInterval = 0.25f;

    bool dirty;
    float nextPush;

    void Start()
    {
        AvatarProfile.Load();
        var app = FindAnyObjectByType<AvatarAppearance>();
        if (app != null && app.VariantCount > 0) avatarCount = app.VariantCount;      // always match the registered avatars
        Debug.Log($"[Avatar] menu: {avatarCount} avatar(s), {hatCount} hat option(s) (+ none), {glassesCount} glasses option(s) (+ none)");
        var d = AvatarProfile.Current;
        for (int i = 0; i < sliders.Length && i < AvatarData.SliderCount; i++)
        {
            int idx = i;
            if (!sliders[i]) continue;
            sliders[i].minValue = 0f; sliders[i].maxValue = 1f;
            sliders[i].SetValueWithoutNotify(d.sliders[i]);
            sliders[i].onValueChanged.AddListener(v => { AvatarProfile.Current.sliders[idx] = v; MarkDirty(); });
            if (sliderLabels != null && i < sliderLabels.Length && sliderLabels[i])
                sliderLabels[i].text = ((AvatarSliderId)i).ToString();
        }
    }

    public void NextAvatar() { Step(ref AvatarProfile.Current.avatar, +1, 0, avatarCount); }
    public void PrevAvatar() { Step(ref AvatarProfile.Current.avatar, -1, 0, avatarCount); }
    public void NextHat() { Step(ref AvatarProfile.Current.hat, +1, -1, hatCount); }
    public void PrevHat() { Step(ref AvatarProfile.Current.hat, -1, -1, hatCount); }
    public void NextGlasses() { Step(ref AvatarProfile.Current.glasses, +1, -1, glassesCount); }
    public void PrevGlasses() { Step(ref AvatarProfile.Current.glasses, -1, -1, glassesCount); }
    public void NextHair() { Step(ref AvatarProfile.Current.hair, +1, 0, hairCount); }
    public void PrevHair() { Step(ref AvatarProfile.Current.hair, -1, 0, hairCount); }
    public void NextClothes() { Step(ref AvatarProfile.Current.clothes, +1, 0, clothesCount); }
    public void PrevClothes() { Step(ref AvatarProfile.Current.clothes, -1, 0, clothesCount); }

    void Step(ref int value, int dir, int min, int count)
    {
        int total = count - min;                         // hats/glasses include the "-1 = none" option
        value = min + (((value - min + dir) % total) + total) % total;
        MarkDirty();
    }

    void MarkDirty() { dirty = true; AvatarProfile.NotifyChanged(); }

    void Update()
    {
        if (dirty && Time.time >= nextPush) { dirty = false; nextPush = Time.time + pushInterval; AvatarProfile.Push(); }
    }

    void OnDisable() { if (dirty) { dirty = false; AvatarProfile.Push(); } }
}
using TMPro;
using UnityEngine;

/// <summary>Lobby-scene element selection. Buttons call PickWater/PickAir/... ; choice is carried into the game scene.</summary>
public class ElementPicker : MonoBehaviour
{
    public TMP_Text currentLabel;

    static readonly string[] Names = { "Water", "Air", "Fire", "Earth", "Avatar (all four)" };

    void Start()
    {
        FightProfile.Load();
        FightProfile.Push();
        Refresh();
    }

    public void PickWater() { Pick(0); }
    public void PickAir() { Pick(1); }
    public void PickFire() { Pick(2); }
    public void PickEarth() { Pick(3); }
    public void PickAvatar() { Pick(4); }

    void Pick(int i) { FightProfile.SetElement(i); Refresh(); }

    void Refresh()
    {
        if (currentLabel != null) currentLabel.text = "Element: " + Names[(int)FightProfile.Element];
    }
}

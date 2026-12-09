using System;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Lobby scene: hook the four element buttons to PickFire/PickWater/PickEarth/PickAir.
/// The choice lives in the Photon player properties, so it follows the player into the arena.
/// </summary>
public class LobbyElementPicker : MonoBehaviour
{
    [Serializable] public class ElementEvent : UnityEvent<ElementType> { }

    public ElementType defaultElement = ElementType.Fire;
    public ElementEvent onElementChanged = new ElementEvent();   // use this to highlight the selected button

    private void Start()
    {
        if (MatchKeys.HasElement(PhotonNetwork.LocalPlayer))
        {
            onElementChanged?.Invoke(MatchKeys.GetElement(PhotonNetwork.LocalPlayer));
        }
        else
        {
            Pick(defaultElement);
        }
    }

    public void Pick(ElementType element)
    {
        MatchKeys.SetLocal(MatchKeys.Element, (int)element);
        onElementChanged?.Invoke(element);
    }

    public void PickFire() => Pick(ElementType.Fire);
    public void PickWater() => Pick(ElementType.Water);
    public void PickEarth() => Pick(ElementType.Earth);
    public void PickAir() => Pick(ElementType.Air);
}
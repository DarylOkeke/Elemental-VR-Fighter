using System;
using UnityEngine;

public class ElementSelectionMenu : MonoBehaviour
{
    public ElementType currentElement = ElementType.Fire;
    public event Action<ElementType> OnElementChanged;

    public void SelectFire()
    {
        SelectElement(ElementType.Fire);
    }

    public void SelectWater()
    {
        SelectElement(ElementType.Water);
    }

    public void SelectEarth()
    {
        SelectElement(ElementType.Earth);
    }

    public void SelectAir()
    {
        SelectElement(ElementType.Air);
    }

    public void SelectElement(ElementType newElement)
    {
        if (currentElement == newElement)
        {
            return;
        }

        currentElement = newElement;
        Debug.Log($"[ElementSelectionMenu] Active element switched to: {currentElement}");

        if (OnElementChanged != null)
        {
            OnElementChanged.Invoke(currentElement);
        }
    }
}
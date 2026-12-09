using TMPro;
using UnityEngine;

/// <summary>Shows the currently picked element in the lobby. Wired to LobbyElementPicker.onElementChanged.</summary>
public class LobbyElementLabel : MonoBehaviour
{
    public TMP_Text label;

    public void Show(ElementType element)
    {
        if (label == null) return;
        label.text = "Your element: " + element;
        switch (element)
        {
            case ElementType.Fire: label.color = new Color(1.00f, 0.45f, 0.20f); break;
            case ElementType.Water: label.color = new Color(0.30f, 0.70f, 1.00f); break;
            case ElementType.Earth: label.color = new Color(0.55f, 0.80f, 0.35f); break;
            case ElementType.Air: label.color = new Color(0.85f, 0.96f, 1.00f); break;
            default: label.color = Color.white; break;
        }
    }
}

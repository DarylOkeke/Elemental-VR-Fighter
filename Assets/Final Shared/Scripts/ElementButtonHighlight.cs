using TMPro;
using UnityEngine;

/// <summary>
/// Lobby scene. Listens to LobbyElementPicker.onElementChanged (wired by Fighter Match > Setup Lobby)
/// and shows which element is selected: a label plus a slightly enlarged button.
/// </summary>
public class ElementButtonHighlight : MonoBehaviour
{
    public TMP_Text label;
    public ElementType[] elements;     // parallel to buttons
    public Transform[] buttons;
    public float selectedScale = 1.15f;

    public void Show(ElementType selected)
    {
        if (label != null)
        {
            label.text = "Selected: " + selected;
        }

        if (elements == null || buttons == null)
        {
            return;
        }

        int count = Mathf.Min(elements.Length, buttons.Length);
        for (int i = 0; i < count; i++)
        {
            if (buttons[i] != null)
            {
                buttons[i].localScale = Vector3.one * (elements[i] == selected ? selectedScale : 1f);
            }
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// XR poke controls sit in the practice room, apart from the team rig
public sealed class PracticeConsole : MonoBehaviour
{
    Transform hand;
    GameObject panel;
    XRPokeInteractor poke;
    InputAction positionAction;
    InputAction rotationAction;
    InputAction trackedAction;
    bool allowed;
    bool stockPoke;

    public void Initialize(Transform trackingSpace, Action shot, Action trial, Action reset, Action save, Action load, bool useStockPoke = false)
    {
        var manager = FindAnyObjectByType<XRInteractionManager>();
        if (manager == null)
        {
            var managerObject = new GameObject("Practice XR interactions");
            managerObject.transform.SetParent(transform, false);
            manager = managerObject.AddComponent<XRInteractionManager>();
        }

        panel = new GameObject("Practice console");
        panel.transform.SetParent(transform, false);
        panel.transform.position = new Vector3(1.95f, 1.17f, -2.45f);
        panel.SetActive(false);
        CreateStand();
        AddButton(manager, "Shot", -.52f, new Color(.88f, .47f, .17f), shot);
        AddButton(manager, "Trial", -.26f, new Color(.19f, .67f, .64f), trial);
        AddButton(manager, "Reset", 0f, new Color(.28f, .44f, .78f), reset);
        AddButton(manager, "Save", .26f, new Color(.28f, .50f, .52f), save);
        AddButton(manager, "Load", .52f, new Color(.34f, .42f, .68f), load);

        stockPoke = useStockPoke;
        if (stockPoke) return;

        var trackedHand = new GameObject("Practice left hand");
        trackedHand.transform.SetParent(trackingSpace, false);
        hand = trackedHand.transform;
        trackedHand.SetActive(false);
        var tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        tip.name = "Poke tip";
        tip.transform.SetParent(hand, false);
        tip.transform.localPosition = new Vector3(0, 0, .055f);
        tip.transform.localScale = Vector3.one * .034f;
        tip.GetComponent<Collider>().enabled = false;
        poke = tip.AddComponent<XRPokeInteractor>();
        poke.interactionManager = manager;
        poke.requirePokeFilter = false;
        poke.keepSelectedTargetValid = false;
        poke.enableUIInteraction = false;
        poke.pokeDepth = .05f;
        poke.pokeWidth = .018f;
        poke.pokeSelectWidth = .024f;
        poke.pokeHoverRadius = .025f;

        positionAction = new InputAction(type: InputActionType.Value, binding: "<XRController>{LeftHand}/devicePosition");
        rotationAction = new InputAction(type: InputActionType.Value, binding: "<XRController>{LeftHand}/deviceRotation");
        trackedAction = new InputAction(type: InputActionType.Button, binding: "<XRController>{LeftHand}/isTracked");
        positionAction.Enable();
        rotationAction.Enable();
        trackedAction.Enable();
    }

    public void Tick(bool show, bool canPoke)
    {
        if (panel == null) return;
        if (panel.activeSelf != show) panel.SetActive(show);
        allowed = show && canPoke && (stockPoke || trackedAction.IsPressed());
        if (stockPoke) return;
        if (!allowed)
        {
            if (hand.gameObject.activeSelf) hand.gameObject.SetActive(false);
            return;
        }

        hand.localPosition = positionAction.ReadValue<Vector3>();
        hand.localRotation = rotationAction.ReadValue<Quaternion>();
        if (!hand.gameObject.activeSelf) hand.gameObject.SetActive(true);
    }

    void CreateStand()
    {
        StandPart("Console face", new Vector3(0f, 0f, .055f), new Vector3(1.28f, .26f, .07f));
        StandPart("Console base", new Vector3(0f, -.56f, .10f), new Vector3(.95f, 1.12f, .12f));
    }

    void StandPart(string title, Vector3 position, Vector3 scale)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = title;
        part.transform.SetParent(panel.transform, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Collider>().enabled = false;
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", new Color(.14f, .22f, .29f));
        part.GetComponent<Renderer>().SetPropertyBlock(tint);
    }

    void AddButton(XRInteractionManager manager, string title, float x, Color color, Action invoke)
    {
        var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
        button.name = title + " poke button";
        button.SetActive(false);
        button.transform.SetParent(panel.transform, false);
        button.transform.localPosition = new Vector3(x, 0, 0);
        button.transform.localScale = new Vector3(.18f, .13f, .06f);
        var renderer = button.GetComponent<Renderer>();
        var props = new MaterialPropertyBlock();
        props.SetColor("_BaseColor", color);
        renderer.SetPropertyBlock(props);

        var interactable = button.AddComponent<XRSimpleInteractable>();
        interactable.interactionManager = manager;
        interactable.colliders.Add(button.GetComponent<Collider>());
        interactable.selectEntered.AddListener(_ => { if (allowed) invoke(); });

        var label = new GameObject(title, typeof(RectTransform));
        label.transform.SetParent(panel.transform, false);
        label.transform.localPosition = new Vector3(x, .002f, -.039f);
        label.transform.localScale = Vector3.one * .0014f;
        label.GetComponent<RectTransform>().sizeDelta = new Vector2(125, 80);
        label.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var text = label.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 29;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = title;
        text.raycastTarget = false;
        button.SetActive(true);
    }

    void OnDestroy()
    {
        positionAction?.Dispose();
        rotationAction?.Dispose();
        trackedAction?.Dispose();
        if (hand != null) Destroy(hand.gameObject);
    }
}

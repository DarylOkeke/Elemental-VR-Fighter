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
    bool hardSelected;
    Transform face;
    Text modeDetails;
    Text toolStatus;
    Text comfortCaption;
    Renderer comfortKey;
    Func<bool> comfortState;
    bool lastComfortState;
    float statusUntil;
    Renderer standardKey;
    Renderer hardKey;
    Material kioskMaterial;

    static readonly Color Ink = new Color(.025f, .055f, .075f);
    static readonly Color Trim = new Color(.22f, .34f, .40f);
    static readonly Color Teal = new Color(.25f, .91f, .76f);
    static readonly Color Amber = new Color(1f, .70f, .37f);

    public void Initialize(Transform trackingSpace, Action shot, Action trial, Action reset, Action save, Action load, bool useStockPoke = false, Action<bool> startSurvival = null,
        Action toggleComfort = null, Func<bool> isComfortOn = null, Func<string> recordStatus = null)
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
        panel.transform.SetPositionAndRotation(new Vector3(1.95f, 1.18f, -2.45f), Quaternion.Euler(0, 18, 0));
        panel.SetActive(false);
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if (shader != null) kioskMaterial = new Material(shader);
        CreateStand();
        BuildScreen();

        standardKey = AddButton(manager, "Standard", new Vector2(-.33f, -.025f), new Vector2(.30f, .125f),
            Trim, () => SelectMode(false));
        hardKey = AddButton(manager, "Hard", new Vector2(.005f, -.025f), new Vector2(.30f, .125f),
            Trim, () => SelectMode(true));
        AddButton(manager, "Start Survival", new Vector2(.35f, -.025f), new Vector2(.32f, .125f),
            new Color(.08f, .51f, .43f), () =>
            {
                if (startSurvival != null) startSurvival(hardSelected);
                else trial?.Invoke();
            }, "START");
        SelectMode(false);

        var toolsTint = new Color(.16f, .26f, .33f);
        var toolSize = new Vector2(.187f, .108f);
        AddButton(manager, "Shot", new Vector2(-.418f, -.272f), toolSize, toolsTint, shot);
        AddButton(manager, "Reset", new Vector2(-.209f, -.272f), toolSize, toolsTint, reset);
        AddButton(manager, "Save", new Vector2(0f, -.272f), toolSize, toolsTint, () =>
        {
            save?.Invoke();
            ShowToolStatus(recordStatus?.Invoke());
        });
        AddButton(manager, "Load", new Vector2(.209f, -.272f), toolSize, toolsTint, () =>
        {
            load?.Invoke();
            ShowToolStatus(recordStatus?.Invoke());
        });
        if (toggleComfort != null && isComfortOn != null)
        {
            comfortState = isComfortOn;
            var comfortPoint = new Vector2(.418f, -.272f);
            comfortKey = AddButton(manager, "Comfort", comfortPoint, toolSize, toolsTint, () =>
            {
                toggleComfort();
                ShowToolStatus(comfortState() ? "Dash vignette on" : "Dash vignette off");
            }, "");
            comfortCaption = Label("Comfort status", new Vector3(comfortPoint.x, comfortPoint.y, -.101f),
                toolSize, "", 22, Color.white, FontStyle.Bold);
            RefreshComfort(isComfortOn());
        }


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
        if (toolStatus != null && statusUntil > 0f && Time.unscaledTime >= statusUntil)
        {
            toolStatus.text = "";
            statusUntil = 0f;
        }
        if (comfortState != null && comfortState() != lastComfortState) RefreshComfort(!lastComfortState);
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

    public bool IsNear(Vector3 point)
    {
        return panel != null && (panel.transform.position - point).sqrMagnitude <= 2.25f;
    }

    void SelectMode(bool hard)
    {
        hardSelected = hard;
        Tint(standardKey, hard ? Trim : new Color(.07f, .45f, .40f));
        Tint(hardKey, hard ? new Color(.55f, .29f, .10f) : Trim);
        modeDetails.text = hard ? "HARD  /  faster shots" : "STANDARD  /  clean dodges";
        modeDetails.color = hard ? Amber : Teal;
    }

    void ShowToolStatus(string message)
    {
        toolStatus.text = message ?? "";
        statusUntil = Time.unscaledTime + 4f;
    }

    void RefreshComfort(bool enabled)
    {
        lastComfortState = enabled;
        comfortCaption.text = enabled ? "Comfort ON" : "Comfort OFF";
        Tint(comfortKey, enabled ? new Color(.07f, .45f, .40f) : new Color(.16f, .26f, .33f));
    }


    void CreateStand()
    {
        var root = panel.transform;
        Shape(root, "Console foot", new Vector3(0, -1.11f, .10f), new Vector3(.78f, .10f, .54f), Ink);
        Shape(root, "Console pedestal", new Vector3(0, -.63f, .14f), new Vector3(.37f, .92f, .21f), Trim);
        Shape(root, "Pedestal insert", new Vector3(0, -.64f, .025f), new Vector3(.21f, .60f, .025f), Ink);
        Shape(root, "Pedestal light", new Vector3(0, -.56f, .009f), new Vector3(.027f, .34f, .007f), Teal);

        face = new GameObject("Angled controls").transform;
        face.SetParent(root, false);
        face.localRotation = Quaternion.Euler(14, 0, 0);
        Shape(face, "Console housing", new Vector3(0, -.027f, .087f), new Vector3(1.18f, .78f, .19f), Ink);
        Shape(face, "Outer bezel", new Vector3(0, -.027f, .012f), new Vector3(1.12f, .72f, .058f), Trim);
        Shape(face, "Screen recess", new Vector3(0, .13f, -.025f), new Vector3(1.055f, .355f, .028f), Ink);
        Shape(face, "Utility recess", new Vector3(0, -.270f, -.024f), new Vector3(1.055f, .283f, .027f), Ink);
        Shape(face, "Left accent", new Vector3(-.526f, .246f, -.040f), new Vector3(.012f, .108f, .009f), Teal);
        Shape(face, "Right accent", new Vector3(.526f, .246f, -.040f), new Vector3(.012f, .108f, .009f), Amber);
    }

    void BuildScreen()
    {
        Label("Header", new Vector3(-.014f, .252f, -.045f), new Vector2(.93f, .065f),
            "SURVIVAL", 35, Color.white, FontStyle.Bold);
        modeDetails = Label("Selected mode", new Vector3(0, .158f, -.045f), new Vector2(.93f, .046f),
            "", 27, Teal, FontStyle.Bold);
        Label("Start hint", new Vector3(0, .101f, -.045f), new Vector2(.91f, .038f),
            "Pick a mode, then press Start.", 24, new Color(.77f, .85f, .88f));
        Label("Utility heading", new Vector3(0, -.174f, -.046f), new Vector2(.92f, .041f),
            "PRACTICE TOOLS", 23, new Color(.67f, .78f, .82f), FontStyle.Bold);
        toolStatus = Label("Tool confirmation", new Vector3(0, -.367f, -.045f), new Vector2(1.01f, .039f),
            "", 22, Teal, FontStyle.Bold);
    }

    Renderer AddButton(XRInteractionManager manager, string title, Vector2 point, Vector2 size, Color color,
        Action invoke, string caption = null)
    {
        Vector3 center = new Vector3(point.x, point.y, -.071f);
        Shape(face, title + " well", center + Vector3.forward * .024f,
            new Vector3(size.x + .025f, size.y + .018f, .021f), Ink);
        var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
        button.name = title + " poke button";
        button.SetActive(false);
        button.transform.SetParent(face, false);
        button.transform.localPosition = center;
        button.transform.localScale = new Vector3(size.x, size.y, .053f);
        var renderer = button.GetComponent<Renderer>();
        if (kioskMaterial != null) renderer.sharedMaterial = kioskMaterial;
        Tint(renderer, color);

        var interactable = button.AddComponent<XRSimpleInteractable>();
        interactable.interactionManager = manager;
        interactable.colliders.Add(button.GetComponent<Collider>());
        interactable.selectEntered.AddListener(_ => { if (allowed) invoke?.Invoke(); });

        Label(title + " caption", center - Vector3.forward * .030f, size,
            caption ?? title, 28, Color.white, FontStyle.Bold);
        button.SetActive(true);
        return renderer;
    }

    Text Label(string name, Vector3 position, Vector2 size, string caption, int fontSize, Color color,
        FontStyle style = FontStyle.Normal)
    {
        const float scale = .0014f;
        var canvas = new GameObject(name, typeof(RectTransform), typeof(Canvas));
        var rect = (RectTransform)canvas.transform;
        rect.SetParent(face, false);
        rect.localPosition = position;
        rect.localScale = Vector3.one * scale;
        rect.sizeDelta = size / scale;
        canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        var label = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        label.transform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontStyle = style;
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = color;
        label.raycastTarget = false;
        label.text = caption;
        return label;
    }

    void Shape(Transform parent, string name, Vector3 position, Vector3 size, Color color)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        part.GetComponent<Collider>().enabled = false;
        var renderer = part.GetComponent<Renderer>();
        if (kioskMaterial != null) renderer.sharedMaterial = kioskMaterial;
        Tint(renderer, color);
    }

    static void Tint(Renderer renderer, Color color)
    {
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", color);
        tint.SetColor("_Color", color);
        renderer.SetPropertyBlock(tint);
    }

    void OnDestroy()
    {
        positionAction?.Dispose();
        rotationAction?.Dispose();
        trackedAction?.Dispose();
        if (kioskMaterial != null) Destroy(kioskMaterial);
        if (hand != null) Destroy(hand.gameObject);
    }
}

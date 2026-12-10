using System.Collections;
using UnityEngine;

public class ElementMenuSelector : MonoBehaviour
{
    public enum BendingElement
    {
        Water,
        Air,
        Fire,
        Earth,
        Avatar
    }

    [Header("Controls (Right Controller)")]
    public OVRInput.Controller menuController = OVRInput.Controller.RTouch;
    public OVRInput.Button holdMenuButton = OVRInput.Button.PrimaryThumbstick;
    public float stickSelectDeadzone = 0.35f;

    [Header("Active Mode")]
    public BendingElement currentElement = BendingElement.Water;

    [Header("References (Auto-Found if Empty)")]
    public Transform headTransform;
    public Transform rightHandAnchor;
    public VRThumbstickLocomotion locomotion;

    [Header("Element Bending Scripts (Auto-Found if Empty)")]
    public MonoBehaviour[] waterBenders;
    public MonoBehaviour[] airBenders;
    public MonoBehaviour[] fireBenders;
    public MonoBehaviour[] earthBenders;

    [Header("3D Radial Menu Layout")]
    public float menuRadius = 0.17f;
    public float menuHeightOffset = 0.20f;
    public float menuForwardOffset = 0.26f;
    public float normalNodeScale = 0.048f;
    public float hoveredNodeScale = 0.072f;

    private bool isMenuOpen = false;
    private bool savedSnapTurnState = true;
    private BendingElement hoveredElement;

    private BendingElement leftAvatarElement = BendingElement.Water;
    private BendingElement rightAvatarElement = BendingElement.Water;

    private GameObject menuRoot;
    private Transform[] optionNodes;
    private Renderer[] optionRenderers;
    private TextMesh[] optionLabels;
    private Vector2[] optionDirections;

    private readonly Color[] elementColors = new Color[]
    {
        new Color(0.15f, 0.60f, 1.00f, 1f),
        new Color(0.85f, 0.96f, 1.00f, 1f),
        new Color(1.00f, 0.35f, 0.10f, 1f),
        new Color(0.45f, 0.72f, 0.28f, 1f),
        new Color(1.00f, 0.85f, 0.30f, 1f)
    };

    private void Start()
    {
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        if (locomotion == null)
        {
            locomotion = GetComponentInParent<VRThumbstickLocomotion>();
            if (locomotion == null)
            {
                locomotion = FindFirstObjectByType<VRThumbstickLocomotion>();
            }
        }

        if (waterBenders == null || waterBenders.Length == 0)
        {
            waterBenders = GetComponentsInChildren<WaterHandBender>(true);
        }

        if (airBenders == null || airBenders.Length == 0)
        {
            airBenders = GetComponentsInChildren<AirHandBender>(true);
        }

        if (fireBenders == null || fireBenders.Length == 0)
        {
            fireBenders = GetComponentsInChildren<FireHandBender>(true);
        }

        if (earthBenders == null || earthBenders.Length == 0)
        {
            earthBenders = GetComponentsInChildren<EarthHandBender>(true);
        }

        if (rightHandAnchor == null)
        {
            WaterHandBender[] wb = GetComponentsInChildren<WaterHandBender>(true);
            for (int i = 0; i < wb.Length; i++)
            {
                if (wb[i].controller == OVRInput.Controller.RTouch)
                {
                    rightHandAnchor = wb[i].transform;
                    break;
                }
            }
        }

        BuildRadialMenuVisuals();
        hoveredElement = currentElement;
        ApplyActiveElement(currentElement);
    }

    private void Update()
    {
        bool holdingMenu = OVRInput.Get(holdMenuButton, menuController);

        if (holdingMenu && !isMenuOpen)
        {
            OpenMenu();
        }
        else if (holdingMenu && isMenuOpen)
        {
            UpdateMenuSelection();
        }
        else if (!holdingMenu && isMenuOpen)
        {
            CloseAndConfirmMenu();
        }

        if (!isMenuOpen && currentElement == BendingElement.Avatar)
        {
            UpdateAvatarHand(OVRInput.Controller.LTouch, ref leftAvatarElement);
            UpdateAvatarHand(OVRInput.Controller.RTouch, ref rightAvatarElement);
        }
    }

    private void UpdateAvatarHand(OVRInput.Controller handController, ref BendingElement activeHandElement)
    {
        bool holdingGrip = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, handController);
        bool holdingTrigger = OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, handController);

        if (holdingGrip || holdingTrigger)
        {
            return;
        }

        bool holdAirBtn = OVRInput.Get(OVRInput.Button.One, handController);
        bool holdFireBtn = OVRInput.Get(OVRInput.Button.Two, handController);

        BendingElement targetElement = BendingElement.Water;
        if (holdAirBtn && holdFireBtn)
        {
            targetElement = BendingElement.Earth;
        }
        else if (holdAirBtn)
        {
            targetElement = BendingElement.Air;
        }
        else if (holdFireBtn)
        {
            targetElement = BendingElement.Fire;
        }

        if (targetElement != activeHandElement)
        {
            activeHandElement = targetElement;
            ApplyElementForController(handController, activeHandElement);
        }
    }

    private void OpenMenu()
    {
        isMenuOpen = true;
        hoveredElement = currentElement;

        if (locomotion != null)
        {
            savedSnapTurnState = locomotion.enableSnapTurn;
            locomotion.enableSnapTurn = false;
        }

        PositionMenu();
        menuRoot.SetActive(true);
        RefreshNodeVisuals();
        StartCoroutine(TriggerHaptic(0.25f, 0.25f, 0.05f));
    }

    private void UpdateMenuSelection()
    {
        PositionMenu();

        Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, menuController);
        if (stick.magnitude >= stickSelectDeadzone)
        {
            Vector2 stickDir = stick.normalized;
            int bestIndex = (int)hoveredElement;
            float bestDot = -2f;

            for (int i = 0; i < optionDirections.Length; i++)
            {
                float d = Vector2.Dot(stickDir, optionDirections[i]);
                if (d > bestDot)
                {
                    bestDot = d;
                    bestIndex = i;
                }
            }

            BendingElement nextHover = (BendingElement)bestIndex;
            if (nextHover != hoveredElement)
            {
                hoveredElement = nextHover;
                RefreshNodeVisuals();
                StartCoroutine(TriggerHaptic(0.4f, 0.3f, 0.04f));
            }
        }
    }

    private void CloseAndConfirmMenu()
    {
        isMenuOpen = false;
        menuRoot.SetActive(false);

        if (locomotion != null)
        {
            locomotion.enableSnapTurn = savedSnapTurnState;
        }

        if (hoveredElement != currentElement)
        {
            currentElement = hoveredElement;
            ApplyActiveElement(currentElement);
            StartCoroutine(TriggerHaptic(0.7f, 0.5f, 0.08f));
        }
        else
        {
            ApplyActiveElement(currentElement);
        }
    }

    public void ApplyActiveElement(BendingElement element)
    {
        if (element == BendingElement.Avatar)
        {
            leftAvatarElement = BendingElement.Water;
            rightAvatarElement = BendingElement.Water;
            ApplyElementForController(OVRInput.Controller.LTouch, leftAvatarElement);
            ApplyElementForController(OVRInput.Controller.RTouch, rightAvatarElement);
            return;
        }

        SetGroupEnabled(waterBenders, element == BendingElement.Water);
        SetGroupEnabled(airBenders, element == BendingElement.Air);
        SetGroupEnabled(fireBenders, element == BendingElement.Fire);
        SetGroupEnabled(earthBenders, element == BendingElement.Earth);
    }

    private void ApplyElementForController(OVRInput.Controller targetController, BendingElement element)
    {
        SetGroupEnabledForController(waterBenders, targetController, element == BendingElement.Water);
        SetGroupEnabledForController(airBenders, targetController, element == BendingElement.Air);
        SetGroupEnabledForController(fireBenders, targetController, element == BendingElement.Fire);
        SetGroupEnabledForController(earthBenders, targetController, element == BendingElement.Earth);
    }

    private void SetGroupEnabled(MonoBehaviour[] group, bool enabledState)
    {
        if (group == null)
        {
            return;
        }

        for (int i = 0; i < group.Length; i++)
        {
            if (group[i] != null)
            {
                group[i].enabled = enabledState;
            }
        }
    }

    private void SetGroupEnabledForController(MonoBehaviour[] group, OVRInput.Controller targetController, bool enabledState)
    {
        if (group == null)
        {
            return;
        }

        for (int i = 0; i < group.Length; i++)
        {
            MonoBehaviour bender = group[i];
            if (bender != null && GetBenderController(bender) == targetController)
            {
                bender.enabled = enabledState;
            }
        }
    }

    private OVRInput.Controller GetBenderController(MonoBehaviour bender)
    {
        WaterHandBender wb = bender as WaterHandBender;
        if (wb != null)
        {
            return wb.controller;
        }

        AirHandBender ab = bender as AirHandBender;
        if (ab != null)
        {
            return ab.controller;
        }

        FireHandBender fb = bender as FireHandBender;
        if (fb != null)
        {
            return fb.controller;
        }

        EarthHandBender eb = bender as EarthHandBender;
        if (eb != null)
        {
            return eb.controller;
        }

        return OVRInput.Controller.None;
    }

    private void PositionMenu()
    {
        if (menuRoot == null)
        {
            return;
        }

        Transform anchor = rightHandAnchor != null ? rightHandAnchor : transform;
        Vector3 headPos = headTransform != null ? headTransform.position : (anchor.position - Vector3.forward);
        Vector3 toHead = headPos - anchor.position;
        Vector3 flatForward = new Vector3(-toHead.x, 0f, -toHead.z);
        if (flatForward.sqrMagnitude < 0.001f)
        {
            flatForward = Vector3.forward;
        }
        flatForward.Normalize();

        menuRoot.transform.position = anchor.position
            + Vector3.up * menuHeightOffset
            + flatForward * menuForwardOffset;

        Vector3 lookDir = menuRoot.transform.position - headPos;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            menuRoot.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        }
    }

    private void BuildRadialMenuVisuals()
    {
        menuRoot = new GameObject("VR_ElementRadialMenu");

        int count = 5;
        optionNodes = new Transform[count];
        optionRenderers = new Renderer[count];
        optionLabels = new TextMesh[count];
        optionDirections = new Vector2[count];

        float[] anglesDeg = new float[]
        {
            162f,
            90f,
            18f,
            -54f,
            -126f
        };

        string[] names = new string[] { "WATER", "AIR", "FIRE", "EARTH", "AVATAR" };

        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlitShader == null)
        {
            unlitShader = Shader.Find("Unlit/Color");
        }

        for (int i = 0; i < count; i++)
        {
            float rad = anglesDeg[i] * Mathf.Deg2Rad;
            Vector2 dir2D = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            optionDirections[i] = dir2D;

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "Option_" + names[i];
            Destroy(orb.GetComponent<Collider>());

            orb.transform.SetParent(menuRoot.transform, false);
            orb.transform.localPosition = new Vector3(dir2D.x * menuRadius, dir2D.y * menuRadius, 0f);
            orb.transform.localScale = Vector3.one * normalNodeScale;

            Renderer rend = orb.GetComponent<Renderer>();
            if (unlitShader != null)
            {
                Material mat = new Material(unlitShader);
                if (mat.HasProperty("_BaseColor"))
                {
                    mat.SetColor("_BaseColor", elementColors[i]);
                }
                mat.color = elementColors[i];
                rend.material = mat;
            }

            GameObject labelObj = new GameObject("Label_" + names[i]);
            labelObj.transform.SetParent(orb.transform, false);
            labelObj.transform.localPosition = new Vector3(0f, -0.95f, 0f);
            labelObj.transform.localScale = Vector3.one * 0.22f;

            TextMesh tm = labelObj.AddComponent<TextMesh>();
            tm.text = names[i];
            tm.fontSize = 36;
            tm.characterSize = 0.25f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;

            optionNodes[i] = orb.transform;
            optionRenderers[i] = rend;
            optionLabels[i] = tm;
        }

        menuRoot.SetActive(false);
    }

    private void RefreshNodeVisuals()
    {
        for (int i = 0; i < optionNodes.Length; i++)
        {
            bool isHovered = (int)hoveredElement == i;
            float scale = isHovered ? hoveredNodeScale : normalNodeScale;
            optionNodes[i].localScale = Vector3.one * scale;

            Color c = elementColors[i];
            Color displayColor = isHovered ? Color.Lerp(c, Color.white, 0.25f) : (c * 0.45f);
            displayColor.a = 1f;

            if (optionRenderers[i] != null && optionRenderers[i].material != null)
            {
                if (optionRenderers[i].material.HasProperty("_BaseColor"))
                {
                    optionRenderers[i].material.SetColor("_BaseColor", displayColor);
                }
                optionRenderers[i].material.color = displayColor;
            }

            if (optionLabels[i] != null)
            {
                optionLabels[i].color = isHovered ? Color.white : new Color(0.75f, 0.75f, 0.75f, 0.8f);
            }
        }
    }

    private IEnumerator TriggerHaptic(float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, menuController);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, menuController);
    }
}


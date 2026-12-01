using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Playable training attacker for ComboTest: keyboard + XR controller input, world-space and OnGUI readouts.</summary>
public class ComboTrainer : MonoBehaviour
{
    [Header("Scene")]
    public GameObject owner;   // the player rig root
    public GameObject enemy;
    public float damage = 10f;
    public ElementType currentElement = ElementType.Fire;

    [Header("System (auto-found if empty)")]
    public ComboTracker tracker;
    public UltimateMeter meter;
    public ComboResources resources;
    public ComboJudge judge;

    [Header("World-space readout")]
    public bool showWorldReadout = true;
    [Tooltip("Relative to the owner (player rig root).")]
    public Vector3 readoutLocalPosition = new Vector3(-0.9f, 1.15f, 2f);
    public float readoutRefreshInterval = 0.1f;

    private InputAction fire, water, earth, air, whiff, ultimate, reset, enemyHit, xrHit, xrCycle;
    private string lastUltimate = "(none yet)";
    private TextMeshPro worldText;
    private float nextRefresh;
    private readonly StringBuilder sb = new StringBuilder(512);

    private const string KeyHelp =
        "Keys: 1-4 hit Fire/Water/Earth/Air\n" +
        "W whiff | U ultimate | R reset\n" +
        "E enemy hits you (ignored)\n" +
        "VR: R-trigger hit | R-A element\n" +
        "R-B whiff | L-trigger ultimate";

    private void Awake()
    {
        if (tracker == null) tracker = FindAnyObjectByType<ComboTracker>();
        if (tracker != null)
        {
            if (meter == null) meter = tracker.GetComponent<UltimateMeter>();
            if (resources == null) resources = tracker.GetComponent<ComboResources>();
            if (judge == null) judge = tracker.GetComponent<ComboJudge>();
        }
    }

    private void OnEnable()
    {
        fire = Make("<Keyboard>/1"); water = Make("<Keyboard>/2"); earth = Make("<Keyboard>/3"); air = Make("<Keyboard>/4");
        whiff = Make("<Keyboard>/w", "<XRController>{RightHand}/secondaryButton");
        ultimate = Make("<Keyboard>/u", "<XRController>{LeftHand}/triggerPressed");
        reset = Make("<Keyboard>/r");
        enemyHit = Make("<Keyboard>/e");
        xrHit = Make("<XRController>{RightHand}/triggerPressed");
        xrCycle = Make("<XRController>{RightHand}/primaryButton");

        fire.performed += OnFire; water.performed += OnWater; earth.performed += OnEarth; air.performed += OnAir;
        xrHit.performed += OnXrHit; xrCycle.performed += OnXrCycle;
        whiff.performed += OnWhiff; ultimate.performed += OnUltimate; reset.performed += OnReset; enemyHit.performed += OnEnemyHit;
    }

    private void OnDisable()
    {
        foreach (InputAction a in new[] { fire, water, earth, air, whiff, ultimate, reset, enemyHit, xrHit, xrCycle })
        {
            if (a == null) continue;
            a.Disable();
            a.Dispose();
        }
        fire = water = earth = air = whiff = ultimate = reset = enemyHit = xrHit = xrCycle = null;
    }

    private static InputAction Make(params string[] paths)
    {
        var a = new InputAction(type: InputActionType.Button);
        foreach (string p in paths) a.AddBinding(p);
        a.Enable();
        return a;
    }

    private void OnFire(InputAction.CallbackContext c) { Hit(ElementType.Fire); }
    private void OnWater(InputAction.CallbackContext c) { Hit(ElementType.Water); }
    private void OnEarth(InputAction.CallbackContext c) { Hit(ElementType.Earth); }
    private void OnAir(InputAction.CallbackContext c) { Hit(ElementType.Air); }
    private void OnXrHit(InputAction.CallbackContext c) { Hit(currentElement); }
    private void OnXrCycle(InputAction.CallbackContext c) { currentElement = (ElementType)(((int)currentElement + 1) % 4); }
    private void OnWhiff(InputAction.CallbackContext c) { if (tracker != null) tracker.RegisterWhiff(); }
    private void OnUltimate(InputAction.CallbackContext c) { TryUltimate(); }
    private void OnReset(InputAction.CallbackContext c) { DoReset(); }
    private void OnEnemyHit(InputAction.CallbackContext c)
    {
        CombatEvents.RaiseHit(new HitEvent(enemy, owner, ElementType.Fire, damage)); // must NOT count
    }

    private void Hit(ElementType e)
    {
        currentElement = e;
        CombatEvents.RaiseHit(new HitEvent(owner, enemy, e, damage));
    }

    private void TryUltimate()
    {
        bool ok = meter != null && meter.TryActivateUltimate();
        lastUltimate = ok ? "ACTIVATED (t=" + Time.time.ToString("F1") + ")" : "REFUSED - meter not full";
    }

    private void DoReset()
    {
        if (resources != null) resources.ResetAll();
        else if (tracker != null)
        {
            tracker.ResetAll();
            if (meter != null) meter.ResetMeter();
            if (judge != null) judge.ResetStats();
        }
        lastUltimate = "(reset)";
    }

    private void Update()
    {
        if (!showWorldReadout || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + readoutRefreshInterval;
        if (worldText == null) BuildWorldReadout();
        if (worldText != null) worldText.text = BuildText();
    }

    private string BuildText()
    {
        sb.Clear();
        if (resources != null)
        {
            foreach (ResourceId id in resources.All)
            {
                float v = resources.Get(id);
                string val = id == ResourceId.ComboMultiplier ? "x" + v.ToString("F1")
                           : v.ToString(Mathf.Approximately(v, Mathf.Round(v)) ? "F0" : "F1");
                sb.Append(resources.DisplayName(id)).Append(": ").Append(val).Append('\n');
            }
        }
        sb.Append("Last judgement: ").Append(judge != null && judge.HasJudgement ? judge.LastJudgement.ToString() : "-");
        if (judge != null) sb.Append("  (misses ").Append(judge.MissCount).Append(')');
        sb.Append('\n');
        sb.Append("Element: ").Append(currentElement).Append('\n');
        sb.Append("Last ultimate: ").Append(lastUltimate).Append("\n\n").Append(KeyHelp);
        return sb.ToString();
    }

    private void BuildWorldReadout()
    {
        Transform parent = owner != null ? owner.transform : transform;
        var panel = new GameObject("ComboReadoutPanel");
        panel.SetActive(false);
        panel.transform.SetParent(parent, false);
        panel.transform.localPosition = readoutLocalPosition;
        panel.transform.localRotation = Quaternion.identity; // faces the player looking along +Z

        worldText = panel.AddComponent<TextMeshPro>();
        if (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
        {
            // TMP Essential Resources are not imported in this project: build a font from the built-in one.
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f != null) worldText.font = TMP_FontAsset.CreateFontAsset(f);
        }
        worldText.fontSize = 0.28f;
        worldText.alignment = TextAlignmentOptions.TopLeft;
        worldText.textWrappingMode = TextWrappingModes.NoWrap;
        worldText.color = Color.white;
        worldText.rectTransform.sizeDelta = new Vector2(1.3f, 1.1f);

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null)
        {
            GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(panel.transform, false);
            bg.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            bg.transform.localScale = new Vector3(1.4f, 1.2f, 1f);
            var m = new Material(sh);
            m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 1f));
            bg.GetComponent<Renderer>().sharedMaterial = m;
        }
        panel.SetActive(true);
    }

    private void OnGUI()
    {
        if (tracker == null || meter == null) return;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * 1.5f);
        string text = BuildText();
        GUI.Box(new Rect(10, 10, 380, 24 + 16 * (text.Split('\n').Length)), text);
    }
}

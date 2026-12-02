using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;

// local movement and health test fixture, not the shared arena
public class PracticeArena : MonoBehaviour
{
    public Health health;
    public DashController dash;
    public Transform rig;
    public Camera view;

    [Header("PC movement")]
    [SerializeField] float moveSpeed = 2f;
    [SerializeField] float headHeight = 1.65f;
    [SerializeField] float turnSpeed = 65f;
    [Header("Practice dummy")]
    [SerializeField] float hitDamage = 25f;
    [SerializeField] float warningTime = 1.2f;
    [SerializeField] float shotSpeed = 6f;
    [SerializeField] bool showHurtbox = true;

    CapsuleCollider bodyCollider;
    Hurtbox bodyHurtbox;
    Camera observer;
    bool headset;
    InputAction shotAction;
    InputAction resetAction;
    Text headsetStatus;
    Renderer dummy;
    Transform shot;
    LineRenderer outline;
    bool attacking;
    float hitUntil;
    float previousHealth;
    float trailingHealth;
    GUIStyle labelStyle;

    const float HitCueSeconds = .75f;
    static readonly Color Teal = new Color(.25f, .92f, .77f);
    static readonly Color Amber = new Color(1f, .69f, .36f);
    static readonly Color Impact = new Color(1f, .45f, .42f);
    static readonly Color Muted = new Color(.68f, .78f, .84f);
    string hitText;
    string dummyStatus = "Ready";

    void Start()
    {
        Application.runInBackground = true;
        headset = Application.platform == RuntimePlatform.Android;
        if (headset)
        {
            SetUpHeadsetControls();
        }
        else
        {
            var tracking = view.GetComponent<TrackedPoseDriver>();
            if (tracking != null) tracking.enabled = false;
            view.transform.localPosition = new Vector3(0, headHeight, 0);
            view.transform.localRotation = Quaternion.identity;
            view.enabled = false;
            var oldHud = view.transform.Find("Health HUD");
            if (oldHud != null) oldHud.gameObject.SetActive(false);
        }

        bodyCollider = rig.GetComponentInChildren<CapsuleCollider>();
        bodyHurtbox = bodyCollider.GetComponent<Hurtbox>();
        previousHealth = trailingHealth = health.CurrentHealth;
        health.OnHealthChanged.AddListener(OnHealthChanged);

        if (!headset)
        {
            observer = new GameObject("Practice observer").AddComponent<Camera>();
            observer.transform.position = new Vector3(6, 5, -7);
            observer.transform.LookAt(new Vector3(0, 1, 0));
            observer.clearFlags = CameraClearFlags.SolidColor;
            observer.backgroundColor = new Color(.025f, .04f, .07f);
            observer.fieldOfView = 48;
        }
        RenderSettings.ambientLight = new Color(.55f, .6f, .7f);
        CreateBlock("Test floor", new Vector3(0, -.12f, 0), new Vector3(6, .2f, 11), new Color(.09f, .14f, .19f));
        for (int z = -4; z <= 4; z++)
            CreateBlock("Distance mark", new Vector3(0, .005f, z), new Vector3(4, .015f, .035f), new Color(.2f, .38f, .44f));

        var dummyObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        dummyObject.name = "Practice dummy";
        dummyObject.transform.position = new Vector3(0, 1, 4);
        dummy = dummyObject.GetComponent<Renderer>();
        dummy.material = MakeMaterial(new Color(.95f, .48f, .14f));
        Destroy(dummyObject.GetComponent<Collider>());

        var shotObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shotObject.name = "Practice shot";
        shotObject.transform.localScale = Vector3.one * .18f;
        shotObject.GetComponent<Renderer>().material = MakeMaterial(new Color(1, .65f, .2f));
        Destroy(shotObject.GetComponent<Collider>());
        shot = shotObject.transform;
        shot.gameObject.SetActive(false);

        outline = new GameObject("Body hurtbox outline").AddComponent<LineRenderer>();
        outline.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        outline.material.color = new Color(.2f, .95f, .85f);
        outline.startWidth = .025f;
        outline.endWidth = .025f;
        outline.positionCount = 33;
    }

    void Update()
    {
        if (Time.time >= hitUntil - .5f)
            trailingHealth = Mathf.MoveTowards(trailingHealth, health.CurrentHealth, health.MaxHealth * 1.4f * Time.deltaTime);

        if (headset)
        {
            if (shotAction.WasPressedThisFrame()) TryFireShot();
            if (resetAction.WasPressedThisFrame()) Restart();
            UpdateHeadsetHud();
            return;
        }

        // stand in for headset tracking during the desktop test
        view.transform.position = rig.position + Vector3.up * headHeight;
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.rKey.wasPressedThisFrame) Restart();
        if (keyboard.hKey.wasPressedThisFrame) TryFireShot();
        if (keyboard.bKey.wasPressedThisFrame) showHurtbox = !showHurtbox;
        if (dash.IsDashing) return;
        float movement = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        rig.position += forward * movement * moveSpeed * Time.deltaTime;
        float turn = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
        view.transform.Rotate(Vector3.up, turn * turnSpeed * Time.deltaTime, Space.World);
    }

    void LateUpdate()
    {
        outline.enabled = showHurtbox && !headset;
        if (!outline.enabled) return;
        // draw the capsule's actual radius and height in the observer-facing plane
        Vector3 center = bodyCollider.transform.TransformPoint(bodyCollider.center);
        float radius = bodyCollider.radius;
        float straight = bodyCollider.height * .5f - radius;
        Vector3 right = observer.transform.right;
        for (int i = 0; i <= 32; i++)
        {
            float angle = i * Mathf.PI * 2 / 32;
            float y = Mathf.Sin(angle);
            Vector3 point = right * (Mathf.Cos(angle) * radius);
            point += Vector3.up * (y * radius + (y >= 0 ? straight : -straight));
            outline.SetPosition(i, center + point);
        }
    }

    public void Restart()
    {
        StopAllCoroutines();
        attacking = false;
        shot.gameObject.SetActive(false);
        dummyStatus = "Ready";
        dummy.material.color = new Color(.95f, .48f, .14f);
        dash.ResetDash();
        rig.position = new Vector3(0, 0, -3);
        if (!headset) view.transform.localRotation = Quaternion.identity;
        health.ResetHealth();
        trailingHealth = health.CurrentHealth;
        hitUntil = 0;
    }

    void TryFireShot()
    {
        if (!attacking && health.IsAlive) StartCoroutine(FireShot());
    }

    IEnumerator FireShot()
    {
        attacking = true;
        dummyStatus = "Winding up";
        dummy.material.color = new Color(1, .75f, .3f);
        yield return new WaitForSeconds(warningTime);
        shot.position = dummy.transform.position;
        Vector3 direction = (bodyCollider.bounds.center - shot.position).normalized;
        shot.gameObject.SetActive(true);
        dummyStatus = "Shot incoming";
        bool landed = false;
        float distance = 0;
        while (distance < 12)
        {
            float step = shotSpeed * Time.deltaTime;
            // check the real hurtbox before advancing the test shot
            Physics.SyncTransforms();
            if (bodyCollider.Raycast(new Ray(shot.position, direction), out RaycastHit hit, step))
            {
                bodyHurtbox.ApplyHit(hitDamage, hit.point);
                landed = true;
                break;
            }
            shot.position += direction * step;
            distance += step;
            yield return null;
        }
        shot.gameObject.SetActive(false);
        dummy.material.color = new Color(.95f, .48f, .14f);
        dummyStatus = landed ? "Hit connected" : "Shot missed";
        attacking = false;
    }

    void OnHealthChanged()
    {
        float current = health.CurrentHealth;
        float damage = previousHealth - current;
        if (damage > 0)
        {
            trailingHealth = Mathf.Max(trailingHealth, previousHealth);
            hitText = "-" + damage.ToString("0") + " HP";
            hitUntil = Time.time + HitCueSeconds;
        }
        else if (current > previousHealth)
        {
            trailingHealth = current;
            hitUntil = 0;
        }
        previousHealth = current;
    }

    void OnGUI()
    {
        if (health == null || observer == null) return;

        // fit the same layout in both wide and tall game views
        var oldMatrix = GUI.matrix;
        var oldColor = GUI.color;
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        float width = Screen.width / scale;
        float height = Screen.height / scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));

        DrawHealthCard();
        DrawDummyCard(width - 318);
        DrawControls(width, height);
        if (!health.IsAlive)
        {
            float x = width * .5f - 144;
            float y = height * .5f - 40;
            Panel(x, y, 288, 80);
            Label(x + 20, y + 8, "Knocked out", 24, Impact);
            Label(x + 20, y + 44, "Press R to reset", 16, Color.white);
        }
        if (showHurtbox)
        {
            Vector3 p = observer.WorldToScreenPoint(bodyCollider.bounds.center + Vector3.up * .8f);
            if (p.z > 0)
                Label(p.x / scale - 55, (Screen.height - p.y) / scale, "BODY HURTBOX", 14, Teal);
        }

        GUI.matrix = oldMatrix;
        GUI.color = oldColor;
    }

    void SetUpHeadsetControls()
    {
        shotAction = new InputAction(binding: "<XRController>{RightHand}/primaryButton");
        resetAction = new InputAction(binding: "<XRController>{RightHand}/secondaryButton");
        shotAction.Enable();
        resetAction.Enable();

        var hud = view.transform.Find("Health HUD");
        if (hud == null) return;
        var status = new GameObject("Practice status", typeof(RectTransform));
        status.transform.SetParent(hud, false);
        headsetStatus = status.AddComponent<Text>();
        headsetStatus.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        headsetStatus.fontSize = 22;
        headsetStatus.alignment = TextAnchor.MiddleCenter;
        headsetStatus.raycastTarget = false;
        headsetStatus.rectTransform.anchoredPosition = new Vector2(0, 46);
        headsetStatus.rectTransform.sizeDelta = new Vector2(480, 60);
    }

    void UpdateHeadsetHud()
    {
        if (headsetStatus == null) return;
        string next = health.IsAlive ? dummyStatus : "Knocked out";
        if (Time.time < hitUntil) next = hitText;
        string dashStatus = dash.IsDashing ? "Dashing" : dash.CooldownRemaining > 0f
            ? $"Dash {dash.CooldownRemaining:0.0}s"
            : "Dash ready";
        headsetStatus.text = $"{health.CurrentHealth:0}/{health.MaxHealth:0} HP   |   {next}\n{dashStatus}   X: dash   A: shot   B: reset";
        headsetStatus.color = Time.time < hitUntil || !health.IsAlive ? Impact : Color.white;
    }

    void DrawHealthCard()
    {
        Panel(24, 24, 354, 112);
        Label(40, 32, "PLAYER  /  HEALTH", 14, Teal);
        Label(40, 56, health.CurrentHealth.ToString("0") + " / " + health.MaxHealth.ToString("0"), 28, Color.white);
        if (Time.time < hitUntil)
            Label(236, 60, hitText, 20, Impact);
        else if (!health.IsAlive)
            Label(236, 60, "DOWN", 20, Impact);

        float max = Mathf.Max(1f, health.MaxHealth);
        Bar(new Rect(40, 107, 322, 13), health.CurrentHealth / max, Teal, trailingHealth / max);
    }

    void DrawDummyCard(float x)
    {
        Panel(x, 24, 294, 86);
        Label(x + 16, 31, "PRACTICE DUMMY", 14, Muted);
        Color statusColor = Color.white;
        if (attacking) statusColor = Amber;
        else if (dummyStatus == "Shot missed") statusColor = Teal;
        else if (dummyStatus == "Hit connected") statusColor = Impact;
        Label(x + 16, 56, dummyStatus, 22, statusColor);
    }

    void DrawControls(float width, float height)
    {
        Panel(24, height - 98, width - 48, 74);
        string status = dash.IsDashing ? "Dashing" : dash.CooldownRemaining > 0
            ? "Dash in " + dash.CooldownRemaining.ToString("0.0") + "s"
            : "Dash ready";
        Label(40, height - 93, status, 20, dash.CooldownRemaining > 0 ? Amber : Teal);
        Label(40, height - 56, "Space  Dash    H  Test shot    W/S  Move    A/D  Turn    B  Hurtbox    R  Reset", 15, Muted);

        if (GUI.Button(new Rect(width - 404, height - 84, 108, 42), "Dash")) dash.TryDash();
        bool wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && !attacking && health.IsAlive;
        if (GUI.Button(new Rect(width - 286, height - 84, 120, 42), "Test shot")) TryFireShot();
        GUI.enabled = wasEnabled;
        if (GUI.Button(new Rect(width - 156, height - 84, 116, 42), "Reset")) Restart();
    }

    void Panel(float x, float y, float width, float height)
    {
        Fill(new Rect(x, y, width, height), new Color(.025f, .045f, .07f, .95f));
    }

    void Bar(Rect area, float value, Color color, float trail)
    {
        Fill(area, new Color(.18f, .25f, .3f));
        if (trail > 0) Fill(new Rect(area.x, area.y, area.width * Mathf.Clamp01(trail), area.height), Amber);
        Fill(new Rect(area.x, area.y, area.width * Mathf.Clamp01(value), area.height), color);
    }

    void Fill(Rect area, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void Label(float x, float y, string text, int size, Color color)
    {
        labelStyle ??= new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = size;
        labelStyle.normal.textColor = color;
        GUI.Label(new Rect(x, y, 900, 38), text, labelStyle);
    }


    Material MakeMaterial(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.color = color;
        return material;
    }

    void CreateBlock(string name, Vector3 position, Vector3 size, Color color)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(transform);
        block.transform.position = position;
        block.transform.localScale = size;
        block.GetComponent<Renderer>().material = MakeMaterial(color);
    }

    void OnDestroy()
    {
        shotAction?.Dispose();
        resetAction?.Dispose();
        if (health != null) health.OnHealthChanged.RemoveListener(OnHealthChanged);
    }
}



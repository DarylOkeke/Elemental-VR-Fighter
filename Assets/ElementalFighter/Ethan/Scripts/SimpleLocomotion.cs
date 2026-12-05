using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// Self-contained VR locomotion (no XR Interaction Toolkit locomotion setup needed). Lives on the XR Origin.
///   Left thumbstick   : smooth move (relative to where you look)
///   Right thumbstick  : flick left/right = snap turn;  push FORWARD and hold = aim a teleport arc, release = teleport
///   Keyboard (testing): WASD move, Q / E turn, hold T to aim a teleport and release to go
/// If your rig ALREADY has XR locomotion providers, disable them (or this component) so you don't move twice.
public class SimpleLocomotion : MonoBehaviour
{
    [Header("References (filled in by Bending > 4)")]
    public Transform origin;     // XR Origin root: this is what gets moved
    public Transform head;       // the camera
    public Transform aimHand;    // right controller

    [Header("Move / turn")]
    public float moveSpeed = 2f;
    public float snapAngle = 45f;
    public float snapThreshold = 0.7f;

    [Header("Teleport")]
    public float aimThreshold = 0.6f;
    public float maxLandingStep = 0.4f;     // can't teleport onto tables / props above this height
    public float arcSpeed = 10f;
    public int arcSteps = 40;
    public LayerMask teleportMask = ~0;
    public Color validColor = new Color(0.3f, 0.9f, 1f, 1f);
    public Color invalidColor = new Color(1f, 0.3f, 0.3f, 1f);

    InputAction move, turn, teleportKey;
    LineRenderer line;
    GameObject reticle;
    Material lineMat;
    readonly List<Vector3> points = new List<Vector3>();
    bool aiming, valid, turnLatched;
    Vector3 target;

    void Awake()
    {
        if (!origin) origin = transform;
        if (!head && Camera.main) head = Camera.main.transform;

        move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        move.AddBinding("<XRController>{LeftHand}/{Primary2DAxis}");
        move.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");

        turn = new InputAction("Turn", InputActionType.Value, expectedControlType: "Vector2");
        turn.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
        turn.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/none").With("Down", "<Keyboard>/none")
            .With("Left", "<Keyboard>/q").With("Right", "<Keyboard>/e");

        teleportKey = new InputAction("TeleportKey", InputActionType.Button, "<Keyboard>/t");

        lineMat = new Material(Shader.Find("Sprites/Default"));
        var lineGo = new GameObject("TeleportArc");
        lineGo.transform.SetParent(transform, false);
        line = lineGo.AddComponent<LineRenderer>();
        line.material = lineMat;
        line.startWidth = line.endWidth = 0.02f;
        line.useWorldSpace = true;
        line.enabled = false;

        reticle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        reticle.name = "TeleportReticle";
        Destroy(reticle.GetComponent<Collider>());
        var reticleMat = new Material(Shader.Find("Sprites/Default")) { color = validColor };
        reticle.GetComponent<Renderer>().sharedMaterial = reticleMat;
        reticle.transform.SetParent(transform, false);
        reticle.transform.localScale = new Vector3(0.4f, 0.005f, 0.4f);
        reticle.SetActive(false);
    }

    void OnEnable() { move.Enable(); turn.Enable(); teleportKey.Enable(); }
    void OnDisable() { move.Disable(); turn.Disable(); teleportKey.Disable(); }

    void Update()
    {
        if (!head) { if (Camera.main) head = Camera.main.transform; else return; }

        Vector2 t = turn.ReadValue<Vector2>();
        bool wantAim = teleportKey.IsPressed() || (t.y > aimThreshold && Mathf.Abs(t.x) < t.y);

        if (wantAim)
        {
            aiming = true;
            UpdateAim();
        }
        else
        {
            if (aiming)
            {
                aiming = false;
                if (valid) Teleport();
                line.enabled = false; reticle.SetActive(false);
                turnLatched = true;                        // don't snap-turn from the release flick
            }
            HandleSnapTurn(t);
        }

        if (!aiming) HandleMove();
    }

    void HandleMove()
    {
        Vector2 m = move.ReadValue<Vector2>();
        if (m.sqrMagnitude < 0.04f) return;
        Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (f.sqrMagnitude < 0.001f) f = Vector3.ProjectOnPlane(head.up, Vector3.up);
        f.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, f);
        origin.position += (f * m.y + r * m.x) * (moveSpeed * Time.deltaTime);
    }

    void HandleSnapTurn(Vector2 t)
    {
        if (Mathf.Abs(t.x) < 0.3f) { turnLatched = false; return; }
        if (turnLatched || Mathf.Abs(t.x) < snapThreshold || Mathf.Abs(t.x) < Mathf.Abs(t.y)) return;
        origin.RotateAround(head.position, Vector3.up, snapAngle * Mathf.Sign(t.x));
        turnLatched = true;
    }

    void UpdateAim()
    {
        Transform hand = aimHand ? aimHand : head;
        Vector3 p = hand.position, v = hand.forward * arcSpeed;
        const float dt = 0.05f;
        valid = false;
        points.Clear();
        points.Add(p);
        for (int i = 0; i < arcSteps; i++)
        {
            Vector3 nv = v + Physics.gravity * dt;
            Vector3 np = p + nv * dt;
            if (Physics.Linecast(p, np, out var hit, teleportMask, QueryTriggerInteraction.Ignore))
            {
                points.Add(hit.point);
                if (Vector3.Dot(hit.normal, Vector3.up) > 0.7f && hit.point.y <= origin.position.y + maxLandingStep) { valid = true; target = hit.point; }
                break;
            }
            points.Add(np);
            p = np; v = nv;
        }
        line.positionCount = points.Count;
        line.SetPositions(points.ToArray());
        line.startColor = line.endColor = valid ? validColor : invalidColor;
        line.enabled = true;
        reticle.SetActive(valid);
        if (valid) reticle.transform.position = target + Vector3.up * 0.01f;
    }

    void Teleport()
    {
        Vector3 headOffset = head.position - origin.position;
        headOffset.y = 0f;
        Vector3 p = target - headOffset;
        p.y = target.y;                  // origin sits on the floor you land on
        origin.position = p;
    }
}

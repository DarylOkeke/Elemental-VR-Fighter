using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// practice-only target bay; it does not change anyone's elemental combat
public sealed class PracticeRange : MonoBehaviour
{
    enum Station { Bell, Rail, Tether, Core, Feeder }

    const float MinStrikeSpeed = .60f;
    const float FullBellSpeed = 5f;
    const float MaxBellKick = 5.2f;

    sealed class Target
    {
        public Station Type;
        public GameObject Object;
        public Rigidbody Body;
        public Collider Collider;
        public Vector3 Start;
        public PracticeStationState Stats;
        public Material Outline;
        public float NextHit;
        public bool Touching;
        public float TipSpeed;
        public float BellKick;
        public float PeakSwing;
    }

    readonly Target[] targets = new Target[5];
    Transform trackingSpace;
    Transform bay;
    GameObject baton;
    Collider tip;
    XRGrabInteractable stockGrab;
    InputAction position;
    InputAction rotation;
    InputAction tracked;
    InputAction grip;
    Transform view;
    Action<string> hint;
    Action<Vector3> confirm;
    Action<Vector3> ringBell;
    bool held;
    bool gripWasHeld;
    Vector3 lastTip;
    Vector3 rackAt;
    GameObject lastOrb;
    Text rackLabel;
    Text bayBoard;
    float tipSampleSeconds;

    public void Initialize(Transform trackingFrame, Transform viewer, Action<string> report, Action<Vector3> cue, bool useStockGrab = false,
        Action<Vector3> bellCue = null)
    {
        trackingSpace = trackingFrame;
        view = viewer;
        hint = report;
        confirm = cue;
        ringBell = bellCue ?? cue;
        var root = new GameObject("Practice target bay");
        bay = root.transform;
        bay.SetParent(transform, false);

        AddTarget(Station.Bell, PrimitiveType.Capsule, -2.0f, new Color(.94f, .68f, .2f));
        AddTarget(Station.Rail, PrimitiveType.Cube, -1.15f, new Color(.15f, .62f, .9f));
        AddTarget(Station.Tether, PrimitiveType.Sphere, -.30f, new Color(.26f, .8f, .66f));
        AddTarget(Station.Core, PrimitiveType.Cube, .55f, new Color(.73f, .23f, .23f));
        AddTarget(Station.Feeder, PrimitiveType.Cube, 1.4f, new Color(.63f, .36f, .83f));

        Support("Target bench", new Vector3(-3.15f, .95f, -.32f), new Vector3(.68f, .10f, 4.02f));
        Support("Bench leg", new Vector3(-3.18f, .46f, -2.07f), new Vector3(.13f, .92f, .13f));
        Support("Bench leg", new Vector3(-3.18f, .46f, 1.43f), new Vector3(.13f, .92f, .13f));
        Support("Target stats board", new Vector3(-3.46f, 1.63f, -.28f), new Vector3(.06f, .66f, 1.48f));
        bayBoard = Label("", new Vector3(-3.422f, 1.63f, -.28f), .00285f);
        bayBoard.transform.parent.rotation = Quaternion.LookRotation(Vector3.left);
        bayBoard.transform.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(490, 210);
        bayBoard.fontSize = 23;
        rackAt = new Vector3(-2.78f, 1.13f, -2.8f);
        Support("Baton stand", new Vector3(-2.78f, .51f, -2.8f), new Vector3(.25f, 1.02f, .35f));
        baton = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        baton.name = "Training baton tip";
        baton.transform.SetParent(bay, false);
        baton.transform.position = rackAt;
        baton.transform.localScale = Vector3.one * .13f;
        tip = baton.GetComponent<Collider>();
        tip.isTrigger = true;
        Paint(baton, new Color(.16f, .85f, .94f));
        var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.name = "Training baton grip";
        shaft.transform.SetParent(baton.transform, false);
        shaft.transform.localPosition = Vector3.back * 1.1f;
        shaft.transform.localRotation = Quaternion.Euler(90, 0, 0);
        shaft.transform.localScale = new Vector3(.36f, 1.1f, .36f);
        shaft.GetComponent<Collider>().enabled = false;
        Paint(shaft, new Color(.45f, .68f, .72f));
        rackLabel = Label(useStockGrab ? "Baton rack\nHold the grip button to grab" : "Baton rack\nHold right trigger nearby", rackAt + Vector3.up * .27f, .00165f);

        if (useStockGrab)
        {
            var body = baton.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            var handle = shaft.GetComponent<Collider>();
            handle.enabled = true;
            var attach = new GameObject("Baton grip point").transform;
            attach.SetParent(shaft.transform, false);
            stockGrab = baton.AddComponent<XRGrabInteractable>();
            stockGrab.colliders.Clear();
            stockGrab.colliders.Add(handle);
            stockGrab.attachTransform = attach;
            stockGrab.trackScale = false;
            stockGrab.throwOnDetach = false;
            stockGrab.movementType = XRBaseInteractable.MovementType.Kinematic;
        }
        else
        {
            position = Bind("<XRController>{RightHand}/devicePosition", InputActionType.Value);
            rotation = Bind("<XRController>{RightHand}/deviceRotation", InputActionType.Value);
            tracked = Bind("<XRController>{RightHand}/isTracked", InputActionType.Button);
            grip = Bind("<XRController>{RightHand}/triggerPressed", InputActionType.Button);
        }
        root.SetActive(false);
    }

    public void Tick(bool show, bool canUse, float deltaTime)
    {
        if (bay == null) return;
        if (bay.gameObject.activeSelf != show) bay.gameObject.SetActive(show);
        if (show) UpdateTargets();
        if (stockGrab != null)
        {
            TickStockGrab(show && canUse, deltaTime);
            return;
        }
        if (!show || !canUse || !tracked.IsPressed())
        {
            ReturnBaton();
            return;
        }

        Vector3 hand = trackingSpace.TransformPoint(position.ReadValue<Vector3>());
        Quaternion aim = trackingSpace.rotation * rotation.ReadValue<Quaternion>();
        Vector3 intended = hand + aim * Vector3.forward * .22f;
        bool pressed = grip.IsPressed();
        if (pressed && !gripWasHeld && Vector3.Distance(hand, rackAt) < .4f)
        {
            held = true;
            lastTip = intended;
            tipSampleSeconds = 0f;
            hint("Baton held. Strike a target once, then pull back.");
        }
        gripWasHeld = pressed;
        if (!pressed)
        {
            ReturnBaton();
        }
        else if (held)
        {
            baton.transform.SetPositionAndRotation(intended, aim);
            CheckHits(lastTip, intended, deltaTime);
            lastTip = intended;
        }

    }

    void TickStockGrab(bool allowed, float deltaTime)
    {
        if (stockGrab.enabled != allowed) stockGrab.enabled = allowed;
        if (!allowed || !stockGrab.isSelected)
        {
            if (held) ReturnBaton();
            return;
        }

        Vector3 point = baton.transform.position;
        if (!held)
        {
            held = true;
            lastTip = point;
            tipSampleSeconds = 0f;
            hint("Baton held. Strike a target once, then pull back.");
            return;
        }

        CheckHits(lastTip, point, deltaTime);
        lastTip = point;
    }

    public static float BellKickForSpeed(float tipSpeed)
    {
        if (float.IsNaN(tipSpeed) || float.IsInfinity(tipSpeed) || tipSpeed < MinStrikeSpeed) return 0f;
        float amount = Mathf.InverseLerp(MinStrikeSpeed, FullBellSpeed, tipSpeed);
        return Mathf.Lerp(.45f, MaxBellKick, amount * amount);
    }

    public static float SampleBellSpeed(float distance, float deltaTime, ref float elapsed)
    {
        if (!(deltaTime > 0f) || float.IsInfinity(deltaTime)) return 0f;
        // a kinematic grab may repeat the same pose for several render frames
        elapsed = Mathf.Min(.05f, elapsed + deltaTime);
        if (!(distance > .001f) || float.IsInfinity(distance)) return 0f;
        float speed = distance / Mathf.Max(.001f, elapsed);
        elapsed = 0f;
        return speed;
    }


    void CheckHits(Vector3 previousTip, Vector3 currentTip, float deltaTime)
    {
        // use the held baton tip, so turning the wrist contributes to the strike
        Vector3 travel = currentTip - previousTip;
        float distance = travel.magnitude;
        Vector3 velocity = travel / Mathf.Max(.001f, deltaTime);
        float speed = velocity.magnitude;
        float bellSpeed = SampleBellSpeed(distance, deltaTime, ref tipSampleSeconds);
        foreach (Target target in targets)
        {
            if (target.Object == null || !target.Object.activeSelf) continue;
            bool inside = Physics.ComputePenetration(
                tip, tip.transform.position, tip.transform.rotation,
                target.Collider, target.Collider.transform.position, target.Collider.transform.rotation,
                out _, out _);
            // a fast tip can pass through the bell between two sampled poses
            bool sweptBell = target.Type == Station.Bell && !inside && distance > .001f &&
                target.Collider.Raycast(new Ray(previousTip, travel / distance), out _, distance);
            bool entered = (inside || sweptBell) && !target.Touching;
            target.Touching = inside;
            float strikeSpeed = target.Type == Station.Bell ? bellSpeed : speed;
            if (!entered || !(strikeSpeed >= MinStrikeSpeed) || float.IsInfinity(strikeSpeed) || Time.time < target.NextHit) continue;
            target.NextHit = Time.time + .50f;
            if (target.Type == Station.Feeder && !target.Stats.TryFeed())
            {
                hint("Wait for the orb feeder to refill, then strike it again.");
                break;
            }
            if (target.Type == Station.Rail && !target.Stats.TryDrive())
            {
                hint("The rail drive is recovering. Wait for it to reach zero.");
                break;
            }
            Vector3 impact = target.Object.transform.position;
            if (target.Type == Station.Bell) ringBell(impact);
            else confirm(impact);
            switch (target.Type)
            {
                case Station.Bell:
                    target.Stats.Ring();
                    target.TipSpeed = strikeSpeed;
                    target.BellKick = BellKickForSpeed(strikeSpeed);
                    target.PeakSwing = 0f;
                    // kick the real hinge directly so soft and fast strikes don't immediately hit the same stop
                    target.Body.angularVelocity = Vector3.zero;
                    target.Body.AddTorque(Vector3.forward * target.BellKick * (velocity.x < 0f ? -1f : 1f),
                        ForceMode.VelocityChange);
                    break;
                case Station.Rail:
                    target.Body.AddForce(Vector3.right * .85f * (target.Body.position.x > target.Start.x + .08f ? -1 : 1),
                        ForceMode.Impulse);
                    hint("Rail plate slides sideways on a locked track.");
                    break;
                case Station.Tether:
                    target.Body.AddForce(Vector3.ClampMagnitude(velocity, 2.5f) * .30f, ForceMode.Impulse);
                    hint("The orb rebounds on its tether.");
                    break;
                case Station.Core:
                    if (target.Stats.TakeStrike())
                    {
                        target.Object.SetActive(false);
                        hint("Core integrity reached zero. Target shattered.");
                    }
                    else hint("Core loses one integrity.");
                    break;
                case Station.Feeder:
                    SpawnOrb(target.Object.transform.position);
                    hint("The feeder launches a physics orb.");
                    break;
            }
            break;
        }
    }

    void UpdateTargets()
    {
        FaceViewer(rackLabel);
        var bell = targets[(int)Station.Bell];
        var rail = targets[(int)Station.Rail];
        var tether = targets[(int)Station.Tether];
        var core = targets[(int)Station.Core].Stats;
        var feeder = targets[(int)Station.Feeder].Stats;

        bell.Stats.TrackSwing(bell.Body.rotation.eulerAngles.z);
        bell.PeakSwing = Mathf.Max(bell.PeakSwing, bell.Stats.Swing);
        rail.Stats.TrackRail(rail.Body.position.x - rail.Start.x);
        tether.Stats.TrackTether(Vector3.Distance(tether.Body.position, tether.Start));

        string strike = bell.Stats.Rings == 0 ? "" : $"  •  Tip {bell.TipSpeed:0.0} m/s";
        bayBoard.text = $"<b>TARGET BENCH</b>\n" +
            $"Bell  |  Rings {bell.Stats.Rings}  •  Peak {bell.PeakSwing:0}°{strike}\n" +
            $"          Resonance {bell.Stats.Resonance:0.00}\n" +
            $"Rail | Travel {rail.Stats.RailTravel:0.00} m  •  Trips {rail.Stats.RailTrips}  •  Drive {rail.Stats.DriveRecovery:0.0}s\n" +
            $"Tether | Offset {tether.Stats.TetherOffset:0.00} m      Core | Integrity {core.Integrity}/3\n" +
            $"Feeder  |  Orbs {feeder.OrbsLaunched}  •  Refill {feeder.Refill:0.0}s";
    }


    void FaceViewer(Text label)
    {
        Vector3 away = Vector3.ProjectOnPlane(label.transform.position - view.position, Vector3.up);
        if (away.sqrMagnitude > .01f) label.transform.parent.rotation = Quaternion.LookRotation(away);
    }

    void Support(string title, Vector3 position, Vector3 scale)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = title;
        block.transform.SetParent(bay, false);
        block.transform.position = position;
        block.transform.localScale = scale;
        block.GetComponent<Collider>().enabled = false;
        Paint(block, new Color(.14f, .22f, .29f));
    }

    void AddTarget(Station kind, PrimitiveType shape, float z, Color tint)
    {
        var prefab = Resources.Load<GameObject>("PracticeStations/" + kind);
        var item = prefab != null ? Instantiate(prefab, bay) : new GameObject(kind.ToString());
        item.name = kind.ToString();
        item.transform.SetParent(bay, false);
        var start = new Vector3(-2.90f, 1.17f, z);
        item.transform.position = start;
        var visual = GameObject.CreatePrimitive(shape);
        visual.name = kind + " visual";
        visual.transform.SetParent(item.transform, false);
        visual.transform.localScale = Vector3.one * .26f;
        Paint(visual, tint);
        var collider = visual.GetComponent<Collider>();
        collider.isTrigger = true;
        var stats = item.GetComponent<PracticeStationState>();
        if (stats == null) stats = item.AddComponent<PracticeStationState>();
        var target = new Target
        {
            Type = kind, Object = item, Collider = collider, Start = start, Stats = stats
        };
        targets[(int)kind] = target;
        if (kind == Station.Core) target.Outline = AddOutline(visual);
        if (kind == Station.Bell || kind == Station.Tether)
        {
            Support("Stand", start + new Vector3(-.31f, .06f, 0), new Vector3(.05f, .46f, .05f));
            Support("Overhead mount", start + new Vector3(-.15f, .28f, 0), new Vector3(.34f, .045f, .05f));
        }

        if (kind == Station.Bell)
        {
            target.Body = item.AddComponent<Rigidbody>();
            target.Body.angularDamping = 1.15f;
            var hinge = item.AddComponent<HingeJoint>();
            hinge.anchor = new Vector3(0, .195f, 0);
            hinge.axis = Vector3.forward;
            hinge.useLimits = true;
            hinge.limits = new JointLimits { min = -55f, max = 55f, bounciness = .1f };
        }
        else if (kind == Station.Rail)
        {
            target.Body = item.AddComponent<Rigidbody>();
            target.Body.useGravity = false;
            target.Body.linearDamping = 1.4f;
            var rail = item.AddComponent<ConfigurableJoint>();
            rail.xMotion = ConfigurableJointMotion.Limited;
            rail.yMotion = rail.zMotion = ConfigurableJointMotion.Locked;
            rail.angularXMotion = rail.angularYMotion = rail.angularZMotion = ConfigurableJointMotion.Locked;
            rail.linearLimit = new SoftJointLimit { limit = .25f, bounciness = .15f };
        }
        else if (kind == Station.Tether)
        {
            target.Body = item.AddComponent<Rigidbody>();
            target.Body.useGravity = false;
            target.Body.linearDamping = 1f;
            var tether = item.AddComponent<SpringJoint>();
            tether.autoConfigureConnectedAnchor = false;
            tether.connectedAnchor = start + Vector3.up * .3f;
            tether.minDistance = .20f;
            tether.maxDistance = .30f;
            tether.spring = 35f;
            tether.damper = 4f;
        }
    }

    static Material AddOutline(GameObject visual)
    {
        var shader = Resources.Load<Shader>("PracticeOutline");
        if (shader == null) return null;
        var shell = new GameObject("Core outline");
        shell.transform.SetParent(visual.transform, false);
        shell.AddComponent<MeshFilter>().sharedMesh = visual.GetComponent<MeshFilter>().sharedMesh;
        var material = new Material(shader);
        shell.AddComponent<MeshRenderer>().sharedMaterial = material;
        return material;
    }

    void SpawnOrb(Vector3 source)
    {
        if (lastOrb != null) Destroy(lastOrb);
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lastOrb = orb;
        orb.name = "Practice physics orb";
        orb.transform.SetParent(bay, false);
        orb.transform.position = source + Vector3.up * .25f;
        orb.transform.localScale = Vector3.one * .16f;
        Paint(orb, new Color(.78f, .52f, .96f));
        var body = orb.AddComponent<Rigidbody>();
        body.AddForce((Vector3.up - Vector3.forward * .35f) * 2f, ForceMode.VelocityChange);
        Destroy(orb, 5f);
    }

    Text Label(string value, Vector3 where, float scale)
    {
        var sign = new GameObject("Target sign", typeof(RectTransform), typeof(Canvas));
        sign.transform.SetParent(bay, false);
        sign.transform.position = where;
        sign.transform.localScale = Vector3.one * scale;
        sign.GetComponent<RectTransform>().sizeDelta = new Vector2(430, 100);
        sign.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        text.transform.SetParent(sign.transform, false);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 24;
        text.text = value;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        text.gameObject.AddComponent<Outline>().effectColor = Color.black;
        return text;
    }

    static void Paint(GameObject target, Color value)
    {
        var props = new MaterialPropertyBlock();
        props.SetColor("_BaseColor", value);
        target.GetComponent<Renderer>().SetPropertyBlock(props);
    }

    static InputAction Bind(string path, InputActionType type)
    {
        var action = new InputAction(type: type, binding: path);
        action.Enable();
        return action;
    }

    void ReturnBaton()
    {
        if (held)
            foreach (Target target in targets) target.Touching = false;
        held = false;
        tipSampleSeconds = 0f;
        gripWasHeld = grip != null && grip.IsPressed();
        baton.transform.SetPositionAndRotation(rackAt, Quaternion.identity);
    }

    void OnDestroy()
    {
        position?.Dispose();
        rotation?.Dispose();
        tracked?.Dispose();
        grip?.Dispose();
        foreach (Target target in targets)
            if (target != null && target.Outline != null) Destroy(target.Outline);
    }
}

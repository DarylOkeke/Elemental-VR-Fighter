using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class AirUltimateController : MonoBehaviour
{
    [Header("Player & Hand References")]
    public AirHandBender leftAirHand;
    public AirHandBender rightAirHand;
    public Transform headTransform;
    public GameObject playerRoot;
    public Collider arenaGroundOverride;

    [Header("Activation & Cloud Grab Input")]
    public OVRInput.Button ultimateTrigger = OVRInput.Button.PrimaryIndexTrigger;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;
    public float dualTriggerWindow = 0.25f;

    [Header("12s Particle Wind Sphere Shield")]
    public float shieldDuration = 12f;
    public float shieldSphereRadius = 1.85f;
    public float shieldGustFollowSpeed = 4.8f;
    public float shieldSpinSpeed = 38f;
    public float shieldFrostLightIntensity = 6.0f;
    [Range(0.2f, 1.0f)]
    public float shieldParticleOpacity = 0.72f;
    public float eyeClearBandHalfHeight = 0.52f;
    [Range(0.05f, 0.8f)]
    public float eyeClearBandMinOpacity = 0.16f;

    [Header("Easy Bottom-Half Double-Trigger Grab -> Forward & Up Launch")]
    public float bottomHalfCenterAllowance = 0.35f;
    public float launchUpwardDragDistance = 0.11f;
    public float launchForwardDistance = 9.5f;
    public float cloudHeight = 15f;
    public float cloudLaunchDuration = 0.85f;
    public float cloudWaitTimeout = 14f;

    [Header("Cloud Spiral-Down -> 5s Superthick Moving Tornado")]
    public float reachUpHeightOffset = 0.10f;
    public float pullDownDistance = 0.22f;
    public float cloudSpiralDissolveDuration = 0.65f;
    public float tornadoDuration = 5f;
    public float tornadoBaseRadius = 2.15f;
    public float tornadoTopRadius = 5.20f;
    public float tornadoDamagePerSecond = 62f;
    public float tornadoDimLightMultiplier = 0.65f;
    public float tornadoDimAmbientMultiplier = 0.72f;
    public float lightingFadeDuration = 0.85f;

    [Header("Rig-Relative Joystick & Magnet Pull")]
    public float chestCloseReach = 0.18f;
    public float fullArmReach = 0.58f;
    public float minBeamDistance = 2.0f;
    public float lateralDeadzone = 0.12f;
    public float maxLateralArmReach = 0.50f;
    public float maxLateralBeamOffset = 4.5f;
    public float tornadoMaxMoveSpeed = 5.2f;
    public float magnetSearchRadius = 7.5f;
    public float magnetPullStrength = 0.88f;

    private enum AirUltPhase
    {
        Idle,
        ShieldActive,
        LaunchingCloud,
        CloudWaiting,
        TornadoActive,
        Ending
    }

    private AirUltPhase currentPhase = AirUltPhase.Idle;

    private float leftTriggerTimer = -1f;
    private float rightTriggerTimer = -1f;

    private float shieldTimer = 0f;
    private float cloudWaitTimer = 0f;
    private float tornadoTimer = 0f;

    // Double-trigger bottom-half grab state
    private bool waitingForTriggerRelease = false;
    private bool isDualBottomGrabbing = false;
    private float dualGrabStartAvgY = 0f;

    // Cloud grab -> pull-down state
    private bool leftGrabbingCloud = false;
    private bool rightGrabbingCloud = false;
    private float leftCloudGrabY = 0f;
    private float rightCloudGrabY = 0f;

    private Vector3 arenaCenter;
    private Vector2 arenaSize;
    private float arenaGroundY;

    // Particle-only wind shield objects
    private GameObject shieldRoot;
    private Light shieldFrostLight;
    private readonly List<ParticleSystem> shieldParticles = new List<ParticleSystem>();
    private readonly List<Material> shieldBandMaterials = new List<Material>();
    private readonly List<Material> runtimeMaterials = new List<Material>();

    // Waiting storm cloud (spirals down into the tornado when grabbed)
    private GameObject waitingCloudObj;
    private Vector3 cloudTargetPos;

    // Active moving tornado
    private AirUltimateTornado activeTornado;

    // Lighting backup for slight dimming during tornado
    private bool lightingCaptured = false;
    private Light mainDirectionalLight;
    private float originalLightIntensity;
    private Color originalLightColor;
    private float originalAmbientIntensity;
    private Color originalAmbientLight;

    private static Texture2D cachedSoftTex;

    private void Start()
    {
        if (playerRoot == null)
        {
            playerRoot = transform.root.gameObject;
        }
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }
    }

    private void OnDisable()
    {
        if (currentPhase != AirUltPhase.Idle)
        {
            ForceCleanupImmediate();
        }
    }

    private void Update()
    {
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        if (currentPhase == AirUltPhase.Idle)
        {
            if (!UltimateState.IsAnyUltimateActive)
            {
                CheckUltimateActivation();
            }
            return;
        }

        if (currentPhase == AirUltPhase.Ending)
        {
            return;
        }

        if (currentPhase == AirUltPhase.ShieldActive)
        {
            UpdateWindSphereShield();
            CheckDoubleTriggerBottomHalfGrab();
        }
        else if (currentPhase == AirUltPhase.CloudWaiting)
        {
            UpdateCloudGrabToTornado();
        }
        else if (currentPhase == AirUltPhase.TornadoActive)
        {
            UpdateTornadoSteeringAndTimer();
        }
    }

    private void CheckUltimateActivation()
    {
        if (leftAirHand == null || rightAirHand == null)
        {
            return;
        }

        if (OVRInput.GetDown(ultimateTrigger, OVRInput.Controller.LTouch))
        {
            leftTriggerTimer = dualTriggerWindow;
        }
        if (OVRInput.GetDown(ultimateTrigger, OVRInput.Controller.RTouch))
        {
            rightTriggerTimer = dualTriggerWindow;
        }

        if (leftTriggerTimer > 0f) leftTriggerTimer -= Time.deltaTime;
        if (rightTriggerTimer > 0f) rightTriggerTimer -= Time.deltaTime;

        bool bothTriggersPressed = leftTriggerTimer > 0f && rightTriggerTimer > 0f;
        bool bothFullOrbs = leftAirHand.HasFullSizeOrb && rightAirHand.HasFullSizeOrb;

        if (bothTriggersPressed && bothFullOrbs)
        {
            leftTriggerTimer = -1f;
            rightTriggerTimer = -1f;
            StartAirUltimateShield();
        }
    }

    private void StartAirUltimateShield()
    {
        if (!UltimateState.TryBeginUltimate(ElementType.Air, false))
        {
            return;
        }

        currentPhase = AirUltPhase.ShieldActive;
        shieldTimer = shieldDuration;
        waitingForTriggerRelease = true;
        isDualBottomGrabbing = false;
        lightingCaptured = false;

        Vector3 leftPos = leftAirHand.ConsumeOrbForUltimate();
        Vector3 rightPos = rightAirHand.ConsumeOrbForUltimate();
        SpawnWindBurst(leftPos, 0.25f, 36, 5.0f);
        SpawnWindBurst(rightPos, 0.25f, 36, 5.0f);
        StartCoroutine(TriggerDualHaptics(0.75f, 0.65f, 0.24f));

        DetectArenaBounds();
        BuildParticleWindSphereShield();
    }

    private void BuildParticleWindSphereShield()
    {
        Vector3 center = GetPlayerBodyCenter();
        shieldRoot = new GameObject("AirUltimate_WindSphereShield");
        shieldRoot.transform.position = center;
        shieldParticles.Clear();
        shieldBandMaterials.Clear();

        SphereCollider col = shieldRoot.AddComponent<SphereCollider>();
        col.radius = shieldSphereRadius;
        col.isTrigger = true;

        AirUltimateInvincibilityBarrier barrier = shieldRoot.AddComponent<AirUltimateInvincibilityBarrier>();
        barrier.Initialize(playerRoot);

        GameObject lightObj = new GameObject("ShieldFrostyBlueLight");
        lightObj.transform.SetParent(shieldRoot.transform, false);
        lightObj.transform.localPosition = Vector3.up * 0.35f;
        shieldFrostLight = lightObj.AddComponent<Light>();
        shieldFrostLight.type = LightType.Point;
        shieldFrostLight.color = new Color(0.55f, 0.88f, 1.0f);
        shieldFrostLight.range = shieldSphereRadius * 3.4f;
        shieldFrostLight.intensity = shieldFrostLightIntensity;
        shieldFrostLight.shadows = LightShadows.None;

        float eyeY = headTransform != null ? headTransform.position.y : center.y + 0.45f;

        // Layer 1: Swirling wind puffs (dense on top & bottom, clear ring around eye level)
        float shellAlpha = Mathf.Clamp(shieldParticleOpacity, 0.2f, 1.0f);
        Material shellMat = CreateWindParticleMaterial(new Color(0.84f, 0.95f, 1.0f, shellAlpha), true, eyeY);
        runtimeMaterials.Add(shellMat);
        shieldBandMaterials.Add(shellMat);

        GameObject shellObj = new GameObject("VFX_WindSphereShell");
        shellObj.transform.SetParent(shieldRoot.transform, false);
        ParticleSystem shellPs = shellObj.AddComponent<ParticleSystem>();
        var shMain = shellPs.main;
        shMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        shMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        shMain.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
        shMain.startSize = new ParticleSystem.MinMaxCurve(0.95f, 1.60f);
        shMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        shMain.startColor = new Color(0.86f, 0.96f, 1.0f, 1.0f);
        shMain.maxParticles = 340;

        var shEm = shellPs.emission;
        shEm.rateOverTime = 165f;
        shEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 145) });

        var shShape = shellPs.shape;
        shShape.shapeType = ParticleSystemShapeType.Sphere;
        shShape.radius = shieldSphereRadius;
        shShape.radiusThickness = 0.06f;

        var shVel = shellPs.velocityOverLifetime;
        shVel.enabled = true;
        shVel.orbitalY = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
        shVel.orbitalX = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);

        var shCol = shellPs.colorOverLifetime;
        shCol.enabled = true;
        shCol.color = BuildFadeInOutGradient(new Color(0.78f, 0.93f, 1.0f), 0.88f);

        ParticleSystemRenderer shRend = shellObj.GetComponent<ParticleSystemRenderer>();
        shRend.renderMode = ParticleSystemRenderMode.Billboard;
        shRend.sharedMaterial = shellMat;
        shieldParticles.Add(shellPs);

        // Layer 2: Crisp frosty-blue wind streaks (also cleared at the center ring)
        float streakAlpha = Mathf.Clamp(shieldParticleOpacity * 1.15f, 0.25f, 1.0f);
        Material streakMat = CreateWindParticleMaterial(new Color(0.68f, 0.91f, 1.0f, streakAlpha), true, eyeY);
        runtimeMaterials.Add(streakMat);
        shieldBandMaterials.Add(streakMat);

        GameObject streakObj = new GameObject("VFX_WindSphereStreaks");
        streakObj.transform.SetParent(shieldRoot.transform, false);
        ParticleSystem streakPs = streakObj.AddComponent<ParticleSystem>();
        var stMain = streakPs.main;
        stMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        stMain.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
        stMain.startSpeed = new ParticleSystem.MinMaxCurve(0.10f, 0.25f);
        stMain.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.65f);
        stMain.startColor = new Color(0.74f, 0.93f, 1.0f, 1.0f);
        stMain.maxParticles = 240;

        var stEm = streakPs.emission;
        stEm.rateOverTime = 130f;
        stEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 90) });

        var stShape = streakPs.shape;
        stShape.shapeType = ParticleSystemShapeType.Sphere;
        stShape.radius = shieldSphereRadius * 1.02f;
        stShape.radiusThickness = 0.04f;

        var stVel = streakPs.velocityOverLifetime;
        stVel.enabled = true;
        stVel.orbitalY = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
        stVel.orbitalZ = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);

        var stCol = streakPs.colorOverLifetime;
        stCol.enabled = true;
        stCol.color = BuildFadeInOutGradient(new Color(0.62f, 0.89f, 1.0f), 0.95f);

        ParticleSystemRenderer stRend = streakObj.GetComponent<ParticleSystemRenderer>();
        stRend.renderMode = ParticleSystemRenderMode.Stretch;
        stRend.velocityScale = 0.18f;
        stRend.lengthScale = 2.9f;
        stRend.sharedMaterial = streakMat;
        shieldParticles.Add(streakPs);
    }

    private void UpdateWindSphereShield()
    {
        if (shieldRoot != null)
        {
            Vector3 desiredCenter = GetPlayerBodyCenter();
            shieldRoot.transform.position = Vector3.Lerp(shieldRoot.transform.position, desiredCenter, Time.deltaTime * shieldGustFollowSpeed);
            shieldRoot.transform.Rotate(Vector3.up, shieldSpinSpeed * Time.deltaTime, Space.World);
        }

        // Keep the see-through center ring aligned with your current eye level
        if (headTransform != null)
        {
            float eyeY = headTransform.position.y;
            for (int i = 0; i < shieldBandMaterials.Count; i++)
            {
                if (shieldBandMaterials[i] != null && shieldBandMaterials[i].HasProperty("_BandCenterY"))
                {
                    shieldBandMaterials[i].SetFloat("_BandCenterY", eyeY);
                    shieldBandMaterials[i].SetFloat("_BandHalfHeight", eyeClearBandHalfHeight);
                    shieldBandMaterials[i].SetFloat("_BandMinAlpha", eyeClearBandMinOpacity);
                }
            }
        }

        if (shieldFrostLight != null)
        {
            float shimmer = 0.88f + 0.18f * Mathf.Sin(Time.time * 6.5f);
            shieldFrostLight.intensity = shieldFrostLightIntensity * shimmer;
        }

        shieldTimer -= Time.deltaTime;
        if (shieldTimer <= 0f)
        {
            StartCoroutine(EndUltimateRoutine());
        }
    }

    private void CheckDoubleTriggerBottomHalfGrab()
    {
        if (leftAirHand == null || rightAirHand == null || headTransform == null)
        {
            return;
        }

        bool leftTriggerHeld = OVRInput.Get(ultimateTrigger, OVRInput.Controller.LTouch);
        bool rightTriggerHeld = OVRInput.Get(ultimateTrigger, OVRInput.Controller.RTouch);

        if (waitingForTriggerRelease)
        {
            if (!leftTriggerHeld && !rightTriggerHeld)
            {
                waitingForTriggerRelease = false;
            }
            return;
        }

        if (!leftTriggerHeld || !rightTriggerHeld)
        {
            isDualBottomGrabbing = false;
            return;
        }

        float sphereCenterY = shieldRoot != null ? shieldRoot.transform.position.y : GetPlayerBodyCenter().y;
        float leftY = leftAirHand.transform.position.y;
        float rightY = rightAirHand.transform.position.y;
        float avgY = (leftY + rightY) * 0.5f;

        // Generous bottom-half threshold: anywhere from chest/stomach down registers cleanly
        if (!isDualBottomGrabbing)
        {
            float maxGrabY = sphereCenterY + bottomHalfCenterAllowance;
            if (avgY <= maxGrabY)
            {
                isDualBottomGrabbing = true;
                dualGrabStartAvgY = avgY;
                StartCoroutine(TriggerDualHaptics(0.55f, 0.50f, 0.09f));
            }
            return;
        }

        // Pulling both hands upward by launchUpwardDragDistance immediately fires the cloud launch
        if (avgY - dualGrabStartAvgY >= launchUpwardDragDistance)
        {
            isDualBottomGrabbing = false;
            BeginForwardAndUpCloudLaunch();
        }
    }

    private void BeginForwardAndUpCloudLaunch()
    {
        currentPhase = AirUltPhase.LaunchingCloud;

        UltimateState.SetBendingDisabled(true);
        leftAirHand.ConsumeOrbForUltimate();
        rightAirHand.ConsumeOrbForUltimate();

        DeactivateWindSphereShield();
        StartCoroutine(TriggerDualHaptics(0.90f, 0.85f, 0.25f));

        Vector3 flatForward = GetFlatLookForward();
        Vector3 headOnGround = new Vector3(headTransform.position.x, arenaGroundY, headTransform.position.z);
        float maxEdge = GetDistanceToArenaEdge(headOnGround, flatForward);
        float targetDist = Mathf.Min(launchForwardDistance, Mathf.Max(4.5f, maxEdge * 0.72f));

        Vector3 targetGround = headOnGround + (flatForward * targetDist);
        targetGround.x = Mathf.Clamp(targetGround.x, arenaCenter.x - (arenaSize.x * 0.45f), arenaCenter.x + (arenaSize.x * 0.45f));
        targetGround.z = Mathf.Clamp(targetGround.z, arenaCenter.z - (arenaSize.y * 0.45f), arenaCenter.z + (arenaSize.y * 0.45f));

        // Start right in front of the player, shoot straight forward, then curve straight up to cloudHeight
        Vector3 startInFront = headTransform.position + (flatForward * 1.15f);
        startInFront.y = Mathf.Max(arenaGroundY + 1.0f, headTransform.position.y - 0.18f);

        cloudTargetPos = new Vector3(targetGround.x, arenaGroundY + cloudHeight, targetGround.z);
        StartCoroutine(ForwardThenUpLaunchRoutine(startInFront, targetGround, cloudTargetPos));
    }

    private void DeactivateWindSphereShield()
    {
        if (shieldRoot == null)
        {
            return;
        }

        Collider col = shieldRoot.GetComponent<Collider>();
        if (col != null) col.enabled = false;

        if (shieldFrostLight != null) shieldFrostLight.enabled = false;

        for (int i = 0; i < shieldParticles.Count; i++)
        {
            if (shieldParticles[i] != null)
            {
                var em = shieldParticles[i].emission;
                em.enabled = false;
            }
        }

        Destroy(shieldRoot, 1.5f);
        shieldRoot = null;
        shieldFrostLight = null;
        shieldParticles.Clear();
        shieldBandMaterials.Clear();
    }

    private IEnumerator ForwardThenUpLaunchRoutine(Vector3 startInFront, Vector3 targetGround, Vector3 endCloudPos)
    {
        GameObject jetObj = new GameObject("VFX_AirForwardUpLaunch");
        jetObj.transform.position = startInFront;

        ParticleSystem ps = jetObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.70f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.75f, 1.55f);
        main.startColor = new Color(0.80f, 0.94f, 1.0f, 1.0f);
        main.maxParticles = 260;

        var em = ps.emission;
        em.rateOverTime = 180f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.42f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

        Material jetMat = CreateWindParticleMaterial(new Color(0.82f, 0.95f, 1.0f, 0.85f), false, 0f);
        runtimeMaterials.Add(jetMat);
        ParticleSystemRenderer psr = jetObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = jetMat;

        // Cubic Bezier control points: shoot straight out forward first, then turn sharply upward
        Vector3 p0 = startInFront;
        Vector3 p1 = new Vector3(targetGround.x, startInFront.y, targetGround.z);
        Vector3 p2 = new Vector3(targetGround.x, arenaGroundY + cloudHeight * 0.55f, targetGround.z);
        Vector3 p3 = endCloudPos;

        float elapsed = 0f;
        while (elapsed < cloudLaunchDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.15f, cloudLaunchDuration));
            float inv = 1f - t;

            Vector3 pos = (inv * inv * inv * p0)
                        + (3f * inv * inv * t * p1)
                        + (3f * inv * t * t * p2)
                        + (t * t * t * p3);

            jetObj.transform.position = pos;
            yield return null;
        }

        em.enabled = false;
        Destroy(jetObj, 1.2f);

        if (currentPhase == AirUltPhase.LaunchingCloud)
        {
            SpawnWaitingCloud(endCloudPos);
            cloudWaitTimer = cloudWaitTimeout;
            leftGrabbingCloud = false;
            rightGrabbingCloud = false;
            currentPhase = AirUltPhase.CloudWaiting;
        }
    }

    private void SpawnWaitingCloud(Vector3 pos)
    {
        waitingCloudObj = new GameObject("AirUltimate_WaitingCloud");
        waitingCloudObj.transform.position = pos;

        Material cloudMat = CreateWindParticleMaterial(new Color(0.76f, 0.88f, 0.98f, 0.90f), false, 0f);
        runtimeMaterials.Add(cloudMat);

        ParticleSystem ps = waitingCloudObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.0f, 5.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.75f);
        main.startSize = new ParticleSystem.MinMaxCurve(4.2f, 7.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.72f, 0.86f, 0.96f, 1.0f);
        main.maxParticles = 120;

        var em = ps.emission;
        em.rateOverTime = 36f;
        em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 55) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Donut;
        shape.radius = 3.2f;
        shape.donutRadius = 1.8f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.orbitalY = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);

        ParticleSystemRenderer psr = waitingCloudObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = cloudMat;

        SpawnWindBurst(pos, 1.8f, 40, 6.5f);
    }

    private void UpdateCloudGrabToTornado()
    {
        cloudWaitTimer -= Time.deltaTime;
        if (cloudWaitTimer <= 0f)
        {
            StartCoroutine(EndUltimateRoutine());
            return;
        }

        if (headTransform == null)
        {
            return;
        }

        bool triggered = CheckHandCloudPullDown(leftAirHand != null ? leftAirHand.transform : null, OVRInput.Controller.LTouch, ref leftGrabbingCloud, ref leftCloudGrabY)
                      || CheckHandCloudPullDown(rightAirHand != null ? rightAirHand.transform : null, OVRInput.Controller.RTouch, ref rightGrabbingCloud, ref rightCloudGrabY);

        if (triggered)
        {
            ConvertCloudIntoMovingTornado();
        }
    }

    private bool CheckHandCloudPullDown(Transform hand, OVRInput.Controller controller, ref bool isGrabbing, ref float grabStartY)
    {
        if (hand == null)
        {
            return false;
        }

        bool gripDown = OVRInput.GetDown(grabButton, controller);
        bool gripHeld = OVRInput.Get(grabButton, controller);
        bool gripUp = OVRInput.GetUp(grabButton, controller);

        if (!isGrabbing && gripDown)
        {
            if (hand.position.y >= headTransform.position.y + reachUpHeightOffset)
            {
                isGrabbing = true;
                grabStartY = hand.position.y;
                StartCoroutine(TriggerHaptic(controller, 0.45f, 0.35f, 0.08f));
            }
        }

        if (isGrabbing && gripHeld)
        {
            if (grabStartY - hand.position.y >= pullDownDistance)
            {
                isGrabbing = false;
                return true;
            }
        }

        if (gripUp || !gripHeld)
        {
            isGrabbing = false;
        }

        return false;
    }

    private void ConvertCloudIntoMovingTornado()
    {
        currentPhase = AirUltPhase.TornadoActive;
        tornadoTimer = tornadoDuration;

        Vector3 startGround = new Vector3(cloudTargetPos.x, arenaGroundY, cloudTargetPos.z);

        // Spiral-dissolve the waiting cloud downward into the emerging tornado
        if (waitingCloudObj != null)
        {
            GameObject dissolvingCloud = waitingCloudObj;
            waitingCloudObj = null;
            StartCoroutine(SpiralDissolveCloudDownward(dissolvingCloud, cloudTargetPos, startGround, cloudSpiralDissolveDuration));
        }

        CaptureOriginalLighting();
        StartCoroutine(FadeTornadoLightingRoutine(true, lightingFadeDuration));

        GameObject tornadoObj = new GameObject("AirUltimate_MovingTornado");
        activeTornado = tornadoObj.AddComponent<AirUltimateTornado>();
        activeTornado.Initialize(
            playerRoot,
            startGround,
            cloudHeight,
            tornadoBaseRadius,
            tornadoTopRadius,
            tornadoDamagePerSecond,
            cloudSpiralDissolveDuration
        );
        { var netTornado = activeTornado; SpellNet.TrackZone(() => netTornado.transform.position, () => netTornado != null, ElementType.Air, tornadoBaseRadius + 0.55f); }

        StartCoroutine(TriggerDualHaptics(0.95f, 0.85f, 0.28f));
    }

    private IEnumerator SpiralDissolveCloudDownward(GameObject cloudObj, Vector3 topPos, Vector3 groundPos, float duration)
    {
        if (cloudObj == null)
        {
            yield break;
        }

        ParticleSystem ps = cloudObj.GetComponent<ParticleSystem>();
        if (ps != null)
        {
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = new ParticleSystem.MinMaxCurve(6.5f, 9.5f);
            vel.y = new ParticleSystem.MinMaxCurve(-8.0f, -12.0f);
        }

        float elapsed = 0f;
        Vector3 startScale = cloudObj.transform.localScale;
        Vector3 endPos = groundPos + Vector3.up * 1.4f;

        while (elapsed < duration && cloudObj != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.15f, duration));
            float eased = t * t;

            // Spiral inward and downward while rotating rapidly
            float spiralAngle = t * Mathf.PI * 4.5f;
            float spiralRad = Mathf.Lerp(1.6f, 0.1f, t);
            Vector3 spiralOffset = new Vector3(Mathf.Cos(spiralAngle) * spiralRad, 0f, Mathf.Sin(spiralAngle) * spiralRad);

            cloudObj.transform.position = Vector3.Lerp(topPos, endPos, eased) + spiralOffset;
            cloudObj.transform.Rotate(Vector3.up, 520f * Time.deltaTime, Space.World);
            cloudObj.transform.localScale = Vector3.Lerp(startScale, startScale * 0.22f, t);

            if (ps != null && t > 0.65f)
            {
                var em = ps.emission;
                em.enabled = false;
            }

            yield return null;
        }

        if (cloudObj != null)
        {
            if (ps != null)
            {
                var em = ps.emission;
                em.enabled = false;
            }
            Destroy(cloudObj, 1.0f);
        }
    }

    private void UpdateTornadoSteeringAndTimer()
    {
        tornadoTimer -= Time.deltaTime;
        if (tornadoTimer <= 0f)
        {
            StartCoroutine(EndUltimateRoutine());
            return;
        }

        if (activeTornado == null || headTransform == null)
        {
            return;
        }

        bool leftHeld = leftAirHand != null && OVRInput.Get(grabButton, OVRInput.Controller.LTouch);
        bool rightHeld = rightAirHand != null && OVRInput.Get(grabButton, OVRInput.Controller.RTouch);

        Vector3 controlPos;
        if (leftHeld && rightHeld)
        {
            controlPos = (leftAirHand.transform.position + rightAirHand.transform.position) * 0.5f;
        }
        else if (leftHeld)
        {
            controlPos = leftAirHand.transform.position;
        }
        else if (rightHeld)
        {
            controlPos = rightAirHand.transform.position;
        }
        else if (leftAirHand != null && rightAirHand != null)
        {
            controlPos = (leftAirHand.transform.position + rightAirHand.transform.position) * 0.5f;
        }
        else
        {
            return;
        }

        Vector3 targetGround = ComputeJoystickGroundTarget(controlPos);
        activeTornado.UpdateTargetPosition(targetGround, tornadoMaxMoveSpeed);
    }

    private Vector3 ComputeJoystickGroundTarget(Vector3 controlPos)
    {
        Vector3 flatForward = GetFlatLookForward();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;
        Vector3 headOnGround = new Vector3(headTransform.position.x, arenaGroundY, headTransform.position.z);

        Vector3 relToHead = controlPos - headTransform.position;

        float forwardReach = Vector3.Dot(relToHead, flatForward);
        float reachT = Mathf.Clamp01(Mathf.InverseLerp(chestCloseReach, fullArmReach, forwardReach));
        float maxDistToEdge = GetDistanceToArenaEdge(headOnGround, flatForward);
        float targetDistance = Mathf.Lerp(minBeamDistance, maxDistToEdge, reachT);

        float rawLateral = Vector3.Dot(relToHead, flatRight);
        float absLat = Mathf.Abs(rawLateral);
        float lateralOffset = 0f;
        if (absLat > lateralDeadzone)
        {
            float normLat = Mathf.Clamp01((absLat - lateralDeadzone) / Mathf.Max(0.05f, maxLateralArmReach - lateralDeadzone));
            lateralOffset = Mathf.Sign(rawLateral) * normLat * maxLateralBeamOffset;
        }

        Vector3 rawGroundTarget = headOnGround + (flatForward * targetDistance) + (flatRight * lateralOffset);
        rawGroundTarget.x = Mathf.Clamp(rawGroundTarget.x, arenaCenter.x - (arenaSize.x * 0.48f), arenaCenter.x + (arenaSize.x * 0.48f));
        rawGroundTarget.z = Mathf.Clamp(rawGroundTarget.z, arenaCenter.z - (arenaSize.y * 0.48f), arenaCenter.z + (arenaSize.y * 0.48f));

        return ApplyTargetMagnetPull(rawGroundTarget);
    }

    private Vector3 ApplyTargetMagnetPull(Vector3 desiredGroundPoint)
    {
        Collider[] nearby = Physics.OverlapSphere(desiredGroundPoint, magnetSearchRadius, ~0, QueryTriggerInteraction.Collide);
        Vector3 bestTargetCenter = Vector3.zero;
        bool foundTarget = false;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            if (playerRoot != null && nearby[i].transform.IsChildOf(playerRoot.transform)) continue;
            if (nearby[i].GetComponentInParent<IDamageable>() == null) continue;

            if ((nearby[i].GetComponentInParent<WaterShieldWall>() != null || nearby[i].GetComponentInParent<IShield>() != null) ||
                nearby[i].GetComponentInParent<EarthWallShield>() != null ||
                nearby[i].GetComponentInParent<FireWallShield>() != null ||
                nearby[i].GetComponentInParent<AirShieldWall>() != null ||
                nearby[i].GetComponentInParent<AirUltimateInvincibilityBarrier>() != null)
            {
                continue;
            }

            Vector3 candidatePos = nearby[i].bounds.center;
            float flatDist = Vector2.Distance(
                new Vector2(desiredGroundPoint.x, desiredGroundPoint.z),
                new Vector2(candidatePos.x, candidatePos.z)
            );

            if (flatDist < bestDist)
            {
                bestDist = flatDist;
                bestTargetCenter = candidatePos;
                foundTarget = true;
            }
        }

        if (!foundTarget) return desiredGroundPoint;

        Vector3 targetOnGround = new Vector3(bestTargetCenter.x, arenaGroundY, bestTargetCenter.z);
        float normalizedProximity = Mathf.Clamp01(1f - (bestDist / Mathf.Max(0.1f, magnetSearchRadius)));
        float pullFactor = Mathf.Pow(normalizedProximity, 0.55f) * magnetPullStrength;
        return Vector3.Lerp(desiredGroundPoint, targetOnGround, pullFactor);
    }

    private IEnumerator EndUltimateRoutine()
    {
        if (currentPhase == AirUltPhase.Ending)
        {
            yield break;
        }
        currentPhase = AirUltPhase.Ending;

        DeactivateWindSphereShield();

        if (waitingCloudObj != null)
        {
            Destroy(waitingCloudObj);
            waitingCloudObj = null;
        }

        if (activeTornado != null)
        {
            activeTornado.StopAndDissolve();
            activeTornado = null;
        }

        if (lightingCaptured)
        {
            yield return StartCoroutine(FadeTornadoLightingRoutine(false, lightingFadeDuration));
        }
        else
        {
            yield return new WaitForSeconds(0.45f);
        }

        List<Material> materialsToDispose = new List<Material>(runtimeMaterials);
        runtimeMaterials.Clear();
        StartCoroutine(DisposeMaterialsAfterDelay(materialsToDispose, 2.0f));

        currentPhase = AirUltPhase.Idle;
        UltimateState.EndUltimate(ElementType.Air);
    }

    private IEnumerator DisposeMaterialsAfterDelay(List<Material> mats, float delay)
    {
        yield return new WaitForSeconds(delay);
        for (int i = 0; i < mats.Count; i++)
        {
            if (mats[i] != null)
            {
                Destroy(mats[i]);
            }
        }
    }

    private void ForceCleanupImmediate()
    {
        if (shieldRoot != null) Destroy(shieldRoot);
        if (waitingCloudObj != null) Destroy(waitingCloudObj);
        if (activeTornado != null) Destroy(activeTornado.gameObject);

        if (lightingCaptured)
        {
            if (mainDirectionalLight != null)
            {
                mainDirectionalLight.intensity = originalLightIntensity;
                mainDirectionalLight.color = originalLightColor;
            }
            RenderSettings.ambientIntensity = originalAmbientIntensity;
            RenderSettings.ambientLight = originalAmbientLight;
            lightingCaptured = false;
        }

        CleanupMaterials();
        currentPhase = AirUltPhase.Idle;
        UltimateState.EndUltimate(ElementType.Air);
    }

    private void CleanupMaterials()
    {
        for (int i = 0; i < runtimeMaterials.Count; i++)
        {
            if (runtimeMaterials[i] != null)
            {
                Destroy(runtimeMaterials[i]);
            }
        }
        runtimeMaterials.Clear();
        shieldBandMaterials.Clear();
    }

    private void CaptureOriginalLighting()
    {
        if (lightingCaptured) return;

        mainDirectionalLight = RenderSettings.sun;
        if (mainDirectionalLight == null)
        {
            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                {
                    mainDirectionalLight = lights[i];
                    break;
                }
            }
        }

        if (mainDirectionalLight != null)
        {
            originalLightIntensity = mainDirectionalLight.intensity;
            originalLightColor = mainDirectionalLight.color;
        }

        originalAmbientIntensity = RenderSettings.ambientIntensity;
        originalAmbientLight = RenderSettings.ambientLight;
        lightingCaptured = true;
    }

    private IEnumerator FadeTornadoLightingRoutine(bool dim, float duration)
    {
        Color coolDimLight = new Color(0.76f, 0.86f, 0.96f);
        Color coolAmbient = new Color(0.36f, 0.44f, 0.54f);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            float smooth = t * t * (3f - 2f * t);
            float factor = dim ? smooth : (1f - smooth);

            if (mainDirectionalLight != null)
            {
                mainDirectionalLight.intensity = Mathf.Lerp(originalLightIntensity, originalLightIntensity * tornadoDimLightMultiplier, factor);
                mainDirectionalLight.color = Color.Lerp(originalLightColor, coolDimLight, factor);
            }

            RenderSettings.ambientIntensity = Mathf.Lerp(originalAmbientIntensity, originalAmbientIntensity * tornadoDimAmbientMultiplier, factor);
            RenderSettings.ambientLight = Color.Lerp(originalAmbientLight, coolAmbient, factor);
            yield return null;
        }

        if (!dim)
        {
            lightingCaptured = false;
        }
    }

    private Vector3 GetPlayerBodyCenter()
    {
        if (headTransform == null)
        {
            return transform.position + Vector3.up * 1.0f;
        }
        float centerY = Mathf.Lerp(arenaGroundY, headTransform.position.y, 0.62f);
        return new Vector3(headTransform.position.x, centerY, headTransform.position.z);
    }

    private Vector3 GetFlatLookForward()
    {
        Vector3 flatForward = headTransform != null ? headTransform.forward : Vector3.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        return flatForward.normalized;
    }

    private float GetDistanceToArenaEdge(Vector3 originOnGround, Vector3 flatDir)
    {
        float halfX = arenaSize.x * 0.48f;
        float halfZ = arenaSize.y * 0.48f;
        float minX = arenaCenter.x - halfX;
        float maxX = arenaCenter.x + halfX;
        float minZ = arenaCenter.z - halfZ;
        float maxZ = arenaCenter.z + halfZ;

        float distX = float.MaxValue;
        if (Mathf.Abs(flatDir.x) > 0.0001f)
        {
            float edgeX = flatDir.x > 0f ? maxX : minX;
            float d = (edgeX - originOnGround.x) / flatDir.x;
            if (d > 0f) distX = d;
        }

        float distZ = float.MaxValue;
        if (Mathf.Abs(flatDir.z) > 0.0001f)
        {
            float edgeZ = flatDir.z > 0f ? maxZ : minZ;
            float d = (edgeZ - originOnGround.z) / flatDir.z;
            if (d > 0f) distZ = d;
        }

        float edgeDist = Mathf.Min(distX, distZ);
        if (edgeDist == float.MaxValue || edgeDist < minBeamDistance)
        {
            return Mathf.Max(minBeamDistance + 2f, arenaSize.y * 0.5f);
        }

        return edgeDist;
    }

    private void DetectArenaBounds()
    {
        Vector3 refPos = headTransform != null ? headTransform.position : transform.position;
        Collider groundCol = arenaGroundOverride;

        if (groundCol == null)
        {
            RaycastHit[] hits = Physics.RaycastAll(refPos + Vector3.up * 0.5f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (playerRoot != null && hits[i].transform.IsChildOf(playerRoot.transform)) continue;
                if (hits[i].distance < closest)
                {
                    closest = hits[i].distance;
                    groundCol = hits[i].collider;
                    arenaGroundY = hits[i].point.y;
                }
            }
        }
        else
        {
            arenaGroundY = groundCol.bounds.max.y;
        }

        if (groundCol != null)
        {
            Bounds b = groundCol.bounds;
            arenaCenter = new Vector3(b.center.x, arenaGroundY, b.center.z);
            arenaSize = new Vector2(Mathf.Clamp(b.size.x, 18f, 48f), Mathf.Clamp(b.size.z, 18f, 48f));
        }
        else
        {
            arenaGroundY = playerRoot != null ? playerRoot.transform.position.y : 0f;
            arenaCenter = new Vector3(refPos.x, arenaGroundY, refPos.z);
            arenaSize = new Vector2(26f, 26f);
        }
    }

    private void SpawnWindBurst(Vector3 pos, float radius, int count, float speed)
    {
        GameObject obj = new GameObject("VFX_AirUltWindBurst");
        obj.transform.position = pos;

        ParticleSystem ps = obj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 0.7f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.30f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.55f);
        main.startColor = new Color(0.80f, 0.94f, 1.0f, 1.0f);

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.05f));

        Material burstMat = CreateWindParticleMaterial(new Color(0.82f, 0.95f, 1.0f, 0.80f), false, 0f);
        runtimeMaterials.Add(burstMat);

        ParticleSystemRenderer psr = obj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = burstMat;

        ps.Play();
        Destroy(obj, 1.2f);
    }

    private static Gradient BuildFadeInOutGradient(Color rgb, float peakAlpha)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] { new GradientColorKey(rgb, 0f), new GradientColorKey(rgb, 1f) },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(peakAlpha, 0.20f),
                new GradientAlphaKey(peakAlpha, 0.78f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
    }

    private Material CreateWindParticleMaterial(Color color, bool useEyeClearBand, float bandCenterY)
    {
        Shader windShader = Shader.Find("Gio/AirUltWindParticle");
        if (windShader != null)
        {
            Material mat = new Material(windShader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_UseCenterBand", useEyeClearBand ? 1f : 0f);
            mat.SetFloat("_BandCenterY", bandCenterY);
            mat.SetFloat("_BandHalfHeight", eyeClearBandHalfHeight);
            mat.SetFloat("_BandMinAlpha", eyeClearBandMinOpacity);
            return mat;
        }

        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");
        Material fb = new Material(s);
        fb.SetFloat("_Surface", 1f);
        fb.SetFloat("_Blend", 0f);
        fb.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        fb.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        fb.SetInt("_ZWrite", 0);
        fb.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        fb.renderQueue = (int)RenderQueue.Transparent;

        if (cachedSoftTex == null)
        {
            int size = 64;
            cachedSoftTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            cachedSoftTex.wrapMode = TextureWrapMode.Clamp;
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half + 0.5f) / half;
                    float dy = (y - half + 0.5f) / half;
                    float edge = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    cachedSoftTex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge)));
                }
            }
            cachedSoftTex.Apply();
        }

        fb.SetTexture("_BaseMap", cachedSoftTex);
        fb.mainTexture = cachedSoftTex;
        fb.SetColor("_BaseColor", color);
        fb.color = color;
        return fb;
    }

    private IEnumerator TriggerDualHaptics(float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, OVRInput.Controller.LTouch);
        OVRInput.SetControllerVibration(frequency, amplitude, OVRInput.Controller.RTouch);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
    }

    private IEnumerator TriggerHaptic(OVRInput.Controller controller, float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, controller);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}

public class AirUltimateInvincibilityBarrier : MonoBehaviour, IDamageable
{
    private GameObject owner;

    private void OnEnable()
    {
        if (PlayerHealth.Local != null) PlayerHealth.Local.Invulnerable = true;
    }

    private void OnDisable()
    {
        if (PlayerHealth.Local != null) PlayerHealth.Local.Invulnerable = false;
    }

    public void Initialize(GameObject playerOwner)
    {
        owner = playerOwner;
    }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        // Invincible wind sphere absorbs all incoming attacks without breaking
    }

    private void OnTriggerEnter(Collider other)
    {
        if (owner != null && other.transform.IsChildOf(owner.transform))
        {
            return;
        }

        if (other.GetComponentInParent<AirOrbMove>() != null)
        {
            return;
        }

        Rigidbody rb = other.attachedRigidbody;
        if (rb != null && !rb.isKinematic)
        {
            Vector3 pushOut = (other.transform.position - transform.position).normalized;
            rb.linearVelocity = pushOut * Mathf.Max(8f, rb.linearVelocity.magnitude);
        }
    }
}
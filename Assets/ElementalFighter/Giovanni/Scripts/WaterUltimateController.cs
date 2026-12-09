using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class WaterUltimateController : MonoBehaviour
{
    [Header("Player & Hand References")]
    public WaterHandBender leftWaterHand;
    public WaterHandBender rightWaterHand;
    public Transform headTransform;
    public GameObject playerRoot;
    public Collider arenaGroundOverride;

    [Header("Activation Input")]
    public OVRInput.Button ultimateTrigger = OVRInput.Button.PrimaryIndexTrigger;
    public OVRInput.Button cloudGrabButton = OVRInput.Button.PrimaryHandTrigger;
    public float dualTriggerWindow = 0.25f;

    [Header("Cloud Grab & Rig-Relative Joystick")]
    public float reachUpHeightOffset = 0.10f;
    public float pullDownDistance = 0.22f;
    public float maxCloudGrabDistance = 45f;
    public float chestCloseReach = 0.18f;
    public float fullArmReach = 0.58f;
    public float minBeamDistance = 2.0f;
    public float lateralDeadzone = 0.12f;
    public float maxLateralArmReach = 0.50f;
    public float maxLateralBeamOffset = 4.5f;
    public float beamSteerFollowSpeed = 14f;

    [Header("Strong Magnet Pull (IDamageable)")]
    public float magnetSearchRadius = 7.5f;
    public float magnetPullStrength = 0.88f;

    [Header("Arena Storm & Lighting")]
    public float cloudHeight = 15f;
    public float minArenaSize = 18f;
    public float maxArenaSize = 48f;
    public float stormFadeInDuration = 1.1f;
    public float stormFadeOutDuration = 1.4f;
    public float attackDuration = 7f;
    public float idleSafetyTimeout = 20f;
    public float darkenedLightMultiplier = 0.36f;
    public float darkenedAmbientMultiplier = 0.48f;

    [Header("Ice Cone Settings")]
    public Material iceShardMaterial;
    public float cloudConeRadius = 2.8f;
    public float groundConeRadius = 1.05f;
    public float iceDamagePerSecond = 45f;

    private class HandAttackState
    {
        public OVRInput.Controller controller;
        public Transform handTransform;
        public bool isGrabbingCloud;
        public float grabStartY;
        public Vector3 grabbedCloudPoint;
        public WaterUltimateIceBeam activeBeam;
    }

    private HandAttackState leftState;
    private HandAttackState rightState;

    private float leftTriggerTimer = -1f;
    private float rightTriggerTimer = -1f;

    private bool isRunning = false;
    private bool isEndingUltimate = false;
    private bool countdownStarted = false;
    private float attackCountdownTimer = 0f;
    private float stormElapsedTimer = 0f;

    private bool hasSharedGroundTarget = false;
    private Vector3 currentSharedGroundTarget;

    private Vector3 arenaCenter;
    private Vector2 arenaSize;
    private float arenaGroundY;

    private GameObject stormRoot;
    private readonly List<ParticleSystem> stormParticles = new List<ParticleSystem>();
    private readonly List<Material> stormMaterials = new List<Material>();

    private Light mainDirectionalLight;
    private float originalLightIntensity;
    private Color originalLightColor;
    private float originalAmbientIntensity;
    private Color originalAmbientLight;
    private bool originalFogEnabled;
    private Color originalFogColor;
    private float originalFogDensity;

    private static Texture2D cachedSoftCloudTex;
    private static Material cachedWaterBurstMat;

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

        leftState = new HandAttackState
        {
            controller = OVRInput.Controller.LTouch,
            handTransform = leftWaterHand != null ? leftWaterHand.transform : null
        };
        rightState = new HandAttackState
        {
            controller = OVRInput.Controller.RTouch,
            handTransform = rightWaterHand != null ? rightWaterHand.transform : null
        };
    }

    private void OnDisable()
    {
        if (isRunning)
        {
            ForceRestoreImmediate();
        }
    }

    private void Update()
    {
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        if (!isRunning)
        {
            if (!UltimateState.IsAnyUltimateActive)
            {
                CheckUltimateActivation();
            }
            return;
        }

        if (isEndingUltimate)
        {
            return;
        }

        stormElapsedTimer += Time.deltaTime;

        UpdateHandGrabAndRelease(leftState);
        UpdateHandGrabAndRelease(rightState);
        UpdateSharedBeamSteering();

        if (countdownStarted)
        {
            attackCountdownTimer -= Time.deltaTime;
            if (attackCountdownTimer <= 0f)
            {
                StartCoroutine(EndUltimateRoutine());
            }
        }
        else if (stormElapsedTimer >= idleSafetyTimeout)
        {
            StartCoroutine(EndUltimateRoutine());
        }
    }

    private void CheckUltimateActivation()
    {
        if (leftWaterHand == null || rightWaterHand == null)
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

        if (leftTriggerTimer > 0f)
        {
            leftTriggerTimer -= Time.deltaTime;
        }
        if (rightTriggerTimer > 0f)
        {
            rightTriggerTimer -= Time.deltaTime;
        }

        bool bothTriggersPressed = leftTriggerTimer > 0f && rightTriggerTimer > 0f;
        bool bothFullOrbs = leftWaterHand.HasFullSizeOrb && rightWaterHand.HasFullSizeOrb;

        if (bothTriggersPressed && bothFullOrbs)
        {
            leftTriggerTimer = -1f;
            rightTriggerTimer = -1f;
            StartUltimate();
        }
    }

    private void StartUltimate()
    {
        if (!UltimateState.TryBeginUltimate(ElementType.Water))
        {
            return;
        }

        isRunning = true;
        isEndingUltimate = false;
        countdownStarted = false;
        hasSharedGroundTarget = false;
        attackCountdownTimer = attackDuration;
        stormElapsedTimer = 0f;

        Vector3 leftBurstPos = leftWaterHand.ConsumeOrbForUltimate();
        Vector3 rightBurstPos = rightWaterHand.ConsumeOrbForUltimate();

        SpawnHandWaterExplosion(leftBurstPos);
        SpawnHandWaterExplosion(rightBurstPos);
        StartCoroutine(TriggerDualHaptics(0.95f, 0.85f, 0.35f));

        DetectArenaBounds();
        CaptureOriginalLighting();
        SpawnStormArenaVisuals();
        StartCoroutine(FadeStormRoutine(true, stormFadeInDuration));
    }

    private Vector3 GetFlatLookForward()
    {
        Vector3 flatForward = headTransform != null ? headTransform.forward : Vector3.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f)
        {
            flatForward = Vector3.forward;
        }
        return flatForward.normalized;
    }

    private Vector3 ComputeCloudGrabPoint(Transform hand)
    {
        float cloudY = arenaGroundY + cloudHeight;
        Vector3 aimDir = hand.forward;

        // If pointing too flat/downward while reaching up, aim outward through the raised hand
        if (aimDir.y < 0.08f)
        {
            Vector3 headToHand = hand.position - headTransform.position;
            if (headToHand.sqrMagnitude < 0.001f)
            {
                headToHand = Vector3.up;
            }
            aimDir = (headToHand.normalized + Vector3.up * 0.25f).normalized;
        }

        float rayDist = (cloudY - hand.position.y) / Mathf.Max(0.08f, aimDir.y);
        rayDist = Mathf.Clamp(rayDist, 0f, maxCloudGrabDistance);

        Vector3 cloudHit = hand.position + (aimDir * rayDist);
        cloudHit.y = cloudY;
        cloudHit.x = Mathf.Clamp(cloudHit.x, arenaCenter.x - (arenaSize.x * 0.52f), arenaCenter.x + (arenaSize.x * 0.52f));
        cloudHit.z = Mathf.Clamp(cloudHit.z, arenaCenter.z - (arenaSize.y * 0.52f), arenaCenter.z + (arenaSize.y * 0.52f));
        return cloudHit;
    }

    private float GetDistanceToArenaEdge(Vector3 originOnGround, Vector3 flatForward)
    {
        float halfX = arenaSize.x * 0.48f;
        float halfZ = arenaSize.y * 0.48f;
        float minX = arenaCenter.x - halfX;
        float maxX = arenaCenter.x + halfX;
        float minZ = arenaCenter.z - halfZ;
        float maxZ = arenaCenter.z + halfZ;

        float distX = float.MaxValue;
        if (Mathf.Abs(flatForward.x) > 0.0001f)
        {
            float edgeX = flatForward.x > 0f ? maxX : minX;
            float d = (edgeX - originOnGround.x) / flatForward.x;
            if (d > 0f)
            {
                distX = d;
            }
        }

        float distZ = float.MaxValue;
        if (Mathf.Abs(flatForward.z) > 0.0001f)
        {
            float edgeZ = flatForward.z > 0f ? maxZ : minZ;
            float d = (edgeZ - originOnGround.z) / flatForward.z;
            if (d > 0f)
            {
                distZ = d;
            }
        }

        float edgeDist = Mathf.Min(distX, distZ);
        if (edgeDist == float.MaxValue || edgeDist < minBeamDistance)
        {
            return Mathf.Max(minBeamDistance + 2f, arenaSize.y * 0.5f);
        }

        return edgeDist;
    }

    private Vector3 ComputeJoystickGroundTarget(Vector3 controlPos)
    {
        Vector3 flatForward = GetFlatLookForward();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;
        Vector3 headOnGround = new Vector3(headTransform.position.x, arenaGroundY, headTransform.position.z);

        Vector3 relToHead = controlPos - headTransform.position;

        // Forward/back reach relative to rig: chest -> close in front, extended -> end of arena
        float forwardReach = Vector3.Dot(relToHead, flatForward);
        float reachT = Mathf.Clamp01(Mathf.InverseLerp(chestCloseReach, fullArmReach, forwardReach));
        float maxDistToEdge = GetDistanceToArenaEdge(headOnGround, flatForward);
        float targetDistance = Mathf.Lerp(minBeamDistance, maxDistToEdge, reachT);

        // Left/right joystick room relative to rig while staying anchored to look direction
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

    private void UpdateHandGrabAndRelease(HandAttackState state)
    {
        if (state.handTransform == null || headTransform == null)
        {
            return;
        }

        bool gripDown = OVRInput.GetDown(cloudGrabButton, state.controller);
        bool gripHeld = OVRInput.Get(cloudGrabButton, state.controller);
        bool gripUp = OVRInput.GetUp(cloudGrabButton, state.controller);

        // 1. Reach up and point anywhere on the clouds to lock the cloud origin
        if (!state.isGrabbingCloud && state.activeBeam == null && gripDown)
        {
            if (state.handTransform.position.y >= headTransform.position.y + reachUpHeightOffset)
            {
                state.isGrabbingCloud = true;
                state.grabStartY = state.handTransform.position.y;
                state.grabbedCloudPoint = ComputeCloudGrabPoint(state.handTransform);
                StartCoroutine(TriggerHaptic(state.controller, 0.4f, 0.35f, 0.08f));
            }
        }

        // 2. Pull down to launch the stream from that grabbed cloud point
        if (state.isGrabbingCloud && state.activeBeam == null && gripHeld)
        {
            float pulledDown = state.grabStartY - state.handTransform.position.y;
            if (pulledDown >= pullDownDistance)
            {
                BeginIceConeAttack(state);
            }
        }

        // 3. Releasing Grip cuts off only that hand's stream
        if (gripUp || !gripHeld)
        {
            state.isGrabbingCloud = false;
            if (state.activeBeam != null)
            {
                state.activeBeam.StopAndDissolve();
                state.activeBeam = null;
            }
        }
    }

    private void UpdateSharedBeamSteering()
    {
        bool leftActive = leftState.activeBeam != null && leftState.handTransform != null;
        bool rightActive = rightState.activeBeam != null && rightState.handTransform != null;

        if (!leftActive && !rightActive)
        {
            hasSharedGroundTarget = false;
            return;
        }

        // Solo joystick if 1 hand is active; joined averaged joystick if both hands are active
        Vector3 controlPos;
        if (leftActive && rightActive)
        {
            controlPos = (leftState.handTransform.position + rightState.handTransform.position) * 0.5f;
        }
        else if (leftActive)
        {
            controlPos = leftState.handTransform.position;
        }
        else
        {
            controlPos = rightState.handTransform.position;
        }

        currentSharedGroundTarget = ComputeJoystickGroundTarget(controlPos);
        hasSharedGroundTarget = true;

        if (leftActive)
        {
            leftState.activeBeam.UpdateGroundTarget(currentSharedGroundTarget, beamSteerFollowSpeed);
        }
        if (rightActive)
        {
            rightState.activeBeam.UpdateGroundTarget(currentSharedGroundTarget, beamSteerFollowSpeed);
        }
    }

    private void BeginIceConeAttack(HandAttackState state)
    {
        if (!countdownStarted)
        {
            countdownStarted = true;
            attackCountdownTimer = attackDuration;
        }

        // Cloud origin stays wherever this hand pointed on the clouds
        Vector3 fixedCloudAnchor = state.grabbedCloudPoint;

        // If the other hand already has a stream going, connect directly to its ground point
        Vector3 startGround = hasSharedGroundTarget
            ? currentSharedGroundTarget
            : ComputeJoystickGroundTarget(state.handTransform.position);

        currentSharedGroundTarget = startGround;
        hasSharedGroundTarget = true;

        GameObject beamObj = new GameObject("WaterUltimateIceBeam_" + state.controller);
        WaterUltimateIceBeam beam = beamObj.AddComponent<WaterUltimateIceBeam>();
        beam.Initialize(
            playerRoot,
            fixedCloudAnchor,
            startGround,
            cloudConeRadius,
            groundConeRadius,
            iceDamagePerSecond,
            iceShardMaterial
        );
        SpellNet.TrackZone(() => beam.GroundTarget, () => beam != null, ElementType.Water, groundConeRadius + 0.35f);

        state.activeBeam = beam;
        StartCoroutine(TriggerHaptic(state.controller, 0.85f, 0.75f, 0.18f));
    }

    private Vector3 ApplyTargetMagnetPull(Vector3 desiredGroundPoint)
    {
        Collider[] nearby = Physics.OverlapSphere(desiredGroundPoint, magnetSearchRadius, ~0, QueryTriggerInteraction.Collide);
        Vector3 bestTargetCenter = Vector3.zero;
        bool foundTarget = false;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            if (playerRoot != null && nearby[i].transform.IsChildOf(playerRoot.transform))
            {
                continue;
            }

            IDamageable dmg = nearby[i].GetComponentInParent<IDamageable>();
            if (dmg == null)
            {
                continue;
            }

            if ((nearby[i].GetComponentInParent<WaterShieldWall>() != null || nearby[i].GetComponentInParent<IShield>() != null) ||
                nearby[i].GetComponentInParent<EarthWallShield>() != null ||
                nearby[i].GetComponentInParent<FireWallShield>() != null ||
                nearby[i].GetComponentInParent<AirShieldWall>() != null)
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

        if (!foundTarget)
        {
            return desiredGroundPoint;
        }

        Vector3 targetOnGround = new Vector3(bestTargetCenter.x, arenaGroundY, bestTargetCenter.z);
        float normalizedProximity = Mathf.Clamp01(1f - (bestDist / Mathf.Max(0.1f, magnetSearchRadius)));
        float pullFactor = Mathf.Pow(normalizedProximity, 0.55f) * magnetPullStrength;
        return Vector3.Lerp(desiredGroundPoint, targetOnGround, pullFactor);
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
                if (playerRoot != null && hits[i].transform.IsChildOf(playerRoot.transform))
                {
                    continue;
                }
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
            float sizeX = Mathf.Clamp(b.size.x, minArenaSize, maxArenaSize);
            float sizeZ = Mathf.Clamp(b.size.z, minArenaSize, maxArenaSize);
            arenaSize = new Vector2(sizeX, sizeZ);
        }
        else
        {
            arenaGroundY = playerRoot != null ? playerRoot.transform.position.y : 0f;
            arenaCenter = new Vector3(refPos.x, arenaGroundY, refPos.z);
            arenaSize = new Vector2(26f, 26f);
        }
    }

    private void SpawnStormArenaVisuals()
    {
        stormRoot = new GameObject("WaterUltimate_StormArena");
        stormRoot.transform.position = new Vector3(arenaCenter.x, arenaGroundY, arenaCenter.z);
        stormParticles.Clear();
        stormMaterials.Clear();

        Material cloudMat = CreateSoftParticleMaterial(Color.white);
        stormMaterials.Add(cloudMat);

        GameObject cloudObj = new GameObject("StormClouds_Main");
        cloudObj.transform.SetParent(stormRoot.transform, false);
        cloudObj.transform.localPosition = new Vector3(0f, cloudHeight, 0f);

        ParticleSystem cloudPs = cloudObj.AddComponent<ParticleSystem>();
        var cMain = cloudPs.main;
        cMain.simulationSpace = ParticleSystemSimulationSpace.World;
        cMain.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 10.5f);
        cMain.startSpeed = new ParticleSystem.MinMaxCurve(0.20f, 0.65f);
        cMain.startSize = new ParticleSystem.MinMaxCurve(7.5f, 13.0f);
        cMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        cMain.startColor = Color.white;
        cMain.maxParticles = 380;

        var cEm = cloudPs.emission;
        cEm.rateOverTime = 60f;
        cEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 185) });

        var cShape = cloudPs.shape;
        cShape.shapeType = ParticleSystemShapeType.Box;
        cShape.scale = new Vector3(arenaSize.x * 1.15f, 1.8f, arenaSize.y * 1.15f);

        var cColor = cloudPs.colorOverLifetime;
        cColor.enabled = true;
        Gradient upperGrey = new Gradient();
        upperGrey.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.58f, 0.62f, 0.68f), 0f),
                new GradientColorKey(new Color(0.45f, 0.49f, 0.55f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.92f, 0.14f),
                new GradientAlphaKey(0.88f, 0.82f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        cColor.color = upperGrey;

        ParticleSystemRenderer cRend = cloudObj.GetComponent<ParticleSystemRenderer>();
        cRend.renderMode = ParticleSystemRenderMode.Billboard;
        cRend.sharedMaterial = cloudMat;
        stormParticles.Add(cloudPs);

        GameObject bellyObj = new GameObject("StormClouds_Underbelly");
        bellyObj.transform.SetParent(stormRoot.transform, false);
        bellyObj.transform.localPosition = new Vector3(0f, cloudHeight - 1.1f, 0f);

        ParticleSystem bellyPs = bellyObj.AddComponent<ParticleSystem>();
        var bMain = bellyPs.main;
        bMain.simulationSpace = ParticleSystemSimulationSpace.World;
        bMain.startLifetime = new ParticleSystem.MinMaxCurve(6.0f, 9.5f);
        bMain.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.50f);
        bMain.startSize = new ParticleSystem.MinMaxCurve(6.5f, 11.0f);
        bMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        bMain.startColor = Color.white;
        bMain.maxParticles = 240;

        var bEm = bellyPs.emission;
        bEm.rateOverTime = 38f;
        bEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 115) });

        var bShape = bellyPs.shape;
        bShape.shapeType = ParticleSystemShapeType.Box;
        bShape.scale = new Vector3(arenaSize.x * 1.05f, 1.2f, arenaSize.y * 1.05f);

        var bColor = bellyPs.colorOverLifetime;
        bColor.enabled = true;
        Gradient lowerGrey = new Gradient();
        lowerGrey.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.42f, 0.46f, 0.52f), 0f),
                new GradientColorKey(new Color(0.32f, 0.36f, 0.42f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.88f, 0.14f),
                new GradientAlphaKey(0.84f, 0.82f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        bColor.color = lowerGrey;

        ParticleSystemRenderer bRend = bellyObj.GetComponent<ParticleSystemRenderer>();
        bRend.renderMode = ParticleSystemRenderMode.Billboard;
        bRend.sharedMaterial = cloudMat;
        stormParticles.Add(bellyPs);

        Material rainMat = CreateSoftParticleMaterial(new Color(0.82f, 0.92f, 1.0f, 0.52f));
        stormMaterials.Add(rainMat);

        CreateRainLayer("HeavyRain_Main", rainMat, arenaSize.x, arenaSize.y, 1100f, 1900, 19f, 25f, 0.032f, 0.055f, new Vector3(90f, 0f, 0f));
        CreateRainLayer("HeavyRain_Sheets", rainMat, arenaSize.x * 1.15f, arenaSize.y * 1.15f, 650f, 1100, 15f, 21f, 0.025f, 0.045f, new Vector3(94f, 0f, 4f));

        GameObject splashObj = new GameObject("RainGroundMist");
        splashObj.transform.SetParent(stormRoot.transform, false);
        splashObj.transform.localPosition = new Vector3(0f, 0.12f, 0f);

        ParticleSystem splashPs = splashObj.AddComponent<ParticleSystem>();
        var sMain = splashPs.main;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.50f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
        sMain.startColor = new Color(0.78f, 0.88f, 1.0f, 0.28f);
        sMain.maxParticles = 360;

        var sEm = splashPs.emission;
        sEm.rateOverTime = 260f;

        var sShape = splashPs.shape;
        sShape.shapeType = ParticleSystemShapeType.Box;
        sShape.scale = new Vector3(arenaSize.x * 0.95f, 0.1f, arenaSize.y * 0.95f);

        ParticleSystemRenderer sRend = splashObj.GetComponent<ParticleSystemRenderer>();
        sRend.renderMode = ParticleSystemRenderMode.Billboard;
        sRend.sharedMaterial = rainMat;
        stormParticles.Add(splashPs);
    }

    private void CreateRainLayer(
        string layerName,
        Material rainMat,
        float widthX,
        float depthZ,
        float rate,
        int maxCount,
        float minSpeed,
        float maxSpeed,
        float minSize,
        float maxSize,
        Vector3 boxRotation)
    {
        GameObject rainObj = new GameObject(layerName);
        rainObj.transform.SetParent(stormRoot.transform, false);
        rainObj.transform.localPosition = new Vector3(0f, cloudHeight - 0.8f, 0f);

        ParticleSystem rainPs = rainObj.AddComponent<ParticleSystem>();
        var rMain = rainPs.main;
        rMain.simulationSpace = ParticleSystemSimulationSpace.World;
        rMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.15f);
        rMain.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
        rMain.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
        rMain.startColor = Color.white;
        rMain.maxParticles = maxCount;

        var rEm = rainPs.emission;
        rEm.rateOverTime = rate;

        var rShape = rainPs.shape;
        rShape.shapeType = ParticleSystemShapeType.Box;
        rShape.scale = new Vector3(widthX, depthZ, 0.5f);
        rShape.rotation = boxRotation;

        ParticleSystemRenderer rRend = rainObj.GetComponent<ParticleSystemRenderer>();
        rRend.renderMode = ParticleSystemRenderMode.Stretch;
        rRend.velocityScale = 0.045f;
        rRend.lengthScale = 6.5f;
        rRend.sharedMaterial = rainMat;
        stormParticles.Add(rainPs);
    }

    private void CaptureOriginalLighting()
    {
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
        originalFogEnabled = RenderSettings.fog;
        originalFogColor = RenderSettings.fogColor;
        originalFogDensity = RenderSettings.fogDensity;
    }

    private IEnumerator FadeStormRoutine(bool darken, float duration)
    {
        RenderSettings.fog = true;
        Color stormLightCol = new Color(0.58f, 0.66f, 0.78f);
        Color stormFogCol = new Color(0.24f, 0.28f, 0.34f);
        float targetFogDensity = 0.015f;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            float smooth = t * t * (3f - 2f * t);
            float factor = darken ? smooth : (1f - smooth);

            if (mainDirectionalLight != null)
            {
                mainDirectionalLight.intensity = Mathf.Lerp(originalLightIntensity, originalLightIntensity * darkenedLightMultiplier, factor);
                mainDirectionalLight.color = Color.Lerp(originalLightColor, stormLightCol, factor);
            }

            RenderSettings.ambientIntensity = Mathf.Lerp(originalAmbientIntensity, originalAmbientIntensity * darkenedAmbientMultiplier, factor);
            RenderSettings.ambientLight = Color.Lerp(originalAmbientLight, new Color(0.26f, 0.30f, 0.36f), factor);
            RenderSettings.fogColor = Color.Lerp(originalFogColor, stormFogCol, factor);
            RenderSettings.fogDensity = Mathf.Lerp(originalFogEnabled ? originalFogDensity : 0f, targetFogDensity, factor);

            yield return null;
        }

        if (!darken)
        {
            RenderSettings.fog = originalFogEnabled;
            RenderSettings.fogColor = originalFogColor;
            RenderSettings.fogDensity = originalFogDensity;
        }
    }

    private IEnumerator EndUltimateRoutine()
    {
        if (isEndingUltimate)
        {
            yield break;
        }
        isEndingUltimate = true;

        leftState.isGrabbingCloud = false;
        rightState.isGrabbingCloud = false;
        hasSharedGroundTarget = false;

        if (leftState.activeBeam != null)
        {
            leftState.activeBeam.StopAndDissolve();
            leftState.activeBeam = null;
        }
        if (rightState.activeBeam != null)
        {
            rightState.activeBeam.StopAndDissolve();
            rightState.activeBeam = null;
        }

        for (int i = 0; i < stormParticles.Count; i++)
        {
            if (stormParticles[i] != null)
            {
                var em = stormParticles[i].emission;
                em.enabled = false;
            }
        }

        yield return StartCoroutine(FadeStormRoutine(false, stormFadeOutDuration));

        if (stormRoot != null)
        {
            Destroy(stormRoot, 2.5f);
            stormRoot = null;
        }

        isRunning = false;
        isEndingUltimate = false;
        UltimateState.EndUltimate(ElementType.Water);
    }

    private void ForceRestoreImmediate()
    {
        if (mainDirectionalLight != null)
        {
            mainDirectionalLight.intensity = originalLightIntensity;
            mainDirectionalLight.color = originalLightColor;
        }
        RenderSettings.ambientIntensity = originalAmbientIntensity;
        RenderSettings.ambientLight = originalAmbientLight;
        RenderSettings.fog = originalFogEnabled;
        RenderSettings.fogColor = originalFogColor;
        RenderSettings.fogDensity = originalFogDensity;

        if (stormRoot != null)
        {
            Destroy(stormRoot);
        }

        isRunning = false;
        isEndingUltimate = false;
        hasSharedGroundTarget = false;
        UltimateState.EndUltimate(ElementType.Water);
    }

    private void SpawnHandWaterExplosion(Vector3 pos)
    {
        GameObject burstObj = new GameObject("VFX_WaterUltHandExplosion");
        burstObj.transform.position = pos;

        ParticleSystem ps = burstObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 0.8f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
        main.gravityModifier = 0.35f;
        main.startColor = new Color(0.45f, 0.85f, 1.0f, 0.90f);

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 65) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.14f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.05f));

        ParticleSystemRenderer psr = burstObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetWaterBurstMaterial();

        ps.Play();
        Destroy(burstObj, 1.4f);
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

    private static Material GetWaterBurstMaterial()
    {
        if (cachedWaterBurstMat != null)
        {
            return cachedWaterBurstMat;
        }
        cachedWaterBurstMat = CreateSoftParticleMaterial(new Color(0.55f, 0.88f, 1.0f, 0.90f));
        return cachedWaterBurstMat;
    }

    private static Material CreateSoftParticleMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        Material mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;

        Texture2D tex = GetSoftCloudTexture();
        mat.SetTexture("_BaseMap", tex);
        mat.mainTexture = tex;
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        return mat;
    }

    private static Texture2D GetSoftCloudTexture()
    {
        if (cachedSoftCloudTex != null)
        {
            return cachedSoftCloudTex;
        }

        int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half + 0.5f) / half;
                float dy = (y - half + 0.5f) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float edge = Mathf.Clamp01(1f - dist);
                float alpha = edge * edge * (3f - 2f * edge);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        cachedSoftCloudTex = tex;
        return cachedSoftCloudTex;
    }
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class FireUltimateController : MonoBehaviour
{
    [Header("Player & Hand References")]
    public FireHandBender leftFireHand;
    public FireHandBender rightFireHand;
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

    [Header("Fire Clouds, Ground Lava Ripples & Red Atmosphere")]
    public float cloudHeight = 15f;
    public float minArenaSize = 18f;
    public float maxArenaSize = 48f;
    public int lavaRippleCount = 8;
    public float lavaRippleWidth = 2.15f;
    public float lavaRippleShootDuration = 0.85f;
    public float skyFlameRiseDuration = 0.72f;
    public float stormFadeInDuration = 1.1f;
    public float stormFadeOutDuration = 1.4f;
    public float attackDuration = 7f;
    public float idleSafetyTimeout = 20f;
    public float darkenedLightMultiplier = 0.34f;
    public float darkenedAmbientMultiplier = 0.44f;

    [Header("Thunder Cone Settings")]
    public float thunderCloudConeRadius = 2.65f;
    public float thunderGroundConeRadius = 1.10f;
    public float thunderDamagePerSecond = 52f;

    private class HandAttackState
    {
        public OVRInput.Controller controller;
        public Transform handTransform;
        public bool isGrabbingCloud;
        public float grabStartY;
        public Vector3 grabbedCloudPoint;
        public FireUltimateThunderBeam activeBeam;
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
    private readonly List<Material> lavaRippleMaterials = new List<Material>();

    private Light mainDirectionalLight;
    private float originalLightIntensity;
    private Color originalLightColor;
    private float originalAmbientIntensity;
    private Color originalAmbientLight;
    private bool originalFogEnabled;
    private Color originalFogColor;
    private float originalFogDensity;

    private static Texture2D cachedSoftCloudTex;
    private static Mesh cachedStripMesh;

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
            handTransform = leftFireHand != null ? leftFireHand.transform : null
        };
        rightState = new HandAttackState
        {
            controller = OVRInput.Controller.RTouch,
            handTransform = rightFireHand != null ? rightFireHand.transform : null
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
        if (leftFireHand == null || rightFireHand == null)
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
        bool bothFullOrbs = leftFireHand.HasFullSizeOrb && rightFireHand.HasFullSizeOrb;

        if (bothTriggersPressed && bothFullOrbs)
        {
            leftTriggerTimer = -1f;
            rightTriggerTimer = -1f;
            StartUltimate();
        }
    }

    private void StartUltimate()
    {
        if (!UltimateState.TryBeginUltimate(ElementType.Fire))
        {
            return;
        }

        isRunning = true;
        isEndingUltimate = false;
        countdownStarted = false;
        hasSharedGroundTarget = false;
        attackCountdownTimer = attackDuration;
        stormElapsedTimer = 0f;

        Vector3 leftBurstPos = leftFireHand.ConsumeOrbForUltimate();
        Vector3 rightBurstPos = rightFireHand.ConsumeOrbForUltimate();

        DetectArenaBounds();
        CaptureOriginalLighting();

        stormRoot = new GameObject("FireUltimate_StormArena");
        stormRoot.transform.position = new Vector3(arenaCenter.x, arenaGroundY, arenaCenter.z);
        stormParticles.Clear();
        stormMaterials.Clear();
        lavaRippleMaterials.Clear();

        SpawnHandFirePop(leftBurstPos);
        SpawnHandFirePop(rightBurstPos);
        SpawnForwardSkyFlame(leftBurstPos);
        SpawnForwardSkyFlame(rightBurstPos);
        StartCoroutine(TriggerDualHaptics(0.95f, 0.88f, 0.35f));

        SpawnGroundLavaRipples();
        StartCoroutine(OpenFireStormSequence());
    }

    private IEnumerator OpenFireStormSequence()
    {
        StartCoroutine(FadeRedAtmosphereRoutine(true, stormFadeInDuration));
        yield return new WaitForSeconds(skyFlameRiseDuration * 0.55f);
        if (isRunning && !isEndingUltimate)
        {
            SpawnFireStormClouds();
        }
    }

    private void SpawnGroundLavaRipples()
    {
        Vector3 playerFloorPos = headTransform != null
            ? new Vector3(headTransform.position.x, arenaGroundY + 0.02f, headTransform.position.z)
            : new Vector3(arenaCenter.x, arenaGroundY + 0.02f, arenaCenter.z);

        Mesh stripMesh = GetSubdividedGroundStripMesh();
        Shader rippleShader = Shader.Find("Gio/FireUltLavaRipple");
        int count = Mathf.Max(4, lavaRippleCount);

        for (int i = 0; i < count; i++)
        {
            float baseAngle = ((float)i / count) * 360f + Random.Range(-14f, 14f);
            Vector3 dir = Quaternion.Euler(0f, baseAngle, 0f) * Vector3.forward;
            float distToEdge = GetDistanceToArenaEdge(playerFloorPos, dir);
            float rippleLength = Mathf.Clamp(distToEdge * Random.Range(0.75f, 0.96f), 5.0f, maxArenaSize * 0.65f);

            GameObject rippleObj = new GameObject("LavaGroundRipple_" + i);
            rippleObj.transform.SetParent(stormRoot.transform, true);
            rippleObj.transform.position = playerFloorPos;
            rippleObj.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            rippleObj.transform.localScale = new Vector3(lavaRippleWidth * Random.Range(0.85f, 1.20f), 1f, rippleLength);

            MeshFilter mf = rippleObj.AddComponent<MeshFilter>();
            mf.sharedMesh = stripMesh;

            MeshRenderer mr = rippleObj.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Material mat;
            if (rippleShader != null)
            {
                mat = new Material(rippleShader);
                mat.SetFloat("_Growth", 0f);
                mat.SetFloat("_FadeOut", 0f);
                mat.SetFloat("_CrackSeed", i * 7.31f + Random.Range(0f, 3.5f));
            }
            else
            {
                mat = CreateSoftParticleMaterial(new Color(1.0f, 0.35f, 0.04f, 0.85f), false);
            }

            mr.material = mat;
            lavaRippleMaterials.Add(mat);
        }

        StartCoroutine(AnimateLavaRipplesGrowth());
    }

    private IEnumerator AnimateLavaRipplesGrowth()
    {
        float elapsed = 0f;
        while (elapsed < lavaRippleShootDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, lavaRippleShootDuration));
            float eased = 1f - Mathf.Pow(1f - t, 2.5f);

            for (int i = 0; i < lavaRippleMaterials.Count; i++)
            {
                if (lavaRippleMaterials[i] != null && lavaRippleMaterials[i].HasProperty("_Growth"))
                {
                    lavaRippleMaterials[i].SetFloat("_Growth", eased);
                }
            }
            yield return null;
        }
    }

    private void SpawnForwardSkyFlame(Vector3 startPos)
    {
        // Shoot flames forward and upward into the sky along your look direction
        Vector3 forwardUpDir = (GetFlatLookForward() * 0.95f + Vector3.up * 1.05f).normalized;

        GameObject flameObj = new GameObject("VFX_ForwardSkyFlame");
        flameObj.transform.position = startPos;
        flameObj.transform.rotation = Quaternion.LookRotation(forwardUpDir, Vector3.up);

        ParticleSystem ps = flameObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = skyFlameRiseDuration;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 0.95f);

        float verticalDist = Mathf.Max(4f, (arenaGroundY + cloudHeight) - startPos.y);
        float diagonalDist = verticalDist / Mathf.Max(0.35f, forwardUpDir.y);
        float launchSpeed = Mathf.Max(18f, diagonalDist / Mathf.Max(0.30f, skyFlameRiseDuration));
        main.startSpeed = new ParticleSystem.MinMaxCurve(launchSpeed * 0.85f, launchSpeed * 1.15f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.30f, 0.72f);
        main.startColor = Color.white;

        var em = ps.emission;
        em.rateOverTime = 155f;

        // Cone emits along local +Z, which now points forward-upward into the sky
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.16f;
        shape.rotation = Vector3.zero;

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1.0f, 0.92f, 0.45f), 0f),
                new GradientColorKey(new Color(1.0f, 0.36f, 0.04f), 0.45f),
                new GradientColorKey(new Color(0.55f, 0.05f, 0.02f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.85f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = grad;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 2.35f));

        ParticleSystemRenderer psr = flameObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = CreateSoftParticleMaterial(Color.white, true);

        ps.Play();
        Destroy(flameObj, skyFlameRiseDuration + 1.3f);
    }

    private void SpawnFireStormClouds()
    {
        Material cloudMat = CreateSoftParticleMaterial(Color.white, false);
        stormMaterials.Add(cloudMat);

        GameObject cloudObj = new GameObject("FireClouds_MainRed");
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
        Gradient darkRedGrad = new Gradient();
        darkRedGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.46f, 0.07f, 0.05f), 0f),
                new GradientColorKey(new Color(0.28f, 0.04f, 0.03f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.94f, 0.14f),
                new GradientAlphaKey(0.90f, 0.82f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        cColor.color = darkRedGrad;

        ParticleSystemRenderer cRend = cloudObj.GetComponent<ParticleSystemRenderer>();
        cRend.renderMode = ParticleSystemRenderMode.Billboard;
        cRend.sharedMaterial = cloudMat;
        stormParticles.Add(cloudPs);

        GameObject bellyObj = new GameObject("FireClouds_BlackUnderbelly");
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
        Gradient blackSmokeGrad = new Gradient();
        blackSmokeGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.10f, 0.04f, 0.04f), 0f),
                new GradientColorKey(new Color(0.05f, 0.04f, 0.04f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.90f, 0.14f),
                new GradientAlphaKey(0.86f, 0.82f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        bColor.color = blackSmokeGrad;

        ParticleSystemRenderer bRend = bellyObj.GetComponent<ParticleSystemRenderer>();
        bRend.renderMode = ParticleSystemRenderMode.Billboard;
        bRend.sharedMaterial = cloudMat;
        stormParticles.Add(bellyPs);

        Material emberMat = CreateSoftParticleMaterial(new Color(1.0f, 0.45f, 0.08f, 0.90f), true);
        stormMaterials.Add(emberMat);

        GameObject emberObj = new GameObject("FallingFireEmbers");
        emberObj.transform.SetParent(stormRoot.transform, false);
        emberObj.transform.localPosition = new Vector3(0f, cloudHeight - 1.2f, 0f);

        ParticleSystem emberPs = emberObj.AddComponent<ParticleSystem>();
        var eMain = emberPs.main;
        eMain.simulationSpace = ParticleSystemSimulationSpace.World;
        eMain.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.8f);
        eMain.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 6.0f);
        eMain.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
        eMain.startColor = Color.white;
        eMain.maxParticles = 450;

        var eEm = emberPs.emission;
        eEm.rateOverTime = 140f;

        var eShape = emberPs.shape;
        eShape.shapeType = ParticleSystemShapeType.Box;
        eShape.scale = new Vector3(arenaSize.x, arenaSize.y, 0.5f);
        eShape.rotation = new Vector3(90f, 0f, 0f);

        var eNoise = emberPs.noise;
        eNoise.enabled = true;
        eNoise.strength = 0.9f;
        eNoise.frequency = 0.8f;

        ParticleSystemRenderer eRend = emberObj.GetComponent<ParticleSystemRenderer>();
        eRend.renderMode = ParticleSystemRenderMode.Billboard;
        eRend.sharedMaterial = emberMat;
        stormParticles.Add(emberPs);
    }

    private Vector3 GetFlatLookForward()
    {
        Vector3 flatForward = headTransform != null ? headTransform.forward : Vector3.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        return flatForward.normalized;
    }

    private Vector3 ComputeCloudGrabPoint(Transform hand)
    {
        float cloudY = arenaGroundY + cloudHeight;
        Vector3 aimDir = hand.forward;

        if (aimDir.y < 0.08f)
        {
            Vector3 headToHand = hand.position - headTransform.position;
            if (headToHand.sqrMagnitude < 0.001f) headToHand = Vector3.up;
            aimDir = (headToHand.normalized + Vector3.up * 0.25f).normalized;
        }

        float rayDist = Mathf.Clamp((cloudY - hand.position.y) / Mathf.Max(0.08f, aimDir.y), 0f, maxCloudGrabDistance);
        Vector3 cloudHit = hand.position + (aimDir * rayDist);
        cloudHit.y = cloudY;
        cloudHit.x = Mathf.Clamp(cloudHit.x, arenaCenter.x - (arenaSize.x * 0.52f), arenaCenter.x + (arenaSize.x * 0.52f));
        cloudHit.z = Mathf.Clamp(cloudHit.z, arenaCenter.z - (arenaSize.y * 0.52f), arenaCenter.z + (arenaSize.y * 0.52f));
        return cloudHit;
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

    private void UpdateHandGrabAndRelease(HandAttackState state)
    {
        if (state.handTransform == null || headTransform == null)
        {
            return;
        }

        bool gripDown = OVRInput.GetDown(cloudGrabButton, state.controller);
        bool gripHeld = OVRInput.Get(cloudGrabButton, state.controller);
        bool gripUp = OVRInput.GetUp(cloudGrabButton, state.controller);

        if (!state.isGrabbingCloud && state.activeBeam == null && gripDown)
        {
            if (state.handTransform.position.y >= headTransform.position.y + reachUpHeightOffset)
            {
                state.isGrabbingCloud = true;
                state.grabStartY = state.handTransform.position.y;
                state.grabbedCloudPoint = ComputeCloudGrabPoint(state.handTransform);
                StartCoroutine(TriggerHaptic(state.controller, 0.45f, 0.35f, 0.08f));
            }
        }

        if (state.isGrabbingCloud && state.activeBeam == null && gripHeld)
        {
            float pulledDown = state.grabStartY - state.handTransform.position.y;
            if (pulledDown >= pullDownDistance)
            {
                BeginFireToThunderAttack(state);
            }
        }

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

        if (leftActive) leftState.activeBeam.UpdateGroundTarget(currentSharedGroundTarget, beamSteerFollowSpeed);
        if (rightActive) rightState.activeBeam.UpdateGroundTarget(currentSharedGroundTarget, beamSteerFollowSpeed);
    }

    private void BeginFireToThunderAttack(HandAttackState state)
    {
        if (!countdownStarted)
        {
            countdownStarted = true;
            attackCountdownTimer = attackDuration;
        }

        Vector3 fixedCloudAnchor = state.grabbedCloudPoint;
        Vector3 startGround = hasSharedGroundTarget
            ? currentSharedGroundTarget
            : ComputeJoystickGroundTarget(state.handTransform.position);

        currentSharedGroundTarget = startGround;
        hasSharedGroundTarget = true;

        GameObject beamObj = new GameObject("FireUltimateThunderBeam_" + state.controller);
        FireUltimateThunderBeam beam = beamObj.AddComponent<FireUltimateThunderBeam>();
        beam.Initialize(
            playerRoot,
            fixedCloudAnchor,
            startGround,
            thunderCloudConeRadius,
            thunderGroundConeRadius,
            thunderDamagePerSecond
        );
        SpellNet.TrackZone(() => beam.GroundTarget, () => beam != null, ElementType.Fire, thunderGroundConeRadius + 0.45f);

        state.activeBeam = beam;
        StartCoroutine(TriggerHaptic(state.controller, 0.90f, 0.80f, 0.18f));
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

        if (!foundTarget) return desiredGroundPoint;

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
            arenaSize = new Vector2(Mathf.Clamp(b.size.x, minArenaSize, maxArenaSize), Mathf.Clamp(b.size.z, minArenaSize, maxArenaSize));
        }
        else
        {
            arenaGroundY = playerRoot != null ? playerRoot.transform.position.y : 0f;
            arenaCenter = new Vector3(refPos.x, arenaGroundY, refPos.z);
            arenaSize = new Vector2(26f, 26f);
        }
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

    private IEnumerator FadeRedAtmosphereRoutine(bool darken, float duration)
    {
        RenderSettings.fog = true;
        Color fireLightCol = new Color(0.86f, 0.24f, 0.16f);
        Color fireAmbientCol = new Color(0.32f, 0.08f, 0.06f);
        Color fireFogCol = new Color(0.24f, 0.06f, 0.05f);
        float targetFogDensity = 0.016f;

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
                mainDirectionalLight.color = Color.Lerp(originalLightColor, fireLightCol, factor);
            }

            RenderSettings.ambientIntensity = Mathf.Lerp(originalAmbientIntensity, originalAmbientIntensity * darkenedAmbientMultiplier, factor);
            RenderSettings.ambientLight = Color.Lerp(originalAmbientLight, fireAmbientCol, factor);
            RenderSettings.fogColor = Color.Lerp(originalFogColor, fireFogCol, factor);
            RenderSettings.fogDensity = Mathf.Lerp(originalFogEnabled ? originalFogDensity : 0f, targetFogDensity, factor);

            if (!darken)
            {
                for (int i = 0; i < lavaRippleMaterials.Count; i++)
                {
                    if (lavaRippleMaterials[i] != null && lavaRippleMaterials[i].HasProperty("_FadeOut"))
                    {
                        lavaRippleMaterials[i].SetFloat("_FadeOut", smooth);
                    }
                }
            }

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
        if (isEndingUltimate) yield break;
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

        yield return StartCoroutine(FadeRedAtmosphereRoutine(false, stormFadeOutDuration));

        if (stormRoot != null)
        {
            Destroy(stormRoot, 2.0f);
            stormRoot = null;
        }

        isRunning = false;
        isEndingUltimate = false;
        UltimateState.EndUltimate(ElementType.Fire);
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

        if (stormRoot != null) Destroy(stormRoot);
        isRunning = false;
        isEndingUltimate = false;
        hasSharedGroundTarget = false;
        UltimateState.EndUltimate(ElementType.Fire);
    }

    private void SpawnHandFirePop(Vector3 pos)
    {
        GameObject popObj = new GameObject("VFX_FireUltHandPop");
        popObj.transform.position = pos;

        ParticleSystem ps = popObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 0.7f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.8f, 8.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.30f);
        main.gravityModifier = -0.35f;
        main.startColor = new Color(1.0f, 0.55f, 0.08f, 0.95f);

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 70) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.14f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.05f));

        ParticleSystemRenderer psr = popObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = CreateSoftParticleMaterial(Color.white, true);

        ps.Play();
        Destroy(popObj, 1.2f);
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

    private static Mesh GetSubdividedGroundStripMesh()
    {
        if (cachedStripMesh != null) return cachedStripMesh;

        int cols = 14;
        int rows = 36;
        int vertCount = (cols + 1) * (rows + 1);
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[cols * rows * 6];

        int v = 0;
        for (int r = 0; r <= rows; r++)
        {
            float tz = (float)r / rows;
            for (int c = 0; c <= cols; c++)
            {
                float tx = (float)c / cols;
                verts[v] = new Vector3(tx - 0.5f, 0f, tz);
                uvs[v] = new Vector2(tx, tz);
                v++;
            }
        }

        int t = 0;
        int stride = cols + 1;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int bl = r * stride + c;
                int br = bl + 1;
                int tl = bl + stride;
                int tr = tl + 1;

                tris[t++] = bl;
                tris[t++] = tl;
                tris[t++] = br;

                tris[t++] = tl;
                tris[t++] = tr;
                tris[t++] = br;
            }
        }

        Mesh mesh = new Mesh { name = "FireUltLavaStrip3D" };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        cachedStripMesh = mesh;
        return cachedStripMesh;
    }

    private static Material CreateSoftParticleMaterial(Color color, bool additive)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", additive ? 1f : 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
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
        if (cachedSoftCloudTex != null) return cachedSoftCloudTex;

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
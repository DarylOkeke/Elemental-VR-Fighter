using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class EarthUltimateController : MonoBehaviour
{
    [Header("Player & Hand References")]
    public EarthHandBender leftEarthHand;
    public EarthHandBender rightEarthHand;
    public Transform headTransform;
    public GameObject playerRoot;
    public Collider arenaGroundOverride;

    [Header("Activation Input")]
    public OVRInput.Button ultimateTrigger = OVRInput.Button.PrimaryIndexTrigger;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;
    public float dualTriggerWindow = 0.25f;

    [Header("Full-Arena U-Wall Dimensions")]
    public float behindPlayerOffset = 3.8f;
    public float minPlayerClearance = 2.4f;
    [Range(0.35f, 1.0f)]
    public float wallWidthArenaFraction = 0.72f;
    public float wallThickness = 1.05f;
    public float initialDirtRidgeHeight = 1.0f;
    public float maxWallHeight = 13.0f;
    public int segmentsPerSide = 16;
    public int rocksPerColumn = 7;
    public float rippleDuration = 1.05f;
    public float hardenDuration = 0.45f;

    [Header("Wall Raise & Rock Grab Steering")]
    public float raiseDragDistance = 0.52f;
    public float minRaiseConfirmDelta = 0.08f;
    public float wallRiseFollowSpeed = 10f;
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

    [Header("Rock Beam & Timing")]
    public Material customEarthWallMaterial;
    public Material customRockBeamMaterial;
    public float wallBeamStartRadius = 1.15f;
    public float beamImpactRadius = 0.95f;
    public float rockDamagePerSecond = 48f;
    public float attackDuration = 7f;
    public float idleSafetyTimeout = 22f;
    public float crumbleDuration = 1.0f;

    private enum UltPhase
    {
        Idle,
        RipplingU,
        Hardening,
        ReadyToRaise,
        RaisingWall,
        BarrageActive,
        Ending
    }

    private class WallRockChunk
    {
        public Transform chunkTransform;
        public Vector3 localOffsetXZ;
        public Vector3 baseScale;
        public float tierNorm;
        public float breakThreshold;
        public float localWear;
        public bool isBroken;
        public Vector3 fallVelocity;
        public Vector3 tumbleAxis;
        public float tumbleSpeed;
        public float brokenAge;
    }

    private class WallSegment
    {
        public Transform segTransform;
        public Transform coreTransform;
        public BoxCollider segCollider;
        public Vector3 basePos;
        public float width;
        public float depth;
        public float heightVariance;
        public float orderNorm;
        public bool isRightSide;
        public bool surfaced;
        public readonly List<WallRockChunk> chunks = new List<WallRockChunk>();
    }

    private class HandAttackState
    {
        public OVRInput.Controller controller;
        public Transform handTransform;
        public EarthUltimateRockBeam activeBeam;
    }

    private UltPhase currentPhase = UltPhase.Idle;
    private HandAttackState leftState;
    private HandAttackState rightState;

    private float leftTriggerTimer = -1f;
    private float rightTriggerTimer = -1f;

    private bool countdownStarted = false;
    private float attackCountdownTimer = 0f;
    private float phaseIdleTimer = 0f;
    private float lastBreakDustTime = -1f;

    private bool hasSharedTarget = false;
    private Vector3 currentSharedTarget;

    private Vector3 arenaCenter;
    private Vector2 arenaSize;
    private float arenaGroundY;
    private Vector3 uOriginOnGround;
    private Vector3 uForward;
    private Vector3 uRight;
    private float activeLeftWidth;
    private float activeRightWidth;
    private float activeForwardLength;

    private GameObject wallRoot;
    private Material wallMatInstance;
    private readonly List<WallSegment> wallSegments = new List<WallSegment>();
    private readonly List<WallRockChunk> fallingChunks = new List<WallRockChunk>();

    private float currentWallHeight = 0f;
    private float targetWallHeight = 0f;
    private float raiseStartHandY = 0f;
    private float heightAtRaiseStart = 0f;
    private float peakRaiseDelta = 0f;
    private bool raiseLeftHeld = false;
    private bool raiseRightHeld = false;

    private static Mesh cachedInnerCoreMesh;
    private static Texture2D cachedDustTex;
    private static Material cachedDustMat;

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
            handTransform = leftEarthHand != null ? leftEarthHand.transform : null
        };
        rightState = new HandAttackState
        {
            controller = OVRInput.Controller.RTouch,
            handTransform = rightEarthHand != null ? rightEarthHand.transform : null
        };
    }

    private void OnDisable()
    {
        if (currentPhase != UltPhase.Idle)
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

        if (currentPhase == UltPhase.Idle)
        {
            if (!UltimateState.IsAnyUltimateActive)
            {
                CheckUltimateActivation();
            }
            return;
        }

        UpdateFallingChunks();

        if (currentPhase == UltPhase.Ending)
        {
            return;
        }

        phaseIdleTimer += Time.deltaTime;

        if (currentPhase == UltPhase.ReadyToRaise || currentPhase == UltPhase.RaisingWall)
        {
            UpdateWallRaiseInput();
            if (phaseIdleTimer >= idleSafetyTimeout)
            {
                StartCoroutine(EndUltimateRoutine());
            }
            return;
        }

        if (currentPhase == UltPhase.BarrageActive)
        {
            UpdateHandRockGrab(leftState);
            UpdateHandRockGrab(rightState);
            UpdateSharedRockSteering();

            if (countdownStarted)
            {
                attackCountdownTimer -= Time.deltaTime;
                UpdateWallDestruction();

                if (attackCountdownTimer <= 0f)
                {
                    StartCoroutine(EndUltimateRoutine());
                }
            }
            else if (phaseIdleTimer >= idleSafetyTimeout)
            {
                StartCoroutine(EndUltimateRoutine());
            }
        }
    }

    private void CheckUltimateActivation()
    {
        if (leftEarthHand == null || rightEarthHand == null)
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
        bool bothFullOrbs = leftEarthHand.HasFullSizeOrb && rightEarthHand.HasFullSizeOrb;

        if (bothTriggersPressed && bothFullOrbs)
        {
            leftTriggerTimer = -1f;
            rightTriggerTimer = -1f;
            StartUltimate();
        }
    }

    private void StartUltimate()
    {
        if (!UltimateState.TryBeginUltimate(ElementType.Earth))
        {
            return;
        }

        currentPhase = UltPhase.RipplingU;
        countdownStarted = false;
        hasSharedTarget = false;
        attackCountdownTimer = attackDuration;
        phaseIdleTimer = 0f;

        Vector3 leftBurstPos = leftEarthHand.ConsumeOrbForUltimate();
        Vector3 rightBurstPos = rightEarthHand.ConsumeOrbForUltimate();

        SpawnEarthBurst(leftBurstPos, 0.16f, 45, 5.5f);
        SpawnEarthBurst(rightBurstPos, 0.16f, 45, 5.5f);
        StartCoroutine(TriggerDualHaptics(0.95f, 0.85f, 0.32f));

        DetectArenaBounds();
        BuildFullArenaUWall();
        StartCoroutine(RippleAndHardenRoutine());
    }

    private void BuildFullArenaUWall()
    {
        uForward = GetFlatLookForward();
        uRight = Vector3.Cross(Vector3.up, uForward).normalized;
        uOriginOnGround = new Vector3(headTransform.position.x, arenaGroundY, headTransform.position.z);

        float margin = wallThickness * 0.5f;
        float leftEdgeDist = Mathf.Max(3.5f, GetDistanceToArenaEdge(uOriginOnGround, -uRight) - margin);
        float rightEdgeDist = Mathf.Max(3.5f, GetDistanceToArenaEdge(uOriginOnGround, uRight) - margin);
        activeLeftWidth = Mathf.Max(3.2f, leftEdgeDist * wallWidthArenaFraction);
        activeRightWidth = Mathf.Max(3.2f, rightEdgeDist * wallWidthArenaFraction);
        activeForwardLength = Mathf.Max(8.0f, GetDistanceToArenaEdge(uOriginOnGround, uForward) - margin);

        float maxBehind = GetDistanceToArenaEdge(uOriginOnGround, -uForward) - margin;
        float actualBehind = Mathf.Max(minPlayerClearance, Mathf.Min(behindPlayerOffset, Mathf.Max(minPlayerClearance, maxBehind)));

        wallRoot = new GameObject("EarthUltimate_UWall");
        wallRoot.transform.position = uOriginOnGround;
        wallSegments.Clear();
        fallingChunks.Clear();

        wallMatInstance = CreateWallMaterial();
        Mesh[] rockMeshes = EarthUltimateRockBeam.GetFullerRockMeshes();
        Mesh coreMesh = GetInnerCoreMesh();

        int curveCount = Mathf.Max(5, segmentsPerSide / 3);
        int straightCount = Mathf.Max(7, segmentsPerSide - curveCount);
        int totalPerSide = curveCount + straightCount;
        int tiers = Mathf.Max(5, rocksPerColumn);

        for (int side = -1; side <= 1; side += 2)
        {
            bool isRight = side > 0;
            float sideWidth = isRight ? activeRightWidth : activeLeftWidth;
            Vector3 prevPoint = uOriginOnGround - (uForward * actualBehind);

            for (int i = 0; i < totalPerSide; i++)
            {
                Vector3 localOffset;
                if (i < curveCount)
                {
                    float t = (float)(i + 1) / curveCount;
                    float ang = t * (Mathf.PI * 0.5f);
                    float x = Mathf.Sin(ang) * sideWidth * side;
                    float z = -Mathf.Cos(ang) * actualBehind;
                    localOffset = (uRight * x) + (uForward * z);
                }
                else
                {
                    float t = (float)(i - curveCount + 1) / straightCount;
                    float x = sideWidth * side;
                    float z = t * activeForwardLength;
                    localOffset = (uRight * x) + (uForward * z);
                }

                Vector3 worldPoint = uOriginOnGround + localOffset;
                Vector3 tangent = worldPoint - prevPoint;
                tangent.y = 0f;
                float segLen = Mathf.Max(1.0f, tangent.magnitude);
                if (tangent.sqrMagnitude < 0.001f)
                {
                    tangent = uForward;
                }
                tangent.Normalize();

                Vector3 segCenter = (prevPoint + worldPoint) * 0.5f;
                segCenter.y = arenaGroundY;

                Vector3 fromPlayer = segCenter - uOriginOnGround;
                fromPlayer.y = 0f;
                if (fromPlayer.magnitude < minPlayerClearance)
                {
                    Vector3 pushDir = fromPlayer.sqrMagnitude > 0.001f ? fromPlayer.normalized : -uForward;
                    segCenter = uOriginOnGround + (pushDir * minPlayerClearance);
                    segCenter.y = arenaGroundY;
                }

                GameObject segObj = new GameObject((isRight ? "UWall_R_" : "UWall_L_") + i);
                segObj.transform.SetParent(wallRoot.transform, false);
                segObj.transform.position = segCenter;
                segObj.transform.rotation = Quaternion.LookRotation(tangent, Vector3.up);

                float colW = wallThickness * Random.Range(0.90f, 1.08f);
                float colD = segLen * 1.18f;

                BoxCollider col = segObj.AddComponent<BoxCollider>();
                col.size = new Vector3(colW, 1.0f, colD);
                col.center = new Vector3(0f, 0.5f, 0f);
                col.enabled = false;

                // Solid recessed earthen core inside the boulders eliminates all see-through gaps
                GameObject coreObj = new GameObject("InnerEarthCore");
                coreObj.transform.SetParent(segObj.transform, false);
                coreObj.transform.localPosition = Vector3.zero;
                coreObj.transform.localRotation = Quaternion.identity;
                coreObj.transform.localScale = new Vector3(colW * 0.68f, 0.01f, colD * 1.08f);

                MeshFilter coreMf = coreObj.AddComponent<MeshFilter>();
                coreMf.sharedMesh = coreMesh;

                MeshRenderer coreMr = coreObj.AddComponent<MeshRenderer>();
                coreMr.sharedMaterial = wallMatInstance;

                WallSegment seg = new WallSegment
                {
                    segTransform = segObj.transform,
                    coreTransform = coreObj.transform,
                    segCollider = col,
                    basePos = segCenter,
                    width = colW,
                    depth = colD,
                    heightVariance = Random.Range(0.90f, 1.10f),
                    orderNorm = (float)i / Mathf.Max(1, totalPerSide - 1),
                    isRightSide = isRight,
                    surfaced = false
                };

                // Tightly interlocked outer boulders of varying shapes and sizes
                for (int r = 0; r < tiers; r++)
                {
                    float tierNorm = (r + 0.45f) / tiers;
                    GameObject chunkObj = new GameObject("RockChunk_" + r);
                    chunkObj.transform.SetParent(segObj.transform, false);

                    MeshFilter mf = chunkObj.AddComponent<MeshFilter>();
                    mf.sharedMesh = rockMeshes[(i * 3 + r + (isRight ? 1 : 0)) % rockMeshes.Length];

                    MeshRenderer mr = chunkObj.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = wallMatInstance;

                    float taper = Mathf.Lerp(1.10f, 0.84f, tierNorm);
                    Vector3 rockScale = new Vector3(
                        colW * taper * Random.Range(1.05f, 1.32f),
                        (maxWallHeight / tiers) * Random.Range(1.45f, 1.85f),
                        colD * taper * Random.Range(1.22f, 1.48f)
                    );

                    Vector3 jitterXZ = new Vector3(
                        Random.Range(-colW * 0.14f, colW * 0.14f),
                        0f,
                        Random.Range(-colD * 0.10f, colD * 0.10f)
                    );

                    chunkObj.transform.localPosition = jitterXZ;
                    chunkObj.transform.localRotation = Quaternion.Euler(
                        Random.Range(-14f, 14f),
                        Random.Range(0f, 360f),
                        Random.Range(-14f, 14f)
                    );
                    chunkObj.transform.localScale = Vector3.zero;

                    float breakAt = Mathf.Clamp((1f - tierNorm) * 0.72f + Random.Range(0.06f, 0.26f), 0.08f, 0.96f);

                    seg.chunks.Add(new WallRockChunk
                    {
                        chunkTransform = chunkObj.transform,
                        localOffsetXZ = jitterXZ,
                        baseScale = rockScale,
                        tierNorm = tierNorm,
                        breakThreshold = breakAt,
                        localWear = 0f,
                        isBroken = false,
                        tumbleAxis = Random.onUnitSphere,
                        tumbleSpeed = Random.Range(90f, 240f)
                    });
                }

                segObj.SetActive(false);
                wallSegments.Add(seg);
                prevPoint = worldPoint;
            }
        }
    }

    private void ApplySegmentHeight(WallSegment seg, float wallH)
    {
        float segH = Mathf.Max(0.15f, wallH * seg.heightVariance);
        float heightFrac = Mathf.Clamp01(segH / Mathf.Max(1f, maxWallHeight));

        if (seg.segCollider != null)
        {
            seg.segCollider.size = new Vector3(seg.width, segH, seg.depth);
            seg.segCollider.center = new Vector3(0f, segH * 0.5f, 0f);
        }

        if (seg.coreTransform != null)
        {
            seg.coreTransform.localScale = new Vector3(seg.width * 0.68f, segH * 0.93f, seg.depth * 1.08f);
        }

        for (int c = 0; c < seg.chunks.Count; c++)
        {
            WallRockChunk chunk = seg.chunks[c];
            if (chunk.isBroken || chunk.chunkTransform == null)
            {
                continue;
            }

            float yPos = chunk.tierNorm * segH;
            chunk.chunkTransform.localPosition = new Vector3(chunk.localOffsetXZ.x, yPos, chunk.localOffsetXZ.z);

            float yScaleFactor = Mathf.Lerp(0.30f, 1.0f, heightFrac);
            float xzScaleFactor = Mathf.Lerp(0.78f, 1.0f, heightFrac);
            chunk.chunkTransform.localScale = new Vector3(
                chunk.baseScale.x * xzScaleFactor,
                chunk.baseScale.y * yScaleFactor,
                chunk.baseScale.z * xzScaleFactor
            );
        }
    }

    private void ApplyWallHeight(float h)
    {
        for (int i = 0; i < wallSegments.Count; i++)
        {
            ApplySegmentHeight(wallSegments[i], h);
        }
    }

    private IEnumerator RippleAndHardenRoutine()
    {
        float elapsed = 0f;

        while (elapsed < rippleDuration)
        {
            elapsed += Time.deltaTime;
            float waveProgress = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, rippleDuration));

            for (int i = 0; i < wallSegments.Count; i++)
            {
                WallSegment seg = wallSegments[i];
                if (waveProgress >= seg.orderNorm)
                {
                    if (!seg.surfaced)
                    {
                        seg.surfaced = true;
                        seg.segTransform.gameObject.SetActive(true);
                        SpawnEarthBurst(seg.basePos + Vector3.up * 0.25f, 0.45f, 14, 4.0f);
                    }

                    float localT = Mathf.Clamp01((waveProgress - seg.orderNorm) / 0.18f);
                    float eased = 1f - Mathf.Pow(1f - localT, 3f);
                    ApplySegmentHeight(seg, Mathf.Max(0.15f, initialDirtRidgeHeight * eased));
                }
            }

            OVRInput.SetControllerVibration(0.45f, 0.35f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0.45f, 0.35f, OVRInput.Controller.RTouch);
            yield return null;
        }

        for (int i = 0; i < wallSegments.Count; i++)
        {
            WallSegment seg = wallSegments[i];
            seg.surfaced = true;
            seg.segTransform.gameObject.SetActive(true);
            ApplySegmentHeight(seg, initialDirtRidgeHeight);
            seg.segCollider.enabled = true;
        }

        currentPhase = UltPhase.Hardening;
        StartCoroutine(TriggerDualHaptics(0.90f, 0.80f, 0.22f));

        float hardenElapsed = 0f;
        while (hardenElapsed < hardenDuration)
        {
            hardenElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(hardenElapsed / Mathf.Max(0.05f, hardenDuration));
            if (wallMatInstance != null)
            {
                if (wallMatInstance.HasProperty("_Hardness"))
                {
                    wallMatInstance.SetFloat("_Hardness", t);
                }
                if (wallMatInstance.HasProperty("_HardenFlash"))
                {
                    wallMatInstance.SetFloat("_HardenFlash", Mathf.Sin(t * Mathf.PI));
                }
            }
            yield return null;
        }

        if (wallMatInstance != null)
        {
            if (wallMatInstance.HasProperty("_Hardness"))
            {
                wallMatInstance.SetFloat("_Hardness", 1.0f);
            }
            if (wallMatInstance.HasProperty("_HardenFlash"))
            {
                wallMatInstance.SetFloat("_HardenFlash", 0.0f);
            }
        }

        currentWallHeight = initialDirtRidgeHeight;
        targetWallHeight = initialDirtRidgeHeight;
        phaseIdleTimer = 0f;
        currentPhase = UltPhase.ReadyToRaise;
    }

    private void UpdateWallRaiseInput()
    {
        bool leftDown = OVRInput.GetDown(grabButton, OVRInput.Controller.LTouch);
        bool rightDown = OVRInput.GetDown(grabButton, OVRInput.Controller.RTouch);
        bool leftHeld = OVRInput.Get(grabButton, OVRInput.Controller.LTouch);
        bool rightHeld = OVRInput.Get(grabButton, OVRInput.Controller.RTouch);

        if (currentPhase == UltPhase.ReadyToRaise)
        {
            if (leftDown || rightDown)
            {
                raiseLeftHeld = leftHeld;
                raiseRightHeld = rightHeld;
                raiseStartHandY = GetRaisingHandY(raiseLeftHeld, raiseRightHeld);
                heightAtRaiseStart = currentWallHeight;
                peakRaiseDelta = 0f;
                currentPhase = UltPhase.RaisingWall;
                phaseIdleTimer = 0f;
            }
            return;
        }

        raiseLeftHeld = leftHeld;
        raiseRightHeld = rightHeld;

        if (raiseLeftHeld || raiseRightHeld)
        {
            float currentY = GetRaisingHandY(raiseLeftHeld, raiseRightHeld);
            float dragUp = Mathf.Max(0f, currentY - raiseStartHandY);
            if (dragUp > peakRaiseDelta)
            {
                peakRaiseDelta = dragUp;
            }

            float raiseRatio = Mathf.Clamp01(dragUp / Mathf.Max(0.15f, raiseDragDistance));
            float desiredH = Mathf.Lerp(heightAtRaiseStart, maxWallHeight, raiseRatio);

            if (desiredH > targetWallHeight)
            {
                targetWallHeight = desiredH;
            }

            currentWallHeight = Mathf.Lerp(currentWallHeight, targetWallHeight, Time.deltaTime * wallRiseFollowSpeed);
            ApplyWallHeight(currentWallHeight);

            float rumble = Mathf.Clamp01((targetWallHeight - currentWallHeight) * 0.5f + 0.25f);
            if (raiseLeftHeld)
            {
                OVRInput.SetControllerVibration(0.6f, rumble * 0.55f, OVRInput.Controller.LTouch);
            }
            if (raiseRightHeld)
            {
                OVRInput.SetControllerVibration(0.6f, rumble * 0.55f, OVRInput.Controller.RTouch);
            }
        }
        else
        {
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);

            if (peakRaiseDelta >= minRaiseConfirmDelta || currentWallHeight >= initialDirtRidgeHeight + 0.75f)
            {
                currentWallHeight = targetWallHeight;
                ApplyWallHeight(currentWallHeight);
                phaseIdleTimer = 0f;
                currentPhase = UltPhase.BarrageActive;
                StartCoroutine(TriggerDualHaptics(0.75f, 0.60f, 0.14f));
            }
            else
            {
                currentPhase = UltPhase.ReadyToRaise;
            }
        }
    }

    private void UpdateWallDestruction()
    {
        float timeProgress = 1f - Mathf.Clamp01(attackCountdownTimer / Mathf.Max(0.1f, attackDuration));

        bool leftFiring = leftState.activeBeam != null;
        bool rightFiring = rightState.activeBeam != null;
        Vector3 leftAnchor = leftFiring ? leftState.activeBeam.WallAnchor : Vector3.zero;
        Vector3 rightAnchor = rightFiring ? rightState.activeBeam.WallAnchor : Vector3.zero;

        for (int i = 0; i < wallSegments.Count; i++)
        {
            WallSegment seg = wallSegments[i];
            int unbrokenCount = 0;

            for (int c = 0; c < seg.chunks.Count; c++)
            {
                WallRockChunk chunk = seg.chunks[c];
                if (chunk.isBroken || chunk.chunkTransform == null)
                {
                    continue;
                }

                Vector3 chunkWorld = chunk.chunkTransform.position;
                if (leftFiring && Vector3.Distance(chunkWorld, leftAnchor) <= 5.5f)
                {
                    chunk.localWear += Time.deltaTime * 0.28f;
                }
                if (rightFiring && Vector3.Distance(chunkWorld, rightAnchor) <= 5.5f)
                {
                    chunk.localWear += Time.deltaTime * 0.28f;
                }

                float activeBonus = (leftFiring || rightFiring) ? 0.12f : 0f;
                float effectiveDamage = timeProgress + chunk.localWear + (timeProgress * activeBonus);

                if (effectiveDamage >= chunk.breakThreshold)
                {
                    BreakWallChunk(chunk, seg.basePos);
                }
                else
                {
                    unbrokenCount++;
                }
            }

            if (seg.chunks.Count > 0)
            {
                float remainFrac = (float)unbrokenCount / seg.chunks.Count;
                float segH = currentWallHeight * seg.heightVariance;

                if (seg.coreTransform != null)
                {
                    if (remainFrac <= 0.16f)
                    {
                        seg.coreTransform.gameObject.SetActive(false);
                    }
                    else
                    {
                        float coreH = Mathf.Max(0.25f, segH * remainFrac * 0.88f);
                        seg.coreTransform.localScale = new Vector3(seg.width * 0.68f, coreH, seg.depth * 1.08f);
                    }
                }

                if (seg.segCollider != null)
                {
                    if (remainFrac <= 0.05f)
                    {
                        seg.segCollider.enabled = false;
                    }
                    else
                    {
                        float colH = Mathf.Max(0.4f, segH * remainFrac);
                        seg.segCollider.size = new Vector3(seg.width, colH, seg.depth);
                        seg.segCollider.center = new Vector3(0f, colH * 0.5f, 0f);
                    }
                }
            }
        }
    }

    private void BreakWallChunk(WallRockChunk chunk, Vector3 segBasePos)
    {
        chunk.isBroken = true;
        chunk.brokenAge = 0f;

        Vector3 worldPos = chunk.chunkTransform.position;
        chunk.chunkTransform.SetParent(wallRoot.transform, true);

        Vector3 inwardDir = (uOriginOnGround - segBasePos);
        inwardDir.y = 0f;
        inwardDir = inwardDir.sqrMagnitude > 0.01f ? inwardDir.normalized : Vector3.forward;

        chunk.fallVelocity = (inwardDir * Random.Range(0.8f, 2.6f)) + (Vector3.up * Random.Range(0.4f, 1.8f));
        fallingChunks.Add(chunk);

        if (Time.time - lastBreakDustTime >= 0.09f)
        {
            lastBreakDustTime = Time.time;
            SpawnEarthBurst(worldPos, 0.50f, 12, 3.8f);
        }
    }

    private void UpdateFallingChunks()
    {
        for (int i = fallingChunks.Count - 1; i >= 0; i--)
        {
            WallRockChunk chunk = fallingChunks[i];
            if (chunk.chunkTransform == null)
            {
                fallingChunks.RemoveAt(i);
                continue;
            }

            chunk.brokenAge += Time.deltaTime;
            chunk.fallVelocity += Vector3.down * (14.5f * Time.deltaTime);
            chunk.chunkTransform.position += chunk.fallVelocity * Time.deltaTime;
            chunk.chunkTransform.Rotate(chunk.tumbleAxis, chunk.tumbleSpeed * Time.deltaTime, Space.Self);

            float shrinkT = Mathf.Clamp01(chunk.brokenAge / 0.85f);
            chunk.chunkTransform.localScale *= Mathf.Max(0f, 1f - (Time.deltaTime * 1.4f));

            if (shrinkT >= 1f || chunk.chunkTransform.position.y < arenaGroundY - 2f)
            {
                chunk.chunkTransform.gameObject.SetActive(false);
                fallingChunks.RemoveAt(i);
            }
        }
    }

    private float GetRaisingHandY(bool useLeft, bool useRight)
    {
        if (useLeft && useRight && leftState.handTransform != null && rightState.handTransform != null)
        {
            return (leftState.handTransform.position.y + rightState.handTransform.position.y) * 0.5f;
        }
        if (useLeft && leftState.handTransform != null)
        {
            return leftState.handTransform.position.y;
        }
        if (useRight && rightState.handTransform != null)
        {
            return rightState.handTransform.position.y;
        }
        return headTransform != null ? headTransform.position.y : 1.2f;
    }

    private void UpdateHandRockGrab(HandAttackState state)
    {
        if (state.handTransform == null || headTransform == null)
        {
            return;
        }

        bool gripDown = OVRInput.GetDown(grabButton, state.controller);
        bool gripHeld = OVRInput.Get(grabButton, state.controller);
        bool gripUp = OVRInput.GetUp(grabButton, state.controller);

        if (state.activeBeam == null && gripDown)
        {
            Vector3 wallGrabPoint = FindWallRockGrabPoint(state.handTransform, state.controller == OVRInput.Controller.RTouch);
            BeginRockBeamAttack(state, wallGrabPoint);
        }

        if (gripUp || !gripHeld)
        {
            if (state.activeBeam != null)
            {
                state.activeBeam.StopAndDissolve();
                state.activeBeam = null;
            }
        }
    }

    private Vector3 FindWallRockGrabPoint(Transform hand, bool preferRightSide)
    {
        if (wallRoot != null)
        {
            RaycastHit[] hits = Physics.RaycastAll(hand.position, hand.forward, 32f, ~0, QueryTriggerInteraction.Ignore);
            float closest = float.MaxValue;
            Vector3 bestHit = Vector3.zero;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].transform.IsChildOf(wallRoot.transform) && hits[i].distance < closest)
                {
                    closest = hits[i].distance;
                    bestHit = hits[i].point;
                    found = true;
                }
            }

            if (found)
            {
                bestHit.y = Mathf.Clamp(bestHit.y, arenaGroundY + 1.1f, arenaGroundY + Mathf.Max(1.4f, currentWallHeight - 0.8f));
                return bestHit;
            }
        }

        Vector3 rel = hand.position - headTransform.position;
        float sideDot = Vector3.Dot(rel, uRight);
        bool pickRight = Mathf.Abs(sideDot) > 0.08f ? (sideDot > 0f) : preferRightSide;

        float sideWidth = pickRight ? activeRightWidth : activeLeftWidth;
        float forwardReach = Mathf.Clamp(Vector3.Dot(rel, uForward) * 8f + 3.5f, 1.0f, activeForwardLength * 0.75f);
        float grabY = Mathf.Clamp(
            arenaGroundY + Mathf.Lerp(1.5f, Mathf.Max(2.0f, currentWallHeight * 0.75f), Mathf.InverseLerp(-0.35f, 0.45f, rel.y)),
            arenaGroundY + 1.2f,
            arenaGroundY + Mathf.Max(1.5f, currentWallHeight - 0.6f)
        );

        Vector3 fallbackPoint = uOriginOnGround
            + (uRight * (pickRight ? sideWidth : -sideWidth))
            + (uForward * forwardReach);
        fallbackPoint.y = grabY;
        return fallbackPoint;
    }

    private void BeginRockBeamAttack(HandAttackState state, Vector3 wallAnchorPoint)
    {
        if (!countdownStarted)
        {
            countdownStarted = true;
            attackCountdownTimer = attackDuration;
        }

        Vector3 startTarget = hasSharedTarget
            ? currentSharedTarget
            : ComputeJoystickTargetPoint(state.handTransform.position);

        currentSharedTarget = startTarget;
        hasSharedTarget = true;

        Material rockMatToUse = customRockBeamMaterial != null ? customRockBeamMaterial : wallMatInstance;

        GameObject beamObj = new GameObject("EarthUltimateRockBeam_" + state.controller);
        EarthUltimateRockBeam beam = beamObj.AddComponent<EarthUltimateRockBeam>();
        beam.Initialize(
            playerRoot,
            wallAnchorPoint,
            startTarget,
            wallBeamStartRadius,
            beamImpactRadius,
            rockDamagePerSecond,
            rockMatToUse
        );
        SpellNet.TrackZone(() => beam.TargetPoint, () => beam != null, ElementType.Earth, beamImpactRadius + 0.45f);

        state.activeBeam = beam;
        SpawnEarthBurst(wallAnchorPoint, 0.45f, 24, 5.0f);
        StartCoroutine(TriggerHaptic(state.controller, 0.85f, 0.75f, 0.16f));
    }

    private void UpdateSharedRockSteering()
    {
        bool leftActive = leftState.activeBeam != null && leftState.handTransform != null;
        bool rightActive = rightState.activeBeam != null && rightState.handTransform != null;

        if (!leftActive && !rightActive)
        {
            hasSharedTarget = false;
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

        currentSharedTarget = ComputeJoystickTargetPoint(controlPos);
        hasSharedTarget = true;

        if (leftActive)
        {
            leftState.activeBeam.UpdateTargetPoint(currentSharedTarget, beamSteerFollowSpeed);
        }
        if (rightActive)
        {
            rightState.activeBeam.UpdateTargetPoint(currentSharedTarget, beamSteerFollowSpeed);
        }
    }

    private Vector3 ComputeJoystickTargetPoint(Vector3 controlPos)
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

        return ApplyTargetMagnetPull(rawGroundTarget + Vector3.up * 0.9f);
    }

    private Vector3 ApplyTargetMagnetPull(Vector3 desiredTargetPoint)
    {
        Collider[] nearby = Physics.OverlapSphere(desiredTargetPoint, magnetSearchRadius, ~0, QueryTriggerInteraction.Collide);
        Vector3 bestTargetCenter = Vector3.zero;
        bool foundTarget = false;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            if (playerRoot != null && nearby[i].transform.IsChildOf(playerRoot.transform))
            {
                continue;
            }
            if (wallRoot != null && nearby[i].transform.IsChildOf(wallRoot.transform))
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
                new Vector2(desiredTargetPoint.x, desiredTargetPoint.z),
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
            return desiredTargetPoint;
        }

        float normalizedProximity = Mathf.Clamp01(1f - (bestDist / Mathf.Max(0.1f, magnetSearchRadius)));
        float pullFactor = Mathf.Pow(normalizedProximity, 0.55f) * magnetPullStrength;
        return Vector3.Lerp(desiredTargetPoint, bestTargetCenter, pullFactor);
    }

    private IEnumerator EndUltimateRoutine()
    {
        if (currentPhase == UltPhase.Ending)
        {
            yield break;
        }
        currentPhase = UltPhase.Ending;
        hasSharedTarget = false;

        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);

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

        for (int i = 0; i < wallSegments.Count; i++)
        {
            WallSegment seg = wallSegments[i];
            if (seg.segCollider != null)
            {
                seg.segCollider.enabled = false;
            }
            if (seg.coreTransform != null)
            {
                seg.coreTransform.gameObject.SetActive(false);
            }

            for (int c = 0; c < seg.chunks.Count; c++)
            {
                if (!seg.chunks[c].isBroken && seg.chunks[c].chunkTransform != null)
                {
                    BreakWallChunk(seg.chunks[c], seg.basePos);
                }
            }
        }

        yield return new WaitForSeconds(crumbleDuration);

        CleanupWallObjects();
        currentPhase = UltPhase.Idle;
        UltimateState.EndUltimate(ElementType.Earth);
    }

    private void ForceCleanupImmediate()
    {
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
        OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);

        if (leftState != null && leftState.activeBeam != null)
        {
            Destroy(leftState.activeBeam.gameObject);
            leftState.activeBeam = null;
        }
        if (rightState != null && rightState.activeBeam != null)
        {
            Destroy(rightState.activeBeam.gameObject);
            rightState.activeBeam = null;
        }

        CleanupWallObjects();
        currentPhase = UltPhase.Idle;
        hasSharedTarget = false;
        UltimateState.EndUltimate(ElementType.Earth);
    }

    private void CleanupWallObjects()
    {
        if (wallRoot != null)
        {
            Destroy(wallRoot);
            wallRoot = null;
        }
        if (wallMatInstance != null)
        {
            Destroy(wallMatInstance);
            wallMatInstance = null;
        }
        wallSegments.Clear();
        fallingChunks.Clear();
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
            if (d > 0f)
            {
                distX = d;
            }
        }

        float distZ = float.MaxValue;
        if (Mathf.Abs(flatDir.z) > 0.0001f)
        {
            float edgeZ = flatDir.z > 0f ? maxZ : minZ;
            float d = (edgeZ - originOnGround.z) / flatDir.z;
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
            arenaSize = new Vector2(Mathf.Clamp(b.size.x, 18f, 60f), Mathf.Clamp(b.size.z, 18f, 60f));
        }
        else
        {
            arenaGroundY = playerRoot != null ? playerRoot.transform.position.y : 0f;
            arenaCenter = new Vector3(refPos.x, arenaGroundY, refPos.z);
            arenaSize = new Vector2(26f, 26f);
        }
    }

    private void SpawnEarthBurst(Vector3 pos, float radius, int count, float maxSpeed)
    {
        GameObject burstObj = new GameObject("VFX_EarthUltDustBurst");
        burstObj.transform.position = pos;

        ParticleSystem ps = burstObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 0.9f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(maxSpeed * 0.4f, maxSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.52f);
        main.gravityModifier = 0.65f;
        main.startColor = new Color(0.42f, 0.34f, 0.25f, 0.82f);

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = radius;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.9f, 1f, 0.1f));

        ParticleSystemRenderer psr = burstObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetDustMaterial();

        ps.Play();
        Destroy(burstObj, 1.5f);
    }

    private Material CreateWallMaterial()
    {
        if (customEarthWallMaterial != null)
        {
            return new Material(customEarthWallMaterial);
        }

        Shader rockShader = Shader.Find("Gio/EarthUltimateRock");
        if (rockShader != null)
        {
            Material mat = new Material(rockShader);
            mat.SetFloat("_Hardness", 0f);
            mat.SetFloat("_HardenFlash", 0f);
            return mat;
        }

        Shader fallback = Shader.Find("Universal Render Pipeline/Lit");
        if (fallback == null)
        {
            fallback = Shader.Find("Universal Render Pipeline/Unlit");
        }
        Material fb = new Material(fallback);
        Color col = new Color(0.31f, 0.22f, 0.14f, 1f);
        fb.SetColor("_BaseColor", col);
        fb.color = col;
        return fb;
    }

    private static Mesh GetInnerCoreMesh()
    {
        if (cachedInnerCoreMesh != null)
        {
            return cachedInnerCoreMesh;
        }

        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh src = temp.GetComponent<MeshFilter>().sharedMesh;
        Mesh mesh = Instantiate(src);
        Destroy(temp);

        Vector3[] verts = mesh.vertices;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            float y = v.y + 0.5f;
            float taper = Mathf.Lerp(1.06f, 0.84f, y);
            verts[i] = new Vector3(v.x * taper, y, v.z * taper);
        }

        mesh.name = "EarthUltInnerCore";
        mesh.vertices = verts;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        cachedInnerCoreMesh = mesh;
        return cachedInnerCoreMesh;
    }

    private static Material GetDustMaterial()
    {
        if (cachedDustMat != null)
        {
            return cachedDustMat;
        }

        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null)
        {
            s = Shader.Find("Sprites/Default");
        }

        cachedDustMat = new Material(s);
        cachedDustMat.SetFloat("_Surface", 1f);
        cachedDustMat.SetFloat("_Blend", 0f);
        cachedDustMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        cachedDustMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cachedDustMat.SetInt("_ZWrite", 0);
        cachedDustMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cachedDustMat.renderQueue = (int)RenderQueue.Transparent;

        if (cachedDustTex == null)
        {
            int size = 64;
            cachedDustTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            cachedDustTex.wrapMode = TextureWrapMode.Clamp;
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half + 0.5f) / half;
                    float dy = (y - half + 0.5f) / half;
                    float edge = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    cachedDustTex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge)));
                }
            }
            cachedDustTex.Apply();
        }

        cachedDustMat.SetTexture("_BaseMap", cachedDustTex);
        cachedDustMat.mainTexture = cachedDustTex;
        return cachedDustMat;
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
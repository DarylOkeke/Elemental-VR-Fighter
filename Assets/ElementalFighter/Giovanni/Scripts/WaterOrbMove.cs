using System;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Rigidbody))]
public class WaterOrbMove : MonoBehaviour
{
    public enum State { DrawingFromSatchel, IdleHeld, Thrown }

    [Header("Visuals & Size")]
    public Material waterMaterial;
    public float minOrbScale = 0.04f;
    public float fullOrbScale = 0.24f;
    [Tooltip("How high (in meters) above the satchel you lift to hit max size and auto-snap.")]
    public float heightForFullSize = 0.45f;

    [Header("3D Water Stream & Retract Trail")]
    public int tubeSegments = 14;
    public int radialSegments = 8;
    public float streamThicknessMultiplier = 0.45f;
    [Tooltip("How long (in seconds) the cut stream trail takes to whip into the sphere.")]
    public float streamRetractDuration = 0.28f;
    [Tooltip("Quick liquid scale pop when the retracting trail finishes entering the sphere.")]
    public float absorbPulseStrength = 0.16f;
    public float absorbPulseDuration = 0.18f;

    [Header("Water Drag Delay (Idle Held)")]
    [Tooltip("Higher = more liquid lag behind your hand.")]
    public float dragLagTime = 0.09f;
    public float maxStretch = 0.45f;
    public float stretchSensitivity = 1.6f;

    [Header("Chest-Plane Projectile Speed")]
    [Tooltip("Hand speed (m/s) below this counts as no momentum -> ball just drops.")]
    public float dropSpeedThreshold = 0.5f;
    public float launchSpeedMultiplier = 2.2f;
    public float minLaunchSpeed = 4.0f;
    public float maxLaunchSpeed = 10.5f;
    [Tooltip("How quickly the orb levels out to chest height after launch.")]
    public float planeRiseResponsiveness = 7.0f;
    public float maxPlaneRiseSpeed = 4.0f;
    public float flightLifetime = 5f;
    public float damage = 15f;

    [Header("Target Magnetism (Subtle Black Hole Pull)")]
    public bool enableTargetMagnet = true;
    [Tooltip("How far (meters) a target can pull a passing water orb off the chest plane.")]
    public float magnetRadius = 2.5f;
    [Tooltip("Max steering strength (radians/sec). Keep low (2.5 - 4.5) so it feels subtle, not auto-aim.")]
    public float magnetStrength = 3.2f;
    [Tooltip("Minimum forward alignment (0 = 90 deg, 0.5 = 60 deg) so orbs only pull if already heading toward the target.")]
    [Range(0f, 0.95f)]
    public float magnetForwardConeDot = 0.35f;

    public bool IsReadyToThrow => currentState == State.IdleHeld;
    public event Action OnStreamSnapped;

    private State currentState;
    private GameObject owner;
    private Transform handAnchor;
    private Transform satchelAnchor;

    private Rigidbody rb;
    private Collider col;

    private GameObject streamObj;
    private Mesh streamMesh;
    private Vector3[] tubeVerts;
    private int[] tubeTris;

    // Retracting trail animation state
    private bool isRetractingStream = false;
    private float retractTimer = 0f;
    private Vector3 retractStartPos;
    private Vector3 retractMidPos;
    private float retractOrbScale;

    // Absorb "gulp" pulse state
    private float absorbPulseTimer = 0f;

    // Chest-level plane flight state
    private bool lockToHeadPlane = false;
    private float targetPlaneY = 0f;
    private Vector3 flatLaunchVelocity = Vector3.zero;
    private float activeFlightSpeed = 0f;

    private ParticleSystem leakParticles;
    private ParticleSystem flightParticles;

    private Vector3 smoothVelocityRef;
    private Vector3 lockedBaseScale;
    private float currentOrbSize;
    private float throwTime;
    private bool hasHit = false;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        currentOrbSize = minOrbScale;
        lockedBaseScale = Vector3.one * minOrbScale;
    }

    public void BeginDrawFromSatchel(GameObject attacker, Transform hand, Transform satchel)
    {
        owner = attacker;
        handAnchor = hand;
        satchelAnchor = satchel;
        currentState = State.DrawingFromSatchel;
        isRetractingStream = false;
        lockToHeadPlane = false;
        absorbPulseTimer = 0f;

        if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
        rb.isKinematic = true;
        rb.useGravity = false;
        if (col != null)
        {
            col.isTrigger = true;
            col.enabled = false;
        }

        currentOrbSize = minOrbScale;
        lockedBaseScale = Vector3.one * minOrbScale;
        transform.position = satchel.position;
        transform.localScale = lockedBaseScale;

        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend != null && waterMaterial != null)
        {
            rend.sharedMaterial = waterMaterial;
        }

        SetupStreamTube();
        SetupLeakParticles();
    }

    private void Update()
    {
        if (currentState == State.DrawingFromSatchel)
        {
            UpdateDrawingState();
        }
        else if (currentState == State.IdleHeld)
        {
            UpdateIdleHeldState();
        }

        if (isRetractingStream)
        {
            UpdateStreamRetract();
        }

        if (absorbPulseTimer > 0f)
        {
            absorbPulseTimer = Mathf.Max(0f, absorbPulseTimer - Time.deltaTime);
        }
    }

    private void FixedUpdate()
    {
        if (currentState != State.Thrown || rb.isKinematic || rb.useGravity) return;

        // 1. Check for a nearby enemy/target to subtly curve toward (breaks off the chest plane)
        if (enableTargetMagnet && TryApplyTargetMagnetism())
        {
            return;
        }

        // 2. Otherwise stay smoothly locked to the chest-height plane
        if (lockToHeadPlane)
        {
            float yError = targetPlaneY - rb.position.y;
            float verticalVel = Mathf.Clamp(yError * planeRiseResponsiveness, -maxPlaneRiseSpeed, maxPlaneRiseSpeed);
            rb.linearVelocity = new Vector3(flatLaunchVelocity.x, verticalVel, flatLaunchVelocity.z);
        }
    }

    private bool TryApplyTargetMagnetism()
    {
        Vector3 currentVel = rb.linearVelocity;
        if (currentVel.sqrMagnitude < 0.1f) return false;

        Vector3 currentDir = currentVel.normalized;
        Collider[] nearby = Physics.OverlapSphere(rb.position, magnetRadius, ~0, QueryTriggerInteraction.Ignore);

        Transform bestTarget = null;
        Vector3 bestTargetPoint = Vector3.zero;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            Collider c = nearby[i];
            if (c == col) continue;

            // Never pull toward your own player rig
            if (owner != null && c.transform.IsChildOf(owner.transform)) continue;

            // Only pull toward damageable entities (enemies / opponent rigs), not water shields
            if ((c.GetComponentInParent<WaterShieldWall>() != null || c.GetComponentInParent<IShield>() != null)) continue;
            IDamageable damageable = c.GetComponentInParent<IDamageable>();
            if (damageable == null) continue;

            Vector3 targetCenter = c.bounds.center;
            Vector3 toTarget = targetCenter - rb.position;
            float dist = toTarget.magnitude;
            if (dist < 0.05f) continue;

            Vector3 toTargetDir = toTarget / dist;

            // Only pull if the orb is already heading generally toward this target
            if (Vector3.Dot(currentDir, toTargetDir) < magnetForwardConeDot) continue;

            if (dist < bestDist)
            {
                bestDist = dist;
                bestTarget = c.transform;
                bestTargetPoint = targetCenter;
            }
        }

        if (bestTarget == null) return false;

        // Release the chest-plane lock so the orb can curve up or down into the target
        lockToHeadPlane = false;

        Vector3 desiredDir = (bestTargetPoint - rb.position).normalized;
        // Black-hole falloff: gentler at the outer edge, stronger as it gets closer
        float proximityFactor = 1f - Mathf.Clamp01(bestDist / Mathf.Max(0.1f, magnetRadius));
        float turnRate = magnetStrength * (0.4f + 0.6f * proximityFactor);

        Vector3 newDir = Vector3.RotateTowards(currentDir, desiredDir, turnRate * Time.fixedDeltaTime, 0f).normalized;
        float speed = activeFlightSpeed > 0.1f ? activeFlightSpeed : currentVel.magnitude;

        rb.linearVelocity = newDir * speed;
        transform.forward = newDir;
        return true;
    }

    private void UpdateDrawingState()
    {
        if (handAnchor == null || satchelAnchor == null) return;

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);

        float heightGain = Mathf.Max(0f, transform.position.y - satchelAnchor.position.y);
        float heightProgress = Mathf.Clamp01(heightGain / Mathf.Max(0.05f, heightForFullSize));

        currentOrbSize = Mathf.Lerp(minOrbScale, fullOrbScale, heightProgress);
        transform.localScale = Vector3.one * currentOrbSize;

        Vector3 mid = (satchelAnchor.position + transform.position) * 0.5f;
        mid.y -= 0.03f * (1f - heightProgress * 0.5f);
        UpdateStreamTube(satchelAnchor.position, mid, transform.position, currentOrbSize, heightProgress, false);

        if (heightProgress >= 1f)
        {
            CompleteDraw();
        }
    }

    public void CompleteDraw()
    {
        if (currentState != State.DrawingFromSatchel) return;

        lockedBaseScale = Vector3.one * currentOrbSize;
        transform.localScale = lockedBaseScale;
        currentState = State.IdleHeld;

        StartStreamRetract();
        OnStreamSnapped?.Invoke();
    }

    public void CancelDraw()
    {
        DestroyStreamImmediate();
        Destroy(gameObject);
    }

    private void UpdateIdleHeldState()
    {
        if (handAnchor == null) return;

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);

        Vector3 lagVector = handAnchor.position - transform.position;
        float lagDist = lagVector.magnitude;

        if (lagDist > 0.005f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lagVector.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 16f);
        }

        float stretch = Mathf.Clamp(lagDist * stretchSensitivity, 0f, maxStretch);
        float zScale = 1f + stretch;
        float xyScale = 1f / Mathf.Sqrt(zScale);

        float pulseMultiplier = 1f;
        if (absorbPulseTimer > 0f && absorbPulseDuration > 0f)
        {
            float pulseT = 1f - (absorbPulseTimer / absorbPulseDuration);
            pulseMultiplier += Mathf.Sin(pulseT * Mathf.PI) * absorbPulseStrength;
        }

        Vector3 targetScale = new Vector3(
            lockedBaseScale.x * xyScale * pulseMultiplier,
            lockedBaseScale.y * xyScale * pulseMultiplier,
            lockedBaseScale.z * zScale * pulseMultiplier
        );
        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, Time.deltaTime * 14f);
    }

    public void ReleaseAndThrow(Vector3 launchDir, float handSpeed, bool useHeadPlane, float headPlaneY)
    {
        if (currentState == State.Thrown) return;

        if (currentState == State.DrawingFromSatchel)
        {
            lockedBaseScale = Vector3.one * currentOrbSize;
            StartStreamRetract();
        }

        currentState = State.Thrown;
        throwTime = Time.time;
        transform.localScale = lockedBaseScale;

        if (leakParticles != null)
        {
            var emission = leakParticles.emission;
            emission.enabled = false;
        }

        if (col != null)
        {
            col.isTrigger = true;
            col.enabled = true;
        }

        rb.isKinematic = false;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        if (handSpeed < dropSpeedThreshold)
        {
            lockToHeadPlane = false;
            activeFlightSpeed = 0f;
            rb.useGravity = true;
            rb.linearVelocity = Vector3.zero;
        }
        else
        {
            SetupFlightParticles();

            Vector3 dir = launchDir.sqrMagnitude > 0.001f ? launchDir.normalized : transform.forward;
            activeFlightSpeed = Mathf.Clamp(handSpeed * launchSpeedMultiplier, minLaunchSpeed, maxLaunchSpeed);

            transform.forward = dir;
            rb.useGravity = false;

            if (useHeadPlane)
            {
                lockToHeadPlane = true;
                targetPlaneY = headPlaneY;
                flatLaunchVelocity = new Vector3(dir.x, 0f, dir.z).normalized * activeFlightSpeed;
                rb.linearVelocity = flatLaunchVelocity;
            }
            else
            {
                lockToHeadPlane = false;
                rb.linearVelocity = dir * activeFlightSpeed;
            }
        }

        Destroy(gameObject, flightLifetime);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (currentState != State.Thrown || hasHit) return;
        if (other.isTrigger) return;
        if (owner != null && other.transform.IsChildOf(owner.transform)) return;
        if (Time.time - throwTime < 0.06f) return;

        hasHit = true;

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable != null)
        {
            damageable.TakeDamage(damage, ElementType.Water, owner);
            CombatEvents.RaiseHit(new HitEvent(owner, other.gameObject, ElementType.Water, damage));
        }

        Destroy(gameObject);
    }

    private void StartStreamRetract()
    {
        if (streamObj == null || satchelAnchor == null)
        {
            DestroyStreamImmediate();
            return;
        }

        isRetractingStream = true;
        retractTimer = 0f;
        retractStartPos = satchelAnchor.position;
        retractMidPos = (retractStartPos + transform.position) * 0.5f;
        retractMidPos.y -= 0.03f;
        retractOrbScale = currentOrbSize;
    }

    private void UpdateStreamRetract()
    {
        retractTimer += Time.deltaTime;
        float t = Mathf.Clamp01(retractTimer / Mathf.Max(0.02f, streamRetractDuration));

        float easedT = t * t * (2f - t);

        float invT = 1f - easedT;
        Vector3 currentTailPos = (invT * invT * retractStartPos)
            + (2f * invT * easedT * retractMidPos)
            + (easedT * easedT * transform.position);

        Vector3 currentMidPos = Vector3.Lerp(retractMidPos, transform.position, easedT);
        float taperedScale = Mathf.Lerp(retractOrbScale, retractOrbScale * 0.55f, easedT);

        UpdateStreamTube(currentTailPos, currentMidPos, transform.position, taperedScale, 1f, true);

        if (t >= 1f)
        {
            isRetractingStream = false;
            absorbPulseTimer = absorbPulseDuration;
            DestroyStreamImmediate();
        }
    }

    private void SetupStreamTube()
    {
        streamObj = new GameObject("WaterDrawStreamTube");
        streamObj.transform.position = Vector3.zero;
        streamObj.transform.rotation = Quaternion.identity;

        MeshFilter mf = streamObj.AddComponent<MeshFilter>();
        MeshRenderer mr = streamObj.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = ShadowCastingMode.Off;
        if (waterMaterial != null) mr.sharedMaterial = waterMaterial;

        streamMesh = new Mesh { name = "ProceduralWaterTube" };
        streamMesh.MarkDynamic();

        int ringCount = tubeSegments + 1;
        tubeVerts = new Vector3[ringCount * radialSegments];
        tubeTris = new int[tubeSegments * radialSegments * 6];

        int triIdx = 0;
        for (int i = 0; i < tubeSegments; i++)
        {
            for (int j = 0; j < radialSegments; j++)
            {
                int nextJ = (j + 1) % radialSegments;
                int a = i * radialSegments + j;
                int b = i * radialSegments + nextJ;
                int c = (i + 1) * radialSegments + j;
                int d = (i + 1) * radialSegments + nextJ;

                tubeTris[triIdx++] = a;
                tubeTris[triIdx++] = c;
                tubeTris[triIdx++] = b;

                tubeTris[triIdx++] = b;
                tubeTris[triIdx++] = c;
                tubeTris[triIdx++] = d;
            }
        }

        streamMesh.vertices = tubeVerts;
        streamMesh.triangles = tubeTris;
        mf.sharedMesh = streamMesh;
    }

    private void UpdateStreamTube(Vector3 start, Vector3 mid, Vector3 end, float orbScale, float progress, bool isRetracting)
    {
        if (streamMesh == null) return;

        int ringCount = tubeSegments + 1;
        Vector3[] spine = new Vector3[ringCount];

        for (int i = 0; i < ringCount; i++)
        {
            float t = (float)i / tubeSegments;
            float invT = 1f - t;
            Vector3 p = (invT * invT * start) + (2f * invT * t * mid) + (t * t * end);

            float arch = Mathf.Sin(t * Mathf.PI);
            float wave = Mathf.Sin(t * 8f - Time.time * 12f) * 0.012f * arch;
            p.x += wave;
            spine[i] = p;
        }

        float startRadius = isRetracting
            ? 0.004f
            : Mathf.Max(0.01f, orbScale * streamThicknessMultiplier * 0.6f);
        float endRadius = Mathf.Max(0.012f, orbScale * streamThicknessMultiplier);

        for (int i = 0; i < ringCount; i++)
        {
            float t = (float)i / tubeSegments;
            Vector3 tangent;
            if (i == 0) tangent = (spine[1] - spine[0]).normalized;
            else if (i == ringCount - 1) tangent = (spine[i] - spine[i - 1]).normalized;
            else tangent = (spine[i + 1] - spine[i - 1]).normalized;

            if (tangent.sqrMagnitude < 0.0001f) tangent = Vector3.up;

            Vector3 refUp = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(tangent, refUp).normalized;
            Vector3 up = Vector3.Cross(right, tangent).normalized;

            float arch = Mathf.Sin(t * Mathf.PI);
            float baseRad = Mathf.Lerp(startRadius, endRadius, t);
            float pinch = isRetracting
                ? 1f
                : Mathf.Lerp(1f, 0.55f, arch * (0.35f + progress * 0.65f));
            float radius = baseRad * pinch;

            for (int j = 0; j < radialSegments; j++)
            {
                float angle = ((float)j / radialSegments) * Mathf.PI * 2f;
                Vector3 offset = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius;
                tubeVerts[i * radialSegments + j] = spine[i] + offset;
            }
        }

        streamMesh.vertices = tubeVerts;
        streamMesh.RecalculateNormals();
        streamMesh.RecalculateBounds();
    }

    private void DestroyStreamImmediate()
    {
        if (streamMesh != null)
        {
            Destroy(streamMesh);
            streamMesh = null;
        }
        if (streamObj != null)
        {
            Destroy(streamObj);
            streamObj = null;
        }
    }

    private void OnDestroy()
    {
        DestroyStreamImmediate();
    }

    private void SetupLeakParticles()
    {
        GameObject leakObj = new GameObject("VFX_WaterLeak");
        leakObj.transform.SetParent(transform, false);

        leakParticles = leakObj.AddComponent<ParticleSystem>();
        var main = leakParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.038f);
        main.gravityModifier = 0.8f;

        var emission = leakParticles.emission;
        emission.rateOverTime = 9f;

        var shape = leakParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = fullOrbScale * 0.35f;

        var sizeOverLife = leakParticles.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

        ParticleSystemRenderer psr = leakObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Mesh;
        psr.mesh = GetSphereMesh();
        if (waterMaterial != null) psr.material = waterMaterial;
    }

    private void SetupFlightParticles()
    {
        GameObject flightObj = new GameObject("VFX_WaterThrowTrail");
        flightObj.transform.SetParent(transform, false);

        flightParticles = flightObj.AddComponent<ParticleSystem>();
        var main = flightParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.07f);
        main.gravityModifier = 0.9f;

        var emission = flightParticles.emission;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 12f;

        var shape = flightParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = fullOrbScale * 0.4f;

        var sizeOverLife = flightParticles.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.05f));

        ParticleSystemRenderer psr = flightObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Mesh;
        psr.mesh = GetSphereMesh();
        if (waterMaterial != null) psr.material = waterMaterial;
    }

    private static Mesh cachedSphereMesh;
    private static Mesh GetSphereMesh()
    {
        if (cachedSphereMesh == null)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cachedSphereMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
        }
        return cachedSphereMesh;
    }
}
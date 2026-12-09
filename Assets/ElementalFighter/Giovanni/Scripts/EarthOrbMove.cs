using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class EarthOrbMove : MonoBehaviour
{
    public enum State
    {
        PullingToHand,
        IdleHeld,
        Thrown,
        ShootingToGround
    }

    [Header("Visuals & Rock Growth")]
    public Material rockMaterial;
    public float coreScale = 0.09f;
    public float finalCoreScale = 0.16f;
    public int maxAttachedChunks = 7;

    [Header("Slow-to-Fast Magnetic Pull")]
    public float startPullSpeed = 1.4f;
    public float maxPullSpeed = 13.5f;
    public float pullAcceleration = 11.0f;
    public float arriveDistance = 0.14f;
    public float dragLagTime = 0.06f;

    [Header("Harden Animation")]
    public float hardenAnimDuration = 0.30f;

    [Header("Chest-Plane Projectile Speed")]
    public float dropSpeedThreshold = 0.5f;
    public float launchSpeedMultiplier = 2.2f;
    public float minLaunchSpeed = 4.5f;
    public float maxLaunchSpeed = 11.5f;
    public float planeRiseResponsiveness = 7.0f;
    public float maxPlaneRiseSpeed = 4.0f;
    public float flightLifetime = 5f;
    public float damage = 22f;

    [Header("Target Magnetism (Subtle Black Hole Pull)")]
    public bool enableTargetMagnet = true;
    public float magnetRadius = 2.5f;
    public float magnetStrength = 3.2f;
    [Range(0f, 0.95f)]
    public float magnetForwardConeDot = 0.35f;

    public bool IsHardened => isHardened;
    public event Action OnHardenedAtHand;

    private State currentState;
    private GameObject owner;
    private Transform handAnchor;

    private Rigidbody rb;
    private Collider col;
    private Material rockMatInstance;

    private Vector3 groundStartPos;
    private float initialPullDist = 1f;
    private float currentPullSpeed = 0f;
    private int spawnedChunkCount = 0;
    private bool isHardened = false;

    private readonly List<Transform> attachedChunks = new List<Transform>();
    private Vector3 smoothVelocityRef;

    private bool lockToChestPlane = false;
    private float targetPlaneY = 0f;
    private Vector3 flatLaunchVelocity = Vector3.zero;
    private float activeFlightSpeed = 0f;

    private Vector3 groundShotTarget;
    private Action onGroundShotImpact;
    private float groundShotSpeed = 18f;

    private float throwTime;
    private bool hasHit = false;

    private static Mesh cachedJaggedRockMesh;
    private static Material cachedRimRockMat;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
    }

    public void BeginPullFromGround(GameObject attacker, Transform hand, Vector3 groundPos)
    {
        owner = attacker;
        handAnchor = hand;
        groundStartPos = groundPos;
        currentState = State.PullingToHand;
        currentPullSpeed = startPullSpeed;
        spawnedChunkCount = 0;
        isHardened = false;
        lockToChestPlane = false;

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        rb.useGravity = false;

        if (col != null)
        {
            col.isTrigger = true;
            col.enabled = false;
        }

        transform.position = groundPos + (Vector3.up * 0.08f);
        transform.localScale = Vector3.one * coreScale;
        initialPullDist = Mathf.Max(0.25f, Vector3.Distance(transform.position, hand.position));

        SetupRockMeshAndMaterial();
        SpawnGroundHole(groundPos, 0.65f, 4.0f, rockMatInstance);
    }

    private void SetupRockMeshAndMaterial()
    {
        MeshFilter mf = GetComponentInChildren<MeshFilter>();
        if (mf != null)
        {
            mf.sharedMesh = GetJaggedRockMesh();
        }

        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            if (rockMaterial != null)
            {
                rockMatInstance = new Material(rockMaterial);
            }
            else
            {
                Shader s = Shader.Find("Gio/EarthRock");
                if (s != null)
                {
                    rockMatInstance = new Material(s);
                }
            }

            if (rockMatInstance != null)
            {
                if (rockMatInstance.HasProperty("_HardenProgress"))
                {
                    rockMatInstance.SetFloat("_HardenProgress", 0f);
                }
                rend.material = rockMatInstance;
            }
        }
    }

    private void Update()
    {
        if (currentState == State.PullingToHand)
        {
            UpdatePullingState();
        }
        else if (currentState == State.IdleHeld)
        {
            UpdateIdleHeldState();
        }
        else if (currentState == State.ShootingToGround)
        {
            UpdateGroundShotState();
        }
    }

    private void UpdatePullingState()
    {
        if (handAnchor == null)
        {
            return;
        }

        currentPullSpeed = Mathf.Min(maxPullSpeed, currentPullSpeed + (pullAcceleration * Time.deltaTime));
        transform.position = Vector3.MoveTowards(transform.position, handAnchor.position, currentPullSpeed * Time.deltaTime);
        transform.Rotate(new Vector3(55f, 110f, 35f) * Time.deltaTime, Space.Self);

        float distToHand = Vector3.Distance(transform.position, handAnchor.position);
        float progress = 1f - Mathf.Clamp01(distToHand / initialPullDist);

        float targetScale = Mathf.Lerp(coreScale, finalCoreScale, progress);
        transform.localScale = Vector3.one * targetScale;

        int desiredChunks = Mathf.FloorToInt(progress * maxAttachedChunks);
        while (spawnedChunkCount < desiredChunks)
        {
            AddRockChunk(spawnedChunkCount);
            spawnedChunkCount++;
        }

        if (distToHand <= arriveDistance)
        {
            while (spawnedChunkCount < maxAttachedChunks)
            {
                AddRockChunk(spawnedChunkCount);
                spawnedChunkCount++;
            }

            currentState = State.IdleHeld;
            StartCoroutine(HardenAtHandRoutine());
        }
    }

    private void AddRockChunk(int index)
    {
        GameObject chunk = new GameObject("RockChunk_" + index);
        chunk.transform.SetParent(transform, false);

        Vector3 dir = UnityEngine.Random.onUnitSphere;
        chunk.transform.localPosition = dir * UnityEngine.Random.Range(0.32f, 0.48f);
        chunk.transform.localRotation = UnityEngine.Random.rotation;

        float s = UnityEngine.Random.Range(0.45f, 0.72f);
        chunk.transform.localScale = new Vector3(
            s * UnityEngine.Random.Range(0.8f, 1.25f),
            s * UnityEngine.Random.Range(0.8f, 1.25f),
            s * UnityEngine.Random.Range(0.8f, 1.25f)
        );

        MeshFilter mf = chunk.AddComponent<MeshFilter>();
        mf.sharedMesh = GetJaggedRockMesh();

        MeshRenderer mr = chunk.AddComponent<MeshRenderer>();
        if (rockMatInstance != null)
        {
            mr.sharedMaterial = rockMatInstance;
        }

        attachedChunks.Add(chunk.transform);
    }

    private IEnumerator HardenAtHandRoutine()
    {
        isHardened = true;
        OnHardenedAtHand?.Invoke();

        Vector3[] startOffsets = new Vector3[attachedChunks.Count];
        for (int i = 0; i < attachedChunks.Count; i++)
        {
            if (attachedChunks[i] != null)
            {
                startOffsets[i] = attachedChunks[i].localPosition;
            }
        }

        float elapsed = 0f;
        while (elapsed < hardenAnimDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, hardenAnimDuration));

            if (rockMatInstance != null && rockMatInstance.HasProperty("_HardenProgress"))
            {
                rockMatInstance.SetFloat("_HardenProgress", t);
            }

            for (int i = 0; i < attachedChunks.Count; i++)
            {
                if (attachedChunks[i] != null)
                {
                    attachedChunks[i].localPosition = Vector3.Lerp(startOffsets[i], startOffsets[i] * 0.78f, t);
                }
            }

            float pulse = 1f + (Mathf.Sin(t * Mathf.PI) * 0.14f);
            transform.localScale = Vector3.one * (finalCoreScale * pulse);
            yield return null;
        }

        if (rockMatInstance != null && rockMatInstance.HasProperty("_HardenProgress"))
        {
            rockMatInstance.SetFloat("_HardenProgress", 1f);
        }
        transform.localScale = Vector3.one * finalCoreScale;
    }

    private void UpdateIdleHeldState()
    {
        if (handAnchor == null)
        {
            return;
        }

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);
        transform.Rotate(new Vector3(18f, 36f, 12f) * Time.deltaTime, Space.Self);
    }

    public void ShootIntoGround(Vector3 targetPos, Action onImpact)
    {
        currentState = State.ShootingToGround;
        groundShotTarget = targetPos;
        onGroundShotImpact = onImpact;
        rb.isKinematic = true;
        rb.useGravity = false;
        if (col != null)
        {
            col.enabled = false;
        }
    }

    private void UpdateGroundShotState()
    {
        transform.position = Vector3.MoveTowards(transform.position, groundShotTarget, groundShotSpeed * Time.deltaTime);
        transform.Rotate(new Vector3(240f, 320f, 180f) * Time.deltaTime, Space.Self);

        if (Vector3.Distance(transform.position, groundShotTarget) <= 0.12f)
        {
            SpawnGroundHole(groundShotTarget, 0.85f, 4.0f, rockMatInstance);
            Action callback = onGroundShotImpact;
            onGroundShotImpact = null;
            if (callback != null)
            {
                callback.Invoke();
            }
            Destroy(gameObject);
        }
    }

    public void ReleaseAndThrow(Vector3 launchDir, float handSpeed, bool useChestPlane, float chestPlaneY)
    {
        if (currentState == State.Thrown || currentState == State.ShootingToGround)
        {
            return;
        }

        if (handSpeed < dropSpeedThreshold)
        {
            DropAllPiecesToGround();
            return;
        }

        currentState = State.Thrown;
        throwTime = Time.time;

        if (col != null)
        {
            col.isTrigger = true;
            col.enabled = true;
        }

        rb.isKinematic = false;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.useGravity = false;

        Vector3 dir = launchDir.sqrMagnitude > 0.001f ? launchDir.normalized : transform.forward;
        activeFlightSpeed = Mathf.Clamp(handSpeed * launchSpeedMultiplier, minLaunchSpeed, maxLaunchSpeed);
        transform.forward = dir;

        if (useChestPlane)
        {
            lockToChestPlane = true;
            targetPlaneY = chestPlaneY;
            flatLaunchVelocity = new Vector3(dir.x, 0f, dir.z).normalized * activeFlightSpeed;
            rb.linearVelocity = flatLaunchVelocity;
        }
        else
        {
            lockToChestPlane = false;
            rb.linearVelocity = dir * activeFlightSpeed;
        }

        Destroy(gameObject, flightLifetime);
    }

    public void DropAllPiecesToGround()
    {
        currentState = State.Thrown;
        StopAllCoroutines();

        for (int i = 0; i < attachedChunks.Count; i++)
        {
            Transform chunk = attachedChunks[i];
            if (chunk != null)
            {
                chunk.SetParent(null, true);
                SphereCollider sc = chunk.gameObject.AddComponent<SphereCollider>();
                sc.radius = 0.45f;

                Rigidbody chunkRb = chunk.gameObject.AddComponent<Rigidbody>();
                chunkRb.mass = 0.6f;
                chunkRb.useGravity = true;
                chunkRb.AddForce(UnityEngine.Random.insideUnitSphere * 0.8f, ForceMode.Impulse);
                chunkRb.AddTorque(UnityEngine.Random.insideUnitSphere * 2.5f, ForceMode.Impulse);

                RockDebrisFade fade = chunk.gameObject.AddComponent<RockDebrisFade>();
                fade.lifetime = UnityEngine.Random.Range(2.4f, 3.4f);
            }
        }
        attachedChunks.Clear();

        if (col != null)
        {
            col.isTrigger = false;
            col.enabled = true;
        }

        rb.isKinematic = false;
        rb.useGravity = true;
        rb.linearVelocity = Vector3.zero;
        rb.AddTorque(UnityEngine.Random.insideUnitSphere * 2.0f, ForceMode.Impulse);

        RockDebrisFade coreFade = gameObject.AddComponent<RockDebrisFade>();
        coreFade.lifetime = 3.0f;
    }

    private void FixedUpdate()
    {
        if (currentState != State.Thrown || rb.isKinematic || rb.useGravity)
        {
            return;
        }

        if (enableTargetMagnet && TryApplyTargetMagnetism())
        {
            return;
        }

        if (lockToChestPlane)
        {
            float yError = targetPlaneY - rb.position.y;
            float verticalVel = Mathf.Clamp(yError * planeRiseResponsiveness, -maxPlaneRiseSpeed, maxPlaneRiseSpeed);
            rb.linearVelocity = new Vector3(flatLaunchVelocity.x, verticalVel, flatLaunchVelocity.z);
        }
    }

    private bool TryApplyTargetMagnetism()
    {
        Vector3 currentVel = rb.linearVelocity;
        if (currentVel.sqrMagnitude < 0.1f)
        {
            return false;
        }

        Vector3 currentDir = currentVel.normalized;
        Collider[] nearby = Physics.OverlapSphere(rb.position, magnetRadius, ~0, QueryTriggerInteraction.Ignore);

        Transform bestTarget = null;
        Vector3 bestTargetPoint = Vector3.zero;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            Collider c = nearby[i];
            bool valid = c != col;

            if (valid && owner != null && c.transform.IsChildOf(owner.transform))
            {
                valid = false;
            }

            if (valid && ((c.GetComponentInParent<WaterShieldWall>() != null || c.GetComponentInParent<IShield>() != null)
                || c.GetComponentInParent<AirShieldWall>() != null
                || c.GetComponentInParent<FireWallShield>() != null
                || c.GetComponentInParent<EarthWallShield>() != null))
            {
                valid = false;
            }

            if (valid)
            {
                IDamageable damageable = c.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    Vector3 targetCenter = c.bounds.center;
                    Vector3 toTarget = targetCenter - rb.position;
                    float dist = toTarget.magnitude;

                    if (dist >= 0.05f)
                    {
                        Vector3 toTargetDir = toTarget / dist;
                        if (Vector3.Dot(currentDir, toTargetDir) >= magnetForwardConeDot && dist < bestDist)
                        {
                            bestDist = dist;
                            bestTarget = c.transform;
                            bestTargetPoint = targetCenter;
                        }
                    }
                }
            }
        }

        if (bestTarget == null)
        {
            return false;
        }

        lockToChestPlane = false;

        Vector3 desiredDir = (bestTargetPoint - rb.position).normalized;
        float proximityFactor = 1f - Mathf.Clamp01(bestDist / Mathf.Max(0.1f, magnetRadius));
        float turnRate = magnetStrength * (0.4f + 0.6f * proximityFactor);

        Vector3 newDir = Vector3.RotateTowards(currentDir, desiredDir, turnRate * Time.fixedDeltaTime, 0f).normalized;
        float speed = activeFlightSpeed > 0.1f ? activeFlightSpeed : currentVel.magnitude;

        rb.linearVelocity = newDir * speed;
        transform.forward = newDir;
        return true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (currentState != State.Thrown || hasHit)
        {
            return;
        }
        if (other.isTrigger)
        {
            return;
        }
        if (owner != null && other.transform.IsChildOf(owner.transform))
        {
            return;
        }
        if (Time.time - throwTime < 0.06f)
        {
            return;
        }

        hasHit = true;

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable != null)
        {
            damageable.TakeDamage(damage, ElementType.Earth, owner);
            CombatEvents.RaiseHit(new HitEvent(owner, other.gameObject, ElementType.Earth, damage));
        }

        DropAllPiecesToGround();
    }

    public static void SpawnGroundHole(Vector3 groundPos, float diameter, float fadeDuration, Material rimMat = null)
    {
        GameObject holeRoot = new GameObject("EarthGroundCrater");
        holeRoot.transform.position = groundPos;

        GameObject holeQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        holeQuad.name = "CraterDecal";
        Destroy(holeQuad.GetComponent<Collider>());

        holeQuad.transform.SetParent(holeRoot.transform, false);
        holeQuad.transform.localPosition = Vector3.up * 0.015f;
        holeQuad.transform.localRotation = Quaternion.Euler(90f, UnityEngine.Random.Range(0f, 360f), 0f);
        holeQuad.transform.localScale = Vector3.one * 0.05f;

        MeshRenderer mr = holeQuad.GetComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Shader holeShader = Shader.Find("Gio/EarthHole");
        if (holeShader != null)
        {
            mr.material = new Material(holeShader);
        }

        // Spawn 3D upturned dirt and rock chunks around the crater rim
        Material rubbleMat = rimMat != null ? rimMat : GetDefaultRimRockMaterial();
        Mesh rockMesh = GetJaggedRockMesh();
        int rubbleCount = 8;
        Transform[] rubblePieces = new Transform[rubbleCount];

        for (int i = 0; i < rubbleCount; i++)
        {
            float angle = (((float)i / rubbleCount) * Mathf.PI * 2f) + UnityEngine.Random.Range(-0.22f, 0.22f);
            float dist = (diameter * 0.30f) * UnityEngine.Random.Range(0.85f, 1.15f);

            GameObject chunk = new GameObject("CraterRimRock_" + i);
            chunk.transform.SetParent(holeRoot.transform, false);
            chunk.transform.localPosition = new Vector3(Mathf.Cos(angle) * dist, 0.015f, Mathf.Sin(angle) * dist);
            chunk.transform.localRotation = UnityEngine.Random.rotation;

            float baseSize = diameter * UnityEngine.Random.Range(0.08f, 0.14f);
            chunk.transform.localScale = new Vector3(baseSize * 1.2f, baseSize * 0.65f, baseSize);

            MeshFilter mf = chunk.AddComponent<MeshFilter>();
            mf.sharedMesh = rockMesh;

            MeshRenderer cmr = chunk.AddComponent<MeshRenderer>();
            if (rubbleMat != null)
            {
                cmr.sharedMaterial = rubbleMat;
            }

            rubblePieces[i] = chunk.transform;
        }

        EarthHoleFade fader = holeRoot.AddComponent<EarthHoleFade>();
        fader.craterQuad = holeQuad.transform;
        fader.rubblePieces = rubblePieces;
        fader.targetDiameter = diameter;
        fader.fadeDuration = fadeDuration;
    }

    private static Material GetDefaultRimRockMaterial()
    {
        if (cachedRimRockMat != null)
        {
            return cachedRimRockMat;
        }

        Shader s = Shader.Find("Gio/EarthRock");
        if (s == null)
        {
            return null;
        }

        cachedRimRockMat = new Material(s);
        cachedRimRockMat.SetFloat("_HardenProgress", 0f);
        return cachedRimRockMat;
    }

    public static Mesh GetJaggedRockMesh()
    {
        if (cachedJaggedRockMesh != null)
        {
            return cachedJaggedRockMesh;
        }

        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh baseMesh = temp.GetComponent<MeshFilter>().sharedMesh;

        Mesh rockMesh = new Mesh { name = "ProceduralJaggedRock" };
        Vector3[] verts = baseMesh.vertices;

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            float n = Mathf.Sin(v.x * 7.3f + v.y * 5.1f) * Mathf.Cos(v.z * 6.7f - v.y * 4.3f);
            float n2 = Mathf.Sin(v.y * 11.2f - v.x * 8.4f) * 0.5f;
            float displace = 1.0f + ((n + n2) * 0.16f);
            verts[i] = v * displace;
        }

        rockMesh.vertices = verts;
        rockMesh.triangles = baseMesh.triangles;
        rockMesh.uv = baseMesh.uv;
        rockMesh.RecalculateNormals();
        rockMesh.RecalculateBounds();

        Destroy(temp);
        cachedJaggedRockMesh = rockMesh;
        return cachedJaggedRockMesh;
    }
}

public class EarthHoleFade : MonoBehaviour
{
    public Transform craterQuad;
    public Transform[] rubblePieces;
    public float targetDiameter = 0.65f;
    public float fadeDuration = 4.0f;

    private float timer = 0f;
    private Material mat;
    private Vector3[] rubbleBaseScales;

    private void Start()
    {
        if (craterQuad != null)
        {
            Renderer r = craterQuad.GetComponent<Renderer>();
            if (r != null)
            {
                mat = r.material;
            }
        }

        if (rubblePieces != null)
        {
            rubbleBaseScales = new Vector3[rubblePieces.Length];
            for (int i = 0; i < rubblePieces.Length; i++)
            {
                if (rubblePieces[i] != null)
                {
                    rubbleBaseScales[i] = rubblePieces[i].localScale;
                    rubblePieces[i].localScale = Vector3.zero;
                }
            }
        }
    }

    private void Update()
    {
        timer += Time.deltaTime;

        float popT = Mathf.Clamp01(timer / 0.16f);
        float easedPop = 1f - Mathf.Pow(1f - popT, 3f);

        if (craterQuad != null)
        {
            float size = Mathf.Lerp(0.05f, targetDiameter, easedPop);
            craterQuad.localScale = new Vector3(size, size, 1f);
        }

        float fadeT = Mathf.Clamp01(timer / Mathf.Max(0.1f, fadeDuration));
        if (mat != null && mat.HasProperty("_FadeAlpha"))
        {
            mat.SetFloat("_FadeAlpha", 1f - (fadeT * fadeT));
        }

        if (rubblePieces != null && rubbleBaseScales != null)
        {
            float sinkT = Mathf.InverseLerp(0.55f, 1.0f, fadeT);
            float scaleMult = easedPop * (1f - (sinkT * sinkT));

            for (int i = 0; i < rubblePieces.Length; i++)
            {
                if (rubblePieces[i] != null)
                {
                    rubblePieces[i].localScale = rubbleBaseScales[i] * scaleMult;
                }
            }
        }

        if (timer >= fadeDuration)
        {
            Destroy(gameObject);
        }
    }
}

public class RockDebrisFade : MonoBehaviour
{
    public float lifetime = 3.0f;

    private float timer = 0f;
    private Vector3 startScale;

    private void Start()
    {
        startScale = transform.localScale;
    }

    private void Update()
    {
        timer += Time.deltaTime;
        float shrinkT = Mathf.InverseLerp(lifetime * 0.65f, lifetime, timer);
        transform.localScale = Vector3.Lerp(startScale, Vector3.zero, shrinkT * shrinkT);

        if (timer >= lifetime)
        {
            Destroy(gameObject);
        }
    }
}
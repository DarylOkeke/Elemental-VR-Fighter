using System;
using System.Collections;
using UnityEngine;

public class WaterShieldWall : MonoBehaviour, IDamageable, IShield
{
    [Header("Wide Water Shield Dimensions")]
    public float shieldWidth = 2.45f;
    public float shieldThickness = 0.24f;
    public float headClearance = 0.50f;
    public float fallbackHeight = 2.25f;
    public float horizontalFollowSpeed = 12f;

    [Header("Ball-to-Blob Morph Animation")]
    public float morphDuration = 0.18f;

    [Header("Timing & Durability")]
    public float holdTimeToFreeze = 2f;
    public float freezeAnimDuration = 0.45f;
    public float iceStayDuration = 7f;
    public float waterHealth = 100f;
    public float iceHealth = 220f;

    [Header("Water Collapse (Fast Fall on Release)")]
    public float waterFallDuration = 0.42f;

    [Header("Ice Downward Shatter")]
    public int shardColumns = 5;
    public int shardRows = 6;
    public float shardDissolveDuration = 1.6f;

    public bool IsFrozen => isFrozen;
    public bool IsEnding => isEnding;
    public event Action OnFrozenToIce;

    private GameObject owner;
    private Transform handTransform;
    private Transform headTransform;
    private Material shieldMaterialInstance;
    private Material customIceMaterial;

    private Renderer shieldRenderer;
    private BoxCollider shieldCollider;

    private bool isHeld = true;
    private bool isFrozen = false;
    private bool isEnding = false;
    private float holdTimer = 0f;
    private float currentHealth;

    private float morphTimer = 0f;
    private Vector3 orbStartPos;
    private Vector3 fullCenterPos;
    private float orbStartScale;
    private float shieldHeight;
    private float groundY;

    private Vector3 lockedForward;
    private Vector3 lockedRight;
    private float lockedForwardDist;

    private static Mesh cachedSphereMesh;
    private static Mesh cachedCubeMesh;

    public void Initialize(
        GameObject creator,
        Transform hand,
        Transform head,
        Vector3 startOrbPos,
        float startOrbScale,
        Vector3 pushedOutPos,
        Vector3 flatOutwardNormal,
        Material waterShieldMat,
        Material iceMat)
    {
        owner = creator;
        handTransform = hand;
        headTransform = head != null ? head : (Camera.main != null ? Camera.main.transform : null);
        orbStartPos = startOrbPos;
        orbStartScale = Mathf.Max(0.05f, startOrbScale);
        customIceMaterial = iceMat;
        currentHealth = waterHealth;

        flatOutwardNormal.y = 0f;
        if (flatOutwardNormal.sqrMagnitude < 0.001f)
        {
            flatOutwardNormal = Vector3.forward;
        }
        lockedForward = flatOutwardNormal.normalized;
        lockedRight = Vector3.Cross(Vector3.up, lockedForward).normalized;

        Vector3 headPos = headTransform != null ? headTransform.position : pushedOutPos - lockedForward;
        Vector3 headToShield = pushedOutPos - headPos;
        headToShield.y = 0f;
        lockedForwardDist = Mathf.Clamp(Vector3.Dot(headToShield, lockedForward), 0.35f, 0.70f);

        groundY = FindGroundY(pushedOutPos, creator);
        float topY = headTransform != null
            ? headTransform.position.y + headClearance
            : groundY + fallbackHeight;

        shieldHeight = Mathf.Max(1.45f, topY - groundY);
        fullCenterPos = ComputeHorizontalTargetPos();

        transform.position = orbStartPos;
        transform.localScale = Vector3.one * orbStartScale;
        transform.rotation = Quaternion.LookRotation(lockedForward, Vector3.up);

        BuildVisualAndCollider(waterShieldMat);
    }

    public void SetCombinedState(bool combined, bool primary, Transform otherHand)
    {
        if (isFrozen || isEnding)
        {
            return;
        }

        bool visible = !combined || primary;
        if (shieldRenderer != null)
        {
            shieldRenderer.enabled = visible;
        }
        if (shieldCollider != null)
        {
            shieldCollider.enabled = visible;
        }
    }

    private Vector3 ComputeHorizontalTargetPos()
    {
        if (headTransform == null || handTransform == null)
        {
            return fullCenterPos;
        }

        Vector3 headPos = headTransform.position;
        float lateralOffset = Vector3.Dot(handTransform.position - headPos, lockedRight);

        Vector3 targetXZ = new Vector3(headPos.x, 0f, headPos.z)
            + (lockedForward * lockedForwardDist)
            + (lockedRight * lateralOffset);

        return new Vector3(targetXZ.x, groundY + (shieldHeight * 0.5f), targetXZ.z);
    }

    private float FindGroundY(Vector3 referencePos, GameObject creator)
    {
        Vector3 rayOrigin = new Vector3(referencePos.x, referencePos.y + 0.5f, referencePos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        bool foundGround = false;
        float foundY = creator != null ? creator.transform.position.y : 0f;

        for (int i = 0; i < hits.Length; i++)
        {
            bool isSelf = creator != null && hits[i].transform.IsChildOf(creator.transform);
            if (!isSelf && hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                foundY = hits[i].point.y;
                foundGround = true;
            }
        }

        return foundGround ? foundY : (creator != null ? creator.transform.position.y : 0f);
    }

    private void BuildVisualAndCollider(Material waterShieldMat)
    {
        MeshFilter mf = gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = GetSphereMesh();

        shieldRenderer = gameObject.AddComponent<MeshRenderer>();
        if (waterShieldMat != null)
        {
            shieldMaterialInstance = new Material(waterShieldMat);
            if (shieldMaterialInstance.HasProperty("_FreezeProgress"))
            {
                shieldMaterialInstance.SetFloat("_FreezeProgress", 0f);
            }
            shieldRenderer.material = shieldMaterialInstance;
        }

        shieldCollider = gameObject.AddComponent<BoxCollider>();
        shieldCollider.size = new Vector3(0.85f, 0.95f, 0.85f);
        shieldCollider.isTrigger = false;
    }

    private void Update()
    {
        if (isEnding)
        {
            return;
        }

        if (isHeld && !isFrozen)
        {
            Vector3 desiredCenter = ComputeHorizontalTargetPos();
            fullCenterPos = Vector3.Lerp(fullCenterPos, desiredCenter, Time.deltaTime * horizontalFollowSpeed);
        }

        if (morphTimer < morphDuration)
        {
            morphTimer += Time.deltaTime;
            UpdateMorphGeometry();
        }
        else if (isHeld && !isFrozen)
        {
            transform.position = fullCenterPos;
            transform.localScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        }

        if (isHeld && !isFrozen)
        {
            holdTimer += Time.deltaTime;
            if (holdTimer >= holdTimeToFreeze)
            {
                StartFreezeAnimation();
            }
        }
    }

    private void UpdateMorphGeometry()
    {
        float t = Mathf.Clamp01(morphTimer / Mathf.Max(0.01f, morphDuration));
        float easedT = 1f - Mathf.Pow(1f - t, 3f);

        Vector3 fullScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        transform.position = Vector3.Lerp(orbStartPos, fullCenterPos, easedT);
        transform.localScale = Vector3.Lerp(Vector3.one * orbStartScale, fullScale, easedT);
    }

    private void StartFreezeAnimation()
    {
        isFrozen = true;
        if (shieldRenderer != null)
        {
            shieldRenderer.enabled = true;
        }
        if (shieldCollider != null)
        {
            shieldCollider.enabled = true;
        }
        currentHealth = iceHealth;
        OnFrozenToIce?.Invoke();
        StartCoroutine(FreezeSweepRoutine());
    }

    private IEnumerator FreezeSweepRoutine()
    {
        Vector3 baseScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        Vector3 frozenScale = new Vector3(shieldWidth * 1.05f, shieldHeight, shieldThickness * 1.15f);

        float elapsed = 0f;
        while (elapsed < freezeAnimDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, freezeAnimDuration));

            if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_FreezeProgress"))
            {
                shieldMaterialInstance.SetFloat("_FreezeProgress", t);
            }

            if (morphTimer >= morphDuration && !isEnding)
            {
                transform.localScale = Vector3.Lerp(baseScale, frozenScale, t * t * (3f - 2f * t));
            }
            yield return null;
        }

        if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_FreezeProgress"))
        {
            shieldMaterialInstance.SetFloat("_FreezeProgress", 1f);
        }

        if (customIceMaterial != null && shieldRenderer != null)
        {
            shieldRenderer.sharedMaterial = customIceMaterial;
        }
    }

    public void ReleaseShield()
    {
        if (!isHeld)
        {
            return;
        }
        isHeld = false;

        if (shieldRenderer != null)
        {
            shieldRenderer.enabled = true;
        }
        if (shieldCollider != null)
        {
            shieldCollider.enabled = true;
        }

        if (isEnding)
        {
            return;
        }

        if (isFrozen)
        {
            StartCoroutine(IceLifetimeRoutine());
        }
        else
        {
            StartCoroutine(WaterCollapseRoutine());
        }
    }

    private IEnumerator IceLifetimeRoutine()
    {
        yield return new WaitForSeconds(iceStayDuration);
        if (!isEnding)
        {
            ShatterDownwards();
        }
    }

    private IEnumerator WaterCollapseRoutine()
    {
        if (isEnding)
        {
            yield break;
        }
        isEnding = true;
        if (shieldCollider != null)
        {
            shieldCollider.enabled = false;
        }

        Vector3 startScale = transform.localScale;
        float bottomY = transform.position.y - (startScale.y * 0.5f);
        float elapsed = 0f;

        while (elapsed < waterFallDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, waterFallDuration));
            float fallT = t * t;

            float newHeight = Mathf.Lerp(startScale.y, 0.02f, fallT);
            float newWidth = Mathf.Lerp(startScale.x, startScale.x * 1.15f, fallT);
            float newThick = Mathf.Lerp(startScale.z, 0.02f, fallT);

            transform.localScale = new Vector3(newWidth, newHeight, newThick);
            transform.position = new Vector3(
                transform.position.x,
                bottomY + (newHeight * 0.5f),
                transform.position.z
            );

            yield return null;
        }

        Destroy(gameObject);
    }

    private void ShatterDownwards()
    {
        if (isEnding)
        {
            return;
        }
        isEnding = true;

        Material shardMat = customIceMaterial != null ? customIceMaterial : shieldMaterialInstance;
        Vector3 wallScale = transform.localScale;
        Mesh cubeMesh = GetCubeMesh();

        float cellW = wallScale.x / Mathf.Max(1, shardColumns);
        float cellH = wallScale.y / Mathf.Max(1, shardRows);

        for (int x = 0; x < shardColumns; x++)
        {
            for (int y = 0; y < shardRows; y++)
            {
                float normX = ((x + 0.5f) / shardColumns) * 2f - 1f;
                float normY = ((y + 0.5f) / shardRows) * 2f - 1f;

                if ((normX * normX) + (normY * normY) <= 1.05f)
                {
                    Vector3 localOffset = new Vector3(
                        normX * (wallScale.x * 0.48f),
                        normY * (wallScale.y * 0.48f),
                        0f
                    );
                    Vector3 worldPos = transform.position + (transform.rotation * localOffset);

                    GameObject shard = new GameObject("IceShard");
                    shard.transform.position = worldPos;
                    shard.transform.rotation = transform.rotation * Quaternion.Euler(
                        UnityEngine.Random.Range(-15f, 15f),
                        UnityEngine.Random.Range(-15f, 15f),
                        UnityEngine.Random.Range(-15f, 15f)
                    );

                    shard.transform.localScale = new Vector3(
                        cellW * UnityEngine.Random.Range(0.5f, 0.85f),
                        cellH * UnityEngine.Random.Range(0.5f, 0.85f),
                        wallScale.z * UnityEngine.Random.Range(0.35f, 0.65f)
                    );

                    MeshFilter mf = shard.AddComponent<MeshFilter>();
                    mf.sharedMesh = cubeMesh;

                    MeshRenderer mr = shard.AddComponent<MeshRenderer>();
                    if (shardMat != null)
                    {
                        mr.sharedMaterial = shardMat;
                    }

                    Rigidbody rb = shard.AddComponent<Rigidbody>();
                    rb.mass = 0.3f;
                    rb.useGravity = true;

                    Vector3 downwardDrop = Vector3.down * UnityEngine.Random.Range(0.4f, 1.3f)
                        + transform.right * UnityEngine.Random.Range(-0.15f, 0.15f)
                        + transform.forward * UnityEngine.Random.Range(-0.15f, 0.15f);
                    rb.AddForce(downwardDrop, ForceMode.Impulse);
                    rb.AddTorque(UnityEngine.Random.insideUnitSphere * 1.5f, ForceMode.Impulse);

                    IceShardDissolve dissolver = shard.AddComponent<IceShardDissolve>();
                    dissolver.dissolveDuration = shardDissolveDuration * UnityEngine.Random.Range(0.8f, 1.2f);
                }
            }
        }

        Destroy(gameObject);
    }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        if (attacker == owner || isEnding)
        {
            return;
        }

        currentHealth -= damage;
        if (currentHealth <= 0f)
        {
            if (isFrozen)
            {
                ShatterDownwards();
            }
            else
            {
                StartCoroutine(WaterCollapseRoutine());
            }
        }
    }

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

    private static Mesh GetCubeMesh()
    {
        if (cachedCubeMesh == null)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cachedCubeMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
        }
        return cachedCubeMesh;
    }
}

public class IceShardDissolve : MonoBehaviour
{
    public float dissolveDuration = 1.6f;

    private float timer = 0f;
    private Vector3 initialScale;

    private void Start()
    {
        initialScale = transform.localScale;
    }

    private void Update()
    {
        timer += Time.deltaTime;
        float t = Mathf.Clamp01(timer / Mathf.Max(0.05f, dissolveDuration));

        float shrinkT = Mathf.InverseLerp(0.35f, 1f, t);
        transform.localScale = Vector3.Lerp(initialScale, Vector3.zero, shrinkT * shrinkT);

        if (t >= 1f)
        {
            Destroy(gameObject);
        }
    }
}
using System;
using System.Collections;
using UnityEngine;

public class AirShieldWall : MonoBehaviour, IDamageable, IShield
{
    [Header("Wide Air Shield Dimensions")]
    public float shieldWidth = 2.45f;
    public float shieldThickness = 0.26f;
    public float headClearance = 0.50f;
    public float fallbackHeight = 2.25f;
    public float horizontalFollowSpeed = 12f;

    [Header("Ball-to-Shield Morph Animation")]
    public float morphDuration = 0.18f;

    [Header("Timing & Durability")]
    public float holdTimeToHarden = 2f;
    public float hardenAnimDuration = 0.50f;
    public float cloudPuffScaleMultiplier = 1.12f;
    public float cloudStayDuration = 7f;
    public float airHealth = 90f;
    public float cloudHealth = 220f;

    [Header("Dissipate Animations")]
    public float airFadeDuration = 0.32f;
    public float cloudDissipateDuration = 0.95f;

    public bool IsCloudHardened => isCloudHardened;
    public bool IsEnding => isEnding;
    public event Action OnHardenedToCloud;

    private GameObject owner;
    private Transform handTransform;
    private Transform headTransform;
    private Material shieldMaterialInstance;
    private Material customCloudMaterial;

    private Renderer shieldRenderer;
    private BoxCollider shieldCollider;

    private bool isHeld = true;
    private bool isCloudHardened = false;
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

    public void Initialize(
        GameObject creator,
        Transform hand,
        Transform head,
        Vector3 startOrbPos,
        float startOrbScale,
        Vector3 pushedOutPos,
        Vector3 flatOutwardNormal,
        Material airShieldMat,
        Material cloudMat)
    {
        owner = creator;
        handTransform = hand;
        headTransform = head != null ? head : (Camera.main != null ? Camera.main.transform : null);
        orbStartPos = startOrbPos;
        orbStartScale = Mathf.Max(0.05f, startOrbScale);
        customCloudMaterial = cloudMat;
        currentHealth = airHealth;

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

        BuildVisualAndCollider(airShieldMat);
    }

    public void SetCombinedState(bool combined, bool primary, Transform otherHand)
    {
        if (isCloudHardened || isEnding)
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

    private void BuildVisualAndCollider(Material airShieldMat)
    {
        MeshFilter mf = gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = GetSphereMesh();

        shieldRenderer = gameObject.AddComponent<MeshRenderer>();
        if (airShieldMat != null)
        {
            shieldMaterialInstance = new Material(airShieldMat);
            if (shieldMaterialInstance.HasProperty("_CloudProgress"))
            {
                shieldMaterialInstance.SetFloat("_CloudProgress", 0f);
            }
            if (shieldMaterialInstance.HasProperty("_FadeAlpha"))
            {
                shieldMaterialInstance.SetFloat("_FadeAlpha", 1f);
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

        if (isHeld && !isCloudHardened)
        {
            Vector3 desiredCenter = ComputeHorizontalTargetPos();
            fullCenterPos = Vector3.Lerp(fullCenterPos, desiredCenter, Time.deltaTime * horizontalFollowSpeed);
        }

        if (morphTimer < morphDuration)
        {
            morphTimer += Time.deltaTime;
            UpdateMorphGeometry();
        }
        else if (isHeld && !isCloudHardened)
        {
            transform.position = fullCenterPos;
            transform.localScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        }

        if (isHeld && !isCloudHardened)
        {
            holdTimer += Time.deltaTime;
            if (holdTimer >= holdTimeToHarden)
            {
                StartCloudHardenAnimation();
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

    private void StartCloudHardenAnimation()
    {
        isCloudHardened = true;
        if (shieldRenderer != null)
        {
            shieldRenderer.enabled = true;
        }
        if (shieldCollider != null)
        {
            shieldCollider.enabled = true;
        }
        currentHealth = cloudHealth;
        OnHardenedToCloud?.Invoke();
        StartCoroutine(CloudHardenSweepRoutine());
    }

    private IEnumerator CloudHardenSweepRoutine()
    {
        Vector3 baseScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        Vector3 cloudScale = new Vector3(
            shieldWidth * cloudPuffScaleMultiplier,
            shieldHeight,
            shieldThickness * (cloudPuffScaleMultiplier * 1.15f)
        );

        float elapsed = 0f;
        while (elapsed < hardenAnimDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, hardenAnimDuration));
            float smoothT = t * t * (3f - 2f * t);

            if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_CloudProgress"))
            {
                shieldMaterialInstance.SetFloat("_CloudProgress", smoothT);
            }

            if (morphTimer >= morphDuration && !isEnding)
            {
                transform.localScale = Vector3.Lerp(baseScale, cloudScale, smoothT);
            }

            yield return null;
        }

        if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_CloudProgress"))
        {
            shieldMaterialInstance.SetFloat("_CloudProgress", 1f);
        }

        if (customCloudMaterial != null && shieldRenderer != null)
        {
            shieldRenderer.sharedMaterial = customCloudMaterial;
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

        if (isCloudHardened)
        {
            StartCoroutine(CloudLifetimeRoutine());
        }
        else
        {
            StartCoroutine(AirDissipateRoutine());
        }
    }

    private IEnumerator CloudLifetimeRoutine()
    {
        yield return new WaitForSeconds(cloudStayDuration);
        if (!isEnding)
        {
            StartCoroutine(CloudDissipateRoutine());
        }
    }

    private IEnumerator AirDissipateRoutine()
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
        float elapsed = 0f;

        while (elapsed < airFadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, airFadeDuration));

            transform.localScale = Vector3.Lerp(startScale, startScale * 1.18f, t);
            if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_FadeAlpha"))
            {
                shieldMaterialInstance.SetFloat("_FadeAlpha", 1f - t);
            }
            yield return null;
        }

        Destroy(gameObject);
    }

    private IEnumerator CloudDissipateRoutine()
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
        Vector3 startPos = transform.position;
        float elapsed = 0f;

        while (elapsed < cloudDissipateDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, cloudDissipateDuration));
            float smoothT = t * t * (3f - 2f * t);

            transform.position = startPos + Vector3.up * (0.25f * smoothT);
            transform.localScale = Vector3.Lerp(startScale, startScale * 1.25f, smoothT);

            if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_FadeAlpha"))
            {
                shieldMaterialInstance.SetFloat("_FadeAlpha", 1f - smoothT);
            }
            yield return null;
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
            if (isCloudHardened)
            {
                StartCoroutine(CloudDissipateRoutine());
            }
            else
            {
                StartCoroutine(AirDissipateRoutine());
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
}
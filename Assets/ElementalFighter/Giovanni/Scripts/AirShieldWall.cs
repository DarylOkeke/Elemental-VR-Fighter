using System;
using System.Collections;
using UnityEngine;

public class AirShieldWall : MonoBehaviour, IDamageable
{
    [Header("Rounded Shield Dimensions (Head to Toe)")]
    public float shieldWidth = 1.45f;
    public float shieldThickness = 0.26f;
    public float headClearance = 0.55f;
    public float fallbackHeight = 2.35f;

    [Header("Ball-to-Shield Morph Animation")]
    public float morphDuration = 0.22f;

    [Header("Timing & Durability")]
    public float holdTimeToHarden = 2f;
    [Tooltip("How long (seconds) the cloud harden sweep animation takes.")]
    public float hardenAnimDuration = 0.50f;
    [Tooltip("Extra billowy puff expansion when hardened into a cloud.")]
    public float cloudPuffScaleMultiplier = 1.12f;
    public float cloudStayDuration = 7f;
    public float airHealth = 45f;
    public float cloudHealth = 140f;

    [Header("Dissipate Animations")]
    public float airFadeDuration = 0.32f;
    public float cloudDissipateDuration = 0.95f;

    public bool IsCloudHardened => isCloudHardened;
    public event Action OnHardenedToCloud;

    private GameObject owner;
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

    private static Mesh cachedSphereMesh;

    public void Initialize(
        GameObject creator,
        Transform hand,
        Vector3 startOrbPos,
        float startOrbScale,
        Vector3 pushedOutPos,
        Vector3 flatOutwardNormal,
        Material airShieldMat,
        Material cloudMat)
    {
        owner = creator;
        orbStartPos = startOrbPos;
        orbStartScale = Mathf.Max(0.05f, startOrbScale);
        customCloudMaterial = cloudMat;
        currentHealth = airHealth;

        float groundY = FindGroundY(pushedOutPos, creator);

        float topY = Camera.main != null
            ? Camera.main.transform.position.y + headClearance
            : groundY + fallbackHeight;

        shieldHeight = Mathf.Max(1.45f, topY - groundY);
        fullCenterPos = new Vector3(
            pushedOutPos.x,
            groundY + (shieldHeight * 0.5f),
            pushedOutPos.z
        );

        transform.position = orbStartPos;
        transform.localScale = Vector3.one * orbStartScale;

        flatOutwardNormal.y = 0f;
        if (flatOutwardNormal.sqrMagnitude < 0.001f) flatOutwardNormal = Vector3.forward;
        transform.rotation = Quaternion.LookRotation(flatOutwardNormal.normalized, Vector3.up);

        BuildVisualAndCollider(airShieldMat);
    }

    private float FindGroundY(Vector3 referencePos, GameObject creator)
    {
        Vector3 rayOrigin = new Vector3(referencePos.x, referencePos.y + 0.5f, referencePos.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        bool foundGround = false;
        float groundY = creator != null ? creator.transform.position.y : 0f;

        for (int i = 0; i < hits.Length; i++)
        {
            if (creator != null && hits[i].transform.IsChildOf(creator.transform)) continue;

            if (hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                groundY = hits[i].point.y;
                foundGround = true;
            }
        }

        return foundGround ? groundY : (creator != null ? creator.transform.position.y : 0f);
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
        if (isEnding) return;

        if (morphTimer < morphDuration)
        {
            morphTimer += Time.deltaTime;
            UpdateMorphGeometry();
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
        if (!isHeld) return;
        isHeld = false;

        if (isEnding) return;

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
        if (isEnding) yield break;
        isEnding = true;
        if (shieldCollider != null) shieldCollider.enabled = false;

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
        if (isEnding) yield break;
        isEnding = true;
        if (shieldCollider != null) shieldCollider.enabled = false;

        Vector3 startScale = transform.localScale;
        Vector3 startPos = transform.position;
        float elapsed = 0f;

        while (elapsed < cloudDissipateDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, cloudDissipateDuration));
            float smoothT = t * t * (3f - 2f * t);

            // Drift slightly upward and puff outward as the cloud fades away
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
        if (attacker == owner || isEnding) return;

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
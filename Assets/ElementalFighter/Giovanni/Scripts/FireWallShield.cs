using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public class FireWallShield : MonoBehaviour, IDamageable, IShield
{
    [Header("Wide Oval Fire Glass Dimensions")]
    public float shieldWidth = 2.45f;
    public float shieldThickness = 0.24f;
    public float headClearance = 0.50f;
    public float fallbackHeight = 2.25f;
    public float horizontalFollowSpeed = 12f;

    [Header("Orb-to-Shield Morph Animation")]
    public float morphDuration = 0.18f;
    public float defaultOrbScale = 0.22f;

    [Header("Timing & Durability")]
    public float holdTimeToLock = 2f;
    public float pulseDuration = 0.38f;
    public float lockedStayDuration = 7f;
    public float wallHealth = 120f;
    public float hardenedWallHealth = 240f;

    [Header("Fire Glass Dissolve")]
    public float dissolveDuration = 0.65f;
    public int ashBurstCount = 45;

    public bool IsLockedWall => isLockedWall;
    public bool IsEnding => isEnding;
    public event Action OnFireWallLocked;

    private GameObject owner;
    private Transform handTransform;
    private Transform headTransform;
    private Material shieldMaterialInstance;
    private Material customMoltenMaterial;

    private Renderer shieldRenderer;
    private BoxCollider shieldCollider;

    private bool isHeld = true;
    private bool isLockedWall = false;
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
    private static Texture2D cachedSoftPuffTex;
    private static Material cachedAshMat;

    public void Initialize(
        GameObject creator,
        Transform hand,
        Transform head,
        Vector3 startOrbPos,
        Vector3 pushedOutPos,
        Vector3 flatOutwardNormal,
        Material fireWallMat,
        Material moltenMat = null)
    {
        owner = creator;
        handTransform = hand;
        headTransform = head != null ? head : (Camera.main != null ? Camera.main.transform : null);
        orbStartPos = startOrbPos;
        orbStartScale = Mathf.Max(0.05f, defaultOrbScale);
        customMoltenMaterial = moltenMat;
        currentHealth = wallHealth;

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

        BuildVisualAndCollider(fireWallMat);
    }

    public void SetCombinedState(bool combined, bool primary, Transform otherHand)
    {
        if (isLockedWall || isEnding)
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

    private void BuildVisualAndCollider(Material fireWallMat)
    {
        MeshFilter mf = gameObject.AddComponent<MeshFilter>();
        mf.sharedMesh = GetSphereMesh();

        shieldRenderer = gameObject.AddComponent<MeshRenderer>();
        shieldRenderer.shadowCastingMode = ShadowCastingMode.Off;

        if (fireWallMat != null)
        {
            shieldMaterialInstance = new Material(fireWallMat);
        }
        else
        {
            Shader fireGlassShader = Shader.Find("Gio/FireGlassShield");
            if (fireGlassShader != null)
            {
                shieldMaterialInstance = new Material(fireGlassShader);
            }
            else
            {
                shieldMaterialInstance = CreateFallbackFireGlassMaterial();
            }
        }

        if (shieldMaterialInstance != null)
        {
            if (shieldMaterialInstance.HasProperty("_DissolveProgress"))
            {
                shieldMaterialInstance.SetFloat("_DissolveProgress", 0f);
            }
            if (shieldMaterialInstance.HasProperty("_PulseGlow"))
            {
                shieldMaterialInstance.SetFloat("_PulseGlow", 0f);
            }
            shieldRenderer.material = shieldMaterialInstance;
        }

        shieldCollider = gameObject.AddComponent<BoxCollider>();
        shieldCollider.size = new Vector3(0.85f, 0.95f, 0.85f);
        shieldCollider.isTrigger = false;
    }

    private Material CreateFallbackFireGlassMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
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

        Color glassOrange = new Color(1.0f, 0.36f, 0.05f, 0.42f);
        mat.SetColor("_BaseColor", glassOrange);
        mat.color = glassOrange;
        return mat;
    }

    private void Update()
    {
        if (isEnding)
        {
            return;
        }

        if (isHeld && !isLockedWall)
        {
            Vector3 desiredCenter = ComputeHorizontalTargetPos();
            fullCenterPos = Vector3.Lerp(fullCenterPos, desiredCenter, Time.deltaTime * horizontalFollowSpeed);
        }

        if (morphTimer < morphDuration)
        {
            morphTimer += Time.deltaTime;
            UpdateMorphGeometry();
        }
        else if (isHeld && !isLockedWall)
        {
            transform.position = fullCenterPos;
            transform.localScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        }

        if (isHeld && !isLockedWall)
        {
            holdTimer += Time.deltaTime;
            if (holdTimer >= holdTimeToLock)
            {
                StartSolidifyPulse();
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

    private void StartSolidifyPulse()
    {
        isLockedWall = true;
        currentHealth = hardenedWallHealth;

        if (shieldRenderer != null)
        {
            shieldRenderer.enabled = true;
        }
        if (shieldCollider != null)
        {
            shieldCollider.enabled = true;
        }

        OnFireWallLocked?.Invoke();
        StartCoroutine(SolidifyPulseRoutine());
    }

    private IEnumerator SolidifyPulseRoutine()
    {
        Vector3 baseScale = new Vector3(shieldWidth, shieldHeight, shieldThickness);
        Vector3 peakScale = new Vector3(shieldWidth * 1.08f, shieldHeight * 1.04f, shieldThickness * 1.18f);

        float elapsed = 0f;
        while (elapsed < pulseDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, pulseDuration));
            float wave = Mathf.Sin(t * Mathf.PI);

            if (morphTimer >= morphDuration && !isEnding)
            {
                transform.localScale = Vector3.Lerp(baseScale, peakScale, wave);
            }

            if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_PulseGlow"))
            {
                shieldMaterialInstance.SetFloat("_PulseGlow", wave);
            }

            yield return null;
        }

        if (!isEnding)
        {
            transform.localScale = baseScale;
        }
        if (shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_PulseGlow"))
        {
            shieldMaterialInstance.SetFloat("_PulseGlow", 0f);
        }
        if (customMoltenMaterial != null && shieldRenderer != null)
        {
            shieldMaterialInstance = new Material(customMoltenMaterial);
            shieldRenderer.material = shieldMaterialInstance;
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

        if (isLockedWall)
        {
            StartCoroutine(LockedLifetimeRoutine());
        }
        else
        {
            StartCoroutine(DissolveAwayRoutine());
        }
    }

    private IEnumerator LockedLifetimeRoutine()
    {
        yield return new WaitForSeconds(lockedStayDuration);
        if (!isEnding)
        {
            StartCoroutine(DissolveAwayRoutine());
        }
    }

    private IEnumerator DissolveAwayRoutine()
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

        SpawnRisingAshes();

        Vector3 startScale = transform.localScale;
        Vector3 startPos = transform.position;
        Color startColor = Color.white;
        bool hasBaseColor = shieldMaterialInstance != null && shieldMaterialInstance.HasProperty("_BaseColor");
        if (hasBaseColor)
        {
            startColor = shieldMaterialInstance.GetColor("_BaseColor");
        }

        float elapsed = 0f;
        while (elapsed < dissolveDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, dissolveDuration));
            float smoothT = t * t * (3f - 2f * t);

            transform.position = startPos + (Vector3.up * (0.22f * smoothT));
            transform.localScale = Vector3.Lerp(startScale, startScale * 1.08f, smoothT);

            if (shieldMaterialInstance != null)
            {
                if (shieldMaterialInstance.HasProperty("_DissolveProgress"))
                {
                    shieldMaterialInstance.SetFloat("_DissolveProgress", smoothT);
                }
                else if (hasBaseColor)
                {
                    Color faded = startColor;
                    faded.a = startColor.a * (1f - smoothT);
                    shieldMaterialInstance.SetColor("_BaseColor", faded);
                    shieldMaterialInstance.color = faded;
                }
            }

            yield return null;
        }

        Destroy(gameObject);
    }

    private void SpawnRisingAshes()
    {
        GameObject ashObj = new GameObject("VFX_FireGlassAshes");
        ashObj.transform.position = transform.position;
        ashObj.transform.rotation = transform.rotation;

        ParticleSystem ps = ashObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 1.6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.50f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.032f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.30f;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)ashBurstCount) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(transform.localScale.x * 0.78f, transform.localScale.y * 0.82f, 0.16f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(0.65f, 1.45f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.28f;
        noise.frequency = 1.5f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1.0f, 0.52f, 0.10f), 0f),
                new GradientColorKey(new Color(0.25f, 0.16f, 0.14f), 0.45f),
                new GradientColorKey(new Color(0.14f, 0.13f, 0.13f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.90f, 0f),
                new GradientAlphaKey(0.55f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = grad;

        ParticleSystemRenderer psr = ashObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetAshMaterial();

        ps.Play();
        Destroy(ashObj, 2.0f);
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
            StartCoroutine(DissolveAwayRoutine());
        }
    }

    private void OnDestroy()
    {
        if (shieldMaterialInstance != null)
        {
            Destroy(shieldMaterialInstance);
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

    private static Material GetAshMaterial()
    {
        if (cachedAshMat != null)
        {
            return cachedAshMat;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        cachedAshMat = new Material(shader);
        cachedAshMat.SetFloat("_Surface", 1f);
        cachedAshMat.SetFloat("_Blend", 0f);
        cachedAshMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        cachedAshMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cachedAshMat.SetInt("_ZWrite", 0);
        cachedAshMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cachedAshMat.renderQueue = (int)RenderQueue.Transparent;

        Texture2D tex = GetSoftPuffTexture();
        cachedAshMat.SetTexture("_BaseMap", tex);
        cachedAshMat.mainTexture = tex;
        return cachedAshMat;
    }

    private static Texture2D GetSoftPuffTexture()
    {
        if (cachedSoftPuffTex != null)
        {
            return cachedSoftPuffTex;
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
        cachedSoftPuffTex = tex;
        return cachedSoftPuffTex;
    }
}
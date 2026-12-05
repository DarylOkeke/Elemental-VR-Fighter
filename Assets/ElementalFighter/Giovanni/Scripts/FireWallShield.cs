using System;
using System.Collections;
using UnityEngine;

public class FireWallShield : MonoBehaviour, IDamageable
{
    [Header("Fire Wall Dimensions (Thick Bottom, Slim Top)")]
    public float wallWidth = 2.25f;
    public float wallThickness = 0.52f;
    public float headClearance = 1.65f;
    public float fallbackHeight = 3.5f;
    public float riseDuration = 0.22f;

    [Header("Timing & Durability")]
    public float holdTimeToLock = 2f;
    public float lockedStayDuration = 7f;
    public float wallHealth = 110f;

    [Header("Dissolve Into Rising Ashes")]
    public float dissolveDuration = 0.55f;
    public int ashBurstCount = 90;

    public bool IsLockedWall => isLockedWall;
    public event Action OnFireWallLocked;

    private GameObject owner;
    private Transform handTransform;
    private Material wallMaterialInstance;

    private Renderer wallRenderer;
    private BoxCollider wallCollider;

    private GameObject beamObj;
    private LineRenderer handFlameBeam;
    private ParticleSystem handFlamePlumes;
    private ParticleSystem wallFlameParticles;

    private bool isHeld = true;
    private bool isLockedWall = false;
    private bool isEnding = false;
    private float holdTimer = 0f;
    private float currentHealth;

    private float riseTimer = 0f;
    private float groundY = 0f;
    private float targetHeight = 3.4f;
    private Vector3 wallBasePos;

    private static Mesh cachedLayeredWallMesh;
    private static Material cachedFirePuffMat;
    private static Material cachedFireBeamMat;
    private static Material cachedAshMat;

    public void Initialize(
        GameObject creator,
        Transform hand,
        Vector3 pushedOutPos,
        Vector3 flatOutwardNormal,
        Material fireWallMat)
    {
        owner = creator;
        handTransform = hand;
        currentHealth = wallHealth;

        groundY = FindGroundY(pushedOutPos, creator);
        float topY = Camera.main != null
            ? Camera.main.transform.position.y + headClearance
            : groundY + fallbackHeight;

        targetHeight = Mathf.Max(3.0f, topY - groundY);
        wallBasePos = new Vector3(pushedOutPos.x, groundY, pushedOutPos.z);

        flatOutwardNormal.y = 0f;
        if (flatOutwardNormal.sqrMagnitude < 0.001f)
        {
            flatOutwardNormal = Vector3.forward;
        }
        transform.rotation = Quaternion.LookRotation(flatOutwardNormal.normalized, Vector3.up);
        transform.position = wallBasePos;
        transform.localScale = new Vector3(wallWidth, 0.05f, wallThickness);

        BuildVisualAndCollider(fireWallMat);
        SetupWallFlames();
        SetupHandFlameStream();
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
        mf.sharedMesh = GetLayeredWallMesh();

        wallRenderer = gameObject.AddComponent<MeshRenderer>();
        wallRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        if (fireWallMat != null)
        {
            wallMaterialInstance = new Material(fireWallMat);
        }
        else
        {
            Shader fallbackShader = Shader.Find("Gio/FireWall");
            if (fallbackShader != null)
            {
                wallMaterialInstance = new Material(fallbackShader);
            }
        }

        if (wallMaterialInstance != null)
        {
            if (wallMaterialInstance.HasProperty("_BurnFade"))
            {
                wallMaterialInstance.SetFloat("_BurnFade", 1f);
            }
            wallRenderer.material = wallMaterialInstance;
        }

        wallCollider = gameObject.AddComponent<BoxCollider>();
        wallCollider.size = new Vector3(0.78f, 0.82f, 0.85f);
        wallCollider.center = new Vector3(0f, -0.06f, 0f);
        wallCollider.isTrigger = false;
    }

    private void Update()
    {
        if (isEnding)
        {
            return;
        }

        if (riseTimer < riseDuration)
        {
            riseTimer += Time.deltaTime;
            float t = Mathf.Clamp01(riseTimer / Mathf.Max(0.02f, riseDuration));
            float easedT = 1f - Mathf.Pow(1f - t, 3f);

            float currentHeight = Mathf.Lerp(0.05f, targetHeight, easedT);
            transform.localScale = new Vector3(wallWidth, currentHeight, wallThickness);
            transform.position = new Vector3(wallBasePos.x, groundY + (currentHeight * 0.5f), wallBasePos.z);
        }

        if (isHeld)
        {
            UpdateHandFlameStream();

            if (!isLockedWall)
            {
                holdTimer += Time.deltaTime;
                if (holdTimer >= holdTimeToLock)
                {
                    isLockedWall = true;
                    OnFireWallLocked?.Invoke();
                }
            }
        }
    }

    private void SetupHandFlameStream()
    {
        if (handTransform == null)
        {
            return;
        }

        beamObj = new GameObject("VFX_HandToWallFlameBeam");
        beamObj.transform.position = handTransform.position;

        handFlameBeam = beamObj.AddComponent<LineRenderer>();
        handFlameBeam.positionCount = 14;
        handFlameBeam.useWorldSpace = true;
        handFlameBeam.numCornerVertices = 4;
        handFlameBeam.numCapVertices = 4;
        handFlameBeam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        handFlameBeam.receiveShadows = false;
        handFlameBeam.textureMode = LineTextureMode.Stretch;

        AnimationCurve widthCurve = new AnimationCurve();
        widthCurve.AddKey(0f, 0.16f);
        widthCurve.AddKey(0.45f, 0.30f);
        widthCurve.AddKey(1f, 0.48f);
        handFlameBeam.widthCurve = widthCurve;

        Gradient beamGrad = new Gradient();
        beamGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1.0f, 0.95f, 0.65f), 0f),
                new GradientColorKey(new Color(1.0f, 0.50f, 0.06f), 0.55f),
                new GradientColorKey(new Color(0.90f, 0.18f, 0.02f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.90f, 0.7f),
                new GradientAlphaKey(0.25f, 1f)
            }
        );
        handFlameBeam.colorGradient = beamGrad;
        handFlameBeam.sharedMaterial = GetFireBeamMaterial();

        handFlamePlumes = beamObj.AddComponent<ParticleSystem>();
        var main = handFlamePlumes.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.28f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.6f, 5.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        var emission = handFlamePlumes.emission;
        emission.rateOverTime = 85f;

        var shape = handFlamePlumes.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 11f;
        shape.radius = 0.06f;

        var colorOverLife = handFlamePlumes.colorOverLifetime;
        colorOverLife.enabled = true;
        Gradient plumeGrad = new Gradient();
        plumeGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.96f, 0.62f), 0f),
                new GradientColorKey(new Color(1f, 0.42f, 0.04f), 0.55f),
                new GradientColorKey(new Color(0.75f, 0.08f, 0.01f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.85f, 0.6f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLife.color = plumeGrad;

        var sizeOverLife = handFlamePlumes.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.55f));

        ParticleSystemRenderer psr = beamObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetFirePuffMaterial();

        UpdateHandFlameStream();
    }

    private void UpdateHandFlameStream()
    {
        if (beamObj == null || handTransform == null)
        {
            return;
        }

        Vector3 startPos = handTransform.position;
        Vector3 endPos = new Vector3(wallBasePos.x, groundY + (targetHeight * 0.32f), wallBasePos.z);
        Vector3 dir = endPos - startPos;
        float dist = dir.magnitude;

        beamObj.transform.position = startPos;
        if (dist > 0.01f)
        {
            Vector3 forward = dir / dist;
            beamObj.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            if (handFlamePlumes != null)
            {
                var main = handFlamePlumes.main;
                float speed = Mathf.Clamp(dist / 0.16f, 3.0f, 8.5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.85f, speed * 1.15f);
            }

            if (handFlameBeam != null)
            {
                int count = handFlameBeam.positionCount;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / (count - 1);
                    Vector3 pos = Vector3.Lerp(startPos, endPos, t);

                    float arch = Mathf.Sin(t * Mathf.PI);
                    float waveX = Mathf.Sin(t * 7f - Time.time * 16f) * 0.045f * arch;
                    float waveY = Mathf.Cos(t * 6f - Time.time * 13f) * 0.045f * arch;

                    pos += (right * waveX) + (Vector3.up * waveY);
                    handFlameBeam.SetPosition(i, pos);
                }
            }
        }
    }

    private void StopHandFlameStream()
    {
        if (beamObj == null)
        {
            return;
        }

        if (handFlameBeam != null)
        {
            handFlameBeam.enabled = false;
        }

        if (handFlamePlumes != null)
        {
            var emission = handFlamePlumes.emission;
            emission.enabled = false;
        }

        Destroy(beamObj, 0.35f);
        beamObj = null;
        handFlameBeam = null;
        handFlamePlumes = null;
    }

    private void SetupWallFlames()
    {
        GameObject flameObj = new GameObject("VFX_FireWallFlames");
        flameObj.transform.position = new Vector3(wallBasePos.x, groundY + 0.15f, wallBasePos.z);
        flameObj.transform.rotation = transform.rotation;
        flameObj.transform.SetParent(transform, true);

        wallFlameParticles = flameObj.AddComponent<ParticleSystem>();
        var main = wallFlameParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 4.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.48f, 0.85f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.55f;

        var emission = wallFlameParticles.emission;
        emission.rateOverTime = 82f;

        var shape = wallFlameParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(wallWidth * 0.80f, 0.14f, wallThickness * 0.85f);
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var noise = wallFlameParticles.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 1.8f;

        var sizeOverLife = wallFlameParticles.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.95f, 1f, 0.12f));

        var colorOverLife = wallFlameParticles.colorOverLifetime;
        colorOverLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.94f, 0.56f), 0f),
                new GradientColorKey(new Color(1f, 0.42f, 0.04f), 0.48f),
                new GradientColorKey(new Color(0.55f, 0.06f, 0.01f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.18f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLife.color = grad;

        ParticleSystemRenderer psr = flameObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetFirePuffMaterial();
    }

    public void ReleaseShield()
    {
        if (!isHeld)
        {
            return;
        }

        isHeld = false;
        StopHandFlameStream();

        if (isEnding)
        {
            return;
        }

        if (isLockedWall)
        {
            StartCoroutine(LockedWallLifetimeRoutine());
        }
        else
        {
            StartCoroutine(DissolveIntoAshesRoutine());
        }
    }

    private IEnumerator LockedWallLifetimeRoutine()
    {
        yield return new WaitForSeconds(lockedStayDuration);
        if (!isEnding)
        {
            StartCoroutine(DissolveIntoAshesRoutine());
        }
    }

    private IEnumerator DissolveIntoAshesRoutine()
    {
        if (isEnding)
        {
            yield break;
        }

        isEnding = true;
        StopHandFlameStream();

        if (wallCollider != null)
        {
            wallCollider.enabled = false;
        }

        if (wallFlameParticles != null)
        {
            var em = wallFlameParticles.emission;
            em.enabled = false;
        }

        SpawnRisingAshCloud();

        float elapsed = 0f;
        Vector3 startScale = transform.localScale;

        while (elapsed < dissolveDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, dissolveDuration));

            if (wallMaterialInstance != null && wallMaterialInstance.HasProperty("_BurnFade"))
            {
                wallMaterialInstance.SetFloat("_BurnFade", 1f - t);
            }

            float newHeight = Mathf.Lerp(startScale.y, startScale.y * 0.72f, t);
            transform.localScale = new Vector3(startScale.x, newHeight, startScale.z);
            yield return null;
        }

        Destroy(gameObject);
    }

    private void SpawnRisingAshCloud()
    {
        GameObject ashObj = new GameObject("VFX_FireWallAshes");
        ashObj.transform.position = transform.position;
        ashObj.transform.rotation = transform.rotation;

        ParticleSystem ps = ashObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 2.6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
        main.gravityModifier = -0.35f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)ashBurstCount) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(transform.localScale.x * 0.75f, transform.localScale.y * 0.85f, transform.localScale.z);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(0.9f, 2.0f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.48f;
        noise.frequency = 1.4f;

        var colorOverLife = ps.colorOverLifetime;
        colorOverLife.enabled = true;
        Gradient ashGrad = new Gradient();
        ashGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1.0f, 0.42f, 0.08f), 0f),
                new GradientColorKey(new Color(0.24f, 0.22f, 0.22f), 0.3f),
                new GradientColorKey(new Color(0.14f, 0.14f, 0.15f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.75f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLife.color = ashGrad;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

        ParticleSystemRenderer psr = ashObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetAshMaterial();

        ps.Play();
        Destroy(ashObj, 3.0f);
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
            StartCoroutine(DissolveIntoAshesRoutine());
        }
    }

    private void OnDestroy()
    {
        StopHandFlameStream();
    }

    // 5 curved volumetric curtains: thick and wide at the ground, tapering slimmer toward the top
    private static Mesh GetLayeredWallMesh()
    {
        if (cachedLayeredWallMesh != null)
        {
            return cachedLayeredWallMesh;
        }

        int segX = 18;
        int segY = 24;
        float[] zOffsets = new float[] { -0.50f, -0.25f, 0.0f, 0.25f, 0.50f };

        int vertsPerLayer = (segX + 1) * (segY + 1);
        int trisPerLayer = segX * segY * 6;

        Vector3[] verts = new Vector3[vertsPerLayer * zOffsets.Length];
        Vector3[] normals = new Vector3[vertsPerLayer * zOffsets.Length];
        Vector2[] uvs = new Vector2[vertsPerLayer * zOffsets.Length];
        int[] tris = new int[trisPerLayer * zOffsets.Length];

        int vIndex = 0;
        int tIndex = 0;

        for (int layer = 0; layer < zOffsets.Length; layer++)
        {
            int layerStartVert = vIndex;
            float zBase = zOffsets[layer];

            for (int y = 0; y <= segY; y++)
            {
                float v = (float)y / segY;
                float yPos = v - 0.5f;

                float topTaper = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((v - 0.15f) / 0.85f));
                float widthFactor = Mathf.Lerp(1.0f, 0.58f, topTaper);
                float depthFactor = Mathf.Lerp(1.0f, 0.35f, topTaper);

                for (int x = 0; x <= segX; x++)
                {
                    float u = (float)x / segX;
                    float centeredX = u - 0.5f;
                    float xPos = centeredX * widthFactor;

                    float curveZ = -(centeredX * centeredX) * 0.45f * depthFactor;
                    float zPos = (zBase * depthFactor) + curveZ;

                    verts[vIndex] = new Vector3(xPos, yPos, zPos);
                    normals[vIndex] = Vector3.forward;
                    uvs[vIndex] = new Vector2(u, v);
                    vIndex++;
                }
            }

            for (int y = 0; y < segY; y++)
            {
                for (int x = 0; x < segX; x++)
                {
                    int bl = layerStartVert + (y * (segX + 1)) + x;
                    int br = bl + 1;
                    int tl = bl + (segX + 1);
                    int tr = tl + 1;

                    tris[tIndex++] = bl;
                    tris[tIndex++] = tl;
                    tris[tIndex++] = br;

                    tris[tIndex++] = br;
                    tris[tIndex++] = tl;
                    tris[tIndex++] = tr;
                }
            }
        }

        cachedLayeredWallMesh = new Mesh { name = "VolumetricFireCurtainWall" };
        cachedLayeredWallMesh.vertices = verts;
        cachedLayeredWallMesh.normals = normals;
        cachedLayeredWallMesh.uv = uvs;
        cachedLayeredWallMesh.triangles = tris;
        cachedLayeredWallMesh.RecalculateBounds();
        return cachedLayeredWallMesh;
    }

    private static Material GetFirePuffMaterial()
    {
        if (cachedFirePuffMat != null)
        {
            return cachedFirePuffMat;
        }

        Shader s = Shader.Find("Gio/FireParticleVFX");
        if (s == null)
        {
            return null;
        }

        cachedFirePuffMat = new Material(s);
        cachedFirePuffMat.SetFloat("_IsTrail", 0f);
        cachedFirePuffMat.SetFloat("_Intensity", 1.45f);
        return cachedFirePuffMat;
    }

    private static Material GetFireBeamMaterial()
    {
        if (cachedFireBeamMat != null)
        {
            return cachedFireBeamMat;
        }

        Shader s = Shader.Find("Gio/FireParticleVFX");
        if (s == null)
        {
            return null;
        }

        cachedFireBeamMat = new Material(s);
        cachedFireBeamMat.SetFloat("_IsTrail", 1f);
        cachedFireBeamMat.SetFloat("_NoiseScale", 5.5f);
        cachedFireBeamMat.SetFloat("_ScrollSpeed", 10.0f);
        cachedFireBeamMat.SetFloat("_Intensity", 1.6f);
        return cachedFireBeamMat;
    }

    private static Material GetAshMaterial()
    {
        if (cachedAshMat != null)
        {
            return cachedAshMat;
        }

        Shader s = Shader.Find("Gio/FireParticleVFX");
        if (s == null)
        {
            return null;
        }

        cachedAshMat = new Material(s);
        cachedAshMat.SetFloat("_IsTrail", 0f);
        cachedAshMat.SetFloat("_Intensity", 1.0f);
        return cachedAshMat;
    }
}
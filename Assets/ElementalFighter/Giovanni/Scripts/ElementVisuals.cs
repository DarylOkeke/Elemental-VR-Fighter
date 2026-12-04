using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class ElementVisuals : MonoBehaviour
{
    public Renderer targetRenderer;
    public bool spawnTrailVFX = true;

    [Header("Element Materials")]
    public Material fireMaterial;
    public Material waterMaterial;
    public Material earthMaterial;
    public Material airMaterial;

    [Header("Idle Held Deformation")]
    public float maxDragStretch = 0.55f;
    public float dragSensitivity = 0.18f;
    public float deformSmoothSpeed = 14f;

    [Header("Air Dual Spiral Settings")]
    public float spiralRadius = 0.7f;
    public float spiralSpinSpeed = 840f;

    [Header("Earth Boulder Settings")]
    public float earthTumbleSpeed = 180f;

    [Header("Water Settings")]
    public float waterScaleMultiplier = 0.65f;

    private Transform spiralPivot;
    private bool tumbleRock = false;
    private Vector3 tumbleAxis;

    private bool isIdleHeld = false;
    private Vector3 baseScale = Vector3.one;
    private Vector3 lastWorldPos;
    private Vector3 smoothedVelocity;
    private bool vfxSpawned = false;

    private Material cachedSoftParticleMaterial;
    private Texture2D cachedSmokeTexture;
    private Mesh cachedSphereMesh;
    private static Mesh cachedConeMesh;
    private static Mesh cachedRockMesh;

    private void Update()
    {
        if (isIdleHeld)
        {
            UpdateIdleDeformation();
            return;
        }

        if (spiralPivot != null)
        {
            spiralPivot.Rotate(0f, 0f, spiralSpinSpeed * Time.deltaTime, Space.Self);
        }

        if (tumbleRock)
        {
            transform.Rotate(tumbleAxis, earthTumbleSpeed * Time.deltaTime, Space.Self);
        }
    }

    // Default entry point (used by shields and instant-cast projectiles)
    public void ApplyElement(ElementType element)
    {
        SetLaunchedState(element);
    }

    // State 1: Held in the player's hand as a deformable sphere
    public void SetIdleHeldState(ElementType element)
    {
        ApplyMaterial(element);

        isIdleHeld = true;
        tumbleRock = false;

        if (element == ElementType.Water)
        {
            transform.localScale *= waterScaleMultiplier;
        }

        baseScale = transform.localScale;
        lastWorldPos = transform.position;
        smoothedVelocity = Vector3.zero;

        MeshFilter mf = GetComponentInChildren<MeshFilter>();
        if (mf != null)
        {
            mf.sharedMesh = element == ElementType.Earth ? GetBlockyRockMesh() : GetSphereMesh();
        }
    }

    // State 2: Released/thrown into its directional projectile form + VFX
    public void SetLaunchedState(ElementType element)
    {
        ApplyMaterial(element);

        if (isIdleHeld)
        {
            isIdleHeld = false;
            transform.localScale = baseScale;
        }
        else if (element == ElementType.Water)
        {
            transform.localScale *= waterScaleMultiplier;
        }

        bool isProjectile = GetComponent<ElementalProjectile>() != null;
        if (isProjectile)
        {
            MeshFilter mf = GetComponentInChildren<MeshFilter>();
            if (mf != null)
            {
                if (element == ElementType.Earth)
                {
                    mf.sharedMesh = GetBlockyRockMesh();
                    tumbleRock = true;
                    tumbleAxis = Random.onUnitSphere;
                }
                else if (element == ElementType.Water)
                {
                    mf.sharedMesh = GetSphereMesh();
                }
                else
                {
                    mf.sharedMesh = GetAerodynamicConeMesh();
                }
            }
        }

        if (spawnTrailVFX && !vfxSpawned)
        {
            vfxSpawned = true;
            BuildElementVFX(element);
        }
    }

    private void UpdateIdleDeformation()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 instantVelocity = (transform.position - lastWorldPos) / dt;
        lastWorldPos = transform.position;

        smoothedVelocity = Vector3.Lerp(smoothedVelocity, instantVelocity, dt * deformSmoothSpeed);
        float speed = smoothedVelocity.magnitude;

        if (speed > 0.05f)
        {
            Quaternion targetRot = Quaternion.LookRotation(smoothedVelocity.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * deformSmoothSpeed);
        }

        float stretch = Mathf.Clamp(speed * dragSensitivity, 0f, maxDragStretch);
        float zScale = 1f + stretch;
        float xyScale = 1f / Mathf.Sqrt(zScale);

        Vector3 targetScale = new Vector3(
            baseScale.x * xyScale,
            baseScale.y * xyScale,
            baseScale.z * zScale
        );

        transform.localScale = Vector3.Lerp(transform.localScale, targetScale, dt * deformSmoothSpeed);
    }

    private void ApplyMaterial(ElementType element)
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponentInChildren<Renderer>();
        }

        if (targetRenderer == null)
        {
            return;
        }

        Material chosen = fireMaterial;

        if (element == ElementType.Water)
        {
            chosen = waterMaterial;
        }
        else if (element == ElementType.Earth)
        {
            chosen = earthMaterial;
        }
        else if (element == ElementType.Air)
        {
            chosen = airMaterial;
        }

        if (chosen != null)
        {
            targetRenderer.sharedMaterial = chosen;
        }
    }

    private void BuildElementVFX(ElementType element)
    {
        if (element == ElementType.Fire)
        {
            CreateFireSmoke();
        }
        else if (element == ElementType.Earth)
        {
            CreateEarthCrumbs();
        }
        else if (element == ElementType.Water)
        {
            CreateWaterTrail();
        }
        else if (element == ElementType.Air)
        {
            CreateAirDualSpiral();
        }
    }

    private void CreateFireSmoke()
    {
        GameObject vfxObj = new GameObject("VFX_FireSmoke");
        vfxObj.transform.SetParent(transform, false);

        ParticleSystem ps = vfxObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        main.gravityModifier = -0.45f;
        main.startColor = new Color(1f, 1f, 1f, 1f);

        var emission = ps.emission;
        emission.rateOverTime = 75f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.35f;

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0f),
                new GradientColorKey(new Color(0.85f, 0.25f, 0.05f), 0.15f),
                new GradientColorKey(new Color(0.24f, 0.2f, 0.18f), 0.35f),
                new GradientColorKey(new Color(0.1f, 0.1f, 0.1f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.65f, 0.12f),
                new GradientAlphaKey(0.45f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLifetime.color = grad;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.8f));

        var rotationOverLifetime = ps.rotationOverLifetime;
        rotationOverLifetime.enabled = true;
        rotationOverLifetime.z = new ParticleSystem.MinMaxCurve(-65f * Mathf.Deg2Rad, 65f * Mathf.Deg2Rad);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.85f;
        noise.frequency = 0.7f;
        noise.scrollSpeed = 0.75f;

        ParticleSystemRenderer psr = vfxObj.GetComponent<ParticleSystemRenderer>();
        psr.material = GetSoftParticleMaterial();
    }

    private void CreateEarthCrumbs()
    {
        // 1. Jagged tumbling rock pebbles (no cubes)
        GameObject pebbleObj = new GameObject("VFX_EarthPebbles");
        pebbleObj.transform.SetParent(transform, false);

        ParticleSystem ps = pebbleObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
        main.gravityModifier = 1.6f;
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);

        var emission = ps.emission;
        emission.rateOverTime = 8f;
        emission.rateOverDistance = 6f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.32f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

        var rotOverLifetime = ps.rotationOverLifetime;
        rotOverLifetime.enabled = true;
        rotOverLifetime.separateAxes = true;
        rotOverLifetime.x = new ParticleSystem.MinMaxCurve(-180f * Mathf.Deg2Rad, 180f * Mathf.Deg2Rad);
        rotOverLifetime.y = new ParticleSystem.MinMaxCurve(-180f * Mathf.Deg2Rad, 180f * Mathf.Deg2Rad);
        rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-180f * Mathf.Deg2Rad, 180f * Mathf.Deg2Rad);

        ParticleSystemRenderer psr = pebbleObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Mesh;
        psr.mesh = GetBlockyRockMesh();
        psr.material = earthMaterial != null ? earthMaterial : GetSoftParticleMaterial();

        // 2. Soft dirt & dust cloud trailing behind the boulder
        GameObject dustObj = new GameObject("VFX_EarthDust");
        dustObj.transform.SetParent(transform, false);

        ParticleSystem dustPs = dustObj.AddComponent<ParticleSystem>();
        var dustMain = dustPs.main;
        dustMain.simulationSpace = ParticleSystemSimulationSpace.World;
        dustMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        dustMain.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.5f);
        dustMain.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        dustMain.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        dustMain.gravityModifier = 0.25f;

        var dustEmission = dustPs.emission;
        dustEmission.rateOverTime = 12f;
        dustEmission.rateOverDistance = 8f;

        var dustShape = dustPs.shape;
        dustShape.shapeType = ParticleSystemShapeType.Sphere;
        dustShape.radius = 0.28f;

        var dustColor = dustPs.colorOverLifetime;
        dustColor.enabled = true;
        Gradient dustGrad = new Gradient();
        dustGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.52f, 0.44f, 0.35f), 0f),
                new GradientColorKey(new Color(0.38f, 0.33f, 0.28f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.35f, 0.15f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        dustColor.color = dustGrad;

        var dustSize = dustPs.sizeOverLifetime;
        dustSize.enabled = true;
        dustSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.0f));

        ParticleSystemRenderer dustPsr = dustObj.GetComponent<ParticleSystemRenderer>();
        dustPsr.material = GetSoftParticleMaterial();
    }

    private void CreateWaterTrail()
    {
        GameObject dropObj = new GameObject("VFX_WaterDroplets3D");
        dropObj.transform.SetParent(transform, false);

        ParticleSystem dropPs = dropObj.AddComponent<ParticleSystem>();
        var dropMain = dropPs.main;
        dropMain.simulationSpace = ParticleSystemSimulationSpace.World;
        dropMain.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        dropMain.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.8f);
        dropMain.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.16f);
        dropMain.gravityModifier = 0.9f;

        var dropEmission = dropPs.emission;
        dropEmission.rateOverTime = 0f;
        dropEmission.rateOverDistance = 7f;

        var dropShape = dropPs.shape;
        dropShape.shapeType = ParticleSystemShapeType.Sphere;
        dropShape.radius = 0.28f;

        var dropSize = dropPs.sizeOverLifetime;
        dropSize.enabled = true;
        dropSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.05f));

        var dropNoise = dropPs.noise;
        dropNoise.enabled = true;
        dropNoise.strength = 0.4f;
        dropNoise.frequency = 1.6f;

        ParticleSystemRenderer dropPsr = dropObj.GetComponent<ParticleSystemRenderer>();
        dropPsr.renderMode = ParticleSystemRenderMode.Mesh;
        dropPsr.mesh = GetSphereMesh();
        dropPsr.material = waterMaterial != null ? waterMaterial : GetSoftParticleMaterial();

        GameObject mistObj = new GameObject("VFX_WaterMist");
        mistObj.transform.SetParent(transform, false);

        ParticleSystem mistPs = mistObj.AddComponent<ParticleSystem>();
        var mistMain = mistPs.main;
        mistMain.simulationSpace = ParticleSystemSimulationSpace.World;
        mistMain.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
        mistMain.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
        mistMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
        mistMain.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        mistMain.gravityModifier = 0.1f;

        var mistEmission = mistPs.emission;
        mistEmission.rateOverTime = 0f;
        mistEmission.rateOverDistance = 12f;

        var mistShape = mistPs.shape;
        mistShape.shapeType = ParticleSystemShapeType.Sphere;
        mistShape.radius = 0.2f;

        var mistColor = mistPs.colorOverLifetime;
        mistColor.enabled = true;
        Gradient mistGrad = new Gradient();
        mistGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.85f, 0.96f, 1f), 0f),
                new GradientColorKey(new Color(0.55f, 0.85f, 0.98f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.24f, 0.15f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        mistColor.color = mistGrad;

        var mistSize = mistPs.sizeOverLifetime;
        mistSize.enabled = true;
        mistSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.7f));

        ParticleSystemRenderer mistPsr = mistObj.GetComponent<ParticleSystemRenderer>();
        mistPsr.material = GetSoftParticleMaterial();
    }

    private void CreateAirDualSpiral()
    {
        GameObject pivotObj = new GameObject("VFX_AirSpiralPivot");
        pivotObj.transform.SetParent(transform, false);
        spiralPivot = pivotObj.transform;

        CreateSingleWindSmokeEmitter(spiralPivot, "WindSmoke_A", new Vector3(spiralRadius, 0f, 0f));
        CreateSingleWindSmokeEmitter(spiralPivot, "WindSmoke_B", new Vector3(-spiralRadius, 0f, 0f));
    }

    private void CreateSingleWindSmokeEmitter(Transform parent, string emitterName, Vector3 localOffset)
    {
        GameObject vfxObj = new GameObject(emitterName);
        vfxObj.transform.SetParent(parent, false);
        vfxObj.transform.localPosition = localOffset;

        ParticleSystem ps = vfxObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.45f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 360f * Mathf.Deg2Rad);
        main.gravityModifier = 0f;
        main.startColor = new Color(1f, 1f, 1f, 1f);

        var emission = ps.emission;
        emission.rateOverTime = 85f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.12f;

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.95f, 1f, 1f), 0f),
                new GradientColorKey(new Color(0.75f, 0.95f, 0.96f), 0.5f),
                new GradientColorKey(new Color(0.6f, 0.88f, 0.9f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.42f, 0.15f),
                new GradientAlphaKey(0.25f, 0.6f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLifetime.color = grad;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.2f));

        var rotationOverLifetime = ps.rotationOverLifetime;
        rotationOverLifetime.enabled = true;
        rotationOverLifetime.z = new ParticleSystem.MinMaxCurve(-90f * Mathf.Deg2Rad, 90f * Mathf.Deg2Rad);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 0.9f;
        noise.scrollSpeed = 0.8f;

        ParticleSystemRenderer psr = vfxObj.GetComponent<ParticleSystemRenderer>();
        psr.material = GetSoftParticleMaterial();
    }

    private static Mesh GetBlockyRockMesh()
    {
        if (cachedRockMesh != null)
        {
            return cachedRockMesh;
        }

        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;

        Vector3[] baseVerts = new Vector3[]
        {
            new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
            new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
            new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
            new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
            new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
            new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
        };

        int[] baseTris = new int[]
        {
            0,11,5,  0,5,1,   0,1,7,   0,7,10,  0,10,11,
            1,5,9,   5,11,4,  11,10,2, 10,7,6,  7,1,8,
            3,9,4,   3,4,2,   3,2,6,   3,6,8,   3,8,9,
            4,9,5,   2,4,11,  6,2,10,  8,6,7,   9,8,1
        };

        List<Vector3> flatVerts = new List<Vector3>();
        List<int> flatTris = new List<int>();

        for (int i = 0; i < baseTris.Length; i += 3)
        {
            Vector3 v0 = baseVerts[baseTris[i]];
            Vector3 v1 = baseVerts[baseTris[i + 1]];
            Vector3 v2 = baseVerts[baseTris[i + 2]];

            Vector3 m01 = (v0 + v1).normalized;
            Vector3 m12 = (v1 + v2).normalized;
            Vector3 m20 = (v2 + v0).normalized;

            AddRockTriangle(flatVerts, flatTris, v0, m01, m20);
            AddRockTriangle(flatVerts, flatTris, v1, m12, m01);
            AddRockTriangle(flatVerts, flatTris, v2, m20, m12);
            AddRockTriangle(flatVerts, flatTris, m01, m12, m20);
        }

        Mesh mesh = new Mesh();
        mesh.name = "ProceduralBlockyRock";
        mesh.vertices = flatVerts.ToArray();
        mesh.triangles = flatTris.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        cachedRockMesh = mesh;
        return cachedRockMesh;
    }

    private static void AddRockTriangle(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
    {
        int startIndex = verts.Count;
        verts.Add(DisplaceRockVertex(a));
        verts.Add(DisplaceRockVertex(b));
        verts.Add(DisplaceRockVertex(c));

        tris.Add(startIndex);
        tris.Add(startIndex + 1);
        tris.Add(startIndex + 2);
    }

    private static Vector3 DisplaceRockVertex(Vector3 dir)
    {
        float n1 = Mathf.Sin(dir.x * 4.3f + dir.y * 3.1f) * Mathf.Cos(dir.z * 3.7f);
        float n2 = Mathf.Sin(dir.y * 7.1f - dir.z * 5.3f) * Mathf.Cos(dir.x * 6.2f);
        float radius = 0.58f + n1 * 0.16f + n2 * 0.08f;

        Vector3 displaced = dir * radius;
        displaced.y *= 0.88f;
        return displaced;
    }

    private static Mesh GetAerodynamicConeMesh()
    {
        if (cachedConeMesh != null)
        {
            return cachedConeMesh;
        }

        int rings = 18;
        int segments = 20;

        Vector3[] vertices = new Vector3[(rings + 1) * (segments + 1)];
        int[] triangles = new int[rings * segments * 6];

        for (int r = 0; r <= rings; r++)
        {
            float t = (float)r / rings;
            float z;
            float radius;

            if (t <= 0.35f)
            {
                float angle = (t / 0.35f) * (Mathf.PI * 0.5f);
                z = 0.55f * Mathf.Cos(angle);
                radius = 0.5f * Mathf.Sin(angle);
            }
            else
            {
                float u = (t - 0.35f) / 0.65f;
                z = -1.35f * u;
                radius = 0.5f * Mathf.Pow(1f - u, 0.85f);
            }

            for (int s = 0; s <= segments; s++)
            {
                float theta = ((float)s / segments) * Mathf.PI * 2f;
                float x = radius * Mathf.Cos(theta);
                float y = radius * Mathf.Sin(theta);

                vertices[r * (segments + 1) + s] = new Vector3(x, y, z);
            }
        }

        int triIndex = 0;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                int a = r * (segments + 1) + s;
                int b = a + 1;
                int c = (r + 1) * (segments + 1) + s;
                int d = c + 1;

                triangles[triIndex++] = a;
                triangles[triIndex++] = c;
                triangles[triIndex++] = b;

                triangles[triIndex++] = c;
                triangles[triIndex++] = d;
                triangles[triIndex++] = b;
            }
        }

        Mesh mesh = new Mesh();
        mesh.name = "ProceduralAerodynamicCone";
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        cachedConeMesh = mesh;
        return cachedConeMesh;
    }

    private Material GetSoftParticleMaterial()
    {
        if (cachedSoftParticleMaterial != null)
        {
            return cachedSoftParticleMaterial;
        }

        cachedSoftParticleMaterial = CreateTransparentMaterial(GetSoftSmokeTexture());
        return cachedSoftParticleMaterial;
    }

    private Material CreateTransparentMaterial(Texture2D texture)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        Material mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;

        if (texture != null)
        {
            mat.SetTexture("_BaseMap", texture);
            mat.mainTexture = texture;
        }

        return mat;
    }

    private Texture2D GetSoftSmokeTexture()
    {
        if (cachedSmokeTexture != null)
        {
            return cachedSmokeTexture;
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

                float radial = Mathf.Clamp01(1f - dist);
                float softEdge = radial * radial * (3f - 2f * radial);
                float wisp = Mathf.PerlinNoise(x * 0.12f, y * 0.12f);
                float alpha = Mathf.Clamp01(softEdge * Mathf.Lerp(0.65f, 1.15f, wisp));

                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        cachedSmokeTexture = tex;
        return cachedSmokeTexture;
    }

    private Mesh GetSphereMesh()
    {
        if (cachedSphereMesh != null)
        {
            return cachedSphereMesh;
        }

        GameObject tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cachedSphereMesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tempSphere);
        return cachedSphereMesh;
    }
}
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

    [Header("Air Dual Spiral Settings")]
    public float spiralRadius = 0.7f;
    public float spiralSpinSpeed = 840f;

    [Header("Earth Boulder Settings")]
    public float earthTumbleSpeed = 180f;

    private Transform spiralPivot;
    private bool tumbleRock = false;
    private Vector3 tumbleAxis;

    private Material cachedSoftParticleMaterial;
    private Texture2D cachedSmokeTexture;
    private Mesh cachedCubeMesh;
    private static Mesh cachedConeMesh;
    private static Mesh cachedRockMesh;

    private void Update()
    {
        if (spiralPivot != null)
        {
            spiralPivot.Rotate(0f, 0f, spiralSpinSpeed * Time.deltaTime, Space.Self);
        }

        if (tumbleRock)
        {
            transform.Rotate(tumbleAxis, earthTumbleSpeed * Time.deltaTime, Space.Self);
        }
    }

    public void ApplyElement(ElementType element)
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponentInChildren<Renderer>();
        }

        if (targetRenderer != null)
        {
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
                else
                {
                    mf.sharedMesh = GetAerodynamicConeMesh();
                }
            }
        }

        if (spawnTrailVFX)
        {
            BuildElementVFX(element);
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
            CreateWaterDroplets();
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
        GameObject vfxObj = new GameObject("VFX_EarthCrumbs");
        vfxObj.transform.SetParent(transform, false);

        ParticleSystem ps = vfxObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
        main.gravityModifier = 1.5f;
        main.startRotation3D = true;
        main.startColor = new Color(0.52f, 0.36f, 0.22f, 1f);

        var emission = ps.emission;
        emission.rateOverTime = 38f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.35f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f));

        ParticleSystemRenderer psr = vfxObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Mesh;
        psr.mesh = GetCubeMesh();
        psr.material = earthMaterial != null ? earthMaterial : GetSoftParticleMaterial();
    }

    private void CreateWaterDroplets()
    {
        GameObject vfxObj = new GameObject("VFX_WaterDroplets");
        vfxObj.transform.SetParent(transform, false);

        ParticleSystem ps = vfxObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        main.gravityModifier = 1.1f;
        main.startColor = new Color(0.3f, 0.85f, 1f, 0.95f);

        var emission = ps.emission;
        emission.rateOverTime = 85f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.4f;

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.7f, 0.96f, 1f), 0f),
                new GradientColorKey(new Color(0.15f, 0.65f, 0.98f), 0.45f),
                new GradientColorKey(new Color(0.05f, 0.4f, 0.85f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.75f, 0.5f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLifetime.color = grad;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        ParticleSystemRenderer psr = vfxObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.velocityScale = 0.08f;
        psr.lengthScale = 1.6f;
        psr.material = GetSoftParticleMaterial();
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

        // Subdivide once into 80 chunky facets and split vertices for crisp flat shading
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
        // Deterministic jagged displacement so corners stay watertight
        float n1 = Mathf.Sin(dir.x * 4.3f + dir.y * 3.1f) * Mathf.Cos(dir.z * 3.7f);
        float n2 = Mathf.Sin(dir.y * 7.1f - dir.z * 5.3f) * Mathf.Cos(dir.x * 6.2f);
        float radius = 0.58f + n1 * 0.16f + n2 * 0.08f;

        // Slightly flatten one axis for a heavier, blocky slab feel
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

            // Front 35%: rounded aerodynamic nose (+Z)
            // Back 65%: tapered cone tail (-Z)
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

    private Mesh GetCubeMesh()
    {
        if (cachedCubeMesh != null)
        {
            return cachedCubeMesh;
        }

        GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cachedCubeMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tempCube);
        return cachedCubeMesh;
    }
}
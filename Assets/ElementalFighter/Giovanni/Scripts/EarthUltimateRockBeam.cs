using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class EarthUltimateRockBeam : MonoBehaviour
{
    private class RockEntry
    {
        public Transform rockTransform;
        public float progress;
        public float speed;
        public float radialNorm;
        public float angleRad;
        public Vector3 spinAxis;
        public float spinSpeed;
        public Vector3 baseScale;
        public bool active;
    }

    private const int SpineNodeCount = 12;

    public Vector3 WallAnchor => wallAnchor;

    private GameObject owner;
    private Vector3 wallAnchor;
    private Vector3 currentTargetPoint;
    public Vector3 TargetPoint => currentTargetPoint;
    private Vector3 desiredTargetPoint;

    private float wallConeRadius;
    private float impactConeRadius;
    private float damagePerSecond;
    private float steerSpeed = 14f;

    private readonly Vector3[] spineNodes = new Vector3[SpineNodeCount];
    private float wobbleAmplitude = 0.24f;
    private float wobbleFrequency = 7.0f;
    private float wobbleWaveDensity = 6.0f;
    private float spineLagSpeed = 6.8f;
    private float whipEnergy = 0f;
    private Vector3 lastTargetPoint;

    private bool isStopping = false;
    private bool hasReachedTarget = false;

    private ParticleSystem wallRipDust;
    private ParticleSystem impactDustParticles;
    private readonly List<RockEntry> rocks = new List<RockEntry>();
    private readonly HashSet<IDamageable> damagedThisFrame = new HashSet<IDamageable>();

    private static Mesh[] cachedRockMeshes;
    private static Material cachedDefaultRockMat;
    private static Texture2D cachedSoftTex;

    public void Initialize(
        GameObject creator,
        Vector3 fixedWallPoint,
        Vector3 startTargetPoint,
        float startRadius,
        float endRadius,
        float dps,
        Material rockMat)
    {
        owner = creator;
        wallAnchor = fixedWallPoint;
        currentTargetPoint = startTargetPoint;
        desiredTargetPoint = startTargetPoint;
        lastTargetPoint = startTargetPoint;
        wallConeRadius = Mathf.Max(0.55f, startRadius);
        impactConeRadius = Mathf.Max(0.45f, endRadius);
        damagePerSecond = dps;

        for (int i = 0; i < SpineNodeCount; i++)
        {
            float t = (float)i / (SpineNodeCount - 1);
            spineNodes[i] = Vector3.Lerp(wallAnchor, currentTargetPoint, t);
        }

        BuildRockPool(rockMat, 62);
        BuildWallAndImpactDust();
    }

    public void UpdateTargetPoint(Vector3 newTargetPos, float followSpeed)
    {
        if (isStopping)
        {
            return;
        }
        desiredTargetPoint = newTargetPos;
        steerSpeed = followSpeed;
    }

    public void StopAndDissolve()
    {
        if (isStopping)
        {
            return;
        }
        isStopping = true;
        StartCoroutine(DissolveBeamRoutine());
    }

    private void Update()
    {
        if (!isStopping)
        {
            currentTargetPoint = Vector3.Lerp(currentTargetPoint, desiredTargetPoint, Time.deltaTime * steerSpeed);

            float moveSpeed = (currentTargetPoint - lastTargetPoint).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            lastTargetPoint = currentTargetPoint;
            whipEnergy = Mathf.Lerp(whipEnergy, Mathf.Clamp(moveSpeed * 0.08f, 0f, 0.60f), Time.deltaTime * 6f);

            if (hasReachedTarget)
            {
                ApplyTargetAreaDamage();
            }
        }
        else
        {
            whipEnergy = Mathf.Lerp(whipEnergy, 0f, Time.deltaTime * 4f);
        }

        UpdateDelayedSpine();
        UpdateFlyingRocks();

        if (impactDustParticles != null)
        {
            impactDustParticles.transform.position = currentTargetPoint;
        }
    }

    private void UpdateDelayedSpine()
    {
        spineNodes[0] = wallAnchor;
        spineNodes[SpineNodeCount - 1] = currentTargetPoint;

        Vector3 axis = currentTargetPoint - wallAnchor;
        Vector3 dir = axis.sqrMagnitude > 0.001f ? axis.normalized : Vector3.forward;
        Vector3 orthoRight = Vector3.Cross(Vector3.up, dir);
        if (orthoRight.sqrMagnitude < 0.001f)
        {
            orthoRight = Vector3.right;
        }
        orthoRight.Normalize();
        Vector3 orthoUp = Vector3.Cross(dir, orthoRight).normalized;

        float totalWobble = wobbleAmplitude + whipEnergy;

        for (int i = 1; i < SpineNodeCount - 1; i++)
        {
            float t = (float)i / (SpineNodeCount - 1);
            Vector3 idealPos = Vector3.Lerp(wallAnchor, currentTargetPoint, t);

            float lagFactor = Mathf.Lerp(spineLagSpeed * 0.70f, spineLagSpeed * 1.45f, t);
            Vector3 laggedPos = Vector3.Lerp(spineNodes[i], idealPos, Time.deltaTime * lagFactor);

            float arch = Mathf.Sin(t * Mathf.PI);
            float waveA = Mathf.Sin((Time.time * wobbleFrequency) - (t * wobbleWaveDensity));
            float waveB = Mathf.Cos((Time.time * (wobbleFrequency * 0.75f)) - (t * (wobbleWaveDensity * 1.25f)));
            Vector3 wobbleOffset = ((orthoRight * waveA) + (orthoUp * waveB * 0.55f)) * (totalWobble * arch * Time.deltaTime * 5f);

            spineNodes[i] = laggedPos + wobbleOffset;
        }
    }

    private Vector3 SampleSpinePosition(float t, out Vector3 tangentDir)
    {
        float scaled = Mathf.Clamp01(t) * (SpineNodeCount - 1);
        int idxA = Mathf.FloorToInt(scaled);
        int idxB = Mathf.Min(idxA + 1, SpineNodeCount - 1);
        float frac = scaled - idxA;

        Vector3 pos = Vector3.Lerp(spineNodes[idxA], spineNodes[idxB], frac);
        Vector3 seg = spineNodes[idxB] - spineNodes[idxA];
        tangentDir = seg.sqrMagnitude > 0.0001f ? seg.normalized : (currentTargetPoint - wallAnchor).normalized;
        return pos;
    }

    private void ApplyTargetAreaDamage()
    {
        damagedThisFrame.Clear();
        Collider[] hits = Physics.OverlapSphere(currentTargetPoint, impactConeRadius + 0.45f, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++)
        {
            if (owner != null && hits[i].transform.IsChildOf(owner.transform))
            {
                continue;
            }

            IDamageable target = hits[i].GetComponentInParent<IDamageable>();
            if (target != null && damagedThisFrame.Add(target))
            {
                target.TakeDamage(damagePerSecond * Time.deltaTime, ElementType.Earth, owner);
            }
        }
    }

    private void UpdateFlyingRocks()
    {
        float dist = Mathf.Max(1.0f, Vector3.Distance(wallAnchor, currentTargetPoint));

        for (int i = 0; i < rocks.Count; i++)
        {
            RockEntry r = rocks[i];
            if (!r.active || r.rockTransform == null)
            {
                continue;
            }

            r.progress += (r.speed / dist) * Time.deltaTime;

            if (r.progress < 0f)
            {
                if (r.rockTransform.gameObject.activeSelf)
                {
                    r.rockTransform.gameObject.SetActive(false);
                }
                continue;
            }

            if (!r.rockTransform.gameObject.activeSelf)
            {
                r.rockTransform.gameObject.SetActive(true);
            }

            if (r.progress >= 1f)
            {
                if (!hasReachedTarget)
                {
                    hasReachedTarget = true;
                    if (impactDustParticles != null && !isStopping)
                    {
                        var em = impactDustParticles.emission;
                        em.enabled = true;
                    }
                }

                if (isStopping)
                {
                    r.active = false;
                    r.rockTransform.gameObject.SetActive(false);
                    continue;
                }
                else
                {
                    r.progress -= 1f;
                    r.radialNorm = Mathf.Sqrt(Random.value);
                    r.angleRad = Random.Range(0f, Mathf.PI * 2f);
                }
            }

            Vector3 dir;
            Vector3 centerOnSpine = SampleSpinePosition(r.progress, out dir);

            Vector3 orthoRight = Vector3.Cross(Vector3.up, dir);
            if (orthoRight.sqrMagnitude < 0.001f)
            {
                orthoRight = Vector3.right;
            }
            orthoRight.Normalize();
            Vector3 orthoUp = Vector3.Cross(dir, orthoRight).normalized;

            float radiusAtT = Mathf.Lerp(wallConeRadius, impactConeRadius, r.progress) * r.radialNorm;
            Vector3 radialOffset = (orthoRight * Mathf.Cos(r.angleRad) + orthoUp * Mathf.Sin(r.angleRad)) * radiusAtT;

            r.rockTransform.position = centerOnSpine + radialOffset;
            r.rockTransform.Rotate(r.spinAxis, r.spinSpeed * Time.deltaTime, Space.Self);

            float startFade = Mathf.Clamp01(r.progress / 0.10f);
            float endFade = r.progress > 0.88f ? Mathf.InverseLerp(1f, 0.88f, r.progress) : 1f;
            r.rockTransform.localScale = r.baseScale * (startFade * endFade);
        }
    }

    private IEnumerator DissolveBeamRoutine()
    {
        if (wallRipDust != null)
        {
            var em = wallRipDust.emission;
            em.enabled = false;
        }
        if (impactDustParticles != null)
        {
            var em = impactDustParticles.emission;
            em.enabled = false;
        }

        for (int i = 0; i < rocks.Count; i++)
        {
            if (rocks[i].progress < 0f)
            {
                rocks[i].active = false;
                if (rocks[i].rockTransform != null)
                {
                    rocks[i].rockTransform.gameObject.SetActive(false);
                }
            }
        }

        yield return new WaitForSeconds(0.85f);
        Destroy(gameObject);
    }

    private void BuildRockPool(Material customMat, int count)
    {
        Mesh[] meshes = GetFullerRockMeshes();
        Material matToUse = customMat != null ? customMat : GetDefaultRockMaterial();

        for (int i = 0; i < count; i++)
        {
            int meshIdx = i % meshes.Length;

            GameObject rockObj = new GameObject("EarthUltRock_" + i);
            rockObj.transform.SetParent(transform, false);
            rockObj.SetActive(false);

            MeshFilter mf = rockObj.AddComponent<MeshFilter>();
            mf.sharedMesh = meshes[meshIdx];

            MeshRenderer mr = rockObj.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.sharedMaterial = matToUse;

            // Fuller, varied boulder proportions (no thin spikes or smooth spheres)
            float baseSize = Random.Range(0.24f, 0.56f);
            Vector3 scale = new Vector3(
                baseSize * Random.Range(0.82f, 1.28f),
                baseSize * Random.Range(0.75f, 1.22f),
                baseSize * Random.Range(0.82f, 1.32f)
            );

            rockObj.transform.localScale = scale;
            rockObj.transform.rotation = Random.rotation;

            rocks.Add(new RockEntry
            {
                rockTransform = rockObj.transform,
                progress = -((float)i / count) * 0.90f,
                speed = Random.Range(22f, 34f),
                radialNorm = Mathf.Sqrt(Random.value),
                angleRad = Random.Range(0f, Mathf.PI * 2f),
                spinAxis = Random.onUnitSphere,
                spinSpeed = Random.Range(120f, 320f),
                baseScale = scale,
                active = true
            });
        }
    }

    private void BuildWallAndImpactDust()
    {
        Material dustMat = CreateDustMaterial(new Color(0.45f, 0.37f, 0.29f, 0.58f));

        GameObject ripObj = new GameObject("VFX_WallRipDust");
        ripObj.transform.SetParent(transform, false);
        ripObj.transform.position = wallAnchor;

        wallRipDust = ripObj.AddComponent<ParticleSystem>();
        var wMain = wallRipDust.main;
        wMain.simulationSpace = ParticleSystemSimulationSpace.World;
        wMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        wMain.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.6f);
        wMain.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
        wMain.gravityModifier = 0.20f;
        wMain.startColor = new Color(0.42f, 0.35f, 0.28f, 0.62f);

        var wEm = wallRipDust.emission;
        wEm.rateOverTime = 48f;

        var wShape = wallRipDust.shape;
        wShape.shapeType = ParticleSystemShapeType.Sphere;
        wShape.radius = wallConeRadius * 0.65f;

        ParticleSystemRenderer wRend = ripObj.GetComponent<ParticleSystemRenderer>();
        wRend.renderMode = ParticleSystemRenderMode.Billboard;
        wRend.sharedMaterial = dustMat;

        GameObject impObj = new GameObject("VFX_RockBeamImpactDust");
        impObj.transform.SetParent(transform, false);
        impObj.transform.position = currentTargetPoint;

        impactDustParticles = impObj.AddComponent<ParticleSystem>();
        var iMain = impactDustParticles.main;
        iMain.simulationSpace = ParticleSystemSimulationSpace.World;
        iMain.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        iMain.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4.2f);
        iMain.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
        iMain.gravityModifier = 0.35f;
        iMain.startColor = new Color(0.48f, 0.40f, 0.31f, 0.72f);

        var iEm = impactDustParticles.emission;
        iEm.rateOverTime = 75f;
        iEm.enabled = false;

        var iShape = impactDustParticles.shape;
        iShape.shapeType = ParticleSystemShapeType.Sphere;
        iShape.radius = impactConeRadius * 0.80f;

        var iSize = impactDustParticles.sizeOverLifetime;
        iSize.enabled = true;
        iSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.75f, 1f, 1.35f));

        ParticleSystemRenderer iRend = impObj.GetComponent<ParticleSystemRenderer>();
        iRend.renderMode = ParticleSystemRenderMode.Billboard;
        iRend.sharedMaterial = dustMat;
    }

    public static Mesh[] GetFullerRockMeshes()
    {
        if (cachedRockMeshes != null)
        {
            return cachedRockMeshes;
        }

        cachedRockMeshes = new Mesh[4];
        cachedRockMeshes[0] = BuildCraggyRockMesh(11, 0.24f, 6, true);
        cachedRockMeshes[1] = BuildCraggyRockMesh(29, 0.28f, 7, true);
        cachedRockMeshes[2] = BuildCraggyRockMesh(53, 0.22f, 5, true);
        cachedRockMeshes[3] = BuildCraggyRockMesh(87, 0.30f, 6, true);
        return cachedRockMeshes;
    }

    private static Mesh BuildCraggyRockMesh(int seed, float roughness, int cutPlaneCount, bool flatShaded)
    {
        List<Vector3> verts;
        List<int> tris;
        BuildSubdividedIcosphere(1, out verts, out tris);

        System.Random rng = new System.Random(seed);

        // Generate random fracture planes to slice flat, rocky faces onto the fuller body
        Vector3[] planeNormals = new Vector3[cutPlaneCount];
        float[] planeDists = new float[cutPlaneCount];
        for (int p = 0; p < cutPlaneCount; p++)
        {
            Vector3 n = new Vector3(
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 2.0 - 1.0)
            );
            planeNormals[p] = n.sqrMagnitude > 0.001f ? n.normalized : Vector3.up;
            planeDists[p] = (float)(0.66 + rng.NextDouble() * 0.22);
        }

        Vector3 stretch = new Vector3(
            (float)(0.88 + rng.NextDouble() * 0.30),
            (float)(0.84 + rng.NextDouble() * 0.30),
            (float)(0.88 + rng.NextDouble() * 0.30)
        );

        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 v = verts[i].normalized;

            // Multi-octave craggy surface bumps
            float n1 = Mathf.PerlinNoise((v.x + 2.1f) * 2.4f + seed, (v.y + v.z + 3.7f) * 2.4f + seed * 0.37f);
            float n2 = Mathf.PerlinNoise((v.z + 5.3f) * 5.2f + seed * 0.71f, (v.x - v.y + 1.9f) * 5.2f + seed);
            float bump = ((n1 - 0.5f) * 0.70f + (n2 - 0.5f) * 0.30f) * roughness * 2.0f;

            Vector3 displaced = v * (0.95f + bump);

            // Apply fracture planes for realistic chipped stone facets
            for (int p = 0; p < cutPlaneCount; p++)
            {
                float proj = Vector3.Dot(displaced, planeNormals[p]);
                if (proj > planeDists[p])
                {
                    displaced -= planeNormals[p] * ((proj - planeDists[p]) * 0.78f);
                }
            }

            verts[i] = Vector3.Scale(displaced, stretch) * 0.55f;
        }

        Mesh mesh = new Mesh { name = "EarthUltFullerRock_" + seed };

        if (flatShaded)
        {
            Vector3[] flatVerts = new Vector3[tris.Count];
            int[] flatTris = new int[tris.Count];
            for (int i = 0; i < tris.Count; i++)
            {
                flatVerts[i] = verts[tris[i]];
                flatTris[i] = i;
            }
            mesh.vertices = flatVerts;
            mesh.triangles = flatTris;
        }
        else
        {
            mesh.vertices = verts.ToArray();
            mesh.triangles = tris.ToArray();
        }

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void BuildSubdividedIcosphere(int subdivisions, out List<Vector3> verts, out List<int> tris)
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        verts = new List<Vector3>
        {
            new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
            new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
            new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
            new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
            new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
            new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized
        };

        tris = new List<int>
        {
            0,11,5,  0,5,1,   0,1,7,   0,7,10,  0,10,11,
            1,5,9,   5,11,4,  11,10,2, 10,7,6,  7,1,8,
            3,9,4,   3,4,2,   3,2,6,   3,6,8,   3,8,9,
            4,9,5,   2,4,11,  6,2,10,  8,6,7,   9,8,1
        };

        for (int s = 0; s < subdivisions; s++)
        {
            Dictionary<long, int> midCache = new Dictionary<long, int>();
            List<int> nextTris = new List<int>(tris.Count * 4);

            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i];
                int b = tris[i + 1];
                int c = tris[i + 2];

                int ab = GetMidpointIndex(a, b, verts, midCache);
                int bc = GetMidpointIndex(b, c, verts, midCache);
                int ca = GetMidpointIndex(c, a, verts, midCache);

                nextTris.Add(a); nextTris.Add(ab); nextTris.Add(ca);
                nextTris.Add(b); nextTris.Add(bc); nextTris.Add(ab);
                nextTris.Add(c); nextTris.Add(ca); nextTris.Add(bc);
                nextTris.Add(ab); nextTris.Add(bc); nextTris.Add(ca);
            }

            tris = nextTris;
        }
    }

    private static int GetMidpointIndex(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
    {
        long low = a < b ? a : b;
        long high = a < b ? b : a;
        long key = (low << 32) | high;

        if (cache.TryGetValue(key, out int existing))
        {
            return existing;
        }

        Vector3 mid = ((verts[a] + verts[b]) * 0.5f).normalized;
        int idx = verts.Count;
        verts.Add(mid);
        cache[key] = idx;
        return idx;
    }

    private static Material GetDefaultRockMaterial()
    {
        if (cachedDefaultRockMat != null)
        {
            return cachedDefaultRockMat;
        }

        Shader rockShader = Shader.Find("Gio/EarthUltimateRock");
        if (rockShader != null)
        {
            cachedDefaultRockMat = new Material(rockShader);
            cachedDefaultRockMat.SetFloat("_Hardness", 1.0f);
            return cachedDefaultRockMat;
        }

        Shader fallback = Shader.Find("Universal Render Pipeline/Lit");
        if (fallback == null)
        {
            fallback = Shader.Find("Universal Render Pipeline/Unlit");
        }
        cachedDefaultRockMat = new Material(fallback);
        Color col = new Color(0.36f, 0.32f, 0.27f, 1f);
        cachedDefaultRockMat.SetColor("_BaseColor", col);
        cachedDefaultRockMat.color = col;
        return cachedDefaultRockMat;
    }

    private static Material CreateDustMaterial(Color color)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null)
        {
            s = Shader.Find("Sprites/Default");
        }
        Material mat = new Material(s);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;

        if (cachedSoftTex == null)
        {
            int size = 64;
            cachedSoftTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            cachedSoftTex.wrapMode = TextureWrapMode.Clamp;
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half + 0.5f) / half;
                    float dy = (y - half + 0.5f) / half;
                    float edge = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    cachedSoftTex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * edge * (3f - 2f * edge)));
                }
            }
            cachedSoftTex.Apply();
        }

        mat.SetTexture("_BaseMap", cachedSoftTex);
        mat.mainTexture = cachedSoftTex;
        mat.SetColor("_BaseColor", color);
        mat.color = color;
        return mat;
    }
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class WaterUltimateIceBeam : MonoBehaviour
{
    private class IceShardEntry
    {
        public Transform shardTransform;
        public float progress;
        public float speed;
        public float radialNorm;
        public float angleRad;
        public float spinOffset;
        public Vector3 baseScale;
        public bool active;
    }

    private const int SpineNodeCount = 12;

    private GameObject owner;
    private Vector3 cloudAnchor;
    private Vector3 currentGroundTarget;
    public Vector3 GroundTarget => currentGroundTarget;
    private Vector3 desiredGroundTarget;

    private float cloudRadius;
    private float groundRadius;
    private float damagePerSecond;
    private float steerSpeed = 14f;

    private readonly Vector3[] spineNodes = new Vector3[SpineNodeCount];
    private float wobbleAmplitude = 0.28f;
    private float wobbleFrequency = 7.5f;
    private float wobbleWaveDensity = 6.5f;
    private float spineLagSpeed = 6.5f;
    private float whipEnergy = 0f;
    private Vector3 lastGroundTarget;

    private bool isStopping = false;
    private bool hasReachedGround = false;

    private ParticleSystem impactMistParticles;
    private readonly List<IceShardEntry> shards = new List<IceShardEntry>();
    private readonly HashSet<IDamageable> damagedThisFrame = new HashSet<IDamageable>();

    private static Mesh cachedIceCrystalMesh;
    private static Material cachedGlassIceMat;
    private static Texture2D cachedSoftTex;

    public void Initialize(
        GameObject creator,
        Vector3 fixedCloudPoint,
        Vector3 startGroundPoint,
        float topRadius,
        float bottomRadius,
        float dps,
        Material customIceMat)
    {
        owner = creator;
        cloudAnchor = fixedCloudPoint;
        currentGroundTarget = startGroundPoint;
        desiredGroundTarget = startGroundPoint;
        lastGroundTarget = startGroundPoint;
        cloudRadius = Mathf.Max(0.8f, topRadius);
        groundRadius = Mathf.Max(0.45f, bottomRadius);
        damagePerSecond = dps;

        for (int i = 0; i < SpineNodeCount; i++)
        {
            float t = (float)i / (SpineNodeCount - 1);
            spineNodes[i] = Vector3.Lerp(cloudAnchor, currentGroundTarget, t);
        }

        BuildIceShardPool(customIceMat, 85);
        BuildGroundImpactMist();
    }

    public void UpdateGroundTarget(Vector3 newGroundPos, float followSpeed)
    {
        if (isStopping)
        {
            return;
        }
        desiredGroundTarget = newGroundPos;
        steerSpeed = followSpeed;
    }

    public void StopAndDissolve()
    {
        if (isStopping)
        {
            return;
        }
        isStopping = true;
        StartCoroutine(DissolveToGroundRoutine());
    }

    private void Update()
    {
        if (!isStopping)
        {
            currentGroundTarget = Vector3.Lerp(currentGroundTarget, desiredGroundTarget, Time.deltaTime * steerSpeed);

            float moveSpeed = (currentGroundTarget - lastGroundTarget).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            lastGroundTarget = currentGroundTarget;
            whipEnergy = Mathf.Lerp(whipEnergy, Mathf.Clamp(moveSpeed * 0.08f, 0f, 0.65f), Time.deltaTime * 6f);

            if (hasReachedGround)
            {
                ApplyGroundAreaDamage();
            }
        }
        else
        {
            whipEnergy = Mathf.Lerp(whipEnergy, 0f, Time.deltaTime * 4f);
        }

        UpdateDelayedSpine();
        UpdateFallingShards();

        if (impactMistParticles != null)
        {
            impactMistParticles.transform.position = currentGroundTarget + Vector3.up * 0.15f;
        }
    }

    private void UpdateDelayedSpine()
    {
        spineNodes[0] = cloudAnchor;
        spineNodes[SpineNodeCount - 1] = currentGroundTarget;

        Vector3 axis = currentGroundTarget - cloudAnchor;
        Vector3 orthoRight = Vector3.Cross(axis, Vector3.up);
        if (orthoRight.sqrMagnitude < 0.001f)
        {
            orthoRight = Vector3.right;
        }
        orthoRight.Normalize();
        Vector3 orthoForward = Vector3.Cross(orthoRight, axis.normalized).normalized;

        float totalWobble = wobbleAmplitude + whipEnergy;

        for (int i = 1; i < SpineNodeCount - 1; i++)
        {
            float t = (float)i / (SpineNodeCount - 1);
            Vector3 idealPos = Vector3.Lerp(cloudAnchor, currentGroundTarget, t);

            float lagFactor = Mathf.Lerp(spineLagSpeed * 0.65f, spineLagSpeed * 1.45f, t);
            Vector3 laggedPos = Vector3.Lerp(spineNodes[i], idealPos, Time.deltaTime * lagFactor);

            float arch = Mathf.Sin(t * Mathf.PI);
            float waveA = Mathf.Sin((Time.time * wobbleFrequency) - (t * wobbleWaveDensity));
            float waveB = Mathf.Cos((Time.time * (wobbleFrequency * 0.72f)) - (t * (wobbleWaveDensity * 1.3f)));
            Vector3 wobbleOffset = ((orthoRight * waveA) + (orthoForward * waveB * 0.65f)) * (totalWobble * arch * Time.deltaTime * 5f);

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
        tangentDir = seg.sqrMagnitude > 0.0001f ? seg.normalized : (currentGroundTarget - cloudAnchor).normalized;
        return pos;
    }

    private void ApplyGroundAreaDamage()
    {
        damagedThisFrame.Clear();
        Collider[] hits = Physics.OverlapSphere(currentGroundTarget, groundRadius + 0.35f, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++)
        {
            if (owner != null && hits[i].transform.IsChildOf(owner.transform))
            {
                continue;
            }

            IDamageable target = hits[i].GetComponentInParent<IDamageable>();
            if (target != null && damagedThisFrame.Add(target))
            {
                target.TakeDamage(damagePerSecond * Time.deltaTime, ElementType.Water, owner);
            }
        }
    }

    private void UpdateFallingShards()
    {
        float dist = Mathf.Max(1.0f, Vector3.Distance(cloudAnchor, currentGroundTarget));

        for (int i = 0; i < shards.Count; i++)
        {
            IceShardEntry s = shards[i];
            if (!s.active || s.shardTransform == null)
            {
                continue;
            }

            s.progress += (s.speed / dist) * Time.deltaTime;

            if (s.progress < 0f)
            {
                if (s.shardTransform.gameObject.activeSelf)
                {
                    s.shardTransform.gameObject.SetActive(false);
                }
                continue;
            }

            if (!s.shardTransform.gameObject.activeSelf)
            {
                s.shardTransform.gameObject.SetActive(true);
            }

            if (s.progress >= 1f)
            {
                if (!hasReachedGround)
                {
                    hasReachedGround = true;
                    if (impactMistParticles != null && !isStopping)
                    {
                        var em = impactMistParticles.emission;
                        em.enabled = true;
                    }
                }

                if (isStopping)
                {
                    s.active = false;
                    s.shardTransform.gameObject.SetActive(false);
                    continue;
                }
                else
                {
                    s.progress -= 1f;
                    s.radialNorm = Mathf.Sqrt(Random.value);
                    s.angleRad = Random.Range(0f, Mathf.PI * 2f);
                }
            }

            Vector3 dir;
            Vector3 centerOnSpine = SampleSpinePosition(s.progress, out dir);

            Vector3 orthoRight = Vector3.Cross(dir, Vector3.up);
            if (orthoRight.sqrMagnitude < 0.001f)
            {
                orthoRight = Vector3.right;
            }
            orthoRight.Normalize();
            Vector3 orthoForward = Vector3.Cross(orthoRight, dir).normalized;

            float radiusAtT = Mathf.Lerp(cloudRadius, groundRadius, s.progress) * s.radialNorm;
            Vector3 radialOffset = (orthoRight * Mathf.Cos(s.angleRad) + orthoForward * Mathf.Sin(s.angleRad)) * radiusAtT;

            s.shardTransform.position = centerOnSpine + radialOffset;

            // Align crystal's local Y axis straight along the downward travel vector and spin only around that axis
            Quaternion alignDown = Quaternion.FromToRotation(Vector3.down, dir);
            Quaternion axialSpin = Quaternion.AngleAxis(s.spinOffset + (Time.time * 180f), Vector3.up);
            s.shardTransform.rotation = alignDown * axialSpin;

            float topFade = Mathf.Clamp01(s.progress / 0.08f);
            float bottomFade = s.progress > 0.88f ? Mathf.InverseLerp(1f, 0.88f, s.progress) : 1f;
            s.shardTransform.localScale = s.baseScale * (topFade * bottomFade);
        }
    }

    private IEnumerator DissolveToGroundRoutine()
    {
        if (impactMistParticles != null)
        {
            var em = impactMistParticles.emission;
            em.enabled = false;
        }

        for (int i = 0; i < shards.Count; i++)
        {
            if (shards[i].progress < 0f)
            {
                shards[i].active = false;
                if (shards[i].shardTransform != null)
                {
                    shards[i].shardTransform.gameObject.SetActive(false);
                }
            }
        }

        yield return new WaitForSeconds(0.85f);
        Destroy(gameObject);
    }

    private void BuildIceShardPool(Material customIceMat, int count)
    {
        Mesh crystalMesh = GetIceCrystalMesh();
        Material matToUse = customIceMat != null ? customIceMat : GetGlassIceMaterial();

        for (int i = 0; i < count; i++)
        {
            GameObject shardObj = new GameObject("IceConeShard_" + i);
            shardObj.transform.SetParent(transform, false);
            shardObj.SetActive(false);

            MeshFilter mf = shardObj.AddComponent<MeshFilter>();
            mf.sharedMesh = crystalMesh;

            MeshRenderer mr = shardObj.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.sharedMaterial = matToUse;

            Vector3 scale = new Vector3(
                Random.Range(0.07f, 0.15f),
                Random.Range(0.65f, 1.35f),
                Random.Range(0.07f, 0.15f)
            );
            shardObj.transform.localScale = scale;

            shards.Add(new IceShardEntry
            {
                shardTransform = shardObj.transform,
                progress = -((float)i / count) * 0.95f,
                speed = Random.Range(24f, 34f),
                radialNorm = Mathf.Sqrt(Random.value),
                angleRad = Random.Range(0f, Mathf.PI * 2f),
                spinOffset = Random.Range(0f, 360f),
                baseScale = scale,
                active = true
            });
        }
    }

    private void BuildGroundImpactMist()
    {
        GameObject mistObj = new GameObject("VFX_IceConeImpact");
        mistObj.transform.SetParent(transform, false);
        mistObj.transform.position = currentGroundTarget + Vector3.up * 0.15f;

        impactMistParticles = mistObj.AddComponent<ParticleSystem>();
        var main = impactMistParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.30f, 0.65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
        main.gravityModifier = 0.25f;
        main.startColor = new Color(0.74f, 0.94f, 1.0f, 0.72f);

        var em = impactMistParticles.emission;
        em.rateOverTime = 95f;
        em.enabled = false;

        var shape = impactMistParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = groundRadius * 0.90f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var sizeOverLife = impactMistParticles.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.85f, 1f, 0.05f));

        ParticleSystemRenderer psr = mistObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = CreateImpactMistMaterial();
    }

    private static Mesh GetIceCrystalMesh()
    {
        if (cachedIceCrystalMesh != null)
        {
            return cachedIceCrystalMesh;
        }

        Vector3[] verts = new Vector3[]
        {
            new Vector3(0f, 0.5f, 0f),
            new Vector3(0.5f, 0f, 0f),
            new Vector3(0f, 0f, 0.5f),
            new Vector3(-0.5f, 0f, 0f),
            new Vector3(0f, 0f, -0.5f),
            new Vector3(0f, -0.5f, 0f)
        };

        int[] tris = new int[]
        {
            0, 2, 1,  0, 3, 2,  0, 4, 3,  0, 1, 4,
            5, 1, 2,  5, 2, 3,  5, 3, 4,  5, 4, 1
        };

        Mesh mesh = new Mesh { name = "IceCrystalShard" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        cachedIceCrystalMesh = mesh;
        return cachedIceCrystalMesh;
    }

    private static Material GetGlassIceMaterial()
    {
        if (cachedGlassIceMat != null)
        {
            return cachedGlassIceMat;
        }

        Shader glassShader = Shader.Find("Gio/IceShardGlass");
        if (glassShader != null)
        {
            cachedGlassIceMat = new Material(glassShader);
            return cachedGlassIceMat;
        }

        Shader fallback = Shader.Find("Universal Render Pipeline/Unlit");
        if (fallback == null)
        {
            fallback = Shader.Find("Sprites/Default");
        }

        cachedGlassIceMat = new Material(fallback);
        cachedGlassIceMat.SetFloat("_Surface", 1f);
        cachedGlassIceMat.SetFloat("_Blend", 0f);
        cachedGlassIceMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        cachedGlassIceMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        cachedGlassIceMat.SetInt("_ZWrite", 0);
        cachedGlassIceMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        cachedGlassIceMat.renderQueue = (int)RenderQueue.Transparent;

        Color iceCol = new Color(0.68f, 0.92f, 1.0f, 0.58f);
        cachedGlassIceMat.SetColor("_BaseColor", iceCol);
        cachedGlassIceMat.color = iceCol;
        return cachedGlassIceMat;
    }

    private static Material CreateImpactMistMaterial()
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
        return mat;
    }
}
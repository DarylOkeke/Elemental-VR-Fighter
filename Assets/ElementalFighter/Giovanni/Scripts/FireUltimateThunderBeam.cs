using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class FireUltimateThunderBeam : MonoBehaviour
{
    private const int SpineNodeCount = 16;

    private class ThunderStrand
    {
        public LineRenderer line;
        public float angleRad;
        public float radiusFraction;
        public float noiseSeed;
        public float jagScale;
        public float swirlDir;
    }

    private GameObject owner;
    private Vector3 cloudAnchor;
    private Vector3 currentGroundTarget;
    public Vector3 GroundTarget => currentGroundTarget;
    private Vector3 desiredGroundTarget;

    private float cloudConeRadius;
    private float groundConeRadius;
    private float damagePerSecond;
    private float steerSpeed = 14f;

    private float flameDragDuration = 0.42f;
    private float beamAge = 0f;
    private bool thunderActive = false;
    private bool isStopping = false;

    private readonly Vector3[] spineNodes = new Vector3[SpineNodeCount];
    private readonly Vector3[] spineVelocities = new Vector3[SpineNodeCount];
    private float springStiffness = 78f;
    private float springDamping = 6.2f;
    private float whipEnergy = 0f;
    private Vector3 lastGroundTarget;

    private LineRenderer flameLine;
    private Material flameMatInstance;

    private readonly List<ThunderStrand> thunderStrands = new List<ThunderStrand>();
    private Material thunderMatInstance;

    private Light impactLight;
    private Light midBeamLight;
    private float lightFadeMultiplier = 0f;

    private ParticleSystem flameDragParticles;
    private ParticleSystem thunderSparks;
    private readonly HashSet<IDamageable> damagedThisFrame = new HashSet<IDamageable>();

    private static Texture2D cachedSoftTex;

    public void Initialize(
        GameObject creator,
        Vector3 fixedCloudPoint,
        Vector3 startGroundPoint,
        float topConeRadius,
        float bottomConeRadius,
        float dps)
    {
        owner = creator;
        cloudAnchor = fixedCloudPoint;
        currentGroundTarget = startGroundPoint;
        desiredGroundTarget = startGroundPoint;
        lastGroundTarget = startGroundPoint;
        cloudConeRadius = Mathf.Max(1.0f, topConeRadius);
        groundConeRadius = Mathf.Max(0.55f, bottomConeRadius);
        damagePerSecond = dps;

        for (int i = 0; i < SpineNodeCount; i++)
        {
            float t = (float)i / (SpineNodeCount - 1);
            spineNodes[i] = Vector3.Lerp(cloudAnchor, currentGroundTarget, t);
            spineVelocities[i] = Vector3.zero;
        }

        BuildFlameDragVisuals();
        BuildThunderConeVisuals();
        BuildThunderLights();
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
        StartCoroutine(DissolveBeamRoutine());
    }

    private void Update()
    {
        beamAge += Time.deltaTime;

        if (!isStopping)
        {
            currentGroundTarget = Vector3.Lerp(currentGroundTarget, desiredGroundTarget, Time.deltaTime * steerSpeed);

            float moveSpeed = (currentGroundTarget - lastGroundTarget).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            lastGroundTarget = currentGroundTarget;
            whipEnergy = Mathf.Lerp(whipEnergy, Mathf.Clamp(moveSpeed * 0.14f, 0f, 1.15f), Time.deltaTime * 8f);
        }
        else
        {
            whipEnergy = Mathf.Lerp(whipEnergy, 0f, Time.deltaTime * 5f);
        }

        UpdateBouncySpine();

        if (!thunderActive)
        {
            UpdateFlameDragDownStage();
        }
        else
        {
            UpdateThunderStage();
        }
    }

    private void UpdateBouncySpine()
    {
        spineNodes[0] = cloudAnchor;
        spineNodes[SpineNodeCount - 1] = currentGroundTarget;

        Vector3 axis = currentGroundTarget - cloudAnchor;
        Vector3 dir = axis.sqrMagnitude > 0.001f ? axis.normalized : Vector3.down;
        Vector3 orthoRight = Vector3.Cross(dir, Vector3.up);
        if (orthoRight.sqrMagnitude < 0.001f)
        {
            orthoRight = Vector3.right;
        }
        orthoRight.Normalize();
        Vector3 orthoForward = Vector3.Cross(orthoRight, dir).normalized;

        float dt = Mathf.Min(Time.deltaTime, 0.033f);

        for (int i = 1; i < SpineNodeCount - 1; i++)
        {
            float t = (float)i / (SpineNodeCount - 1);
            float arch = Mathf.Sin(t * Mathf.PI);

            float bounceWave = Mathf.Sin((Time.time * 13.5f) - (t * 8.0f)) * (0.34f + whipEnergy * 0.55f) * arch;
            float sideWave = Mathf.Cos((Time.time * 10.2f) - (t * 6.5f)) * (0.24f + whipEnergy * 0.40f) * arch;
            Vector3 targetNode = Vector3.Lerp(cloudAnchor, currentGroundTarget, t)
                + (orthoRight * bounceWave)
                + (orthoForward * sideWave);

            Vector3 force = (targetNode - spineNodes[i]) * springStiffness;
            spineVelocities[i] += force * dt;
            spineVelocities[i] *= Mathf.Exp(-springDamping * dt);
            spineNodes[i] += spineVelocities[i] * dt;
        }
    }

    private void UpdateFlameDragDownStage()
    {
        float dragT = Mathf.Clamp01(beamAge / Mathf.Max(0.1f, flameDragDuration));
        float easedDrag = 1f - Mathf.Pow(1f - dragT, 2.2f);

        if (flameLine != null)
        {
            flameLine.enabled = true;
            for (int i = 0; i < SpineNodeCount; i++)
            {
                float nodeT = ((float)i / (SpineNodeCount - 1)) * easedDrag;
                flameLine.SetPosition(i, SampleSpine(nodeT));
            }
        }

        if (flameDragParticles != null)
        {
            flameDragParticles.transform.position = SampleSpine(easedDrag);
        }

        if (dragT >= 1f && !isStopping)
        {
            ActivateThunderTransition();
        }
    }

    private void ActivateThunderTransition()
    {
        thunderActive = true;
        lightFadeMultiplier = 1f;

        if (flameDragParticles != null)
        {
            var em = flameDragParticles.emission;
            em.enabled = false;
        }

        for (int s = 0; s < thunderStrands.Count; s++)
        {
            if (thunderStrands[s].line != null)
            {
                thunderStrands[s].line.enabled = true;
            }
        }

        if (thunderSparks != null)
        {
            var em = thunderSparks.emission;
            em.enabled = true;
        }

        if (impactLight != null) impactLight.enabled = true;
        if (midBeamLight != null) midBeamLight.enabled = true;

        for (int i = 1; i < SpineNodeCount - 1; i++)
        {
            float arch = Mathf.Sin(((float)i / (SpineNodeCount - 1)) * Mathf.PI);
            spineVelocities[i] += Random.onUnitSphere * (4.5f * arch);
        }
    }

    private void UpdateThunderStage()
    {
        if (flameLine != null && flameLine.enabled)
        {
            float flameFade = 1f - Mathf.Clamp01((beamAge - flameDragDuration) / 0.22f);
            if (flameMatInstance != null && flameMatInstance.HasProperty("_Fade"))
            {
                flameMatInstance.SetFloat("_Fade", flameFade);
            }
            for (int i = 0; i < SpineNodeCount; i++)
            {
                flameLine.SetPosition(i, spineNodes[i]);
            }
            if (flameFade <= 0.01f)
            {
                flameLine.enabled = false;
            }
        }

        Vector3 axis = currentGroundTarget - cloudAnchor;
        Vector3 dir = axis.sqrMagnitude > 0.001f ? axis.normalized : Vector3.down;
        Vector3 orthoRight = Vector3.Cross(dir, Vector3.up);
        if (orthoRight.sqrMagnitude < 0.001f)
        {
            orthoRight = Vector3.right;
        }
        orthoRight.Normalize();
        Vector3 orthoForward = Vector3.Cross(orthoRight, dir).normalized;

        // Position every thin thunder strand along the tapering cone (wide at cloud -> narrower at ground)
        for (int s = 0; s < thunderStrands.Count; s++)
        {
            ThunderStrand strand = thunderStrands[s];
            if (strand.line == null) continue;

            for (int i = 0; i < SpineNodeCount; i++)
            {
                float t = (float)i / (SpineNodeCount - 1);
                float arch = Mathf.Sin(t * Mathf.PI);
                Vector3 basePos = spineNodes[i];

                // Cone radius offset from cloudConeRadius at top to groundConeRadius at bottom
                float coneRad = Mathf.Lerp(cloudConeRadius, groundConeRadius, t) * strand.radiusFraction;
                float swirlAng = strand.angleRad + (t * 0.55f * strand.swirlDir) + (Mathf.Sin(Time.time * 4.2f + strand.noiseSeed) * 0.22f);
                Vector3 coneOffset = (orthoRight * Mathf.Cos(swirlAng) + orthoForward * Mathf.Sin(swirlAng)) * coneRad;

                // High-frequency electric crackle jag
                float jagX = (Mathf.PerlinNoise(i * 1.9f + strand.noiseSeed, Time.time * 42f) - 0.5f) * strand.jagScale * (0.25f + arch * 0.75f);
                float jagZ = (Mathf.PerlinNoise(i * 2.4f + strand.noiseSeed + 11.3f, Time.time * 42f) - 0.5f) * strand.jagScale * (0.25f + arch * 0.75f);
                Vector3 jagOffset = (orthoRight * jagX) + (orthoForward * jagZ);

                strand.line.SetPosition(i, basePos + coneOffset + jagOffset);
            }
        }

        if (thunderSparks != null)
        {
            thunderSparks.transform.position = currentGroundTarget + Vector3.up * 0.15f;
        }

        // Dynamic electric blue illumination with jittered offset
        float flicker = 0.72f + 0.55f * Mathf.PerlinNoise(Time.time * 42f, 4.7f);
        if (impactLight != null)
        {
            Vector3 lightOffset = new Vector3(
                (Mathf.PerlinNoise(Time.time * 28f, 1.1f) - 0.5f) * 0.55f,
                1.35f,
                (Mathf.PerlinNoise(Time.time * 28f, 6.3f) - 0.5f) * 0.55f
            );
            impactLight.transform.position = currentGroundTarget + lightOffset;
            impactLight.intensity = 17.0f * flicker * lightFadeMultiplier;
        }

        if (midBeamLight != null)
        {
            midBeamLight.transform.position = spineNodes[SpineNodeCount / 2];
            midBeamLight.intensity = 12.0f * flicker * lightFadeMultiplier;
        }

        if (!isStopping)
        {
            ApplyGroundAreaDamage();
        }
    }

    private Vector3 SampleSpine(float t)
    {
        float scaled = Mathf.Clamp01(t) * (SpineNodeCount - 1);
        int idxA = Mathf.FloorToInt(scaled);
        int idxB = Mathf.Min(idxA + 1, SpineNodeCount - 1);
        return Vector3.Lerp(spineNodes[idxA], spineNodes[idxB], scaled - idxA);
    }

    private void ApplyGroundAreaDamage()
    {
        damagedThisFrame.Clear();
        Collider[] hits = Physics.OverlapSphere(currentGroundTarget, groundConeRadius + 0.45f, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++)
        {
            if (owner != null && hits[i].transform.IsChildOf(owner.transform))
            {
                continue;
            }

            IDamageable target = hits[i].GetComponentInParent<IDamageable>();
            if (target != null && damagedThisFrame.Add(target))
            {
                target.TakeDamage(damagePerSecond * Time.deltaTime, ElementType.Fire, owner);
            }
        }
    }

    private IEnumerator DissolveBeamRoutine()
    {
        if (flameDragParticles != null)
        {
            var em = flameDragParticles.emission;
            em.enabled = false;
        }
        if (thunderSparks != null)
        {
            var em = thunderSparks.emission;
            em.enabled = false;
        }

        float fadeDur = 0.35f;
        float elapsed = 0f;
        while (elapsed < fadeDur)
        {
            elapsed += Time.deltaTime;
            float remain = 1f - Mathf.Clamp01(elapsed / fadeDur);
            lightFadeMultiplier = remain;

            if (flameMatInstance != null && flameMatInstance.HasProperty("_Fade"))
            {
                flameMatInstance.SetFloat("_Fade", remain);
            }
            if (thunderMatInstance != null && thunderMatInstance.HasProperty("_Fade"))
            {
                thunderMatInstance.SetFloat("_Fade", remain);
            }

            yield return null;
        }

        if (impactLight != null) impactLight.enabled = false;
        if (midBeamLight != null) midBeamLight.enabled = false;

        Destroy(gameObject, 0.5f);
    }

    private void BuildFlameDragVisuals()
    {
        flameMatInstance = CreateShaderMaterial("Gio/FireUltFlamethrower", new Color(1.0f, 0.45f, 0.06f, 0.9f));

        GameObject flameObj = new GameObject("FlameDragStream");
        flameObj.transform.SetParent(transform, false);
        flameLine = flameObj.AddComponent<LineRenderer>();
        flameLine.useWorldSpace = true;
        flameLine.positionCount = SpineNodeCount;
        flameLine.textureMode = LineTextureMode.Stretch;
        flameLine.numCapVertices = 4;
        flameLine.shadowCastingMode = ShadowCastingMode.Off;
        flameLine.receiveShadows = false;
        flameLine.material = flameMatInstance;

        // Wider, more powerful flamethrower diameter tapering in a cone from cloud to ground
        AnimationCurve flameWidth = new AnimationCurve();
        flameWidth.AddKey(0f, 2.75f);
        flameWidth.AddKey(0.60f, 1.85f);
        flameWidth.AddKey(1f, 1.25f);
        flameLine.widthCurve = flameWidth;

        GameObject fxObj = new GameObject("VFX_FlameDragTip");
        fxObj.transform.SetParent(transform, false);
        fxObj.transform.position = cloudAnchor;

        flameDragParticles = fxObj.AddComponent<ParticleSystem>();
        var main = flameDragParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.50f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 4.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.92f);
        main.startColor = new Color(1.0f, 0.52f, 0.08f, 0.88f);

        var em = flameDragParticles.emission;
        em.rateOverTime = 115f;

        var shape = flameDragParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.85f;

        ParticleSystemRenderer psr = fxObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = CreateParticleMaterial(new Color(1.0f, 0.58f, 0.12f, 0.9f), true);
    }

    private void BuildThunderConeVisuals()
    {
        thunderMatInstance = CreateShaderMaterial("Gio/FireUltThunder", new Color(0.22f, 0.68f, 1.0f, 1.0f));
        thunderStrands.Clear();

        // 1. Thin central electric core bolt
        thunderStrands.Add(new ThunderStrand
        {
            line = CreateThunderLine("ThunderBolt_Core", 0.22f, 0.15f),
            angleRad = 0f,
            radiusFraction = 0.0f,
            noiseSeed = 1.3f,
            jagScale = 0.65f,
            swirlDir = 1f
        });

        // 2. 6 thin perimeter bolts forming a wide cone (wide at cloud, narrower at ground)
        int outerCount = 6;
        for (int i = 0; i < outerCount; i++)
        {
            float baseAngle = ((float)i / outerCount) * Mathf.PI * 2f;
            float radFrac = (i % 2 == 0) ? 1.0f : 0.72f;
            float topW = (i % 2 == 0) ? 0.13f : 0.10f;
            float botW = (i % 2 == 0) ? 0.09f : 0.07f;

            thunderStrands.Add(new ThunderStrand
            {
                line = CreateThunderLine("ThunderConeBolt_" + i, topW, botW),
                angleRad = baseAngle,
                radiusFraction = radFrac,
                noiseSeed = 4.7f + (i * 5.3f),
                jagScale = 0.95f,
                swirlDir = (i % 2 == 0) ? 1f : -1f
            });
        }

        // Electric blue ground strike sparks across the bottom of the thunder cone
        GameObject sparkObj = new GameObject("VFX_ThunderGroundSparks");
        sparkObj.transform.SetParent(transform, false);
        sparkObj.transform.position = currentGroundTarget + Vector3.up * 0.15f;

        thunderSparks = sparkObj.AddComponent<ParticleSystem>();
        var main = thunderSparks.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.gravityModifier = 0.45f;
        main.startColor = new Color(0.52f, 0.86f, 1.0f, 1.0f);

        var em = thunderSparks.emission;
        em.rateOverTime = 130f;
        em.enabled = false;

        var shape = thunderSparks.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = groundConeRadius * 0.90f;

        var sizeOverLife = thunderSparks.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        ParticleSystemRenderer psr = sparkObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.velocityScale = 0.05f;
        psr.lengthScale = 3.2f;
        psr.sharedMaterial = CreateParticleMaterial(new Color(0.55f, 0.88f, 1.0f, 1.0f), true);
    }

    private LineRenderer CreateThunderLine(string objName, float topWidth, float bottomWidth)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(transform, false);
        LineRenderer lr = obj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = SpineNodeCount;
        lr.textureMode = LineTextureMode.Stretch;
        lr.numCapVertices = 3;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = thunderMatInstance;
        lr.enabled = false;

        AnimationCurve curve = new AnimationCurve();
        curve.AddKey(0f, topWidth);
        curve.AddKey(1f, bottomWidth);
        lr.widthCurve = curve;
        return lr;
    }

    private void BuildThunderLights()
    {
        Color electricBlueLight = new Color(0.42f, 0.76f, 1.0f);

        GameObject impLightObj = new GameObject("ThunderImpactLight");
        impLightObj.transform.SetParent(transform, false);
        impactLight = impLightObj.AddComponent<Light>();
        impactLight.type = LightType.Point;
        impactLight.color = electricBlueLight;
        impactLight.range = 16.0f;
        impactLight.intensity = 0f;
        impactLight.shadows = LightShadows.None;
        impactLight.enabled = false;

        GameObject midLightObj = new GameObject("ThunderMidBeamLight");
        midLightObj.transform.SetParent(transform, false);
        midBeamLight = midLightObj.AddComponent<Light>();
        midBeamLight.type = LightType.Point;
        midBeamLight.color = electricBlueLight;
        midBeamLight.range = 16.0f;
        midBeamLight.intensity = 0f;
        midBeamLight.shadows = LightShadows.None;
        midBeamLight.enabled = false;
    }

    private void OnDestroy()
    {
        if (flameMatInstance != null) Destroy(flameMatInstance);
        if (thunderMatInstance != null) Destroy(thunderMatInstance);
    }

    private static Material CreateShaderMaterial(string shaderName, Color fallbackColor)
    {
        Shader s = Shader.Find(shaderName);
        if (s != null)
        {
            return new Material(s);
        }

        Shader fallback = Shader.Find("Universal Render Pipeline/Unlit");
        if (fallback == null) fallback = Shader.Find("Sprites/Default");
        Material mat = new Material(fallback);
        mat.SetFloat("_Surface", 1f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.One);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.SetColor("_BaseColor", fallbackColor);
        mat.color = fallbackColor;
        return mat;
    }

    private static Material CreateParticleMaterial(Color color, bool additive)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");

        Material mat = new Material(s);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", additive ? 1f : 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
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
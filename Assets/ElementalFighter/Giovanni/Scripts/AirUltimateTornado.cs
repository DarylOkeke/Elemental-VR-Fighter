using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class AirUltimateTornado : MonoBehaviour
{
    private GameObject owner;
    private Vector3 currentPos;
    private Vector3 desiredPos;
    private Vector3 moveVelocity;
    private float maxMoveSpeed = 6.5f;
    private float moveSmoothTime = 0.48f;

    private float tornadoHeight;
    private float baseRadius;
    private float topRadius;
    private float damagePerSecond;

    private bool isStopping = false;
    private float unfurlProgress = 0f;
    private float unfurlDuration = 0.65f;

    // Spring-physics upper column drag lag & wobble
    private Vector3 laggedTopWorldXZ;
    private Vector3 topLagVelocity;
    private float dragSpringStiffness = 18f;
    private float dragSpringDamping = 4.2f;

    private Transform funnelRoot;
    private Transform topCrownTransform;
    private readonly List<Transform> funnelLayers = new List<Transform>();
    private readonly List<Material> funnelMaterials = new List<Material>();
    private readonly List<ParticleSystem> tornadoParticles = new List<ParticleSystem>();

    private Light tornadoFrostLight;
    private float lightFade = 1f;

    private readonly HashSet<IDamageable> damagedThisFrame = new HashSet<IDamageable>();
    private static Texture2D cachedSoftTex;

    public void Initialize(
        GameObject creator,
        Vector3 startGroundPos,
        float height,
        float bottomRadius,
        float crownRadius,
        float dps,
        float formationDuration = 0.65f)
    {
        owner = creator;
        currentPos = startGroundPos;
        desiredPos = startGroundPos;
        laggedTopWorldXZ = new Vector3(startGroundPos.x, 0f, startGroundPos.z);
        tornadoHeight = Mathf.Max(6f, height);
        baseRadius = Mathf.Max(1.2f, bottomRadius);
        topRadius = Mathf.Max(3.0f, crownRadius);
        damagePerSecond = dps;
        unfurlDuration = Mathf.Max(0.25f, formationDuration);

        transform.position = currentPos;

        BuildTornadoFunnelLayers();
        BuildTornadoWindAndDebris();
        BuildFrostLight();
    }

    public void UpdateTargetPosition(Vector3 newGroundPos, float maxSpeed)
    {
        if (isStopping)
        {
            return;
        }
        desiredPos = newGroundPos;
        maxMoveSpeed = Mathf.Max(2.0f, maxSpeed);
    }

    public void StopAndDissolve()
    {
        if (isStopping)
        {
            return;
        }
        isStopping = true;
        StartCoroutine(DissolveTornadoRoutine());
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.033f);

        if (!isStopping)
        {
            // Slower, weighted movement with momentum so the superthick tornado feels massive
            currentPos = Vector3.SmoothDamp(currentPos, desiredPos, ref moveVelocity, moveSmoothTime, maxMoveSpeed, Time.deltaTime);
            transform.position = currentPos;
        }

        // Spiral top-down unfurl as the cloud dissolves downward into the tornado
        if (unfurlProgress < 1f)
        {
            unfurlProgress = Mathf.Clamp01(unfurlProgress + (Time.deltaTime / unfurlDuration));
            float eased = 1f - Mathf.Pow(1f - unfurlProgress, 2.2f);
            for (int i = 0; i < funnelMaterials.Count; i++)
            {
                if (funnelMaterials[i] != null && funnelMaterials[i].HasProperty("_UnfurlProgress"))
                {
                    funnelMaterials[i].SetFloat("_UnfurlProgress", eased);
                }
            }
        }

        // Underdamped spring physics on the upper funnel creates realistic drag delay and wobble
        Vector3 baseXZ = new Vector3(currentPos.x, 0f, currentPos.z);
        Vector3 springForce = (baseXZ - laggedTopWorldXZ) * dragSpringStiffness;
        topLagVelocity += springForce * dt;
        topLagVelocity *= Mathf.Exp(-dragSpringDamping * dt);
        laggedTopWorldXZ += topLagVelocity * dt;

        Vector3 dragOffset = laggedTopWorldXZ - baseXZ;
        dragOffset = Vector3.ClampMagnitude(dragOffset, 3.6f);

        // Add subtle organic idle wobble on top of the drag lag
        Vector3 wobbleExtra = new Vector3(
            Mathf.Sin(Time.time * 3.1f) * 0.35f,
            0f,
            Mathf.Cos(Time.time * 2.6f) * 0.35f
        );
        Vector3 totalUpperOffset = dragOffset + wobbleExtra;

        for (int i = 0; i < funnelMaterials.Count; i++)
        {
            if (funnelMaterials[i] != null && funnelMaterials[i].HasProperty("_DragLagOffset"))
            {
                funnelMaterials[i].SetVector("_DragLagOffset", new Vector4(totalUpperOffset.x, 0f, totalUpperOffset.z, 0f));
            }
        }

        if (topCrownTransform != null)
        {
            topCrownTransform.position = new Vector3(
                currentPos.x + totalUpperOffset.x,
                currentPos.y + tornadoHeight - 0.6f,
                currentPos.z + totalUpperOffset.z
            );
        }

        // Spin nested funnel layers at different speeds for superthick volumetric depth
        for (int i = 0; i < funnelLayers.Count; i++)
        {
            if (funnelLayers[i] != null)
            {
                float speed = (i == 0) ? 220f : (i == 1 ? -155f : 115f);
                funnelLayers[i].Rotate(Vector3.up, speed * Time.deltaTime, Space.Self);
            }
        }

        if (tornadoFrostLight != null)
        {
            float pulse = 0.85f + 0.25f * Mathf.Sin(Time.time * 9.5f);
            tornadoFrostLight.intensity = 10.5f * pulse * lightFade * unfurlProgress;
        }

        if (!isStopping && unfurlProgress >= 0.72f)
        {
            ApplyTornadoDamage();
        }
    }

    private void ApplyTornadoDamage()
    {
        damagedThisFrame.Clear();
        Vector3 p0 = currentPos + Vector3.up * 0.6f;
        Vector3 p1 = currentPos + Vector3.up * (tornadoHeight * 0.65f);
        Collider[] hits = Physics.OverlapCapsule(p0, p1, baseRadius + 0.55f, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < hits.Length; i++)
        {
            if (owner != null && hits[i].transform.IsChildOf(owner.transform))
            {
                continue;
            }

            IDamageable target = hits[i].GetComponentInParent<IDamageable>();
            if (target != null && damagedThisFrame.Add(target))
            {
                target.TakeDamage(damagePerSecond * Time.deltaTime, ElementType.Air, owner);
            }
        }
    }

    private IEnumerator DissolveTornadoRoutine()
    {
        for (int i = 0; i < tornadoParticles.Count; i++)
        {
            if (tornadoParticles[i] != null)
            {
                var em = tornadoParticles[i].emission;
                em.enabled = false;
            }
        }

        float fadeDur = 0.75f;
        float elapsed = 0f;
        Vector3 startScale = funnelRoot != null ? funnelRoot.localScale : Vector3.one;

        while (elapsed < fadeDur)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fadeDur);
            float remain = 1f - t;
            lightFade = remain;

            for (int i = 0; i < funnelMaterials.Count; i++)
            {
                if (funnelMaterials[i] != null && funnelMaterials[i].HasProperty("_Fade"))
                {
                    funnelMaterials[i].SetFloat("_Fade", remain);
                }
            }

            if (funnelRoot != null)
            {
                funnelRoot.localScale = new Vector3(
                    startScale.x * Mathf.Lerp(1f, 1.35f, t),
                    startScale.y * Mathf.Lerp(1f, 0.75f, t),
                    startScale.z * Mathf.Lerp(1f, 1.35f, t)
                );
            }

            yield return null;
        }

        if (tornadoFrostLight != null)
        {
            tornadoFrostLight.enabled = false;
        }

        Destroy(gameObject, 1.0f);
    }

    private void BuildTornadoFunnelLayers()
    {
        GameObject rootObj = new GameObject("TornadoFunnelRoot");
        rootObj.transform.SetParent(transform, false);
        funnelRoot = rootObj.transform;

        Shader funnelShader = Shader.Find("Gio/AirUltTornadoFunnel");

        float[] radiusMultipliers = new float[] { 0.62f, 1.00f, 1.32f };
        float[] coreAlphas = new float[] { 0.82f, 0.64f, 0.42f };

        for (int i = 0; i < radiusMultipliers.Length; i++)
        {
            float mult = radiusMultipliers[i];
            GameObject layerObj = new GameObject("TornadoLayer_" + i);
            layerObj.transform.SetParent(funnelRoot, false);

            MeshFilter mf = layerObj.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildSuperthickFunnelMesh(baseRadius * mult, topRadius * mult, tornadoHeight, 28, 18);

            MeshRenderer mr = layerObj.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Material mat = CreateFunnelMaterial(funnelShader, coreAlphas[i], i);
            mr.material = mat;

            funnelLayers.Add(layerObj.transform);
            funnelMaterials.Add(mat);
        }
    }

    private void BuildTornadoWindAndDebris()
    {
        Material windMat = CreateWindParticleMaterial(new Color(0.84f, 0.94f, 1.0f, 0.62f));
        funnelMaterials.Add(windMat);

        // 1. Swirling storm-cloud crown riding the lagged upper tip of the tornado
        GameObject crownObj = new GameObject("VFX_TornadoTopCrown");
        crownObj.transform.SetParent(transform, false);
        crownObj.transform.localPosition = new Vector3(0f, tornadoHeight - 0.6f, 0f);
        topCrownTransform = crownObj.transform;

        ParticleSystem crownPs = crownObj.AddComponent<ParticleSystem>();
        var cMain = crownPs.main;
        cMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        cMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        cMain.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
        cMain.startSize = new ParticleSystem.MinMaxCurve(3.6f, 6.2f);
        cMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        cMain.startColor = new Color(0.68f, 0.82f, 0.92f, 1.0f);
        cMain.maxParticles = 95;

        var cEm = crownPs.emission;
        cEm.rateOverTime = 45f;
        cEm.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 38) });

        var cShape = crownPs.shape;
        cShape.shapeType = ParticleSystemShapeType.Donut;
        cShape.radius = topRadius * 0.75f;
        cShape.donutRadius = 1.6f;
        cShape.rotation = new Vector3(90f, 0f, 0f);

        var cVel = crownPs.velocityOverLifetime;
        cVel.enabled = true;
        cVel.orbitalY = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);

        ParticleSystemRenderer cRend = crownObj.GetComponent<ParticleSystemRenderer>();
        cRend.renderMode = ParticleSystemRenderMode.Billboard;
        cRend.sharedMaterial = windMat;
        tornadoParticles.Add(crownPs);

        // 2. Spiral upward wind gusts wrapping the full height of the tornado
        GameObject spiralObj = new GameObject("VFX_TornadoSpiralWinds");
        spiralObj.transform.SetParent(funnelRoot, false);
        spiralObj.transform.localPosition = Vector3.zero;

        ParticleSystem spiralPs = spiralObj.AddComponent<ParticleSystem>();
        var sMain = spiralPs.main;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.8f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.0f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.4f);
        sMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        sMain.startColor = new Color(0.78f, 0.92f, 1.0f, 0.85f);
        sMain.maxParticles = 240;

        var sEm = spiralPs.emission;
        sEm.rateOverTime = 115f;

        var sShape = spiralPs.shape;
        sShape.shapeType = ParticleSystemShapeType.Cone;
        sShape.radius = baseRadius * 0.95f;
        sShape.angle = 16f;
        sShape.rotation = new Vector3(-90f, 0f, 0f);

        var sVel = spiralPs.velocityOverLifetime;
        sVel.enabled = true;
        sVel.orbitalY = new ParticleSystem.MinMaxCurve(4.5f, 7.2f);
        sVel.y = new ParticleSystem.MinMaxCurve(7.5f, 11.5f);

        ParticleSystemRenderer sRend = spiralObj.GetComponent<ParticleSystemRenderer>();
        sRend.renderMode = ParticleSystemRenderMode.Billboard;
        sRend.sharedMaterial = windMat;
        tornadoParticles.Add(spiralPs);

        // 3. Swirling ground dust & wind collar at the base
        GameObject baseObj = new GameObject("VFX_TornadoBaseSwirl");
        baseObj.transform.SetParent(funnelRoot, false);
        baseObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);

        ParticleSystem basePs = baseObj.AddComponent<ParticleSystem>();
        var bMain = basePs.main;
        bMain.simulationSpace = ParticleSystemSimulationSpace.World;
        bMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
        bMain.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.4f);
        bMain.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.65f);
        bMain.startColor = new Color(0.72f, 0.84f, 0.94f, 0.85f);
        bMain.maxParticles = 140;

        var bEm = basePs.emission;
        bEm.rateOverTime = 85f;

        var bShape = basePs.shape;
        bShape.shapeType = ParticleSystemShapeType.Circle;
        bShape.radius = baseRadius * 1.15f;
        bShape.rotation = new Vector3(-90f, 0f, 0f);

        var bVel = basePs.velocityOverLifetime;
        bVel.enabled = true;
        bVel.orbitalY = new ParticleSystem.MinMaxCurve(5.0f, 8.0f);
        bVel.y = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);

        ParticleSystemRenderer bRend = baseObj.GetComponent<ParticleSystemRenderer>();
        bRend.renderMode = ParticleSystemRenderMode.Billboard;
        bRend.sharedMaterial = windMat;
        tornadoParticles.Add(basePs);
    }

    private void BuildFrostLight()
    {
        GameObject lightObj = new GameObject("TornadoFrostLight");
        lightObj.transform.SetParent(funnelRoot, false);
        lightObj.transform.localPosition = new Vector3(0f, 3.2f, 0f);

        tornadoFrostLight = lightObj.AddComponent<Light>();
        tornadoFrostLight.type = LightType.Point;
        tornadoFrostLight.color = new Color(0.55f, 0.86f, 1.0f);
        tornadoFrostLight.range = 18.0f;
        tornadoFrostLight.intensity = 0f;
        tornadoFrostLight.shadows = LightShadows.None;
    }

    private void OnDestroy()
    {
        for (int i = 0; i < funnelMaterials.Count; i++)
        {
            if (funnelMaterials[i] != null)
            {
                Destroy(funnelMaterials[i]);
            }
        }
    }

    private static Mesh BuildSuperthickFunnelMesh(float bottomR, float topR, float height, int radialSegs, int heightSegs)
    {
        int vertCount = (radialSegs + 1) * (heightSegs + 1);
        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[radialSegs * heightSegs * 6];

        int v = 0;
        for (int y = 0; y <= heightSegs; y++)
        {
            float vNorm = (float)y / heightSegs;
            float curve = Mathf.Pow(vNorm, 1.45f);
            float radius = Mathf.Lerp(bottomR, topR, curve);
            float yPos = vNorm * height;

            for (int x = 0; x <= radialSegs; x++)
            {
                float uNorm = (float)x / radialSegs;
                float ang = uNorm * Mathf.PI * 2f;
                verts[v] = new Vector3(Mathf.Cos(ang) * radius, yPos, Mathf.Sin(ang) * radius);
                uvs[v] = new Vector2(uNorm, vNorm);
                v++;
            }
        }

        int t = 0;
        int stride = radialSegs + 1;
        for (int y = 0; y < heightSegs; y++)
        {
            for (int x = 0; x < radialSegs; x++)
            {
                int bl = y * stride + x;
                int br = bl + 1;
                int tl = bl + stride;
                int tr = tl + 1;

                tris[t++] = bl;
                tris[t++] = tl;
                tris[t++] = br;

                tris[t++] = tl;
                tris[t++] = tr;
                tris[t++] = br;
            }
        }

        Mesh mesh = new Mesh { name = "AirUltSuperthickFunnel" };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material CreateFunnelMaterial(Shader shader, float alpha, int layerIndex)
    {
        if (shader != null)
        {
            Material mat = new Material(shader);
            mat.SetColor("_CoreColor", new Color(0.80f, 0.90f, 0.98f, alpha));
            mat.SetFloat("_SpinSpeed", layerIndex == 0 ? 4.4f : (layerIndex == 1 ? -3.4f : 2.6f));
            mat.SetFloat("_TwistStrength", 0.44f);
            mat.SetFloat("_UnfurlProgress", 0f);
            mat.SetFloat("_Fade", 1f);
            return mat;
        }

        Shader fallback = Shader.Find("Universal Render Pipeline/Unlit");
        if (fallback == null) fallback = Shader.Find("Sprites/Default");
        Material fb = new Material(fallback);
        fb.SetFloat("_Surface", 1f);
        fb.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        fb.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        fb.SetInt("_ZWrite", 0);
        fb.renderQueue = (int)RenderQueue.Transparent;
        Color c = new Color(0.74f, 0.88f, 0.98f, alpha * 0.55f);
        fb.SetColor("_BaseColor", c);
        fb.color = c;
        return fb;
    }

    private static Material CreateWindParticleMaterial(Color color)
    {
        Shader windShader = Shader.Find("Gio/AirUltWindParticle");
        if (windShader != null)
        {
            Material mat = new Material(windShader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_UseCenterBand", 0f);
            return mat;
        }

        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");
        Material fb = new Material(s);
        fb.SetFloat("_Surface", 1f);
        fb.SetFloat("_Blend", 0f);
        fb.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        fb.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        fb.SetInt("_ZWrite", 0);
        fb.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        fb.renderQueue = (int)RenderQueue.Transparent;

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

        fb.SetTexture("_BaseMap", cachedSoftTex);
        fb.mainTexture = cachedSoftTex;
        fb.SetColor("_BaseColor", color);
        fb.color = color;
        return fb;
    }
}
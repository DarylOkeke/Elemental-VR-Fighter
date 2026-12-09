using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class FireOrbMove : MonoBehaviour
{
    public enum State
    {
        Igniting,
        IdleHeld,
        Thrown
    }

    [Header("Visuals & Growing Ignition")]
    public Material fireMaterial;
    public float minOrbScale = 0.03f;
    public float fullOrbScale = 0.22f;
    public float igniteDuration = 0.35f;

    [Header("Dynamic Fire Light")]
    public float lightRange = 3.8f;
    public float lightIntensity = 2.6f;

    [Header("Drag Delay (Held)")]
    public float dragLagTime = 0.075f;

    [Header("Chest-Plane Projectile Speed")]
    public float dropSpeedThreshold = 0.5f;
    public float launchSpeedMultiplier = 2.2f;
    public float minLaunchSpeed = 4.0f;
    public float maxLaunchSpeed = 10.5f;
    public float planeRiseResponsiveness = 7.0f;
    public float maxPlaneRiseSpeed = 4.0f;
    public float flightLifetime = 5f;
    public float damage = 18f;

    [Header("Target Magnetism (Subtle Black Hole Pull)")]
    public bool enableTargetMagnet = true;
    public float magnetRadius = 2.5f;
    public float magnetStrength = 3.2f;
    [Range(0f, 0.95f)]
    public float magnetForwardConeDot = 0.35f;

    public bool IsIgnited => currentState == State.IdleHeld;
    public event Action OnIgnited;

    private State currentState;
    private GameObject owner;
    private Transform handAnchor;

    private Rigidbody rb;
    private Collider col;

    private Transform plumeTransform;
    private Material plumeMatInstance;
    private Light fireLight;

    private ParticleSystem idleRisingFlames;
    private ParticleSystem idleRisingSmoke;
    private ParticleSystem idleEmbers;
    private ParticleSystem flightSmokePlume;
    private ParticleSystem flightFlameLicks;

    private Vector3 smoothVelocityRef;
    private float igniteTimer = 0f;
    private float currentOrbSize;

    private bool lockToChestPlane = false;
    private float targetPlaneY = 0f;
    private Vector3 flatLaunchVelocity = Vector3.zero;
    private float activeFlightSpeed = 0f;

    private float throwTime;
    private bool hasHit = false;

    private static Mesh cachedRaindropMesh;
    private static Material cachedFirePuffMat;
    private static Material cachedSmokePuffMat;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        currentOrbSize = minOrbScale;
    }

    public void BeginIgnite(GameObject attacker, Transform hand)
    {
        owner = attacker;
        handAnchor = hand;
        currentState = State.Igniting;
        igniteTimer = 0f;
        lockToChestPlane = false;

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        rb.useGravity = false;

        if (col != null)
        {
            col.isTrigger = true;
            col.enabled = false;
        }

        currentOrbSize = minOrbScale;
        transform.position = hand.position;
        transform.localScale = Vector3.one * minOrbScale;

        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend != null && fireMaterial != null)
        {
            rend.sharedMaterial = fireMaterial;
        }

        SetupFireLight();
        SetupVolumetricPlume();
        SetupIdleRisingFlames();
        SetupIdleRisingSmoke();
        SetupIdleEmbers();

        // Keep smoke off until the orb finishes growing
        SetEmission(idleRisingSmoke, false);
    }

    private void Update()
    {
        UpdateFlickeringLight();

        if (currentState == State.Igniting)
        {
            UpdateIgnitingState();
        }
        else if (currentState == State.IdleHeld)
        {
            UpdateIdleHeldState();
        }
        else if (currentState == State.Thrown)
        {
            UpdateThrownPlumeOrientation();
        }
    }

    private void UpdateFlickeringLight()
    {
        if (fireLight == null)
        {
            return;
        }

        float sizeRatio = Mathf.Clamp01(currentOrbSize / Mathf.Max(0.01f, fullOrbScale));
        float flicker = 0.88f + Mathf.PerlinNoise(Time.time * 14f, 0.5f) * 0.28f;
        fireLight.intensity = lightIntensity * sizeRatio * flicker;
    }

    private void UpdateIgnitingState()
    {
        if (handAnchor == null)
        {
            return;
        }

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);

        igniteTimer += Time.deltaTime;
        float t = Mathf.Clamp01(igniteTimer / Mathf.Max(0.05f, igniteDuration));
        float smoothT = t * t * (3f - 2f * t);
        float pulse = 1f + Mathf.Sin(t * Mathf.PI) * 0.08f;

        currentOrbSize = Mathf.Lerp(minOrbScale, fullOrbScale, smoothT) * pulse;
        transform.localScale = Vector3.one * currentOrbSize;

        if (idleRisingFlames != null)
        {
            var main = idleRisingFlames.main;
            main.startSize = new ParticleSystem.MinMaxCurve(
                Mathf.Lerp(0.03f, 0.10f, smoothT),
                Mathf.Lerp(0.06f, 0.18f, smoothT)
            );
        }

        if (t >= 1f)
        {
            currentState = State.IdleHeld;
            currentOrbSize = fullOrbScale;
            SetEmission(idleRisingSmoke, true);
            OnIgnited?.Invoke();
        }
    }

    private void UpdateIdleHeldState()
    {
        if (handAnchor == null)
        {
            return;
        }

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);

        float flicker = 1f + Mathf.Sin(Time.time * 22f) * 0.035f;
        transform.localScale = Vector3.one * (fullOrbScale * flicker);
    }

    private void UpdateThrownPlumeOrientation()
    {
        if (plumeTransform == null)
        {
            return;
        }

        Vector3 vel = rb.linearVelocity;
        if (vel.sqrMagnitude > 0.1f)
        {
            Vector3 backDir = -vel.normalized;
            plumeTransform.rotation = Quaternion.FromToRotation(Vector3.up, backDir);
        }
    }

    public void CancelOrb()
    {
        Destroy(gameObject);
    }

    private void FixedUpdate()
    {
        if (currentState != State.Thrown || rb.isKinematic || rb.useGravity)
        {
            return;
        }

        if (enableTargetMagnet && TryApplyTargetMagnetism())
        {
            return;
        }

        if (lockToChestPlane)
        {
            float yError = targetPlaneY - rb.position.y;
            float verticalVel = Mathf.Clamp(yError * planeRiseResponsiveness, -maxPlaneRiseSpeed, maxPlaneRiseSpeed);
            Vector3 vel = new Vector3(flatLaunchVelocity.x, verticalVel, flatLaunchVelocity.z);
            rb.linearVelocity = vel;
            if (vel.sqrMagnitude > 0.1f)
            {
                transform.forward = vel.normalized;
            }
        }
    }

    private bool TryApplyTargetMagnetism()
    {
        Vector3 currentVel = rb.linearVelocity;
        if (currentVel.sqrMagnitude < 0.1f)
        {
            return false;
        }

        Vector3 currentDir = currentVel.normalized;
        Collider[] nearby = Physics.OverlapSphere(rb.position, magnetRadius, ~0, QueryTriggerInteraction.Ignore);

        Transform bestTarget = null;
        Vector3 bestTargetPoint = Vector3.zero;
        float bestDist = float.MaxValue;

        for (int i = 0; i < nearby.Length; i++)
        {
            Collider c = nearby[i];
            bool valid = c != col;

            if (valid && owner != null && c.transform.IsChildOf(owner.transform))
            {
                valid = false;
            }

            if (valid && ((c.GetComponentInParent<WaterShieldWall>() != null || c.GetComponentInParent<IShield>() != null)
                || c.GetComponentInParent<AirShieldWall>() != null
                || c.GetComponentInParent<FireWallShield>() != null))
            {
                valid = false;
            }

            if (valid)
            {
                IDamageable damageable = c.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    Vector3 targetCenter = c.bounds.center;
                    Vector3 toTarget = targetCenter - rb.position;
                    float dist = toTarget.magnitude;

                    if (dist >= 0.05f)
                    {
                        Vector3 toTargetDir = toTarget / dist;
                        if (Vector3.Dot(currentDir, toTargetDir) >= magnetForwardConeDot && dist < bestDist)
                        {
                            bestDist = dist;
                            bestTarget = c.transform;
                            bestTargetPoint = targetCenter;
                        }
                    }
                }
            }
        }

        if (bestTarget == null)
        {
            return false;
        }

        lockToChestPlane = false;

        Vector3 desiredDir = (bestTargetPoint - rb.position).normalized;
        float proximityFactor = 1f - Mathf.Clamp01(bestDist / Mathf.Max(0.1f, magnetRadius));
        float turnRate = magnetStrength * (0.4f + 0.6f * proximityFactor);

        Vector3 newDir = Vector3.RotateTowards(currentDir, desiredDir, turnRate * Time.fixedDeltaTime, 0f).normalized;
        float speed = activeFlightSpeed > 0.1f ? activeFlightSpeed : currentVel.magnitude;

        rb.linearVelocity = newDir * speed;
        transform.forward = newDir;
        return true;
    }

    public void ReleaseAndThrow(Vector3 launchDir, float handSpeed, bool useChestPlane, float chestPlaneY)
    {
        if (currentState == State.Thrown)
        {
            return;
        }

        currentState = State.Thrown;
        throwTime = Time.time;

        SetEmission(idleRisingFlames, false);
        SetEmission(idleRisingSmoke, false);
        SetEmission(idleEmbers, false);

        if (handSpeed < dropSpeedThreshold)
        {
            SpawnAshDissolve(transform.position);
            Destroy(gameObject);
            return;
        }

        if (col != null)
        {
            col.isTrigger = true;
            col.enabled = true;
        }

        rb.isKinematic = false;
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        Vector3 dir = launchDir.sqrMagnitude > 0.001f ? launchDir.normalized : transform.forward;
        activeFlightSpeed = Mathf.Clamp(handSpeed * launchSpeedMultiplier, minLaunchSpeed, maxLaunchSpeed);

        transform.forward = dir;
        transform.localScale = Vector3.one * currentOrbSize;
        rb.useGravity = false;

        SwitchPlumeToFlightMode(dir);
        SetupFlightSmokeAndFlames();

        if (useChestPlane)
        {
            lockToChestPlane = true;
            targetPlaneY = chestPlaneY;
            flatLaunchVelocity = new Vector3(dir.x, 0f, dir.z).normalized * activeFlightSpeed;
            rb.linearVelocity = flatLaunchVelocity;
        }
        else
        {
            lockToChestPlane = false;
            rb.linearVelocity = dir * activeFlightSpeed;
        }

        Destroy(gameObject, flightLifetime);
    }

    private void SetupFireLight()
    {
        GameObject lightObj = new GameObject("VFX_FireLight");
        lightObj.transform.SetParent(transform, false);
        lightObj.transform.localPosition = Vector3.zero;

        fireLight = lightObj.AddComponent<Light>();
        fireLight.type = LightType.Point;
        fireLight.color = new Color(1.0f, 0.52f, 0.12f);
        fireLight.range = lightRange;
        fireLight.intensity = 0f;
        fireLight.shadows = LightShadows.None;
    }

    private void SetupVolumetricPlume()
    {
        GameObject plumeObj = new GameObject("VFX_VolumetricFirePlume");
        plumeObj.transform.SetParent(transform, false);
        plumeObj.transform.localPosition = Vector3.zero;
        plumeObj.transform.rotation = Quaternion.identity;
        plumeObj.transform.localScale = new Vector3(1.12f, 2.05f, 1.12f);
        plumeTransform = plumeObj.transform;

        MeshFilter mf = plumeObj.AddComponent<MeshFilter>();
        mf.sharedMesh = GetRaindropPlumeMesh();

        MeshRenderer mr = plumeObj.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Shader s = Shader.Find("Gio/FirePlume");
        if (s != null)
        {
            plumeMatInstance = new Material(s);
            mr.material = plumeMatInstance;
        }

        // Hidden during idle; enabled only when launched as the projectile tail
        plumeObj.SetActive(false);
    }

    private void SwitchPlumeToFlightMode(Vector3 flightDir)
    {
        if (plumeTransform == null)
        {
            return;
        }

        plumeTransform.gameObject.SetActive(true);
        plumeTransform.localScale = new Vector3(1.12f, 2.05f, 1.12f);
        plumeTransform.rotation = Quaternion.FromToRotation(Vector3.up, -flightDir);

        if (plumeMatInstance != null)
        {
            plumeMatInstance.SetFloat("_FireHeight", 0.65f);
            plumeMatInstance.SetFloat("_ScrollSpeed", 11.5f);
            plumeMatInstance.SetFloat("_RippleFreq", 16.0f);
            plumeMatInstance.SetFloat("_RippleSpeed", 14.0f);
            plumeMatInstance.SetFloat("_RippleAmp", 0.11f);
        }
    }

    private void SetupIdleRisingFlames()
    {
        GameObject flameObj = new GameObject("VFX_IdleRisingFlames");
        flameObj.transform.SetParent(transform, false);

        idleRisingFlames = flameObj.AddComponent<ParticleSystem>();
        var main = idleRisingFlames.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.55f;

        var emission = idleRisingFlames.emission;
        emission.rateOverTime = 34f;

        var shape = idleRisingFlames.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = fullOrbScale * 0.34f;

        var noise = idleRisingFlames.noise;
        noise.enabled = true;
        noise.strength = 0.24f;
        noise.frequency = 2.6f;

        var sizeOverLife = idleRisingFlames.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1.0f, 1f, 0.08f));

        var colorOverLife = idleRisingFlames.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildFireGradient(0.88f);

        ParticleSystemRenderer psr = flameObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetFirePuffMaterial();
    }

    private void SetupIdleRisingSmoke()
    {
        GameObject smokeObj = new GameObject("VFX_IdleRisingSmoke");
        smokeObj.transform.SetParent(transform, false);
        smokeObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);

        idleRisingSmoke = smokeObj.AddComponent<ParticleSystem>();
        var main = idleRisingSmoke.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.22f;

        var emission = idleRisingSmoke.emission;
        emission.rateOverTime = 16f;

        var shape = idleRisingSmoke.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = fullOrbScale * 0.28f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var noise = idleRisingSmoke.noise;
        noise.enabled = true;
        noise.strength = 0.22f;
        noise.frequency = 1.4f;

        var sizeOverLife = idleRisingSmoke.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 1.75f));

        var colorOverLife = idleRisingSmoke.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildLowOpacitySmokeGradient(0.22f);

        ParticleSystemRenderer psr = smokeObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetSmokePuffMaterial();
    }

    private void SetupIdleEmbers()
    {
        GameObject emberObj = new GameObject("VFX_IdleFireEmbers");
        emberObj.transform.SetParent(transform, false);

        idleEmbers = emberObj.AddComponent<ParticleSystem>();
        var main = idleEmbers.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.026f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.35f;

        var emission = idleEmbers.emission;
        emission.rateOverTime = 12f;

        var shape = idleEmbers.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = fullOrbScale * 0.45f;

        var noise = idleEmbers.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 2.0f;

        var colorOverLife = idleEmbers.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildFireGradient(1f);

        ParticleSystemRenderer psr = emberObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetFirePuffMaterial();
    }

    private void SetupFlightSmokeAndFlames()
    {
        // 1. Thick rolling fire-smoke billowing off the back of the comet tail
        GameObject smokeObj = new GameObject("VFX_FlightRollingSmoke");
        smokeObj.transform.SetParent(transform, false);
        smokeObj.transform.localPosition = new Vector3(0f, 0f, -0.45f);

        flightSmokePlume = smokeObj.AddComponent<ParticleSystem>();
        var sMain = flightSmokePlume.main;
        sMain.simulationSpace = ParticleSystemSimulationSpace.World;
        sMain.scalingMode = ParticleSystemScalingMode.Local;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(fullOrbScale * 1.15f, fullOrbScale * 1.65f);
        sMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        sMain.gravityModifier = -0.18f;

        var sEmission = flightSmokePlume.emission;
        sEmission.rateOverTime = 0f;
        sEmission.rateOverDistance = 14f;

        var sShape = flightSmokePlume.shape;
        sShape.shapeType = ParticleSystemShapeType.Sphere;
        sShape.radius = fullOrbScale * 0.32f;

        var sSize = flightSmokePlume.sizeOverLifetime;
        sSize.enabled = true;
        sSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.85f));

        var sColor = flightSmokePlume.colorOverLifetime;
        sColor.enabled = true;
        sColor.color = BuildFireSmokeGradient(0.58f);

        ParticleSystemRenderer sPsr = smokeObj.GetComponent<ParticleSystemRenderer>();
        sPsr.renderMode = ParticleSystemRenderMode.Billboard;
        sPsr.sharedMaterial = GetSmokePuffMaterial();

        // 2. Organic flame licks shedding off the flying fireball (replaces rectangular sparks)
        GameObject flameObj = new GameObject("VFX_FlightFlameLicks");
        flameObj.transform.SetParent(transform, false);

        flightFlameLicks = flameObj.AddComponent<ParticleSystem>();
        var fMain = flightFlameLicks.main;
        fMain.simulationSpace = ParticleSystemSimulationSpace.World;
        fMain.scalingMode = ParticleSystemScalingMode.Local;
        fMain.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        fMain.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.15f);
        fMain.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.125f);
        fMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        fMain.gravityModifier = -0.25f;

        var fEmission = flightFlameLicks.emission;
        fEmission.rateOverTime = 0f;
        fEmission.rateOverDistance = 18f;

        var fShape = flightFlameLicks.shape;
        fShape.shapeType = ParticleSystemShapeType.Sphere;
        fShape.radius = fullOrbScale * 0.38f;

        var fNoise = flightFlameLicks.noise;
        fNoise.enabled = true;
        fNoise.strength = 0.45f;
        fNoise.frequency = 3.2f;

        var fSize = flightFlameLicks.sizeOverLifetime;
        fSize.enabled = true;
        fSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1.0f, 1f, 0.05f));

        var fColor = flightFlameLicks.colorOverLifetime;
        fColor.enabled = true;
        fColor.color = BuildFireGradient(0.95f);

        ParticleSystemRenderer fPsr = flameObj.GetComponent<ParticleSystemRenderer>();
        fPsr.renderMode = ParticleSystemRenderMode.Billboard;
        fPsr.sharedMaterial = GetFirePuffMaterial();
    }

    private void SpawnImpactBurst(Vector3 pos)
    {
        GameObject impactObj = new GameObject("VFX_FireImpact");
        impactObj.transform.position = pos;

        ParticleSystem ps = impactObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 0.65f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.48f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 4.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.15f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 28) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.08f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.8f));

        var colorOverLife = ps.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildFireSmokeGradient(0.85f);

        ParticleSystemRenderer psr = impactObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetFirePuffMaterial();

        ps.Play();
        Destroy(impactObj, 0.85f);
    }

    private void SpawnAshDissolve(Vector3 pos)
    {
        GameObject ashObj = new GameObject("VFX_FireOrbAshDissolve");
        ashObj.transform.position = pos;

        ParticleSystem ps = ashObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 1.6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.25f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 38) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = fullOrbScale * 0.48f;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 1.6f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

        var colorOverLife = ps.colorOverLifetime;
        colorOverLife.enabled = true;
        Gradient ashGrad = new Gradient();
        ashGrad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1.0f, 0.48f, 0.08f), 0f),
                new GradientColorKey(new Color(0.24f, 0.21f, 0.20f), 0.32f),
                new GradientColorKey(new Color(0.12f, 0.12f, 0.13f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.75f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colorOverLife.color = ashGrad;

        ParticleSystemRenderer psr = ashObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetSmokePuffMaterial();

        ps.Play();
        Destroy(ashObj, 2.0f);
    }

    private static Mesh GetRaindropPlumeMesh()
    {
        if (cachedRaindropMesh != null)
        {
            return cachedRaindropMesh;
        }

        int radialSegs = 20;
        int heightSegs = 22;
        float maxRadius = 0.56f;
        float totalHeight = 2.6f;
        float baseY = -0.18f;

        int vertCount = (heightSegs + 1) * (radialSegs + 1);
        Vector3[] verts = new Vector3[vertCount];
        Vector3[] normals = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[heightSegs * radialSegs * 6];

        int vIndex = 0;
        for (int y = 0; y <= heightSegs; y++)
        {
            float v = (float)y / heightSegs;
            float yPos = baseY + (v * totalHeight);

            float radius;
            if (v < 0.18f)
            {
                float bottomT = v / 0.18f;
                radius = maxRadius * Mathf.Lerp(0.72f, 1.0f, Mathf.Sin(bottomT * Mathf.PI * 0.5f));
            }
            else
            {
                float upperT = (v - 0.18f) / 0.82f;
                radius = maxRadius * Mathf.Pow(1f - upperT, 1.25f);
            }

            for (int x = 0; x <= radialSegs; x++)
            {
                float u = (float)x / radialSegs;
                float angle = u * Mathf.PI * 2f;
                float cosA = Mathf.Cos(angle);
                float sinA = Mathf.Sin(angle);

                verts[vIndex] = new Vector3(cosA * radius, yPos, sinA * radius);
                normals[vIndex] = new Vector3(cosA, 0.25f, sinA).normalized;
                uvs[vIndex] = new Vector2(u, v);
                vIndex++;
            }
        }

        int tIndex = 0;
        int ringStride = radialSegs + 1;
        for (int y = 0; y < heightSegs; y++)
        {
            for (int x = 0; x < radialSegs; x++)
            {
                int bl = (y * ringStride) + x;
                int br = bl + 1;
                int tl = bl + ringStride;
                int tr = tl + 1;

                tris[tIndex++] = bl;
                tris[tIndex++] = tl;
                tris[tIndex++] = br;

                tris[tIndex++] = br;
                tris[tIndex++] = tl;
                tris[tIndex++] = tr;
            }
        }

        cachedRaindropMesh = new Mesh { name = "ProceduralFireRaindropPlume" };
        cachedRaindropMesh.vertices = verts;
        cachedRaindropMesh.normals = normals;
        cachedRaindropMesh.uv = uvs;
        cachedRaindropMesh.triangles = tris;
        cachedRaindropMesh.RecalculateBounds();
        return cachedRaindropMesh;
    }

    private static void SetEmission(ParticleSystem ps, bool enabled)
    {
        if (ps == null)
        {
            return;
        }
        var em = ps.emission;
        em.enabled = enabled;
    }

    private static Gradient BuildFireGradient(float peakAlpha)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(1.0f, 0.96f, 0.68f), 0f),
                new GradientColorKey(new Color(1.0f, 0.45f, 0.05f), 0.45f),
                new GradientColorKey(new Color(0.65f, 0.06f, 0.01f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(peakAlpha, 0f),
                new GradientAlphaKey(peakAlpha * 0.8f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
    }

    private static Gradient BuildLowOpacitySmokeGradient(float peakAlpha)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.28f, 0.24f, 0.22f), 0f),
                new GradientColorKey(new Color(0.16f, 0.16f, 0.17f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(peakAlpha, 0.25f),
                new GradientAlphaKey(peakAlpha * 0.5f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
    }

    private static Gradient BuildFireSmokeGradient(float peakAlpha)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.95f, 0.36f, 0.04f), 0f),
                new GradientColorKey(new Color(0.24f, 0.17f, 0.15f), 0.35f),
                new GradientColorKey(new Color(0.11f, 0.11f, 0.12f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(peakAlpha, 0.18f),
                new GradientAlphaKey(peakAlpha * 0.5f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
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

    private static Material GetSmokePuffMaterial()
    {
        if (cachedSmokePuffMat != null)
        {
            return cachedSmokePuffMat;
        }

        Shader s = Shader.Find("Gio/FireParticleVFX");
        if (s == null)
        {
            return null;
        }

        cachedSmokePuffMat = new Material(s);
        cachedSmokePuffMat.SetFloat("_IsTrail", 0f);
        cachedSmokePuffMat.SetFloat("_Intensity", 1.0f);
        return cachedSmokePuffMat;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (currentState != State.Thrown || hasHit)
        {
            return;
        }
        if (other.isTrigger)
        {
            return;
        }
        if (owner != null && other.transform.IsChildOf(owner.transform))
        {
            return;
        }
        if (Time.time - throwTime < 0.06f)
        {
            return;
        }

        hasHit = true;

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable != null)
        {
            damageable.TakeDamage(damage, ElementType.Fire, owner);
            CombatEvents.RaiseHit(new HitEvent(owner, other.gameObject, ElementType.Fire, damage));
        }

        SpawnImpactBurst(transform.position);
        Destroy(gameObject);
    }
}
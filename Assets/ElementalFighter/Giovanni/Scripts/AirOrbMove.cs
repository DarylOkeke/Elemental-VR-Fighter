using System;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class AirOrbMove : MonoBehaviour
{
    public enum State { Forming, IdleHeld, Thrown }

    [Header("Visuals & Fast Form")]
    public Material airMaterial;
    public float minOrbScale = 0.03f;
    public float fullOrbScale = 0.24f;
    public float formDuration = 0.35f;
    public float idleSpinSpeed = 240f;

    [Header("Fluffy Close-In Launch Spiral")]
    public int twirlCount = 2;
    public float twirlRadius = 0.085f;
    public float twirlSpinSpeed = 960f;
    public float twirlTrailTime = 0.28f;
    public float twirlRibbonWidth = 0.13f;

    [Header("Air Drag Delay (Held)")]
    public float dragLagTime = 0.07f;

    [Header("Chest-Plane Projectile Speed")]
    public float dropSpeedThreshold = 0.5f;
    public float launchSpeedMultiplier = 2.2f;
    public float minLaunchSpeed = 4.0f;
    public float maxLaunchSpeed = 10.5f;
    public float planeRiseResponsiveness = 7.0f;
    public float maxPlaneRiseSpeed = 4.0f;
    public float flightLifetime = 5f;
    public float damage = 15f;

    [Header("Target Magnetism (Subtle Black Hole Pull)")]
    public bool enableTargetMagnet = true;
    public float magnetRadius = 2.5f;
    public float magnetStrength = 3.2f;
    [Range(0f, 0.95f)]
    public float magnetForwardConeDot = 0.35f;

    public bool IsFullyFormed => currentState == State.IdleHeld;
    public event Action OnOrbFullyFormed;

    private State currentState;
    private GameObject owner;
    private Transform handAnchor;

    private Rigidbody rb;
    private Collider col;

    private ParticleSystem suckSmokeParticles;
    private ParticleSystem idleVaporParticles;
    private Transform launchTwirlPivot;

    private Vector3 smoothVelocityRef;
    private Vector3 lockedBaseScale;
    private float formTimer = 0f;
    private float currentOrbSize;

    private bool lockToChestPlane = false;
    private float targetPlaneY = 0f;
    private Vector3 flatLaunchVelocity = Vector3.zero;
    private float activeFlightSpeed = 0f;

    private float throwTime;
    private bool hasHit = false;

    private static Material cachedSmokePuffMat;
    private static Material cachedSmokeRibbonMat;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        currentOrbSize = minOrbScale;
        lockedBaseScale = Vector3.one * minOrbScale;
    }

    public void BeginForming(GameObject attacker, Transform hand)
    {
        owner = attacker;
        handAnchor = hand;
        currentState = State.Forming;
        formTimer = 0f;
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
        lockedBaseScale = Vector3.one * minOrbScale;
        transform.position = hand.position;
        transform.localScale = lockedBaseScale;

        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend != null && airMaterial != null)
        {
            rend.sharedMaterial = airMaterial;
        }

        SetupFormingSuckSmoke();
        SetupIdleVaporSmoke();
        SetEmission(idleVaporParticles, false);
    }

    private void Update()
    {
        if (currentState == State.Forming)
        {
            UpdateFormingState();
        }
        else if (currentState == State.IdleHeld)
        {
            UpdateIdleHeldState();
        }
        else if (currentState == State.Thrown)
        {
            if (launchTwirlPivot != null)
            {
                launchTwirlPivot.Rotate(Vector3.forward, twirlSpinSpeed * Time.deltaTime, Space.Self);
            }
        }
    }

    private void UpdateFormingState()
    {
        if (handAnchor == null)
        {
            return;
        }

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);
        transform.Rotate(Vector3.up, idleSpinSpeed * Time.deltaTime, Space.Self);

        formTimer += Time.deltaTime;
        float t = Mathf.Clamp01(formTimer / Mathf.Max(0.05f, formDuration));
        float easedT = 1f - Mathf.Pow(1f - t, 3f);

        currentOrbSize = Mathf.Lerp(minOrbScale, fullOrbScale, easedT);
        lockedBaseScale = Vector3.one * currentOrbSize;
        transform.localScale = lockedBaseScale;

        if (t >= 1f)
        {
            currentState = State.IdleHeld;
            SetEmission(suckSmokeParticles, false);
            SetEmission(idleVaporParticles, true);
            OnOrbFullyFormed?.Invoke();
        }
    }

    private void UpdateIdleHeldState()
    {
        if (handAnchor == null)
        {
            return;
        }

        transform.position = Vector3.SmoothDamp(transform.position, handAnchor.position, ref smoothVelocityRef, dragLagTime);
        transform.Rotate(Vector3.up, idleSpinSpeed * Time.deltaTime, Space.Self);
        transform.localScale = lockedBaseScale;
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
            rb.linearVelocity = new Vector3(flatLaunchVelocity.x, verticalVel, flatLaunchVelocity.z);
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

        lockedBaseScale = Vector3.one * currentOrbSize;
        currentState = State.Thrown;
        throwTime = Time.time;
        transform.localScale = lockedBaseScale;

        SetEmission(suckSmokeParticles, false);
        SetEmission(idleVaporParticles, false);

        if (handSpeed < dropSpeedThreshold)
        {
            SpawnAirPoof(transform.position);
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
        rb.useGravity = false;

        SetupFluffySmokeSpiral();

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

    private void SpawnAirPoof(Vector3 pos)
    {
        GameObject poofObj = new GameObject("VFX_AirPoof");
        poofObj.transform.position = pos;

        ParticleSystem ps = poofObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.95f, 0.98f, 1f, 0.48f);

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 18) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = currentOrbSize * 0.45f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 1.9f));

        var colorOverLife = ps.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildSoftFadeGradient(0.55f);

        ParticleSystemRenderer psr = poofObj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetSmokePuffMaterial();

        ps.Play();
        Destroy(poofObj, 0.7f);
    }

    private void SetupFormingSuckSmoke()
    {
        GameObject obj = new GameObject("VFX_AirSuckSpiral");
        obj.transform.SetParent(transform, false);

        suckSmokeParticles = obj.AddComponent<ParticleSystem>();
        var main = suckSmokeParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.38f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.19f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.93f, 0.97f, 1f, 0.38f);

        var emission = suckSmokeParticles.emission;
        emission.rateOverTime = 42f;

        var shape = suckSmokeParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.34f;
        shape.radiusThickness = 0.25f;

        var vel = suckSmokeParticles.velocityOverLifetime;
        vel.enabled = true;
        vel.radial = new ParticleSystem.MinMaxCurve(-1.15f);
        vel.orbitalY = new ParticleSystem.MinMaxCurve(7.5f);
        vel.orbitalX = new ParticleSystem.MinMaxCurve(2.0f);

        var sizeOverLife = suckSmokeParticles.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f));

        var colorOverLife = suckSmokeParticles.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildSoftFadeGradient(0.5f);

        ParticleSystemRenderer psr = obj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetSmokePuffMaterial();
    }

    private void SetupIdleVaporSmoke()
    {
        GameObject obj = new GameObject("VFX_AirIdleVapor");
        obj.transform.SetParent(transform, false);

        idleVaporParticles = obj.AddComponent<ParticleSystem>();
        var main = idleVaporParticles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.13f, 0.22f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.05f;
        main.startColor = new Color(0.94f, 0.98f, 1f, 0.28f);

        var emission = idleVaporParticles.emission;
        emission.rateOverTime = 16f;

        var shape = idleVaporParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = fullOrbScale * 0.45f;

        var noise = idleVaporParticles.noise;
        noise.enabled = true;
        noise.strength = 0.18f;
        noise.frequency = 1.6f;

        var sizeOverLife = idleVaporParticles.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.55f));

        var colorOverLife = idleVaporParticles.colorOverLifetime;
        colorOverLife.enabled = true;
        colorOverLife.color = BuildSoftFadeGradient(0.42f);

        ParticleSystemRenderer psr = obj.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = GetSmokePuffMaterial();
    }

    private void SetupFluffySmokeSpiral()
    {
        GameObject pivotObj = new GameObject("VFX_LaunchSmokeTwirlPivot");
        pivotObj.transform.SetParent(transform, false);
        pivotObj.transform.localPosition = Vector3.zero;
        pivotObj.transform.localRotation = Quaternion.identity;
        launchTwirlPivot = pivotObj.transform;

        float invScale = currentOrbSize > 0.01f ? (1f / currentOrbSize) : 1f;
        float localRadius = twirlRadius * invScale;

        Material ribbonMat = GetSmokeRibbonMaterial();
        Material puffMat = GetSmokePuffMaterial();
        int count = Mathf.Max(1, twirlCount);

        for (int i = 0; i < count; i++)
        {
            float angle = ((float)i / count) * Mathf.PI * 2f;

            GameObject emitterObj = new GameObject("SmokeTwirlEmitter_" + i);
            emitterObj.transform.SetParent(launchTwirlPivot, false);
            emitterObj.transform.localPosition = new Vector3(
                Mathf.Cos(angle) * localRadius,
                Mathf.Sin(angle) * localRadius,
                0f
            );

            TrailRenderer tr = emitterObj.AddComponent<TrailRenderer>();
            tr.time = twirlTrailTime;
            tr.minVertexDistance = 0.015f;
            tr.numCornerVertices = 4;
            tr.numCapVertices = 2;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;

            AnimationCurve widthCurve = new AnimationCurve();
            widthCurve.AddKey(0f, twirlRibbonWidth * 0.55f);
            widthCurve.AddKey(0.35f, twirlRibbonWidth);
            widthCurve.AddKey(1f, twirlRibbonWidth * 1.55f);
            tr.widthCurve = widthCurve;
            tr.colorGradient = BuildSoftFadeGradient(0.46f);

            if (ribbonMat != null)
            {
                tr.sharedMaterial = ribbonMat;
            }

            ParticleSystem ps = emitterObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.28f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.95f, 0.98f, 1f, 0.26f);

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 16f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.75f, 1f, 1.7f));

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            colorOverLife.color = BuildSoftFadeGradient(0.36f);

            ParticleSystemRenderer psr = emitterObj.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            if (puffMat != null)
            {
                psr.sharedMaterial = puffMat;
            }
        }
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

    private static Gradient BuildSoftFadeGradient(float peakAlpha)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(new Color(0.96f, 0.99f, 1f), 0f),
                new GradientColorKey(new Color(0.84f, 0.92f, 0.98f), 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(peakAlpha, 0.18f),
                new GradientAlphaKey(peakAlpha * 0.45f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
    }

    private static Material GetSmokePuffMaterial()
    {
        if (cachedSmokePuffMat != null)
        {
            return cachedSmokePuffMat;
        }

        Shader s = Shader.Find("Gio/AirSmokeVFX");
        if (s == null)
        {
            return null;
        }

        cachedSmokePuffMat = new Material(s);
        cachedSmokePuffMat.SetFloat("_IsTrail", 0f);
        cachedSmokePuffMat.SetFloat("_NoiseScale", 3.6f);
        cachedSmokePuffMat.SetFloat("_ScrollSpeed", 2.4f);
        return cachedSmokePuffMat;
    }

    private static Material GetSmokeRibbonMaterial()
    {
        if (cachedSmokeRibbonMat != null)
        {
            return cachedSmokeRibbonMat;
        }

        Shader s = Shader.Find("Gio/AirSmokeVFX");
        if (s == null)
        {
            return null;
        }

        cachedSmokeRibbonMat = new Material(s);
        cachedSmokeRibbonMat.SetFloat("_IsTrail", 1f);
        cachedSmokeRibbonMat.SetFloat("_NoiseScale", 4.8f);
        cachedSmokeRibbonMat.SetFloat("_ScrollSpeed", 4.6f);
        return cachedSmokeRibbonMat;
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
            damageable.TakeDamage(damage, ElementType.Air, owner);
            CombatEvents.RaiseHit(new HitEvent(owner, other.gameObject, ElementType.Air, damage));
        }

        Destroy(gameObject);
    }
}
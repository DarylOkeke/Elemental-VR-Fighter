using System.Collections;
using UnityEngine;

public class AirHandBender : MonoBehaviour
{
    [Header("VR Controller")]
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;
    public OVRInput.Button shieldTriggerButton = OVRInput.Button.PrimaryIndexTrigger;

    [Header("Chest-Level Plane & Hand Height Thresholds")]
    [Tooltip("Optional: Drag CenterEyeAnchor here. Auto-finds Camera.main if left empty.")]
    public Transform headTransform;
    [Tooltip("Offset from head height for the flat flight plane (-0.30 = chest height).")]
    public float planeHeightOffset = -0.30f;
    public float highHandThreshold = 0.08f;
    public float lowHandThreshold = -0.60f;
    public float highShotUpSlope = 0.45f;
    public float lowShotDownSlope = 0.40f;

    [Header("Air Move & Shield Setup")]
    public GameObject airOrbPrefab;
    [Tooltip("Assign Mat_AirShield (using Gio/AirShield) here.")]
    public Material airShieldMaterial;
    [Tooltip("Optional override material for the 2-second hardened cloud shield.")]
    public Material cloudShieldMaterial;
    [Tooltip("How far (meters) past your hand the shield pushes out along the body-to-hand ray.")]
    public float shieldPushOutDistance = 0.55f;
    public GameObject playerRoot;

    [Tooltip("If checked, releasing before the air orb finishes forming cancels it.")]
    public bool requireFullFormToThrow = false;

    private AirOrbMove activeOrb;
    private AirShieldWall activeShield;

    private Vector3 lastPosition;
    private readonly float[] speedBuffer = new float[6];
    private int bufferIndex = 0;

    private void Start()
    {
        lastPosition = transform.position;
        if (playerRoot == null) playerRoot = transform.root.gameObject;
        if (headTransform == null && Camera.main != null) headTransform = Camera.main.transform;
    }

    private void Update()
    {
        Vector3 localOvrVel = OVRInput.GetLocalControllerVelocity(controller);
        float currentSpeed;

        if (localOvrVel.sqrMagnitude > 0.001f)
        {
            currentSpeed = localOvrVel.magnitude;
        }
        else
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            currentSpeed = (transform.position - lastPosition).magnitude / dt;
        }

        lastPosition = transform.position;
        speedBuffer[bufferIndex] = currentSpeed;
        bufferIndex = (bufferIndex + 1) % speedBuffer.Length;

        // 1. Squeeze Grip anywhere -> slowly form an air orb in your hand
        if (OVRInput.GetDown(grabButton, controller))
        {
            if (activeOrb == null && activeShield == null && airOrbPrefab != null)
            {
                GameObject orbObj = Instantiate(airOrbPrefab, transform.position, Quaternion.identity);
                activeOrb = orbObj.GetComponent<AirOrbMove>();
                if (activeOrb != null)
                {
                    activeOrb.OnOrbFullyFormed += HandleOrbFullyFormed;
                    activeOrb.BeginForming(playerRoot, transform);
                }
            }
        }

        // 2. Press Index Trigger while holding an air orb -> morph into pushed-out air shield
        if (OVRInput.GetDown(shieldTriggerButton, controller))
        {
            if (activeOrb != null && activeShield == null)
            {
                TransformOrbIntoShield();
            }
        }

        // 3. Release Trigger -> fade air shield OR leave hardened cloud shield for 7 seconds
        if (OVRInput.GetUp(shieldTriggerButton, controller))
        {
            if (activeShield != null)
            {
                ReleaseActiveShield();
            }
        }

        // 4. Release Grip -> release shield OR launch air orb along chest-level plane
        if (OVRInput.GetUp(grabButton, controller))
        {
            if (activeShield != null)
            {
                ReleaseActiveShield();
            }
            else if (activeOrb != null)
            {
                activeOrb.OnOrbFullyFormed -= HandleOrbFullyFormed;

                if (!requireFullFormToThrow || activeOrb.IsFullyFormed)
                {
                    LaunchWithChestPlaneLogic(activeOrb, GetPeakHandSpeed());
                }
                else
                {
                    activeOrb.CancelOrb();
                }
                activeOrb = null;
            }
        }
    }

    private void TransformOrbIntoShield()
    {
        Vector3 orbPos = activeOrb.transform.position;
        float orbScale = activeOrb.transform.localScale.x;
        Material fallbackAirMat = activeOrb.airMaterial;

        activeOrb.OnOrbFullyFormed -= HandleOrbFullyFormed;
        activeOrb.CancelOrb();
        activeOrb = null;

        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        Vector3 bodyCenter = headTransform != null ? headTransform.position : transform.root.position;
        Vector3 bodyToHand = transform.position - bodyCenter;
        bodyToHand.y = 0f;

        if (bodyToHand.sqrMagnitude < 0.005f)
        {
            bodyToHand = headTransform != null ? headTransform.forward : transform.forward;
            bodyToHand.y = 0f;
            if (bodyToHand.sqrMagnitude < 0.001f) bodyToHand = Vector3.forward;
        }
        bodyToHand.Normalize();

        Vector3 pushedOutPos = transform.position + bodyToHand * shieldPushOutDistance;
        Material shieldMat = airShieldMaterial != null ? airShieldMaterial : fallbackAirMat;

        GameObject shieldObj = new GameObject("AirShieldWall");
        activeShield = shieldObj.AddComponent<AirShieldWall>();
        activeShield.OnHardenedToCloud += HandleShieldHardened;
        activeShield.Initialize(
            playerRoot,
            transform,
            orbPos,
            orbScale,
            pushedOutPos,
            bodyToHand,
            shieldMat,
            cloudShieldMaterial
        );

        StartCoroutine(TriggerHaptic(0.25f, 0.28f, 0.07f));
    }

    private void ReleaseActiveShield()
    {
        if (activeShield == null) return;

        activeShield.OnHardenedToCloud -= HandleShieldHardened;
        activeShield.ReleaseShield();
        activeShield = null;
    }

    private void LaunchWithChestPlaneLogic(AirOrbMove orb, float peakSpeed)
    {
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        if (headTransform == null)
        {
            orb.ReleaseAndThrow(transform.forward, peakSpeed, false, transform.position.y);
            return;
        }

        Vector3 flatLookDir = headTransform.forward;
        flatLookDir.y = 0f;
        if (flatLookDir.sqrMagnitude < 0.001f) flatLookDir = Vector3.forward;
        flatLookDir.Normalize();

        float headY = headTransform.position.y;
        float chestPlaneY = headY + planeHeightOffset;
        float handRelativeY = transform.position.y - headY;

        if (handRelativeY > highHandThreshold)
        {
            Vector3 highDir = (flatLookDir + Vector3.up * highShotUpSlope).normalized;
            orb.ReleaseAndThrow(highDir, peakSpeed, false, chestPlaneY);
        }
        else if (handRelativeY < lowHandThreshold)
        {
            Vector3 lowDir = (flatLookDir + Vector3.down * lowShotDownSlope).normalized;
            orb.ReleaseAndThrow(lowDir, peakSpeed, false, chestPlaneY);
        }
        else
        {
            orb.ReleaseAndThrow(flatLookDir, peakSpeed, true, chestPlaneY);
        }
    }

    private float GetPeakHandSpeed()
    {
        float maxSpeed = 0f;
        for (int i = 0; i < speedBuffer.Length; i++)
        {
            if (speedBuffer[i] > maxSpeed)
            {
                maxSpeed = speedBuffer[i];
            }
        }
        return maxSpeed;
    }

    private void HandleOrbFullyFormed()
    {
        StartCoroutine(TriggerHaptic(0.35f, 0.3f, 0.07f));
    }

    private void HandleShieldHardened()
    {
        StartCoroutine(TriggerHaptic(0.75f, 0.55f, 0.14f));
    }

    private IEnumerator TriggerHaptic(float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, controller);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}
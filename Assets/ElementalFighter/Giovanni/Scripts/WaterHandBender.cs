using System.Collections;
using UnityEngine;

public class WaterHandBender : MonoBehaviour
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
    [Tooltip("Hand height above head (meters) that triggers an upward shot.")]
    public float highHandThreshold = 0.08f;
    [Tooltip("Hand height below head (meters) that triggers a downward shot (e.g. -0.60 = below waist).")]
    public float lowHandThreshold = -0.60f;
    [Tooltip("Upward tilt strength when released above head.")]
    public float highShotUpSlope = 0.45f;
    [Tooltip("Downward tilt strength when released below waist.")]
    public float lowShotDownSlope = 0.40f;

    [Header("Water Move & Shield Setup")]
    public GameObject waterOrbPrefab;
    [Tooltip("Assign Mat_WaterShield (using Gio/WaterShield) here for transparent rippling borders.")]
    public Material waterShieldMaterial;
    [Tooltip("Optional: Assign a custom Ice material for the 5-second frozen shield.")]
    public Material iceShieldMaterial;
    [Tooltip("How far (meters) past your hand the shield pushes out along the body-to-hand ray.")]
    public float shieldPushOutDistance = 0.55f;
    public GameObject playerRoot;
    public string satchelTag = "WaterSatchel";
    public string chestTag = "ChestZone";

    [Tooltip("If checked, letting go before snapping at chest or max size cancels the orb.")]
    public bool requireSnapToThrow = false;

    private Transform currentSatchelInRange;
    private WaterOrbMove activeOrb;
    private WaterShieldWall activeShield;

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

        // 1. Squeeze Grip while hand is in a hip satchel -> start drawing water orb
        if (OVRInput.GetDown(grabButton, controller))
        {
            if (activeOrb == null && activeShield == null && currentSatchelInRange != null && waterOrbPrefab != null)
            {
                GameObject orbObj = Instantiate(waterOrbPrefab, currentSatchelInRange.position, Quaternion.identity);
                activeOrb = orbObj.GetComponent<WaterOrbMove>();
                if (activeOrb != null)
                {
                    activeOrb.OnStreamSnapped += HandleStreamSnapped;
                    activeOrb.BeginDrawFromSatchel(playerRoot, transform, currentSatchelInRange);
                }
            }
        }

        // 2. Press Index Trigger while holding a water orb -> morph into pushed-out upright shield
        if (OVRInput.GetDown(shieldTriggerButton, controller))
        {
            if (activeOrb != null && activeShield == null)
            {
                TransformOrbIntoShield();
            }
        }

        // 3. Release Trigger while holding shield -> leave shield standing for 10 seconds
        if (OVRInput.GetUp(shieldTriggerButton, controller))
        {
            if (activeShield != null)
            {
                ReleaseActiveShield();
            }
        }

        // 4. Release Grip -> either release shield OR throw water orb
        if (OVRInput.GetUp(grabButton, controller))
        {
            if (activeShield != null)
            {
                ReleaseActiveShield();
            }
            else if (activeOrb != null)
            {
                activeOrb.OnStreamSnapped -= HandleStreamSnapped;

                if (!requireSnapToThrow || activeOrb.IsReadyToThrow)
                {
                    LaunchWithChestPlaneLogic(activeOrb, GetPeakHandSpeed());
                }
                else
                {
                    activeOrb.CancelDraw();
                }
                activeOrb = null;
            }
        }
    }

    private void TransformOrbIntoShield()
    {
        Vector3 orbPos = activeOrb.transform.position;
        float orbScale = activeOrb.transform.localScale.x;
        Material fallbackWaterMat = activeOrb.waterMaterial;

        activeOrb.OnStreamSnapped -= HandleStreamSnapped;
        activeOrb.CancelDraw();
        activeOrb = null;

        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

        // Horizontal ray from body center out through the controller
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

        // Push the shield out past the hand along that horizontal ray
        Vector3 pushedOutPos = transform.position + bodyToHand * shieldPushOutDistance;

        Material shieldMat = waterShieldMaterial != null ? waterShieldMaterial : fallbackWaterMat;

        GameObject shieldObj = new GameObject("WaterShieldWall");
        activeShield = shieldObj.AddComponent<WaterShieldWall>();
        activeShield.OnFrozenToIce += HandleShieldFrozen;
        activeShield.Initialize(
            playerRoot,
            transform,
            orbPos,
            orbScale,
            pushedOutPos,
            bodyToHand,
            shieldMat,
            iceShieldMaterial
        );

        StartCoroutine(TriggerHaptic(0.3f, 0.3f, 0.07f));
    }

    private void ReleaseActiveShield()
    {
        if (activeShield == null) return;

        activeShield.OnFrozenToIce -= HandleShieldFrozen;
        activeShield.ReleaseShield();
        activeShield = null;
    }

    private void LaunchWithChestPlaneLogic(WaterOrbMove orb, float peakSpeed)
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

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(satchelTag))
        {
            currentSatchelInRange = other.transform;
        }
        else if (other.CompareTag(chestTag))
        {
            TrySnapAtChest();
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (other.CompareTag(chestTag))
        {
            TrySnapAtChest();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.transform == currentSatchelInRange)
        {
            currentSatchelInRange = null;
        }
    }

    private void TrySnapAtChest()
    {
        if (activeOrb != null && !activeOrb.IsReadyToThrow)
        {
            activeOrb.CompleteDraw();
        }
    }

    private void HandleStreamSnapped()
    {
        StartCoroutine(TriggerHaptic(0.4f, 0.35f, 0.08f));
    }

    private void HandleShieldFrozen()
    {
        StartCoroutine(TriggerHaptic(0.8f, 0.65f, 0.16f));
    }

    private IEnumerator TriggerHaptic(float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, controller);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}
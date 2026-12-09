using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WaterHandBender : MonoBehaviour
{
    public static readonly List<WaterHandBender> ActiveBenders = new List<WaterHandBender>();

    [Header("VR Controller")]
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;

    [Header("Forehead-Height Shield")]
    public float overheadActivateRadius = 0.45f;
    public float overheadReleaseRadius = 0.62f;
    public float foreheadHeightOffset = 0.12f;
    public float foreheadReleaseOffset = 0.02f;
    public float shieldPushOutDistance = 0.50f;
    public float horizontalFollowSpeed = 12f;

    [Header("Chest-Level Plane & Hand Height Thresholds")]
    public Transform headTransform;
    public float planeHeightOffset = -0.30f;
    public float highHandThreshold = 0.08f;
    public float lowHandThreshold = -0.60f;
    public float highShotUpSlope = 0.45f;
    public float lowShotDownSlope = 0.40f;

    [Header("Water Move & Shield Setup")]
    public GameObject waterOrbPrefab;
    public Material waterShieldMaterial;
    public Material iceShieldMaterial;
    public GameObject playerRoot;
    public string satchelTag = "WaterSatchel";
    public string chestTag = "ChestZone";
    public bool requireSnapToThrow = false;

    public WaterShieldWall ActiveShield => activeShield;
    public bool IsHoldingFaceShield => activeShield != null && !activeShield.IsEnding && IsHandAboveForehead(overheadReleaseRadius, foreheadReleaseOffset);
    public bool HasFullSizeOrb => activeOrb != null && (activeOrb.IsReadyToThrow || activeOrb.transform.localScale.x >= 0.16f);

    private Transform currentSatchelInRange;
    private WaterOrbMove activeOrb;
    private WaterShieldWall activeShield;

    private Vector3 lastPosition;
    private readonly float[] speedBuffer = new float[6];
    private int bufferIndex = 0;

    private void OnEnable()
    {
        if (!ActiveBenders.Contains(this))
        {
            ActiveBenders.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveBenders.Remove(this);
        if (activeShield != null)
        {
            ReleaseActiveShield();
        }
    }

    private void Start()
    {
        lastPosition = transform.position;
        if (playerRoot == null)
        {
            playerRoot = transform.root.gameObject;
        }
        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }
    }

    public Vector3 ConsumeOrbForUltimate()
    {
        Vector3 pos = activeOrb != null ? activeOrb.transform.position : transform.position;
        if (activeOrb != null)
        {
            activeOrb.OnStreamSnapped -= HandleStreamSnapped;
            activeOrb.CancelDraw();
            activeOrb = null;
        }
        if (activeShield != null)
        {
            ReleaseActiveShield();
        }
        return pos;
    }

    private bool IsHandAboveForehead(float radius, float heightOffset)
    {
        if (headTransform == null)
        {
            return false;
        }
        if (transform.position.y < headTransform.position.y + heightOffset)
        {
            return false;
        }
        return Vector3.Distance(transform.position, headTransform.position) <= radius;
    }

    private void Update()
    {
        if (UltimateState.IsAnyUltimateActive)
        {
            return;
        }

        if (headTransform == null && Camera.main != null)
        {
            headTransform = Camera.main.transform;
        }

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

        if (OVRInput.GetDown(grabButton, controller))
        {
            if (activeOrb == null && activeShield == null && currentSatchelInRange != null && waterOrbPrefab != null)
            {
                GameObject orbObj = Instantiate(waterOrbPrefab, currentSatchelInRange.position, Quaternion.identity);
                activeOrb = orbObj.GetComponent<WaterOrbMove>();
                SpellNet.TrackProjectile(orbObj.transform, ElementType.Water);
                if (activeOrb != null)
                {
                    activeOrb.OnStreamSnapped += HandleStreamSnapped;
                    activeOrb.BeginDrawFromSatchel(playerRoot, transform, currentSatchelInRange);
                }
            }
        }

        if (activeOrb != null && activeShield == null && IsHandAboveForehead(overheadActivateRadius, foreheadHeightOffset))
        {
            TransformOrbIntoShield();
        }
        else if (activeShield != null && !IsHandAboveForehead(overheadReleaseRadius, foreheadReleaseOffset))
        {
            ReleaseActiveShield();
        }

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

        SyncCombinedShields();
    }

    private void SyncCombinedShields()
    {
        WaterHandBender partner = null;
        for (int i = 0; i < ActiveBenders.Count; i++)
        {
            WaterHandBender other = ActiveBenders[i];
            if (other != null && other != this && other.IsHoldingFaceShield)
            {
                partner = other;
                break;
            }
        }

        if (activeShield != null && !activeShield.IsEnding && !activeShield.IsFrozen)
        {
            if (partner != null && partner.activeShield != null && !partner.activeShield.IsEnding && !partner.activeShield.IsFrozen)
            {
                bool isPrimary = controller == OVRInput.Controller.LTouch || (controller != OVRInput.Controller.RTouch && GetEntityId() < partner.GetEntityId());
                activeShield.SetCombinedState(true, isPrimary, partner.transform);
            }
            else
            {
                activeShield.SetCombinedState(false, true, null);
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

        Vector3 flatForward = headTransform != null ? headTransform.forward : transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f)
        {
            flatForward = Vector3.forward;
        }
        flatForward.Normalize();

        Vector3 pushedOutPos = transform.position + (flatForward * shieldPushOutDistance);
        Material shieldMat = waterShieldMaterial != null ? waterShieldMaterial : fallbackWaterMat;

        GameObject shieldObj = new GameObject("WaterShieldWall");
        activeShield = shieldObj.AddComponent<WaterShieldWall>();
        activeShield.horizontalFollowSpeed = horizontalFollowSpeed;
        activeShield.OnFrozenToIce += HandleShieldFrozen;
        activeShield.Initialize(
            playerRoot,
            transform,
            headTransform,
            orbPos,
            orbScale,
            pushedOutPos,
            flatForward,
            shieldMat,
            iceShieldMaterial
        );
        { var netShield = activeShield; SpellNet.TrackShield(netShield.transform, ElementType.Water, netShield, () => netShield != null && netShield.IsFrozen); }

        StartCoroutine(TriggerHaptic(0.3f, 0.3f, 0.07f));
    }

    private void ReleaseActiveShield()
    {
        if (activeShield == null)
        {
            return;
        }

        activeShield.OnFrozenToIce -= HandleShieldFrozen;
        activeShield.ReleaseShield();
        activeShield = null;
    }

    private void LaunchWithChestPlaneLogic(WaterOrbMove orb, float peakSpeed)
    {
        if (headTransform == null)
        {
            orb.ReleaseAndThrow(transform.forward, peakSpeed, false, transform.position.y);
            return;
        }

        Vector3 flatLookDir = headTransform.forward;
        flatLookDir.y = 0f;
        if (flatLookDir.sqrMagnitude < 0.001f)
        {
            flatLookDir = Vector3.forward;
        }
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
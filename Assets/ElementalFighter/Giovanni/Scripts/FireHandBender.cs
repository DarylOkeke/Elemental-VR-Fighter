using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FireHandBender : MonoBehaviour
{
    public static readonly List<FireHandBender> ActiveBenders = new List<FireHandBender>();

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

    [Header("Fire Move & Wall Setup")]
    public GameObject fireOrbPrefab;
    public Material fireWallMaterial;
    public Material moltenLavaMaterial;
    public GameObject playerRoot;

    public FireWallShield ActiveWall => activeWall;
    public bool IsHoldingFaceShield => activeWall != null && !activeWall.IsEnding && IsHandAboveForehead(overheadReleaseRadius, foreheadReleaseOffset);
    public bool HasFullSizeOrb => activeOrb != null && (isOrbReady || activeOrb.transform.localScale.x >= 0.16f);

    private FireOrbMove activeOrb;
    private FireWallShield activeWall;
    private bool isOrbReady = false;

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
        if (activeWall != null)
        {
            ReleaseActiveWall();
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
            activeOrb.OnIgnited -= HandleOrbIgnited;
            activeOrb.CancelOrb();
            activeOrb = null;
        }
        isOrbReady = false;
        if (activeWall != null)
        {
            ReleaseActiveWall();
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
            if (activeOrb == null && activeWall == null && fireOrbPrefab != null)
            {
                GameObject orbObj = Instantiate(fireOrbPrefab, transform.position, Quaternion.identity);
                activeOrb = orbObj.GetComponent<FireOrbMove>();
                SpellNet.TrackProjectile(orbObj.transform, ElementType.Fire);
                isOrbReady = false;
                if (activeOrb != null)
                {
                    activeOrb.OnIgnited += HandleOrbIgnited;
                    activeOrb.BeginIgnite(playerRoot, transform);
                    StartCoroutine(TriggerHaptic(0.5f, 0.35f, 0.05f));
                }
            }
        }

        if (activeOrb != null && activeWall == null && IsHandAboveForehead(overheadActivateRadius, foreheadHeightOffset))
        {
            TransformOrbIntoFireWall();
        }
        else if (activeWall != null && !IsHandAboveForehead(overheadReleaseRadius, foreheadReleaseOffset))
        {
            ReleaseActiveWall();
        }

        if (OVRInput.GetUp(grabButton, controller))
        {
            if (activeWall != null)
            {
                ReleaseActiveWall();
            }
            else if (activeOrb != null)
            {
                activeOrb.OnIgnited -= HandleOrbIgnited;
                LaunchWithChestPlaneLogic(activeOrb, GetPeakHandSpeed());
                activeOrb = null;
                isOrbReady = false;
            }
        }

        SyncCombinedWalls();
    }

    private void SyncCombinedWalls()
    {
        FireHandBender partner = null;
        for (int i = 0; i < ActiveBenders.Count; i++)
        {
            FireHandBender other = ActiveBenders[i];
            if (other != null && other != this && other.IsHoldingFaceShield)
            {
                partner = other;
                break;
            }
        }

        if (activeWall != null && !activeWall.IsEnding && !activeWall.IsLockedWall)
        {
            if (partner != null && partner.activeWall != null && !partner.activeWall.IsEnding && !partner.activeWall.IsLockedWall)
            {
                bool isPrimary = controller == OVRInput.Controller.LTouch || (controller != OVRInput.Controller.RTouch && GetEntityId() < partner.GetEntityId());
                activeWall.SetCombinedState(true, isPrimary, partner.transform);
            }
            else
            {
                activeWall.SetCombinedState(false, true, null);
            }
        }
    }

    private void TransformOrbIntoFireWall()
    {
        Vector3 orbStartPos = activeOrb.transform.position;
        Material fallbackFireMat = activeOrb.fireMaterial;

        activeOrb.OnIgnited -= HandleOrbIgnited;
        activeOrb.CancelOrb();
        activeOrb = null;
        isOrbReady = false;

        Vector3 flatForward = headTransform != null ? headTransform.forward : transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f)
        {
            flatForward = Vector3.forward;
        }
        flatForward.Normalize();

        Vector3 pushedOutPos = transform.position + (flatForward * shieldPushOutDistance);
        Material wallMat = fireWallMaterial != null ? fireWallMaterial : fallbackFireMat;

        GameObject wallObj = new GameObject("FireWallShield");
        activeWall = wallObj.AddComponent<FireWallShield>();
        activeWall.horizontalFollowSpeed = horizontalFollowSpeed;
        activeWall.OnFireWallLocked += HandleFireWallLocked;
        activeWall.Initialize(playerRoot, transform, headTransform, orbStartPos, pushedOutPos, flatForward, wallMat, moltenLavaMaterial);
        { var netShield = activeWall; SpellNet.TrackShield(netShield.transform, ElementType.Fire, netShield, () => netShield != null && netShield.IsLockedWall); }

        StartCoroutine(TriggerHaptic(0.45f, 0.4f, 0.08f));
    }

    private void ReleaseActiveWall()
    {
        if (activeWall == null)
        {
            return;
        }

        activeWall.OnFireWallLocked -= HandleFireWallLocked;
        activeWall.ReleaseShield();
        activeWall = null;
    }

    private void LaunchWithChestPlaneLogic(FireOrbMove orb, float peakSpeed)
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

    private void HandleOrbIgnited()
    {
        isOrbReady = true;
        StartCoroutine(TriggerHaptic(0.3f, 0.25f, 0.05f));
    }

    private void HandleFireWallLocked()
    {
        StartCoroutine(TriggerHaptic(0.8f, 0.6f, 0.14f));
    }

    private IEnumerator TriggerHaptic(float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, controller);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EarthHandBender : MonoBehaviour
{
    public static readonly List<EarthHandBender> ActiveBenders = new List<EarthHandBender>();

    [Header("VR Controller")]
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;

    [Header("Forehead-Height Shield")]
    public float overheadActivateRadius = 0.45f;
    public float overheadReleaseRadius = 0.62f;
    public float foreheadHeightOffset = 0.12f;
    public float foreheadReleaseOffset = 0.02f;
    public float shieldPushOutDistance = 0.55f;

    [Header("Ground Pointing Radius")]
    public float maxGroundRadius = 7.5f;
    public float maxRayDistance = 12.0f;

    [Header("Chest-Level Plane & Hand Height Thresholds")]
    public Transform headTransform;
    public float planeHeightOffset = -0.30f;
    public float highHandThreshold = 0.08f;
    public float lowHandThreshold = -0.60f;
    public float highShotUpSlope = 0.45f;
    public float lowShotDownSlope = 0.40f;

    [Header("Earth Move & Shield Setup")]
    public GameObject earthOrbPrefab;
    public Material earthRockMaterial;
    public GameObject playerRoot;

    public EarthWallShield ActiveWall => activeWall;
    public bool IsHoldingFaceShield => activeWall != null && !activeWall.IsEnding && IsHandAboveForehead(overheadReleaseRadius, foreheadReleaseOffset);
    public bool HasFullSizeOrb => activeOrb != null && (isOrbReady || activeOrb.transform.localScale.x >= 0.16f);

    private EarthOrbMove activeOrb;
    private EarthWallShield activeWall;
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
            activeOrb.OnHardenedAtHand -= HandleOrbHardened;
            Destroy(activeOrb.gameObject);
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
            if (activeOrb == null && activeWall == null && earthOrbPrefab != null)
            {
                Vector3 groundPos;
                if (TryFindPointedGround(out groundPos))
                {
                    GameObject orbObj = Instantiate(earthOrbPrefab, groundPos, Quaternion.identity);
                    activeOrb = orbObj.GetComponent<EarthOrbMove>();
                    SpellNet.TrackProjectile(orbObj.transform, ElementType.Earth);
                    isOrbReady = false;
                    if (activeOrb != null)
                    {
                        activeOrb.OnHardenedAtHand += HandleOrbHardened;
                        activeOrb.BeginPullFromGround(playerRoot, transform, groundPos);
                        StartCoroutine(TriggerHaptic(0.35f, 0.35f, 0.07f));
                    }
                }
            }
        }

        if (activeOrb != null && activeWall == null && IsHandAboveForehead(overheadActivateRadius, foreheadHeightOffset))
        {
            TransformOrbIntoEarthWall();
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
                activeOrb.OnHardenedAtHand -= HandleOrbHardened;
                LaunchWithChestPlaneLogic(activeOrb, GetPeakHandSpeed());
                activeOrb = null;
                isOrbReady = false;
            }
        }

        SyncCombinedWalls();
    }

    private void SyncCombinedWalls()
    {
        EarthHandBender partner = null;
        for (int i = 0; i < ActiveBenders.Count; i++)
        {
            EarthHandBender other = ActiveBenders[i];
            if (other != null && other != this && other.IsHoldingFaceShield)
            {
                partner = other;
                break;
            }
        }

        if (activeWall != null && !activeWall.IsEnding && !activeWall.IsHardened)
        {
            if (partner != null && partner.activeWall != null && !partner.activeWall.IsEnding && !partner.activeWall.IsHardened)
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

    private bool TryFindPointedGround(out Vector3 groundPoint)
    {
        groundPoint = Vector3.zero;
        Vector3 bodyPos = headTransform != null ? headTransform.position : transform.root.position;
        Ray ray = new Ray(transform.position, transform.forward);

        RaycastHit[] hits = Physics.RaycastAll(ray, maxRayDistance, ~0, QueryTriggerInteraction.Ignore);
        float closestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            bool isSelf = playerRoot != null && hits[i].transform.IsChildOf(playerRoot.transform);
            bool isUpwardSurface = hits[i].normal.y >= 0.55f;

            if (!isSelf && isUpwardSurface && hits[i].distance < closestDist)
            {
                Vector3 flatDelta = hits[i].point - bodyPos;
                flatDelta.y = 0f;
                if (flatDelta.magnitude <= maxGroundRadius)
                {
                    closestDist = hits[i].distance;
                    groundPoint = hits[i].point;
                    found = true;
                }
            }
        }

        return found;
    }

    private void TransformOrbIntoEarthWall()
    {
        Material matToUse = earthRockMaterial != null ? earthRockMaterial : activeOrb.rockMaterial;
        activeOrb.OnHardenedAtHand -= HandleOrbHardened;
        Destroy(activeOrb.gameObject);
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
        Vector3 groundPos = FindGroundDirectlyBelow(pushedOutPos);

        EarthOrbMove.SpawnGroundHole(groundPos, 0.95f, 4.0f, matToUse);

        GameObject wallObj = new GameObject("EarthWallShield");
        activeWall = wallObj.AddComponent<EarthWallShield>();
        activeWall.OnWallHardened += HandleWallHardened;
        activeWall.Initialize(playerRoot, transform, headTransform, groundPos, flatForward, matToUse);
        { var netShield = activeWall; SpellNet.TrackShield(netShield.transform, ElementType.Earth, netShield, () => netShield != null && netShield.IsHardened); }

        StartCoroutine(TriggerHaptic(0.55f, 0.45f, 0.09f));
    }

    private Vector3 FindGroundDirectlyBelow(Vector3 pos)
    {
        Vector3 origin = new Vector3(pos.x, pos.y + 1.0f, pos.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        Vector3 result = new Vector3(pos.x, playerRoot != null ? playerRoot.transform.position.y : 0f, pos.z);

        for (int i = 0; i < hits.Length; i++)
        {
            bool isSelf = playerRoot != null && hits[i].transform.IsChildOf(playerRoot.transform);
            if (!isSelf && hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                result = hits[i].point;
            }
        }

        return result;
    }

    private void ReleaseActiveWall()
    {
        if (activeWall == null)
        {
            return;
        }

        activeWall.OnWallHardened -= HandleWallHardened;
        activeWall.ReleaseShield();
        activeWall = null;
    }

    private void LaunchWithChestPlaneLogic(EarthOrbMove orb, float peakSpeed)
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

    private void HandleOrbHardened()
    {
        isOrbReady = true;
        StartCoroutine(TriggerHaptic(0.65f, 0.50f, 0.09f));
    }

    private void HandleWallHardened()
    {
        StartCoroutine(TriggerHaptic(0.85f, 0.65f, 0.16f));
    }

    private IEnumerator TriggerHaptic(float frequency, float amplitude, float duration)
    {
        OVRInput.SetControllerVibration(frequency, amplitude, controller);
        yield return new WaitForSeconds(duration);
        OVRInput.SetControllerVibration(0f, 0f, controller);
    }
}
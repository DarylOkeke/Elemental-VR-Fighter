using System.Collections;
using UnityEngine;

public class EarthHandBender : MonoBehaviour
{
    [Header("VR Controller")]
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;
    public OVRInput.Button shieldTriggerButton = OVRInput.Button.PrimaryIndexTrigger;

    [Header("Ground Pointing Radius")]
    [Tooltip("Maximum horizontal radius around you from which you can pull a rock or plant a wall.")]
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
    public float fallbackWallDistance = 1.6f;
    public GameObject playerRoot;

    private EarthOrbMove activeOrb;
    private EarthWallShield activeWall;
    private bool pendingWallRelease = false;

    private Vector3 lastPosition;
    private readonly float[] speedBuffer = new float[6];
    private int bufferIndex = 0;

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

        // 1. Point at the ground within radius and squeeze Grip -> pull rock from ground
        if (OVRInput.GetDown(grabButton, controller))
        {
            if (activeOrb == null && activeWall == null && earthOrbPrefab != null)
            {
                Vector3 groundPos;
                if (TryFindPointedGround(out groundPos))
                {
                    GameObject orbObj = Instantiate(earthOrbPrefab, groundPos, Quaternion.identity);
                    activeOrb = orbObj.GetComponent<EarthOrbMove>();
                    if (activeOrb != null)
                    {
                        activeOrb.OnHardenedAtHand += HandleOrbHardened;
                        activeOrb.BeginPullFromGround(playerRoot, transform, groundPos);
                        StartCoroutine(TriggerHaptic(0.35f, 0.35f, 0.07f));
                    }
                }
            }
        }

        // 2. Press Trigger while holding/pulling orb -> shoot orb into pointed ground spot to raise wall
        if (OVRInput.GetDown(shieldTriggerButton, controller))
        {
            if (activeOrb != null && activeWall == null)
            {
                ShootOrbIntoGroundForWall();
            }
        }

        // 3. Release Trigger -> release wall (drops immediately if < 2s, stays 7s if hardened)
        if (OVRInput.GetUp(shieldTriggerButton, controller))
        {
            if (activeWall != null)
            {
                ReleaseActiveWall();
            }
            else
            {
                pendingWallRelease = true;
            }
        }

        // 4. Release Grip -> release wall OR launch/drop rock at any point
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
            }
            else
            {
                pendingWallRelease = true;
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

    private void ShootOrbIntoGroundForWall()
    {
        EarthOrbMove orbToShoot = activeOrb;
        activeOrb.OnHardenedAtHand -= HandleOrbHardened;
        activeOrb = null;
        pendingWallRelease = false;

        Vector3 targetGround;
        if (!TryFindPointedGround(out targetGround))
        {
            Vector3 bodyPos = headTransform != null ? headTransform.position : transform.root.position;
            Vector3 bodyToHand = transform.position - bodyPos;
            bodyToHand.y = 0f;
            if (bodyToHand.sqrMagnitude < 0.005f)
            {
                bodyToHand = headTransform != null ? headTransform.forward : transform.forward;
                bodyToHand.y = 0f;
            }
            bodyToHand.Normalize();

            Vector3 samplePos = bodyPos + (bodyToHand * fallbackWallDistance);
            targetGround = FindGroundDirectlyBelow(samplePos);
        }

        Vector3 bodyCenter = headTransform != null ? headTransform.position : transform.root.position;
        Vector3 outwardNormal = targetGround - bodyCenter;
        outwardNormal.y = 0f;
        if (outwardNormal.sqrMagnitude < 0.005f)
        {
            outwardNormal = transform.forward;
            outwardNormal.y = 0f;
        }
        outwardNormal.Normalize();

        Material matToUse = earthRockMaterial != null ? earthRockMaterial : orbToShoot.rockMaterial;

        StartCoroutine(TriggerHaptic(0.45f, 0.40f, 0.08f));
        orbToShoot.ShootIntoGround(targetGround, () =>
        {
            SpawnEarthWall(targetGround, outwardNormal, matToUse);
        });
    }

    private void SpawnEarthWall(Vector3 groundPos, Vector3 outwardNormal, Material rockMat)
    {
        GameObject wallObj = new GameObject("EarthWallShield");
        activeWall = wallObj.AddComponent<EarthWallShield>();
        activeWall.OnWallHardened += HandleWallHardened;
        activeWall.Initialize(playerRoot, transform, groundPos, outwardNormal, rockMat);

        StartCoroutine(TriggerHaptic(0.55f, 0.45f, 0.09f));

        if (pendingWallRelease)
        {
            pendingWallRelease = false;
            ReleaseActiveWall();
        }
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
using System.Collections;
using UnityEngine;

public class FireHandBender : MonoBehaviour
{
    [Header("VR Controller")]
    public OVRInput.Controller controller = OVRInput.Controller.RTouch;
    public OVRInput.Button grabButton = OVRInput.Button.PrimaryHandTrigger;
    public OVRInput.Button shieldTriggerButton = OVRInput.Button.PrimaryIndexTrigger;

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
    public float shieldPushOutDistance = 0.60f;
    public GameObject playerRoot;

    private FireOrbMove activeOrb;
    private FireWallShield activeWall;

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

        if (OVRInput.GetDown(grabButton, controller))
        {
            if (activeOrb == null && activeWall == null && fireOrbPrefab != null)
            {
                GameObject orbObj = Instantiate(fireOrbPrefab, transform.position, Quaternion.identity);
                activeOrb = orbObj.GetComponent<FireOrbMove>();
                if (activeOrb != null)
                {
                    activeOrb.OnIgnited += HandleOrbIgnited;
                    activeOrb.BeginIgnite(playerRoot, transform);
                    StartCoroutine(TriggerHaptic(0.5f, 0.35f, 0.05f));
                }
            }
        }

        if (OVRInput.GetDown(shieldTriggerButton, controller))
        {
            if (activeOrb != null && activeWall == null)
            {
                TransformOrbIntoFireWall();
            }
        }

        if (OVRInput.GetUp(shieldTriggerButton, controller))
        {
            if (activeWall != null)
            {
                ReleaseActiveWall();
            }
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
            }
        }
    }

    private void TransformOrbIntoFireWall()
    {
        Material fallbackFireMat = activeOrb.fireMaterial;
        activeOrb.OnIgnited -= HandleOrbIgnited;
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
            if (bodyToHand.sqrMagnitude < 0.001f)
            {
                bodyToHand = Vector3.forward;
            }
        }
        bodyToHand.Normalize();

        Vector3 pushedOutPos = transform.position + bodyToHand * shieldPushOutDistance;
        Material wallMat = fireWallMaterial != null ? fireWallMaterial : fallbackFireMat;

        GameObject wallObj = new GameObject("FireWallShield");
        activeWall = wallObj.AddComponent<FireWallShield>();
        activeWall.OnFireWallLocked += HandleFireWallLocked;
        activeWall.Initialize(playerRoot, transform, pushedOutPos, bodyToHand, wallMat);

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

    private void HandleOrbIgnited()
    {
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
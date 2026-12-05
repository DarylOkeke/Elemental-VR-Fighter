using System;
using System.Collections;
using UnityEngine;

public class EarthWallShield : MonoBehaviour, IDamageable
{
    [Header("Drag-Up Earth Wall Dimensions")]
    public float wallWidth = 1.75f;
    public float wallThickness = 0.38f;
    public float initialHeight = 0.20f;
    public float headClearance = 0.48f;
    public float fallbackMaxHeight = 2.35f;
    public float upwardDragMultiplier = 3.2f;

    [Header("Timing & Durability")]
    public float holdTimeToHarden = 2f;
    public float hardenAnimDuration = 0.42f;
    public float hardenedStayDuration = 7f;
    public float unhardenedDropDuration = 0.28f;
    public float softRockHealth = 80f;
    public float hardRockHealth = 220f;

    [Header("Crumble Fall Pieces")]
    public int crumbleColumns = 4;
    public int crumbleRows = 5;

    public bool IsHardened => isHardened;
    public event Action OnWallHardened;

    private GameObject owner;
    private Transform handTransform;
    private Material wallMaterialInstance;
    private BoxCollider wallCollider;

    private bool isHeld = true;
    private bool isHardened = false;
    private bool isEnding = false;
    private float holdTimer = 0f;
    private float currentHealth;

    private float groundY = 0f;
    private float lastHandY = 0f;
    private float currentHeight = 0.20f;
    private float targetMaxHeight = 2.35f;
    private Vector3 wallBasePos;

    public void Initialize(
        GameObject creator,
        Transform hand,
        Vector3 groundHitPos,
        Vector3 flatOutwardNormal,
        Material rockMat)
    {
        owner = creator;
        handTransform = hand;
        currentHealth = softRockHealth;
        groundY = groundHitPos.y;
        wallBasePos = new Vector3(groundHitPos.x, groundY, groundHitPos.z);
        lastHandY = hand != null ? hand.position.y : groundY + 1.0f;
        currentHeight = initialHeight;

        float topY = Camera.main != null
            ? Camera.main.transform.position.y + headClearance
            : groundY + fallbackMaxHeight;
        targetMaxHeight = Mathf.Max(1.85f, topY - groundY);

        flatOutwardNormal.y = 0f;
        if (flatOutwardNormal.sqrMagnitude < 0.001f)
        {
            flatOutwardNormal = Vector3.forward;
        }
        transform.rotation = Quaternion.LookRotation(flatOutwardNormal.normalized, Vector3.up);

        BuildCraggyWallVisual(rockMat);
        UpdateWallTransform();
    }

    private void BuildCraggyWallVisual(Material rockMat)
    {
        if (rockMat != null)
        {
            wallMaterialInstance = new Material(rockMat);
        }
        else
        {
            Shader s = Shader.Find("Gio/EarthRock");
            if (s != null)
            {
                wallMaterialInstance = new Material(s);
            }
        }

        if (wallMaterialInstance != null && wallMaterialInstance.HasProperty("_HardenProgress"))
        {
            wallMaterialInstance.SetFloat("_HardenProgress", 0f);
        }

        Mesh rockMesh = EarthOrbMove.GetJaggedRockMesh();

        int pillars = 5;
        for (int i = 0; i < pillars; i++)
        {
            float normX = ((float)i / (pillars - 1)) - 0.5f;
            GameObject pillar = new GameObject("EarthPillar_" + i);
            pillar.transform.SetParent(transform, false);

            float heightJitter = (i == 0 || i == pillars - 1) ? 0.88f : UnityEngine.Random.Range(0.96f, 1.05f);
            pillar.transform.localPosition = new Vector3(normX * 0.82f, (heightJitter - 1f) * 0.5f, UnityEngine.Random.Range(-0.08f, 0.08f));
            pillar.transform.localScale = new Vector3(0.34f, heightJitter, UnityEngine.Random.Range(0.88f, 1.15f));
            pillar.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(-12f, 12f), UnityEngine.Random.Range(-3f, 3f));

            MeshFilter mf = pillar.AddComponent<MeshFilter>();
            mf.sharedMesh = rockMesh;

            MeshRenderer mr = pillar.AddComponent<MeshRenderer>();
            if (wallMaterialInstance != null)
            {
                mr.sharedMaterial = wallMaterialInstance;
            }
        }

        wallCollider = gameObject.AddComponent<BoxCollider>();
        wallCollider.size = new Vector3(1.0f, 1.0f, 1.0f);
        wallCollider.isTrigger = false;
    }

    private void Update()
    {
        if (isEnding)
        {
            return;
        }

        if (isHeld)
        {
            if (handTransform != null)
            {
                float currentHandY = handTransform.position.y;
                float deltaHandY = currentHandY - lastHandY;
                lastHandY = currentHandY;

                if (deltaHandY > 0f && currentHeight < targetMaxHeight)
                {
                    currentHeight = Mathf.Min(targetMaxHeight, currentHeight + (deltaHandY * upwardDragMultiplier));
                    UpdateWallTransform();
                }
            }

            if (!isHardened)
            {
                holdTimer += Time.deltaTime;
                if (holdTimer >= holdTimeToHarden)
                {
                    StartHardenAnimation();
                }
            }
        }
    }

    private void UpdateWallTransform()
    {
        transform.localScale = new Vector3(wallWidth, currentHeight, wallThickness);
        transform.position = new Vector3(wallBasePos.x, groundY + (currentHeight * 0.5f), wallBasePos.z);
    }

    private void StartHardenAnimation()
    {
        isHardened = true;
        currentHealth = hardRockHealth;
        OnWallHardened?.Invoke();
        StartCoroutine(HardenSweepRoutine());
    }

    private IEnumerator HardenSweepRoutine()
    {
        float elapsed = 0f;
        while (elapsed < hardenAnimDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, hardenAnimDuration));

            if (wallMaterialInstance != null && wallMaterialInstance.HasProperty("_HardenProgress"))
            {
                wallMaterialInstance.SetFloat("_HardenProgress", t);
            }
            yield return null;
        }

        if (wallMaterialInstance != null && wallMaterialInstance.HasProperty("_HardenProgress"))
        {
            wallMaterialInstance.SetFloat("_HardenProgress", 1f);
        }
    }

    public void ReleaseShield()
    {
        if (!isHeld)
        {
            return;
        }

        isHeld = false;
        if (isEnding)
        {
            return;
        }

        if (isHardened)
        {
            StartCoroutine(HardenedLifetimeRoutine());
        }
        else
        {
            StartCoroutine(ImmediateDropRoutine());
        }
    }

    private IEnumerator HardenedLifetimeRoutine()
    {
        yield return new WaitForSeconds(hardenedStayDuration);
        if (!isEnding)
        {
            CrumbleAndFall();
        }
    }

    private IEnumerator ImmediateDropRoutine()
    {
        if (isEnding)
        {
            yield break;
        }
        isEnding = true;

        if (wallCollider != null)
        {
            wallCollider.enabled = false;
        }

        float startH = currentHeight;
        float elapsed = 0f;

        while (elapsed < unhardenedDropDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.03f, unhardenedDropDuration));
            float dropT = t * t;

            currentHeight = Mathf.Lerp(startH, 0.02f, dropT);
            UpdateWallTransform();
            yield return null;
        }

        Destroy(gameObject);
    }

    private void CrumbleAndFall()
    {
        if (isEnding)
        {
            return;
        }
        isEnding = true;

        Mesh rockMesh = EarthOrbMove.GetJaggedRockMesh();
        Vector3 wallScale = transform.localScale;
        float cellW = wallScale.x / Mathf.Max(1, crumbleColumns);
        float cellH = wallScale.y / Mathf.Max(1, crumbleRows);

        for (int x = 0; x < crumbleColumns; x++)
        {
            for (int y = 0; y < crumbleRows; y++)
            {
                float normX = ((x + 0.5f) / crumbleColumns) - 0.5f;
                float normY = ((y + 0.5f) / crumbleRows) - 0.5f;

                Vector3 localOffset = new Vector3(normX * wallScale.x, normY * wallScale.y, 0f);
                Vector3 worldPos = transform.position + (transform.rotation * localOffset);

                GameObject piece = new GameObject("EarthWallChunk");
                piece.transform.position = worldPos;
                piece.transform.rotation = UnityEngine.Random.rotation;
                piece.transform.localScale = new Vector3(
                    cellW * UnityEngine.Random.Range(0.55f, 0.90f),
                    cellH * UnityEngine.Random.Range(0.55f, 0.90f),
                    wallScale.z * UnityEngine.Random.Range(0.55f, 0.90f)
                );

                MeshFilter mf = piece.AddComponent<MeshFilter>();
                mf.sharedMesh = rockMesh;

                MeshRenderer mr = piece.AddComponent<MeshRenderer>();
                if (wallMaterialInstance != null)
                {
                    mr.sharedMaterial = wallMaterialInstance;
                }

                SphereCollider sc = piece.AddComponent<SphereCollider>();
                sc.radius = 0.42f;

                Rigidbody rb = piece.AddComponent<Rigidbody>();
                rb.mass = 1.2f;
                rb.useGravity = true;

                Vector3 dropForce = Vector3.down * UnityEngine.Random.Range(0.3f, 1.2f)
                    + transform.forward * UnityEngine.Random.Range(-0.4f, 0.4f)
                    + transform.right * UnityEngine.Random.Range(-0.3f, 0.3f);
                rb.AddForce(dropForce, ForceMode.Impulse);
                rb.AddTorque(UnityEngine.Random.insideUnitSphere * 2.0f, ForceMode.Impulse);

                RockDebrisFade fade = piece.AddComponent<RockDebrisFade>();
                fade.lifetime = UnityEngine.Random.Range(2.2f, 3.2f);
            }
        }

        Destroy(gameObject);
    }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        if (attacker == owner || isEnding)
        {
            return;
        }

        currentHealth -= damage;
        if (currentHealth <= 0f)
        {
            if (isHardened)
            {
                CrumbleAndFall();
            }
            else
            {
                StartCoroutine(ImmediateDropRoutine());
            }
        }
    }
}
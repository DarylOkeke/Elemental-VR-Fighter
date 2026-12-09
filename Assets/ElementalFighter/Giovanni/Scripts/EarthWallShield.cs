using System;
using System.Collections;
using UnityEngine;

public class EarthWallShield : MonoBehaviour, IDamageable, IShield
{
    [Header("Wide Stationary Earth Wall")]
    public float wallWidth = 2.65f;
    public float wallThickness = 0.56f;
    public float wallArcDepth = 0.36f;
    public int columnCount = 9;
    public int rowCount = 4;
    public float initialHeight = 0.25f;
    public float headClearance = 0.50f;
    public float fallbackMaxHeight = 2.35f;
    public float riseDuration = 0.24f;

    [Header("Timing & Durability")]
    public float holdTimeToHarden = 2f;
    public float hardenAnimDuration = 0.42f;
    public float hardenedStayDuration = 7f;
    public float unhardenedDropDuration = 0.28f;
    public float softRockHealth = 140f;
    public float hardRockHealth = 320f;

    [Header("Crumble Fall Pieces")]
    public int crumbleColumns = 6;
    public int crumbleRows = 5;

    public bool IsHardened => isHardened;
    public bool IsEnding => isEnding;
    public event Action OnWallHardened;

    private GameObject owner;
    private Material wallMaterialInstance;
    private BoxCollider wallCollider;

    private bool isHeld = true;
    private bool isHardened = false;
    private bool isEnding = false;
    private float holdTimer = 0f;
    private float currentHealth;

    private float riseTimer = 0f;
    private float groundY = 0f;
    private float targetMaxHeight = 2.35f;
    private float currentHeight = 0.25f;
    private Vector3 wallBasePos;
    private Vector3 lockedForward;

    public void Initialize(
        GameObject creator,
        Transform hand,
        Transform head,
        Vector3 groundHitPos,
        Vector3 flatOutwardNormal,
        Material rockMat)
    {
        owner = creator;
        Transform activeHead = head != null ? head : (Camera.main != null ? Camera.main.transform : null);
        currentHealth = softRockHealth;
        groundY = groundHitPos.y;
        currentHeight = initialHeight;

        flatOutwardNormal.y = 0f;
        if (flatOutwardNormal.sqrMagnitude < 0.001f)
        {
            flatOutwardNormal = Vector3.forward;
        }
        lockedForward = flatOutwardNormal.normalized;
        wallBasePos = new Vector3(groundHitPos.x, groundY, groundHitPos.z);

        float topY = activeHead != null
            ? activeHead.position.y + headClearance
            : groundY + fallbackMaxHeight;
        targetMaxHeight = Mathf.Max(1.90f, topY - groundY);

        transform.rotation = Quaternion.LookRotation(lockedForward, Vector3.up);

        BuildSporadicWall(rockMat);
        UpdateWallTransform();
    }

    public void SetCombinedState(bool combined, bool primary, Transform otherHand)
    {
        if (isHardened || isEnding)
        {
            return;
        }

        bool visible = !combined || primary;
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = visible;
        }
        if (wallCollider != null)
        {
            wallCollider.enabled = visible;
        }
    }

    private static float Hash01(int seed)
    {
        uint x = (uint)(seed * 747796405 + 2891336453);
        x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737;
        x = (x >> 22) ^ x;
        return (x & 0x00FFFFFFu) / 16777216f;
    }

    private void BuildSporadicWall(Material rockMat)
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
        int cols = Mathf.Max(3, columnCount);
        int rows = Mathf.Max(2, rowCount);
        float baseBlockW = 1.0f / cols;
        float baseBlockH = 1.0f / rows;

        int idx = 0;
        for (int r = 0; r < rows; r++)
        {
            float rowNorm = ((float)r / (rows - 1)) - 0.5f;
            float stagger = (r % 2 == 1) ? (baseBlockW * 0.42f) : 0f;

            for (int c = 0; c < cols; c++)
            {
                idx++;
                float colNorm = ((float)c / (cols - 1)) * 2f - 1f;

                float jitterX = (Hash01(idx * 13 + 1) - 0.5f) * baseBlockW * 0.55f;
                float jitterY = (Hash01(idx * 17 + 2) - 0.5f) * baseBlockH * 0.45f;
                float arcZ = ((1f - (colNorm * colNorm)) * (wallArcDepth / Mathf.Max(0.1f, wallThickness)))
                    + ((Hash01(idx * 23 + 3) - 0.5f) * 0.55f);

                float scaleW = baseBlockW * Mathf.Lerp(0.82f, 1.55f, Hash01(idx * 29 + 4));
                float scaleH = baseBlockH * Mathf.Lerp(0.85f, 1.50f, Hash01(idx * 31 + 5));
                float scaleD = Mathf.Lerp(0.75f, 1.45f, Hash01(idx * 37 + 6));

                float posX = Mathf.Clamp((colNorm * 0.44f) + stagger + jitterX, -0.49f, 0.49f);
                float posY = Mathf.Clamp(rowNorm * (1f - baseBlockH * 0.65f) + jitterY, -0.48f, 0.48f);

                GameObject block = new GameObject("EarthSporadicRock_" + r + "_" + c);
                block.transform.SetParent(transform, false);
                block.transform.localPosition = new Vector3(posX, posY, arcZ);
                block.transform.localScale = new Vector3(scaleW, scaleH, scaleD);
                block.transform.localRotation = Quaternion.identity;

                MeshFilter mf = block.AddComponent<MeshFilter>();
                mf.sharedMesh = rockMesh;

                MeshRenderer mr = block.AddComponent<MeshRenderer>();
                if (wallMaterialInstance != null)
                {
                    mr.sharedMaterial = wallMaterialInstance;
                }
            }
        }

        wallCollider = gameObject.AddComponent<BoxCollider>();
        wallCollider.size = new Vector3(1.0f, 1.0f, 1.15f);
        wallCollider.isTrigger = false;
    }

    private void Update()
    {
        if (isEnding)
        {
            return;
        }

        transform.rotation = Quaternion.LookRotation(lockedForward, Vector3.up);

        if (riseTimer < riseDuration)
        {
            riseTimer += Time.deltaTime;
            float t = Mathf.Clamp01(riseTimer / Mathf.Max(0.02f, riseDuration));
            float easedT = 1f - Mathf.Pow(1f - t, 3f);
            currentHeight = Mathf.Lerp(initialHeight, targetMaxHeight, easedT);
        }

        UpdateWallTransform();

        if (isHeld && !isHardened)
        {
            holdTimer += Time.deltaTime;
            if (holdTimer >= holdTimeToHarden)
            {
                StartHardenAnimation();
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

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = true;
        }
        if (wallCollider != null)
        {
            wallCollider.enabled = true;
        }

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
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = true;
        }
        if (wallCollider != null)
        {
            wallCollider.enabled = true;
        }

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
                float normX = ((x + 0.5f) / crumbleColumns) * 2f - 1f;
                float normY = ((y + 0.5f) / crumbleRows) * 2f - 1f;

                Vector3 localOffset = new Vector3(normX * wallScale.x, normY * wallScale.y, 0f);
                Vector3 worldPos = transform.position + (transform.rotation * localOffset);

                GameObject piece = new GameObject("EarthWallChunk");
                piece.transform.position = worldPos;
                piece.transform.rotation = Quaternion.identity;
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
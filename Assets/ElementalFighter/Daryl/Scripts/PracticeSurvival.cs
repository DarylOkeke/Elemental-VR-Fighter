using UnityEngine;

// effects and timing for the scored fight only
public sealed class PracticeSurvival
{
    public const float FireballRadius = .26f;
    const float SafeCastDistance = 3.65f;
    const string MageAsset = "PracticeArt/SurvivalFireMage";

    readonly Transform rival;
    readonly Transform arena;
    readonly Vector3 home;
    readonly Quaternion homeRotation;
    readonly GameObject flames;
    readonly GameObject fireball;
    readonly GameObject ward;
    readonly Material ember;
    readonly Material gold;
    readonly Material frost;
    readonly Material ice;
    readonly Renderer[] original;
    readonly bool[] originalVisible;
    readonly RaycastHit[] sweptHits = new RaycastHit[16];
    readonly Transform[] sparks = new Transform[5];
    GameObject mage;
    readonly System.Collections.Generic.List<Mesh> mageMeshes = new();
    Transform charge;
    System.Random rhythm;
    Vector3 destination;
    Vector3 previousTarget;
    Vector3 velocity;
    float castStarted;
    float castDuration;
    float wardFlashUntil;
    bool windingUp;
    bool hard;

    public string Name => hard ? "HARD" : "STANDARD";
    public float Speed => hard ? 12.8f : 10.2f;
    public Vector3 Hand => rival.TransformPoint(new Vector3(.44f, .30f, -.43f));

    public PracticeSurvival(Transform room, Transform opponent, Camera view)
    {
        arena = room;
        rival = opponent;
        home = rival.position;
        homeRotation = rival.rotation;
        original = rival.GetComponentsInChildren<Renderer>(true);
        originalVisible = new bool[original.Length];
        for (int i = 0; i < original.Length; i++)
            originalVisible[i] = original[i].enabled;

        ember = ColorMaterial(new Color(1f, .27f, .055f));
        gold = ColorMaterial(new Color(1f, .81f, .32f));
        frost = ColorMaterial(new Color(.30f, .80f, 1f));
        ice = ColorMaterial(new Color(.76f, .98f, 1f));
        flames = new GameObject("Fire cast");
        flames.transform.SetParent(rival, false);
        charge = Sphere(flames.transform, "Gathered ember", Vector3.zero, .24f, gold);
        var seal = SparkRing(flames.transform, "Cast ring", .007f, ember);
        seal.positionCount = 41;
        for (int i = 0; i <= 40; i++)
        {
            float angle = i * Mathf.PI * 2f / 40f;
            seal.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * .28f);
        }
        flames.SetActive(false);

        fireball = new GameObject("Survival fireball");
        fireball.transform.SetParent(arena, false);
        Sphere(fireball.transform, "Flame shell", Vector3.zero, 2f * FireballRadius, ember);
        Sphere(fireball.transform, "Bright core", Vector3.forward * .22f, .20f, gold);
        for (int i = 0; i < sparks.Length; i++)
            sparks[i] = Sphere(fireball.transform, "Trailing ember", Vector3.zero, .14f - .019f * i,
                i % 2 == 0 ? gold : ember);
        fireball.SetActive(false);

        ward = new GameObject("Open ice ward");
        ward.transform.SetParent(view.transform, false);
        ward.transform.localPosition = new Vector3(0f, -.25f, 1.07f);
        for (int i = 0; i < 6; i++)
        {
            var edge = SparkRing(ward.transform, "Ice edge", .017f, i % 2 == 0 ? ice : frost);
            edge.positionCount = 3;
            edge.SetPosition(0, WardPoint(i + .075f, .285f));
            edge.SetPosition(1, WardPoint(i + .50f, .273f));
            edge.SetPosition(2, WardPoint(i + .925f, .285f));
        }
        ward.SetActive(false);
    }

    public void Begin(bool harder, Vector3 player)
    {
        hard = harder;
        rhythm = new System.Random(harder ? 179 : 713);
        previousTarget = player;
        velocity = Vector3.zero;
        TryShowMage();
        StepAway(player);
    }

    public float NextDelay(bool first = false)
    {
        if (first) return .85f;
        return hard ? Vary(.42f, .76f) : Vary(.65f, 1.14f);
    }

    public float BeginCast()
    {
        windingUp = true;
        castStarted = Time.time;
        castDuration = hard ? Vary(.48f, .72f) : Vary(.63f, .93f);
        return castDuration;
    }

    float Vary(float min, float max) => Mathf.Lerp(min, max, (float)rhythm.NextDouble());

    public void StepAway(Vector3 player)
    {
        float x = Vary(.8f, 2.6f);
        if (rival.position.x > .2f || (Mathf.Abs(rival.position.x) <= .2f && rhythm.Next(2) == 0))
            x = -x;
        float z = Mathf.Abs(player.z - home.z) < SafeCastDistance + .45f ? -3.8f : home.z;
        destination = new Vector3(x, home.y, z);
    }

    public bool CanCast(Vector3 target)
    {
        Vector3 flat = target - Hand;
        flat.y = 0f;
        return flat.sqrMagnitude >= SafeCastDistance * SafeCastDistance;
    }

    public Vector3 LeadTarget(Vector3 target, bool dashing)
    {
        if (dashing) return target;
        float flightTime = Vector3.Distance(Hand, target) / Speed;
        return target + Vector3.ClampMagnitude(velocity * flightTime * .65f, hard ? .70f : .50f);
    }

    public void Tick(Vector3 target, float dt, bool shotActive)
    {
        if (dt > 0f)
        {
            Vector3 step = (target - previousTarget) / dt;
            step.y = 0f;
            velocity = Vector3.Lerp(velocity, Vector3.ClampMagnitude(step, 2.3f), Mathf.Min(1f, dt * 12f));
            previousTarget = target;
        }

        // leave a readable launch window: the rival plants its feet while charging
        if (!windingUp)
            rival.position = Vector3.MoveTowards(rival.position, destination, dt * (hard ? 3.3f : 2.55f));
        Vector3 facing = rival.position - target;
        facing.y = 0f;
        if (facing.sqrMagnitude > .01f)
        {
            Quaternion look = Quaternion.LookRotation(facing);
            float load = windingUp ? Mathf.InverseLerp(castStarted, castStarted + castDuration, Time.time) : 0f;
            rival.rotation = look * Quaternion.Euler(-12f * load, 16f * load, 0f);
        }

        if (windingUp)
        {
            if (!flames.activeSelf) flames.SetActive(true);
            float load = Mathf.InverseLerp(castStarted, castStarted + castDuration, Time.time);
            flames.transform.position = Hand;
            flames.transform.localRotation = Quaternion.Euler(0f, 0f, load * 115f);
            flames.transform.localScale = Vector3.one * Mathf.Lerp(.34f, 1.20f, load);
            charge.localScale = Vector3.one * (.18f + .06f * Mathf.Sin(Time.time * 24f));
        }
        else if (!shotActive && flames.activeSelf)
        {
            flames.SetActive(false);
        }
    }

    public void FinishCast()
    {
        windingUp = false;
        flames.SetActive(false);
    }

    public void ShowShot(Vector3 position, Vector3 direction, float distance)
    {
        if (!fireball.activeSelf) fireball.SetActive(true);
        fireball.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        for (int i = 0; i < sparks.Length; i++)
        {
            float spin = distance * 9f + i * 1.8f;
            sparks[i].localPosition = new Vector3(Mathf.Cos(spin), Mathf.Sin(spin), 0f) * (.11f + i * .020f) -
                Vector3.forward * (.26f + i * .12f);
        }
    }

    public bool Hits(CapsuleCollider body, Vector3 origin, Vector3 direction, float distance, out Vector3 impact)
    {
        impact = body.ClosestPoint(origin);
        if ((impact - origin).sqrMagnitude <= FireballRadius * FireballRadius) return true;
        if (distance <= 0f) return false;
        int count = Physics.SphereCastNonAlloc(origin, FireballRadius, direction, sweptHits, distance,
            1 << body.gameObject.layer, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            if (sweptHits[i].collider != body) continue;
            impact = sweptHits[i].point;
            return true;
        }
        return false;
    }

    public void EndShot() => fireball.SetActive(false);

    public void ShowWard(bool held, bool charged = true)
    {
        float glow = Mathf.Clamp01((wardFlashUntil - Time.time) / .22f);
        bool visible = held && (charged || glow > 0f);
        if (ward.activeSelf != visible) ward.SetActive(visible);
        if (visible)
        {
            ward.transform.localScale = Vector3.one * (1f + .13f * glow);
        }
    }

    public void FlashWard() => wardFlashUntil = Time.time + .22f;

    public void StopEffects()
    {
        FinishCast();
        EndShot();
        ShowWard(false);
    }

    public void Reset()
    {
        StopEffects();
        rival.SetPositionAndRotation(home, homeRotation);
        destination = home;
        if (mage != null) mage.SetActive(false);
        wardFlashUntil = 0f;
        for (int i = 0; i < original.Length; i++)
            original[i].enabled = originalVisible[i];
    }

    void TryShowMage()
    {
        if (mage == null) mage = BuildMage();
        bool useMage = mage != null;
        if (useMage) mage.SetActive(true);
        for (int i = 0; i < original.Length; i++)
            original[i].enabled = !useMage && originalVisible[i];
    }

    GameObject BuildMage()
    {
        var asset = Resources.Load<GameObject>(MageAsset);
        if (asset == null) return null;

        var holder = new GameObject("Survival fire mage");
        holder.transform.SetParent(rival, false);
        var model = Object.Instantiate(asset, holder.transform, false);
        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var animator in model.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        foreach (var animation in model.GetComponentsInChildren<Animation>(true))
        {
            animation.Stop();
            animation.enabled = false;
        }

        var material = Resources.Load<Material>("PracticeArt/SurvivalMageMaterial");
        if (material == null || material.shader == null || !material.shader.isSupported) material = ember;
        Bounds bounds = default;
        bool foundMesh = false;

        // bake the pose so the on-screen model does not depend on animated skin bounds
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!skin.gameObject.activeInHierarchy || skin.sharedMesh == null) continue;
            var mesh = new Mesh();
            try { skin.BakeMesh(mesh, false); }
            catch (UnityException)
            {
                Object.Destroy(mesh);
                continue;
            }
            mesh.RecalculateBounds();
            if (mesh.vertexCount == 0 || mesh.subMeshCount == 0 || mesh.bounds.size.sqrMagnitude <= 0f)
            {
                Object.Destroy(mesh);
                continue;
            }
            mageMeshes.Add(mesh);
            var piece = new GameObject(skin.name + " mesh");
            piece.transform.SetParent(skin.transform, false);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>();
        }
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.enabled = false;

        foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0) continue;

            filter.gameObject.layer = rival.gameObject.layer;
            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            renderer.sharedMaterials = materials;
            renderer.enabled = true;
            renderer.forceRenderingOff = false;

            Bounds local = mesh.bounds;
            var toHolder = holder.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 point = toHolder.MultiplyPoint3x4(corner);
                if (float.IsNaN(point.sqrMagnitude) || float.IsInfinity(point.sqrMagnitude))
                    return DiscardMage(holder);
                if (foundMesh) bounds.Encapsulate(point);
                else { bounds = new Bounds(point, Vector3.zero); foundMesh = true; }
            }
        }

        float height = bounds.size.y;
        if (!foundMesh || height < .001f || bounds.size.x < height * .08f ||
            Mathf.Max(bounds.size.x, bounds.size.z) > height * 4f)
            return DiscardMage(holder);

        float scale = 1.85f / height;
        holder.transform.localScale = Vector3.one * scale;
        Vector3 feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        holder.transform.localPosition = Vector3.down - feet;
        return holder;
    }

    GameObject DiscardMage(GameObject holder)
    {
        holder.SetActive(false);
        Object.Destroy(holder);
        ReleaseMageMeshes();
        return null;
    }

    void ReleaseMageMeshes()
    {
        foreach (var mesh in mageMeshes) Object.Destroy(mesh);
        mageMeshes.Clear();
    }

    static Vector3 WardPoint(float index, float radius)
    {
        float angle = Mathf.PI * (.5f + index / 3f);
        return new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * .76f,
            Mathf.Abs(Mathf.Cos(angle)) * .075f);
    }

    static Transform Sphere(Transform parent, string name, Vector3 at, float scale, Material material)
    {
        var item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = at;
        item.transform.localScale = Vector3.one * scale;
        var collider = item.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        item.GetComponent<Renderer>().sharedMaterial = material;
        return item.transform;
    }

    static LineRenderer SparkRing(Transform parent, string title, float width, Material material)
    {
        var line = new GameObject(title).AddComponent<LineRenderer>();
        line.transform.SetParent(parent, false);
        line.useWorldSpace = false;
        line.widthMultiplier = width;
        line.numCornerVertices = 1;
        line.sharedMaterial = material;
        return line;
    }

    static Material ColorMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        var material = new Material(shader);
        material.color = color;
        return material;
    }

    public void Dispose()
    {
        Object.Destroy(ember);
        Object.Destroy(gold);
        Object.Destroy(frost);
        Object.Destroy(ice);
        Object.Destroy(flames);
        Object.Destroy(fireball);
        Object.Destroy(ward);
        if (mage != null) Object.Destroy(mage);
        ReleaseMageMeshes();
    }
}

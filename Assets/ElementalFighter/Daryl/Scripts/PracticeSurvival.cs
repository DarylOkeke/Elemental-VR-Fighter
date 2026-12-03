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
    Animation mageAnimation;
    string mageClip;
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
        AnimateMage("Idle");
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
        AnimateMage("Spellcast_Shoot", true);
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
        Vector3 beforeMove = rival.position;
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

        if (!windingUp && mage != null)
        {
            float strafe = Vector3.Dot(rival.position - beforeMove, mage.transform.right);
            if (Mathf.Abs(strafe) > .001f)
                AnimateMage(strafe < 0f ? "Running_Strafe_Left" : "Running_Strafe_Right");
            else
                AnimateMage("Idle");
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
        mageClip = null;
        wardFlashUntil = 0f;
        for (int i = 0; i < original.Length; i++)
            original[i].enabled = originalVisible[i];
    }

    void TryShowMage()
    {
        if (mage == null)
        {
            var asset = Resources.Load<GameObject>(MageAsset);
            if (asset == null) return;
            mage = Object.Instantiate(asset, rival, false);
            mage.name = "Survival fire mage";
            mage.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            foreach (var collider in mage.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var animator in mage.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            var meshes = mage.GetComponentsInChildren<Renderer>();
            if (meshes.Length == 0) { Object.Destroy(mage); mage = null; return; }
            Bounds bounds = meshes[0].bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
            if (bounds.size.y < .01f) { Object.Destroy(mage); mage = null; return; }
            float scale = 1.85f / bounds.size.y;
            mage.transform.localScale *= scale;
            Vector3 center = rival.InverseTransformPoint(bounds.center);
            mage.transform.localPosition -= center * scale;
            mage.transform.localPosition += Vector3.down * .075f;
            SetUpMageClips();
        }
        mage.SetActive(true);
        foreach (var mesh in original) mesh.enabled = false;
    }

    void SetUpMageClips()
    {
        var clips = Resources.LoadAll<AnimationClip>(MageAsset);
        foreach (var clip in clips)
        {
            if (!clip.legacy) continue;
            foreach (string name in new[] { "Idle", "Running_Strafe_Left", "Running_Strafe_Right", "Spellcast_Shoot" })
            {
                if (!clip.name.EndsWith(name, System.StringComparison.OrdinalIgnoreCase)) continue;
                if (mageAnimation == null)
                {
                    mageAnimation = mage.GetComponent<Animation>();
                    if (mageAnimation == null) mageAnimation = mage.AddComponent<Animation>();
                    mageAnimation.playAutomatically = false;
                }
                if (mageAnimation.GetClip(name) == null) mageAnimation.AddClip(clip, name);
                mageAnimation[name].wrapMode = name == "Spellcast_Shoot" ? WrapMode.Once : WrapMode.Loop;
                break;
            }
        }
    }

    void AnimateMage(string clip, bool rewind = false)
    {
        if (mageAnimation == null || mageAnimation.GetClip(clip) == null || (mageClip == clip && !rewind)) return;
        mageClip = clip;
        if (rewind) mageAnimation[clip].time = 0f;
        mageAnimation.CrossFade(clip, .08f);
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
    }
}

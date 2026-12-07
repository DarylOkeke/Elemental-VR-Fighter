using UnityEngine;

/// <summary>
/// A bait target spawned by <see cref="ComboLureSpawner"/>. It is a ComboTarget (so the trainer can select it with the
/// arrow keys) whose hit is forwarded to the spawner. Pulsing outline, clear "LURE: ..." label, fades in and out.
/// </summary>
public class ComboLure : ComboTarget
{
    public LureType Type { get; private set; }
    /// <summary>The element colour a Mirror lure currently shows.</summary>
    public ElementType Shown { get; private set; }
    public float TimeLeft { get { return Mathf.Max(0f, endTime - Time.time); } }
    /// <summary>False once the lure has been hit or has started to fade out.</summary>
    public bool IsHittable { get { return !ending; } }

    private ComboLureSpawner spawner;
    private Color bodyColor, outlineColor;
    private float spawnTime, endTime, fadeInSeconds = 0.3f;
    private bool ending;
    private float endingStart, endingSeconds = 0.5f;
    private LineRenderer outline;
    private TextMesh bonusMesh;
    private Camera cam;

    public static Color ElementColor(ElementType e)
    {
        switch (e)
        {
            case ElementType.Fire: return new Color(1f, 0.45f, 0.2f);
            case ElementType.Water: return new Color(0.3f, 0.6f, 1f);
            case ElementType.Earth: return new Color(0.55f, 0.8f, 0.3f);
            default: return new Color(0.8f, 0.9f, 1f);
        }
    }

    public void Begin(ComboLureSpawner owner, LureType type, float lifetime, Color body, Color outlineCol, ElementType shown)
    {
        spawner = owner; Type = type; Shown = shown;
        bodyColor = body; outlineColor = outlineCol;
        spawnTime = Time.time; endTime = spawnTime + lifetime;
        tintRenderer = GetComponent<Renderer>();
        Configure(100 + (int)type, "LURE: " + ComboLureSpawner.DisplayName(type), body);
        BuildOutline();
        if (type == LureType.GreedyOrb) BuildBonus();
        UpdateLabelText();
    }

    public void SetShown(ElementType e)
    {
        if (e == Shown) return;
        Shown = e;
        baseColor = ElementColor(e);
        bodyColor = baseColor;
        UpdateLabelText();
    }

    public void BeginFade(float seconds)
    {
        if (ending) return;
        ending = true; endingStart = Time.time; endingSeconds = Mathf.Max(0.05f, seconds);
        Deselect();
    }

    public override void TakeDamage(float amount, ElementType element, GameObject attacker)
    {
        Flash();
        if (ending || spawner == null) return;
        spawner.HandleLureHit(this, element, amount);
    }

    protected override void UpdateLabelText()
    {
        if (labelMesh == null) return;
        string name = "LURE: " + ComboLureSpawner.DisplayName(Type);
        if (Type == LureType.Mirror) name += " (" + Shown + ")";
        labelMesh.text = IsSelected ? "> " + name + " <\nHITS GO HERE" : name;
        labelMesh.characterSize = IsSelected ? 0.08f : 0.06f;
    }

    private void BuildOutline()
    {
        var go = new GameObject("LureOutline");
        go.transform.SetParent(transform, false);
        outline = go.AddComponent<LineRenderer>();
        outline.useWorldSpace = false;
        outline.loop = true;
        outline.positionCount = 48;
        for (int i = 0; i < 48; i++)
        {
            float a = i * Mathf.PI * 2f / 48f;
            outline.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.78f);
        }
        outline.material = new Material(Shader.Find("Sprites/Default"));
        outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        outline.widthMultiplier = 0.08f;
    }

    private void BuildBonus()
    {
        var go = new GameObject("Bonus");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.6f);
        bonusMesh = go.AddComponent<TextMesh>();
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        bonusMesh.font = f;
        go.GetComponent<MeshRenderer>().sharedMaterial = f.material;
        bonusMesh.anchor = TextAnchor.MiddleCenter;
        bonusMesh.alignment = TextAlignment.Center;
        bonusMesh.fontStyle = FontStyle.Bold;
        bonusMesh.fontSize = 64;
        bonusMesh.characterSize = 0.07f;
        bonusMesh.text = "+500";
    }

    // Runs after ComboTarget.Update, so the pulse and fade are applied on top of the base tint.
    private void LateUpdate()
    {
        float t = Time.time - spawnTime;
        float alpha = Mathf.Clamp01(t / fadeInSeconds);
        if (ending)
        {
            alpha *= 1f - Mathf.Clamp01((Time.time - endingStart) / endingSeconds);
            if (Time.time - endingStart >= endingSeconds) { Destroy(gameObject); return; }
        }
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f);
        float blink = TimeLeft < 1.5f && !ending ? (Mathf.Sin(Time.time * 18f) > 0f ? 1f : 0.55f) : 1f; // about to expire

        if (tintRenderer != null)
        {
            Material m = tintRenderer.sharedMaterial;
            Color c = m.color;
            float glow = 0.85f + 0.35f * pulse;
            m.color = new Color(Mathf.Min(1f, c.r * glow), Mathf.Min(1f, c.g * glow), Mathf.Min(1f, c.b * glow), alpha * blink);
        }
        if (outline != null)
        {
            if (cam == null) cam = Camera.main;
            if (cam != null) outline.transform.rotation = Quaternion.LookRotation(cam.transform.position - outline.transform.position);
            outline.transform.localScale = Vector3.one * (1f + 0.12f * pulse);
            outline.widthMultiplier = 0.06f + 0.06f * pulse;
            Color o = outlineColor; o.a = alpha * (0.6f + 0.4f * pulse);
            outline.startColor = outline.endColor = o;
        }
        if (labelMesh != null) { Color l = IsSelected ? Color.yellow : Color.white; l.a = alpha; labelMesh.color = l; }
        if (bonusMesh != null)
        {
            if (cam != null) bonusMesh.transform.rotation = Quaternion.LookRotation(bonusMesh.transform.position - cam.transform.position);
            bonusMesh.color = new Color(1f, 0.95f, 0.3f, alpha);
        }
    }
}

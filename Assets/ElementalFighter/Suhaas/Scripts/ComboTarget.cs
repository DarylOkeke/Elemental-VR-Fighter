using UnityEngine;

/// <summary>A numbered target for combo sequences. Takes no damage; it only flashes and can be highlighted.</summary>
public class ComboTarget : MonoBehaviour, IDamageable
{
    public int index;
    public string label;
    public Renderer tintRenderer;
    public Color baseColor = new Color(0.3f, 0.6f, 1f);
    [SerializeField] private float flashDuration = 0.15f;
    [SerializeField] private float selectedScale = 1.3f;

    public bool IsSelected { get; private set; }

    protected TextMesh labelMesh;
    private Vector3 baseScale = Vector3.one;
    private float flashEnd = -1f;
    private Material mat;
    private Camera cam;
    private LineRenderer ring;

    /// <summary>Call after the transform scale is final. A null color keeps the renderer's current color.</summary>
    public void Configure(int idx, string text, Color? color)
    {
        index = idx;
        label = text;
        baseScale = transform.localScale;
        if (tintRenderer == null) tintRenderer = GetComponentInChildren<Renderer>();
        if (tintRenderer != null) mat = tintRenderer.material;
        if (color.HasValue) baseColor = color.Value;
        else if (mat != null) baseColor = mat.color;
        BuildLabel();
        ApplyVisual();
    }

    private void BuildLabel()
    {
        if (labelMesh == null)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            labelMesh = go.AddComponent<TextMesh>();
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelMesh.font = f;
            go.GetComponent<MeshRenderer>().sharedMaterial = f.material;
            labelMesh.anchor = TextAnchor.LowerCenter;
            labelMesh.alignment = TextAlignment.Center;
            labelMesh.characterSize = 0.06f;
            labelMesh.fontSize = 48;
        }
        UpdateLabelText();
    }

    protected virtual void UpdateLabelText()
    {
        if (labelMesh == null) return;
        labelMesh.text = IsSelected ? "> " + (index + 1) + ": " + label + " <\nHITS GO HERE" : (index + 1) + ": " + label;
        labelMesh.color = IsSelected ? Color.yellow : Color.white;
        labelMesh.characterSize = IsSelected ? 0.08f : 0.06f;
    }

    public void Select() { IsSelected = true; UpdateLabelText(); SetRing(true); ApplyVisual(); }
    public void Deselect() { IsSelected = false; UpdateLabelText(); SetRing(false); ApplyVisual(); }

    // A yellow ring that always faces the camera, so the hit destination reads at a glance.
    private void SetRing(bool on)
    {
        if (on && ring == null)
        {
            var go = new GameObject("SelectionRing");
            go.transform.SetParent(transform, false);
            ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = 40;
            for (int i = 0; i < 40; i++)
            {
                float a = i * Mathf.PI * 2f / 40f;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.85f);
            }
            ring.widthMultiplier = 0.05f; // local units; the target is scaled 0.4
            ring.material = new Material(Shader.Find("Sprites/Default"));
            ring.startColor = ring.endColor = Color.yellow;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        if (ring != null) ring.gameObject.SetActive(on);
    }

    public virtual void TakeDamage(float amount, ElementType element, GameObject attacker) { Flash(); }

    public void Flash() { flashEnd = Time.time + flashDuration; }

    private void Update()
    {
        ApplyVisual();
        if (labelMesh != null)
        {
            if (cam == null) cam = Camera.main;
            if (cam != null)
            {
                // Billboard: TextMesh is readable when its forward points away from the viewer.
                Vector3 dir = labelMesh.transform.position - cam.transform.position;
                if (dir.sqrMagnitude > 0.0001f) labelMesh.transform.rotation = Quaternion.LookRotation(dir);
            }
        }
    }

    private void ApplyVisual()
    {
        float pulse = IsSelected ? 0.5f + 0.5f * Mathf.Sin(Time.time * 6f) : 0f;
        transform.localScale = baseScale * (IsSelected ? selectedScale * (1f + 0.06f * pulse) : 1f);
        if (ring != null && ring.gameObject.activeSelf && cam != null)
            ring.transform.rotation = Quaternion.LookRotation(cam.transform.position - ring.transform.position);
        if (mat == null) return;
        Color c = baseColor;
        if (IsSelected) c = Color.Lerp(baseColor, Color.yellow, 0.45f + 0.25f * pulse);
        if (Time.time < flashEnd) c = Color.yellow;
        mat.color = c;
    }

    private void OnDestroy() { if (mat != null) Destroy(mat); }
}

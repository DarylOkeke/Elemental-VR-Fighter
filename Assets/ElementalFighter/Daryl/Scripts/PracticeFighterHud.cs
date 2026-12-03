using UnityEngine;
using UnityEngine.UI;

public sealed class PracticeFighterHud
{
    static readonly Color Ink = new Color(.035f, .055f, .09f, .96f);
    static readonly Color Rail = new Color(.15f, .19f, .26f);
    static readonly Color White = new Color(.95f, .97f, 1f);
    static readonly Color Muted = new Color(.68f, .77f, .87f);
    static readonly Color Mint = new Color(.31f, .94f, .74f);
    static readonly Color Gold = new Color(1f, .72f, .32f);
    static readonly Color Blue = new Color(.37f, .73f, 1f);
    static readonly Color Violet = new Color(.76f, .61f, 1f);
    static readonly Color Damage = new Color(1f, .40f, .36f);

    readonly GameObject root;
    readonly Texture2D plate;
    readonly Font font;
    readonly Bar hp;
    readonly Bar stamina;
    readonly Bar ward;
    readonly RawImage[] focusPips = new RawImage[PracticeTrialStats.DodgeGoal];
    readonly RawImage[] kitPips = new RawImage[PracticeTrialStats.MaxKits];
    readonly Text life;
    readonly Text dash;
    readonly Text wardValue;
    readonly Text delta;
    readonly Text mode;
    readonly Text tip;
    readonly Text detail;
    readonly RawImage helpShell;

    public PracticeFighterHud(Camera view)
    {
        root = new GameObject("Fighter HUD", typeof(RectTransform), typeof(Canvas));
        var rect = (RectTransform)root.transform;
        rect.SetParent(view.transform, false);
        rect.localPosition = new Vector3(0f, .46f, 1.7f);
        rect.localScale = Vector3.one * .0013f;
        rect.sizeDelta = new Vector2(520f, 142f);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = view;
        canvas.sortingOrder = 7;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        plate = CreatePlate();

        Plate("Header shell", -240, 20, 480, 48, Ink);
        Plate("Header seam", -162, 62, 389, 2, Mint);
        Plate("Emblem backing", -239, 18, 73, 52, Blue);
        Plate("Emblem face", -236, 20, 67, 48, Ink);
        // two inset diamonds form the player badge
        Plate("Badge border", -215, 31, 21, 21, Mint).rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
        Plate("Badge face", -212, 34, 15, 15, Ink).rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
        Label("Player label", "PLAYER", -233, 17, 63, 17, 12, Muted, TextAnchor.MiddleCenter);

        Label("Health label", "HP", -154, 43, 30, 21, 15, Mint);
        life = Label("Current health", "", -122, 42, 165, 23, 22, White);
        delta = Label("Health change", "", 56, 43, 170, 20, 17, Mint, TextAnchor.MiddleRight);
        hp = new Bar(this, "Health", -155, 25, 381, 14, Mint, true);

        Plate("Secondary shell", -222, -27, 445, 44, Ink);
        Label("Stamina name", "STAMINA", -210, -5, 81, 16, 13, Gold);
        dash = Label("Dash state", "", -148, -5, 60, 16, 13, White, TextAnchor.MiddleRight);
        stamina = new Bar(this, "Stamina", -210, -16, 122, 9, Gold);
        Label("Ward name", "WARD", -74, -5, 55, 16, 13, Blue);
        wardValue = Label("Ward amount", "", -30, -5, 29, 16, 13, White, TextAnchor.MiddleRight);
        ward = new Bar(this, "Ward", -74, -16, 73, 9, Blue);
        Label("Focus name", "FOCUS", 14, -5, 87, 16, 13, Violet);
        for (int i = 0; i < focusPips.Length; i++)
            focusPips[i] = Plate("Focus pip", 14 + 18 * i, -16, 14, 9, Rail);
        Label("Repair name", "REPAIR KITS", 101, -5, 113, 16, 13, Mint);
        for (int i = 0; i < kitPips.Length; i++)
            kitPips[i] = Plate("Kit pip", 101 + 29 * i, -16, 24, 9, Rail);

        helpShell = Plate("Help shell", -222, -68, 445, 39, Ink);
        mode = Label("Mode", "", -213, -47, 426, 18, 16, White, TextAnchor.MiddleCenter);
        tip = Label("Tip", "", -211, -65, 422, 18, 16, Muted, TextAnchor.MiddleCenter);
        detail = Label("Record detail", "", -211, -83, 422, 18, 16, Muted, TextAnchor.MiddleCenter);
        root.SetActive(false);
    }

    public void SetVisible(bool visible)
    {
        if (root.activeSelf != visible) root.SetActive(visible);
    }

    public void Refresh(Health health, PracticeTrialStats trial, float trail, string dashText,
        string modeText, string helpText, string detailText, string deltaText, bool takingDamage, bool lowTime)
    {
        float max = Mathf.Max(1f, health.MaxHealth);
        hp.Set(health.CurrentHealth / max, trail / max);
        life.text = $"{health.CurrentHealth:0} / {health.MaxHealth:0}";
        life.color = takingDamage ? Damage : White;
        delta.text = deltaText;
        delta.color = takingDamage ? Damage : Mint;
        dash.text = dashText;
        stamina.Set(trial.Stamina / PracticeTrialStats.MaxStamina);
        ward.Set(trial.Ward / PracticeTrialStats.MaxWard);
        wardValue.text = trial.Ward.ToString("0");
        for (int i = 0; i < focusPips.Length; i++)
            focusPips[i].color = i < trial.Focus ? Violet : Rail;
        for (int i = 0; i < kitPips.Length; i++)
            kitPips[i].color = i < trial.RepairKits ? Mint : Rail;
        bool hasMode = !string.IsNullOrEmpty(modeText);
        bool hasTip = !string.IsNullOrEmpty(helpText);
        bool hasDetail = !string.IsNullOrEmpty(detailText);
        int lines = (hasMode ? 1 : 0) + (hasTip ? 1 : 0) + (hasDetail ? 1 : 0);
        helpShell.enabled = lines > 0;
        float height = 3f + 18f * lines;
        helpShell.rectTransform.sizeDelta = new Vector2(445f, height);
        helpShell.rectTransform.anchoredPosition = new Vector2(-222f, -29f - height);
        mode.text = modeText;
        mode.color = lowTime ? Gold : White;
        tip.text = helpText;
        tip.rectTransform.anchoredPosition = new Vector2(-211f, hasMode ? -65f : -47f);
        detail.text = detailText;
    }

    public void Dispose()
    {
        Object.Destroy(root);
        Object.Destroy(plate);
    }

    sealed class Bar
    {
        readonly RawImage fill;
        readonly RawImage trail;
        readonly float width;

        public Bar(PracticeFighterHud hud, string title, float x, float y, float w, float h, Color color, bool hasTrail = false)
        {
            width = w;
            hud.Plate(title + " rail", x, y, w, h, Rail);
            if (hasTrail) trail = hud.Plate(title + " trail", x, y, w, h, Gold);
            fill = hud.Plate(title + " fill", x, y, w, h, color);
        }

        public void Set(float value, float previous = 0f)
        {
            Resize(fill, value);
            if (trail != null) Resize(trail, previous);
        }

        void Resize(RawImage graphic, float fraction)
        {
            graphic.enabled = fraction > .001f;
            Vector2 size = graphic.rectTransform.sizeDelta;
            size.x = width * Mathf.Clamp01(fraction);
            graphic.rectTransform.sizeDelta = size;
        }
    }

    RawImage Plate(string title, float x, float y, float w, float h, Color color)
    {
        var image = new GameObject(title, typeof(RectTransform)).AddComponent<RawImage>();
        Place(image.rectTransform, x, y, w, h);
        image.texture = plate;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    Text Label(string title, string value, float x, float y, float w, float h, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var label = new GameObject(title, typeof(RectTransform)).AddComponent<Text>();
        Place(label.rectTransform, x, y, w, h);
        label.font = font;
        label.fontStyle = FontStyle.Bold;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.horizontalOverflow = (title == "Tip" || title == "Record detail") ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        label.verticalOverflow = (title == "Tip" || title == "Record detail") ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.text = value;
        return label;
    }

    void Place(RectTransform rect, float x, float y, float w, float h)
    {
        rect.SetParent(root.transform, false);
        rect.pivot = Vector2.zero;
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
    }

    static Texture2D CreatePlate()
    {
        const int w = 128;
        const int h = 32;
        var result = new Texture2D(w, h, TextureFormat.RGBA32, false);
        result.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            bool inside = x >= (h - 1 - y) * .14f && x <= w - 1 - y * .26f;
            pixels[y * w + x] = new Color32(255, 255, 255, inside ? (byte)255 : (byte)0);
        }
        result.SetPixels32(pixels);
        result.Apply(false, true);
        return result;
    }
}

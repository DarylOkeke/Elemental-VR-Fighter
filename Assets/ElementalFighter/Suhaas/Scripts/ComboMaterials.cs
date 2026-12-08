using UnityEngine;

/// <summary>Builds explicit URP-safe materials for runtime-created objects (CreatePrimitive's default Standard material is magenta under URP on Quest).</summary>
public static class ComboMaterials
{
    public const string UrpUnlit = "Universal Render Pipeline/Unlit";
    public const string SpritesDefault = "Sprites/Default";

    /// <summary>URP Unlit material with the colour set; falls back to Sprites/Default, and logs an error if neither shader exists.</summary>
    public static Material Unlit(Color color)
    {
        Shader sh = Shader.Find(UrpUnlit);
        if (sh == null) sh = Shader.Find(SpritesDefault);
        if (sh == null)
        {
            Debug.LogError("ComboMaterials: shaders '" + UrpUnlit + "' and '" + SpritesDefault + "' were not found (not included in the build?).");
            return new Material(Shader.Find("Hidden/InternalErrorShader")) { color = color };
        }
        var m = new Material(sh);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        return m;
    }

    /// <summary>Sprites/Default (honours LineRenderer vertex colours, alpha-blended); falls back to URP Unlit, logs an error if neither exists.</summary>
    public static Material Sprite(Color color)
    {
        Shader sh = Shader.Find(SpritesDefault);
        if (sh == null) return Unlit(color);
        return new Material(sh) { color = color };
    }

    /// <summary>Same as Unlit but alpha-blended (no depth write).</summary>
    public static Material UnlitTransparent(Color color)
    {
        Material m = Unlit(color);
        if (m.shader.name != UrpUnlit) return m;
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }
}

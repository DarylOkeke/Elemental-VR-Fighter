using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Remote copies of spells are prefab clones with every script stripped, so effects that a
/// bending script builds in code (like the fireball's flight smoke) never exist on them.
/// This rebuilds those effects on the clone. Mirrors FireOrbMove.SetupFlightSmokeAndFlames.
/// </summary>
public static class SpellFxRemote
{
    const float FullOrbScale = 0.22f;
    static Material fireMat, smokeMat;

    public static void AttachProjectile(GameObject inst, ElementType element)
    {
        if (inst == null) return;
        if (element == ElementType.Fire) AttachFire(inst.transform);
    }

    static void AttachFire(Transform root)
    {
        if (root.Find("VFX_FlightRollingSmoke") != null) return;

        // 1) rolling smoke behind the comet
        GameObject smokeObj = new GameObject("VFX_FlightRollingSmoke");
        smokeObj.transform.SetParent(root, false);
        smokeObj.transform.localPosition = new Vector3(0f, 0f, -0.45f);
        ParticleSystem smoke = smokeObj.AddComponent<ParticleSystem>();
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m = smoke.main;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.scalingMode = ParticleSystemScalingMode.Local;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
        m.startSize = new ParticleSystem.MinMaxCurve(FullOrbScale * 1.15f, FullOrbScale * 1.65f);
        m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m.gravityModifier = -0.18f;
        m.playOnAwake = true;
        m.loop = true;
        var e = smoke.emission; e.rateOverTime = 0f; e.rateOverDistance = 14f;
        var sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = FullOrbScale * 0.32f;
        var sz = smoke.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.85f));
        var col = smoke.colorOverLifetime; col.enabled = true; col.color = SmokeGradient(0.58f);
        smokeObj.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
        smokeObj.GetComponent<ParticleSystemRenderer>().sharedMaterial = SmokeMat();

        // 2) flame licks
        GameObject flameObj = new GameObject("VFX_FlightFlameLicks");
        flameObj.transform.SetParent(root, false);
        ParticleSystem fl = flameObj.AddComponent<ParticleSystem>();
        fl.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var fm = fl.main;
        fm.simulationSpace = ParticleSystemSimulationSpace.World;
        fm.scalingMode = ParticleSystemScalingMode.Local;
        fm.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        fm.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.15f);
        fm.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.125f);
        fm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        fm.gravityModifier = -0.25f;
        fm.playOnAwake = true;
        fm.loop = true;
        var fe = fl.emission; fe.rateOverTime = 0f; fe.rateOverDistance = 18f;
        var fs = fl.shape; fs.shapeType = ParticleSystemShapeType.Sphere; fs.radius = FullOrbScale * 0.38f;
        var fn = fl.noise; fn.enabled = true; fn.strength = 0.45f; fn.frequency = 3.2f;
        var fz = fl.sizeOverLifetime; fz.enabled = true;
        fz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.05f));
        var fc = fl.colorOverLifetime; fc.enabled = true; fc.color = FireGradient(0.95f);
        flameObj.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Billboard;
        flameObj.GetComponent<ParticleSystemRenderer>().sharedMaterial = FireMat();

        smoke.Play(true);
        fl.Play(true);
    }


    // ------------------------------------------------------------------ walls

    /// <summary>Visual for a remote wall. Fire/Water/Air are the stretched sphere, Earth is the jagged block wall.</summary>
    public class WallView
    {
        public Renderer[] renderers;
        public Material mat;      // instance shared by all renderers
        public Material hardSrc;  // material to swap to when hardened (may be null)
        public bool earth;

        public void SetHard(bool hard)
        {
            if (earth)
            {
                if (mat != null && mat.HasProperty("_HardenProgress")) mat.SetFloat("_HardenProgress", hard ? 1f : 0f);
                return;
            }
            if (hard && hardSrc != null)
            {
                Material h = new Material(hardSrc);
                for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) renderers[i].sharedMaterial = h;
                mat = h;
            }
            else if (mat != null)
            {
                if (mat.HasProperty("_FreezeProgress")) mat.SetFloat("_FreezeProgress", hard ? 1f : 0f);
                if (mat.HasProperty("_CloudProgress")) mat.SetFloat("_CloudProgress", hard ? 1f : 0f);
            }
        }
    }

    static readonly Dictionary<string, Material> benderMats = new Dictionary<string, Material>();
    static Mesh sphereMesh;

    /// <summary>Reads a Material field off the local player's own bender (same prefab, same inspector materials).</summary>
    static Material BenderMat(string typeName, string keyword, params string[] exact)
    {
        string ck = typeName + "/" + keyword;
        Material cached;
        if (benderMats.TryGetValue(ck, out cached) && cached != null) return cached;

        Material found = null;
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != typeName) continue;
            FieldInfo[] fields = mb.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int e = 0; e < exact.Length && found == null; e++)
                foreach (FieldInfo f in fields)
                    if (f.FieldType == typeof(Material) && f.Name == exact[e]) { found = f.GetValue(mb) as Material; if (found != null) break; }
            if (found == null)
                foreach (FieldInfo f in fields)
                    if (f.FieldType == typeof(Material) && f.Name.ToLowerInvariant().Contains(keyword)) { found = f.GetValue(mb) as Material; if (found != null) break; }
            if (found != null) break;
        }
        if (found != null) benderMats[ck] = found;
        return found;
    }

    static Material Transparent(Color c)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");
        Material m = new Material(s);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.color = c;
        return m;
    }

    static float Hash01(int seed)
    {
        uint x = (uint)(seed * 747796405 + 2891336453);
        x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737;
        x = (x >> 22) ^ x;
        return (x & 0x00FFFFFFu) / 16777216f;
    }

    public static WallView BuildWall(Transform visual, ElementType element)
    {
        WallView w = new WallView();
        switch (element)
        {
            case ElementType.Earth:
                {
                    Material src = BenderMat("EarthHandBender", "rock", "earthRockMaterial", "rockMaterial");
                    if (src == null) { Shader s = Shader.Find("Gio/EarthRock"); if (s != null) src = new Material(s); }
                    w.mat = src != null ? new Material(src) : Transparent(new Color(0.36f, 0.32f, 0.27f, 1f));
                    if (w.mat.HasProperty("_HardenProgress")) w.mat.SetFloat("_HardenProgress", 0f);
                    w.earth = true;
                    Mesh rock = EarthOrbMove.GetJaggedRockMesh();
                    // same layout as EarthWallShield.BuildSporadicWall (wallWidth 2.65, thickness 0.56, arc 0.36, 9x4)
                    const int cols = 9, rows = 4;
                    float wallThickness = 0.56f, wallArcDepth = 0.36f;
                    float bw = 1f / cols, bh = 1f / rows;
                    var rends = new List<Renderer>();
                    int idx = 0;
                    for (int r = 0; r < rows; r++)
                    {
                        float rowNorm = ((float)r / (rows - 1)) - 0.5f;
                        float stagger = (r % 2 == 1) ? bw * 0.42f : 0f;
                        for (int c = 0; c < cols; c++)
                        {
                            idx++;
                            float colNorm = ((float)c / (cols - 1)) * 2f - 1f;
                            float jx = (Hash01(idx * 13 + 1) - 0.5f) * bw * 0.55f;
                            float jy = (Hash01(idx * 17 + 2) - 0.5f) * bh * 0.45f;
                            float arcZ = ((1f - colNorm * colNorm) * (wallArcDepth / Mathf.Max(0.1f, wallThickness))) + ((Hash01(idx * 23 + 3) - 0.5f) * 0.55f);
                            float sw = bw * Mathf.Lerp(0.82f, 1.55f, Hash01(idx * 29 + 4));
                            float sh = bh * Mathf.Lerp(0.85f, 1.50f, Hash01(idx * 31 + 5));
                            float sd = Mathf.Lerp(0.75f, 1.45f, Hash01(idx * 37 + 6));
                            float px = Mathf.Clamp(colNorm * 0.44f + stagger + jx, -0.49f, 0.49f);
                            float py = Mathf.Clamp(rowNorm * (1f - bh * 0.65f) + jy, -0.48f, 0.48f);

                            GameObject b = new GameObject("RemoteRock_" + r + "_" + c);
                            b.transform.SetParent(visual, false);
                            b.transform.localPosition = new Vector3(px, py, arcZ);
                            b.transform.localScale = new Vector3(sw, sh, sd);
                            b.AddComponent<MeshFilter>().sharedMesh = rock;
                            MeshRenderer mr = b.AddComponent<MeshRenderer>();
                            mr.sharedMaterial = w.mat;
                            rends.Add(mr);
                        }
                    }
                    w.renderers = rends.ToArray();
                    return w;
                }

            default:
                {
                    string type, main, hard, kw, hkw; Color fb;
                    if (element == ElementType.Fire) { type = "FireHandBender"; main = "fireWallMaterial"; hard = "moltenLavaMaterial"; kw = "wall"; hkw = "molten"; fb = new Color(1f, 0.36f, 0.05f, 0.42f); }
                    else if (element == ElementType.Water) { type = "WaterHandBender"; main = "waterShieldMaterial"; hard = "iceShieldMaterial"; kw = "shield"; hkw = "ice"; fb = new Color(0.3f, 0.6f, 1f, 0.45f); }
                    else { type = "AirHandBender"; main = "airShieldMaterial"; hard = "cloudShieldMaterial"; kw = "shield"; hkw = "cloud"; fb = new Color(0.85f, 0.95f, 1f, 0.4f); }

                    Material src = BenderMat(type, kw, main);
                    if (src == null && element == ElementType.Fire) { Shader s = Shader.Find("Gio/FireGlassShield"); if (s != null) src = new Material(s); }
                    w.mat = src != null ? new Material(src) : Transparent(fb);
                    if (w.mat.HasProperty("_DissolveProgress")) w.mat.SetFloat("_DissolveProgress", 0f);
                    if (w.mat.HasProperty("_PulseGlow")) w.mat.SetFloat("_PulseGlow", 0f);
                    if (w.mat.HasProperty("_FreezeProgress")) w.mat.SetFloat("_FreezeProgress", 0f);
                    if (w.mat.HasProperty("_CloudProgress")) w.mat.SetFloat("_CloudProgress", 0f);
                    w.hardSrc = BenderMat(type, hkw, hard);

                    if (sphereMesh == null)
                    {
                        GameObject t = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        sphereMesh = t.GetComponent<MeshFilter>().sharedMesh;
                        Object.Destroy(t);
                    }
                    visual.gameObject.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
                    MeshRenderer mr = visual.gameObject.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.sharedMaterial = w.mat;
                    w.renderers = new Renderer[] { mr };
                    return w;
                }
        }
    }

    static Material Make(float intensity)
    {
        Shader s = Shader.Find("Gio/FireParticleVFX");
        Material mat;
        if (s != null)
        {
            mat = new Material(s);
            if (mat.HasProperty("_IsTrail")) mat.SetFloat("_IsTrail", 0f);
            if (mat.HasProperty("_Intensity")) mat.SetFloat("_Intensity", intensity);
        }
        else
        {
            s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            mat = new Material(s);
        }
        return mat;
    }
    static Material FireMat() { if (fireMat == null) fireMat = Make(1.45f); return fireMat; }
    static Material SmokeMat() { if (smokeMat == null) smokeMat = Make(1.0f); return smokeMat; }

    static Gradient FireGradient(float a)
    {
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.96f, 0.68f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.05f), 0.45f), new GradientColorKey(new Color(0.65f, 0.06f, 0.01f), 1f) },
            new[] { new GradientAlphaKey(a, 0f), new GradientAlphaKey(a * 0.8f, 0.55f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    static Gradient SmokeGradient(float a)
    {
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.95f, 0.36f, 0.04f), 0f), new GradientColorKey(new Color(0.24f, 0.17f, 0.15f), 0.35f), new GradientColorKey(new Color(0.11f, 0.11f, 0.12f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(a, 0.18f), new GradientAlphaKey(a * 0.5f, 0.65f), new GradientAlphaKey(0f, 1f) });
        return g;
    }
}
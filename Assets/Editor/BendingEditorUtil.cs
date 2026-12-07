// Editor-only helpers for the Bending setup tools. Put the whole Editor folder under Assets/ (any folder named "Editor").
// Everything that touches your own scripts / Photon / XRI is looked up by NAME at runtime (reflection), so this file
// compiles no matter how your assembly definitions are arranged.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class BendingEditorUtil
{
    public static readonly List<string> Warnings = new List<string>();
    static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();

    // ---------------------------------------------------------------- types / components
    public static Type FindType(string name)
    {
        if (typeCache.TryGetValue(name, out var cached)) return cached;
        Type exact = null, byName = null;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            catch { continue; }
            foreach (var t in types)
            {
                if (t.FullName == name) { exact = t; break; }
                if (byName == null && !name.Contains(".") && t.Name == name) byName = t;
            }
            if (exact != null) break;
        }
        var found = exact ?? byName;
        typeCache[name] = found;
        return found;
    }

    public static void Warn(string message)
    {
        if (!Warnings.Contains(message)) Warnings.Add(message);
        Debug.LogWarning("[Bending setup] " + message);
    }

    public static Component Add(GameObject go, string typeName)
    {
        var t = FindType(typeName);
        if (t == null) { Warn($"Type '{typeName}' was not found, so it was skipped on '{go.name}'. Is the package/script imported and compiling?"); return null; }
        var existing = go.GetComponent(t);
        return existing != null ? existing : go.AddComponent(t);
    }

    // ---------------------------------------------------------------- serialized field helpers
    static bool SetProp(Component c, string field, Action<SerializedProperty> set, bool warn = true)
    {
        if (c == null) return false;
        var so = new SerializedObject(c);
        var p = so.FindProperty(field);
        if (p == null) { if (warn) Warn($"Field '{field}' not found on {c.GetType().Name}."); return false; }
        set(p);
        so.ApplyModifiedPropertiesWithoutUndo();
        return true;
    }

    public static bool SetRef(Component c, string field, UnityEngine.Object value) { return SetProp(c, field, p => p.objectReferenceValue = value); }
    public static bool SetBool(Component c, string field, bool value) { return SetProp(c, field, p => p.boolValue = value); }
    public static bool SetInt(Component c, string field, int value) { return SetProp(c, field, p => p.intValue = value); }
    public static bool SetFloat(Component c, string field, float value) { return SetProp(c, field, p => p.floatValue = value); }
    public static bool SetString(Component c, string field, string value) { return SetProp(c, field, p => p.stringValue = value); }

    public static void SetRefArray(Component c, string field, IList<UnityEngine.Object> values)
    {
        SetProp(c, field, p =>
        {
            p.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        });
    }

    static void SetProperty(object o, string name, object value)
    {
        var pi = o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (pi == null || !pi.CanWrite) { Warn($"Could not set '{name}' on {o.GetType().Name}. Please set it by hand."); return; }
        try { pi.SetValue(o, value); }
        catch (Exception e) { Warn($"Could not set '{name}' on {o.GetType().Name}: {e.Message}"); }
        if (o is UnityEngine.Object u) EditorUtility.SetDirty(u);
    }

    /// Try the serialized field first, fall back to a public property.
    public static void SetBoolOrProp(Component c, string field, string prop, bool value)
    {
        if (c == null) return;
        if (!SetProp(c, field, p => p.boolValue = value, false)) SetProperty(c, prop, value);
    }

    public static void SetRefOrProp(Component c, string field, string prop, UnityEngine.Object value)
    {
        if (c == null) return;
        if (!SetProp(c, field, p => p.objectReferenceValue = value, false)) SetProperty(c, prop, value);
    }

    /// PhotonView.ObservedComponents (what gets synchronised).
    public static void SetObserved(Component photonView, params Component[] comps)
    {
        if (photonView == null) return;
        var f = photonView.GetType().GetField("ObservedComponents", BindingFlags.Public | BindingFlags.Instance);
        if (f == null) { Warn("PhotonView.ObservedComponents not found. Add the observed components by hand."); return; }
        f.SetValue(photonView, comps.Where(x => x != null).ToList());
        EditorUtility.SetDirty(photonView);
    }

    // ---------------------------------------------------------------- assets
    public static void EnsureFolder(string path)
    {
        path = path.Replace('\\', '/');
        var parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    public static Material MakeMaterial(string name, Color color)
    {
        EnsureFolder("Assets/BendingMultiplayer/Materials");
        string path = $"Assets/BendingMultiplayer/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        EditorUtility.SetDirty(m);
        return m;
    }

    public static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale,
                                  Material mat = null, bool keepCollider = true)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = localScale;
        if (mat != null) g.GetComponent<Renderer>().sharedMaterial = mat;
        if (!keepCollider) { var c = g.GetComponent<Collider>(); if (c) UnityEngine.Object.DestroyImmediate(c); }
        return g;
    }

    public static GameObject SavePrefab(GameObject go, string path)
    {
        EnsureFolder(Path.GetDirectoryName(path));
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        UnityEngine.Object.DestroyImmediate(go);
        return prefab;
    }

    // ---------------------------------------------------------------- UI building
    public static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    public static TextMeshProUGUI MakeText(Transform parent, string name, string text, float fontSize, Vector2 pos, Vector2 size,
                                           TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = fontSize; t.alignment = align; t.color = Color.white; t.raycastTarget = false;
        t.rectTransform.anchoredPosition = pos;
        t.rectTransform.sizeDelta = size;
        return t;
    }

    public static Button MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, float fontSize = 34)
    {
        var go = new GameObject(label + " Button", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.color = new Color(0.2f, 0.45f, 0.85f, 1f);
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        var txt = MakeText(go.transform, "Text", label, fontSize, Vector2.zero, Vector2.zero);
        Stretch(txt.rectTransform, 0, 0, 0, 0);
        return btn;
    }

    public static GameObject MakeWorldCanvas(string name, Vector3 pos, Vector2 size, float scale)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        if (Add(go, "TrackedDeviceGraphicRaycaster") == null) go.AddComponent<GraphicRaycaster>();
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = size;
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * scale;

        var panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(go.transform, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0.05f, 0.06f, 0.1f, 0.92f);
        img.raycastTarget = false;
        Stretch((RectTransform)panel.transform, 0, 0, 0, 0);
        return go;
    }

    public static void FaceOrigin(Transform t)
    {
        Vector3 d = t.position; d.y = 0f;
        t.rotation = Quaternion.LookRotation(d.sqrMagnitude > 0.001f ? d : Vector3.forward);
    }

    public static void Wire(Button button, Component target, string method)
    {
        if (button == null || target == null) return;
        var mi = target.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
        if (mi == null) { Warn($"Method {target.GetType().Name}.{method} not found; wire that button by hand."); return; }
        var action = (UnityAction)Delegate.CreateDelegate(typeof(UnityAction), target, mi);
        UnityEventTools.AddPersistentListener(button.onClick, action);
    }

    public static void Report(string title, string success)
    {
        string msg = success;
        if (Warnings.Count > 0)
            msg += $"\n\n{Warnings.Count} warning(s):\n- " + string.Join("\n- ", Warnings.Take(8)) +
                   (Warnings.Count > 8 ? "\n(see the Console for the rest)" : "");
        EditorUtility.DisplayDialog(title, msg, "OK");
    }
}

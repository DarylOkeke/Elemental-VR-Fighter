using UnityEngine;
using UnityEngine.XR;
using UnityEngine.Rendering;

public sealed class PracticeControllerVisuals : MonoBehaviour
{
    Transform trackingSpace;
    Transform left;
    Transform right;
    Material leftTint;
    Material rightTint;

    public void Initialize(Transform trackingFrame)
    {
        trackingSpace = trackingFrame;
        if (trackingSpace == null) return;
        leftTint = MakeTint(new Color(.32f, .88f, 1f, .72f));
        rightTint = MakeTint(new Color(.79f, .65f, 1f, .72f));
        left = Build("Left ghost controller", leftTint);
        right = Build("Right ghost controller", rightTint);
    }

    void LateUpdate()
    {
        Show(left, XRNode.LeftHand);
        Show(right, XRNode.RightHand);
    }

    static void Show(Transform ghost, XRNode side)
    {
        if (ghost == null) return;
        var device = InputDevices.GetDeviceAtXRNode(side);
        Vector3 position = default;
        Quaternion rotation = default;
        bool visible = device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked &&
            device.TryGetFeatureValue(CommonUsages.devicePosition, out position) &&
            device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        if (visible)
        {
            ghost.localPosition = position;
            ghost.localRotation = rotation;
        }
        if (ghost.gameObject.activeSelf != visible) ghost.gameObject.SetActive(visible);
    }

    Transform Build(string title, Material tint)
    {
        Transform controller = new GameObject(title).transform;
        controller.SetParent(trackingSpace, false);
        Part(controller, PrimitiveType.Capsule, new Vector3(0f, -.021f, -.027f), new Vector3(.037f, .055f, .037f), Quaternion.Euler(-26f, 0f, 0f), tint);
        Part(controller, PrimitiveType.Sphere, new Vector3(0f, .006f, .023f), new Vector3(.063f, .025f, .068f), Quaternion.identity, tint);
        Part(controller, PrimitiveType.Sphere, new Vector3(.012f, .022f, .026f), Vector3.one * .013f, Quaternion.identity, tint);
        controller.gameObject.SetActive(false);
        return controller;
    }

    void Part(Transform controller, PrimitiveType shape, Vector3 position, Vector3 scale, Quaternion rotation, Material tint)
    {
        var part = GameObject.CreatePrimitive(shape);
        part.transform.SetParent(controller, false);
        part.transform.localPosition = position;
        part.transform.localRotation = rotation;
        part.transform.localScale = scale;
        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        part.GetComponent<Renderer>().sharedMaterial = tint;
    }

    static Material MakeTint(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.color = color;
        material.SetFloat("_Surface", 1f);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }

    void OnDestroy()
    {
        if (left != null) Destroy(left.gameObject);
        if (right != null) Destroy(right.gameObject);
        if (leftTint != null) Destroy(leftTint);
        if (rightTint != null) Destroy(rightTint);
    }
}

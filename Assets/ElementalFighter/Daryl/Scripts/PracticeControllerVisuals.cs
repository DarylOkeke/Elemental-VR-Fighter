using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.Rendering;

public sealed class PracticeControllerVisuals : MonoBehaviour
{
    Transform trackingSpace;
    Transform left;
    Transform right;
    Material leftTint;
    Material rightTint;
    AimPose leftAim;
    AimPose rightAim;

    public void Initialize(Transform trackingFrame)
    {
        trackingSpace = trackingFrame;
        if (trackingSpace == null) return;
        leftTint = MakeTint(new Color(.80f, .92f, 1f, .85f));
        rightTint = MakeTint(new Color(.95f, .91f, 1f, .85f));
        var stock = Resources.Load<GameObject>("PracticeControllerStock/UniversalController");
        left = Build("Left controller visual", leftTint, stock, false);
        right = Build("Right controller visual", rightTint, stock, true);
        leftAim = new AimPose("LeftHand");
        rightAim = new AimPose("RightHand");
    }

    void LateUpdate()
    {
        Show(left, XRNode.LeftHand, leftAim);
        Show(right, XRNode.RightHand, rightAim);
    }

    static void Show(Transform visual, XRNode side, AimPose aim)
    {
        if (visual == null || aim == null) return;
        bool tracked = aim.TryRead(InputDevices.GetDeviceAtXRNode(side), out Vector3 position, out Quaternion rotation);
        if (tracked)
        {
            visual.localPosition = position;
            visual.localRotation = rotation;
        }
        if (visual.gameObject.activeSelf != tracked) visual.gameObject.SetActive(tracked);
    }

    Transform Build(string title, Material tint, GameObject stock, bool rightHand)
    {
        Transform controller = new GameObject(title).transform;
        controller.SetParent(trackingSpace, false);
        if (stock != null)
        {
            var model = Instantiate(stock, controller).transform;
            model.name = "XRI Universal Controller";
            // match the stock xri visual mount under the controller aim pose
            model.localPosition = new Vector3(0f, 0f, -.05f);
            model.localRotation = Quaternion.Euler(0f, 180f, 0f);
            model.localScale = rightHand ? new Vector3(-1f, 1f, 1f) : Vector3.one;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var filter = renderer.GetComponent<MeshFilter>();
                int slots = filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : 1;
                var materials = new Material[Mathf.Max(1, slots)];
                for (int i = 0; i < materials.Length; i++) materials[i] = tint;
                renderer.sharedMaterials = materials;
            }
        }
        else
        {
            Part(controller, PrimitiveType.Capsule, new Vector3(0f, -.021f, -.027f), new Vector3(.037f, .055f, .037f), Quaternion.Euler(-26f, 0f, 0f), tint);
            Part(controller, PrimitiveType.Sphere, new Vector3(0f, .006f, .023f), new Vector3(.063f, .025f, .068f), Quaternion.identity, tint);
        }
        controller.gameObject.SetActive(false);
        return controller;
    }

    sealed class AimPose
    {
        readonly InputAction tracked;
        readonly InputAction position;
        readonly InputAction rotation;

        public AimPose(string hand)
        {
            string device = "<XRController>{" + hand + "}/";
            tracked = new InputAction(binding: device + "isTracked");
            position = new InputAction(binding: device + "pointerPosition");
            rotation = new InputAction(binding: device + "pointerRotation");
            tracked.Enable();
            position.Enable();
            rotation.Enable();
        }

        public bool TryRead(UnityEngine.XR.InputDevice device, out Vector3 point, out Quaternion orientation)
        {
            point = default;
            orientation = default;
            bool hasTracking = tracked.IsPressed() ||
                (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool isTracked) && isTracked);
            if (!hasTracking) return false;

            if (position.controls.Count > 0 && rotation.controls.Count > 0)
            {
                orientation = rotation.ReadValue<Quaternion>();
                if (Quaternion.Dot(orientation, orientation) > .5f)
                {
                    point = position.ReadValue<Vector3>();
                    return true;
                }
            }
            return device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out point) &&
                device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out orientation);
        }

        public void Dispose()
        {
            tracked.Dispose();
            position.Dispose();
            rotation.Dispose();
        }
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
        leftAim?.Dispose();
        rightAim?.Dispose();
        if (left != null) Destroy(left.gameObject);
        if (right != null) Destroy(right.gameObject);
        if (leftTint != null) Destroy(leftTint);
        if (rightTint != null) Destroy(rightTint);
    }
}

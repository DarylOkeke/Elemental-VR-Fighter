using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

public sealed class PracticeXriRig : MonoBehaviour
{
    GameObject installedRig;
    XRRayInteractor rightTeleport;
    TeleportationArea floorArea;
    TeleportationProvider teleportProvider;

    public bool IsAiming => rightTeleport != null && rightTeleport.isActiveAndEnabled;

    public bool Initialize(XROrigin origin, Transform trackingSpace, Collider floor)
    {
        var prefab = Resources.Load<GameObject>("PracticeControllerStock/Practice XRI Rig");
        if (prefab == null || origin == null || trackingSpace == null || floor == null) return false;

        installedRig = new GameObject("Practice XRI controllers");
        installedRig.SetActive(false);
        installedRig.transform.SetParent(trackingSpace, false);
        var stock = Instantiate(prefab, installedRig.transform);
        var stockOrigin = stock.GetComponent<XROrigin>();
        var transformer = stock.GetComponentInChildren<XRBodyTransformer>(true);
        teleportProvider = stock.GetComponentInChildren<TeleportationProvider>(true);
        Transform offset = stockOrigin != null && stockOrigin.CameraFloorOffsetObject != null
            ? stockOrigin.CameraFloorOffsetObject.transform : null;
        Transform right = offset != null ? offset.Find("Right Controller") : null;
        if (right != null)
        {
            foreach (var ray in right.GetComponentsInChildren<XRRayInteractor>(true))
                if (ray.name.IndexOf("Teleport", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    rightTeleport = ray;
                    break;
                }
        }
        if (rightTeleport == null || transformer == null || teleportProvider == null)
        {
            Destroy(installedRig);
            return false;
        }

        // the practice origin and its tracked camera remain the only active player rig
        stockOrigin.enabled = false;
        foreach (var camera in stock.GetComponentsInChildren<Camera>(true))
            camera.gameObject.SetActive(false);
        foreach (var listener in stock.GetComponentsInChildren<AudioListener>(true))
            listener.enabled = false;
        foreach (var controller in stock.GetComponentsInChildren<CharacterController>(true))
            controller.enabled = false;
        offset.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        foreach (var provider in stock.GetComponentsInChildren<LocomotionProvider>(true))
            if (provider != teleportProvider) provider.enabled = false;
        // these buttons use box colliders rather than the starter sample's poke filters
        foreach (var poke in stock.GetComponentsInChildren<XRPokeInteractor>(true))
        {
            poke.requirePokeFilter = false;
            poke.keepSelectedTargetValid = false;
        }

        transformer.xrOrigin = origin;
        rightTeleport.raycastMask |= 1 << floor.gameObject.layer;

        floorArea = floor.gameObject.AddComponent<TeleportationArea>();
        floorArea.colliders.Clear();
        floorArea.colliders.Add(floor);
        floorArea.interactionLayers = rightTeleport.interactionLayers;
        floorArea.teleportationProvider = teleportProvider;
        floorArea.teleportTrigger = BaseTeleportationInteractable.TeleportTrigger.OnSelectExited;
        floorArea.filterSelectionByHitNormal = true;
        SetTeleportEnabled(false);

        installedRig.SetActive(true);
        return true;
    }

    public void SetTeleportEnabled(bool allowed)
    {
        if (rightTeleport == null || floorArea == null) return;
        if (rightTeleport.enabled != allowed) rightTeleport.enabled = allowed;
        if (floorArea.enabled != allowed) floorArea.enabled = allowed;
        if (teleportProvider.enabled != allowed) teleportProvider.enabled = allowed;
    }

    void OnDestroy()
    {
        if (installedRig != null) Destroy(installedRig);
    }
}

using UnityEngine;
using UnityEngine.Rendering;

public class SatchelGlowHighlight : MonoBehaviour
{
    [Header("Highlight Setup")]
    public Material glowOutlineMaterial;
    public string handTag = "PlayerHand";

    private GameObject outlineObject;
    private int handsInRange = 0;

    private void Start()
    {
        BuildOutlineShell();
    }

    private void BuildOutlineShell()
    {
        MeshFilter sourceFilter = GetComponentInChildren<MeshFilter>();
        if (sourceFilter == null || glowOutlineMaterial == null) return;

        outlineObject = new GameObject("GlowOutlineShell");
        outlineObject.transform.SetParent(sourceFilter.transform, false);
        outlineObject.transform.localPosition = Vector3.zero;
        outlineObject.transform.localRotation = Quaternion.identity;
        outlineObject.transform.localScale = Vector3.one;

        MeshFilter mf = outlineObject.AddComponent<MeshFilter>();
        mf.sharedMesh = sourceFilter.sharedMesh;

        MeshRenderer mr = outlineObject.AddComponent<MeshRenderer>();
        mr.sharedMaterial = glowOutlineMaterial;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;

        outlineObject.SetActive(false);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(handTag)) return;

        handsInRange++;
        if (outlineObject != null)
        {
            outlineObject.SetActive(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag(handTag)) return;

        handsInRange = Mathf.Max(0, handsInRange - 1);
        if (handsInRange == 0 && outlineObject != null)
        {
            outlineObject.SetActive(false);
        }
    }
}
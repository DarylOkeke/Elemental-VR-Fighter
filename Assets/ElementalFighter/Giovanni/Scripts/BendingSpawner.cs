using UnityEngine;

public class BendingSpawner : MonoBehaviour
{
    [Header("References")]
    public ElementSelectionMenu elementMenu;
    public GestureRecognizer gestureRecognizer;
    public BendingStats bendingStats;
    public Transform spawnPoint;

    [Header("Prefabs")]
    public ElementalProjectile projectilePrefab;
    public ElementalShield shieldPrefab;

    private void OnEnable()
    {
        if (gestureRecognizer != null)
        {
            gestureRecognizer.OnGestureRecognized += HandleGesture;
        }
    }

    private void OnDisable()
    {
        if (gestureRecognizer != null)
        {
            gestureRecognizer.OnGestureRecognized -= HandleGesture;
        }
    }

    private void HandleGesture(GestureType gesture)
    {
        if (gesture == GestureType.Attack)
        {
            SpawnProjectile();
        }
        else if (gesture == GestureType.Shield)
        {
            SpawnShield();
        }
        // GestureType.Ultimate is handled by Suhaas's system subscribing to gestureRecognizer.OnGestureRecognized
    }

    private void SpawnProjectile()
    {
        if (projectilePrefab == null || spawnPoint == null)
        {
            return;
        }

        BendingStatSnapshot snapshot = bendingStats.GetSnapshot();
        ElementalProjectile instance = Instantiate(projectilePrefab, spawnPoint.position, spawnPoint.rotation);
        instance.Initialize(gameObject, elementMenu.currentElement, snapshot, spawnPoint.forward);
    }

    private void SpawnShield()
    {
        if (shieldPrefab == null || spawnPoint == null)
        {
            return;
        }

        BendingStatSnapshot snapshot = bendingStats.GetSnapshot();
        ElementalShield instance = Instantiate(shieldPrefab, spawnPoint.position, spawnPoint.rotation);
        instance.Initialize(elementMenu.currentElement, snapshot);
    }
}
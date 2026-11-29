using UnityEngine;

public struct BendingStatSnapshot
{
    public float Damage;
    public float ProjectileSpeed;
    public float ScaleMultiplier;
    public float ShieldDurability;
    public float Lifetime;
}

public class BendingStats : MonoBehaviour
{
    [Header("Base Stats")]
    public float baseDamage = 15f;
    public float baseProjectileSpeed = 18f;
    public float baseScale = 1f;
    public float baseShieldDurability = 50f;
    public float baseLifetime = 5f;

    [Header("Passive Gain Per Second")]
    public float damageGainPerSecond = 0.25f;
    public float speedGainPerSecond = 0.1f;
    public float durabilityGainPerSecond = 0.5f;

    [Header("Caps")]
    public float maxDamage = 40f;
    public float maxSpeed = 30f;
    public float maxDurability = 150f;

    private float currentDamage;
    private float currentSpeed;
    private float currentDurability;

    private void Start()
    {
        currentDamage = baseDamage;
        currentSpeed = baseProjectileSpeed;
        currentDurability = baseShieldDurability;
    }

    private void Update()
    {
        currentDamage = Mathf.Min(maxDamage, currentDamage + damageGainPerSecond * Time.deltaTime);
        currentSpeed = Mathf.Min(maxSpeed, currentSpeed + speedGainPerSecond * Time.deltaTime);
        currentDurability = Mathf.Min(maxDurability, currentDurability + durabilityGainPerSecond * Time.deltaTime);
    }

    public BendingStatSnapshot GetSnapshot()
    {
        BendingStatSnapshot snapshot = new BendingStatSnapshot();
        snapshot.Damage = currentDamage;
        snapshot.ProjectileSpeed = currentSpeed;
        snapshot.ScaleMultiplier = baseScale;
        snapshot.ShieldDurability = currentDurability;
        snapshot.Lifetime = baseLifetime;
        return snapshot;
    }
}
using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    [SerializeField] private Health health;
    [SerializeField] private Slider slider;
    private Health playerHealth;

    private void OnEnable()
    {
        playerHealth = health != null ? health : GetComponentInParent<Health>();
        if (playerHealth != null) playerHealth.OnHealthChanged.AddListener(Refresh);
        Refresh();
    }
    private void Start() { Refresh(); }
    private void OnDisable() { if (playerHealth != null) playerHealth.OnHealthChanged.RemoveListener(Refresh); }
    private void Refresh()
    {
        if (playerHealth == null || slider == null) return;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.SetValueWithoutNotify(playerHealth.CurrentHealth / Mathf.Max(1f, playerHealth.MaxHealth));
    }
}

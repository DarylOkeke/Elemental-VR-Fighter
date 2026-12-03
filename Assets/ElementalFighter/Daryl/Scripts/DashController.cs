using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class DashController : MonoBehaviour
{
    [SerializeField] private Transform playerRoot;
    [SerializeField] private Transform viewTransform;
    [SerializeField] private ArenaBounds arenaBounds;
    [SerializeField] private InputActionReference dashAction;
    [SerializeField, Min(0f)] private float dashDistance = 2f;
    [SerializeField, Min(0.01f)] private float dashDuration = 0.18f;
    [SerializeField, Min(0f)] private float cooldown = 1.5f;
    private float cooldownLeft;
    private bool dashing;
    private InputAction activeDashAction;
    public bool UseBoundInput { get; set; } = true;
    public float CooldownRemaining => cooldownLeft;
    public bool IsDashing => dashing;
    public System.Func<Vector3> DirectionOverride { private get; set; }
    public System.Func<bool> AllowDash { private get; set; }
    public System.Func<Vector3, Vector3> AdjustDestination { private get; set; }
    private void OnEnable()
    {
        if (dashAction == null || dashAction.action == null) return;
        activeDashAction = dashAction.action.Clone();
        activeDashAction.performed += OnDashPressed;
        activeDashAction.Enable();
    }
    private void OnDisable()
    {
        if (activeDashAction != null)
        {
            activeDashAction.performed -= OnDashPressed;
            activeDashAction.Disable();
            activeDashAction.Dispose();
            activeDashAction = null;
        }
        StopDash();
    }

    public void ResetDash()
    {
        StopDash();
        cooldownLeft = 0f;
    }

    private void StopDash()
    {
        StopAllCoroutines();
        dashing = false;
    }

    private void Update() { cooldownLeft = Mathf.Max(0f, cooldownLeft - Time.deltaTime); }
    private void OnDashPressed(InputAction.CallbackContext context)
    {
        if (UseBoundInput) TryDash();
    }
    public void TryDash()
    {
        if (!isActiveAndEnabled || playerRoot == null) return;
        if (AllowDash != null && !AllowDash()) return;
        if (dashing || cooldownLeft > 0f) return;
        var view = viewTransform != null ? viewTransform : Camera.main != null ? Camera.main.transform : playerRoot;
        var direction = DirectionOverride != null ? DirectionOverride() : Vector3.zero;
        if (direction.sqrMagnitude < 0.01f) direction = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        if (direction.sqrMagnitude < 0.01f) direction = Vector3.ProjectOnPlane(playerRoot.forward, Vector3.up);
        if (direction.sqrMagnitude < 0.01f) return;
        StartCoroutine(Dash(direction.normalized));
    }
    private IEnumerator Dash(Vector3 direction)
    {
        dashing = true;
        cooldownLeft = Mathf.Max(0f, cooldown);
        var start = playerRoot.position;
        var target = start + direction * Mathf.Max(0f, dashDistance);
        if (arenaBounds != null) target = arenaBounds.ClampPosition(target);
        if (AdjustDestination != null) target = AdjustDestination(target);
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, dashDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            playerRoot.position = Vector3.Lerp(start, target, elapsed / duration);
            yield return null;
        }
        playerRoot.position = target;
        dashing = false;
    }
}

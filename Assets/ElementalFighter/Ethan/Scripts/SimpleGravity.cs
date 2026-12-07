using UnityEngine;

/// Safety net for "I jumped and now I'm stuck in the air". Lives on the XR Origin next to its CharacterController.
/// If the toolkit's Gravity Provider is doing its job this does nothing. If your height stays unchanged while the
/// CharacterController says you are NOT on the ground (floating after a jump, walked off a ledge, no gravity provider),
/// it takes over and pulls you down until you land, then hands control back.
[RequireComponent(typeof(CharacterController))]
public class SimpleGravity : MonoBehaviour
{
    public float gravity = -9.81f;
    public float stuckSeconds = 0.25f;     // how long you may hover before this kicks in

    CharacterController cc;
    float vy, lastY, stuckTimer;
    bool takeover;

    void Awake() { cc = GetComponent<CharacterController>(); lastY = transform.position.y; }

    void Update()
    {
        if (cc == null || !cc.enabled) return;

        float y = transform.position.y;
        bool grounded = cc.isGrounded;

        if (grounded) { takeover = false; vy = 0f; stuckTimer = 0f; }
        else if (!takeover)
        {
            stuckTimer = Mathf.Abs(y - lastY) < 0.0005f ? stuckTimer + Time.deltaTime : 0f;
            if (stuckTimer >= stuckSeconds) takeover = true;
        }
        lastY = y;

        if (!takeover) return;
        vy += gravity * Time.deltaTime;
        cc.Move(new Vector3(0f, vy * Time.deltaTime, 0f));
        if (cc.isGrounded) { vy = 0f; takeover = false; stuckTimer = 0f; }
    }
}

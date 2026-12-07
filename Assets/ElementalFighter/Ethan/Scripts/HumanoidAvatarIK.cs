using UnityEngine;

/// Full-body avatar driven only by head + two hand targets, using Unity's built-in humanoid IK (no paid assets).
///  - Requires a Humanoid-rigged model and "IK Pass" enabled on the Animator Controller's base layer.
///  - Optional Animator float parameter "Speed" (horizontal head speed) drives walk/idle blend trees.
///  - The model is placed in a CLOSED LOOP: every frame it measures where its own foot soles are (from the foot bones) and
///    moves itself so they touch the ground found by a ray under the head, so it does not matter where the model's pivot is.
///  - autoFitHeight: about a second after spawning, the avatar is scaled so its head sits at YOUR head height.
///    Call RecalibrateHeight() to redo it.
///  - Prints one "[Avatar IK]" line after fitting (useful if something still looks off).
[RequireComponent(typeof(Animator))]
public class HumanoidAvatarIK : MonoBehaviour
{
    public Transform headTarget, leftHandTarget, rightHandTarget;
    public Vector3 leftHandPosOffset, rightHandPosOffset;
    public Vector3 leftHandRotOffset, rightHandRotOffset;
    public Vector3 headRotOffset;
    public float turnSpeed = 6f;
    public float floorY = 0f;               // used only if no ground is found under the head
    public bool useLocalRigFloor;           // owner / lobby preview: fallback floor = height of the local XR Origin
    public bool autoFitHeight = true;
    public float fitDelay = 1f;
    public float elbowOutward = 0.3f;
    public LayerMask groundMask = ~0;       // what counts as ground for the feet
    public float groundRayLength = 4f;
    public float footOffset = 0f;           // emergency lever: raise (+) or lower (-) the whole avatar, in metres

    Animator anim;
    Transform headBone, lUpper, rUpper, lFoot, rFoot, fitRoot;
    Vector3 lastHeadPos;
    float speed, fitTimer, logTimer, dbgGround, dbgSole;
    bool hasSpeed, ready, fitted, logged;
    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly RaycastHit[] groundHits = new RaycastHit[16];

    void Awake()
    {
        anim = GetComponent<Animator>();
        headBone = anim.GetBoneTransform(HumanBodyBones.Head);
        lUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        if (anim.runtimeAnimatorController != null)
            foreach (var p in anim.parameters) if (p.name == "Speed") hasSpeed = true;
    }

    public void Init(Transform head, Transform left, Transform right)
    {
        headTarget = head; leftHandTarget = left; rightHandTarget = right;
        lastHeadPos = head.position;
        fitRoot = transform.parent;
        fitTimer = 0f; fitted = false; logged = false; logTimer = 0f;
        ready = headBone != null;
    }

    public void RecalibrateHeight()
    {
        if (fitRoot) fitRoot.localScale = Vector3.one;
        fitted = false; fitTimer = 0f; logged = false; logTimer = 0f;
    }

    /// World height of the lowest foot sole, from last frame's pose.
    float SoleY()
    {
        if (lFoot == null || rFoot == null) return transform.position.y;     // no feet: assume the pivot is at the soles
        float s = Mathf.Abs(transform.lossyScale.y);
        return Mathf.Min(lFoot.position.y - Bottom(anim.leftFeetBottomHeight, s),
                         rFoot.position.y - Bottom(anim.rightFeetBottomHeight, s));
    }

    static float Bottom(float v, float scale) { return (v > 0.01f && v < 0.4f) ? v : 0.08f * scale; }   // ankle-to-sole distance

    float GroundY()
    {
        // the real floor under the head (works for remote players too); ignores the local rig's own colliders (CharacterController etc.)
        int n = Physics.RaycastNonAlloc(headTarget.position, Vector3.down, groundHits, groundRayLength, groundMask, QueryTriggerInteraction.Ignore);
        var rig = LocalRigReferences.Instance;
        float best = float.MaxValue, y = floorY;
        for (int i = 0; i < n; i++)
        {
            var h = groundHits[i];
            if (h.collider is CharacterController) continue;
            if (rig != null && h.collider.transform.IsChildOf(rig.transform)) continue;
            if (h.collider.transform.IsChildOf(transform)) continue;       // this avatar's own colliders
            if (h.normal.y <= 0.5f) continue;
            if (h.distance < best) { best = h.distance; y = h.point.y; }
        }
        return y;
    }

    void TryFitHeight(float ground, float soleY)
    {
        if (!autoFitHeight || fitted || fitRoot == null) return;
        fitTimer += Time.deltaTime;
        if (fitTimer < fitDelay) return;
        float eye = headTarget.position.y - ground - 0.07f;     // head bone sits a little below eye level
        float cur = headBone.position.y - soleY;                // head bone height above the model's soles
        if (eye < 0.7f || cur < 0.2f) return;                   // not tracking yet / crouching: wait
        fitRoot.localScale *= Mathf.Clamp(eye / cur, 0.5f, 2.5f);
        fitted = true;
    }

    // Runs BEFORE the animator evaluates so the IK pass sees the final body position.
    void Update()
    {
        if (!ready) return;
        if (useLocalRigFloor && LocalRigReferences.Instance) floorY = LocalRigReferences.Instance.transform.position.y;

        float ground = GroundY();
        float soleY = SoleY();
        TryFitHeight(ground, soleY);

        // 1) Body yaw follows head yaw (smoothed)
        Vector3 fwd = Vector3.ProjectOnPlane(headTarget.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.05f)   // looking straight up/down: use the head's up vector instead
            fwd = Vector3.ProjectOnPlane(headTarget.up, Vector3.up) * (headTarget.forward.y < 0 ? 1f : -1f);

        Vector3 headLocal = transform.InverseTransformPoint(headBone.position);   // before rotating
        if (fwd.sqrMagnitude > 0.0001f)
        {
            Quaternion want = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
        }

        // 2) Head bone under the head target (XZ)
        Vector3 predicted = transform.TransformPoint(headLocal);
        Vector3 pos = transform.position;
        pos.x += headTarget.position.x - predicted.x;
        pos.z += headTarget.position.z - predicted.z;

        // 3) Height, in a closed loop (both values are measured from last frame's pose, so they never drift):
        //    - standPivotY: pivot height that puts the soles on the ground
        //    - headPivotY:  pivot height that puts the head bone under your head
        //    The higher one wins: you walk on the ground, you rise with the head when you jump, and a crouch never pushes the legs through the floor.
        float standPivotY = pos.y + (ground + footOffset - soleY);
        float headPivotY = pos.y + (headTarget.position.y + footOffset - 0.07f - headBone.position.y);
        pos.y = Mathf.Max(standPivotY, headPivotY);
        dbgGround = ground; dbgSole = soleY;
        transform.position = pos;

        // 4) Locomotion blend parameter from head speed
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 v = (headTarget.position - lastHeadPos) / dt; v.y = 0;
        lastHeadPos = headTarget.position;
        speed = Mathf.Lerp(speed, v.magnitude, 10f * dt);
        if (hasSpeed) anim.SetFloat(SpeedHash, speed);

        if (fitted && !logged)
        {
            logTimer += Time.deltaTime;
            if (logTimer > 1f)
            {
                logged = true;
                float meshLow = float.MaxValue;
                foreach (var r in GetComponentsInChildren<Renderer>())
                    if (r is SkinnedMeshRenderer || r is MeshRenderer) meshLow = Mathf.Min(meshLow, r.bounds.min.y);
                Debug.Log($"[Avatar IK] lowest mesh point y={meshLow:0.00}, ground y={ground:0.00}, soles y={soleY:0.00}, head target y={headTarget.position.y:0.00}, " +
                          $"head bone y={headBone.position.y:0.00}, model pivot y={transform.position.y:0.00}, fit scale x{(fitRoot ? fitRoot.localScale.y : 1f):0.00}");
            }
        }
    }

    void OnDrawGizmos()
    {
        if (!ready) return;
        Gizmos.color = Color.cyan;      // the ground the avatar is standing on
        Gizmos.DrawWireSphere(new Vector3(transform.position.x, dbgGround, transform.position.z), 0.12f);
        Gizmos.color = Color.red;       // where the script thinks the soles are
        Gizmos.DrawWireSphere(new Vector3(transform.position.x, dbgSole, transform.position.z), 0.08f);
    }

    void LateUpdate()
    {
        if (ready) headBone.rotation = headTarget.rotation * Quaternion.Euler(headRotOffset);
    }

    void OnAnimatorIK(int layer)
    {
        if (!ready) return;
        Hand(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, leftHandTarget, leftHandPosOffset, leftHandRotOffset, lUpper, -1f);
        Hand(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, rightHandTarget, rightHandPosOffset, rightHandRotOffset, rUpper, +1f);
    }

    void Hand(AvatarIKGoal goal, AvatarIKHint hint, Transform t, Vector3 posOff, Vector3 rotOff, Transform upper, float side)
    {
        if (!t) { anim.SetIKPositionWeight(goal, 0); anim.SetIKRotationWeight(goal, 0); return; }
        Vector3 pos = t.TransformPoint(posOff);
        anim.SetIKPositionWeight(goal, 1); anim.SetIKRotationWeight(goal, 1);
        anim.SetIKPosition(goal, pos);
        anim.SetIKRotation(goal, t.rotation * Quaternion.Euler(rotOff));
        if (upper)
        {
            Vector3 elbow = (upper.position + pos) * 0.5f + transform.right * side * elbowOutward
                            - transform.forward * 0.1f + Vector3.down * 0.1f;
            anim.SetIKHintPositionWeight(hint, 1);
            anim.SetIKHintPosition(hint, elbow);
        }
    }
}
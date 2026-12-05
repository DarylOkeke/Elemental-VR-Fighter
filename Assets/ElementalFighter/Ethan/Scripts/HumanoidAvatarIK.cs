using UnityEngine;

/// Full-body avatar driven only by head + two hand targets, using Unity's built-in humanoid IK (no paid assets).
///  - Requires a Humanoid-rigged model and "IK Pass" enabled on the Animator Controller's base layer.
///  - Optional Animator float parameter "Speed" (horizontal head speed) drives walk/idle blend trees.
///  - autoFitHeight: about a second after spawning, the avatar is scaled so its head sits at YOUR head height
///    (fixes "I'm floating above my avatar" / tiny or giant models). Call RecalibrateHeight() to redo it.
///  - Added at runtime by AvatarAppearance; tweak the offsets on your model prefab if hands look rotated.
[RequireComponent(typeof(Animator))]
public class HumanoidAvatarIK : MonoBehaviour
{
    public Transform headTarget, leftHandTarget, rightHandTarget;
    public Vector3 leftHandPosOffset, rightHandPosOffset;
    public Vector3 leftHandRotOffset, rightHandRotOffset;
    public Vector3 headRotOffset;
    public float turnSpeed = 6f;
    public float floorY = 0f;
    public bool useLocalRigFloor;           // owner / lobby preview: floor = height of the local XR Origin
    public bool autoFitHeight = true;
    public float fitDelay = 1f;
    public float elbowOutward = 0.3f;

    Animator anim;
    Transform headBone, lUpper, rUpper, fitRoot;
    Vector3 lastHeadPos;
    float speed, fitTimer;
    bool hasSpeed, ready, fitted;
    static readonly int SpeedHash = Animator.StringToHash("Speed");

    void Awake()
    {
        anim = GetComponent<Animator>();
        headBone = anim.GetBoneTransform(HumanBodyBones.Head);
        lUpper = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rUpper = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        if (anim.runtimeAnimatorController != null)
            foreach (var p in anim.parameters) if (p.name == "Speed") hasSpeed = true;
    }

    public void Init(Transform head, Transform left, Transform right)
    {
        headTarget = head; leftHandTarget = left; rightHandTarget = right;
        lastHeadPos = head.position;
        fitRoot = transform.parent;
        fitTimer = 0f; fitted = false;
        ready = headBone != null;
    }

    public void RecalibrateHeight()
    {
        if (fitRoot) fitRoot.localScale = Vector3.one;
        fitted = false; fitTimer = 0f;
    }

    void TryFitHeight()
    {
        if (!autoFitHeight || fitted || fitRoot == null) return;
        fitTimer += Time.deltaTime;
        if (fitTimer < fitDelay) return;
        float eye = headTarget.position.y - floorY - 0.07f;     // head bone sits a little below eye level
        float cur = headBone.position.y - transform.position.y;
        if (eye < 0.7f || cur < 0.2f) return;                   // not tracking yet / crouching: wait
        fitRoot.localScale *= Mathf.Clamp(eye / cur, 0.5f, 2.5f);
        fitted = true;
    }

    // Runs BEFORE the animator evaluates so the IK pass sees the final body position.
    void Update()
    {
        if (!ready) return;
        if (useLocalRigFloor && LocalRigReferences.Instance) floorY = LocalRigReferences.Instance.transform.position.y;
        TryFitHeight();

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

        // 2) Put the head bone under the head target (XZ), feet on the floor (sink a bit if the player crouches)
        Vector3 predicted = transform.TransformPoint(headLocal);
        Vector3 pos = transform.position;
        pos.x += headTarget.position.x - predicted.x;
        pos.z += headTarget.position.z - predicted.z;
        float headHeight = headLocal.y * transform.lossyScale.y;
        pos.y = Mathf.Min(floorY, headTarget.position.y - headHeight);
        transform.position = pos;

        // 3) Locomotion blend parameter from head speed
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 v = (headTarget.position - lastHeadPos) / dt; v.y = 0;
        lastHeadPos = headTarget.position;
        speed = Mathf.Lerp(speed, v.magnitude, 10f * dt);
        if (hasSpeed) anim.SetFloat(SpeedHash, speed);
    }

    void LateUpdate()
    {
        if (ready) headBone.rotation = headTarget.rotation * Quaternion.Euler(headRotOffset);
    }

    void OnAnimatorIK(int layer)
    {
        if (!ready) return;
        Hand(AvatarIKGoal.LeftHand,  AvatarIKHint.LeftElbow,  leftHandTarget,  leftHandPosOffset,  leftHandRotOffset,  lUpper, -1f);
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

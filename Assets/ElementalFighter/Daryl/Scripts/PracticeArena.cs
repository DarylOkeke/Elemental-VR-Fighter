using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR;

// local movement and health test fixture, not the shared arena
public class PracticeArena : MonoBehaviour
{
    public Health health;
    public DashController dash;
    public Transform rig;
    public Camera view;

    [Header("Training")]
    [SerializeField] bool guidedTraining = true;
    [SerializeField] bool forceHeadset;

    [Header("PC movement")]
    [SerializeField] float moveSpeed = 2f;
    [SerializeField] float headHeight = 1.65f;
    [SerializeField] float turnSpeed = 65f;
    [Header("Practice dummy")]
    [SerializeField] float hitDamage = 25f;
    [SerializeField] float warningTime = 1.2f;
    [SerializeField] float shotSpeed = 6f;
    [SerializeField] bool showHurtbox = true;

    CapsuleCollider bodyCollider;
    Hurtbox bodyHurtbox;
    Camera observer;
    bool headset;
    bool initialized;
    float resetHeldSince = -1f;
    bool resetHoldHandled;
    float survivalHeldSince = -1f;
    bool survivalHoldHandled;
    InputAction shotAction;
    InputAction arenaDash;
    Text healCue;
    float healUntil;
    float healthRestored;
    float roomIntroUntil;
    GameObject stationCues;
    InputAction resetAction;
    Text headsetStatus;
    GameObject healthHud;
    Text lessonSign;
    PracticeFighterHud fighterHud;
    float trialIntroUntil;
    float fighterCueUntil;
    string fighterCue;
    InputAction trialAction;
    InputAction blockAction;
    InputAction healAction;
    InputAction dashStick;
    InputAction tradeAction;
    bool recordsMenuOpen;
    PracticeSurvival survival;
    PracticeFeedback feedback;
    PracticeComfort comfort;
    PracticeConsole console;
    PracticeTeleport teleport;
    PracticeXriRig standardRig;
    PracticeRange range;
    PracticeRecords records;
    PracticeTips tips;
    readonly PracticeTrialStats trial = new PracticeTrialStats();
    float nextTrialShot;
    bool wasDashing;
    bool dashWasCooling;
    Vector3 dodgeStart;
    Vector3 dashStart;
    bool watchingDash;
    string guidance;
    float guidanceUntil;
    bool sandboxShot;
    bool shotInFlight;
    bool dodgedAfterLaunch;
    bool watchingDodge;
    Vector3 shotSideways;
    float dodgeTravel;

    enum Lesson { Welcome, Dash, TakeHit, Heal, Dodge, Complete, Free }
    Lesson lesson;
    GameObject dummyTarget;
    Renderer dummy;
    Transform dummyMuzzle;
    Transform shot;
    bool importedRound;
    LineRenderer outline;
    bool attacking;
    float hitUntil;
    float previousHealth;
    float trailingHealth;
    GUIStyle labelStyle;

    const float HitCueSeconds = .75f;
    static readonly Color Teal = new Color(.25f, .92f, .77f);
    static readonly Color Amber = new Color(1f, .69f, .36f);
    static readonly Color Impact = new Color(1f, .45f, .42f);
    static readonly Color Muted = new Color(.68f, .78f, .84f);
    string hitText;
    string dummyStatus = "Ready";

    IEnumerator Start()
    {
        if (health == null || dash == null || rig == null || view == null)
        {
            Debug.LogError("PracticeArena needs its player rig, camera, dash and health references.", this);
            enabled = false;
            yield break;
        }
        foreach (var candidate in rig.GetComponentsInChildren<CapsuleCollider>())
        {
            if (!candidate.TryGetComponent(out Hurtbox hurtbox)) continue;
            bodyCollider = candidate;
            bodyHurtbox = hurtbox;
            if (candidate.gameObject.name == "Body Hurtbox") break;
        }
        if (bodyHurtbox == null)
        {
            Debug.LogError("PracticeArena could not find the rig's capsule hurtbox.", this);
            enabled = false;
            yield break;
        }

        dash.AllowDash = CanDash;
        Application.runInBackground = true;
        Transform trackingSpace = view.transform.parent;
        headset = forceHeadset || UsingHeadset();
        if (!headset && Application.platform == RuntimePlatform.WindowsEditor && !Application.isBatchMode)
        {
            // give quest link time to start its display before choosing the desktop camera
            var displays = new List<XRDisplaySubsystem>();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!headset && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                headset = HasRunningDisplay(displays);
            }
        }
        if (headset)
        {
            SetUpHeadsetControls();
        }
        else
        {
            var tracking = view.GetComponent<TrackedPoseDriver>();
            if (tracking != null) tracking.enabled = false;
            view.transform.localPosition = new Vector3(0, headHeight, 0);
            view.transform.localRotation = Quaternion.identity;
            view.enabled = false;
            var oldHud = view.transform.Find("Health HUD");
            if (oldHud != null) oldHud.gameObject.SetActive(false);
        }

        previousHealth = trailingHealth = health.CurrentHealth;
        health.OnHealthChanged.AddListener(OnHealthChanged);

        if (!headset)
        {
            observer = new GameObject("Practice observer").AddComponent<Camera>();
            observer.transform.SetParent(transform, false);
            observer.transform.position = new Vector3(6, 5, -7);
            observer.transform.LookAt(new Vector3(0, 1, 0));
            observer.clearFlags = CameraClearFlags.SolidColor;
            observer.backgroundColor = new Color(.025f, .04f, .07f);
            observer.fieldOfView = 48;
            observer.stereoTargetEye = StereoTargetEyeMask.None;
        }
        RenderSettings.ambientLight = new Color(.55f, .6f, .7f);
        var floor = CreateBlock("Test floor", new Vector3(0, -.12f, 0), new Vector3(8, .2f, 11), new Color(.09f, .14f, .19f));
        for (int z = -4; z <= 4; z++)
            CreateBlock("Distance mark", new Vector3(0, .005f, z), new Vector3(6, .015f, .035f), new Color(.2f, .38f, .44f))
                .GetComponent<Collider>().enabled = false;

        if (headset)
        {
            stationCues = new GameObject("Practice room wayfinding");
            stationCues.transform.SetParent(transform, false);
            AddFloorCue("Target bench path", new Vector3(-1.9f, -.014f, -3.12f), Teal);
            AddFloorCue("Console path", new Vector3(1.9f, -.014f, -3.12f), Amber);
            stationCues.SetActive(false);
        }

        var dummyObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        dummyObject.name = "Practice dummy";
        dummyTarget = dummyObject;
        dummyObject.transform.SetParent(transform, false);
        dummyObject.transform.position = new Vector3(0, 1, 4);
        dummy = dummyObject.GetComponent<Renderer>();
        dummy.material = MakeMaterial(new Color(.95f, .48f, .14f));
        Destroy(dummyObject.GetComponent<Collider>());
        AddDummyModel(dummyObject.transform);

        var shotObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        shotObject.name = "Training round";
        shotObject.transform.SetParent(transform, false);
        shotObject.transform.localScale = new Vector3(.10f, .22f, .10f);
        shotObject.GetComponent<Renderer>().material = MakeMaterial(new Color(1, .65f, .2f));
        Destroy(shotObject.GetComponent<Collider>());
        shot = shotObject.transform;
        AddRoundModel();
        shot.gameObject.SetActive(false);

        outline = new GameObject("Body hurtbox outline").AddComponent<LineRenderer>();
        outline.transform.SetParent(transform, false);
        outline.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        outline.material.color = new Color(.2f, .95f, .85f);
        outline.startWidth = .025f;
        outline.endWidth = .025f;
        outline.positionCount = 33;
        dash.AdjustDestination = ClampPracticeLane;
        dash.DirectionOverride = PracticeDashDirection;
        dash.UseBoundInput = !headset;
        lessonSign = CreateLessonSign();
        feedback = new PracticeFeedback(transform);
        survival = new PracticeSurvival(transform, dummyTarget.transform, view);
        records = gameObject.AddComponent<PracticeRecords>();
        records.Initialize(transform);
        comfort = gameObject.AddComponent<PracticeComfort>();
        comfort.Initialize(view, headset, observer);
        if (headset)
        {
            var adapter = gameObject.AddComponent<PracticeXriRig>();
            var practiceOrigin = rig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            if (adapter.Initialize(practiceOrigin, trackingSpace, floor.GetComponent<Collider>()))
                standardRig = adapter;
            else
            {
                Destroy(adapter);
                gameObject.AddComponent<PracticeControllerVisuals>().Initialize(trackingSpace);
                teleport = gameObject.AddComponent<PracticeTeleport>();
                teleport.Initialize(view, rig, floor.GetComponent<Collider>());
            }

            CreatePracticeConsole(trackingSpace, standardRig != null);
            range = gameObject.AddComponent<PracticeRange>();
            range.Initialize(trackingSpace, view.transform, message => Explain(message), feedback.Confirm,
                standardRig != null, feedback.RingBell);
            tips = gameObject.AddComponent<PracticeTips>();
            tips.Initialize(view.transform);
            tips.Add(new Vector3(.4f, 1.45f, -1.82f), 1.7f, "Teleport\nPush the right stick up, point at the floor, then release.");
            tips.Add(new Vector3(-2.78f, 1.40f, -2.8f), 1.4f, standardRig != null ? "Baton\nHold grip to grab. Release to rack it." : "Baton\nHold right trigger near the grip. Release to rack it.");
            tips.Add(new Vector3(-2.90f, 1.73f, -1.15f), 1.35f, "Rail plate\nStrike it sideways, then watch the travel gauge.");
            tips.Add(new Vector3(-2.90f, 1.73f, 1.4f), 1.35f, "Orb feeder\nStrike it to launch an orb. Let the feeder refill between launches.");
            tips.Add(new Vector3(-2.90f, 1.73f, -2.00f), 1.25f, "Bell\nSwing the baton to ring it. Faster hits swing it farther.");
            tips.Add(new Vector3(-2.90f, 1.73f, -.30f), 1.25f, "Tether\nHit the hanging orb and watch it pull back.");
            tips.Add(new Vector3(-2.90f, 1.73f, .55f), 1.25f, "Core\nThree hits shatter it. Look for the highlighted rim.");
            tips.Add(new Vector3(1.95f, 1.66f, -2.45f), 1.35f, "Survival console\nPick a mode, then poke Start. Comfort toggles the dash vignette.");
        }
        records.SetVisible(false);
        SetLesson(guidedTraining ? Lesson.Welcome : Lesson.Free);
        initialized = true;
    }

    void Update()
    {
        if (!initialized) return;
        if (Time.time >= hitUntil - .5f)
            trailingHealth = Mathf.MoveTowards(trailingHealth, health.CurrentHealth, health.MaxHealth * 1.4f * Time.deltaTime);

        UpdateTrial();
        bool recordsHandled = headset && PollRecordsMenu();
        feedback.Tick();
        comfort.PollControls(Time.unscaledDeltaTime);
        comfort.Tick(dash.IsDashing, Time.unscaledDeltaTime);
        if (console != null)
            console.Tick(lesson == Lesson.Free && !trial.IsRunning && view.transform.position.x > .2f,
                !dash.IsDashing && !recordsMenuOpen);
        bool canTeleport = lesson == Lesson.Free && trial.Result == PracticeTrialResult.Ready &&
            !dash.IsDashing && !recordsMenuOpen && !comfort.AdjustingHeight && health.IsAlive;
        if (standardRig != null) standardRig.SetTeleportEnabled(canTeleport);
        if (teleport != null) teleport.Tick(canTeleport);
        if (range != null)
        {
            bool atRange = lesson == Lesson.Free && !trial.IsRunning && view.transform.position.x < -1.15f;
            bool canUseBaton = !trial.IsRunning && !dash.IsDashing && !recordsMenuOpen && health.IsAlive;
            range.Tick(atRange, canUseBaton, Time.deltaTime);
        }
        if (tips != null) tips.Tick(lesson == Lesson.Free && trial.Result == PracticeTrialResult.Ready);
        records.SetVisible(lesson == Lesson.Free && !trial.IsRunning && view.transform.position.x > .2f);
        survival.ShowWard(trial.IsRunning && GuardHeld(), trial.Ward >= PracticeTrialStats.BlockCost);
        if (dash.IsDashing && !wasDashing)
            feedback.Confirm(rig.position + Vector3.up * .4f);
        bool cooling = dash.CooldownRemaining > 0f;
        if (dashWasCooling && !cooling && health.IsAlive)
            feedback.Confirm(rig.position + Vector3.up * .7f);
        TrackDodgeDistance();
        wasDashing = dash.IsDashing;
        dashWasCooling = cooling;

        if (watchingDash && !dash.IsDashing)
        {
            watchingDash = false;
            if (lesson == Lesson.Dash && Vector3.Distance(dashStart, rig.position) > .25f)
                SetLesson(Lesson.TakeHit);
        }

        if (lessonSign != null && lessonSign.gameObject.activeInHierarchy)
            lessonSign.text = VisibleLessonHelp();

        if (headset)
        {
            if (recordsHandled)
            {
                UpdateHeadsetHud();
                return;
            }

            if (shotAction.WasPressedThisFrame()) UseShot();
            if (arenaDash.WasPressedThisFrame()) dash.TryDash();
            if (resetAction.WasPressedThisFrame()) UseReset();
            PollSkipHold();
            PollSurvivalShortcut();
            if (healAction.WasPressedThisFrame()) UseKit();
            if (tradeAction.WasPressedThisFrame()) TradeFocus();
            WalkWithStick();
            UpdateHeadsetHud();
            return;
        }

        // stand in for headset tracking during the desktop test
        view.transform.position = rig.position + Vector3.up * (headHeight + comfort.HeightOffset);
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.rKey.wasPressedThisFrame) UseReset();
        if (keyboard.escapeKey.wasPressedThisFrame && lesson != Lesson.Free) SkipTraining();
        if (keyboard.hKey.wasPressedThisFrame) UseShot();
        if (keyboard.tKey.wasPressedThisFrame) StartTrial();
        if (keyboard.mKey.wasPressedThisFrame) UseKit();
        if (keyboard.qKey.wasPressedThisFrame) TradeFocus();
        if (keyboard.kKey.wasPressedThisFrame) SaveRecord();
        if (keyboard.lKey.wasPressedThisFrame) LoadRecord();
        if (keyboard.bKey.wasPressedThisFrame) showHurtbox = !showHurtbox;
        if (dash.IsDashing || lesson != Lesson.Free || !health.IsAlive || TrialEnded()) return;
        float movement = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        rig.position = ClampPracticeLane(rig.position + forward * movement * moveSpeed * Time.deltaTime);
        float turn = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
        view.transform.Rotate(Vector3.up, turn * turnSpeed * Time.deltaTime, Space.World);
    }

    static bool UsingHeadset()
    {
        if (Application.platform == RuntimePlatform.Android) return true;
        return HasRunningDisplay(new List<XRDisplaySubsystem>());
    }

    static bool HasRunningDisplay(List<XRDisplaySubsystem> displays)
    {
        displays.Clear();
        SubsystemManager.GetSubsystems(displays);
        foreach (var display in displays)
            if (display.running) return true;
        return false;
    }

    static Vector3 ClampPracticeLane(Vector3 position)
    {
        position.x = Mathf.Clamp(position.x, -3.65f, 3.65f);
        position.z = Mathf.Clamp(position.z, -5f, 5f);
        return position;
    }

    void LateUpdate()
    {
        if (!initialized) return;
        if (!headset && lessonSign != null && lessonSign.gameObject.activeInHierarchy)
        {
            Vector3 away = Vector3.ProjectOnPlane(lessonSign.transform.position - view.transform.position, Vector3.up);
            if (away.sqrMagnitude > .01f)
                lessonSign.transform.parent.rotation = Quaternion.LookRotation(away);
        }

        outline.enabled = showHurtbox && !headset && (int)lesson >= (int)Lesson.TakeHit;
        if (!outline.enabled) return;
        // draw the capsule's actual radius and height in the observer-facing plane
        Vector3 center = bodyCollider.transform.TransformPoint(bodyCollider.center);
        float radius = bodyCollider.radius;
        float straight = bodyCollider.height * .5f - radius;
        Vector3 right = observer.transform.right;
        for (int i = 0; i <= 32; i++)
        {
            float angle = i * Mathf.PI * 2 / 32;
            float y = Mathf.Sin(angle);
            Vector3 point = right * (Mathf.Cos(angle) * radius);
            point += Vector3.up * (y * radius + (y >= 0 ? straight : -straight));
            outline.SetPosition(i, center + point);
        }
    }

    public void Restart()
    {
        StopAllCoroutines();
        trial.Reset();
        feedback?.StopCountdown();
        survival?.Reset();
        attacking = false;
        watchingDash = false;
        sandboxShot = false;
        shotInFlight = false;
        dodgedAfterLaunch = false;
        watchingDodge = false;
        dodgeTravel = 0f;
        shot.gameObject.SetActive(false);
        dummyStatus = "Ready";
        dummy.material.color = new Color(.95f, .48f, .14f);
        dash.ResetDash();
        rig.position = new Vector3(0, 0, -3);
        if (!headset) view.transform.localRotation = Quaternion.identity;
        health.ResetHealth();
        trailingHealth = health.CurrentHealth;
        hitUntil = 0;
        healUntil = 0;
        dashWasCooling = false;
        wasDashing = false;
    }

    void PollSkipHold()
    {
        if (!resetAction.IsPressed())
        {
            resetHeldSince = -1f;
            resetHoldHandled = false;
            return;
        }
        if (resetHeldSince < 0f) resetHeldSince = Time.unscaledTime;
        if (!resetHoldHandled && lesson != Lesson.Free && Time.unscaledTime - resetHeldSince > 1.2f)
        {
            resetHoldHandled = true;
            SkipTraining();
        }
    }

    void PollSurvivalShortcut()
    {
        if (!trialAction.IsPressed())
        {
            survivalHeldSince = -1f;
            survivalHoldHandled = false;
            return;
        }

        if (lesson != Lesson.Free || trial.IsRunning || dash.IsDashing ||
            console == null || !console.IsNear(view.transform.position))
        {
            survivalHeldSince = -1f;
            return;
        }

        if (survivalHeldSince < 0f) survivalHeldSince = Time.unscaledTime;
        if (survivalHoldHandled || Time.unscaledTime - survivalHeldSince < 1f) return;
        survivalHoldHandled = true;
        StartTrial();
    }

    void SkipTraining()
    {
        Restart();
        SetLesson(Lesson.Free);
        Explain("Training skipped. The full practice controls are available.");
    }

    Vector3 PracticeDashDirection()
    {
        Vector2 stick = dashStick == null ? Vector2.zero : dashStick.ReadValue<Vector2>();
        if (!headset && Keyboard.current != null)
            stick.x = (Keyboard.current.rightArrowKey.isPressed ? 1f : 0f) -
                (Keyboard.current.leftArrowKey.isPressed ? 1f : 0f);
        if (stick.sqrMagnitude < .05f) return Vector3.zero;
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < .01f) forward = rig.forward;
        return Vector3.Cross(Vector3.up, forward) * stick.x + forward * stick.y;
    }

    bool TeleportIsAiming() => standardRig != null ? standardRig.IsAiming : teleport != null && teleport.IsAiming;

    void WalkWithStick()
    {
        if (dash.IsDashing || !health.IsAlive || TrialEnded() || TeleportIsAiming()) return;
        if (lesson != Lesson.Dash && lesson != Lesson.Dodge && lesson != Lesson.Free) return;
        Vector2 stick = dashStick.ReadValue<Vector2>();
        if (stick.sqrMagnitude < .05f) return;
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < .01f) forward = rig.forward;
        Vector3 step = (Vector3.Cross(Vector3.up, forward) * stick.x + forward * stick.y) *
            (moveSpeed * Time.deltaTime);
        rig.position = ClampPracticeLane(rig.position + step);
    }

    void TrackDodgeDistance()
    {
        if (!watchingDodge) return;
        dodgeTravel = Mathf.Max(dodgeTravel, Mathf.Abs(Vector3.Dot(rig.position - dodgeStart, shotSideways)));
        if (!dash.IsDashing) watchingDodge = false;
    }

    bool CanDash()
    {
        if (!initialized) return false;
        if (recordsMenuOpen || TeleportIsAiming()) return false;
        if (lesson == Lesson.Welcome) return Explain("Start training before you dash.");
        if (lesson == Lesson.TakeHit) return Explain("Stay in the lane for the hit. Press the shot button.");
        if (lesson == Lesson.Heal) return Explain("Use a repair kit before the dodge drill.");
        if (lesson == Lesson.Complete) return Explain("Enter free practice first.");
        if (!health.IsAlive) return Explain("Reset to get back on your feet.");
        if (dash.IsDashing || dash.CooldownRemaining > 0f)
            return Explain("Wait for Dash ready before pressing again.");
        if (TrialEnded()) return Explain("Trial over. Start another run or reset for free practice.");
        if (!trial.TrySpendDash()) return Explain("Low stamina. Let it recover before you dash.");
        dashStart = rig.position;
        watchingDash = lesson == Lesson.Dash;
        if ((sandboxShot || trial.IsRunning) && shotInFlight && !dodgedAfterLaunch)
        {
            dodgeStart = rig.position;
            dodgedAfterLaunch = true;
            watchingDodge = true;
        }
        return true;
    }

    void UseShot()
    {
        if (lesson == Lesson.Complete)
        {
            Restart();
            SetLesson(Lesson.Free);
            return;
        }
        if (lesson == Lesson.Welcome)
        {
            SetLesson(Lesson.Dash);
            feedback.Confirm(lessonSign.transform.position);
            return;
        }
        if (lesson == Lesson.Dash) { Explain("Finish your first dash to unlock the dummy."); return; }
        if (lesson == Lesson.Heal) { Explain("Use the repair kit to recover your health."); return; }
        if (trial.IsRunning) { Explain("The trial fires on its own. Watch the dummy."); return; }
        if (TrialEnded()) { Explain("Reset for free practice, or start a fresh trial."); return; }
        if (attacking) { Explain("Let this shot finish before firing another."); return; }
        if (!health.IsAlive) { Explain("Reset to get back on your feet."); return; }
        sandboxShot = lesson == Lesson.Dodge;
        StartCoroutine(FireShot());
    }

    void UseReset()
    {
        if (lesson == Lesson.Welcome || lesson == Lesson.Complete)
        {
            SetLesson(Lesson.Free);
            return;
        }
        if (lesson != Lesson.Dodge && lesson != Lesson.Free)
        {
            Explain(headset ? "Finish this step, or hold B to skip." : "Finish this step, or press Esc to skip.");
            return;
        }
        Restart();
        feedback.Confirm(rig.position + Vector3.up * .5f);
    }

    void StartTrial() => StartSurvival(false);

    void StartSurvival(bool hard)
    {
        if (lesson != Lesson.Free) { Explain("Finish training or skip it before the trial."); return; }
        if (trial.IsRunning) { Explain("Finish this trial or reset to leave it."); return; }
        Restart();
        trial.StartRun();
        survival.Begin(hard, bodyCollider.bounds.center);
        trialIntroUntil = Time.time + 4f;
        fighterCueUntil = 0f;
        nextTrialShot = Time.time + survival.NextDelay(true);
        feedback.Confirm(rig.position + Vector3.up * .5f);
        Explain("Survival trial. Dodge four shots before time runs out.");
    }

    void UpdateTrial()
    {
        if (!trial.IsRunning)
        {
            feedback.StopCountdown();
            return;
        }
        float previousTime = trial.TimeLeft;
        trial.Tick(Time.deltaTime);
        if (TrialEnded())
        {
            StopAllCoroutines();
            shot.gameObject.SetActive(false);
            survival.StopEffects();
            shotInFlight = attacking = false;
            dummyStatus = "Time expired";
            feedback.StopCountdown();
            feedback.Warn(dummy.transform.position);
            return;
        }

        int countdownSecond = trial.CountdownSecond(previousTime);
        if (countdownSecond != 0) feedback.Countdown(countdownSecond);

        Vector3 target = bodyCollider.bounds.center;
        survival.Tick(target, Time.deltaTime, shotInFlight);
        if (attacking || Time.time < nextTrialShot) return;
        if (!survival.CanCast(target))
        {
            survival.StepAway(target);
            nextTrialShot = Time.time + .4f;
            return;
        }
        StartCoroutine(FireShot());
    }

    bool TrialEnded()
    {
        return trial.Result != PracticeTrialResult.Ready && !trial.IsRunning;
    }

    bool IsLowTime() => trial.IsRunning && trial.TimeLeft <= PracticeTrialStats.CountdownStart;

    string TrialLine()
    {
        if (trial.Result == PracticeTrialResult.Ready) return "Survival trial  |  T: start";
        string counters = $"Stamina {trial.Stamina:0}   Ward {trial.Ward:0}   Kits {trial.RepairKits}   Focus {trial.Focus}";
        string outcome = trial.IsRunning ? survival.Name : trial.Result == PracticeTrialResult.Cleared
            ? "Cleared" : trial.Result == PracticeTrialResult.KnockedOut ? "Knocked out" : "Time expired";
        return $"{outcome}  {trial.TimeLeft:0}s  |  Dodges {trial.Dodges}/{PracticeTrialStats.DodgeGoal}\n{counters}";
    }

    bool GuardHeld()
    {
        return headset ? blockAction.IsPressed() : Keyboard.current?.gKey.isPressed == true;
    }

    void UseKit()
    {
        if (lesson == Lesson.Heal)
        {
            PlayRepair();
            SetLesson(Lesson.Dodge);
            return;
        }
        if (!trial.IsRunning) { Explain("Kits are available during a survival run."); return; }
        if (health.CurrentHealth >= health.MaxHealth) { Explain("You're at full health. Save the kit."); return; }
        if (!trial.TryUseKit(true)) { Explain("No kits. Earn Focus by dodging, then trade it for one."); return; }
        PlayRepair();
        Explain("Repair kit used.");
        FighterCue("REPAIRED");
    }

    void PlayRepair()
    {
        float before = health.CurrentHealth;
        health.Heal(25f);
        healthRestored = health.CurrentHealth - before;
        healUntil = Time.time + 1.25f;
        feedback.Heal(view.transform.position - Vector3.up * .38f + view.transform.forward * .7f);
    }

    void TradeFocus()
    {
        if (!trial.IsRunning) { Explain("Start a survival run before trading Focus."); return; }
        if (trial.RepairKits >= PracticeTrialStats.MaxKits)
        {
            FighterCue("KITS FULL • USE ONE FIRST");
            return;
        }
        if (!trial.TryTradeFocus())
        {
            FighterCue("DODGE A SHOT TO EARN FOCUS");
            return;
        }
        feedback.Confirm(rig.position + Vector3.up * .6f);
        Explain("Traded one Focus for a repair kit.");
        FighterCue("REPAIR KIT +1");
        records.Observe(false, true, false, trial.Dodges);
    }

    bool PollRecordsMenu()
    {
        if (lesson != Lesson.Free || trial.IsRunning)
        {
            recordsMenuOpen = false;
            return false;
        }

        if (tradeAction.WasPressedThisFrame())
        {
            recordsMenuOpen = !recordsMenuOpen;
            return true;
        }

        if (!recordsMenuOpen) return false;
        if (shotAction.WasPressedThisFrame()) SaveRecord();
        else if (resetAction.WasPressedThisFrame()) LoadRecord();
        return true;
    }

    void CreatePracticeConsole(Transform trackingSpace, bool useStockPoke)
    {
        console = gameObject.AddComponent<PracticeConsole>();
        console.Initialize(trackingSpace, UseShot, StartTrial, UseReset, SaveRecord, LoadRecord, useStockPoke,
            StartSurvival, () => comfort.VignetteEnabled = !comfort.VignetteEnabled,
            () => comfort.VignetteEnabled, () => records.StorageStatus);
    }


    void SaveRecord()
    {
        if (lesson != Lesson.Free || trial.IsRunning) { Explain("Finish the run before saving."); return; }
        records.Save();
        Explain(records.StorageStatus);
    }

    void LoadRecord()
    {
        if (lesson != Lesson.Free || trial.IsRunning) { Explain("Leave the run before loading."); return; }
        records.Reload();
        Explain(records.StorageStatus);
    }

    bool Explain(string message)
    {
        guidance = message;
        guidanceUntil = Time.time + 2.5f;
        return false;
    }

    string LessonHelp()
    {
        string start = headset ? "X" : "H";
        string reset = headset ? "B" : "R";
        string move = headset ? "A" : "Space";
        string kit = headset ? "right grip" : "M";
        string strafe = headset ? "Hold the left stick sideways and press right A." : "Hold Left or Right Arrow and press Space.";
        switch (lesson)
        {
            case Lesson.Welcome: return $"Training room\nPress {start} to begin. {reset} skips training.";
            case Lesson.Dash: return $"Dash\nPress {move} to dash down the lane.";
            case Lesson.TakeHit: return attacking
                ? "Take a hit\nStay still and watch your health."
                : $"Take a hit\nPress {start} to start the shot.";
            case Lesson.Heal: return $"Heal\nPress {kit} to use a repair kit.";
            case Lesson.Dodge:
                if (!health.IsAlive) return $"Dodge\nPress {reset} to reset the drill.";
                if (shotInFlight) return $"Dodge now\n{strafe}";
                if (attacking) return "Get ready\nWait for the shot to leave the dummy.";
                return $"Dodge\nPress {start} to start another shot.";
            case Lesson.Complete: return $"Training complete\nPress {start} to return to the practice entrance.";
            case Lesson.Free: return "";
            default: return string.Empty;
        }
    }

    string VisibleLessonHelp()
    {
        string prompt = LessonHelp();
        if (lesson == Lesson.Complete || shotInFlight || Time.time >= guidanceUntil) return prompt;
        int separator = prompt.IndexOf('\n');
        return separator < 0 ? guidance : prompt.Substring(0, separator + 1) + guidance;
    }

    void SetLesson(Lesson value)
    {
        lesson = value;
        guidanceUntil = 0;
        bool hasDummy = (int)lesson >= (int)Lesson.TakeHit;
        dummyTarget.SetActive(hasDummy);
        if (healthHud != null) healthHud.SetActive(hasDummy && lesson != Lesson.Free);
        fighterHud?.SetVisible(lesson == Lesson.Free);
        if (stationCues != null) stationCues.SetActive(lesson == Lesson.Free);
        roomIntroUntil = lesson == Lesson.Free && headset ? Time.time + 3f : 0f;
        lessonSign.transform.parent.gameObject.SetActive(lesson != Lesson.Free);
        lessonSign.text = LessonHelp();
        if (!headset) lessonSign.transform.parent.position = new Vector3(0, 2.3f, -.5f);
    }

    Text CreateLessonSign()
    {
        var sign = new GameObject("Training prompt", typeof(RectTransform));
        sign.transform.SetParent(headset ? view.transform : transform, false);
        sign.transform.localScale = Vector3.one * (headset ? .00125f : .004f);
        if (headset) sign.transform.localPosition = new Vector3(0f, .10f, 1.3f);
        sign.GetComponent<RectTransform>().sizeDelta = new Vector2(500, 90);
        sign.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        sign.GetComponent<Canvas>().sortingOrder = 8;
        if (headset)
        {
            var background = new GameObject("Prompt background", typeof(RectTransform)).AddComponent<Image>();
            background.transform.SetParent(sign.transform, false);
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
            background.color = new Color(.025f, .045f, .07f, .93f);
            background.raycastTarget = false;
        }
        var label = new GameObject("Prompt text", typeof(RectTransform)).AddComponent<Text>();
        label.transform.SetParent(sign.transform, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 26;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        label.color = Teal;
        label.gameObject.AddComponent<Outline>().effectColor = Color.black;
        return label;
    }

    void AddDummyModel(Transform target)
    {
        var source = Resources.Load<GameObject>("PracticeArt/PracticeCyborg");
        if (source == null) return;

        GameObject model = Instantiate(source, target);
        model.name = "Training cyborg";
        model.transform.localPosition = Vector3.down;
        Vector3 muzzlePoint = model.transform.TransformPoint(new Vector3(.19f, 1.65f, -1f));
        foreach (var mesh in model.GetComponentsInChildren<Renderer>())
        {
            if (!mesh.name.StartsWith("MuzzleMarker")) continue;
            if (mesh.bounds.center.z > target.position.z)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            muzzlePoint = mesh.bounds.center;
            mesh.enabled = false;
            break;
        }

        UsePracticeMaterials(model);
        dummy.enabled = false;
        var chargeLight = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        chargeLight.name = "Blaster charge light";
        chargeLight.transform.SetParent(target, false);
        chargeLight.transform.position = muzzlePoint;
        chargeLight.transform.localScale = Vector3.one * .08f;
        Destroy(chargeLight.GetComponent<Collider>());
        dummy = chargeLight.GetComponent<Renderer>();
        dummy.material = MakeMaterial(new Color(.95f, .48f, .14f));
        dummyMuzzle = chargeLight.transform;
    }

    void AddRoundModel()
    {
        var source = Resources.Load<GameObject>("PracticeArt/PracticeDart");
        if (source == null) return;

        GameObject model = Instantiate(source, shot);
        shot.localScale = Vector3.one;
        UsePracticeMaterials(model);
        shot.GetComponent<Renderer>().enabled = false;
        importedRound = true;
    }

    void UsePracticeMaterials(GameObject model)
    {
        var materials = new Dictionary<Material, Material>();
        foreach (var mesh in model.GetComponentsInChildren<Renderer>())
        {
            var slots = mesh.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                Material source = slots[i];
                if (source == null) continue;
                if (!materials.TryGetValue(source, out Material material))
                {
                    Color color = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") :
                        source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
                    material = MakeMaterial(color);
                    materials.Add(source, material);
                }
                slots[i] = material;
            }
            mesh.sharedMaterials = slots;
        }
    }

    IEnumerator FireShot()
    {
        bool scored = trial.IsRunning;
        attacking = true;
        dummyStatus = "Winding up";
        feedback.Warn(scored ? survival.Hand : dummy.transform.position);
        float tell = scored ? survival.BeginCast() : warningTime;
        if (!scored) dummy.material.color = new Color(1, .75f, .3f);
        yield return new WaitForSeconds(tell);
        Physics.SyncTransforms();
        Vector3 target = bodyCollider.bounds.center;
        if (scored)
        {
            survival.FinishCast();
            if (!survival.CanCast(target))
            {
                attacking = false;
                survival.StepAway(target);
                nextTrialShot = Time.time + .35f;
                yield break;
            }
            shot.position = survival.Hand;
            target = survival.LeadTarget(target, dash.IsDashing);
        }
        else
            shot.position = dummyMuzzle != null ? dummyMuzzle.position : dummy.transform.position;
        Vector3 toBody = target - shot.position;
        if (toBody.sqrMagnitude < .16f)
        {
            attacking = false;
            dummyStatus = "Too close";
            dummy.material.color = new Color(.95f, .48f, .14f);
            nextTrialShot = Time.time + 1.15f;
            Explain("Move away from the dummy so it can fire safely.");
            yield break;
        }
        Vector3 direction = toBody.normalized;
        Vector3 shotOrigin = shot.position;
        shotSideways = Vector3.Cross(Vector3.up, direction).normalized;
        shot.rotation = importedRound ? Quaternion.LookRotation(-direction) : Quaternion.FromToRotation(Vector3.up, direction);
        if (scored) survival.ShowShot(shot.position, direction, 0f);
        else shot.gameObject.SetActive(true);
        shotInFlight = true;
        dodgedAfterLaunch = false;
        watchingDodge = false;
        dodgeTravel = 0f;
        dummyStatus = "Shot incoming";
        bool landed = false;
        bool blocked = false;
        float distance = 0;
        float range = scored ? toBody.magnitude + .95f : 12f;
        float speed = scored ? survival.Speed : shotSpeed;
        while (distance < range)
        {
            float step = Mathf.Min(speed * Time.deltaTime, range - distance);
            Physics.SyncTransforms();
            bool hitPlayer;
            Vector3 impact;
            if (scored)
            {
                hitPlayer = survival.Hits(bodyCollider, shot.position, direction, step, out impact);
            }
            else
            {
                bool inside = (bodyCollider.ClosestPoint(shot.position) - shot.position).sqrMagnitude < .000001f;
                hitPlayer = bodyCollider.Raycast(new Ray(shot.position, direction), out RaycastHit hit, step) || inside;
                impact = inside ? shot.position : hit.point;
            }
            if (hitPlayer)
            {
                if (GuardHeld() && trial.TryBlock())
                {
                    blocked = true;
                    survival.FlashWard();
                    feedback.Confirm(impact);
                    Explain("Ward blocked the shot. No HP lost and no dodge scored.");
                    FighterCue("BLOCKED");
                    records.Observe(true, false, false, trial.Dodges);
                    break;
                }
                float before = health.CurrentHealth;
                bodyHurtbox.ApplyHit(hitDamage, impact);
                trial.RecordHit(before - health.CurrentHealth);
                if (!health.IsAlive)
                {
                    trial.RecordKO();
                    feedback.StopCountdown();
                }
                feedback.Hit(impact);
                landed = true;
                break;
            }
            shot.position += direction * step;
            distance += step;
            if (scored) survival.ShowShot(shot.position, direction, distance);
            yield return null;
        }
        if (scored) survival.EndShot();
        else
        {
            shot.gameObject.SetActive(false);
            dummy.material.color = new Color(.95f, .48f, .14f);
        }
        dummyStatus = blocked ? "Shot blocked" : landed ? "Hit connected" : "Shot missed";
        attacking = false;
        shotInFlight = false;
        if (landed && lesson == Lesson.TakeHit) SetLesson(Lesson.Heal);
        TrackDodgeDistance();
        watchingDodge = false;
        float sideClearance = Mathf.Abs(Vector3.Dot(bodyCollider.bounds.center - shotOrigin, shotSideways));
        float clearance = bodyCollider.radius + (scored ? PracticeSurvival.FireballRadius : .15f);
        bool clearedShot = !blocked && !landed && dodgedAfterLaunch &&
            dodgeTravel >= .65f && sideClearance >= clearance;
        if (trial.IsRunning)
        {
            if (clearedShot)
            {
                trial.RecordDodge();
                if (!trial.IsRunning) feedback.StopCountdown();
                FighterCue("FOCUS +1");
                records.Observe(false, false, trial.Result == PracticeTrialResult.Cleared, trial.Dodges);
                feedback.Confirm(dummy.transform.position);
            }
            else if (!landed && !blocked) Explain("A miss only counts after you dash away from the live shot.");
            if (trial.IsRunning)
            {
                survival.StepAway(bodyCollider.bounds.center);
                nextTrialShot = Time.time + survival.NextDelay();
            }
        }
        if (sandboxShot && lesson == Lesson.Dodge)
        {
            if (clearedShot)
            {
                SetLesson(Lesson.Complete);
                feedback.Confirm(rig.position + Vector3.up * .7f);
            }
            else if (health.IsAlive)
                Explain("Try again. Dash sideways after the shot launches.");
        }
        sandboxShot = false;
    }

    void OnHealthChanged()
    {
        float current = health.CurrentHealth;
        float damage = previousHealth - current;
        if (damage > 0)
        {
            trailingHealth = Mathf.Max(trailingHealth, previousHealth);
            hitText = "-" + damage.ToString("0") + " HP";
            hitUntil = Time.time + HitCueSeconds;
        }
        else if (current > previousHealth)
        {
            trailingHealth = current;
            hitUntil = 0;
        }
        previousHealth = current;
    }

    void OnGUI()
    {
        if (!initialized || observer == null) return;

        // fit the same layout in both wide and tall game views
        var oldMatrix = GUI.matrix;
        var oldColor = GUI.color;
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        float width = Screen.width / scale;
        float height = Screen.height / scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));

        if ((int)lesson >= (int)Lesson.TakeHit) DrawHealthCard();
        if ((int)lesson >= (int)Lesson.TakeHit) DrawDummyCard(width - 318);
        DrawControls(width, height);
        if (lesson != Lesson.Free || Time.time < guidanceUntil)
        {
            Panel(width * .5f - 245, 24, 470, 80);
            string[] lines = VisibleLessonHelp().Split('\n');
            Label(width * .5f - 226, 32, lines[0], 19, Teal);
            Label(width * .5f - 226, 65,
                lines.Length > 1 ? lines[1] : Time.time < guidanceUntil ? guidance : "", 15, Color.white);
        }
        if (lesson == Lesson.Free)
        {
            Panel(width * .5f - 240, height - 162, 470, 57);
            Label(width * .5f - 223, height - 154,
                comfort.VignetteEnabled && !trial.IsRunning ? $"Comfort | {comfort.HeightLabel}  (Up/Down)" : TrialLine(),
                18, IsLowTime() ? Amber : Teal);
            if (trial.IsRunning)
                Label(width * .5f - 223, height - 116, "G Ward   M Kit   Q Trade Focus", 14, Muted);
            else
            {
                if (GUI.Button(new Rect(width - 272, height - 153, 102, 32), "Save record")) SaveRecord();
                if (GUI.Button(new Rect(width - 160, height - 153, 112, 32), "Load record")) LoadRecord();
            }
        }
        if (!health.IsAlive)
        {
            float x = width * .5f - 144;
            float y = height * .5f - 40;
            Panel(x, y, 288, 80);
            Label(x + 20, y + 8, "Knocked out", 24, Impact);
            Label(x + 20, y + 44, "Press R to reset", 16, Color.white);
        }
        if (showHurtbox)
        {
            Vector3 p = observer.WorldToScreenPoint(bodyCollider.bounds.center + Vector3.up * .8f);
            if (p.z > 0)
                Label(p.x / scale - 55, (Screen.height - p.y) / scale, "BODY HURTBOX", 14, Teal);
        }

        GUI.matrix = oldMatrix;
        GUI.color = oldColor;
    }

    void SetUpHeadsetControls()
    {
        shotAction = new InputAction(binding: "<XRController>{LeftHand}/primaryButton");
        arenaDash = new InputAction(binding: "<XRController>{RightHand}/primaryButton");
        arenaDash.Enable();
        resetAction = new InputAction(binding: "<XRController>{RightHand}/secondaryButton");
        trialAction = new InputAction(binding: "<XRController>{LeftHand}/secondaryButton");
        blockAction = new InputAction(binding: "<XRController>{LeftHand}/gripPressed");
        healAction = new InputAction(binding: "<XRController>{RightHand}/gripPressed");
        tradeAction = new InputAction(type: InputActionType.Button, binding: "<XRController>{RightHand}/thumbstickClicked");
        tradeAction.AddBinding("<XRController>{RightHand}/{Primary2DAxisClick}");
        shotAction.Enable();
        resetAction.Enable();
        trialAction.Enable();
        blockAction.Enable();
        healAction.Enable();
        dashStick = new InputAction(binding: "<XRController>{LeftHand}/thumbstick");
        dashStick.Enable();
        tradeAction.Enable();
        fighterHud = new PracticeFighterHud(view);

        var hud = view.transform.Find("Health HUD");
        if (hud == null) return;
        healthHud = hud.gameObject;
        hud.localPosition = new Vector3(0f, .46f, 1.55f);
        var status = new GameObject("Practice status", typeof(RectTransform));
        status.transform.SetParent(hud, false);
        headsetStatus = status.AddComponent<Text>();
        headsetStatus.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        headsetStatus.fontSize = 22;
        headsetStatus.alignment = TextAnchor.MiddleCenter;
        headsetStatus.raycastTarget = false;
        headsetStatus.rectTransform.anchoredPosition = new Vector2(0, 46);
        headsetStatus.rectTransform.sizeDelta = new Vector2(480, 60);

        healCue = new GameObject("Heal amount", typeof(RectTransform)).AddComponent<Text>();
        healCue.transform.SetParent(hud, false);
        healCue.font = headsetStatus.font;
        healCue.alignment = TextAnchor.MiddleCenter;
        healCue.fontSize = 33;
        healCue.raycastTarget = false;
        healCue.rectTransform.sizeDelta = new Vector2(360, 56);
        healCue.enabled = false;
    }

    void FighterCue(string text)
    {
        fighterCue = text;
        fighterCueUntil = Time.time + 1.25f;
    }

    void UpdateFighterHud()
    {
        if (fighterHud == null) return;
        bool damaged = Time.time < hitUntil;
        string delta = Time.time < healUntil && !damaged ? $"+{healthRestored:0} HP" : "";
        string dashText = dash.IsDashing ? "DASH" : dash.CooldownRemaining > 0f
            ? $"{dash.CooldownRemaining:0.0}s" : trial.IsRunning && !trial.CanAffordDash ? "LOW" : "READY";
        string mode;
        string tip = "";
        string detail = "";
        switch (trial.Result)
        {
            case PracticeTrialResult.Running:
                mode = $"{survival.Name}  /  {Mathf.CeilToInt(trial.TimeLeft)}s  /  {trial.Dodges}/{PracticeTrialStats.DodgeGoal} DODGES";
                if (Time.time < fighterCueUntil) tip = fighterCue;
                else if (!attacking && Time.time < trialIntroUntil)
                    tip = "Watch for the fire ring  /  L grip blocks";
                break;
            case PracticeTrialResult.Cleared:
                mode = "TRIAL CLEARED";
                tip = Time.time < fighterCueUntil ? fighterCue : "B: return to practice";
                break;
            case PracticeTrialResult.KnockedOut:
                mode = "KNOCKED OUT";
                tip = "B: return to practice";
                break;
            case PracticeTrialResult.TimedOut:
                mode = "TIME UP";
                tip = "B: return to practice";
                break;
            default:
                mode = "";
                if (Time.time < guidanceUntil) tip = guidance;
                else if (Time.time < roomIntroUntil) tip = "Targets left  /  Console right";
                break;
        }

        if (recordsMenuOpen)
        {
            mode = "RECORDS  /  X SAVE  /  B LOAD  /  R STICK CLOSE";
            tip = records.Status;
            detail = records.StorageStatus;
        }
        else if (comfort.VignetteEnabled && !trial.IsRunning)
        {
            mode = $"COMFORT  /  {comfort.HeightLabel}";
            if (string.IsNullOrEmpty(tip)) tip = "L trigger + R stick: height";
        }
        else if (trial.IsRunning && !attacking && Time.time < trialIntroUntil &&
            Time.time + 2f > trialIntroUntil && Time.time >= fighterCueUntil)
            tip = "R grip: +25 HP  /  R click: Focus to kit";

        fighterHud.Refresh(health, trial, trailingHealth, dashText, mode, tip, detail, delta, damaged, IsLowTime());
    }

    void UpdateHeadsetHud()
    {
        if (lesson == Lesson.Free)
        {
            UpdateFighterHud();
            return;
        }
        if (headsetStatus == null) return;
        if ((int)lesson < (int)Lesson.TakeHit) return;
        float healAlpha = Mathf.Clamp01((healUntil - Time.time) / 1.25f);
        healCue.enabled = healAlpha > 0f;
        if (healCue.enabled)
        {
            healCue.text = $"+{healthRestored:0} HP";
            healCue.color = new Color(.38f, 1f, .67f, Mathf.Clamp01(healAlpha * 2f));
            healCue.rectTransform.anchoredPosition = new Vector2(220f, 52f + (1f - healAlpha) * 42f);
        }
        string next = health.IsAlive ? dummyStatus : "Knocked out";
        if (Time.time < hitUntil) next = hitText;
        headsetStatus.text = $"{health.CurrentHealth:0}/{health.MaxHealth:0} HP   |   {next}";
        headsetStatus.color = Time.time < hitUntil || !health.IsAlive ? Impact : healAlpha > 0f ? Teal : Color.white;
    }

    void DrawHealthCard()
    {
        Panel(24, 24, 354, 112);
        Label(40, 32, "PLAYER  /  HEALTH", 14, Teal);
        Label(40, 56, health.CurrentHealth.ToString("0") + " / " + health.MaxHealth.ToString("0"), 28,
            Time.time < hitUntil ? Impact : Color.white);
        if (lesson != Lesson.Free && Time.time < hitUntil)
            Label(236, 60, hitText, 20, Impact);
        else if (!health.IsAlive)
            Label(236, 60, "DOWN", 20, Impact);
        else if (Time.time < healUntil)
            Label(236, 60, $"+{healthRestored:0} HP", 20, Teal);

        float max = Mathf.Max(1f, health.MaxHealth);
        Bar(new Rect(40, 107, 322, 13), health.CurrentHealth / max, Teal, trailingHealth / max);
    }

    void DrawDummyCard(float x)
    {
        Panel(x, 24, 294, 86);
        Label(x + 16, 31, "PRACTICE DUMMY", 14, Muted);
        string status = lesson == Lesson.Free && dummyStatus == "Hit connected" ? "Ready" : dummyStatus;
        Color statusColor = Color.white;
        if (attacking) statusColor = Amber;
        else if (status == "Shot missed") statusColor = Teal;
        else if (status == "Hit connected") statusColor = Impact;
        Label(x + 16, 56, status, 22, statusColor);
    }

    void DrawControls(float width, float height)
    {
        Panel(24, height - 98, width - 48, 74);
        string status = dash.IsDashing ? "Dashing" : dash.CooldownRemaining > 0
            ? "Dash in " + dash.CooldownRemaining.ToString("0.0") + "s"
            : "Dash ready";
        if (lesson == Lesson.Dash || (int)lesson >= (int)Lesson.Dodge)
            Label(40, height - 93, status, 20, dash.CooldownRemaining > 0 ? Amber : Teal);
        if (lesson == Lesson.Heal)
        {
            if (GUI.Button(new Rect(width - 156, height - 84, 116, 42), "Use kit")) UseKit();
            return;
        }
        if (lesson == Lesson.Complete)
        {
            if (GUI.Button(new Rect(width - 286, height - 84, 120, 42), "Free practice")) UseShot();
            return;
        }
        if (lesson == Lesson.Free)
            Label(40, height - 56, "Space Dash   H Shot   W/S Move   A/D Turn   B Hurtbox   R Reset", 15, Muted);

        if (lesson == Lesson.Dash || (int)lesson >= (int)Lesson.Dodge)
            if (GUI.Button(new Rect(width - 404, height - 84, 108, 42), "Dash")) dash.TryDash();
        if (lesson == Lesson.Welcome || lesson == Lesson.TakeHit || (int)lesson >= (int)Lesson.Dodge)
            if (GUI.Button(new Rect(width - 286, height - 84, 120, 42),
                lesson == Lesson.Welcome ? "Begin" : "Test shot")) UseShot();
        if (lesson == Lesson.Welcome || lesson == Lesson.Dodge || lesson == Lesson.Free)
            if (GUI.Button(new Rect(width - 156, height - 84, 116, 42),
                lesson == Lesson.Welcome ? "Skip" : "Reset")) UseReset();
    }

    void Panel(float x, float y, float width, float height)
    {
        Fill(new Rect(x, y, width, height), new Color(.025f, .045f, .07f, .95f));
    }

    void Bar(Rect area, float value, Color color, float trail)
    {
        Fill(area, new Color(.18f, .25f, .3f));
        if (trail > 0) Fill(new Rect(area.x, area.y, area.width * Mathf.Clamp01(trail), area.height), Amber);
        Fill(new Rect(area.x, area.y, area.width * Mathf.Clamp01(value), area.height), color);
    }

    void Fill(Rect area, Color color)
    {
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void Label(float x, float y, string text, int size, Color color)
    {
        labelStyle ??= new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = size;
        labelStyle.normal.textColor = color;
        GUI.Label(new Rect(x, y, 900, 38), text, labelStyle);
    }


    Material MakeMaterial(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.color = color;
        return material;
    }

    void AddFloorCue(string title, Vector3 position, Color color)
    {
        var stripe = CreateBlock(title, position, new Vector3(1.45f, .012f, .09f), color);
        stripe.GetComponent<Collider>().enabled = false;
        stripe.transform.SetParent(stationCues.transform, true);
    }

    GameObject CreateBlock(string name, Vector3 position, Vector3 size, Color color)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(transform);
        block.transform.position = position;
        block.transform.localScale = size;
        block.GetComponent<Renderer>().material = MakeMaterial(color);
        return block;
    }

    void OnDestroy()
    {
        if (dash != null)
        {
            dash.AllowDash = null;
            dash.AdjustDestination = null;
            dash.DirectionOverride = null;
            dash.UseBoundInput = true;
        }
        shotAction?.Dispose();
        arenaDash?.Dispose();
        resetAction?.Dispose();
        trialAction?.Dispose();
        blockAction?.Dispose();
        healAction?.Dispose();
        dashStick?.Dispose();
        tradeAction?.Dispose();
        survival?.Dispose();
        feedback?.Dispose();
        fighterHud?.Dispose();
        if (health != null) health.OnHealthChanged.RemoveListener(OnHealthChanged);
    }
}

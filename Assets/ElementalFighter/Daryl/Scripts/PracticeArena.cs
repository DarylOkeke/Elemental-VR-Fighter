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
    InputAction shotAction;
    InputAction resetAction;
    Text headsetStatus;
    GameObject healthHud;
    Text lessonSign;
    Text trialHud;
    InputAction trialAction;
    InputAction blockAction;
    InputAction healAction;
    InputAction tradeAction;
    bool recordsMenuOpen;
    Renderer wardVisual;
    PracticeFeedback feedback;
    PracticeComfort comfort;
    PracticeConsole console;
    PracticeTeleport teleport;
    PracticeRange range;
    PracticeRecords records;
    PracticeTips tips;
    Lesson? pendingLesson;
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

    enum Lesson { Welcome, Dash, TakeHit, Reset, Dodge, Free }
    Lesson lesson;
    Renderer dummy;
    Transform shot;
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
        var floor = CreateBlock("Test floor", new Vector3(0, -.12f, 0), new Vector3(6, .2f, 11), new Color(.09f, .14f, .19f));
        for (int z = -4; z <= 4; z++)
            CreateBlock("Distance mark", new Vector3(0, .005f, z), new Vector3(4, .015f, .035f), new Color(.2f, .38f, .44f))
                .GetComponent<Collider>().enabled = false;

        var dummyObject = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        dummyObject.name = "Practice dummy";
        dummyObject.transform.SetParent(transform, false);
        dummyObject.transform.position = new Vector3(0, 1, 4);
        dummy = dummyObject.GetComponent<Renderer>();
        dummy.material = MakeMaterial(new Color(.95f, .48f, .14f));
        Destroy(dummyObject.GetComponent<Collider>());

        var shotObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shotObject.name = "Practice shot";
        shotObject.transform.SetParent(transform, false);
        shotObject.transform.localScale = Vector3.one * .18f;
        shotObject.GetComponent<Renderer>().material = MakeMaterial(new Color(1, .65f, .2f));
        Destroy(shotObject.GetComponent<Collider>());
        shot = shotObject.transform;
        shot.gameObject.SetActive(false);

        outline = new GameObject("Body hurtbox outline").AddComponent<LineRenderer>();
        outline.transform.SetParent(transform, false);
        outline.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        outline.material.color = new Color(.2f, .95f, .85f);
        outline.startWidth = .025f;
        outline.endWidth = .025f;
        outline.positionCount = 33;
        dash.AdjustDestination = ClampPracticeLane;
        lessonSign = CreateLessonSign();
        feedback = new PracticeFeedback(transform);
        wardVisual = CreateWard();
        records = gameObject.AddComponent<PracticeRecords>();
        records.Initialize(transform);
        comfort = gameObject.AddComponent<PracticeComfort>();
        comfort.Initialize(view, headset, observer);
        if (headset)
        {
            console = gameObject.AddComponent<PracticeConsole>();
            console.Initialize(trackingSpace, UseShot, StartTrial, UseReset, SaveRecord, LoadRecord);
            teleport = gameObject.AddComponent<PracticeTeleport>();
            teleport.Initialize(view, rig, floor.GetComponent<Collider>());
            range = gameObject.AddComponent<PracticeRange>();
            range.Initialize(trackingSpace, view.transform, message => Explain(message), feedback.Confirm);
            tips = gameObject.AddComponent<PracticeTips>();
            tips.Initialize(view.transform);
            tips.Add(new Vector3(.4f, 1.45f, -1.82f), 1.7f, "Travel between stations\nHold left trigger, aim at the floor, then release over the ring.");
            tips.Add(new Vector3(-.65f, 1.44f, -2.47f), 1.25f, "Practice console\nTouch a panel button with the left controller tip.");
            tips.Add(new Vector3(-1.5f, 1.40f, .82f), 1.25f, "Baton\nHold right trigger near the grip. Release to rack it.");
            tips.Add(new Vector3(-.8f, 1.73f, 1.78f), 1.20f, "Rail plate\nStrike it sideways, then watch the travel gauge.");
            tips.Add(new Vector3(1.6f, 1.73f, 1.78f), 1.20f, "Orb feeder\nStrike it to launch an orb. Let the feeder refill between launches.");
        }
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
            console.Tick(lesson == Lesson.Free && !trial.IsRunning, !dash.IsDashing && !recordsMenuOpen);
        if (teleport != null)
            teleport.Tick(lesson == Lesson.Free && trial.Result == PracticeTrialResult.Ready &&
                !dash.IsDashing && !recordsMenuOpen && health.IsAlive);
        if (range != null)
            range.Tick(lesson == Lesson.Free && trial.Result == PracticeTrialResult.Ready &&
                !dash.IsDashing && !recordsMenuOpen && health.IsAlive, Time.deltaTime);
        if (tips != null) tips.Tick(lesson == Lesson.Free && trial.Result == PracticeTrialResult.Ready);
        wardVisual.enabled = trial.IsRunning && GuardHeld() && trial.Ward >= PracticeTrialStats.BlockCost;
        if (dash.IsDashing && !wasDashing)
            feedback.Confirm(rig.position + Vector3.up * .4f);
        bool cooling = dash.CooldownRemaining > 0f;
        if (dashWasCooling && !cooling && health.IsAlive)
            feedback.Confirm(rig.position + Vector3.up * .7f);
        wasDashing = dash.IsDashing;
        dashWasCooling = cooling;

        if (watchingDash && !dash.IsDashing)
        {
            watchingDash = false;
            if (lesson == Lesson.Dash && Vector3.Distance(dashStart, rig.position) > .25f)
                OfferLesson(Lesson.TakeHit);
        }

        if (lessonSign != null && lessonSign.gameObject.activeInHierarchy)
            lessonSign.text = Time.time < guidanceUntil ? guidance : LessonHelp();

        if (headset)
        {
            if (recordsHandled)
            {
                UpdateHeadsetHud();
                return;
            }

            if (shotAction.WasPressedThisFrame()) UseShot();
            if (resetAction.WasPressedThisFrame()) UseReset();
            PollSkipHold();
            if (trialAction.WasPressedThisFrame()) StartTrial();
            if (healAction.WasPressedThisFrame()) UseKit();
            if (tradeAction.WasPressedThisFrame()) TradeFocus();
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
        position.x = Mathf.Clamp(position.x, -2.65f, 2.65f);
        position.z = Mathf.Clamp(position.z, -5f, 5f);
        return position;
    }

    void LateUpdate()
    {
        if (!initialized) return;
        if (lessonSign != null && lessonSign.gameObject.activeInHierarchy)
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
        attacking = false;
        watchingDash = false;
        sandboxShot = false;
        shotInFlight = false;
        dodgedAfterLaunch = false;
        shot.gameObject.SetActive(false);
        dummyStatus = "Ready";
        dummy.material.color = new Color(.95f, .48f, .14f);
        dash.ResetDash();
        rig.position = new Vector3(0, 0, -3);
        if (!headset) view.transform.localRotation = Quaternion.identity;
        health.ResetHealth();
        trailingHealth = health.CurrentHealth;
        hitUntil = 0;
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

    void SkipTraining()
    {
        Restart();
        SetLesson(Lesson.Free);
        Explain("Training skipped. The full practice controls are available.");
    }

    bool CanDash()
    {
        if (!initialized) return false;
        if (recordsMenuOpen) return false;
        if (pendingLesson.HasValue) return Explain("Read the new lesson, then continue.");
        if (lesson == Lesson.Welcome) return Explain("Start training before you dash.");
        if (lesson == Lesson.TakeHit) return Explain("Stay in the lane for the hit. Press the shot button.");
        if (lesson == Lesson.Reset) return Explain("Reset to full health before trying the dodge.");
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
        }
        return true;
    }

    void UseShot()
    {
        if (pendingLesson.HasValue)
        {
            SetLesson(pendingLesson.Value);
            return;
        }
        if (lesson == Lesson.Welcome)
        {
            SetLesson(Lesson.Dash);
            feedback.Confirm(lessonSign.transform.position);
            return;
        }
        if (lesson == Lesson.Dash) { Explain("Finish your first dash to unlock the dummy."); return; }
        if (lesson == Lesson.Reset) { Explain("Reset first so you can take the next trial at full health."); return; }
        if (trial.IsRunning) { Explain("The trial fires on its own. Watch the dummy."); return; }
        if (TrialEnded()) { Explain("Reset for free practice, or start a fresh trial."); return; }
        if (attacking) { Explain("Let this shot finish before firing another."); return; }
        if (!health.IsAlive) { Explain("Reset to get back on your feet."); return; }
        sandboxShot = lesson == Lesson.Dodge;
        StartCoroutine(FireShot());
    }

    void UseReset()
    {
        if (pendingLesson.HasValue) { Explain("Continue into the new lesson first."); return; }
        if (lesson == Lesson.Welcome)
        {
            SetLesson(Lesson.Free);
            return;
        }
        if (lesson == Lesson.Dash || lesson == Lesson.TakeHit)
        {
            Explain("Finish the first dash and take a hit to unlock reset.");
            return;
        }
        bool unlockDodge = lesson == Lesson.Reset;
        Restart();
        feedback.Confirm(rig.position + Vector3.up * .5f);
        if (unlockDodge) OfferLesson(Lesson.Dodge);
    }

    void StartTrial()
    {
        if (lesson != Lesson.Free) { Explain("Finish training or skip it before the trial."); return; }
        if (trial.IsRunning) { Explain("Finish this trial or reset to leave it."); return; }
        Restart();
        trial.StartRun();
        nextTrialShot = Time.time + 1f;
        feedback.Confirm(rig.position + Vector3.up * .5f);
        Explain("Survival trial. Dodge four shots before time runs out.");
    }

    void UpdateTrial()
    {
        if (!trial.IsRunning) return;
        trial.Tick(Time.deltaTime);
        if (TrialEnded())
        {
            StopAllCoroutines();
            shot.gameObject.SetActive(false);
            shotInFlight = attacking = false;
            dummyStatus = "Time expired";
            feedback.Warn(dummy.transform.position);
        }
        else if (!attacking && Time.time >= nextTrialShot)
        {
            StartCoroutine(FireShot());
        }
    }

    bool TrialEnded()
    {
        return trial.Result != PracticeTrialResult.Ready && !trial.IsRunning;
    }

    string TrialLine()
    {
        if (trial.Result == PracticeTrialResult.Ready) return "Survival trial  |  " + (headset ? "Y: start" : "T: start");
        string counters = $"Stamina {trial.Stamina:0}   Ward {trial.Ward:0}   Kits {trial.RepairKits}   Focus {trial.Focus}";
        string outcome = trial.IsRunning ? "Survive" : trial.Result == PracticeTrialResult.Cleared
            ? "Cleared" : trial.Result == PracticeTrialResult.KnockedOut ? "Knocked out" : "Time expired";
        return $"{outcome}  {trial.TimeLeft:0}s  |  Dodges {trial.Dodges}/{PracticeTrialStats.DodgeGoal}\n{counters}";
    }

    bool GuardHeld()
    {
        return headset ? blockAction.IsPressed() : Keyboard.current?.gKey.isPressed == true;
    }

    void UseKit()
    {
        if (!trial.IsRunning) { Explain("Kits are available during a survival run."); return; }
        if (health.CurrentHealth >= health.MaxHealth) { Explain("You're at full health. Save the kit."); return; }
        if (!trial.TryUseKit(true)) { Explain("No kits. Earn Focus by dodging, then trade it for one."); return; }
        health.Heal(25f);
        feedback.Confirm(rig.position + Vector3.up * .6f);
        Explain("Repair kit used. Recover 25 HP, up to full.");
    }

    void TradeFocus()
    {
        if (!trial.IsRunning) { Explain("Start a survival run before trading Focus."); return; }
        if (trial.RepairKits >= PracticeTrialStats.MaxKits) { Explain("Your kit pouch is full."); return; }
        if (!trial.TryTradeFocus()) { Explain("Dodge a live shot to earn Focus first."); return; }
        feedback.Confirm(rig.position + Vector3.up * .6f);
        Explain("Traded one Focus for a repair kit.");
        records.Observe(false, true, false, trial.Dodges);
    }

    Renderer CreateWard()
    {
        var ward = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ward.name = "Ward marker";
        ward.transform.SetParent(view.transform, false);
        ward.transform.localPosition = new Vector3(0, -.32f, .72f);
        ward.transform.localScale = new Vector3(.42f, .035f, .045f);
        Destroy(ward.GetComponent<Collider>());
        var renderer = ward.GetComponent<Renderer>();
        renderer.material = MakeMaterial(new Color(.15f, .66f, .96f));
        renderer.enabled = false;
        return renderer;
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
        string start = headset ? "A" : "H";
        string reset = headset ? "B" : "R";
        string move = headset ? "X" : "Space";
        if (pendingLesson.HasValue)
        {
            string resume = $" Press {start} to continue.";
            switch (pendingLesson.Value)
            {
                case Lesson.TakeHit: return "Unlocked: read a hit\nThe dummy helps you learn what a hit looks like." + resume;
                case Lesson.Reset: return "Unlocked: reset\nThe recovery point puts you back in shape." + resume;
                case Lesson.Dodge: return "Unlocked: dodge drill\nA live shot gives you a timing challenge." + resume;
            }
        }
        switch (lesson)
        {
            case Lesson.Welcome: return $"Training room\n{start}: Begin   {reset}: Free practice";
            case Lesson.Dash: return $"1 / Dash\nFace down the lane and press {move}.";
            case Lesson.TakeHit: return $"2 / Read a hit\nPress {start} and stay still. Watch your health.";
            case Lesson.Reset: return $"3 / Reset\nPress {reset} to return to spawn at full health.";
            case Lesson.Dodge: return $"Dodge drill\n{start} fires. When the shot leaves, turn sideways and press {move}.";
            default: return string.Empty;
        }
    }

    void OfferLesson(Lesson next)
    {
        pendingLesson = next;
        guidanceUntil = 0;
        Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < .01f) forward = rig.forward;
        lessonSign.transform.parent.position = view.transform.position + forward.normalized * 1.6f;
        lessonSign.transform.parent.gameObject.SetActive(true);
        lessonSign.text = LessonHelp();
    }

    void SetLesson(Lesson value)
    {
        pendingLesson = null;
        lesson = value;
        guidanceUntil = 0;
        bool hasDummy = (int)lesson >= (int)Lesson.TakeHit;
        dummy.gameObject.SetActive(hasDummy);
        if (healthHud != null) healthHud.SetActive(hasDummy);
        lessonSign.transform.parent.gameObject.SetActive(lesson != Lesson.Free);
        lessonSign.text = LessonHelp();
        // keep each prompt next to the part of the lane it teaches
        float z = lesson == Lesson.TakeHit || lesson == Lesson.Dodge ? 3.6f : -.5f;
        lessonSign.transform.parent.position = new Vector3(0, 1.7f, z);
    }

    Text CreateLessonSign()
    {
        var sign = new GameObject("Training prompt", typeof(RectTransform));
        sign.transform.SetParent(transform, false);
        sign.transform.localScale = Vector3.one * .004f;
        sign.GetComponent<RectTransform>().sizeDelta = new Vector2(500, 90);
        sign.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        sign.GetComponent<Canvas>().sortingOrder = 8;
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

    IEnumerator FireShot()
    {
        attacking = true;
        dummyStatus = "Winding up";
        feedback.Warn(dummy.transform.position);
        dummy.material.color = new Color(1, .75f, .3f);
        yield return new WaitForSeconds(warningTime);
        shot.position = dummy.transform.position;
        Vector3 toBody = bodyCollider.bounds.center - shot.position;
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
        shot.gameObject.SetActive(true);
        shotInFlight = true;
        dodgedAfterLaunch = false;
        dummyStatus = "Shot incoming";
        bool landed = false;
        bool blocked = false;
        float distance = 0;
        while (distance < 12)
        {
            float step = shotSpeed * Time.deltaTime;
            // check the real hurtbox before advancing the test shot
            Physics.SyncTransforms();
            if (bodyCollider.Raycast(new Ray(shot.position, direction), out RaycastHit hit, step))
            {
                if (GuardHeld() && trial.TryBlock())
                {
                    blocked = true;
                    feedback.Confirm(hit.point);
                    Explain("Ward blocked the shot. No HP lost and no dodge scored.");
                    records.Observe(true, false, false, trial.Dodges);
                    break;
                }
                float before = health.CurrentHealth;
                bodyHurtbox.ApplyHit(hitDamage, hit.point);
                trial.RecordHit(before - health.CurrentHealth);
                if (!health.IsAlive) trial.RecordKO();
                feedback.Hit(hit.point);
                landed = true;
                break;
            }
            shot.position += direction * step;
            distance += step;
            yield return null;
        }
        shot.gameObject.SetActive(false);
        dummy.material.color = new Color(.95f, .48f, .14f);
        dummyStatus = blocked ? "Shot blocked" : landed ? "Hit connected" : "Shot missed";
        attacking = false;
        shotInFlight = false;
        if (landed && lesson == Lesson.TakeHit) OfferLesson(Lesson.Reset);
        bool clearedShot = !blocked && !landed && dodgedAfterLaunch && Vector3.Distance(dodgeStart, rig.position) > .25f;
        if (trial.IsRunning)
        {
            if (clearedShot)
            {
                trial.RecordDodge();
                records.Observe(false, false, trial.Result == PracticeTrialResult.Cleared, trial.Dodges);
                feedback.Confirm(dummy.transform.position);
            }
            else if (!landed && !blocked) Explain("A miss only counts after you dash away from the live shot.");
            nextTrialShot = Time.time + 1.1f;
        }
        if (sandboxShot && lesson == Lesson.Dodge)
        {
            if (clearedShot)
            {
                SetLesson(Lesson.Free);
                Explain("Dodge cleared. Free practice unlocked.");
            }
            else Explain(landed ? "That hit. Reset, then dash sideways after launch."
                : "Wait until the shot launches, then dodge to clear the drill.");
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
            string[] lines = LessonHelp().Split('\n');
            Label(width * .5f - 226, 32, lines[0], 19, Teal);
            Label(width * .5f - 226, 65,
                Time.time < guidanceUntil ? guidance : lines.Length > 1 ? lines[1] : "", 15, Color.white);
        }
        if (lesson == Lesson.Free)
        {
            Panel(width * .5f - 240, height - 162, 470, 57);
            Label(width * .5f - 223, height - 154,
                comfort.VignetteEnabled ? $"Comfort | {comfort.HeightLabel}  (Up/Down)" : TrialLine(), 18, Teal);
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
        shotAction = new InputAction(binding: "<XRController>{RightHand}/primaryButton");
        resetAction = new InputAction(binding: "<XRController>{RightHand}/secondaryButton");
        trialAction = new InputAction(binding: "<XRController>{LeftHand}/secondaryButton");
        blockAction = new InputAction(binding: "<XRController>{LeftHand}/gripPressed");
        healAction = new InputAction(binding: "<XRController>{RightHand}/gripPressed");
        tradeAction = new InputAction(binding: "<XRController>{RightHand}/thumbstickClicked");
        shotAction.Enable();
        resetAction.Enable();
        trialAction.Enable();
        blockAction.Enable();
        healAction.Enable();
        tradeAction.Enable();

        var hud = view.transform.Find("Health HUD");
        if (hud == null) return;
        healthHud = hud.gameObject;
        var status = new GameObject("Practice status", typeof(RectTransform));
        status.transform.SetParent(hud, false);
        headsetStatus = status.AddComponent<Text>();
        headsetStatus.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        headsetStatus.fontSize = 22;
        headsetStatus.alignment = TextAnchor.MiddleCenter;
        headsetStatus.raycastTarget = false;
        headsetStatus.rectTransform.anchoredPosition = new Vector2(0, 46);
        headsetStatus.rectTransform.sizeDelta = new Vector2(480, 60);

        var trialLabel = new GameObject("Trial status", typeof(RectTransform));
        trialLabel.transform.SetParent(hud, false);
        trialHud = trialLabel.AddComponent<Text>();
        trialHud.font = headsetStatus.font;
        trialHud.fontSize = 22;
        trialHud.alignment = TextAnchor.UpperCenter;
        trialHud.raycastTarget = false;
        trialHud.color = Teal;
        trialHud.rectTransform.anchoredPosition = new Vector2(0, -52);
        trialHud.rectTransform.sizeDelta = new Vector2(580, 80);
    }

    void UpdateHeadsetHud()
    {
        if (headsetStatus == null) return;
        if ((int)lesson < (int)Lesson.TakeHit) return;
        if (recordsMenuOpen)
        {
            headsetStatus.text = "Practice records\nA: save  |  B: load  |  R stick: close";
            headsetStatus.color = Color.white;
            trialHud.text = records.Status + "\n" + records.StorageStatus;
            return;
        }

        string next = health.IsAlive ? dummyStatus : "Knocked out";
        if (Time.time < hitUntil) next = hitText;
        string dashStatus = dash.IsDashing ? "Dashing" : dash.CooldownRemaining > 0f
            ? $"Dash {dash.CooldownRemaining:0.0}s"
            : "Dash ready";
        string controls = lesson == Lesson.Free || lesson == Lesson.Dodge
            ? $"{dashStatus}   X: dash   A: shot   B: reset"
            : lesson == Lesson.TakeHit ? "A: test shot" : "B: reset";
        if (pendingLesson.HasValue) controls = "A: continue to the next lesson";
        if (trial.IsRunning) controls = "X Dash  |  L Grip Ward  |  R Grip Kit  |  R Stick Trade";
        if (Time.time < guidanceUntil) controls = guidance;
        headsetStatus.text = $"{health.CurrentHealth:0}/{health.MaxHealth:0} HP   |   {next}\n{controls}";
        headsetStatus.color = Time.time < hitUntil || !health.IsAlive ? Impact : Color.white;
        trialHud.text = comfort.VignetteEnabled && !trial.IsRunning
            ? $"Comfort on | {comfort.HeightLabel}\nRight stick: adjust height"
            : lesson == Lesson.Free ? TrialLine() +
                (trial.IsRunning ? "" : "\nR stick: records") : string.Empty;
    }

    void DrawHealthCard()
    {
        Panel(24, 24, 354, 112);
        Label(40, 32, "PLAYER  /  HEALTH", 14, Teal);
        Label(40, 56, health.CurrentHealth.ToString("0") + " / " + health.MaxHealth.ToString("0"), 28, Color.white);
        if (Time.time < hitUntil)
            Label(236, 60, hitText, 20, Impact);
        else if (!health.IsAlive)
            Label(236, 60, "DOWN", 20, Impact);

        float max = Mathf.Max(1f, health.MaxHealth);
        Bar(new Rect(40, 107, 322, 13), health.CurrentHealth / max, Teal, trailingHealth / max);
    }

    void DrawDummyCard(float x)
    {
        Panel(x, 24, 294, 86);
        Label(x + 16, 31, "PRACTICE DUMMY", 14, Muted);
        Color statusColor = Color.white;
        if (attacking) statusColor = Amber;
        else if (dummyStatus == "Shot missed") statusColor = Teal;
        else if (dummyStatus == "Hit connected") statusColor = Impact;
        Label(x + 16, 56, dummyStatus, 22, statusColor);
    }

    void DrawControls(float width, float height)
    {
        Panel(24, height - 98, width - 48, 74);
        string status = dash.IsDashing ? "Dashing" : dash.CooldownRemaining > 0
            ? "Dash in " + dash.CooldownRemaining.ToString("0.0") + "s"
            : "Dash ready";
        if (lesson == Lesson.Dash || (int)lesson >= (int)Lesson.Dodge)
            Label(40, height - 93, status, 20, dash.CooldownRemaining > 0 ? Amber : Teal);
        if (pendingLesson.HasValue)
        {
            if (GUI.Button(new Rect(width - 286, height - 84, 120, 42), "Continue")) UseShot();
            return;
        }
        if (lesson == Lesson.Free)
            Label(40, height - 56, "Space Dash   H Shot   W/S Move   A/D Turn   B Hurtbox   R Reset", 15, Muted);

        if (lesson == Lesson.Dash || (int)lesson >= (int)Lesson.Dodge)
            if (GUI.Button(new Rect(width - 404, height - 84, 108, 42), "Dash")) dash.TryDash();
        if (lesson == Lesson.Welcome || lesson == Lesson.TakeHit || (int)lesson >= (int)Lesson.Dodge)
            if (GUI.Button(new Rect(width - 286, height - 84, 120, 42),
                lesson == Lesson.Welcome ? "Begin" : "Test shot")) UseShot();
        if (lesson == Lesson.Welcome || (int)lesson >= (int)Lesson.Reset)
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
        }
        shotAction?.Dispose();
        resetAction?.Dispose();
        trialAction?.Dispose();
        blockAction?.Dispose();
        healAction?.Dispose();
        tradeAction?.Dispose();
        feedback?.Dispose();
        if (health != null) health.OnHealthChanged.RemoveListener(OnHealthChanged);
    }
}



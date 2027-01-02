using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Third-person character: walk, run, sprint, crouch, climb (see Climb.cs), cover (see Cover.cs), pistol (see Gun.cs). Solid things stop it (CharacterController).
// Phone controls and the screen display are in Hud.cs.
// Computer: WASD move, mouse drag looks, Alt walks slowly, Shift sprints, C crouches, Space climbs, Q takes cover, hold G to throw a grenade, V flies the drone (M marks),
// E aims, F fires, R reloads.
[RequireComponent(typeof(CharacterController))]
public partial class Player : MonoBehaviour
{
    public Camera cam;
    public AnimationClip[] clips;   // idle, walk, jog, sprint, crouch idle, crouch walk

    const float StandHeight = 1.8f, CrouchHeight = 1.2f;
    const float WalkSpeed = 1.6f, JogSpeed = 3.8f, SprintSpeed = 5.6f, CrouchSpeed = 1.2f;
    public float[] strides;    // ground speed each walking clip was captured at (measured in the editor)
    int walkClip = 1;          // which way he is stepping while aiming
    bool Stepping(int i) => i < 6 || i >= clips.Length - 3;

    public static bool Frozen;   // set when caught
    public bool Crouched => crouched;
    public float Speed { get; private set; }

    CharacterController body;
    PlayableGraph graph;
    public LegData[] legs;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] playables;
    float[] weights;
    float yaw, pitch = 12, fall, speed, distance = 3.2f;
    bool crouched;

    void Start()
    {
        // In a browser, leave the pace to the screen's own refresh: forcing a rate there makes it stutter.
        if (Application.platform != RuntimePlatform.WebGLPlayer) Application.targetFrameRate = 60;
        body = GetComponent<CharacterController>();
        yaw = transform.eulerAngles.y;
        var animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        graph = PlayableGraph.Create("player");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mixer = AnimationMixerPlayable.Create(graph, clips.Length);
        playables = new AnimationClipPlayable[clips.Length];
        weights = new float[clips.Length];
        for (int i = 0; i < clips.Length; i++)
        {
            playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
            graph.Connect(playables[i], 0, mixer, i);
        }
        weights[0] = 1; mixer.SetInputWeight(0, 1);
        AnimationPlayableOutput.Create(graph, "out", animator).SetSourcePlayable(mixer);
        graph.Play();
        animator.applyRootMotion = false;
        MeasureStrides();
        // Testing: open the page with ?climbtest to start facing the back wall.
        GunStart();
        HudStart();
        // Testing: add "slow" to the address to watch a move in slow motion.
        if (Application.absoluteURL.Contains("slow")) Time.timeScale = 0.06f;
        BoomStart();
        DroneStart();
        WoundStart();
        MissionStart();
        SwimStart();
        HarbourStart();
        PaceStart();
        if (Application.absoluteURL.Contains("pooltest")) PoolTest();
        if (Application.absoluteURL.Contains("casetest")) CaseTest();
        if (Application.absoluteURL.Contains("cartest")) CarTest();
        // ?covertest starts in front of the low garden wall.
        bool atWall = Application.absoluteURL.Contains("climbtest"), atLowWall = Application.absoluteURL.Contains("covertest");
        if (Application.absoluteURL.Contains("guntest")) GunTest();
        if (Application.absoluteURL.Contains("boomtest")) BoomTest();
        if (Application.absoluteURL.Contains("dronetest")) DroneTest();
        if (atWall || atLowWall)
        {
            body.enabled = false;
            transform.position = atLowWall ? new Vector3(9, 0.05f, -11) : new Vector3(-6, 0.05f, -17.2f);
            transform.rotation = Quaternion.Euler(0, 180, 0);
            yaw = 180;
            body.enabled = true;
            // No guard, and a work light so the body can be seen.
            foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
            var lamp = new GameObject("work light").AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 14; lamp.intensity = 14;
            lamp.transform.position = atLowWall ? new Vector3(11, 3.2f, -9) : new Vector3(-4, 3.2f, -14.5f);
        }
    }

    // ?pooltest: no guard, on the deck beside the deep end, facing the water.
    void PoolTest()
    {
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
        body.enabled = false;
        transform.position = new Vector3(pool.y + 1.6f, 0.2f, -2.5f);
        transform.rotation = Quaternion.Euler(0, 270, 0);
        yaw = 270; pitch = 24;
        body.enabled = true;
    }

    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

    void Update()
    {
        if (!Reading && !Deciding && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))) Pause(!Paused);
        if (Paused) { ReadControls(); return; }
        PaceUpdate();
        BoomUpdate();
        MissionUpdate();
        BrushUpdate();
        WoundUpdate();
        if (Frozen) { DroneBack(); ReadControls(); Speed = 0; if (!Dead) Animate(0); return; }
        Vector2 stick = ReadControls();
        if (Paused) return;
        Vector2 keys = Vector2.zero;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) keys.y += 1;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) keys.y -= 1;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) keys.x += 1;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) keys.x -= 1;
        if (keys != Vector2.zero) stick = keys.normalized * (Input.GetKey(KeyCode.LeftAlt) ? 0.45f : 1);
        if (Input.GetKeyDown(KeyCode.X)) { if (Driving) GetOut(); else GetIn(); }
        if (Driving) { queuedShot = false; DriveUpdate(stick); return; }
        CarNear();
        if (WaterUpdate(stick))
        {
            if (Input.GetKeyDown(KeyCode.C)) CrouchPressed();
            if (Input.GetKeyDown(KeyCode.Space)) ClimbPressed();
            queuedShot = false;
            return;
        }
        if (Input.GetKeyDown(KeyCode.C)) CrouchPressed();
        if (Input.GetKeyDown(KeyCode.Q)) CoverPressed();
        if (Input.GetKeyDown(KeyCode.Space) && !inCover) ClimbPressed();
        if (Input.GetKeyDown(KeyCode.G)) GrenadeDown();
        if (Input.GetKeyUp(KeyCode.G)) GrenadeUp();
        if (Input.GetKeyDown(KeyCode.V)) DroneToggle();
        if (Input.GetKeyDown(KeyCode.M)) DroneMark();
        if (droneOut) { DroneUpdate(stick, lift); return; }
        if (readying || throwTime >= 0) { ThrowUpdate(); return; }
        if (Input.GetKeyDown(KeyCode.E)) AimPressed();
        if (Input.GetKeyDown(KeyCode.F)) Press(Act.Fire);
        if (queuedShot && (!aiming || Fire())) queuedShot = false;
        if (Input.GetKeyDown(KeyCode.R)) Reload();
        canClimb = climb == Climb.None && !inCover && !aiming && body.enabled && FindLedge(out ahead);
        canCover = climb == Climb.None && !inCover && !aiming && body.enabled && FindCover(out coverAhead);
        if (Time.time > nextReport) { nextReport = Time.time + 3; Report(); }
        if (climb != Climb.None) { ClimbUpdate(stick); return; }
        if (inCover) { CoverUpdate(stick); return; }
        if (aiming) { AimUpdate(stick); return; }

        float push = stick.magnitude, want = 0;
        if (push > 0.1f)
        {
            if (crouched) want = CrouchSpeed * Mathf.Min(1, push * 1.4f);
            else if (sprinting || Input.GetKey(KeyCode.LeftShift)) want = SprintSpeed;
            else want = push < 0.6f ? WalkSpeed : JogSpeed;
        }
        speed = Mathf.MoveTowards(speed, want * Drag, 8 * Time.deltaTime);
        if (push > 0.1f)
        {
            var dir = Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-12 * Time.deltaTime));
        }
        fall = body.isGrounded ? -2 : fall - 9.81f * Time.deltaTime;
        var before = transform.position;
        body.Move((transform.forward * speed + Vector3.up * fall) * Time.deltaTime);
        var moved = transform.position - before; moved.y = 0;
        Speed = Time.deltaTime > 0 ? moved.magnitude / Time.deltaTime : 0;
        act = -1;
        Falling();
        if (standAt > 0 && Time.time > standAt) { standAt = -1; if (crouched) ToggleCrouch(); }
        Animate(Speed);
    }

    float nextReport = 2;
    string blocker = "";   // what is pulling the camera in, for tests

    // Where the body really is, for automated tests (visible in the browser console).
    void Report()
    {
        var a = GetComponent<Animator>();
        float Y(HumanBodyBones b) => a.GetBoneTransform(b).position.y - transform.position.y;
        Debug.Log($"POSE root={transform.position} speed={speed:F1} crouched={crouched} climb={climb} canClimb={canClimb} cover={inCover} canCover={canCover} hiddenBehind={inCover && Physics.Linecast(transform.position - coverNormal * 6 + Vector3.up * 1.65f, transform.position + Vector3.up * 0.85f, Solid)} head={Y(HumanBodyBones.Head):F2} hips={Y(HumanBodyBones.Hips):F2} foot={Y(HumanBodyBones.LeftFoot):F2} knee={Y(HumanBodyBones.LeftLowerLeg):F2} cam={cam.transform.position - transform.position} blocker={blocker}");
    }

    void CrouchPressed()
    {
        if (climb != Climb.None) return;
        if (inCover) LeaveCover();
        if (swimming) { diving = !diving && breath > 0.2f; return; }
        ToggleCrouch();
    }

    void ClimbPressed()
    {
        if (climb == Climb.Hang) Drop();
        else StartClimb();
    }

    void ToggleCrouch()
    {
        // Only stand up if there is room above.
        if (crouched && Physics.CheckCapsule(transform.position + Vector3.up * 1.0f, transform.position + Vector3.up * (StandHeight - body.radius),
                body.radius * 0.9f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore)) return;
        crouched = !crouched;
        body.height = crouched ? CrouchHeight : StandHeight;
        body.center = Vector3.up * (body.height / 2);
    }

    // Blend by the speed actually travelled, so pushing against a wall does not run on the spot.
    int act = -1;              // a one-off move (climbing), and how far through it we are
    float actTime;
    float[] moves;             // how much of each one-off move is showing

    void Animate(float real)
    {
        var target = new float[clips.Length];
        if (crouched) { float k = Mathf.Clamp01(real / CrouchSpeed); target[4] = 1 - k; target[5] = k; }
        else if (real < WalkSpeed) { float k = real / WalkSpeed; target[0] = 1 - k; target[walkClip] = k; }
        else if (real < JogSpeed) { float k = (real - WalkSpeed) / (JogSpeed - WalkSpeed); target[1] = 1 - k; target[2] = k; }
        else { float k = Mathf.Clamp01((real - JogSpeed) / (SprintSpeed - JogSpeed)); target[2] = 1 - k; target[3] = k; }
        for (int i = 0; i < clips.Length; i++)
        {
            weights[i] = Mathf.MoveTowards(weights[i], target[i], 5 * Time.deltaTime);
            mixer.SetInputWeight(i, weights[i]);
            if (Stepping(i) && playables[i].GetTime() > clips[i].length) playables[i].SetTime(playables[i].GetTime() % clips[i].length);
        }
        float total = 0; for (int i = 0; i < clips.Length; i++) if (Stepping(i)) total += weights[i];
        if (act >= 0 && act < clips.Length) { playables[act].SetSpeed(0); playables[act].SetTime(actTime * clips[act].length); }
        if (moves == null) moves = new float[clips.Length];
        float shown = 0;
        for (int i = 6; i < clips.Length - 3; i++) { moves[i] = Mathf.MoveTowards(moves[i], i == act ? 1 : 0, 6 * Time.deltaTime); shown += moves[i]; }
        for (int i = 0; i < clips.Length; i++)
            mixer.SetInputWeight(i, Stepping(i) ? weights[i] / Mathf.Max(total, 0.001f) * Mathf.Max(0, 1 - shown) : moves[i] / Mathf.Max(shown, 1));
        float span = 0, share = 0;   // ground covered by one stride of the mix now showing
        for (int i = 1; i <= 3; i++) { span += weights[i] * strides[i] * clips[i].length / cycles[i]; share += weights[i]; }
        span = share > 0.01f ? span / share : strides[1] * clips[1].length / cycles[1];
        if (real > 0.1f) gait += Time.deltaTime * real / span;
        Steps(real, share > 0.5f && walkClip == 1);
        for (int i = 1; i <= 3; i++)
        {
            playables[i].SetSpeed(0);
            playables[i].SetTime(Mathf.Repeat(footDown[i] + gait / cycles[i], 1) * clips[i].length);
        }
        for (int i = 5; i < clips.Length; i++)
            if (Stepping(i)) playables[i].SetSpeed(strides != null && strides[i] > 0.3f ? Mathf.Clamp(real / strides[i], 0.6f, 1.7f) : 1);
        // Walking backwards while aiming plays the walk in reverse.
        if (backwards) foreach (int i in new[] { 5 })
        {
            playables[i].SetSpeed(0);
            playables[i].SetTime(Mathf.Repeat((float)playables[i].GetTime() - Time.deltaTime, clips[i].length));
        }
    }

    void Look(Vector2 d)
    {
        yaw += d.x * 160;
        if (Driving) carLook = Mathf.Clamp(carLook + d.x * 160, -150, 150);
        if (aiming) d *= 0.5f;
        pitch = Mathf.Clamp(pitch - d.y * 100, droneOut ? -60 : aiming || readying ? -35 : -20, droneOut ? 80 : 60);
    }

    void LateUpdate()
    {
        if (Dead) { if (pouch && gun) gun.gameObject.SetActive(false); return; }
        ClimbPose();
        LegCopy.Apply(GetComponent<Animator>(), legs, i => mixer.GetInputWeight(i), i => (float)(playables[i].GetTime() / clips[i].length));
        if (Driving) { DrivePose(); return; }
        if (aiming) AimLegs();
        SwimPose();
        if (droneOut) { DroneView(); GunPose(); return; }
        cam.fieldOfView = Mathf.Lerp(cam.aspect < 1 ? 75 : 55, cam.aspect < 1 ? 66 : 50, aimBlend);
        var turn = Quaternion.Euler(pitch - recoil * 1.8f, yaw, 0);
        var head = transform.position + Vector3.up * (crouched ? 1.15f : 1.55f);
        // In cover the view moves over to the end he is heading for, further when he leans out.
        shoulder = Mathf.MoveTowards(shoulder, inCover ? 1 : 0, 3 * Time.deltaTime);
        var normal = head + Quaternion.Euler(0, yaw, 0) * Vector3.right * 0.35f;
        var cornered = head + transform.right * coverSide * (0.45f + 0.65f * lean);
        var pivot = Vector3.Lerp(normal, cornered, shoulder);
        pivot = Vector3.Lerp(pivot, head + Quaternion.Euler(0, yaw, 0) * new Vector3(0.75f, 0.18f, 0), readying || throwTime >= 0 ? 1 : aimBlend);
        if (Physics.Linecast(head, pivot, out var side, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore)) pivot = head;
        // Walls pull the camera in; leaves and twigs do not.
        float free = Mathf.Lerp(3.2f, 1.8f, aimBlend);
        blocker = "";
        foreach (var hit in Physics.SphereCastAll(pivot, 0.2f, turn * Vector3.back, free, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore))
        {
            var thing = hit.transform.root.name;
            if (hit.distance < free && thing != "plant" && thing != "shrub") { free = hit.distance; blocker = hit.collider.name; }
        }
        distance = free < distance ? free : Mathf.MoveTowards(distance, free, 3 * Time.deltaTime);
        cam.transform.SetPositionAndRotation(pivot + turn * Vector3.back * distance, turn);
        GunPose();   // after the camera, so he aims exactly where it looks
        BoomPose();
        // Testing: ?frontview and ?sideways watch him from in front and from the side.
        bool front = Application.absoluteURL.Contains("frontview"), flank = Application.absoluteURL.Contains("flankview");
        if (front || flank)
        {
            var eye = transform.position + (front ? transform.forward : transform.right) * 3 + Vector3.up * 1.1f;
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(transform.position + Vector3.up * 0.95f - eye);
        }
        // Testing: add "sideview" to the address to look at the grip from his right.
        if (Application.absoluteURL.Contains("sideview") && aiming)
        {
            var from = transform.position + transform.right * 1.2f + transform.forward * 0.7f + Vector3.up * (crouched ? 1.1f : 1.5f);
            cam.transform.position = from;
            cam.transform.rotation = Quaternion.LookRotation(gun.position - transform.forward * 0.15f - from);
        }
    }
}

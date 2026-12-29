using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Third-person character: walk, run, sprint, crouch, climb (see Climb.cs), cover (see Cover.cs), pistol (see Gun.cs). Solid things stop it (CharacterController).
// Phone: left side drags to move (small push walks, full push runs), right side looks, button crouches.
// Computer: WASD move, mouse drag looks, Alt walks slowly, Shift sprints, C crouches, Space climbs, Q takes cover,
// E aims, F fires, R reloads.
[RequireComponent(typeof(CharacterController))]
public partial class Player : MonoBehaviour
{
    public Camera cam;
    public AnimationClip[] clips;   // idle, walk, jog, sprint, crouch idle, crouch walk

    const float StandHeight = 1.8f, CrouchHeight = 1.2f;
    const float WalkSpeed = 1.5f, JogSpeed = 3.2f, SprintSpeed = 5.2f, CrouchSpeed = 1.2f;

    public static bool Frozen;   // set when caught
    public bool Crouched => crouched;
    public float Speed { get; private set; }

    CharacterController body;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] playables;
    float[] weights;
    float yaw, pitch = 12, fall, speed, distance = 3.2f;
    bool crouched;
    int moveId = -1, buttonId = -1;
    Vector2 moveStart, lastMouse;

    void Start()
    {
        Application.targetFrameRate = 60;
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
        // Testing: add "slow" to the address to watch a move in slow motion.
        if (Application.absoluteURL.Contains("slow")) Time.timeScale = 0.06f;
        // Testing: open the page with ?climbtest to start facing the back wall.
        GunStart();
        // ?covertest starts in front of the low garden wall.
        bool atWall = Application.absoluteURL.Contains("climbtest"), atLowWall = Application.absoluteURL.Contains("covertest");
        if (Application.absoluteURL.Contains("guntest")) GunTest();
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

    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

    Rect Button()   // screen coordinates, origin bottom left
    {
        float s = Mathf.Min(Screen.width, Screen.height) * 0.17f;
        return new Rect(Screen.width - s * 1.35f, s * 0.35f, s, s);
    }

    Rect ClimbButton() { var b = Button(); b.y += b.height * 1.2f; return b; }
    Rect CoverButton() { var b = Button(); b.y += b.height * 2.4f; return b; }

    void Update()
    {
        if (Frozen) { Speed = 0; Animate(0); return; }
        Vector2 stick = Vector2.zero;
        float unit = Mathf.Min(Screen.width, Screen.height);
        bool moving = false;
        foreach (var t in Input.touches)
        {
            if (t.phase == TouchPhase.Began)
            {
                if (Button().Contains(t.position)) { buttonId = t.fingerId; CrouchPressed(); }
                else if ((canCover || inCover) && CoverButton().Contains(t.position)) { buttonId = t.fingerId; CoverPressed(); }
                else if ((canClimb || climb == Climb.Hang) && ClimbButton().Contains(t.position)) { buttonId = t.fingerId; ClimbPressed(); }
                else if (GunTouched(t.position)) buttonId = t.fingerId;
                else if (t.position.x < Screen.width / 2 && moveId < 0) { moveId = t.fingerId; moveStart = t.position; }
            }
            bool done = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
            if (t.fingerId == buttonId) { if (done) buttonId = -1; }
            else if (t.fingerId == moveId)
            {
                moving = true;
                stick = Vector2.ClampMagnitude((t.position - moveStart) / (unit * 0.18f), 1);
                if (done) moveId = -1;
            }
            else Look(t.deltaPosition / unit);
        }
        if (!moving) moveId = -1;
        if (Input.touchCount == 0)
        {
            Vector2 m = Input.mousePosition;
            if (Input.GetMouseButtonDown(0) && Button().Contains(m)) CrouchPressed();
            else if (Input.GetMouseButtonDown(0) && (canCover || inCover) && CoverButton().Contains(m)) CoverPressed();
            else if (Input.GetMouseButtonDown(0) && (canClimb || climb == Climb.Hang) && ClimbButton().Contains(m)) ClimbPressed();
            else if (Input.GetMouseButtonDown(0) && GunTouched(m)) { }
            else if (Input.GetMouseButton(0) && !Input.GetMouseButtonDown(0) && !Application.isMobilePlatform) Look((m - lastMouse) / unit);
            lastMouse = m;
        }
        Vector2 keys = Vector2.zero;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) keys.y += 1;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) keys.y -= 1;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) keys.x += 1;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) keys.x -= 1;
        if (keys != Vector2.zero) stick = keys.normalized * (Input.GetKey(KeyCode.LeftAlt) ? 0.45f : 1);
        if (Input.GetKeyDown(KeyCode.C)) CrouchPressed();
        if (Input.GetKeyDown(KeyCode.Q)) CoverPressed();
        if (Input.GetKeyDown(KeyCode.Space) && !inCover) ClimbPressed();
        if (Input.GetKeyDown(KeyCode.E)) AimPressed();
        if (Input.GetKeyDown(KeyCode.F)) Fire();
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
            else if (Input.GetKey(KeyCode.LeftShift)) want = SprintSpeed;
            else want = push < 0.6f ? WalkSpeed : JogSpeed;
        }
        speed = Mathf.MoveTowards(speed, want, 10 * Time.deltaTime);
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
        else if (real < WalkSpeed) { float k = real / WalkSpeed; target[0] = 1 - k; target[1] = k; }
        else if (real < JogSpeed) { float k = (real - WalkSpeed) / (JogSpeed - WalkSpeed); target[1] = 1 - k; target[2] = k; }
        else { float k = Mathf.Clamp01((real - JogSpeed) / (SprintSpeed - JogSpeed)); target[2] = 1 - k; target[3] = k; }
        for (int i = 0; i < clips.Length; i++)
        {
            weights[i] = Mathf.MoveTowards(weights[i], target[i], 5 * Time.deltaTime);
            mixer.SetInputWeight(i, weights[i]);
            if (i < 6 && playables[i].GetTime() > clips[i].length) playables[i].SetTime(playables[i].GetTime() % clips[i].length);
        }
        float total = 0; for (int i = 0; i < 6; i++) total += weights[i];
        if (act >= 0 && act < clips.Length) { playables[act].SetSpeed(0); playables[act].SetTime(actTime * clips[act].length); }
        if (moves == null) moves = new float[clips.Length];
        float shown = 0;
        for (int i = 6; i < clips.Length; i++) { moves[i] = Mathf.MoveTowards(moves[i], i == act ? 1 : 0, 6 * Time.deltaTime); shown += moves[i]; }
        for (int i = 0; i < clips.Length; i++)
            mixer.SetInputWeight(i, i < 6 ? weights[i] / Mathf.Max(total, 0.001f) * Mathf.Max(0, 1 - shown) : moves[i] / Mathf.Max(shown, 1));
        playables[1].SetSpeed(Mathf.Clamp(real / WalkSpeed, 0.7f, 1.6f));
        playables[5].SetSpeed(Mathf.Clamp(real / CrouchSpeed, 0.6f, 1.4f));
        // Walking backwards while aiming plays the walk in reverse.
        if (backwards) foreach (int i in new[] { 1, 5 })
        {
            playables[i].SetSpeed(0);
            playables[i].SetTime(Mathf.Repeat((float)playables[i].GetTime() - Time.deltaTime, clips[i].length));
        }
    }

    void Look(Vector2 d)
    {
        yaw += d.x * 160;
        if (aiming) d *= 0.5f;
        pitch = Mathf.Clamp(pitch - d.y * 100, aiming ? -35 : -20, 60);
    }

    void LateUpdate()
    {
        ClimbPose();
        if (aiming) AimLegs();
        cam.fieldOfView = Mathf.Lerp(cam.aspect < 1 ? 75 : 55, cam.aspect < 1 ? 66 : 50, aimBlend);
        var turn = Quaternion.Euler(pitch, yaw, 0);
        var head = transform.position + Vector3.up * (crouched ? 1.15f : 1.55f);
        // In cover the view moves over to the end he is heading for, further when he leans out.
        shoulder = Mathf.MoveTowards(shoulder, inCover ? 1 : 0, 3 * Time.deltaTime);
        var normal = head + Quaternion.Euler(0, yaw, 0) * Vector3.right * 0.35f;
        var cornered = head + transform.right * coverSide * (0.45f + 0.65f * lean);
        var pivot = Vector3.Lerp(normal, cornered, shoulder);
        pivot = Vector3.Lerp(pivot, head + Quaternion.Euler(0, yaw, 0) * new Vector3(0.75f, 0.18f, 0), aimBlend);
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
        // Testing: add "sideview" to the address to look at the grip from his right.
        if (Application.absoluteURL.Contains("sideview") && aiming)
        {
            var from = transform.position + transform.right * 1.2f + transform.forward * 0.7f + Vector3.up * (crouched ? 1.1f : 1.5f);
            cam.transform.position = from;
            cam.transform.rotation = Quaternion.LookRotation(gun.position - transform.forward * 0.15f - from);
        }
    }

    void OnGUI()
    {
        GunGUI();
        var b = Button();
        var button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(10, (int)(b.width / 6.5f)) };
        GUI.Button(new Rect(b.x, Screen.height - b.yMax, b.width, b.height), crouched ? "STAND" : "CROUCH", button);
        if (canClimb || climb == Climb.Hang)
        {
            var c = ClimbButton();
            GUI.Button(new Rect(c.x, Screen.height - c.yMax, c.width, c.height), climb == Climb.Hang ? "DROP" : "CLIMB", button);
        }
        if (canCover || inCover)
        {
            var c = CoverButton();
            GUI.Button(new Rect(c.x, Screen.height - c.yMax, c.width, c.height), inCover ? "LEAVE" : "COVER", button);
        }
        if (inCover)
            GUI.Label(new Rect(0, Screen.height * 0.88f, Screen.width, Screen.height * 0.1f), "Push sideways to move along, keep pushing at the end to peek",
                new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.width / 45), alignment = TextAnchor.UpperCenter });
        if (climb == Climb.Hang)
            GUI.Label(new Rect(0, Screen.height * 0.88f, Screen.width, Screen.height * 0.1f), "Push forward to pull up, sideways to move along",
                new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.width / 45), alignment = TextAnchor.UpperCenter });
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.width / 40), alignment = TextAnchor.UpperCenter };
        if (Time.timeSinceLevelLoad < 10 && climb == Climb.None && !inCover && !aiming)
            GUI.Label(new Rect(0, Screen.height * 0.82f, Screen.width, Screen.height * 0.18f), "Left side: drag a little to walk, far to run\nRight side: drag to look", style);
    }
}

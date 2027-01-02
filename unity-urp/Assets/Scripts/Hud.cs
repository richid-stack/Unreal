using System.Collections.Generic;
using UnityEngine;

// Touch controls and everything drawn on screen.
// Left thumb: a stick that appears where you touch (push far past its ring to sprint).
// Right thumb: drag anywhere to look; round buttons that only show when they can be used.
// Dragging on FIRE or AIM looks too, so the thumb never has to leave the button to follow a target.
public partial class Player
{
    public static bool Paused;

    enum Act { None, Fire, Aim, Crouch, Climb, Cover, Reload, Grenade, Drone, Mark, Up, Down, Pause, Resume, Restart, Less, More, Upright, Examine, Close, Port, Canoe, House, Drive, Leave, Home }
    struct Button { public Act act; public Vector2 at; public float radius; public string icon, label; public bool lit; }

    readonly List<Button> buttons = new List<Button>();
    readonly Dictionary<int, Act> held = new Dictionary<int, Act>();   // finger -> button under it
    int stickId = -1, lookId = -1;
    Vector2 stickOrigin, stickAt, lastMouse;
    bool stickShown, sprinting, keepUpright, queuedShot, touched;
    float sensitivity = 1, hitAt = -9, lift;
    bool grenadeMouse;
    Texture2D disc, ring;
    Font font;
    Guard watcher;
    readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

    float U => Mathf.Min(Screen.width, Screen.height);
    bool Turned => Application.isMobilePlatform && Screen.height > Screen.width * 1.05f && !keepUpright;

    void HudStart()
    {
        Input.simulateMouseWithTouches = false;
        Paused = false; Frozen = false; Time.timeScale = 1;
        sensitivity = PlayerPrefs.GetFloat("look", 1);
        disc = Circle(0);
        ring = Circle(0.93f);
        font = Resources.Load<Font>("UI/rajdhani");
        foreach (var n in new[] { "fire", "aim", "reload", "crouch", "stand", "climb", "drop", "cover", "leave", "pause", "eye", "sprint", "rotate", "grenade", "drone", "mark", "up", "down" })
            icons[n] = Resources.Load<Texture2D>("UI/" + n);
        watcher = FindFirstObjectByType<Guard>();
    }

    // A smooth white disc, or a ring when 'hole' is above zero.
    static Texture2D Circle(float hole)
    {
        const int n = 256;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude / (n / 2f);
                float a = Mathf.Clamp01((1 - d) * n / 4f);
                if (hole > 0) a *= Mathf.Clamp01((d - hole) * n / 4f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    // Positions are in screen pixels from the bottom left; sizes follow the short side of the screen.
    void Add(Act act, float fromRight, float fromBottom, float radius, string icon, string label, bool lit = false) =>
        buttons.Add(new Button { act = act, at = new Vector2(Screen.width - fromRight * U, fromBottom * U), radius = radius * U, icon = icon, label = label, lit = lit });

    void Menu(Act act, float x, float y, string label) =>
        buttons.Add(new Button { act = act, at = new Vector2(Screen.width / 2f + x * U, Screen.height / 2f + y * U), radius = 0.09f * U, label = label });

    void Layout()
    {
        buttons.Clear();
        if (Turned) { Menu(Act.Upright, 0, -0.3f, "PLAY ANYWAY"); return; }
        if (Reading) { Menu(Act.Close, 0, -0.34f, "CLOSE"); return; }
        if (Deciding)
        {
            Menu(Act.Port, -0.42f, -0.2f, "THE PORT");
            Menu(Act.Canoe, 0, -0.2f, "JAMESTOWN");
            Menu(Act.House, 0.42f, -0.2f, "UPSTAIRS");
            return;
        }
        if (Paused)
        {
            Menu(Act.Resume, -0.3f, 0.05f, "RESUME");
            Menu(Act.Restart, 0.3f, 0.05f, "RESTART");
            if (Application.CanStreamedLevelBeLoaded("menu")) Menu(Act.Home, 0, -0.34f, "MAIN MENU");
            Menu(Act.Less, -0.3f, -0.22f, "-");
            Menu(Act.More, 0.3f, -0.22f, "+");
            return;
        }
        buttons.Add(new Button { act = Act.Pause, at = new Vector2(Screen.width - 0.09f * U, Screen.height - 0.09f * U), radius = 0.052f * U, icon = "pause" });
        if (Frozen) return;
        if (Driving)
        {
            if (AtWheel) Add(Act.Leave, 0.16f, 0.42f, 0.11f, "leave", "GET OUT");
            return;
        }
        if (carNear) Add(Act.Drive, 0.41f, 0.70f, 0.11f, "climb", "DRIVE", true);
        if (droneOut)
        {
            Add(Act.Mark, 0.36f, 0.30f, 0.12f, "mark", "MARK", marked);
            Add(Act.Up, 0.14f, 0.58f, 0.085f, "up", "UP");
            Add(Act.Down, 0.14f, 0.20f, 0.085f, "down", "DOWN");
            Add(Act.Drone, 0.66f, 0.14f, 0.075f, "leave", "BACK", true);
            return;
        }
        if (inWater && climb == Climb.None)
        {
            bool under = swimming ? diving : crouched;
            Add(Act.Crouch, 0.30f, 0.29f, 0.12f, under ? "stand" : "crouch", under ? "COME UP" : "GO UNDER", under);
            if (canClimb) Add(Act.Climb, 0.16f, 0.60f, 0.11f, "climb", "CLIMB OUT");
            return;
        }
        if (climb == Climb.None)
        {
            if (grenades > 0) Add(Act.Grenade, 0.19f, 0.80f, 0.072f, "grenade", "x" + grenades, readying);
            if (drone && battery >= 0.15f) Add(Act.Drone, 0.85f, 0.14f, 0.072f, "drone", "DRONE");
            Add(Act.Fire, 0.30f, 0.29f, 0.135f, "fire", "FIRE");
            Add(Act.Aim, 0.16f, 0.60f, 0.09f, "aim", "AIM", aiming);
            Add(Act.Crouch, 0.62f, 0.16f, 0.09f, crouched ? "stand" : "crouch", crouched ? "STAND" : "CROUCH", crouched);
            if (aiming || rounds < Magazine) Add(Act.Reload, 0.54f, 0.34f, 0.062f, "reload", "");
            if (canCover || inCover) Add(Act.Cover, 0.64f, 0.53f, 0.09f, inCover ? "leave" : "cover", inCover ? "LEAVE" : "COVER", inCover);
        }
        if (near) Add(Act.Examine, 0.41f, 0.72f, 0.1f, "eye", "EXAMINE", true);
        else if (CanFree) Add(Act.Examine, 0.41f, 0.72f, 0.1f, "eye", "CUT ROPES", true);
        if (canClimb || climb == Climb.Hang) Add(Act.Climb, 0.41f, 0.70f, 0.09f, climb == Climb.Hang ? "drop" : "climb", climb == Climb.Hang ? "DROP" : "CLIMB");
    }

    bool Under(Vector2 p, out Act act)
    {
        act = Act.None;
        float best = 1.2f;   // a little forgiving round the edge
        foreach (var b in buttons)
        {
            float d = Vector2.Distance(p, b.at) / b.radius;
            if (d < best) { best = d; act = b.act; }
        }
        return act != Act.None;
    }

    void Press(Act act)
    {
        switch (act)
        {
            case Act.Fire:
                // From the hip: raise the pistol first, then shoot.
                if (!aiming) AimPressed();
                queuedShot = true;
                break;
            case Act.Aim: AimPressed(); break;
            case Act.Crouch: CrouchPressed(); break;
            case Act.Climb: ClimbPressed(); break;
            case Act.Cover: CoverPressed(); break;
            case Act.Reload: Reload(); break;
            case Act.Grenade: GrenadeDown(); break;
            case Act.Drone: DroneToggle(); break;
            case Act.Mark: DroneMark(); break;
            case Act.Pause: Pause(true); break;
            case Act.Resume: Pause(false); break;
            case Act.Home: Pause(false); UnityEngine.SceneManagement.SceneManager.LoadScene("menu"); break;
            case Act.Restart: Pause(false); UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex); break;
            case Act.Less: Sensitivity(-0.2f); break;
            case Act.More: Sensitivity(0.2f); break;
            case Act.Upright: keepUpright = true; break;
            case Act.Drive: GetIn(); break;
            case Act.Leave: GetOut(); break;
            case Act.Examine: Examine(); break;
            case Act.Close: CloseReading(); break;
            case Act.Port: Answer(0); break;
            case Act.Canoe: Answer(1); break;
            case Act.House: Answer(2); break;
        }
        Layout();
    }

    void Pause(bool on)
    {
        Paused = on;
        Time.timeScale = on ? 0 : 1;
        stickId = lookId = -1; stickShown = false; held.Clear();
        readying = false;   // a pause is not a throw
    }

    void Sensitivity(float by)
    {
        sensitivity = Mathf.Clamp(Mathf.Round((sensitivity + by) * 5) / 5, 0.4f, 2.4f);
        PlayerPrefs.SetFloat("look", sensitivity);
        PlayerPrefs.Save();
    }

    void LookBy(Vector2 pixels)
    {
        if (Paused || pixels == Vector2.zero) return;
        float k = sensitivity;
        // Slow the view a little when the sights are on the guard, so a thumb can hold him.
        if (aiming && watcher && !watcher.Down && Vector3.Angle(cam.transform.forward, watcher.transform.position + Vector3.up * 1.3f - cam.transform.position) < 3) k *= 0.55f;
        Look(pixels / U * k);
    }

    // Reads the thumbs (or the mouse) and returns the stick.
    Vector2 ReadControls()
    {
        Layout();
        Vector2 stick = Vector2.zero;
        sprinting = false;
        foreach (var t in Input.touches)
        {
            if (t.phase == TouchPhase.Began)
            {
                if (Under(t.position, out var act)) { held[t.fingerId] = act; Press(act); }
                else if (Paused || Turned) { }
                else if (t.position.x < Screen.width * 0.42f && t.position.y < Screen.height * 0.75f && stickId < 0)
                { stickId = t.fingerId; stickOrigin = stickAt = t.position; stickShown = true; }
                else if (lookId < 0) lookId = t.fingerId;
            }
            bool done = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
            if (t.fingerId == stickId) { stickAt = t.position; if (done) { stickId = -1; stickShown = false; } }
            else if (t.fingerId == lookId) { LookBy(t.deltaPosition); if (done) lookId = -1; }
            else if (held.TryGetValue(t.fingerId, out var on) && (on == Act.Fire || on == Act.Aim || on == Act.Grenade)) LookBy(t.deltaPosition);
            if (done)
            {
                if (held.TryGetValue(t.fingerId, out var let) && let == Act.Grenade) GrenadeUp();
                held.Remove(t.fingerId);
            }
        }
        // A phone browser follows every touch with a pretend mouse click. Once there has been a touch,
        // the mouse is ignored, or each tap would count twice (and switch things straight back off).
        touched |= Input.touchCount > 0;
        if (Input.touchCount == 0)
        {
            stickId = lookId = -1; stickShown = false; held.Clear();
        }
        if (!touched && !Application.isMobilePlatform)
        {
            Vector2 m = Input.mousePosition;
            if (Input.GetMouseButtonDown(0) && Under(m, out var act)) { Press(act); grenadeMouse = act == Act.Grenade; }
            if (Input.GetMouseButtonUp(0) && grenadeMouse) { grenadeMouse = false; GrenadeUp(); }
            else if (Input.GetMouseButton(0) && !Input.GetMouseButtonDown(0)) LookBy(m - lastMouse);
            lastMouse = m;
        }
        lift = (held.ContainsValue(Act.Up) || Input.GetKey(KeyCode.X) ? 1 : 0) - (held.ContainsValue(Act.Down) || Input.GetKey(KeyCode.Z) ? 1 : 0);
        if (stickShown)
        {
            var push = (stickAt - stickOrigin) / (U * 0.15f);
            sprinting = push.magnitude > 1.55f && push.y > Mathf.Abs(push.x) * 0.6f;
            stick = Vector2.ClampMagnitude(push, 1);
        }
        return stick;
    }

    // ---- drawing ----

    static readonly Color Amber = new Color(1f, 0.72f, 0.25f), Danger = new Color(1f, 0.27f, 0.22f);

    // The GUI counts from the top; everything here counts from the bottom like the touches do.
    void Fill(Texture2D shape, Vector2 at, float radius, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(at.x - radius, Screen.height - at.y - radius, radius * 2, radius * 2), shape);
        GUI.color = Color.white;
    }

    static void Box(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

    void Text(Rect r, string text, float size, Color c, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var style = new GUIStyle(GUI.skin.label) { font = font, fontSize = Mathf.Max(9, (int)(size * U)), alignment = anchor, wordWrap = false, clipping = TextClipping.Overflow };
        style.normal.textColor = new Color(0, 0, 0, c.a * 0.75f);
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
        style.normal.textColor = c;
        GUI.Label(r, text, style);
    }

    void Paragraph(Rect r, string text, float size)
    {
        var style = new GUIStyle(GUI.skin.label) { font = font, fontSize = Mathf.Max(9, (int)(size * U)), alignment = TextAnchor.UpperCenter, wordWrap = true, clipping = TextClipping.Overflow };
        style.normal.textColor = Color.white;
        GUI.Label(r, text, style);
    }

    Rect Around(Vector2 at, float w, float h) => new Rect(at.x - w / 2, Screen.height - at.y - h / 2, w, h);

    void Draw(Button b)
    {
        bool down = held.ContainsValue(b.act);
        float r = b.radius * (down ? 0.92f : 1);
        var edge = b.lit ? Amber : b.act == Act.Fire ? new Color(1f, 0.45f, 0.35f) : Color.white;
        Fill(disc, b.at, r, down ? new Color(edge.r, edge.g, edge.b, 0.45f) : new Color(0.02f, 0.03f, 0.05f, 0.42f));
        Fill(ring, b.at, r, new Color(edge.r, edge.g, edge.b, b.lit || down ? 0.95f : 0.55f));
        if (string.IsNullOrEmpty(b.icon)) { Text(Around(b.at, r * 2, r * 2), b.label, b.act == Act.Less || b.act == Act.More ? 0.09f : 0.04f, Color.white); return; }
        bool named = !string.IsNullOrEmpty(b.label);
        float side = r * (named ? 1.0f : 1.15f);
        GUI.color = b.lit ? Amber : new Color(1, 1, 1, 0.92f);
        GUI.DrawTexture(Around(b.at + Vector2.up * (named ? r * 0.14f : 0), side, side), icons[b.icon], ScaleMode.ScaleToFit);
        GUI.color = Color.white;
        if (named) Text(Around(b.at - Vector2.up * r * 0.58f, r * 2, r * 0.4f), b.label, Mathf.Min(0.033f, r / U * 0.34f), new Color(1, 1, 1, 0.9f));
    }

    void OnGUI()
    {
        if (!disc) return;
        watcher = Guard.Worst(transform.position);
        float w = Screen.width, h = Screen.height, u = U;
        if (Event.current.type != EventType.Repaint) return;
        Layout();
        if (Turned)
        {
            Box(new Rect(0, 0, w, h), new Color(0.02f, 0.03f, 0.05f, 0.96f));
            GUI.DrawTexture(new Rect(w / 2 - u * 0.15f, h / 2 - u * 0.4f, u * 0.3f, u * 0.3f), icons["rotate"]);
            Text(new Rect(0, h / 2, w, u * 0.1f), "TURN YOUR PHONE SIDEWAYS", 0.055f, Color.white);
            foreach (var b in buttons) Draw(b);
            return;
        }
        if (Reading || Deciding)
        {
            Box(new Rect(0, 0, w, h), new Color(0.02f, 0.03f, 0.05f, 0.9f));
            Text(new Rect(0, h / 2 - u * 0.44f, w, u * 0.1f), Reading ? Reading.title : "THE CASE", 0.065f, Amber);
            Paragraph(new Rect(w / 2 - u * 0.75f, h / 2 - u * 0.3f, u * 1.5f, u * 0.5f), Reading ? Reading.text : Question, 0.044f);
            if (Deciding && Time.unscaledTime - noticeAt < 5) Text(new Rect(0, h - u * 0.11f, w, u * 0.06f), notice, 0.034f, Danger);
            foreach (var b in buttons) Draw(b);
            return;
        }
        if (Paused)
        {
            Box(new Rect(0, 0, w, h), new Color(0.02f, 0.03f, 0.05f, 0.82f));
            Text(new Rect(0, h / 2 - u * 0.4f, w, u * 0.12f), "PAUSED", 0.09f, Color.white);
            Text(new Rect(0, h / 2 + u * 0.17f, w, u * 0.1f), "LOOK SPEED  " + sensitivity.ToString("0.0"), 0.05f, Color.white);
            Text(new Rect(0, h - u * 0.13f, w, u * 0.05f), "Pistol model: Springfield XD-MOD2 by Orshia 3D (CC BY)", 0.028f, new Color(1, 1, 1, 0.65f));
            Text(new Rect(0, h - u * 0.08f, w, u * 0.05f), "Drone: alaaeldeen (CC BY). Grenade: Thomas Vansteelandt (CC BY). Icons: game-icons.net by Lorc, Delapouite and contributors (CC BY 3.0)", 0.028f, new Color(1, 1, 1, 0.65f));
            foreach (var b in buttons) Draw(b);
            return;
        }

        if (droneOut) DroneScreen();
        if (aiming && aimBlend > 0.9f) Sights();
        if (readying) Arc();
        Marker();
        Status();
        Job();
        Text(new Rect(Screen.width / 2f - U * 0.3f, 2, U * 0.6f, U * 0.04f), Fps + " FPS   " + Sharpness + "%", 0.028f, new Color(1, 1, 1, 0.55f));

        if (climb == Climb.None || climb == Climb.Hang)
        {
            // The stick: faint where the thumb rests, solid where it is being used.
            var origin = stickShown ? stickOrigin : new Vector2(u * 0.3f, u * 0.28f);
            float reach = u * 0.15f, alpha = stickShown ? 1 : 0.45f;
            var knob = stickShown ? origin + Vector2.ClampMagnitude(stickAt - stickOrigin, reach) : origin;
            Fill(disc, origin, reach, new Color(0.02f, 0.03f, 0.05f, 0.3f * alpha));
            Fill(ring, origin, reach, new Color(1, 1, 1, 0.45f * alpha));
            Fill(disc, knob, reach * 0.45f, new Color(1, 1, 1, 0.55f * alpha));
            if (stickShown && !crouched && !aiming && !inCover)
            {
                GUI.color = sprinting ? Amber : new Color(1, 1, 1, 0.35f);
                GUI.DrawTexture(Around(origin + Vector2.up * reach * 1.7f, reach * 0.55f, reach * 0.55f), icons["sprint"]);
                GUI.color = Color.white;
            }
        }
        foreach (var b in buttons) Draw(b);
        foreach (var b in buttons)
            if (b.act == Act.Fire)
                Text(Around(b.at + Vector2.up * (b.radius + u * 0.03f), u * 0.3f, u * 0.05f), Time.time < reloadUntil ? "RELOADING" : rounds + " / " + Magazine, 0.042f, rounds <= 3 ? Danger : Color.white);

        if (breath < 1)
        {
            float bw = U * 0.5f;
            Box(new Rect(Screen.width / 2f - bw / 2, Screen.height - U * 0.19f, bw, U * 0.022f), new Color(0, 0, 0, 0.5f));
            Box(new Rect(Screen.width / 2f - bw / 2, Screen.height - U * 0.19f, bw * breath, U * 0.022f), breath < 0.3f ? Danger : new Color(0.45f, 0.8f, 1f));
            Text(new Rect(0, Screen.height - U * 0.165f, Screen.width, U * 0.045f), "BREATH", 0.034f, Color.white);
        }
        string hint = droneOut ? "Fly with the left thumb, look with the right. Point at the guard and tap MARK."
            : readying ? "Drag to aim, let go to throw"
            : climb == Climb.Hang ? "Push up to climb over, sideways to move along"
            : inCover ? "Push sideways to move, keep pushing at the end to peek"
            : Time.timeSinceLevelLoad < 9 ? "Left thumb moves, push far to sprint.  Right thumb looks." : null;
        if (hint != null)
        {
            var pill = new Rect(w / 2 - u * 0.55f, u * 0.03f, u * 1.1f, u * 0.065f);
            Box(pill, new Color(0.02f, 0.03f, 0.05f, 0.45f));
            Text(pill, hint, 0.035f, new Color(1, 1, 1, 0.92f));
        }
    }

    void Sights()
    {
        float x = Screen.width / 2f, y = Screen.height / 2f, u = U, gap = u * (0.012f + Mathf.Abs(recoil) * 0.03f), len = u * 0.018f, thick = Mathf.Max(2, u * 0.004f);
        var c = new Color(1, 1, 1, 0.9f);
        Box(new Rect(x - gap - len, y - thick / 2, len, thick), c);
        Box(new Rect(x + gap, y - thick / 2, len, thick), c);
        Box(new Rect(x - thick / 2, y + gap, thick, len), c);
        Box(new Rect(x - thick / 2, y - thick / 2, thick, thick), c);
        if (Time.time - hitAt < 0.25f)
        {
            var was = GUI.matrix;
            GUIUtility.RotateAroundPivot(45, new Vector2(x, y));
            foreach (var r in new[] { new Rect(x - gap - len * 2, y - thick, len, thick * 2), new Rect(x + gap + len, y - thick, len, thick * 2),
                                      new Rect(x - thick, y - gap - len * 2, thick * 2, len), new Rect(x - thick, y + gap + len, thick * 2, len) })
                Box(r, Danger);
            GUI.matrix = was;
        }
    }

    // A point in the world on the screen, measured from the bottom left like the touches.
    bool OnScreen(Vector3 world, out Vector2 at)
    {
        var v = cam.WorldToScreenPoint(world);
        at = v;
        return v.z > 0.1f;
    }

    // Where the grenade will travel and come to rest if let go now.
    void Arc()
    {
        var p = LaunchPoint(); var v = LaunchVelocity();
        float u = U;
        for (int i = 1; i <= 90; i++)
        {
            Step(ref p, ref v, 1f / 45);
            if (i % 3 == 0 && OnScreen(p, out var at)) Fill(disc, at, u * 0.006f, new Color(1, 0.85f, 0.4f, 0.9f));
        }
        if (OnScreen(p, out var end)) { Fill(ring, end, u * 0.035f, Danger); Fill(disc, end, u * 0.009f, Danger); }
    }

    // The marked guard shows through walls, with how far he is.
    void Marker()
    {
        if (!marked || !watcher || watcher.Down || !OnScreen(watcher.transform.position + Vector3.up * 2.15f, out var at)) return;
        float u = U;
        var was = GUI.matrix;
        var centre = new Vector2(at.x, Screen.height - at.y);
        GUIUtility.RotateAroundPivot(45, centre);
        Box(new Rect(centre.x - u * 0.014f, centre.y - u * 0.014f, u * 0.028f, u * 0.028f), Danger);
        GUI.matrix = was;
        Text(Around(at + Vector2.up * u * 0.045f, u * 0.2f, u * 0.04f), Mathf.RoundToInt(Vector3.Distance(transform.position, watcher.transform.position)) + " m", 0.035f, Color.white);
    }

    void DroneScreen()
    {
        float w = Screen.width, h = Screen.height, u = U;
        Box(new Rect(0, 0, w, h), new Color(0.1f, 0.55f, 0.45f, 0.10f));
        for (float y = 0; y < h; y += Mathf.Max(4, u / 90)) Box(new Rect(0, y, w, 1), new Color(0, 0, 0, 0.16f));
        var c = new Color(0.55f, 1f, 0.85f, 0.85f);
        float m = u * 0.2f, len = u * 0.09f, t = Mathf.Max(2, u * 0.005f);
        foreach (var x in new[] { m, w - m - len })
            foreach (var y in new[] { m, h - m - t }) Box(new Rect(x, y, len, t), c);
        foreach (var x in new[] { m, w - m - t })
            foreach (var y in new[] { m, h - m - len }) Box(new Rect(x, y, t, len), c);
        Fill(ring, new Vector2(w / 2, h / 2), u * 0.05f, c);
        Fill(disc, new Vector2(w / 2, h / 2), u * 0.006f, c);
        Text(new Rect(w / 2 - u * 0.3f, h - u * 0.2f, u * 0.6f, u * 0.045f), "DRONE  BATTERY " + Mathf.CeilToInt(battery * 100) + "%", 0.036f, battery < 0.25f ? Danger : c);
    }

    // What to do next, and which way it is.
    void Job()
    {
        if (clues.Length == 0 && !harbour) return;
        float u = U, w = Screen.width, h = Screen.height;
        if (Complete)
        {
            Box(new Rect(0, 0, w, h), new Color(0, 0.05f, 0.03f, 0.7f));
            Text(new Rect(0, h / 2 - u * 0.2f, w, u * 0.2f), harbour || warehouse ? "CASE CLOSED" : "NOW TO JAMESTOWN", 0.12f, Color.white);
            int s = Mathf.RoundToInt(MissionTime);
            Text(new Rect(0, h / 2 + u * 0.06f, w, u * 0.08f), "TIME  " + s / 60 + ":" + (s % 60).ToString("00"), 0.055f, Amber);
            Text(new Rect(0, h / 2 + u * 0.17f, w, u * 0.06f), Result, 0.034f, Color.white);
            return;
        }
        Text(new Rect(u * 0.035f, u * 0.125f, u, u * 0.05f), Objective, 0.038f, Color.white, TextAnchor.MiddleLeft);
        if (Time.time - noticeAt < 4) Text(new Rect(0, Screen.height * 0.3f, Screen.width, u * 0.05f), notice, 0.034f, Amber);
        // A glint on evidence you can see from a few steps away.
        if (stage == 1 && !droneOut)
            foreach (var c in clues)
                if (!c.found && Vector3.Distance(c.transform.position, transform.position) < 5 && Visible(transform.position + Vector3.up * 1.5f, c) && OnScreen(c.transform.position, out var glint))
                {
                    float s = u * (0.012f + 0.003f * Mathf.Sin(Time.time * 5));
                    var mid = new Vector2(glint.x, Screen.height - glint.y);
                    var was_ = GUI.matrix;
                    GUIUtility.RotateAroundPivot(45, mid);
                    Box(new Rect(mid.x - s / 2, mid.y - s / 2, s, s), new Color(1f, 0.85f, 0.5f, 0.9f));
                    GUI.matrix = was_;
                }
        if (droneOut || !ShowGoal || !OnScreen(Goal, out var at)) return;
        var was = GUI.matrix;
        var centre = new Vector2(at.x, h - at.y);
        GUIUtility.RotateAroundPivot(45, centre);
        Box(new Rect(centre.x - u * 0.012f, centre.y - u * 0.012f, u * 0.024f, u * 0.024f), Amber);
        GUI.matrix = was;
        Text(Around(at + Vector2.up * u * 0.042f, u * 0.2f, u * 0.04f), Mathf.RoundToInt(Vector3.Distance(transform.position, Goal)) + " m", 0.03f, Amber);
    }

    // How visible he is and what the guard knows.
    void Status()
    {
        if (!watcher) return;
        float u = U, w = Screen.width, h = Screen.height;
        if (watcher.Down)
            Text(new Rect(u * 0.04f, u * 0.03f, u, u * 0.07f), "GUARD DOWN", 0.055f, Color.white, TextAnchor.MiddleLeft);
        else
        {
            float light = watcher.Visibility, alert = watcher.Alert;
            var lit = light > 0.55f ? Amber : new Color(0.55f, 0.75f, 1f);
            GUI.color = lit;
            GUI.DrawTexture(new Rect(u * 0.035f, u * 0.035f, u * 0.075f, u * 0.075f), icons["eye"]);
            GUI.color = Color.white;
            Text(new Rect(u * 0.13f, u * 0.028f, u * 0.5f, u * 0.045f), light > 0.55f ? "IN THE LIGHT" : "IN SHADOW", 0.036f, lit, TextAnchor.MiddleLeft);
            Box(new Rect(u * 0.13f, u * 0.082f, u * 0.3f, u * 0.014f), new Color(0, 0, 0, 0.55f));
            Box(new Rect(u * 0.13f, u * 0.082f, u * 0.3f * light, u * 0.014f), lit);
            if (alert > 0.02f || watcher.Searching || watcher.Chasing)
            {
                var c = watcher.Chasing ? Danger : Color.Lerp(Amber, Danger, alert);
                string says = watcher.Chasing ? "SPOTTED! GET TO COVER" : watcher.Searching ? "HE HEARD OR SAW SOMETHING" : "HE IS NOTICING YOU";
                Text(new Rect(w / 2 - u * 0.5f, u * 0.11f, u, u * 0.055f), says, 0.045f, c);
                Box(new Rect(w / 2 - u * 0.2f, u * 0.17f, u * 0.4f, u * 0.012f), new Color(0, 0, 0, 0.55f));
                Box(new Rect(w / 2 - u * 0.2f * (watcher.Chasing ? 1 : alert), u * 0.17f, u * 0.4f * (watcher.Chasing ? 1 : alert), u * 0.012f), c);
            }
        }
        // Hurt: the edges of sight go red, more the worse it is.
        float pain = Mathf.Clamp01((1 - Health) * 0.8f + Mathf.Max(0, 0.5f - (Time.time - HurtAt)));
        if (pain > 0.01f && !Complete)
        {
            float edge = u * (0.05f + 0.13f * pain);
            for (int k = 0; k < 3; k++)
            {
                float e = edge * (k + 1) / 3;
                var red = new Color(0.45f, 0, 0, 0.3f * pain);
                Box(new Rect(0, 0, w, e), red); Box(new Rect(0, h - e, w, e), red);
                Box(new Rect(0, e, e, h - 2 * e), red); Box(new Rect(w - e, e, e, h - 2 * e), red);
            }
            Text(new Rect(u * 0.035f, u * 0.183f, u * 0.3f, u * 0.035f), "HEALTH", 0.03f, Color.white, TextAnchor.MiddleLeft);
            Box(new Rect(u * 0.17f, u * 0.194f, u * 0.26f, u * 0.014f), new Color(0, 0, 0, 0.55f));
            Box(new Rect(u * 0.17f, u * 0.194f, u * 0.26f * Mathf.Clamp01(Health), u * 0.014f), Danger);
        }
        if (Frozen && !Complete)
        {
            Box(new Rect(0, 0, w, h), new Color(0.25f, 0, 0, 0.45f));
            Text(new Rect(0, h / 2 - u * 0.1f, w, u * 0.2f), TideLost ? "THE TIDE TOOK HIM" : Blown ? "CAUGHT IN THE BLAST" : "YOU WERE SHOT", 0.1f, Color.white);
        }
    }
}

using UnityEngine;

// The silenced pistol. It rides on the right thigh; AIM brings it up in both hands, and the arms
// follow wherever the camera looks, standing, walking or crouched.
public partial class Player
{
    public Transform gun;   // barrel along +z, grip at the origin

    const int Magazine = 12;
    bool aiming, backwards;
    float aimBlend, legTurn, kick, flashUntil, reloadUntil, nextShot;
    int rounds = Magazine;
    Vector3 aimAt, muzzleTo;
    Light flash;
    AudioSource speaker;
    AudioClip pop, click;
    Transform puff;
    float puffAt = -9;

    void GunStart()
    {
        flash = new GameObject("muzzle flash").AddComponent<Light>();
        flash.type = LightType.Point; flash.range = 4; flash.intensity = 6; flash.color = new Color(1f, 0.75f, 0.45f); flash.enabled = false;
        if (!cam.GetComponent<AudioListener>()) cam.gameObject.AddComponent<AudioListener>();
        speaker = gameObject.AddComponent<AudioSource>();
        pop = Noise("pop", 0.16f, 28, 0.35f);
        click = Noise("click", 0.05f, 80, 0.8f);
        var dust = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(dust.GetComponent<Collider>());
        dust.GetComponent<Renderer>().material = new Material(gun.GetComponentInChildren<Renderer>().sharedMaterial) { mainTexture = null, color = new Color(0.55f, 0.5f, 0.45f) };
        puff = dust.transform;
        puff.gameObject.SetActive(false);
    }

    // Short filtered noise: enough for a suppressed shot and a dry click.
    static AudioClip Noise(string name, float seconds, float fade, float bright)
    {
        const int rate = 22050;
        var data = new float[(int)(rate * seconds)];
        var random = new System.Random(3);
        float low = 0;
        for (int i = 0; i < data.Length; i++)
        {
            low += bright * ((float)random.NextDouble() * 2 - 1 - low);
            data[i] = low * Mathf.Exp(-fade * i / rate) * 0.9f;
        }
        var clip = AudioClip.Create(name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Testing: ?guntest starts a few steps behind a guard who stands still.
    void GunTest()
    {
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None))
        {
            g.standStill = true;
            body.enabled = false;
            transform.position = g.transform.position - g.transform.forward * 4.5f + Vector3.up * 0.05f;
            transform.rotation = g.transform.rotation;
            yaw = transform.eulerAngles.y; pitch = 4;
            body.enabled = true;
            var lamp = new GameObject("work light").AddComponent<Light>();
            lamp.type = LightType.Point; lamp.range = 14; lamp.intensity = 12;
            lamp.transform.position = transform.position + new Vector3(0, 3.2f, 1.5f);
        }
    }

    // ---- buttons ----

    Rect AimButton() { var b = Button(); b.x -= b.width * 1.2f; return b; }
    Rect FireButton() { var b = AimButton(); b.y += b.height * 1.2f; return b; }

    bool GunTouched(Vector2 at)
    {
        if (climb != Climb.None) return false;
        if (AimButton().Contains(at)) { AimPressed(); return true; }
        if (aiming && FireButton().Contains(at)) { Fire(); return true; }
        return false;
    }

    void AimPressed()
    {
        if (climb != Climb.None) return;
        if (inCover) LeaveCover();
        aiming = !aiming;
        if (!aiming) backwards = false;
        act = -1; standAt = -1;
        Debug.Log("GUN aiming " + aiming);
    }

    void Reload()
    {
        if (rounds == Magazine || Time.time < reloadUntil) return;
        reloadUntil = Time.time + 1.4f;
        rounds = Magazine;
        speaker.PlayOneShot(click);
    }

    // ---- moving while aiming: he faces where the camera looks, the legs follow the stick ----

    void AimUpdate(Vector2 stick)
    {
        float dt = Time.deltaTime, push = stick.magnitude;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, yaw, 0), 1 - Mathf.Exp(-16 * dt));
        float want = push > 0.1f ? (crouched ? CrouchSpeed : WalkSpeed) * Mathf.Min(1, push * 1.4f) : 0;
        speed = Mathf.MoveTowards(speed, want, 10 * dt);
        var dir = push > 0.1f ? Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y).normalized : transform.forward;
        float turn = push > 0.1f ? Vector3.SignedAngle(transform.forward, dir, Vector3.up) : 0;
        backwards = Mathf.Abs(turn) > 110;
        if (backwards) turn = Mathf.DeltaAngle(180, turn);
        legTurn = Mathf.MoveTowards(legTurn, Mathf.Clamp(turn, -80, 80), 360 * dt);
        fall = body.isGrounded ? -2 : fall - 9.81f * dt;
        var before = transform.position;
        body.Move((dir * speed + Vector3.up * fall) * dt);
        var moved = transform.position - before; moved.y = 0;
        Speed = dt > 0 ? moved.magnitude / dt : 0;
        Animate(Speed);
    }

    // Turn the hips towards where he walks and keep the chest on the target.
    void AimLegs()
    {
        var hips = Bone(HumanBodyBones.Hips); var spine = Bone(HumanBodyBones.Spine);
        hips.rotation = Quaternion.AngleAxis(legTurn, Vector3.up) * hips.rotation;
        spine.rotation = Quaternion.AngleAxis(-legTurn, Vector3.up) * spine.rotation;
    }

    // ---- the gun and the arms, after the camera is placed ----

    bool Solidly(Vector3 from, Vector3 dir, float far, out RaycastHit best)
    {
        best = default;
        float near = far;
        foreach (var h in Physics.RaycastAll(from, dir, far, ~0, QueryTriggerInteraction.Ignore))
            if (h.distance < near && h.transform != transform && h.collider.name != "barrier") { near = h.distance; best = h; }
        return near < far;
    }

    void GunPose()
    {
        if (!gun) return;
        aimBlend = Mathf.MoveTowards(aimBlend, aiming ? 1 : 0, 4 * Time.deltaTime);
        kick = Mathf.MoveTowards(kick, 0, 6 * Time.deltaTime);
        flash.enabled = Time.time < flashUntil;
        float age = Time.time - puffAt;
        puff.gameObject.SetActive(age < 0.25f);
        if (age < 0.25f) puff.localScale = Vector3.one * Mathf.Lerp(0.03f, 0.16f, age / 0.25f);

        // Holstered: hanging muzzle down outside the right thigh.
        var thigh = Bone(HumanBodyBones.RightUpperLeg); var knee = Bone(HumanBodyBones.RightLowerLeg);
        var down = (knee.position - thigh.position).normalized;
        var holster = Vector3.Lerp(thigh.position, knee.position, 0.3f) + transform.right * 0.1f;
        var holsterTurn = Quaternion.LookRotation(down, transform.forward);
        if (aimBlend <= 0) { gun.SetPositionAndRotation(holster, holsterTurn); return; }

        var view = cam.transform;
        aimAt = view.position + view.forward * 40;
        // Start past the character, so things between the camera and him do not count.
        float skip = Vector3.Dot(Bone(HumanBodyBones.Head).position - view.position, view.forward);
        if (Solidly(view.position + view.forward * Mathf.Max(0, skip), view.forward, 40, out var seen)) aimAt = seen.point;

        var chest = (Bone(HumanBodyBones.LeftUpperArm).position + Bone(HumanBodyBones.RightUpperArm).position) / 2;
        var forward = (aimAt - chest).normalized;
        var across = Vector3.Cross(Vector3.up, forward).normalized;
        var up = Vector3.Cross(forward, across);
        // Head and chest tip with the aim.
        float tip = -Mathf.Asin(Mathf.Clamp(forward.y, -0.8f, 0.8f)) * Mathf.Rad2Deg * aimBlend;
        var spine = Bone(HumanBodyBones.Spine);
        spine.rotation = Quaternion.AngleAxis(tip * 0.5f, transform.right) * spine.rotation;
        chest = (Bone(HumanBodyBones.LeftUpperArm).position + Bone(HumanBodyBones.RightUpperArm).position) / 2;

        var held = chest + forward * (0.44f - kick * 0.05f) + across * 0.05f - up * (0.07f - kick * 0.03f);
        var heldTurn = Quaternion.LookRotation(Quaternion.AngleAxis(-kick * 9, across) * forward, up);
        float draw = Mathf.SmoothStep(0, 1, aimBlend);
        gun.SetPositionAndRotation(Vector3.Lerp(holster, held, draw), Quaternion.Slerp(holsterTurn, heldTurn, draw));

        float armed = Mathf.Clamp01(aimBlend * 2);
        var right = gun.right;
        Hold(1, gun.TransformPoint(0.025f, 0, -0.065f), gun.forward - right * 0.3f, -gun.up, -right, armed);
        Hold(0, gun.TransformPoint(-0.04f, -0.03f, -0.045f), gun.forward + right * 0.55f - gun.up * 0.2f, -gun.up, right, Mathf.Clamp01(aimBlend * 2 - 1));
    }

    // Put a wrist on the gun, turn the hand so the fingers wrap the grip, and curl them.
    void Hold(int side, Vector3 wrist, Vector3 fingers, Vector3 knuckles, Vector3 palm, float weight)
    {
        if (weight <= 0) return;
        bool left = side == 0;
        Reach(side, wrist, transform.right * (left ? -1 : 1) - Vector3.up, weight);
        var hand = Bone(Limbs[side * 3 + 2]);
        var index = Bone(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        var middle = Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        var little = Bone(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
        if (!index || !middle || !little) return;
        var now = Quaternion.LookRotation(middle.position - hand.position, little.position - index.position);
        var want = Quaternion.LookRotation(fingers, knuckles);
        hand.rotation = Quaternion.Slerp(hand.rotation, want * Quaternion.Inverse(now) * hand.rotation, weight);
        // Which way round the knuckle line bends the fingers into the palm.
        var line = (little.position - index.position).normalized;
        float way = Vector3.Dot(Quaternion.AngleAxis(30, line) * (middle.position - hand.position), palm) > 0 ? 1 : -1;
        // Four fingers in a row (index to little), three joints each.
        var first = left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal;
        for (int finger = 0; finger < 4; finger++)
            for (int joint = 0; joint < 2; joint++)
            {
                var bone = Bone(first + finger * 3 + joint);
                if (!bone) continue;
                float bend = finger == 0 && !left ? 20 : joint == 0 ? 55 : 70;   // the trigger finger stays straighter
                bone.rotation = Quaternion.AngleAxis(way * bend * weight, line) * bone.rotation;
            }
    }

    void Fire()
    {
        if (!aiming || aimBlend < 0.9f || Time.time < nextShot || Time.time < reloadUntil) return;
        nextShot = Time.time + 0.3f;
        if (rounds == 0) { Reload(); return; }
        rounds--;
        var muzzle = gun.TransformPoint(0, 0.077f, 0.29f);
        var dir = (aimAt - muzzle).normalized;
        kick = 1;
        flash.transform.position = muzzle + dir * 0.05f;
        flashUntil = Time.time + 0.05f;
        speaker.PlayOneShot(pop);
        var guards = FindObjectsByType<Guard>(FindObjectsSortMode.None);
        var end = muzzle + dir * 60;
        if (Solidly(muzzle, dir, 60, out var hit))
        {
            end = hit.point;
            var guard = hit.collider.GetComponentInParent<Guard>();
            if (guard) guard.Hit(hit.point.y - guard.transform.position.y > 1.48f, dir);
            else { puff.position = hit.point + hit.normal * 0.03f; puffAt = Time.time; }
            Debug.Log($"GUN shot hit {hit.collider.name} at {hit.point} rounds={rounds}");
        }
        else Debug.Log($"GUN shot missed rounds={rounds}");
        foreach (var g in guards) { g.Hear(end); g.Hear(transform.position); }
        if (rounds == 0) Reload();
    }

    void GunGUI()
    {
        if (climb != Climb.None) return;
        var a = AimButton();
        var style = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Max(10, (int)(a.width / 6.5f)) };
        GUI.Button(new Rect(a.x, Screen.height - a.yMax, a.width, a.height), aiming ? "LOWER" : "AIM", style);
        if (Time.timeSinceLevelLoad < 10)
            GUI.Label(new Rect(0, 0, Screen.width - 10, 30), "Pistol model: Springfield XD-MOD2 by Orshia 3D (CC BY)",
                new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(10, Screen.width / 75), alignment = TextAnchor.UpperRight });
        if (!aiming) return;
        var f = FireButton();
        GUI.Button(new Rect(f.x, Screen.height - f.yMax, f.width, f.height), "FIRE", style);
        GUI.Label(new Rect(f.x, Screen.height - f.yMax - f.height * 0.45f, f.width, f.height * 0.45f),
            Time.time < reloadUntil ? "RELOADING" : rounds + " / " + Magazine,
            new GUIStyle(GUI.skin.label) { fontSize = style.fontSize, alignment = TextAnchor.MiddleCenter });
        if (aimBlend < 0.9f) return;
        float x = Screen.width / 2f, y = Screen.height / 2f, s = Mathf.Max(2, Screen.height / 240f);
        GUI.color = new Color(1, 1, 1, 0.85f);
        foreach (var d in new[] { new Vector2(0, 0), new Vector2(4, 0), new Vector2(-4, 0), new Vector2(0, 4), new Vector2(0, -4) })
            GUI.DrawTexture(new Rect(x + d.x * s - s / 2, y + d.y * s - s / 2, s, s), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}

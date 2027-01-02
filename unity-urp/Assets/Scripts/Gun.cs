using UnityEngine;

// The silenced pistol. It rides on the right thigh; AIM brings it up in both hands, and the arms
// follow wherever the camera looks, standing, walking or crouched.
public partial class Player
{
    public Transform gun;   // barrel along +z, grip at the origin

    const int Magazine = 12;
    bool aiming, backwards;
    float aimBlend, legTurn, flashUntil, reloadUntil, nextShot;
    int rounds = Magazine;
    Vector3 aimAt, muzzleTo;
    Light flash;
    AudioSource speaker;
    
    void GunStart()
    {
        flash = new GameObject("muzzle flash").AddComponent<Light>();
        flash.type = LightType.Point; flash.range = 4; flash.intensity = 6; flash.color = new Color(1f, 0.75f, 0.45f); flash.enabled = false;
        if (!cam.GetComponent<AudioListener>()) cam.gameObject.AddComponent<AudioListener>();
        speaker = gameObject.AddComponent<AudioSource>();
        NightStart();
        ShootStart();
    }

    Transform pouch;   // the holster on his thigh, so the pistol is not a bare stick beside his leg
    Vector3 pouchAt;

    void MakePouch(Vector3 at, Quaternion turn)
    {
        gun.SetPositionAndRotation(at, turn);
        var skin = gun.GetComponentInChildren<Renderer>();
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "holster"; box.layer = 2;
        DestroyImmediate(box.GetComponent<Collider>());
        box.GetComponent<Renderer>().sharedMaterial = skin.sharedMaterial;
        box.transform.localScale = new Vector3(0.055f, 0.11f, 0.15f);
        pouch = box.transform;
        pouchAt = Quaternion.Inverse(turn) * (skin.bounds.center - at);
    }

    // Testing: ?guntest starts a few steps behind a guard who stands still.
    void GunTest()
    {
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None))
        {
            g.standStill = !Application.absoluteURL.Contains("firefight");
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

    // ---- using it ----

    void AimPressed()
    {
        if (climb != Climb.None) return;
        if (inCover) LeaveCover();
        aiming = !aiming;
        if (!aiming) { backwards = false; walkClip = 1; }
        act = -1; standAt = -1;
        Debug.Log("GUN aiming " + aiming);
    }

    void Reload()
    {
        if (rounds == Magazine || Time.time < reloadUntil) return;
        reloadUntil = Time.time + ReloadTime;
        rounds = Magazine;
        Say("reload", 0.7f, 0.03f);
    }

    // ---- moving while aiming: he faces where the camera looks, the legs follow the stick ----

    void AimUpdate(Vector2 stick)
    {
        float dt = Time.deltaTime, push = stick.magnitude;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, yaw, 0), 1 - Mathf.Exp(-16 * dt));
        float want = push > 0.1f ? (crouched ? CrouchSpeed : WalkSpeed) * Mathf.Min(1, push * 1.4f) * Drag : 0;
        speed = Mathf.MoveTowards(speed, want, 10 * dt);
        var dir = push > 0.1f ? Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y).normalized : transform.forward;
        float turn = push > 0.1f ? Vector3.SignedAngle(transform.forward, dir, Vector3.up) : 0;
        walkClip = 1;
        backwards = false;
        if (crouched)
        {
            // Only one crouched walk: turn the legs, or play it backwards.
            backwards = Mathf.Abs(turn) > 110;
            if (backwards) turn = Mathf.DeltaAngle(180, turn);
        }
        else if (push > 0.1f)
        {
            // Real steps to the side and back; the hips only make up the difference.
            if (Mathf.Abs(turn) > 130) { walkClip = clips.Length - 1; turn = Mathf.DeltaAngle(180, turn); }
            else if (turn > 50) { walkClip = clips.Length - 2; turn -= 90; }
            else if (turn < -50) { walkClip = clips.Length - 3; turn += 90; }
        }
        legTurn = Mathf.MoveTowards(legTurn, Mathf.Clamp(turn, -50, 50), 360 * dt);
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
        // The side steps turn the whole body; bring the chest back onto the target.
        float turned = legTurn + (hipYaw != null && weights != null && walkClip > 1 ? hipYaw[walkClip] * weights[walkClip] : 0);
        spine.rotation = Quaternion.AngleAxis(-turned, Vector3.up) * spine.rotation;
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
        Recoil();
        flash.enabled = Time.time < flashUntil;

        // Holstered: hanging muzzle down outside the right thigh.
        var thigh = Bone(HumanBodyBones.RightUpperLeg); var knee = Bone(HumanBodyBones.RightLowerLeg);
        var down = (knee.position - thigh.position).normalized;
        var holster = Vector3.Lerp(thigh.position, knee.position, 0.3f) + transform.right * 0.1f;
        var holsterTurn = Quaternion.LookRotation(down, transform.forward);
        if (!pouch) MakePouch(holster, holsterTurn);
        pouch.SetPositionAndRotation(holster + holsterTurn * pouchAt, holsterTurn);
        if (aimBlend <= 0) { gun.SetPositionAndRotation(holster, holsterTurn); return; }

        var view = cam.transform;
        aimAt = view.position + view.forward * 40;
        // Start past the character, so things between the camera and him do not count.
        float skip = Vector3.Dot(Bone(HumanBodyBones.Head).position - view.position, view.forward);
        if (Solidly(view.position + view.forward * Mathf.Max(0, skip), view.forward, 40, out var seen)) aimAt = seen.point;

        Assist(view);

        var chest = (Bone(HumanBodyBones.LeftUpperArm).position + Bone(HumanBodyBones.RightUpperArm).position) / 2;
        var forward = (aimAt - chest).normalized;
        var across = Vector3.Cross(Vector3.up, forward).normalized;
        var up = Vector3.Cross(forward, across);
        // Head and chest tip with the aim, lean into the gun, and take the kick.
        float tip = -Mathf.Asin(Mathf.Clamp(forward.y, -0.8f, 0.8f)) * Mathf.Rad2Deg;
        var spine = Bone(HumanBodyBones.Spine);
        spine.rotation = Quaternion.AngleAxis((tip * 0.5f + 6 - recoil * 7) * aimBlend, transform.right) * spine.rotation;
        var neck = Bone(HumanBodyBones.Head);
        neck.rotation = Quaternion.AngleAxis(8 * aimBlend, transform.right) * neck.rotation;   // cheek down to the sights
        chest = (Bone(HumanBodyBones.LeftUpperArm).position + Bone(HumanBodyBones.RightUpperArm).position) / 2;

        // Sights up at eye level.
        var held = chest + forward * (0.46f - recoil * 0.09f) + across * 0.03f + up * (0.05f + recoil * 0.05f);
        var heldTurn = Quaternion.LookRotation(Quaternion.AngleAxis(-recoil * 22, across) * forward, up);
        float r = Reloading;
        ReloadPose(r, chest, forward, across, up, ref held, ref heldTurn);
        // Drawn in an arc: out of the holster, up close to the chest, then pushed out to the target.
        float draw = Mathf.SmoothStep(0, 1, aimBlend);
        var close = chest + forward * 0.16f + across * 0.12f - up * 0.1f;
        var path = Vector3.Lerp(Vector3.Lerp(holster, close, draw), Vector3.Lerp(close, held, draw), draw);
        gun.SetPositionAndRotation(path, Quaternion.Slerp(holsterTurn, heldTurn, Mathf.Clamp01(draw * 1.5f)));

        float armed = Mathf.Clamp01(aimBlend * 2);
        var right = gun.right;
        Hold(1, gun.TransformPoint(0.025f, 0, -0.065f), gun.forward - right * 0.3f, -gun.up, -right, armed);
        var support = LeftHand(r, gun.TransformPoint(-0.04f, -0.03f, -0.045f), out float magazine);
        Hold(0, support, gun.forward + right * 0.55f - gun.up * 0.2f, -gun.up, right, Mathf.Clamp01(aimBlend * 2 - 1));
        spare.gameObject.SetActive(magazine > 0);
        if (magazine > 0) spare.SetPositionAndRotation(Bone(HumanBodyBones.LeftHand).position + gun.up * 0.04f + right * 0.03f, gun.rotation);
    }

    // A thumb is not a mouse: a crosshair close to a man in plain sight goes to his chest.
    void Assist(Transform view)
    {
        float near = 5;   // degrees
        var chosen = aimAt;
        foreach (var g in Guard.All)
        {
            if (g.Down) continue;
            if (Gore.Strike(g.gameObject, new Ray(view.position, view.forward), out _, out _)) return;   // already on him: head shots stay yours
            var at = g.transform.position + Vector3.up * 1.25f;
            float off = Vector3.Angle(view.forward, at - view.position);
            if (off >= near || Vector3.Distance(view.position, at) > 35) continue;
            if (Solidly(transform.position + Vector3.up * 1.6f, (at - transform.position - Vector3.up * 1.6f).normalized, 40, out var hit) && !hit.collider.GetComponentInParent<Guard>()) continue;
            near = off; chosen = at;
        }
        aimAt = chosen;
    }

    void Hold(int side, Vector3 wrist, Vector3 fingers, Vector3 knuckles, Vector3 palm, float weight) =>
        Arms.Hold(GetComponent<Animator>(), side, wrist, fingers, knuckles, palm, weight);

    // False while the pistol is not ready yet, so a press on FIRE can wait for it.
    bool Fire()
    {
        if (!aiming || aimBlend < 0.9f || Time.time < nextShot || Time.time < reloadUntil) return false;
        nextShot = Time.time + 0.3f;
        if (rounds == 0) { Reload(); return true; }
        rounds--;
        var muzzle = gun.TransformPoint(0, 0.077f, 0.29f);
        var dir = (aimAt - muzzle).normalized;
        Flash(muzzle, dir);
        Say("shot", 0.8f, 0.04f);
        var guards = FindObjectsByType<Guard>(FindObjectsSortMode.None);
        var end = muzzle + dir * 60;
        // A man is only hit where his body really is: past an arm or between the legs the bullet flies on.
        var from = muzzle;
        bool struck = false;
        for (int tries = 0; tries < 3 && !struck && Solidly(from, dir, 60, out var hit); tries++)
        {
            end = hit.point;
            var guard = hit.collider.GetComponentInParent<Guard>();
            if (guard)
            {
                if (Gore.Strike(guard.gameObject, new Ray(muzzle, dir), out var at, out var out_))
                {
                    end = at; struck = true; hitAt = Time.time;
                    SayAt("flesh", at, 0.8f);
                    guard.Hit(at, out_, dir);
                    if (guard.Down) SayAt("body", guard.transform.position, 0.9f);
                    Debug.Log($"GUN hit a guard rounds={rounds}");
                }
                else from = hit.point + dir * 0.65f;
                continue;
            }
            struck = true;
            var barrel = hit.collider.GetComponentInParent<Barrel>();
            if (barrel) barrel.Detonate();
            Impact(hit, false);
            SayAt("ricochet", hit.point, 0.5f);
            Debug.Log($"GUN shot hit {hit.collider.name} at {hit.point} rounds={rounds}");
        }
        if (!struck) Debug.Log($"GUN shot missed rounds={rounds}");
        foreach (var g in guards) { g.Hear(end); g.Hear(transform.position); }
        if (rounds == 0) Reload();
        return true;
    }
}

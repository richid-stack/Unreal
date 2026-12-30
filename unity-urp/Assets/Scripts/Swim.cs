using UnityEngine;

// The pool: falling in, wading where it is shallow, swimming where it is deep, holding his breath, climbing out.
public partial class Player
{
    public Vector4 pool;        // x0, x1, z0, z1
    public float waterY = -0.12f;

    const int FallMove = 20, TreadMove = 21, SwimMove = 22;
    const float SwimBelow = 1.3f, SwimFeet = 1.2f, Breath = 12;

    bool inWater, swimming, diving;
    float stir, breath = 1, rise, swimClock, lift01, fallClock, nextStroke;
    ParticleSystem spray;
    AudioClip splash;

    public bool Submerged => inWater && breath > 0 && (swimming ? diving : crouched);

    bool OverPool => transform.position.x > pool.x && transform.position.x < pool.y && transform.position.z > pool.z && transform.position.z < pool.w;

    void SwimStart()
    {
        spray = Cloud("spray", puffLook, new Color(0.65f, 0.82f, 0.95f, 0.8f), 0, 1);
        splash = Noise("splash", 0.8f, 2, 0.55f);
    }

    void Splash(Vector3 at, float force)
    {
        at.y = waterY + 0.05f;
        Burst(spray, at, Mathf.RoundToInt(14 + 60 * force), 0.35f, 0.8f + 2 * force, 1.5f + 3 * force, 0.09f + 0.12f * force, 0.5f + 0.4f * force);
        speaker.pitch = Random.Range(0.85f, 1.15f);
        speaker.PlayOneShot(splash, 0.2f + 0.8f * force);
        if (watcher && !watcher.Down && force > 0.2f) watcher.Hear(at, 4 + 14 * force);
    }

    // True while the water has him; the dry-land code is skipped.
    bool WaterUpdate(Vector2 stick)
    {
        float dt = Time.deltaTime;
        bool wet = climb == Climb.None && OverPool && transform.position.y < waterY - 0.3f;
        if (!wet)
        {
            inWater = swimming = diving = false;
            breath = Mathf.Min(1, breath + dt / 4);
            return false;
        }
        if (!inWater)
        {
            inWater = true;
            float hit = Mathf.Clamp01(-fall / 6 + Speed / 12);
            rise = Mathf.Max(fall, -5) * 0.6f;
            Splash(transform.position, hit);
            if (aiming) AimPressed();
            if (inCover) LeaveCover();
            DroneBack();
            readying = false; throwTime = -1;
            Debug.Log("WATER in");
        }

        float depth = Physics.Raycast(new Vector3(transform.position.x, waterY, transform.position.z), Vector3.down, out var floor, 5, Solid, QueryTriggerInteraction.Ignore) ? waterY - floor.point.y : 5;
        bool deep = depth > SwimBelow;
        if (deep != swimming) { swimming = deep; diving = false; if (deep && crouched) ToggleCrouch(); Debug.Log("WATER " + (deep ? "swimming" : "wading")); }

        float push = stick.magnitude;
        float top = swimming ? (sprinting ? 2.0f : 1.1f) : crouched ? 0.8f : sprinting ? 1.8f : 1.1f;
        speed = Mathf.MoveTowards(speed, push > 0.1f ? top * Mathf.Min(1, push * 1.4f) : 0, 3 * dt);
        if (push > 0.1f)
        {
            var dir = Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 1 - Mathf.Exp(-5 * dt));
        }
        // Water carries him: a plunge slows, then he bobs back up. Wading, he sinks gently to the floor.
        if (swimming)
        {
            float want = (waterY - SwimFeet - transform.position.y) * 2.5f;
            rise = Mathf.Lerp(rise, want, 1 - Mathf.Exp(-3 * dt));
        }
        else rise = body.isGrounded ? -1 : Mathf.MoveTowards(rise, -1.2f, 12 * dt);
        fall = rise;
        var before = transform.position;
        body.Move((transform.forward * speed + Vector3.up * rise) * dt);
        var moved = transform.position - before; moved.y = 0;
        Speed = dt > 0 ? moved.magnitude / dt : 0;

        // Holding his breath.
        if (Submerged)
        {
            breath -= dt / Breath;
            if (breath <= 0)
            {
                breath = 0; diving = false;
                if (crouched) ToggleCrouch();
                Splash(transform.position, 0.45f);   // bursts up gasping
            }
        }
        else breath = Mathf.Min(1, breath + dt / 4);

        if (Speed > 1.3f && !Submerged && Time.time > nextStroke)
        {
            nextStroke = Time.time + 0.45f;
            Splash(transform.position + transform.forward * 0.4f, 0.22f);
        }

        canClimb = FindLedge(out ahead);
        canCover = false;

        if (swimming)
        {
            int move = Speed > 0.25f ? SwimMove : TreadMove;
            swimClock += dt * (move == SwimMove ? Mathf.Clamp(Speed / 0.9f, 0.7f, 1.8f) : 1);
            Play(move, Mathf.Repeat(swimClock / clips[move].length, 1));
            Animate(0);
        }
        else { act = -1; Animate(Speed); }
        return true;
    }

    // Falling from the edge: arms out until the water takes him.
    void Falling()
    {
        bool airborne = climb == Climb.None && OverPool && !body.isGrounded && transform.position.y > waterY - 0.3f;
        if (!airborne) { fallClock = 0; return; }
        fallClock += Time.deltaTime;
        Play(FallMove, Mathf.Repeat(fallClock / clips[FallMove].length, 1));
    }

    // After the animation: put his head where it belongs against the water line.
    void SwimPose()
    {
        stir = Mathf.MoveTowards(stir, inWater ? 0.25f + Mathf.Clamp01(Speed / 1.5f) * 0.75f : 0, Time.deltaTime);
        Shader.SetGlobalVector("_Swimmer", new Vector4(transform.position.x, transform.position.z, 0, stir));
        var hips = Bone(HumanBodyBones.Hips); var head = Bone(HumanBodyBones.Head);
        float target = 0;
        if (inWater && (swimming || Submerged))
        {
            float level = Submerged ? waterY - 0.45f : waterY + 0.1f;
            target = level - head.position.y;
        }
        lift01 = Mathf.MoveTowards(lift01, target, 2.5f * Time.deltaTime);
        if (lift01 != 0) hips.position += Vector3.up * lift01;
    }
}

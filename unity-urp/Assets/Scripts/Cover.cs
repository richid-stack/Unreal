using UnityEngine;

// Cover: crouch with the back against a wall or low object, slide along it, lean out at the ends.
// The moves are Mixamo clips from the private asset library (fetched at build time).
public partial class Player
{
    public bool InCover => inCover;

    // Clip indices, in the order the scene builder lists them after the climbing moves.
    const int CoverLeft = 13, CoverRight = 14, PeekLeft = 15, PeekRight = 16, SneakLeft = 17, SneakRight = 18;
    const float CoverGap = 0.33f, CoverSpeed = 1.0f;

    bool inCover, canCover, coverReleased, settled;
    RaycastHit coverAhead;
    Vector3 coverNormal, coverSpot;
    float coverTime, sneakTime, lean, coverSide = -1, shoulder = 0.35f;

    // Something at least 0.8 m high close by: in front first, then where the camera looks, then behind.
    bool FindCover(out RaycastHit wall)
    {
        foreach (var dir in new[] { transform.forward, Quaternion.Euler(0, yaw, 0) * Vector3.forward, -transform.forward })
        {
            if (!Physics.Raycast(transform.position + Vector3.up * 0.8f, dir, out wall, 1.1f, Solid, QueryTriggerInteraction.Ignore) || Mathf.Abs(wall.normal.y) > 0.3f) continue;
            var n = wall.normal; n.y = 0; n.Normalize();
            var along = Vector3.Cross(Vector3.up, n);
            // Not a thin post: the wall has to carry on to at least one side.
            var back = wall.point + n * 0.3f;
            if (!Physics.Raycast(back + along * 0.25f, -n, 0.5f, Solid, QueryTriggerInteraction.Ignore) &&
                !Physics.Raycast(back - along * 0.25f, -n, 0.5f, Solid, QueryTriggerInteraction.Ignore)) continue;
            var at = wall.point + n * CoverGap; at.y = transform.position.y;
            if (Physics.CheckCapsule(at + Vector3.up * 0.4f, at + Vector3.up * 0.9f, 0.26f, Solid, QueryTriggerInteraction.Ignore)) continue;
            return true;
        }
        wall = default;
        return false;
    }

    void CoverPressed()
    {
        if (inCover) { LeaveCover(); return; }
        if (climb != Climb.None || !canCover || aiming) return;
        coverNormal = coverAhead.normal; coverNormal.y = 0; coverNormal.Normalize();
        coverSpot = coverAhead.point + coverNormal * CoverGap;
        if (!crouched) ToggleCrouch();
        inCover = true; coverReleased = settled = false; standAt = -1;
        coverTime = lean = 0; speed = Speed = 0;
        Debug.Log("COVER in at " + coverSpot);
    }

    void LeaveCover()
    {
        inCover = false; act = -1;
        Debug.Log("COVER out");
    }

    // Does the wall carry on to that coverSide (+1 is his right)?
    bool WallGoesOn(float s) => Physics.Raycast(transform.position + transform.right * s * 0.32f + Vector3.up * 0.7f, -coverNormal, 0.75f, Solid, QueryTriggerInteraction.Ignore);

    void CoverUpdate(Vector2 stick)
    {
        float dt = Time.deltaTime;
        coverTime += dt;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(coverNormal), 1 - Mathf.Exp(-14 * dt));
        var want = Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y);
        if (stick.magnitude < 0.2f) coverReleased = true;
        // Pull away from the wall to leave.
        if (coverReleased && Vector3.Dot(want, coverNormal) > 0.75f) { LeaveCover(); return; }

        var before = transform.position;
        var step = Vector3.zero;
        // First step back against the wall, whatever the frame rate.
        if (!settled)
        {
            var to = coverSpot - before; to.y = 0;
            step = Vector3.ClampMagnitude(to, Mathf.Max(3 * dt, 0.05f));
            settled = to.magnitude <= step.magnitude + 0.01f || coverTime > 1.5f;
        }

        float along = Vector3.Dot(want, transform.right);
        bool peek = false, sliding = false, gliding = step != Vector3.zero;
        if (!gliding && Mathf.Abs(along) > 0.35f)
        {
            float s = Mathf.Sign(along);
            coverSide = s;
            if (WallGoesOn(s)) { sliding = true; step = transform.right * s * CoverSpeed * Mathf.Min(1, Mathf.Abs(along) * 1.3f) * dt; }
            else peek = true;
        }
        fall = body.isGrounded ? -2 : fall - 9.81f * dt;
        body.Move(step + Vector3.up * fall * dt);
        var moved = transform.position - before; moved.y = 0;
        Speed = dt > 0 && !gliding ? moved.magnitude / dt : 0;

        lean = Mathf.MoveTowards(lean, peek ? 1 : 0, 3 * dt);
        if (sliding && Speed > 0.15f)
        {
            sneakTime += dt * Speed / CoverSpeed / 1.2f;
            Play(coverSide > 0 ? SneakRight : SneakLeft, Mathf.Repeat(sneakTime, 1));
        }
        // The corner clip leans furthest a quarter of the way through.
        else if (lean > 0.01f) Play(coverSide > 0 ? PeekRight : PeekLeft, 0.27f * Mathf.SmoothStep(0, 1, lean));
        else Play(coverSide > 0 ? CoverRight : CoverLeft, Mathf.Repeat(coverTime / 2.6f, 1));
        Animate(0);
    }
}

using UnityEngine;

// Climbing: find a ledge in front, jump and grab it, hang, move along it, pull up or drop.
// The high-ledge moves are Mixamo clips from the private asset library (fetched at build time);
// the low vault is ClimbUp_1m from Assets/Moves.
public partial class Player
{
    enum Climb { None, Grab, Hang, Mantle, Drop }
    struct Ledge { public Vector3 edge, normal; public float height, stand; public bool crouch; }

    const float HangFrom = 2.1f, MaxLedge = 3.0f;
    const int Solid = ~(1 << 2);   // layer 2: the player, the guard and the invisible barriers

    Climb climb;
    Ledge ledge, ahead;
    bool canClimb, released;
    float climbTime, shimmy, shimmyTime, standAt = -1;
    Vector3 climbFrom, ground;

    // Is there a ledge we can reach straight ahead?
    bool FindLedge(out Ledge l)
    {
        l = default;
        var feet = transform.position;
        float nearest = 0.95f; var face = new RaycastHit();
        foreach (var h in new[] { 0.5f, 0.9f, 1.4f, 1.9f, 2.4f })
            if (Physics.Raycast(feet + Vector3.up * h, transform.forward, out var hit, nearest, Solid, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.3f)
            { nearest = hit.distance; face = hit; }
        if (nearest >= 0.95f) return false;
        var n = face.normal; n.y = 0; n.Normalize();
        var over = face.point - n * 0.12f; over.y = feet.y + MaxLedge + 0.3f;
        if (!Physics.Raycast(over, Vector3.down, out var top, MaxLedge, Solid, QueryTriggerInteraction.Ignore) || top.normal.y < 0.8f) return false;
        l.height = top.point.y - feet.y;
        if (l.height < 0.45f || l.height > MaxLedge) return false;
        // The real front edge at the top (a wall cap sticks out a little).
        var probe = new Vector3(face.point.x, top.point.y - 0.04f, face.point.z) + n * 0.5f;
        l.edge = Physics.Raycast(probe, -n, out var lip, 0.8f, Solid, QueryTriggerInteraction.Ignore) ? lip.point : probe - n * 0.5f;
        l.edge.y = top.point.y;
        l.normal = n;
        // How deep the top is, so we stand on it and not past it.
        float deep = 0.1f;
        for (float d = 0.2f; d <= 0.9f; d += 0.1f)
        {
            if (!Physics.Raycast(l.edge - n * d + Vector3.up * 0.3f, Vector3.down, out var t, 0.4f, Solid, QueryTriggerInteraction.Ignore) || Mathf.Abs(t.point.y - l.edge.y) > 0.12f) break;
            deep = d;
        }
        l.stand = Mathf.Min(0.45f, deep * 0.5f + 0.03f);
        // Only if there is room up there.
        var at = l.edge - n * l.stand;
        bool Free(float tall) => !Physics.CheckCapsule(at + Vector3.up * 0.33f, at + Vector3.up * (tall - 0.28f), 0.26f, Solid, QueryTriggerInteraction.Ignore);
        if (!Free(1.2f)) return false;
        l.crouch = !Free(1.8f);
        return true;
    }

    // One-off moves, in the order the scene builder lists them after the six walking and running clips.
    const int ClimbOver = 6, GrabMove = 7, HangMove = 8, ShimmyLeft = 9, ShimmyRight = 10, TopMove = 11, DropMove = 12;
    const float GrabTime = 1.2f, TopTime = 1.5f, VaultTime = 1.15f, DropTime = 1.6f;

    bool High => ledge.height > HangFrom;
    static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
    Vector3 OnTop => ledge.edge - ledge.normal * ledge.stand + Vector3.up * 0.03f;

    void StartClimb()
    {
        if (climb != Climb.None || !canClimb) return;
        ledge = ahead;
        if (crouched) ToggleCrouch();
        body.enabled = false;
        climbFrom = transform.position;
        transform.rotation = Quaternion.LookRotation(-ledge.normal);
        speed = Speed = 0; released = false; standAt = -1;
        Begin(High ? Climb.Grab : Climb.Mantle);
        Debug.Log($"CLIMB start height={ledge.height:F2} state={climb} edge={ledge.edge}");
    }

    void Begin(Climb c) { climb = c; climbTime = 0; }

    void Play(int move, float at) { act = move; actTime = Mathf.Clamp01(at); }

    void ClimbUpdate(Vector2 stick)
    {
        climbTime += Time.deltaTime;
        Speed = 0;
        var want = Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y);
        if (stick.magnitude < 0.2f) released = true;
        if (climb == Climb.Grab)
        {
            Play(GrabMove, climbTime / GrabTime);
            if (climbTime >= GrabTime) { Begin(Climb.Hang); released = false; Debug.Log("CLIMB hanging"); }
        }
        else if (climb == Climb.Hang)
        {
            // Stick up pulls up and stick down drops, wherever the camera is; sideways follows the screen.
            float into = released && climbTime > 0.35f && Mathf.Abs(stick.y) > Mathf.Abs(stick.x) ? stick.y : 0;
            float along = into == 0 && Mathf.Abs(stick.x) > Mathf.Abs(stick.y) ? Vector3.Dot(want, transform.right) : 0;
            if (into > 0.7f) { Begin(Climb.Mantle); Debug.Log("CLIMB pull up"); Play(TopMove, 0); }
            else if (into < -0.7f) Drop();
            else
            {
                shimmy = Mathf.Abs(along) > 0.4f && CanShimmy(Mathf.Sign(along)) ? Mathf.Sign(along) : 0;
                if (shimmy != 0)
                {
                    shimmyTime += Time.deltaTime / 1.17f;
                    ledge.edge += transform.right * shimmy * 0.48f * Time.deltaTime;
                    Play(shimmy > 0 ? ShimmyRight : ShimmyLeft, Mathf.Repeat(shimmyTime, 1));
                    Speed = 0.48f;
                }
                else Play(HangMove, Mathf.Lerp(0.45f, 1, Mathf.PingPong(Time.time * 0.4f, 1)));
            }
        }
        else if (climb == Climb.Mantle)
        {
            float t = climbTime / (High ? TopTime : VaultTime);
            Play(High ? TopMove : ClimbOver, t);
            if (t >= 1) Finish();
        }
        else
        {
            float t = climbTime / DropTime;
            Play(DropMove, t);
            if (t >= 1 || t > 0.7f && stick.magnitude > 0.3f) Landed();
        }
        Animate(0);
    }

    bool CanShimmy(float side)
    {
        var next = ledge.edge + transform.right * side * 0.45f;
        if (!Physics.Raycast(next - ledge.normal * 0.08f + Vector3.up * 0.3f, Vector3.down, out var top, 0.4f, Solid, QueryTriggerInteraction.Ignore) || Mathf.Abs(top.point.y - ledge.edge.y) > 0.08f) return false;
        var chest = next + ledge.normal * 0.4f + Vector3.down * 0.7f;
        return !Physics.CheckSphere(chest, 0.22f, Solid, QueryTriggerInteraction.Ignore);
    }

    void Drop()
    {
        ground = ledge.edge + ledge.normal * 0.55f;
        ground.y = Physics.Raycast(ground + Vector3.down * 0.3f, Vector3.down, out var floor, 6, Solid, QueryTriggerInteraction.Ignore) ? floor.point.y : climbFrom.y;
        Begin(Climb.Drop);
        Play(DropMove, 0);
        Debug.Log("CLIMB drop to " + ground);
    }

    // The clips end away from where they began: move the root under the body, then hand back to walking.
    void Settle(Vector3 at, bool crouch)
    {
        climb = Climb.None; act = -1; fall = 0;
        transform.position = at;
        body.enabled = true;
        if (crouch != crouched) ToggleCrouch();
        for (int i = 0; i < weights.Length; i++) weights[i] = i == (crouched ? 4 : 0) ? 1 : 0;
        System.Array.Clear(moves, 0, moves.Length);
    }

    void Landed()
    {
        var hips = Bone(HumanBodyBones.Hips).position;
        Settle(new Vector3(hips.x, ground.y + 0.03f, hips.z), false);
        Debug.Log("CLIMB landed at " + transform.position);
    }

    void Finish()
    {
        Settle(OnTop, true);
        if (!ledge.crouch) standAt = Time.time + 0.35f;
        Debug.Log("CLIMB on top at " + transform.position);
    }

    // ---- placing the body, after the animator each frame ----

    static readonly HumanBodyBones[] Limbs = {
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };

    Transform Bone(HumanBodyBones b) => GetComponent<Animator>().GetBoneTransform(b);

    void ClimbPose()
    {
        if (climb == Climb.None) return;
        if (climb == Climb.Grab)
        {
            float t = climbTime / GrabTime;
            transform.position = Vector3.Lerp(climbFrom, HandsRoot(), Ease(0.3f, 0.55f, t));
            Grip(Ease(0.45f, 0.58f, t));
        }
        else if (climb == Climb.Hang) { transform.position = HandsRoot(); Grip(1); }
        else if (climb == Climb.Drop)
        {
            float t = climbTime / DropTime;
            transform.position = Vector3.Lerp(HandsRoot(), FeetRoot(ground), Ease(0.22f, 0.5f, t));
            Grip(1 - Ease(0.12f, 0.25f, t));
        }
        else if (High)
        {
            // Hands hold the edge first; by the end the feet are planted on top.
            float t = climbTime / TopTime;
            transform.position = Vector3.Lerp(HandsRoot(), FeetRoot(OnTop), Ease(0.35f, 0.75f, t));
            Grip(1 - Ease(0.45f, 0.62f, t));
        }
        else
        {
            float t = Mathf.Clamp01(climbTime / VaultTime);
            var up = climbFrom; up.y = ledge.edge.y;
            var p = Vector3.Lerp(climbFrom, up, Ease(0.1f, 0.5f, t));
            var end = OnTop;
            p.x = Mathf.Lerp(climbFrom.x, end.x, Ease(0.25f, 1, t)); p.z = Mathf.Lerp(climbFrom.z, end.z, Ease(0.25f, 1, t));
            if (t > 0.5f) p.y = Mathf.Lerp(p.y, end.y, Ease(0.5f, 1, t));
            transform.position = p;
            Grip(Ease(0.05f, 0.2f, t) * (1 - Ease(0.4f, 0.55f, t)));
        }
    }

    // Root position that puts the hands on the edge, with the hips in front of the held spot.
    Vector3 HandsRoot()
    {
        var l = Bone(HumanBodyBones.LeftHand).position; var r = Bone(HumanBodyBones.RightHand).position;
        var grip = (l + r) / 2; grip.y = Mathf.Max(l.y, r.y);
        var move = ledge.edge + ledge.normal * 0.07f + Vector3.down * 0.02f - grip;
        move += transform.right * (Vector3.Dot(ledge.edge - Bone(HumanBodyBones.Hips).position, transform.right) - Vector3.Dot(move, transform.right));
        return transform.position + move;
    }

    // Root position that stands the feet on a point.
    Vector3 FeetRoot(Vector3 at)
    {
        var l = Bone(HumanBodyBones.LeftFoot).position; var r = Bone(HumanBodyBones.RightFoot).position;
        var feet = (l + r) / 2; feet.y = Mathf.Min(l.y, r.y) - 0.1f;
        return transform.position + (at - feet);
    }

    // Hands on the edge.
    void Grip(float weight)
    {
        if (weight <= 0) return;
        float high = Mathf.Max(Bone(HumanBodyBones.LeftHand).position.y, Bone(HumanBodyBones.RightHand).position.y);
        for (int side = 0; side < 2; side++)
        {
            var hand = Bone(Limbs[side * 3 + 2]);
            // A hand that is reaching for the next hold is left alone.
            float k = weight * Mathf.Clamp01(1 - (high - hand.position.y - 0.06f) / 0.1f);
            float lateral = Vector3.Dot(hand.position - ledge.edge, transform.right);
            var target = ledge.edge + transform.right * lateral + ledge.normal * 0.06f + Vector3.down * 0.02f;
            Reach(side, target, transform.right * (side == 0 ? -0.8f : 0.8f) + Vector3.down * 0.5f + ledge.normal * 0.3f, k);
        }
    }

    // Two-bone reach: 0 left arm, 1 right arm. The bend goes towards 'pole'.
    void Reach(int limb, Vector3 target, Vector3 pole, float weight)
    {
        if (weight <= 0) return;
        Transform a = Bone(Limbs[limb * 3]), b = Bone(Limbs[limb * 3 + 1]), c = Bone(Limbs[limb * 3 + 2]);
        target = Vector3.Lerp(c.position, target, weight);
        float ab = Vector3.Distance(a.position, b.position), bc = Vector3.Distance(b.position, c.position);
        var to = target - a.position;
        float d = Mathf.Clamp(to.magnitude, Mathf.Abs(ab - bc) + 0.01f, ab + bc - 0.005f);
        var dir = to.normalized;
        var side = Vector3.ProjectOnPlane(pole, dir).normalized;
        float x = (ab * ab - bc * bc + d * d) / (2 * d);
        var joint = a.position + dir * x + side * Mathf.Sqrt(Mathf.Max(0, ab * ab - x * x));
        var bend = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(b.position - a.position, joint - a.position), weight);
        a.rotation = bend * a.rotation;
        b.rotation = Quaternion.FromToRotation(c.position - b.position, target - b.position) * b.rotation;
    }
}

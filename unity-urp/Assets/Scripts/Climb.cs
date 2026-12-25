using UnityEngine;
using System.Collections.Generic;

// Climbing: find a ledge in front, jump and grab it, hang, move along it, pull up or drop.
// The body shapes while climbing come from points tracked in a real climbing video (Resources/climb_motion.json).
public partial class Player
{
    [System.Serializable] public class Frame { public float[] v; }
    [System.Serializable] public class Motion { public string name; public Frame[] frames; }
    [System.Serializable] public class Motions { public Motion[] clips; }

    enum Climb { None, Grab, Hang, Mantle }
    struct Ledge { public Vector3 edge, normal; public float height, stand; public bool crouch; }

    const float HangFrom = 2.1f, MaxLedge = 3.0f;
    const int Solid = ~(1 << 2);   // layer 2: the player, the guard and the invisible barriers

    Climb climb;
    Ledge ledge, ahead;
    bool canClimb, released;
    float climbTime, poseWeight, shimmy, shimmyTime;
    Vector3 climbFrom;
    readonly Dictionary<string, Frame[]> motion = new Dictionary<string, Frame[]>();
    string clip = "hang";
    float clipPos;

    void LoadMotion()
    {
        var text = Resources.Load<TextAsset>("climb_motion");
        if (!text) { Debug.Log("CLIMB no motion data"); return; }
        foreach (var m in JsonUtility.FromJson<Motions>(text.text).clips) motion[m.name] = m.frames;
        Debug.Log("CLIMB motion clips=" + motion.Count);
    }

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

    void StartClimb()
    {
        if (climb != Climb.None || !canClimb) return;
        ledge = ahead;
        if (crouched) ToggleCrouch();
        body.enabled = false;
        climbFrom = transform.position;
        transform.rotation = Quaternion.LookRotation(-ledge.normal);
        speed = Speed = 0; released = false;
        if (ledge.height > HangFrom) Begin(Climb.Grab, "grab"); else Begin(Climb.Mantle, "pull");
        Debug.Log($"CLIMB start height={ledge.height:F2} state={climb} edge={ledge.edge}");
    }

    void Begin(Climb c, string name) { climb = c; climbTime = 0; clip = name; clipPos = 0; }

    void ClimbUpdate(Vector2 stick)
    {
        climbTime += Time.deltaTime;
        Speed = 0;
        Animate(0);
        var want = Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y);
        if (stick.magnitude < 0.2f) released = true;
        if (climb == Climb.Grab)
        {
            float t = Mathf.Clamp01(climbTime / 0.6f);
            clipPos = t; poseWeight = Mathf.Clamp01(t * 2.5f);
            if (t >= 1) { Begin(Climb.Hang, "hang"); released = false; Debug.Log("CLIMB hanging"); }
        }
        else if (climb == Climb.Hang)
        {
            poseWeight = 1;
            float into = released ? Vector3.Dot(want, transform.forward) : 0;
            float along = Vector3.Dot(want, transform.right);
            shimmy = 0;
            if (into > 0.7f) { climbFrom = transform.position; Begin(Climb.Mantle, "pull"); Debug.Log("CLIMB pull up"); return; }
            if (into < -0.7f) { Drop(); return; }
            if (Mathf.Abs(along) > 0.4f && CanShimmy(Mathf.Sign(along))) shimmy = Mathf.Sign(along);
            if (shimmy != 0)
            {
                ledge.edge += transform.right * shimmy * 0.55f * Time.deltaTime;
                clip = "shimmy"; shimmyTime += Time.deltaTime * 0.45f * shimmy;
                clipPos = Mathf.PingPong(shimmyTime + 100, 1);
                Speed = 0.55f;
            }
            else { clip = "hang"; clipPos = Mathf.PingPong(Time.time * 0.35f, 1); }
        }
        else
        {
            float length = ledge.height > HangFrom ? 1.3f : 0.55f + ledge.height * 0.25f;
            float t = climbTime / length;
            clipPos = Mathf.Clamp01(t / 0.45f);
            // High ledge: pull with the arms first, then swing up and over. Low ledge: just vault up.
            poseWeight = ledge.height > HangFrom ? Mathf.Clamp01((0.8f - t) / 0.3f) : 0;
            if (t >= 1) Finish();
        }
    }

    bool CanShimmy(float side)
    {
        var next = ledge.edge + transform.right * side * 0.4f;
        if (!Physics.Raycast(next - ledge.normal * 0.08f + Vector3.up * 0.3f, Vector3.down, out var top, 0.4f, Solid, QueryTriggerInteraction.Ignore) || Mathf.Abs(top.point.y - ledge.edge.y) > 0.08f) return false;
        var chest = next + ledge.normal * 0.4f + Vector3.down * 0.7f;
        return !Physics.CheckSphere(chest, 0.22f, Solid, QueryTriggerInteraction.Ignore);
    }

    void Drop()
    {
        climb = Climb.None; poseWeight = 0; fall = 0;
        var p = transform.position + ledge.normal * 0.15f;
        if (Physics.Raycast(new Vector3(p.x, ledge.edge.y - 1f, p.z), Vector3.down, out var floor, 5, Solid, QueryTriggerInteraction.Ignore)) p.y = Mathf.Max(p.y, floor.point.y + 0.02f);
        transform.position = p;
        body.enabled = true;
        Debug.Log("CLIMB drop at " + p);
    }

    void Finish()
    {
        climb = Climb.None; poseWeight = 0; fall = 0;
        transform.position = ledge.edge - ledge.normal * ledge.stand + Vector3.up * 0.03f;
        body.enabled = true;
        if (ledge.crouch != crouched) ToggleCrouch();
        Debug.Log("CLIMB on top at " + transform.position);
    }

    // ---- the body, applied after the animator each frame ----

    static readonly HumanBodyBones[] Limbs = {
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };
    static readonly int[] Points = { 0, 2, 4, 1, 3, 5, 6, 8, 10, 7, 9, 11 };   // the tracked point for each bone above

    void ClimbPose()
    {
        if (climb == Climb.None) return;
        Pose();
        if (climb == Climb.Mantle)
        {
            float length = ledge.height > HangFrom ? 1.3f : 0.55f + ledge.height * 0.25f;
            float t = Mathf.Clamp01(climbTime / length);
            var up = climbFrom; up.y = ledge.edge.y + 0.05f;
            var end = ledge.edge - ledge.normal * ledge.stand + Vector3.up * 0.03f;
            transform.position = t < 0.6f ? Vector3.Lerp(climbFrom, up, Mathf.SmoothStep(0, 1, t / 0.6f)) : Vector3.Lerp(up, end, Mathf.SmoothStep(0, 1, (t - 0.6f) / 0.4f));
            return;
        }
        var hang = HangPosition();
        if (climb == Climb.Grab)
        {
            float t = Mathf.Clamp01(climbTime / 0.6f);
            transform.position = Vector3.Lerp(climbFrom, hang, Mathf.SmoothStep(0, 1, t)) + Vector3.up * Mathf.Sin(Mathf.PI * t) * 0.12f;
            if (t > 0.6f) Grip((t - 0.6f) / 0.4f);
        }
        else { transform.position = hang; Grip(1); }
    }

    Transform Bone(HumanBodyBones b) => GetComponent<Animator>().GetBoneTransform(b);

    // Where the root must be for the hands to rest on the edge, without the body entering the wall.
    Vector3 HangPosition()
    {
        var l = Bone(HumanBodyBones.LeftHand).position; var r = Bone(HumanBodyBones.RightHand).position;
        var grip = (l + r) / 2; grip.y = Mathf.Max(l.y, r.y);
        var target = ledge.edge + ledge.normal * 0.07f + Vector3.down * 0.02f;
        var root = transform.position + (target - grip);
        var shift = root - transform.position;
        float push = 0;
        void Keep(HumanBodyBones b, float gap)
        {
            var p = Bone(b).position + shift;
            if (p.y < ledge.edge.y) push = Mathf.Max(push, gap - Vector3.Dot(p - ledge.edge, ledge.normal));
        }
        Keep(HumanBodyBones.Hips, 0.17f); Keep(HumanBodyBones.Chest, 0.18f); Keep(HumanBodyBones.Head, 0.15f);
        Keep(HumanBodyBones.LeftLowerLeg, 0.09f); Keep(HumanBodyBones.RightLowerLeg, 0.09f);
        Keep(HumanBodyBones.LeftFoot, 0.11f); Keep(HumanBodyBones.RightFoot, 0.11f);
        return root + ledge.normal * push;
    }

    // Hands that are up by the edge hold on to it exactly.
    void Grip(float weight)
    {
        float high = Mathf.Max(Bone(HumanBodyBones.LeftHand).position.y, Bone(HumanBodyBones.RightHand).position.y);
        for (int side = 0; side < 2; side++)
        {
            Transform a = Bone(Limbs[side * 3]), b = Bone(Limbs[side * 3 + 1]), c = Bone(Limbs[side * 3 + 2]);
            float k = weight * Mathf.Clamp01(1 - (high - c.position.y - 0.08f) / 0.2f);
            if (k <= 0) continue;
            float lateral = Vector3.Dot(c.position - ledge.edge, transform.right);
            var target = Vector3.Lerp(c.position, ledge.edge + transform.right * lateral + ledge.normal * 0.06f + Vector3.down * 0.02f, k);
            float ab = Vector3.Distance(a.position, b.position), bc = Vector3.Distance(b.position, c.position);
            float at = Mathf.Clamp(Vector3.Distance(a.position, target), 0.05f, ab + bc - 0.005f);
            var axis = Vector3.Cross(a.position - b.position, c.position - b.position);
            if (axis.sqrMagnitude < 1e-6f) axis = transform.right;
            float bend = Mathf.Acos(Mathf.Clamp((ab * ab + bc * bc - at * at) / (2 * ab * bc), -1, 1)) * Mathf.Rad2Deg;
            b.rotation = Quaternion.AngleAxis(bend - Vector3.Angle(a.position - b.position, c.position - b.position), axis.normalized) * b.rotation;
            a.rotation = Quaternion.FromToRotation(c.position - a.position, target - a.position) * a.rotation;
        }
    }

    // Turn each bone to point the way the person's did in the video.
    void Pose()
    {
        if (poseWeight <= 0 || !motion.TryGetValue(clip, out var frames)) return;
        float f = Mathf.Clamp01(clipPos) * (frames.Length - 1);
        int i = (int)f, j = Mathf.Min(i + 1, frames.Length - 1);
        var p = new Vector3[12];
        for (int k = 0; k < 12; k++)
        {
            var from = new Vector3(frames[i].v[k * 3], frames[i].v[k * 3 + 1], frames[i].v[k * 3 + 2]);
            var to = new Vector3(frames[j].v[k * 3], frames[j].v[k * 3 + 1], frames[j].v[k * 3 + 2]);
            p[k] = transform.TransformDirection(Vector3.Lerp(from, to, f - i));
        }
        Quaternion Part(Quaternion q) => Quaternion.Slerp(Quaternion.identity, q, poseWeight);
        var hips = Bone(HumanBodyBones.Hips);
        Vector3 Arms() => Bone(HumanBodyBones.RightUpperArm).position - Bone(HumanBodyBones.LeftUpperArm).position;
        Vector3 Legs() => Bone(HumanBodyBones.RightUpperLeg).position - Bone(HumanBodyBones.LeftUpperLeg).position;
        Vector3 Trunk() => (Bone(HumanBodyBones.RightUpperArm).position + Bone(HumanBodyBones.LeftUpperArm).position) / 2
                           - (Bone(HumanBodyBones.RightUpperLeg).position + Bone(HumanBodyBones.LeftUpperLeg).position) / 2;
        var up = (p[0] + p[1]) / 2 - (p[6] + p[7]) / 2;
        var right = p[7] - p[6];
        var want = Quaternion.LookRotation(Vector3.Cross(right, up), up);
        var have = Quaternion.LookRotation(Vector3.Cross(Legs(), Trunk()), Trunk());
        hips.rotation = Part(want * Quaternion.Inverse(have)) * hips.rotation;
        var spine = Bone(HumanBodyBones.Spine);
        spine.rotation = Part(Quaternion.FromToRotation(Trunk(), up)) * spine.rotation;
        spine.rotation = Part(Quaternion.FromToRotation(Vector3.ProjectOnPlane(Arms(), up), Vector3.ProjectOnPlane(p[1] - p[0], up))) * spine.rotation;
        for (int k = 0; k < Limbs.Length; k++)
        {
            if (k % 3 == 2) continue;
            var bone = Bone(Limbs[k]); var child = Bone(Limbs[k + 1]);
            bone.rotation = Part(Quaternion.FromToRotation(child.position - bone.position, p[Points[k + 1]] - p[Points[k]])) * bone.rotation;
        }
    }
}

using UnityEngine;

// Unity's transfer of captured motion onto our characters bends the legs inward. So the direction of
// each thigh, shin and foot is recorded from the actor when the game is built, and put back here.
[System.Serializable]
public class LegData
{
    public const int Frames = 32;
    public Vector3[] dirs;   // Frames x (left thigh, shin, foot, right thigh, shin, foot), seen from the hips' heading
    public float ankle, toe;  // heights of ankle and toe above the floor when this body stands at rest
    public bool plant;        // a foot is always on the floor in this move (not so when running)
    public bool Has => dirs != null && dirs.Length == Frames * 6;
}

public static class LegCopy
{
    public static readonly HumanBodyBones[] Bones = {
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes };

    public static Quaternion Heading(Animator man)
    {
        var across = man.GetBoneTransform(HumanBodyBones.RightUpperLeg).position - man.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position;
        across.y = 0;
        return Quaternion.LookRotation(Vector3.Cross(across.normalized, Vector3.up), Vector3.up);
    }

    static readonly Vector3[] sum = new Vector3[6];

    // weight and time (0..1 through the clip) for every clip now playing
    public static void Apply(Animator man, LegData[] data, System.Func<int, float> weight, System.Func<int, float> time)
    {
        if (data == null) return;
        for (int k = 0; k < 6; k++) sum[k] = Vector3.zero;
        float total = 0, planted = 0, ankle = 0, toe = 0;
        for (int i = 0; i < data.Length; i++)
        {
            if (data[i] == null || !data[i].Has) continue;
            float w = weight(i);
            if (w < 0.001f) continue;
            total += w;
            if (data[i].plant) planted += w;
            ankle += w * data[i].ankle; toe += w * data[i].toe;
            float f = Mathf.Repeat(time(i), 1) * LegData.Frames;
            int a = (int)f % LegData.Frames, b = (a + 1) % LegData.Frames;
            for (int k = 0; k < 6; k++) sum[k] += w * Vector3.Slerp(data[i].dirs[a * 6 + k], data[i].dirs[b * 6 + k], f - (int)f);
        }
        if (total < 0.001f) return;
        float amount = Mathf.Clamp01(total);
        var heading = Heading(man);
        for (int side = 0; side < 2; side++)
        {
            Transform thigh = man.GetBoneTransform(Bones[side * 4]), shin = man.GetBoneTransform(Bones[side * 4 + 1]),
                      foot = man.GetBoneTransform(Bones[side * 4 + 2]), toes = man.GetBoneTransform(Bones[side * 4 + 3]);
            if (!thigh || !shin || !foot) continue;
            var sole = foot.rotation;
            Aim(thigh, shin, heading * sum[side * 3], amount);
            Aim(shin, foot, heading * sum[side * 3 + 1], amount);
            foot.rotation = sole;
            if (!toes) continue;
            // The foot keeps its own tilt; only the way it points is copied.
            var now = toes.position - foot.position; now.y = 0;
            var want = heading * sum[side * 3 + 2]; want.y = 0;
            if (now.sqrMagnitude > 0.0001f && want.sqrMagnitude > 0.0001f)
                foot.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, Vector3.up) * amount, Vector3.up) * foot.rotation;
        }
        if (planted > 0.001f) Plant(man, ankle / total, toe / total, Mathf.Clamp01(planted));
    }

    // Flat soles on the foot that carries him, and the hips lowered or raised until it touches the floor.
    static void Plant(Animator man, float ankle, float toe, float amount)
    {
        var hips = man.GetBoneTransform(HumanBodyBones.Hips);
        var root = man.transform.position;
        float floor = root.y;
        if (Physics.Raycast(root + Vector3.up * 0.5f, Vector3.down, out var hit, 1f, ~(1 << 2), QueryTriggerInteraction.Ignore)
            && Mathf.Abs(hit.point.y - root.y) < 0.15f) floor = hit.point.y;
        Transform l = man.GetBoneTransform(Bones[2]), r = man.GetBoneTransform(Bones[6]);
        float low = Mathf.Min(l.position.y, r.position.y), sink = float.MaxValue;
        for (int side = 0; side < 2; side++)
        {
            Transform foot = man.GetBoneTransform(Bones[side * 4 + 2]), toes = man.GetBoneTransform(Bones[side * 4 + 3]);
            if (!toes) continue;
            var d = toes.position - foot.position;
            var flat = new Vector3(d.x, 0, d.z);
            if (flat.sqrMagnitude < 0.0001f) continue;
            float len = d.magnitude, drop = Mathf.Clamp(ankle - toe, 0, len * 0.9f);
            // 1 for the foot on the ground, fading out as the foot lifts
            float down = 1 - Mathf.Clamp01((foot.position.y - low - 0.02f) / 0.1f);
            float want = Mathf.Lerp(Mathf.Min(-d.y, drop + 0.05f), drop, down);
            var to = flat.normalized * Mathf.Sqrt(len * len - want * want) + Vector3.down * want;
            foot.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(d, to), amount) * foot.rotation;
            sink = Mathf.Min(sink, Mathf.Min(foot.position.y - floor - ankle, toes.position.y - floor - toe));
        }
        if (hips && sink < float.MaxValue) hips.position += Vector3.down * Mathf.Clamp(sink, -0.3f, 0.3f) * amount;
    }

    static void Aim(Transform bone, Transform child, Vector3 want, float amount)
    {
        var turn = Quaternion.FromToRotation(child.position - bone.position, want);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount) * bone.rotation;
    }
}

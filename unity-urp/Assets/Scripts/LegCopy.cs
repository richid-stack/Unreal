using UnityEngine;

// Unity's transfer of captured motion onto our characters bends the legs inward. So the direction of
// each thigh, shin and foot is recorded from the actor when the game is built, and put back here.
[System.Serializable]
public class LegData
{
    public const int Frames = 32;
    public Vector3[] dirs;   // Frames x (left thigh, shin, foot, right thigh, shin, foot), seen from the hips' heading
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
        float total = 0;
        for (int i = 0; i < data.Length; i++)
        {
            if (data[i] == null || !data[i].Has) continue;
            float w = weight(i);
            if (w < 0.001f) continue;
            total += w;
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
    }

    static void Aim(Transform bone, Transform child, Vector3 want, float amount)
    {
        var turn = Quaternion.FromToRotation(child.position - bone.position, want);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, amount) * bone.rotation;
    }
}

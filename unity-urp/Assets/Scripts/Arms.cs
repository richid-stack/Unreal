using UnityEngine;

// Putting hands on things: two-bone reach and a closed grip, for the player and the guards.
public static class Arms
{
    public static readonly HumanBodyBones[] Limbs = {
        HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };

    public static void Reach(Animator man, int limb, Vector3 target, Vector3 pole, float weight)
    {
        if (weight <= 0) return;
        Transform a = man.GetBoneTransform(Limbs[limb * 3]), b = man.GetBoneTransform(Limbs[limb * 3 + 1]), c = man.GetBoneTransform(Limbs[limb * 3 + 2]);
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

    // Put a wrist on the gun, turn the hand so the fingers wrap the grip, and curl them.
    public static void Hold(Animator man, int side, Vector3 wrist, Vector3 fingers, Vector3 knuckles, Vector3 palm, float weight)
    {
        if (weight <= 0) return;
        bool left = side == 0;
        Reach(man, side, wrist, man.transform.right * (left ? -1 : 1) - Vector3.up, weight);
        Transform Bone(HumanBodyBones b) => man.GetBoneTransform(b);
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
}

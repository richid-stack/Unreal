using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// How fast the ground passes under each walking clip on this body: the speed of the planted foot.
// Each clip is then played at (real speed / this), so the feet do not slide.
public partial class Player
{
    void MeasureStrides()
    {
        var animator = GetComponent<Animator>();
        strides = new float[clips.Length];
        Transform left = Bone(HumanBodyBones.LeftFoot), right = Bone(HumanBodyBones.RightFoot);
        Transform hipL = Bone(HumanBodyBones.LeftUpperLeg), hipR = Bone(HumanBodyBones.RightUpperLeg);
        const int n = 48;
        foreach (var i in new[] { 1, 2, 3, 5, clips.Length - 3, clips.Length - 2, clips.Length - 1 })
        {
            for (int k = 0; k < clips.Length; k++) mixer.SetInputWeight(k, k == i ? 1 : 0);
            var l = new Vector3[n + 1]; var r = new Vector3[n + 1];
            var facing = Vector3.zero;
            for (int k = 0; k <= n; k++)
            {
                playables[i].SetTime(clips[i].length * k / n);
                playables[i].SetTime(clips[i].length * k / n);   // twice, so no travel is carried over
                graph.Evaluate(0);
                l[k] = transform.InverseTransformPoint(left.position); r[k] = transform.InverseTransformPoint(right.position);
                facing += Vector3.Cross(transform.InverseTransformDirection(hipR.position - hipL.position), Vector3.up).normalized;
            }
            var ground = Vector3.zero;
            for (int k = 0; k < n; k++)
                ground += l[k].y + l[k + 1].y < r[k].y + r[k + 1].y ? l[k + 1] - l[k] : r[k + 1] - r[k];
            ground /= clips[i].length; ground.y = 0;
            strides[i] = ground.magnitude;
            facing.y = 0;
            playables[i].SetTime(0);
            Debug.Log($"STRIDE #{i} ground={strides[i]:F2} m/s foot moves x={ground.x:F2} z={ground.z:F2} hips face {Vector3.SignedAngle(Vector3.forward, facing, Vector3.up):F0} deg");
        }
        for (int k = 0; k < clips.Length; k++) mixer.SetInputWeight(k, k == 0 ? 1 : 0);
    }
}

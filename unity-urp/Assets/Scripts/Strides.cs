using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// How fast the ground passes under each walking clip on this body: the speed of the planted foot.
// Each clip is then played at (real speed / this), so the feet do not slide.
public partial class Player
{
    float[] hipYaw;   // how far each walking clip turns the hips from straight ahead
    float[] footDown; // where in the clip the left foot comes forward, 0..1
    int[] cycles;     // how many full strides (left and right) each clip holds
    float gait;       // strides taken: the clock walk, jog and sprint share

    void MeasureStrides()
    {
        var animator = GetComponent<Animator>();
        strides = new float[clips.Length];
        hipYaw = new float[clips.Length];
        footDown = new float[clips.Length];
        cycles = new int[clips.Length];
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
            // Each time the left foot passes in front of the right one a new stride begins.
            for (int k = 0; k < n; k++)
                if (l[k].z - r[k].z <= 0 && l[k + 1].z - r[k + 1].z > 0 && cycles[i]++ == 0) footDown[i] = (float)k / n;
            cycles[i] = Mathf.Max(1, cycles[i]);
            float lowest = float.MaxValue;
            for (int k = 0; k <= n; k++) lowest = Mathf.Min(lowest, l[k].y, r[k].y);
            var ground = Vector3.zero; int planted = 0;
            for (int k = 0; k < n; k++)
                foreach (var foot in new[] { l, r })
                    if (foot[k].y < lowest + 0.05f && foot[k + 1].y < lowest + 0.05f && foot[k].y <= (foot == l ? r : l)[k].y) { ground += foot[k + 1] - foot[k]; planted++; }
            if (planted > 0) ground *= n / clips[i].length / planted;
            ground.y = 0;
            strides[i] = ground.magnitude;
            facing.y = 0;
            hipYaw[i] = Vector3.SignedAngle(Vector3.forward, facing, Vector3.up);
            playables[i].SetTime(0);
            Debug.Log($"STRIDE #{i} ground={strides[i]:F2} m/s foot moves x={ground.x:F2} z={ground.z:F2} hips face {hipYaw[i]:F0} deg, cycles {cycles[i]} start {footDown[i]:F2}");
        }
        strides[1] = 1.2f; strides[2] = 3.55f; strides[3] = 5.9f; strides[5] = 0.8f;   // walk, run, sprint, crouch walk
        for (int k = 0; k < clips.Length; k++) mixer.SetInputWeight(k, k == 0 ? 1 : 0);
    }
}

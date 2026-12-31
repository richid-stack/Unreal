using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// The soldier's model stands with knees bent and toes turned out. Unity takes that stance as
// "legs straight", so every captured move came out bent by the same amount. Before the avatar is
// made, his legs are put truly straight with the toes pointing ahead.
public static partial class UrpStreet
{
    static void Straighten(ModelImporter mi, string path)
    {
        var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var animator = model.GetComponent<Animator>();
        if (!animator || !animator.avatar || !animator.avatar.isHuman) { Object.DestroyImmediate(model); return; }
        Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
        var changed = new List<Transform>();
        foreach (var leg in new[] { new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes },
                                    new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes } })
        {
            Transform thigh = B(leg[0]), shin = B(leg[1]), foot = B(leg[2]), toes = B(leg[3]);
            if (!thigh || !shin || !foot || !toes) continue;
            var footWas = foot.rotation;
            thigh.rotation = Quaternion.FromToRotation(shin.position - thigh.position, Vector3.down) * thigh.rotation;
            shin.rotation = Quaternion.FromToRotation(foot.position - shin.position, Vector3.down) * shin.rotation;
            foot.rotation = footWas;   // the sole stays flat; only its heading changes
            var ahead = toes.position - foot.position; ahead.y = 0;
            foot.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(ahead, Vector3.forward, Vector3.up), Vector3.up) * foot.rotation;
            changed.Add(thigh); changed.Add(shin); changed.Add(foot);
        }
        var description = animator.avatar.humanDescription;
        var skeleton = description.skeleton;
        int set = 0;
        foreach (var t in changed)
            for (int i = 0; i < skeleton.Length; i++)
                if (skeleton[i].name == t.name) { skeleton[i].rotation = t.localRotation; set++; }
        description.skeleton = skeleton;
        mi.humanDescription = description;
        mi.SaveAndReimport();
        Object.DestroyImmediate(model);
        Debug.Log("LEG straightened " + path.Split('/').Last() + " bones=" + set + "/" + changed.Count);
    }

    // Numbers for how the legs move, on the actor the motion was captured from and on the soldier.
    static void LegReport()
    {
        var names = new[] { "gh_Walking", "gh_Running", "gh_Fast_Run" };
        var clips = names.Select(Loop).ToArray();
        // "before" only means something while his stance is still as the model came.
        Humanoid(Hero_, false);
        for (int i = 0; i < names.Length; i++)
        {
            Measure("actor  " + names[i], "Assets/Private/" + names[i] + ".fbx", clips[i]);
            Measure("before " + names[i], Hero_, clips[i]);
        }
        Humanoid(Hero_);
        for (int i = 0; i < names.Length; i++) Measure("after  " + names[i], Hero_, clips[i]);
    }

    static void Measure(string label, string model, AnimationClip clip)
    {
        var g = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
        g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var animator = g.GetComponent<Animator>();
        animator.applyRootMotion = false;
        var graph = PlayableGraph.Create();
        AnimationPlayableOutput.Create(graph, "o", animator).SetSourcePlayable(AnimationClipPlayable.Create(graph, clip));
        const int n = 48;
        var knee = new float[2]; var ankle = new float[2]; var toe = new float[2]; var planted = new int[2];
        var bones = new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
                            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes }
                    .Select(animator.GetBoneTransform).ToArray();
        var samples = new Vector3[n][];
        AnimationMode.StartAnimationMode();
        for (int k = 0; k < n; k++)
        {
            AnimationMode.BeginSampling();
            AnimationMode.SamplePlayableGraph(graph, 0, clip.length * k / n);
            AnimationMode.EndSampling();
            samples[k] = bones.Select(b => b.position).ToArray();
        }
        AnimationMode.StopAnimationMode();
        float lowest = samples.Min(s => Mathf.Min(s[2].y, s[6].y));
        foreach (var s in samples)
        {
            var across = s[4] - s[0]; across.y = 0; across.Normalize();          // towards his right
            var ahead = Vector3.Cross(across, Vector3.up);
            float width = Vector3.Distance(s[0], s[4]);
            for (int side = 0; side < 2; side++)
            {
                int o = side * 4; float outward = side == 0 ? -1 : 1;
                knee[side] += outward * Vector3.Dot(s[o + 1] - s[o], across) / width / n;
                ankle[side] += outward * Vector3.Dot(s[o + 2] - s[o], across) / width / n;
                if (s[o + 2].y > lowest + 0.06f) continue;
                var foot = s[o + 3] - s[o + 2];
                toe[side] += Mathf.Atan2(outward * Vector3.Dot(foot, across), Vector3.Dot(foot, ahead)) * Mathf.Rad2Deg;
                planted[side]++;
            }
        }
        Debug.Log($"LEG {label}: knees out L {knee[0]:F2} R {knee[1]:F2}, ankles out L {ankle[0]:F2} R {ankle[1]:F2} (hip widths), planted toes out L {toe[0] / Mathf.Max(1, planted[0]):F0} R {toe[1] / Mathf.Max(1, planted[1]):F0} deg");
        graph.Destroy();
        Object.DestroyImmediate(g);
    }
}

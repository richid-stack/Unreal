using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public static partial class UrpStreet
{
    static Material BloodLook()
    {
        if (reuse) { var old = AssetDatabase.LoadAssetAtPath<Material>("Assets/Private/blood.mat"); if (old) return old; }
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "blood" };
        m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
        m.SetColor("_BaseColor", new Color(0.12f, 0.004f, 0.004f));
        m.SetFloat("_Smoothness", 0.86f); m.SetFloat("_Metallic", 0);
        m.renderQueue = 2450;
        AssetDatabase.CreateAsset(m, "Assets/Private/blood.mat");
        return m;
    }

    // Sample a clip on a body and hand each posed frame to the caller.
    static void Frames(string model, AnimationClip clip, int n, System.Action<Animator, int> each)
    {
        var g = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
        g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var animator = g.GetComponent<Animator>();
        animator.applyRootMotion = false;
        var graph = PlayableGraph.Create();
        AnimationPlayableOutput.Create(graph, "o", animator).SetSourcePlayable(AnimationClipPlayable.Create(graph, clip));
        AnimationMode.StartAnimationMode();
        for (int k = 0; k < n; k++)
        {
            AnimationMode.BeginSampling();
            AnimationMode.SamplePlayableGraph(graph, 0, clip.length * k / n);
            AnimationMode.EndSampling();
            each(animator, k);
        }
        AnimationMode.StopAnimationMode();
        graph.Destroy();
        Object.DestroyImmediate(g);
    }

    // The leg directions of the actor himself, from the clip's own file.
    static LegData BakeLegs(AnimationClip clip)
    {
        var data = new LegData { dirs = new Vector3[LegData.Frames * 6] };
        Frames(AssetDatabase.GetAssetPath(clip), clip, LegData.Frames, (man, k) =>
        {
            var back = Quaternion.Inverse(LegCopy.Heading(man));
            for (int side = 0; side < 2; side++)
                for (int part = 0; part < 3; part++)
                {
                    var from = man.GetBoneTransform(LegCopy.Bones[side * 4 + part]);
                    var to = man.GetBoneTransform(LegCopy.Bones[side * 4 + part + 1]);
                    data.dirs[k * 6 + side * 3 + part] = from && to ? back * (to.position - from.position).normalized : part == 2 ? Vector3.forward : Vector3.down;
                }
        });
        return data;
    }

    // Walking, running, crouching and the aiming steps; the other moves are left as they are.
    static LegData[] BakeGait(AnimationClip[] clips, int[] which, Animator body)
    {
        // the body's own model, unposed, tells how high its ankles and toes sit when it stands
        var rest = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(body.avatar)));
        rest.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var man = rest.GetComponent<Animator>();
        float scale = body.transform.lossyScale.y / Mathf.Max(0.0001f, rest.transform.lossyScale.y);
        float ankle = man.GetBoneTransform(HumanBodyBones.LeftFoot).position.y * scale;
        var toes = man.GetBoneTransform(HumanBodyBones.LeftToes);
        float toe = toes ? toes.position.y * scale : 0;
        Object.DestroyImmediate(rest);
        Debug.Log($"LEG rest: ankle {ankle:F3} toe {toe:F3}");
        return clips.Select((c, i) =>
        {
            if (!which.Contains(i)) return new LegData();
            var data = BakeLegs(c);
            data.ankle = ankle; data.toe = toe;
            var from = AssetDatabase.GetAssetPath(c);
            data.plant = !from.Contains("cmu_run") && !from.Contains("Running") && !from.Contains("Fast_Run");
            return data;
        }).ToArray();
    }

    // Numbers for how the legs move, on the actor the motion was captured from and on the soldier.
    static void LegReport()
    {
        Humanoid(Hero_);
        foreach (var name in new[] { "cmu_walk", "cmu_run", "cmu_crouch" })
        {
            var clip = Loop(name);
            var actor = BakeLegs(clip);
            Measure("actor  " + name, AssetDatabase.GetAssetPath(clip), clip, null);
            Measure("unity  " + name, Hero_, clip, null);
            Measure("copied " + name, Hero_, clip, actor);
        }
    }

    static void Measure(string label, string model, AnimationClip clip, LegData copy)
    {
        const int n = 32;
        var samples = new Vector3[n][];
        Frames(model, clip, n, (man, k) =>
        {
            if (copy != null) LegCopy.Apply(man, new[] { copy }, _ => 1, _ => (float)k / n);
            samples[k] = LegCopy.Bones.Select(b => man.GetBoneTransform(b).position).ToArray();
        });
        var knee = new float[2]; var ankle = new float[2]; var toe = new float[2]; var planted = new int[2];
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
    }
}

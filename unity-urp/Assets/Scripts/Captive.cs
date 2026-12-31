using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// The missing man. He lies tied in the canoe until cut loose, then walks in your footsteps.
public class Captive : MonoBehaviour
{
    public AnimationClip[] clips;   // sitting low, standing, walking, running
    public LegData[] legs;
    public GameObject ropes;
    Player lead;
    Animator animator;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] playables;
    readonly Queue<Vector3> trail = new Queue<Vector3>();
    Vector3 last;

    // Until he is cut loose nothing animates him: he stays exactly as he was tied when the game was built.
    void Stand()
    {
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        graph = PlayableGraph.Create("captive");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mixer = AnimationMixerPlayable.Create(graph, clips.Length);
        playables = new AnimationClipPlayable[clips.Length];
        for (int i = 0; i < clips.Length; i++)
        {
            playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
            graph.Connect(playables[i], 0, mixer, i);
        }
        mixer.SetInputWeight(0, 1);
        AnimationPlayableOutput.Create(graph, "out", animator).SetSourcePlayable(mixer);
        graph.Play();
    }

    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

    public void Free(Player by)
    {
        Stand();
        lead = by;
        if (ropes) ropes.SetActive(false);
        transform.SetParent(null, true);
        // Over the side of the canoe to stand beside whoever freed him.
        var at = by.transform.position - by.transform.forward * 0.8f;
        transform.position = at; last = at;
        var face = by.transform.position - at; face.y = 0;
        transform.rotation = Quaternion.LookRotation(face);
        trail.Clear();
        Debug.Log("CASE captive freed");
    }

    void Update()
    {
        if (!lead) return;
        float speed = 0;
        if (lead)
        {
            var you = lead.transform.position;
            if (Vector3.Distance(you, last) > 0.4f) { trail.Enqueue(you); last = you; }
            var flat = you - transform.position; flat.y = 0;
            float far = flat.magnitude;
            if (far > 1.5f && trail.Count > 0)
            {
                var to = trail.Peek() - transform.position; to.y = 0;
                speed = far > 5 ? 3f : 1.6f;
                if (to.magnitude < 0.25f) trail.Dequeue();
                else
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1 - Mathf.Exp(-8 * Time.deltaTime));
                    transform.position += to.normalized * Mathf.Min(to.magnitude, speed * Time.deltaTime);
                }
            }
            // Feet on whatever is under him; in deep water only his head and shoulders show.
            var p = transform.position;
            float want = Physics.Raycast(new Vector3(p.x, p.y + 1.2f, p.z), Vector3.down, out var floor, 6, ~(1 << 2), QueryTriggerInteraction.Ignore) ? floor.point.y : p.y;
            if (p.z > lead.pool.z) want = Mathf.Max(want, lead.waterY - 1.35f);
            p.y = Mathf.MoveTowards(p.y, want, 3 * Time.deltaTime);
            transform.position = p;
        }
        Animate(speed);
    }

    void Animate(float speed)
    {
        float run = Mathf.Clamp01((speed - 1.7f) / 1.2f);
        float walk = Mathf.Clamp01(speed / 1.3f) * (1 - run);
        float[] target = { 0, 1 - walk - run, walk, run };
        float total = 0;
        for (int i = 0; i < 4; i++)
        {
            float w = Mathf.MoveTowards(mixer.GetInputWeight(i), target[i], 2.5f * Time.deltaTime);
            mixer.SetInputWeight(i, w); total += w;
            if (playables[i].GetTime() > clips[i].length) playables[i].SetTime(playables[i].GetTime() % clips[i].length);
        }
        if (total > 0) for (int i = 0; i < 4; i++) mixer.SetInputWeight(i, mixer.GetInputWeight(i) / total);
        playables[2].SetSpeed(Mathf.Clamp(speed / 1.5f, 0.6f, 1.6f));
    }

    void LateUpdate()
    {
        if (lead) LegCopy.Apply(animator, legs, i => mixer.GetInputWeight(i), i => (float)(playables[i].GetTime() / clips[i].length));
    }
}

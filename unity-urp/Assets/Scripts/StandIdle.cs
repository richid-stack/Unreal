using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Plays one looping clip, for someone who only stands and breathes.
public class StandIdle : MonoBehaviour
{
    public AnimationClip clip;
    PlayableGraph graph;

    void OnEnable()
    {
        if (!clip) return;
        graph = PlayableGraph.Create("pose");
        AnimationPlayableOutput.Create(graph, "o", GetComponent<Animator>()).SetSourcePlayable(AnimationClipPlayable.Create(graph, clip));
        graph.Play();
    }

    void OnDisable() { if (graph.IsValid()) graph.Destroy(); }
}

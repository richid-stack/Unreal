using UnityEngine;
using UnityEngine.SceneManagement;

// The score: one track for the front screen, one while nobody knows he is there, one when they do,
// one behind the wheel and one when the job is done. Each fades into the next.
public class Music : MonoBehaviour
{
    static readonly string[] Names = { "main", "sneak", "fight", "drive", "escape" };
    static readonly float[] Level = { 0.8f, 0.4f, 0.6f, 0.55f, 0.6f };
    AudioSource[] tracks;
    Player player;
    int playing;
    float calmAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        var g = new GameObject("Music");
        DontDestroyOnLoad(g);
        g.AddComponent<Music>();
    }

    void Start()
    {
        tracks = new AudioSource[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            var clip = Resources.Load<AudioClip>("music/" + Names[i]);
            if (!clip) continue;
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = true; a.spatialBlend = 0; a.volume = 0; a.ignoreListenerPause = true;
            tracks[i] = a;
        }
    }

    int Wanted()
    {
        if (SceneManager.GetActiveScene().name == "menu") return 0;
        if (!player) player = FindFirstObjectByType<Player>();
        foreach (var g in Guard.All)
            if (g && g.Chasing && !g.Down) { calmAt = Time.unscaledTime + 8; break; }
        if (Player.Frozen) return 4;
        if (Time.unscaledTime < calmAt) return 2;   // stays up a few seconds after they lose him
        return player && player.Driving ? 3 : 1;
    }

    void Update()
    {
        int want = Wanted();
        if (tracks[want]) playing = want;
        for (int i = 0; i < tracks.Length; i++)
        {
            var a = tracks[i];
            if (!a) continue;
            float goal = i == playing ? Level[i] : 0;
            a.volume = Mathf.MoveTowards(a.volume, goal, Time.unscaledDeltaTime * (i == 2 ? 1.2f : 0.45f));
            if (goal > 0 && !a.isPlaying) a.Play();
            else if (goal == 0 && a.volume == 0 && a.isPlaying) a.Stop();
        }
    }
}

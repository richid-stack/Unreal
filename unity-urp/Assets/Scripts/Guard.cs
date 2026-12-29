using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

// A guard: walks his round, notices you (faster in light, slower when you crouch), hears running,
// goes to look, chases and catches.
public class Guard : MonoBehaviour
{
    public Player player;
    public Vector3[] route;
    public AnimationClip[] clips;   // idle, walk, jog
    public Light torch;

    enum State { Patrol, Investigate, Chase, Caught }
    State state = State.Patrol;

    const float ViewDistance = 15, ViewHalfAngle = 50;
    const float PatrolSpeed = 1.2f, LookSpeed = 1.7f, ChaseSpeed = 2.9f;   // the player jogs at 3.2
    const int SightMask = ~((1 << 1) | (1 << 2));   // glass and invisible barriers don't hide you

    NavMeshAgent agent;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] playables;
    Light[] lamps;
    float meter, light01, wait, unseen, caughtAt, nextLog;
    bool sees;
    int point;
    Vector3 lastSeen;

    void Start()
    {
        Player.Frozen = false;
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f; agent.height = 1.8f; agent.angularSpeed = 240; agent.acceleration = 10;
        agent.stoppingDistance = 0.3f;
        agent.Warp(transform.position);
        lamps = FindObjectsByType<Light>(FindObjectsSortMode.None);

        var animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        graph = PlayableGraph.Create("guard");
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

    // How brightly lit the player is, 0 (deep shadow) to 1.
    float Lit()
    {
        var p = player.transform.position + Vector3.up * (player.Crouched ? 0.7f : 1.2f);
        float sum = 0.15f;
        foreach (var l in lamps)
        {
            if (!l || !l.enabled) continue;
            if (l.type == LightType.Directional) { if (!Physics.Raycast(p, -l.transform.forward, 60, SightMask)) sum += 0.2f; continue; }
            var to = p - l.transform.position;
            float d = to.magnitude;
            if (d > l.range) continue;
            if (l.type == LightType.Spot && Vector3.Angle(l.transform.forward, to) > l.spotAngle / 2) continue;
            if (Physics.Linecast(l.transform.position, p, SightMask)) continue;
            float k = 1 - d / l.range;
            sum += k * Mathf.Min(1.2f, l.intensity / 4) * 1.4f;
        }
        return Mathf.Clamp01(sum);
    }

    bool CanSee()
    {
        var eye = transform.position + Vector3.up * 1.65f;
        var at = player.transform.position;
        var flat = at - transform.position; flat.y = 0;
        float d = flat.magnitude;
        if (d > ViewDistance || (d > 1.5f && Vector3.Angle(transform.forward, flat) > ViewHalfAngle)) return false;
        float head = player.InCover ? 0.85f : player.Crouched ? 0.9f : 1.6f;
        return !Physics.Linecast(eye, at + Vector3.up * head, SightMask) || !Physics.Linecast(eye, at + Vector3.up * head * 0.65f, SightMask);
    }

    void Set(State s)
    {
        if (s == state) return;
        state = s; wait = 0; unseen = 0;
        Log();
    }

    void Log() => Debug.Log($"GUARD state={state} meter={meter:F2} light={light01:F2} sees={sees} at={transform.position} distance={Vector3.Distance(transform.position, player.transform.position):F1}");

    void Update()
    {
        if (state == State.Caught)
        {
            agent.isStopped = true;
            Animate(0);
            if (Time.time > caughtAt + 3) SceneManager.LoadScene(0);
            return;
        }
        light01 = Lit();
        sees = CanSee();
        float distance = Vector3.Distance(transform.position, player.transform.position);
        if (sees)
        {
            float rate = light01 * light01 * Mathf.Lerp   // shadow hides you well
                (2.4f, 0.3f, distance / ViewDistance);
            if (distance < 2.5f) rate = 3;
            if (player.Crouched) rate *= 0.5f;
            if (player.Speed > 0.3f) rate *= 1.3f;
            meter = Mathf.Min(1, meter + rate * Time.deltaTime);
            if (meter > 0.3f) lastSeen = player.transform.position;
        }
        else meter = Mathf.Max(0, meter - 0.3f * Time.deltaTime);
        bool heard = player.Speed > 2.5f && distance < 7;

        if (meter >= 1) { lastSeen = player.transform.position; Set(State.Chase); }
        else if (state == State.Patrol && (meter > 0.35f || heard)) { if (heard) lastSeen = player.transform.position; Set(State.Investigate); }

        if (state == State.Patrol)
        {
            agent.speed = PatrolSpeed;
            agent.SetDestination(route[point]);
            if (Arrived() && (wait += Time.deltaTime) > 2.5f) { wait = 0; point = (point + 1) % route.Length; }
        }
        else if (state == State.Investigate)
        {
            if (heard) lastSeen = player.transform.position;
            agent.speed = LookSpeed;
            agent.SetDestination(lastSeen);
            if (Arrived())
            {
                wait += Time.deltaTime;
                transform.Rotate(0, Mathf.Sin(wait * 1.6f) * 90 * Time.deltaTime, 0);   // look around
                if (wait > 5) Set(State.Patrol);
            }
        }
        else
        {
            agent.speed = ChaseSpeed;
            if (sees) { lastSeen = player.transform.position; unseen = 0; }
            else unseen += Time.deltaTime;
            agent.SetDestination(lastSeen);
            if (distance < 1.2f && (sees || distance < 0.9f))
            {
                Set(State.Caught);
                caughtAt = Time.time;
                Player.Frozen = true;
            }
            else if (unseen > 4) { meter = 0.5f; Set(State.Investigate); }
        }
        Animate(agent.velocity.magnitude);
        if (Time.time > nextLog) { nextLog = Time.time + 4; Log(); }
    }

    bool Arrived() => !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f;

    void Animate(float speed)
    {
        float walk = speed < 1.5f ? Mathf.Clamp01(speed / 1.2f) : 1 - Mathf.Clamp01((speed - 1.5f) / 1.4f);
        float jog = Mathf.Clamp01((speed - 1.5f) / 1.4f);
        float[] target = { speed < 1.5f ? 1 - walk : 0, walk, jog };
        float total = 0;
        for (int i = 0; i < 3; i++)
        {
            float w = Mathf.MoveTowards(mixer.GetInputWeight(i), target[i], 4 * Time.deltaTime);
            mixer.SetInputWeight(i, w);
            total += w;
            if (playables[i].GetTime() > clips[i].length) playables[i].SetTime(playables[i].GetTime() % clips[i].length);
        }
        if (total > 0) for (int i = 0; i < 3; i++) mixer.SetInputWeight(i, mixer.GetInputWeight(i) / total);
        playables[1].SetSpeed(Mathf.Clamp(speed / 1.5f, 0.7f, 1.4f));
    }

    static void Bar(Rect r, float amount, Color c)
    {
        GUI.color = new Color(0, 0, 0, 0.55f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = c;
        GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, (r.width - 4) * amount, r.height - 4), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void OnGUI()
    {
        float unit = Mathf.Min(Screen.width, Screen.height);
        var text = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, (int)(unit / 24)), fontStyle = FontStyle.Bold };
        float w = unit * 0.45f, h = unit * 0.028f;
        GUI.Label(new Rect(16, 8, w * 2, h * 3), light01 > 0.55f ? "IN THE LIGHT" : "IN SHADOW", text);
        Bar(new Rect(16, 8 + h * 2.2f, w, h), light01, new Color(0.85f, 0.85f, 0.7f));
        string alert = state == State.Chase || state == State.Caught ? "SPOTTED! RUN AND HIDE" : state == State.Investigate ? "HE HEARD OR SAW SOMETHING" : meter > 0.02f ? "he is noticing you" : "unseen";
        GUI.Label(new Rect(16, 8 + h * 3.8f, w * 2, h * 3), alert, text);
        Bar(new Rect(16, 8 + h * 6f, w, h), state == State.Chase || state == State.Caught ? 1 : meter, Color.Lerp(new Color(1f, 0.85f, 0.2f), Color.red, state == State.Chase ? 1 : meter));
        if (state == State.Caught)
        {
            var big = new GUIStyle(text) { fontSize = (int)(unit / 9), alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), "CAUGHT", big);
        }
    }
}

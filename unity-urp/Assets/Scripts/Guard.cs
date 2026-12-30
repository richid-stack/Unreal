using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

// A guard: walks his round, notices you (faster in light, slower when you crouch), hears running,
// goes to look, chases and catches.
public class Guard : MonoBehaviour
{
    float walked, flinchAt = -9;
    public static readonly System.Collections.Generic.List<Guard> All = new System.Collections.Generic.List<Guard>();
    bool found;   // this body has already raised the alarm

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // A noise reaches every man near enough.
    public static void HearAll(Vector3 at, float within = 6) { foreach (var g in All) g.Hear(at, within); }

    // The one he should be worried about: chasing, then searching, then the nearest still standing.
    public static Guard Worst(Vector3 from)
    {
        Guard best = null; float top = float.MinValue;
        foreach (var g in All)
        {
            float score = g.Down ? -1000 : (g.Chasing ? 300 : g.Searching ? 200 : g.Alert * 150) - Vector3.Distance(from, g.transform.position);
            if (score > top) { top = score; best = g; }
        }
        return best;
    }

    // He shouts, and the others come running to look.
    void Shout()
    {
        foreach (var g in All)
            if (g != this && !g.standStill && g.state != State.Dead && g.state != State.Chase && g.state != State.Caught
                && Vector3.Distance(g.transform.position, transform.position) < 40)
            {
                g.lastSeen = player.transform.position; g.meter = Mathf.Max(g.meter, 0.6f);
                g.Set(State.Investigate);
            }
    }

    // A man lying on the ground does not go unnoticed.
    void LookForBodies()
    {
        foreach (var g in All)
        {
            if (g == this || !g.Down || g.found) continue;
            var to = g.transform.position - transform.position;
            if (to.magnitude > 9 || Vector3.Angle(transform.forward, to) > ViewHalfAngle) continue;
            if (Physics.Linecast(transform.position + Vector3.up * 1.6f, g.transform.position + Vector3.up * 0.35f, SightMask)) continue;
            g.found = true;
            meter = 0.8f; lastSeen = g.transform.position;
            Set(State.Investigate);
            Debug.Log("GUARD found a body");
        }
    }
    Vector3 flinchAxis;

    public Player player;
    public Vector3[] route;
    public AnimationClip[] clips;   // idle, walk, jog, die facing the shot, die from behind
    public Light torch;

    enum State { Patrol, Investigate, Chase, Caught, Dead }
    State state = State.Patrol;

    const float ViewDistance = 15, ViewHalfAngle = 50;
    const float PatrolSpeed = 1.2f, LookSpeed = 1.7f, ChaseSpeed = 2.9f;   // the player jogs at 3.2
    const int SightMask = ~((1 << 1) | (1 << 2));   // glass and invisible barriers don't hide you

    NavMeshAgent agent;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] playables;
    Light[] lamps;
    float meter, light01, wait, unseen, caughtAt, nextLog, diedAt, health = 1;
    int fallMove = 3;
    public bool Down => state == State.Dead;
    public bool Chasing => state == State.Chase || state == State.Caught;
    public bool Searching => state == State.Investigate;
    public float Visibility => light01;
    public float Alert => meter;
    public bool standStill;   // testing: he stays where he is and notices nothing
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
        if (s == State.Chase) Shout();
    }

    void Log() => Debug.Log($"GUARD state={state} meter={meter:F2} light={light01:F2} sees={sees} at={transform.position} distance={Vector3.Distance(transform.position, player.transform.position):F1}");

    // A head shot drops him at once; two to the body.
    public void Hit(bool head, Vector3 direction)
    {
        if (state == State.Dead || state == State.Caught) return;
        health -= head ? 1 : 0.5f;
        Debug.Log($"GUARD hit head={head} health={health:F1}");
        flinchAt = Time.time; flinchAxis = Vector3.Cross(Vector3.up, direction);
        if (health > 0) { lastSeen = player.transform.position; meter = 1; Set(State.Chase); return; }
        fallMove = Vector3.Dot(direction, transform.forward) > 0 ? 4 : 3;
        Set(State.Dead);
        diedAt = Time.time; nextLog = 0;
        agent.enabled = false;
        GetComponent<Collider>().enabled = false;
        if (torch) torch.enabled = false;
    }

    // Even a silenced shot is heard close by, at either end.
    public void Hear(Vector3 at, float within = 6)
    {
        if (standStill || state == State.Dead || state == State.Chase || state == State.Caught) return;
        if (Vector3.Distance(at, transform.position) > within) return;
        lastSeen = at; wait = 0;
        Set(State.Investigate);
    }

    void Update()
    {
        if (state == State.Dead)
        {
            float length = clips[fallMove].length, t = Mathf.Min(Time.time - diedAt, length - 0.02f);
            playables[fallMove].SetSpeed(0); playables[fallMove].SetTime(t);
            float w = Mathf.Clamp01((Time.time - diedAt) / 0.15f);
            for (int i = 0; i < clips.Length; i++) mixer.SetInputWeight(i, i == fallMove ? w : i == 0 ? 1 - w : 0);
            return;
        }
        if (standStill) { Animate(0); return; }
        walked += agent.velocity.magnitude * Time.deltaTime;
        if (walked > 0.75f) { walked = 0; player.SayAt("stone", transform.position, 0.45f); }
        if (state == State.Caught)
        {
            agent.isStopped = true;
            Animate(0);
            if (Time.time > caughtAt + 3) SceneManager.LoadScene(0);
            return;
        }
        LookForBodies();
        light01 = Lit();
        sees = CanSee() && !player.Submerged;   // under water he is out of sight
        float distance = Vector3.Distance(transform.position, player.transform.position);
        if (sees)
        {
            float rate = light01 * light01 * Mathf.Lerp   // shadow hides you well
                (2.4f, 0.3f, distance / ViewDistance);
            if (distance < 2.5f) rate = 3;
            if (player.Crouched) rate *= 0.5f;
            if (player.Hidden) rate *= 0.25f;   // leaves break up his shape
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

    // A fallen body rests on the floor, whatever height the fall clip ends at.
    void LateUpdate()
    {
        Flinch();
        if (state != State.Dead || Time.time < diedAt + 0.3f) return;
        var a = GetComponent<Animator>();
        float low = float.MaxValue;
        foreach (var b in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            low = Mathf.Min(low, a.GetBoneTransform(b).position.y);
        var hips = a.GetBoneTransform(HumanBodyBones.Hips).position;
        if (!Physics.Raycast(new Vector3(hips.x, transform.position.y + 1, hips.z), Vector3.down, out var floor, 3, ~(1 << 2), QueryTriggerInteraction.Ignore)) return;
        float off = floor.point.y + 0.07f - low;
        transform.position += Vector3.up * Mathf.Clamp(off, -1.5f * Time.deltaTime, 1.5f * Time.deltaTime);
        if (Time.time > nextLog) { nextLog = Time.time + 1; Debug.Log($"GUARD body lowest={low - floor.point.y:F2} hips={hips.y - floor.point.y:F2}"); }
    }

    bool Arrived() => !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f;

    float Stride(int i, float otherwise) => player.strides != null && player.strides[i] > 0.3f ? player.strides[i] : otherwise;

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
        playables[1].SetSpeed(Mathf.Clamp(speed / Stride(1, 1.5f), 0.6f, 1.6f));
        playables[2].SetSpeed(Mathf.Clamp(speed / Stride(2, 3.4f), 0.6f, 1.6f));
    }

    // A hit that does not drop him still knocks him back.
    void Flinch()
    {
        float t = (Time.time - flinchAt) / 0.4f;
        if (t >= 1 || state == State.Dead) return;
        var spine = GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Spine);
        if (spine) spine.rotation = Quaternion.AngleAxis(Mathf.Sin(Mathf.Sqrt(t) * Mathf.PI) * 22, flinchAxis) * spine.rotation;
    }
}

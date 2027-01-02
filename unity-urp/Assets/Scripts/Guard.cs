using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

// An armed guard. He walks his round, notices you (faster in light, slower when you crouch), hears
// shots and running, and finds bodies. Once he has you he shouts, shoots, closes in from his own
// side, breaks for cover when hit, and hunts where you are likely to have gone.
public class Guard : MonoBehaviour
{
    public static readonly List<Guard> All = new List<Guard>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // A noise reaches every man near enough.
    public static void HearAll(Vector3 at, float within = 6) { foreach (var g in All) g.Hear(at, within); }

    // The one he should be worried about: fighting, then searching, then the nearest still standing.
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

    public Player player;
    public Vector3[] route;
    public AnimationClip[] clips;   // idle, walk, jog, die facing the shot, die from behind
    public Light torch;
    public LegData[] legs;

    enum State { Patrol, Investigate, Combat, Search, Dead }
    State state = State.Patrol;

    const float ViewDistance = 17, ViewHalfAngle = 55;
    const float PatrolSpeed = 1.2f, LookSpeed = 1.9f, FightSpeed = 3f;   // the player jogs at 3.2
    const int SightMask = ~((1 << 1) | (1 << 2));   // glass and invisible barriers don't hide you
    const int Magazine = 8;

    NavMeshAgent agent;
    Animator animator;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClipPlayable[] playables;
    Light[] lamps;
    Transform gun, pool;
    float meter, light01, wait, unseen, seen, nextLog, diedAt, health = 1, walked;
    float nextShot, reloadUntil, coverUntil, flinchAt = -9, aim, nextRepath, strafe;
    Vector3 lastSeen, heading, lastAt, cover, flinchAxis;
    int point, fallMove = 3, rounds = Magazine, looks;
    bool sees, alarmed, found, inCover, legHit, armHit, shotOnce;

    public bool Down => state == State.Dead;
    public bool Chasing => state == State.Combat;
    public bool Searching => state == State.Investigate || state == State.Search;
    public float Visibility => light01;
    public float Alert => meter;
    public bool standStill;   // testing: he stays where he is and notices nothing

    void Start()
    {
        Player.Frozen = false;
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f; agent.height = 1.8f; agent.angularSpeed = 300; agent.acceleration = 12;
        agent.stoppingDistance = 0.3f;
        agent.Warp(transform.position);
        lamps = FindObjectsByType<Light>(FindObjectsSortMode.None);

        animator = GetComponent<Animator>();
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
        if (player.gun) { gun = Instantiate(player.gun.gameObject).transform; gun.name = "guard pistol"; }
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

    Vector3 Eye => transform.position + Vector3.up * 1.65f;

    bool CanSee()
    {
        var at = player.transform.position;
        var flat = at - transform.position; flat.y = 0;
        float d = flat.magnitude;
        // In a fight he is looking for you, so his field of view is wide.
        float half = state == State.Combat ? 110 : alarmed ? 75 : ViewHalfAngle;
        if (d > ViewDistance || (d > 1.5f && Vector3.Angle(transform.forward, flat) > half)) return false;
        float head = player.InCover ? 0.85f : player.Crouched ? 0.9f : 1.6f;
        return !Physics.Linecast(Eye, at + Vector3.up * head, SightMask) || !Physics.Linecast(Eye, at + Vector3.up * head * 0.65f, SightMask);
    }

    void Set(State s)
    {
        if (s == state || state == State.Dead) return;
        state = s; wait = 0; unseen = 0; looks = 0; inCover = false; coverUntil = 0;
        Log();
        if (s == State.Combat) { alarmed = true; shotOnce = false; nextShot = Time.time + 0.75f; Shout(); }
    }

    void Log() => Debug.Log($"GUARD state={state} meter={meter:F2} light={light01:F2} sees={sees} at={transform.position} distance={Vector3.Distance(transform.position, player.transform.position):F1}");

    // He shouts, and the others come running.
    void Shout()
    {
        foreach (var g in All)
            if (g != this && !g.standStill && g.state != State.Dead && g.state != State.Combat
                && Vector3.Distance(g.transform.position, transform.position) < 18)
            {
                g.lastSeen = lastSeen; g.meter = Mathf.Max(g.meter, 0.7f); g.alarmed = true;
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
            if (to.magnitude > 10 || Vector3.Angle(transform.forward, to) > ViewHalfAngle) continue;
            if (Physics.Linecast(Eye, g.transform.position + Vector3.up * 0.35f, SightMask)) continue;
            g.found = true; alarmed = true;
            meter = 0.8f; lastSeen = g.transform.position;
            Set(State.Search);
            Debug.Log("GUARD found a body");
        }
    }

    // ---- being shot ----

    // A head shot kills. His vest takes several to the chest; a leg slows him; an arm spoils his aim.
    public void Hit(Vector3 at, Vector3 normal, Vector3 direction)
    {
        var part = Gore.Where(animator, at, out var bone);
        Gore.Wound(at, normal, bone);
        Gore.Spatter(at, direction);
        player.Bleed(at, direction);
        if (state == State.Dead) return;
        health -= part == Gore.Part.Head ? 1 : part == Gore.Part.Torso ? 0.5f : 0.25f;   // two to the chest
        legHit |= part == Gore.Part.Leg; armHit |= part == Gore.Part.Arm;
        Debug.Log($"GUARD hit part={part} health={health:F2}");
        flinchAt = Time.time; flinchAxis = Vector3.Cross(Vector3.up, direction);
        if (health <= 0.01f) { Die(direction); return; }
        nextShot = Mathf.Max(nextShot, Time.time + 0.6f);   // the hit knocks him off his aim
        lastSeen = player.transform.position; meter = 1;
        if (standStill) return;
        Set(State.Combat);
        TakeCover(2.2f);
    }

    public void Die(Vector3 direction)
    {
        if (state == State.Dead) return;
        fallMove = Vector3.Dot(direction, transform.forward) > 0 ? 4 : 3;
        state = State.Dead; Log();
        diedAt = Time.time; nextLog = 0;
        agent.enabled = false;
        GetComponent<Collider>().enabled = false;
        if (torch) torch.enabled = false;
    }

    // Even a silenced shot is heard close by, at either end.
    public void Hear(Vector3 at, float within = 6)
    {
        if (standStill || state == State.Dead || state == State.Combat) return;
        if (Vector3.Distance(at, transform.position) > within) return;
        lastSeen = at; wait = 0;
        Set(State.Investigate);
    }

    // ---- fighting ----

    void Go(Vector3 to, float speed)
    {
        agent.speed = speed * (legHit ? 0.45f : 1);
        if (NavMesh.SamplePosition(to, out var on, 2.5f, NavMesh.AllAreas)) agent.SetDestination(on.position);
    }

    // Find somewhere near that the player's eyes cannot reach, and get there.
    void TakeCover(float seconds)
    {
        var threat = player.transform.position + Vector3.up * 1.5f;
        float best = float.MaxValue;
        for (int i = 0; i < 24; i++)
        {
            float a = i * 2.399f, r = 1.5f + i * 0.27f;
            var p = transform.position + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
            if (!NavMesh.SamplePosition(p, out var on, 0.6f, NavMesh.AllAreas)) continue;
            if (!Physics.Linecast(threat, on.position + Vector3.up * 1.2f, SightMask)) continue;
            float d = Vector3.Distance(transform.position, on.position);
            if (d >= best) continue;
            best = d; cover = on.position;
        }
        if (best == float.MaxValue) return;
        inCover = true; coverUntil = Time.time + best / FightSpeed + seconds;
        Debug.Log("GUARD taking cover");
    }

    // Men fighting the same target come at it from different sides.
    Vector3 MySide(float distance)
    {
        int mine = 0;
        foreach (var g in All) { if (g == this) break; if (g.state == State.Combat) mine++; }
        var back = transform.position - lastSeen; back.y = 0;
        if (back.sqrMagnitude < 0.1f) back = -transform.forward;
        float turn = mine == 0 ? 0 : mine % 2 == 1 ? 75 : -75;
        return lastSeen + Quaternion.Euler(0, turn, 0) * back.normalized * distance;
    }

    void Fight(float distance)
    {
        if (sees) { lastSeen = player.transform.position; unseen = 0; } else unseen += Time.deltaTime;

        if (inCover)
        {
            Go(cover, FightSpeed);
            if (Time.time > coverUntil) inCover = false;
        }
        else if (unseen > 1.2f)
        {
            // Lost: go past where you were, the way you were heading.
            Go(lastSeen + heading * 2.5f, FightSpeed);
            if (unseen > 2.5f && Arrived() || unseen > 8) { meter = 0.6f; Set(State.Search); return; }
        }
        else if (Time.time > nextRepath)
        {
            nextRepath = Time.time + Random.Range(0.8f, 1.6f);
            float want = Mathf.Clamp(distance - 2, 5, 8);
            strafe = -strafe; if (strafe == 0) strafe = 1.4f;
            var spot = MySide(want) + transform.right * strafe;
            Go(spot, distance > 9 ? FightSpeed : 1.6f);
        }

        if (reloadUntil > 0 && Time.time > reloadUntil) { reloadUntil = 0; rounds = Magazine; }
        if (sees && !inCover && reloadUntil == 0 && Time.time > nextShot && aim > 0.85f) Shoot(distance);
    }

    void Shoot(float distance)
    {
        if (!gun) return;
        nextShot = Time.time + Random.Range(0.55f, 1f);
        rounds--;
        var muzzle = gun.TransformPoint(0, 0.077f, 0.29f);
        // The first shot of a fight goes wide: your warning. After that, light, distance and
        // movement decide, and staying still in the open is what gets you killed.
        float chance = 0.48f * Mathf.Lerp(1.1f, 0.35f, distance / ViewDistance) * Mathf.Lerp(0.5f, 1, light01);
        if (player.Speed > 2) chance *= 0.55f;
        if (player.Crouched) chance *= 0.8f;
        if (armHit) chance *= 0.45f;
        var target = player.Chest;
        if (Physics.Linecast(muzzle, target, SightMask)) target = player.transform.position + Vector3.up * (player.Crouched || player.InCover ? 0.95f : 1.65f);
        bool hits = shotOnce && Random.value < chance && !Physics.Linecast(muzzle, target, SightMask);
        shotOnce = true;
        if (!hits) target += Random.onUnitSphere * Random.Range(0.35f, 0.9f);
        var dir = (target - muzzle).normalized;
        player.SayAt("shot", muzzle, 1);
        player.MuzzleFlash(muzzle, dir);
        if (hits) player.Wounded(muzzle, 0.17f);
        else if (Physics.Raycast(muzzle, dir, out var wall, 50, SightMask, QueryTriggerInteraction.Ignore)) player.Chips(wall);
        HearAll(transform.position, 20);
        if (rounds == 0) { reloadUntil = Time.time + 2.3f; TakeCover(2.3f); }
    }

    // ---- every frame ----

    void Update()
    {
        if (state == State.Dead)
        {
            float length = clips[fallMove].length, t = Mathf.Min(Time.time - diedAt, length - 0.02f);
            playables[fallMove].SetSpeed(0); playables[fallMove].SetTime(t);
            float w = Mathf.Clamp01((Time.time - diedAt) / 0.15f);
            for (int i = 0; i < clips.Length; i++) mixer.SetInputWeight(i, i == fallMove ? w : i == 0 ? 1 - w : 0);
            Bleed();
            return;
        }
        if (standStill) { Animate(0); return; }
        if (Player.Frozen) { agent.isStopped = true; Animate(0); return; }
        walked += agent.velocity.magnitude * Time.deltaTime;
        if (walked > 0.75f) { walked = 0; player.SayAt("stone", transform.position, 0.45f); }

        var now = player.transform.position;
        if (sees && Time.deltaTime > 0) { var v = (now - lastAt) / Time.deltaTime; v.y = 0; heading = Vector3.Lerp(heading, Vector3.ClampMagnitude(v, 3) / 3, 0.1f); }
        lastAt = now;

        LookForBodies();
        light01 = Lit();
        sees = CanSee() && !player.Submerged;   // under water he is out of sight
        float distance = Vector3.Distance(transform.position, now);
        if (sees)
        {
            float rate = light01 * light01 * Mathf.Lerp   // shadow hides you well
                (2.4f, 0.3f, distance / ViewDistance);
            if (distance < 2.5f) rate = 3;
            if (player.Crouched) rate *= 0.5f;
            if (player.Hidden) rate *= 0.25f;   // leaves break up his shape
            if (player.Speed > 0.3f) rate *= 1.3f;
            if (alarmed) rate *= 1.7f;
            meter = Mathf.Min(1, meter + rate * Time.deltaTime);
            if (meter > 0.3f) lastSeen = now;
        }
        else meter = Mathf.Max(0, meter - 0.3f * Time.deltaTime);
        bool heard = player.Speed > 2.5f && distance < (alarmed ? 9 : 7);

        if (meter >= 1 && sees) { lastSeen = now; Set(State.Combat); }
        else if (state == State.Patrol && (meter > 0.35f || heard)) { if (heard) lastSeen = now; Set(State.Investigate); }

        agent.updateRotation = state != State.Combat || (!sees && unseen > 0.5f);
        switch (state)
        {
            case State.Patrol:
                Go(route[point], alarmed ? PatrolSpeed * 1.35f : PatrolSpeed);
                if (Arrived() && (wait += Time.deltaTime) > (alarmed ? 1 : 2.5f)) { wait = 0; point = (point + 1) % route.Length; }
                else if (alarmed && Arrived()) transform.Rotate(0, Mathf.Sin(wait * 3) * 140 * Time.deltaTime, 0);
                break;
            case State.Investigate:
                if (heard) lastSeen = now;
                Go(lastSeen, alarmed ? FightSpeed : LookSpeed);
                if (Arrived())
                {
                    wait += Time.deltaTime;
                    transform.Rotate(0, Mathf.Sin(wait * 1.6f) * 90 * Time.deltaTime, 0);   // look around
                    if (wait > 4) Set(alarmed ? State.Search : State.Patrol);
                }
                break;
            case State.Search:
                // Work outwards from where you were last, one hiding place after another.
                if (Arrived() || wait > 9)
                {
                    wait += Time.deltaTime;
                    transform.Rotate(0, Mathf.Sin(wait * 2.4f) * 130 * Time.deltaTime, 0);
                    if (wait > 1.8f)
                    {
                        wait = 0;
                        if (++looks > 5) { Set(State.Patrol); break; }
                        float a = Random.Range(0, 6.283f);
                        Go(lastSeen + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (2 + looks * 1.6f), LookSpeed);
                    }
                }
                break;
            default:
                Fight(distance);
                break;
        }
        if (state == State.Combat && (sees || unseen < 0.5f))
        {
            var face = lastSeen - transform.position; face.y = 0;
            if (face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), 260 * Time.deltaTime);
        }
        Animate(agent.velocity.magnitude);
        if (Time.time > nextLog) { nextLog = Time.time + 4; Log(); }
    }

    // A pool spreads under him.
    void Bleed()
    {
        float t = Time.time - diedAt - clips[fallMove].length * 0.9f;   // once he has come to rest
        if (t < 0 || t > 14) return;
        if (!pool)
        {
            var chest = animator.GetBoneTransform(HumanBodyBones.Spine).position;
            if (!Physics.Raycast(chest + Vector3.up * 0.3f, Vector3.down, out var floor, 3, SightMask, QueryTriggerInteraction.Ignore)) return;
            pool = Gore.Pool(floor.point, floor.normal);
        }
        pool.localScale = Vector3.one * Mathf.Lerp(0.15f, 1.15f, Mathf.Sqrt(t / 14));
    }

    // After the animation: the pistol, the arms that hold it, the flinch, and a body settling.
    void LateUpdate()
    {
        if (state != State.Dead) LegCopy.Apply(animator, legs, i => mixer.GetInputWeight(i), i => (float)(playables[i].GetTime() / clips[i].length));
        Flinch();
        if (state != State.Dead) { Pistol(); return; }
        if (gun) Drop();
        if (Time.time < diedAt + 0.3f) return;
        float low = float.MaxValue;
        foreach (var b in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            low = Mathf.Min(low, animator.GetBoneTransform(b).position.y);
        var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
        if (!Physics.Raycast(new Vector3(hips.x, transform.position.y + 1, hips.z), Vector3.down, out var floor, 3, ~(1 << 2), QueryTriggerInteraction.Ignore)) return;
        float off = floor.point.y + 0.07f - low;
        transform.position += Vector3.up * Mathf.Clamp(off, -1.5f * Time.deltaTime, 1.5f * Time.deltaTime);
    }

    // His pistol falls from his hand.
    void Drop()
    {
        var at = gun.position;
        if (!Physics.Raycast(at + Vector3.up * 0.2f, Vector3.down, out var floor, 4, SightMask, QueryTriggerInteraction.Ignore)) return;
        float y = Mathf.MoveTowards(at.y, floor.point.y + 0.02f, 3 * Time.deltaTime);
        gun.position = new Vector3(at.x, y, at.z);
        gun.rotation = Quaternion.RotateTowards(gun.rotation, Quaternion.Euler(0, gun.eulerAngles.y, 90), 400 * Time.deltaTime);
    }

    void Pistol()
    {
        if (!gun) return;
        bool ready = state == State.Combat || state == State.Search || (state == State.Investigate && alarmed);
        aim = Mathf.MoveTowards(aim, ready && reloadUntil == 0 ? 1 : 0, 3 * Time.deltaTime);
        var thigh = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg); var knee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        var holster = Vector3.Lerp(thigh.position, knee.position, 0.3f) + transform.right * 0.1f;
        var holsterTurn = Quaternion.LookRotation(knee.position - thigh.position, transform.forward);
        if (aim <= 0) { gun.SetPositionAndRotation(holster, holsterTurn); return; }
        var chest = (animator.GetBoneTransform(HumanBodyBones.LeftUpperArm).position + animator.GetBoneTransform(HumanBodyBones.RightUpperArm).position) / 2;
        // Up and level while he fights; held low while he hunts.
        var forward = state == State.Combat && unseen < 1 ? (player.Chest - chest).normalized : (transform.forward - Vector3.up * 0.45f).normalized;
        var across = Vector3.Cross(Vector3.up, forward).normalized;
        var held = chest + forward * 0.44f + across * 0.03f + Vector3.up * 0.02f;
        gun.SetPositionAndRotation(Vector3.Lerp(holster, held, aim), Quaternion.Slerp(holsterTurn, Quaternion.LookRotation(forward), aim));
        Arms.Hold(animator, 1, gun.TransformPoint(0.025f, 0, -0.065f), gun.forward - gun.right * 0.3f, -gun.up, -gun.right, aim);
        Arms.Hold(animator, 0, gun.TransformPoint(-0.04f, -0.03f, -0.045f), gun.forward + gun.right * 0.55f - gun.up * 0.2f, -gun.up, gun.right, aim);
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
        var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        if (spine) spine.rotation = Quaternion.AngleAxis(Mathf.Sin(Mathf.Sqrt(t) * Mathf.PI) * 22, flinchAxis) * spine.rotation;
    }
}

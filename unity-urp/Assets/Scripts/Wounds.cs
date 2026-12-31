using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Being shot: health, the wound, how it feels, and falling.
public partial class Player
{
    public Material bloodLook;
    public AnimationClip deathClip;
    public float Health { get; private set; } = 1;
    public bool Dead => diedAt > 0;
    public float HurtAt { get; private set; } = -9;
    float diedAt;
    PlayableGraph fall_;
    AnimationClipPlayable falling;

    public Vector3 Chest => transform.position + Vector3.up * (crouched || inCover ? 0.75f : 1.25f);

    public void Wounded(Vector3 from, float damage)
    {
        if (Dead || Frozen) return;
        Health -= damage;
        HurtAt = Time.time;
        var dir = (Chest - from).normalized;
        var aim = Chest + Random.insideUnitSphere * 0.15f;
        if (Gore.Strike(gameObject, new Ray(aim - dir * 1.5f, dir), out var at, out var normal))
        {
            Gore.Where(GetComponent<Animator>(), at, out var bone);
            Gore.Wound(at, normal, bone);
            Gore.Spatter(at, dir);
            Burst(blood, at, 14, 0.03f, 0.9f, 0.3f, 0.05f, 0.35f);
        }
        SayAt("flesh", transform.position, 0.9f);
        recoilSpeed -= 6;
        Debug.Log($"PLAYER shot, health={Health:F2}");
        if (Health <= 0) Die();
    }

    void Die()
    {
        diedAt = Time.time;
        Frozen = true; aiming = false;
        SayAt("body", transform.position, 1);
        if (!deathClip) return;
        fall_ = PlayableGraph.Create("death");
        falling = AnimationClipPlayable.Create(fall_, deathClip);
        AnimationPlayableOutput.Create(fall_, "o", GetComponent<Animator>()).SetSourcePlayable(falling);
        graph.Stop();
        fall_.Play();
    }

    // Blood stops if you are left alone for a while; strength comes slowly back.
    void WoundUpdate()
    {
        if (theirs && Time.time > theirsUntil) theirs.enabled = false;
        if (!Dead)
        {
            if (Time.time > HurtAt + 6) Health = Mathf.Min(1, Health + 0.06f * Time.deltaTime);
            return;
        }
        if (falling.IsValid() && falling.GetTime() > deathClip.length - 0.03f) { falling.SetTime(deathClip.length - 0.03f); falling.SetSpeed(0); }
        if (Time.time > diedAt + 5) UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    ParticleSystem blood;
    public ParticleSystem Blood => blood;

    void WoundStart()
    {
        Gore.Look = bloodLook;
        blood = Cloud("blood", puffLook, new Color(0.22f, 0.005f, 0.005f, 0.95f), 0, 0.9f);
    }

    public void Bleed(Vector3 at, Vector3 dir)
    {
        Burst(blood, at, 10, 0.02f, 0.7f, 0.5f, 0.045f, 0.4f);
        Burst(blood, at + dir * 0.2f, 12, 0.04f, 1.4f, 0.4f, 0.035f, 0.45f);
    }

    void OnDisable() { if (fall_.IsValid()) fall_.Destroy(); }

    // A guard's shot, seen from across the yard.
    Light theirs;
    float theirsUntil;

    public void MuzzleFlash(Vector3 muzzle, Vector3 dir)
    {
        if (!theirs)
        {
            theirs = new GameObject("their flash").AddComponent<Light>();
            theirs.type = LightType.Point; theirs.range = 6; theirs.intensity = 9; theirs.color = new Color(1f, 0.75f, 0.45f);
        }
        theirs.transform.position = muzzle + dir * 0.1f; theirs.enabled = true; theirsUntil = Time.time + 0.06f;
        Burst(flame, muzzle + dir * 0.05f, 3, 0.02f, 0.1f, 0, 0.16f, 0.06f);
        Burst(gunSmoke, muzzle + dir * 0.1f, 4, 0.02f, 0.15f, 0.2f, 0.1f, 0.6f);
    }

    // An enemy bullet that misses strikes what is behind.
    public void Chips(RaycastHit hit)
    {
        Impact(hit, false);
        SayAt("ricochet", hit.point, 0.7f);
    }
}

using UnityEngine;

// Frag grenades and everything an explosion does.
// Hold GRENADE to see where it will go (drag to adjust), let go to throw.
public partial class Player
{
    public Transform grenade;           // the model, about its middle
    public Material puffLook;           // soft round sprite, tinted by each use
    public AudioClip boomSound;

    const int ThrowClip = 19;           // after the cover moves
    const float Fuse = 2.4f, ThrowSpeed = 13;
    // The stretch of the throwing clip that is used, in seconds, and where the hand lets go.
    const float ThrowFrom = 3.0f, ThrowLet = 4.2f, ThrowTo = 5.0f, ThrowPace = 1.6f;

    int grenades = 3;
    bool readying, thrown;
    float throwTime = -1, blastAt = -9, blownAt = -1, shake;
    Vector3 throwVelocity, grenadeVelocity, blastPos;
    Transform flying, scorchRoot;
    float flyingUntil;
    ParticleSystem fire, smoke, sparks;
    Light blastLight;
    public bool Blown => blownAt >= 0;

    void BoomStart()
    {
        fire = Cloud("fire", puffLook, new Color(3.2f, 1.5f, 0.45f), 0, -0.1f);
        fire.GetComponent<ParticleSystemRenderer>().material.SetFloat("_Dst", 1);
        smoke = Cloud("smoke", puffLook, new Color(0.16f, 0.15f, 0.15f), 0, -0.04f);
        sparks = Cloud("sparks", puffLook, new Color(4f, 2.2f, 0.7f), 0, 1.1f);
        sparks.GetComponent<ParticleSystemRenderer>().material.SetFloat("_Dst", 1);
        blastLight = new GameObject("blast light").AddComponent<Light>();
        blastLight.type = LightType.Point; blastLight.range = 18; blastLight.color = new Color(1f, 0.6f, 0.25f); blastLight.renderMode = LightRenderMode.ForcePixel; blastLight.enabled = false;
        if (grenade) grenade.gameObject.SetActive(false);
        scorchRoot = new GameObject("scorch marks").transform;
    }

    // ?boomtest: no guard, standing a few paces from a barrel, with light to see by.
    void BoomTest()
    {
        var barrels = FindObjectsByType<Barrel>(FindObjectsSortMode.None);
        foreach (var b in barrels) Debug.Log("BARREL " + b.transform.position);
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
        var barrel = System.Array.Find(barrels, b => b.transform.position.x > 5 && b.transform.position.x < 10);
        if (!barrel) return;
        var target = barrel.transform.position;
        body.enabled = false;
        transform.position = new Vector3(target.x - 0.75f, target.y + 0.05f, target.z - 7);
        transform.rotation = Quaternion.identity;
        yaw = 0; pitch = 8;
        body.enabled = true;
        var lamp = new GameObject("work light").AddComponent<Light>();
        lamp.type = LightType.Point; lamp.range = 14; lamp.intensity = 14;
        lamp.transform.position = target + new Vector3(2, 3.2f, -3);
    }

    ParticleSystem Cloud(string name, Material look, Color tint, float speed, float gravity)
    {
        var p = new GameObject(name).AddComponent<ParticleSystem>();
        p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = p.main;
        main.playOnAwake = false; main.loop = false; main.startSpeed = speed; main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 400;
        var emission = p.emission; emission.enabled = false;
        var shape = p.shape; shape.enabled = false;
        var fade = p.colorOverLifetime; fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(0.95f, 0), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        var draw = p.GetComponent<ParticleSystemRenderer>();
        draw.material = new Material(look) { color = tint };
        p.Play();
        return p;
    }

    void Burst(ParticleSystem p, Vector3 at, int count, float spread, float speed, float up, float size, float life)
    {
        for (int i = 0; i < count; i++)
        {
            var out_ = Random.insideUnitSphere;
            var e = new ParticleSystem.EmitParams
            {
                position = at + out_ * spread,
                velocity = out_ * speed + Vector3.up * up * Random.value,
                startSize = size * Random.Range(0.6f, 1.4f),
                startLifetime = life * Random.Range(0.7f, 1.3f),
                rotation = Random.Range(0, 360f),
                startColor = Color.white
            };
            p.Emit(e, 1);
        }
    }

    // Solid things give shelter from a blast.
    static bool Reaches(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, Solid, QueryTriggerInteraction.Ignore);

    public void Explode(Vector3 at)
    {
        Debug.Log("BOOM at " + at);
        blastAt = Time.time; blastPos = at;
        Burst(fire, at, 26, 0.5f, 4.5f, 2, 1.5f, 0.45f);
        Burst(smoke, at + Vector3.up * 0.3f, 30, 0.8f, 1.6f, 1.6f, 1.9f, 2.8f);
        Burst(sparks, at, 70, 0.2f, 11, 5, 0.07f, 0.9f);
        blastLight.transform.position = at + Vector3.up * 0.5f;
        Debug.Log($"BOOM clouds fire={fire.particleCount} smoke={smoke.particleCount} shader={puffLook.shader.name} ok={puffLook.shader.isSupported}");
        if (boomSound) AudioSource.PlayClipAtPoint(boomSound, Vector3.Lerp(at, cam.transform.position, 0.6f), 1);
        shake = Mathf.Max(shake, Mathf.Clamp01(1.3f - Vector3.Distance(at, transform.position) / 20));
        if (Physics.Raycast(at + Vector3.up * 0.2f, Vector3.down, out var floor, 2, Solid, QueryTriggerInteraction.Ignore))
        {
            var mark = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(mark.GetComponent<Collider>());
            var mesh = mark.GetComponent<MeshFilter>().mesh;
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mark.transform.SetParent(scorchRoot);
            mark.transform.SetPositionAndRotation(floor.point + floor.normal * 0.015f, Quaternion.LookRotation(-floor.normal));
            mark.transform.localScale = Vector3.one * 3.2f;
            mark.GetComponent<Renderer>().material = new Material(puffLook) { color = new Color(0, 0, 0, 0.85f) };
        }

        var from = at + Vector3.up * 0.4f;
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None))
        {
            var chest = g.transform.position + Vector3.up * 1.1f;
            if (Vector3.Distance(at, chest) < 5.5f && Reaches(from, chest)) { g.Die((chest - at).normalized); Debug.Log("BOOM killed the guard"); }
            else g.Hear(at, 30);
        }
        foreach (var b in FindObjectsByType<Barrel>(FindObjectsSortMode.None))
            if (!b.Gone && Vector3.Distance(at, b.transform.position) < 4) b.Detonate(0.25f);
        var me = transform.position + Vector3.up * (crouched ? 0.7f : 1.2f);
        if (!Frozen && Vector3.Distance(at, me) < 3.5f && Reaches(from, me))
        {
            Frozen = true; blownAt = Time.time;
            aiming = readying = false; throwTime = -1; droneOut = false;
        }
    }

    // ---- throwing ----

    void GrenadeDown()
    {
        if (grenades == 0 || readying || throwTime >= 0 || climb != Climb.None || droneOut) return;
        if (inCover) LeaveCover();
        if (aiming) AimPressed();
        readying = true;
    }

    void GrenadeUp()
    {
        if (!readying) return;
        readying = false;
        throwTime = 0; thrown = false;
        throwVelocity = LaunchVelocity();
        transform.rotation = Quaternion.Euler(0, yaw, 0);
    }

    Vector3 LaunchVelocity() => Quaternion.Euler(Mathf.Clamp(pitch - 22, -55, 30), yaw, 0) * Vector3.forward * ThrowSpeed;
    Vector3 LaunchPoint() => transform.position + Quaternion.Euler(0, yaw, 0) * new Vector3(0.25f, crouched ? 1.2f : 1.75f, 0.35f);

    // While readying or throwing he stands his ground, facing where the camera looks.
    void ThrowUpdate()
    {
        float dt = Time.deltaTime;
        if (readying) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, yaw, 0), 1 - Mathf.Exp(-14 * dt));
        fall = body.isGrounded ? -2 : fall - 9.81f * dt;
        body.Move(Vector3.up * fall * dt);
        speed = Speed = 0;
        if (throwTime >= 0)
        {
            throwTime += dt * ThrowPace;
            float at = ThrowFrom + throwTime;
            Play(ThrowClip, at / clips[ThrowClip].length);
            if (!thrown && at >= ThrowLet) Release();
            if (at >= ThrowTo) { throwTime = -1; act = -1; }
        }
        Animate(0);
    }

    void Release()
    {
        thrown = true;
        grenades--;
        flying = Instantiate(grenade, grenade.parent);
        flying.gameObject.SetActive(true);
        var from = LaunchPoint();
        // Never start it on the far side of a wall.
        var chest = transform.position + Vector3.up * 1.2f;
        if (Physics.Linecast(chest, from, out var wall, Solid, QueryTriggerInteraction.Ignore)) from = wall.point + wall.normal * 0.1f;
        flying.position = from;
        grenadeVelocity = throwVelocity;
        flyingUntil = Time.time + Fuse;
        Debug.Log("GRENADE thrown, left " + grenades);
    }

    // One step of a thrown grenade: falls, bounces, loses speed.
    static void Step(ref Vector3 p, ref Vector3 v, float dt)
    {
        v += Physics.gravity * dt;
        var move = v * dt;
        if (Physics.SphereCast(p, 0.06f, move.normalized, out var hit, move.magnitude, Solid, QueryTriggerInteraction.Ignore))
        {
            p = hit.point + hit.normal * 0.07f;
            v = Vector3.Reflect(v, hit.normal) * 0.42f;
            if (v.magnitude < 0.8f) v = Vector3.zero;
        }
        else p += move;
    }

    void BoomUpdate()
    {
        float since = Time.time - blastAt;
        blastLight.enabled = since < 0.5f;
        if (blastLight.enabled) blastLight.intensity = 60 * (1 - since / 0.5f);
        if (flying)
        {
            var p = flying.position;
            for (int i = 0; i < 3; i++) Step(ref p, ref grenadeVelocity, Time.deltaTime / 3);
            flying.position = p;
            if (grenadeVelocity != Vector3.zero) flying.Rotate(400 * Time.deltaTime, 250 * Time.deltaTime, 0);
            if (Time.time >= flyingUntil) { var at = p; Destroy(flying.gameObject); flying = null; Explode(at); }
        }
        if (Blown && Time.time - blownAt > 3) UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    // After the camera is placed: the grenade in his hand, and the shake from a blast.
    void BoomPose()
    {
        if (grenade)
        {
            float at = ThrowFrom + throwTime;
            bool inHand = readying || throwTime >= 0 && !thrown;
            grenade.gameObject.SetActive(inHand);
            if (inHand)
            {
                var hand = Bone(HumanBodyBones.RightHand);
                var finger = Bone(HumanBodyBones.RightMiddleProximal);
                grenade.position = finger ? Vector3.Lerp(hand.position, finger.position, 0.8f) : hand.position;
                grenade.rotation = hand.rotation;
            }
        }
        if (shake > 0)
        {
            cam.transform.position += Random.insideUnitSphere * shake * 0.12f;
            cam.transform.rotation *= Quaternion.Euler(Random.Range(-2f, 2f) * shake, Random.Range(-2f, 2f) * shake, 0);
            shake = Mathf.MoveTowards(shake, 0, Time.deltaTime * 1.4f);
        }
    }
}

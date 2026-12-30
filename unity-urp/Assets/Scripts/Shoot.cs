using UnityEngine;

// What shooting looks like: the draw, recoil through arms and chest, flash, gunSmoke, spent cases,
// hits on walls, and a reload done with both hands.
public partial class Player
{
    const float ReloadTime = 1.5f;

    float recoil, recoilSpeed;
    ParticleSystem flame, gunSmoke, gunSparks, grit;
    readonly Transform[] cases = new Transform[13];   // twelve spent cases and the dropped magazine
    readonly Vector3[] caseSpeed = new Vector3[13];
    readonly float[] caseGround = new float[13];
    Transform spare;
    int nextCase;
    bool magDropped, magSeated;

    void ShootStart()
    {
        var glowing = new Material(puffLook);
        glowing.SetFloat("_Dst", 1);   // flame and gunSparks add light
        flame = Cloud("muzzle flame", glowing, new Color(1f, 0.72f, 0.35f, 1), 0, 0);
        gunSparks = Cloud("gunSparks", glowing, new Color(1f, 0.65f, 0.25f, 1), 0, 1);
        gunSmoke = Cloud("gun smoke", puffLook, new Color(0.6f, 0.6f, 0.62f, 0.3f), 0, -0.02f);
        grit = Cloud("grit", puffLook, new Color(0.55f, 0.5f, 0.45f, 0.7f), 0, 0.15f);
        var metal = gun.GetComponentInChildren<Renderer>().sharedMaterial;
        Transform Bit(string name, Vector3 size, Color colour)
        {
            var bit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bit.name = name;
            Destroy(bit.GetComponent<Collider>());
            bit.GetComponent<Renderer>().material = new Material(metal) { mainTexture = null, color = colour };
            bit.transform.localScale = size;
            bit.SetActive(false);
            return bit.transform;
        }
        for (int i = 0; i < 12; i++) cases[i] = Bit("spent case", new Vector3(0.01f, 0.01f, 0.022f), new Color(0.75f, 0.55f, 0.2f));
        cases[12] = Bit("old magazine", new Vector3(0.022f, 0.1f, 0.035f), new Color(0.06f, 0.06f, 0.07f));
        spare = Bit("new magazine", new Vector3(0.022f, 0.1f, 0.035f), new Color(0.06f, 0.06f, 0.07f));
    }

    void Drop(int i, Vector3 at, Vector3 velocity)
    {
        cases[i].SetPositionAndRotation(at, gun.rotation);
        cases[i].gameObject.SetActive(true);
        caseSpeed[i] = velocity;
        caseGround[i] = Physics.Raycast(at, Vector3.down, out var floor, 4, Solid, QueryTriggerInteraction.Ignore) ? floor.point.y + 0.006f : at.y - 4;
    }

    void Flash(Vector3 muzzle, Vector3 dir)
    {
        recoilSpeed += 14;
        pitch -= 0.3f;   // the muzzle climbs a little and stays there
        flash.transform.position = muzzle + dir * 0.05f;
        flashUntil = Time.time + 0.05f;
        Burst(flame, muzzle + dir * 0.03f, 3, 0.012f, 0.1f, 0, 0.07f, 0.05f);
        Burst(flame, muzzle + dir * 0.09f, 2, 0.01f, 0.1f, 0, 0.045f, 0.04f);
        Burst(gunSmoke, muzzle + dir * 0.05f, 4, 0.015f, 0.15f, 0.2f, 0.07f, 0.6f);
        Drop(nextCase, gun.TransformPoint(0.03f, 0.07f, 0.04f), gun.right * Random.Range(1.2f, 1.9f) + gun.up * Random.Range(0.8f, 1.6f) - gun.forward * 0.3f);
        nextCase = (nextCase + 1) % 12;
    }

    void Impact(RaycastHit hit, bool person)
    {
        var at = hit.point + hit.normal * 0.02f;
        Burst(grit, at, person ? 5 : 10, 0.02f, 0.5f, person ? 0.1f : 0.4f, person ? 0.06f : 0.09f, 0.55f);
        if (!person) Burst(gunSparks, at, 7, 0.01f, 2.6f, 1.2f, 0.022f, 0.18f);
    }

    // Spring: a hard shove back, then the arms bring the gun home.
    void Recoil()
    {
        for (float left = Mathf.Min(Time.deltaTime, 0.1f); left > 0; left -= 0.008f)
        {
            float dt = Mathf.Min(left, 0.008f);
            recoilSpeed += (-recoil * 260 - recoilSpeed * 20) * dt;
            recoil += recoilSpeed * dt;
        }
        for (int i = 0; i < cases.Length; i++)
        {
            var c = cases[i];
            if (!c.gameObject.activeSelf || caseSpeed[i] == Vector3.zero) continue;
            caseSpeed[i] += Physics.gravity * Time.deltaTime;
            var at = c.position + caseSpeed[i] * Time.deltaTime;
            c.Rotate(720 * Time.deltaTime, 350 * Time.deltaTime, 0);
            if (at.y <= caseGround[i])
            {
                at.y = caseGround[i];
                caseSpeed[i] = caseSpeed[i].y < -1 ? new Vector3(caseSpeed[i].x * 0.4f, -caseSpeed[i].y * 0.3f, caseSpeed[i].z * 0.4f) : Vector3.zero;
                if (caseSpeed[i] == Vector3.zero) c.rotation = Quaternion.Euler(0, c.eulerAngles.y, i == 12 ? 90 : 0);
            }
            c.position = at;
        }
    }

    static float Ramp(float from, float to, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, x));

    // How far through the reload, or -1.
    float Reloading => Time.time < reloadUntil ? 1 - (reloadUntil - Time.time) / ReloadTime : -1;

    // Gun in close and canted while the hands work, and where the left hand goes meanwhile.
    void ReloadPose(float r, Vector3 chest, Vector3 forward, Vector3 across, Vector3 up, ref Vector3 held, ref Quaternion heldTurn)
    {
        if (r < 0) { magDropped = magSeated = false; return; }
        float close = Ramp(0, 0.18f, r) * (1 - Ramp(0.86f, 1, r));
        held = Vector3.Lerp(held, chest + forward * 0.3f + across * 0.04f - up * 0.02f, close);
        heldTurn = Quaternion.AngleAxis(32 * close, forward) * Quaternion.AngleAxis(-18 * close, across) * heldTurn;
        if (r > 0.12f && !magDropped) { magDropped = true; Drop(12, held - up * 0.07f, -up * 0.8f); }
        if (r > 0.64f && !magSeated) { magSeated = true; recoilSpeed -= 3; }   // slapped home
    }

    Vector3 LeftHand(float r, Vector3 grip, out float magazine)
    {
        magazine = 0;
        if (r < 0) return grip;
        var belt = Bone(HumanBodyBones.Hips).position - transform.right * 0.2f + transform.forward * 0.12f;
        var well = gun.TransformPoint(-0.02f, -0.11f, -0.06f);
        var slide = gun.TransformPoint(-0.035f, 0.07f, -0.02f - 0.08f * Ramp(0.74f, 0.8f, r) * (1 - Ramp(0.8f, 0.84f, r)));
        magazine = r > 0.36f && r < 0.66f ? 1 : 0;
        var at = Vector3.Lerp(grip, belt, Ramp(0.08f, 0.34f, r));
        at = Vector3.Lerp(at, well, Ramp(0.38f, 0.62f, r));
        at = Vector3.Lerp(at, slide, Ramp(0.66f, 0.75f, r));
        return Vector3.Lerp(at, grip, Ramp(0.85f, 0.97f, r));
    }
}

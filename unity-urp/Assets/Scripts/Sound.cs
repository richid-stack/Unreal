using UnityEngine;

// Real recordings: footsteps that follow the ground, leaves, water, the gun and the night.
public partial class Player
{
    public AudioClip[] sounds;
    int stepAt, lastPick = -1;
    float walked;

    // One of the recordings called name_N, never the same one twice running.
    public AudioClip Pick(string name)
    {
        if (sounds == null) return null;
        int count = 0;
        foreach (var c in sounds) if (c && c.name.StartsWith(name + "_")) count++;
        if (count == 0) return null;
        int n = Random.Range(0, count);
        if (n == lastPick && count > 1) n = (n + 1) % count;
        lastPick = n;
        foreach (var c in sounds) if (c && c.name.StartsWith(name + "_") && n-- == 0) return c;
        return null;
    }

    void Say(string name, float volume, float spread = 0.08f)
    {
        var clip = Pick(name);
        if (!clip) return;
        speaker.pitch = 1 + Random.Range(-spread, spread);
        speaker.PlayOneShot(clip, volume);
    }

    public void SayAt(string name, Vector3 at, float volume)
    {
        var clip = Pick(name);
        if (clip) AudioSource.PlayClipAtPoint(clip, Vector3.Lerp(at, cam.transform.position, 0.6f), volume);
    }

    void NightStart()
    {
        var loop = Pick("night");
        if (!loop) return;
        var air = cam.gameObject.AddComponent<AudioSource>();
        air.clip = loop; air.loop = true; air.volume = 0.5f; air.spatialBlend = 0;
        air.Play();
    }

    string Ground()
    {
        if (!Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out var hit, 1.2f, Solid, QueryTriggerInteraction.Ignore)) return "stone";
        var skin = hit.collider.GetComponent<Renderer>();
        var made = skin && skin.sharedMaterial ? skin.sharedMaterial.name : "";
        if (made.Contains("grass")) return "grass";
        if (made.Contains("deck") || made.Contains("floor") || made.Contains("rug")) return "wood";
        return "stone";
    }

    // A foot lands: with the stride while upright, by distance when crouched or aiming.
    void Steps(float real, bool striding)
    {
        bool down = false;
        int half = Mathf.FloorToInt((gait - 0.25f) * 2);
        if (striding) { down = half != stepAt; walked = 0; }
        else
        {
            walked += real * Time.deltaTime;
            if (walked > 0.65f) { down = true; walked = 0; }
        }
        stepAt = half;
        if (!down || real < 0.25f || climb != Climb.None || !body.isGrounded) return;
        float loud = crouched ? 0.12f : Mathf.Lerp(0.25f, 0.75f, Mathf.InverseLerp(WalkSpeed, SprintSpeed, real));
        Say(inWater ? "wade" : Ground(), loud);
    }
}

using UnityEngine;

// Walking through plants: a little slower, leaves sway and rustle, running through them can be heard.
public partial class Player
{
    bool inLeaves;
    float nextRustle;
    AudioClip rustle;

    // Down among the leaves he is hard to make out.
    public bool Hidden => inLeaves && crouched;
    float Drag => inLeaves ? 0.75f : 1;

    void BrushUpdate()
    {
        inLeaves = false;
        foreach (var f in Foliage.All)
        {
            if (!f.Holds(transform.position)) continue;
            inLeaves = true;
            if (Speed < 0.3f) continue;
            f.Brush(transform.position);
            if (Time.time < nextRustle) continue;
            nextRustle = Time.time + (Speed > 2 ? 0.25f : 0.5f);
            if (!rustle) rustle = Noise("rustle", 0.3f, 2.5f, 0.8f);
            speaker.pitch = Random.Range(0.8f, 1.2f);
            speaker.PlayOneShot(rustle, Mathf.Clamp(Speed / 5, 0.15f, 0.7f));
            if (watcher && !watcher.Down && Speed > 2.5f) watcher.Hear(transform.position, 7);
        }
    }
}

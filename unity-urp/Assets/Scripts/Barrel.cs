using UnityEngine;

// A red barrel: a bullet or a nearby blast sets it off.
public class Barrel : MonoBehaviour
{
    public bool Gone { get; private set; }
    float fuse = -1;

    public void Detonate(float delay = 0)
    {
        if (Gone || fuse >= 0) return;
        fuse = Time.time + delay;
    }

    void Update()
    {
        if (Gone || fuse < 0 || Time.time < fuse) return;
        Gone = true;
        foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        var player = FindFirstObjectByType<Player>();
        if (player) player.Explode(transform.position + Vector3.up * 0.5f);
    }
}

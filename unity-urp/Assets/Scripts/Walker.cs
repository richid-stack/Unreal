using UnityEngine;

// Keeps a walking character on a straight line: the mocap clip moves the hips, this puts them where we want.
// The character is solid: it waits instead of walking into a person or object, and can't be walked through.
public class Walker : MonoBehaviour
{
    public Transform hips, solid;
    public float distance = 6, speed = 1.3f;
    Vector3 start, dir, held;
    float travelled, waited;
    int way = 1;
    Animation anim;
    Collider own;

    void Start()
    {
        start = new Vector3(hips.position.x, 0, hips.position.z);
        dir = transform.forward;
        dir.y = 0; dir.Normalize();
        anim = GetComponent<Animation>();
        own = solid.GetComponent<Collider>();
    }

    bool Blocked()
    {
        var at = solid.position + dir * way * 0.45f;
        foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.55f, at + Vector3.up * 1.5f, 0.25f, ~0, QueryTriggerInteraction.Ignore))
            if (c != own) return true;
        return false;
    }

    void LateUpdate()
    {
        bool blocked = Blocked();
        waited = blocked ? waited + Time.deltaTime : 0;
        if (anim) anim["move"].speed = blocked ? 0 : 1;
        if (!blocked) travelled += way * speed * Time.deltaTime;
        // Turn round at the ends, or after waiting a while.
        if (travelled > distance || travelled < 0 || waited > 3)
        {
            way = -way;
            waited = 0;
            travelled = Mathf.Clamp(travelled, 0, distance);
            transform.RotateAround(hips.position, Vector3.up, 180);
        }
        var want = start + dir * travelled;
        transform.position += new Vector3(want.x - hips.position.x, 0, want.z - hips.position.z);
        solid.position = new Vector3(want.x, solid.position.y, want.z);
    }
}

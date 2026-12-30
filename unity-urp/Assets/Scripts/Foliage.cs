using System.Collections.Generic;
using UnityEngine;

// Leaves and twigs: they never block. He pushes through them, they sway and rustle, and they help hide him.
public class Foliage : MonoBehaviour
{
    public static readonly List<Foliage> All = new List<Foliage>();
    public float radius = 0.5f, height = 1;

    Quaternion rest;
    Vector3 push;
    float since = 9;

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }
    void Start() { rest = transform.rotation; }

    public bool Holds(Vector3 feet)
    {
        var d = feet - transform.position;
        float up = d.y; d.y = 0;
        return d.magnitude < radius && up > -0.6f && up < height;
    }

    public void Brush(Vector3 from)
    {
        var away = transform.position - from; away.y = 0;
        push = away.sqrMagnitude > 0.001f ? away.normalized : Vector3.forward;
        if (since > 0.5f) since = 0;
    }

    void Update()
    {
        if (since > 1.6f) return;
        since += Time.deltaTime;
        float bend = since > 1.5f ? 0 : 7 * Mathf.Sin(since * 11) * Mathf.Exp(-since * 3);
        var axis = Vector3.Cross(Vector3.up, push);
        transform.rotation = Quaternion.AngleAxis(bend, axis) * rest;
    }
}

using UnityEngine;

// Something afloat or hanging: it rocks gently about where it was put.
public class Bob : MonoBehaviour
{
    public float height = 0.05f, roll = 2.5f;
    Quaternion rest;
    float phase, lift;

    void Start() { rest = transform.localRotation; phase = transform.position.x * 1.7f + transform.position.z; }

    void Update()
    {
        float t = Time.time + phase, now = Mathf.Sin(t * 1.3f) * height;
        transform.position += Vector3.up * (now - lift);
        lift = now;
        transform.localRotation = rest * Quaternion.Euler(Mathf.Sin(t * 0.9f) * roll * 0.5f, 0, Mathf.Sin(t * 1.1f) * roll);
    }
}

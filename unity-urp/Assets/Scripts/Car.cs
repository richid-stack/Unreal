using System.Collections.Generic;
using UnityEngine;

// A car he can drive. It moves by itself (no physics engine): throttle, brake and steering,
// stopped by anything solid, and a man in its path at speed goes down.
public class Car : MonoBehaviour
{
    public static readonly List<Car> All = new List<Car>();
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    public Transform[] wheels;   // front left, front right, rear left, rear right
    public Light lamp;
    public Transform door;       // hinged at its front edge

    const float Top = 13, Back = 4, Base = 2.7f, Radius = 0.31f;
    public float Speed { get; private set; }
    public float Steer { get; private set; }
    float roll, bumpAt = -9;

    // 0 shut, 1 wide open.
    public void Open(float amount) { if (door) door.localRotation = Quaternion.Euler(0, 65 * amount, 0); }

    public Vector3 Door => transform.position - transform.right * 1.5f;

    public void Drive(Vector2 stick, float dt)
    {
        float throttle = Mathf.Abs(stick.y) > 0.15f ? stick.y : 0;
        if (throttle > 0) Speed = Mathf.MoveTowards(Speed, Top * throttle, (Speed < 0 ? 14 : 4.5f) * dt);
        else if (throttle < 0) Speed = Mathf.MoveTowards(Speed, Back * throttle, (Speed > 0 ? 12 : 3) * dt);
        else Speed = Mathf.MoveTowards(Speed, 0, 2.5f * dt);
        // Less lock at speed, so a thumb can hold a straight line.
        float want = Mathf.Abs(stick.x) > 0.1f ? stick.x : 0;
        Steer = Mathf.MoveTowards(Steer, want * Mathf.Lerp(1, 0.4f, Mathf.Abs(Speed) / Top), 2.8f * dt);

        float turn = Speed * Mathf.Tan(Steer * 33 * Mathf.Deg2Rad) / Base * Mathf.Rad2Deg * dt;
        var heading = transform.rotation * Quaternion.Euler(0, turn, 0);
        var next = transform.position + heading * Vector3.forward * (Speed * dt);
        if (Speed != 0 && Blocked(next, heading))
        {
            if (Mathf.Abs(Speed) > 3 && Time.time > bumpAt + 0.5f) { bumpAt = Time.time; Guard.HearAll(transform.position, 25); }
            Speed = -Speed * 0.15f;
        }
        else transform.SetPositionAndRotation(next, heading);
        Wheels(dt);
    }

    public void Park() { Speed = 0; Steer = 0; if (lamp) lamp.enabled = false; }

    bool Blocked(Vector3 at, Quaternion heading)
    {
        // Raised off the road, so kerbs and the ground do not count.
        var centre = at + Vector3.up * 0.85f;
        foreach (var c in Physics.OverlapBox(centre, new Vector3(0.92f, 0.5f, 2.15f), heading, ~0, QueryTriggerInteraction.Ignore))
        {
            if (c.transform.IsChildOf(transform) || c.GetComponentInParent<Player>()) continue;
            var guard = c.GetComponentInParent<Guard>();
            if (guard)
            {
                if (Mathf.Abs(Speed) > 3) { guard.Die(transform.forward * Mathf.Sign(Speed)); continue; }
                return true;
            }
            // Already touching it: allow the move that leads away.
            var to = c.bounds.center - transform.position; to.y = 0;
            if (c.bounds.size.x < 3 && c.bounds.size.z < 3 && Vector3.Dot(to, at - transform.position) < 0) continue;
            return true;
        }
        return false;
    }

    void Wheels(float dt)
    {
        roll = Mathf.Repeat(roll + Speed * dt / Radius * Mathf.Rad2Deg, 360);
        if (wheels == null) return;
        for (int i = 0; i < wheels.Length; i++)
            if (wheels[i]) wheels[i].localRotation = Quaternion.Euler(0, i < 2 ? Steer * 30 : 0, 0) * Quaternion.Euler(roll, 0, 0);
    }
}

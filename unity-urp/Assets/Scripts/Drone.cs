using UnityEngine;

// The scouting drone: fly it ahead, look around, mark the guard. He stays behind, watching the screen.
public partial class Player
{
    public Transform drone;   // the model, about its middle

    const float DroneSpeed = 4.5f, DroneRange = 40, BatteryLife = 45;
    bool droneOut;
    float droneYaw, dronePitch, battery = 1, backYaw, backPitch;
    bool marked;

    void DroneStart()
    {
        if (drone) drone.gameObject.SetActive(false);
    }

    // ?dronetest: the guard stands still and he starts a few paces behind.
    void DroneTest()
    {
        var g = FindFirstObjectByType<Guard>();
        if (!g) return;
        g.standStill = true;
        var chest = g.transform.position + Vector3.up * 1.4f;
        foreach (var away in new[] { -g.transform.forward, g.transform.right, -g.transform.right, g.transform.forward })
        {
            float far = Physics.Raycast(chest, away, out var wall, 9, Solid, QueryTriggerInteraction.Ignore) ? wall.distance - 0.6f : 9;
            if (far < 5) continue;
            body.enabled = false;
            transform.position = g.transform.position + away * far + Vector3.up * 0.05f;
            transform.rotation = Quaternion.LookRotation(-away);
            yaw = transform.eulerAngles.y;
            body.enabled = true;
            Debug.Log("DRONETEST " + far + " from the guard");
            return;
        }
    }

    void DroneToggle()
    {
        if (droneOut) { DroneBack(); return; }
        if (!drone || battery < 0.15f || climb != Climb.None || readying || throwTime >= 0) return;
        if (inCover) LeaveCover();
        if (aiming) AimPressed();
        droneOut = true;
        backYaw = yaw; backPitch = pitch;
        droneYaw = yaw; dronePitch = 15;
        var chest = transform.position + Vector3.up * 1.5f;
        var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        var at = Physics.SphereCast(chest, 0.25f, forward, out var wall, 1, Solid, QueryTriggerInteraction.Ignore) ? chest + forward * Mathf.Max(0, wall.distance - 0.05f) : chest + forward;
        drone.position = at + Vector3.up * 0.4f;
        drone.gameObject.SetActive(true);
        yaw = droneYaw; pitch = dronePitch;
        Debug.Log("DRONE out");
    }

    void DroneBack()
    {
        if (!droneOut) return;
        droneOut = false;
        drone.gameObject.SetActive(false);
        yaw = backYaw; pitch = backPitch;
        Debug.Log("DRONE back");
    }

    // stick flies level, lift is -1..1 from the UP and DOWN buttons
    void DroneUpdate(Vector2 stick, float lift)
    {
        float dt = Time.deltaTime;
        var move = (Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y) * DroneSpeed + Vector3.up * lift * 2.5f) * dt;
        var p = drone.position;
        for (int i = 0; i < 2 && move.sqrMagnitude > 1e-7f; i++)
        {
            if (!Physics.SphereCast(p, 0.22f, move.normalized, out var hit, move.magnitude + 0.02f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore)) { p += move; break; }
            move = Vector3.ProjectOnPlane(move, hit.normal);   // slide along whatever it meets
        }
        var home = transform.position + Vector3.up * 1.5f;
        p = home + Vector3.ClampMagnitude(p - home, DroneRange);
        p.y = Mathf.Min(p.y, transform.position.y + 9);
        drone.position = p;
        var tilt = new Vector3(stick.y, 0, -stick.x) * 12;
        drone.rotation = Quaternion.Slerp(drone.rotation, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(tilt), 1 - Mathf.Exp(-8 * dt));

        // The player stands or crouches where he was.
        fall = body.isGrounded ? -2 : fall - 9.81f * dt;
        body.Move(Vector3.up * fall * dt);
        speed = Speed = 0;
        Animate(0);
        if (watcher && !watcher.Down && Vector3.Distance(p, watcher.transform.position + Vector3.up * 1.6f) < 3) watcher.Hear(p, 4);
        battery -= dt / BatteryLife;
        if (battery <= 0 || watcher && watcher.Chasing) DroneBack();
    }

    void DroneMark()
    {
        if (!droneOut || !watcher || watcher.Down) return;
        var chest = watcher.transform.position + Vector3.up * 1.2f;
        var to = chest - cam.transform.position;
        if (Vector3.Angle(cam.transform.forward, to) > 14 || to.magnitude > 45) return;
        // His own body is not in the way of seeing him.
        if (Physics.Linecast(cam.transform.position, chest, Solid, QueryTriggerInteraction.Ignore)) return;
        marked = true;
        Debug.Log("DRONE marked the guard");
    }

    void DroneView()
    {
        var turn = Quaternion.Euler(pitch, yaw, 0);
        cam.fieldOfView = cam.aspect < 1 ? 85 : 68;
        cam.transform.SetPositionAndRotation(drone.position + turn * new Vector3(0, -0.08f, 0.24f), turn);
    }
}

using UnityEngine;

// Getting in, sitting at the wheel, driving off and getting out again.
public partial class Player
{
    public Car Driving { get; private set; }
    Car carNear;
    float carLook, noiseAt;

    // ?cartest: no guards, standing at the driver's door.
    void CarTest()
    {
        if (Car.All.Count == 0) return;
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
        var car = Car.All[0];
        body.enabled = false;
        transform.SetPositionAndRotation(car.Door + Vector3.up * 0.1f, car.transform.rotation);
        yaw = car.transform.eulerAngles.y;
        body.enabled = true;
    }

    // The car he is standing beside, if any.
    void CarNear()
    {
        carNear = null;
        if (climb != Climb.None || inCover || inWater || droneOut) return;
        foreach (var c in Car.All)
        {
            var d = c.Door - transform.position; d.y = 0;
            if (d.magnitude < 1.6f) carNear = c;
        }
    }

    void GetIn()
    {
        if (!carNear || Driving) return;
        if (crouched) ToggleCrouch();
        Driving = carNear;
        aiming = false; aimBlend = 0; queuedShot = false; speed = 0; carLook = 0;
        body.enabled = false;
        if (gun) gun.gameObject.SetActive(false);
        if (pouch) pouch.gameObject.SetActive(false);
        if (Driving.lamp) Driving.lamp.enabled = true;
        Say("dry", 0.8f);
        Debug.Log("CAR in");
    }

    void GetOut()
    {
        if (!Driving || Mathf.Abs(Driving.Speed) > 1.5f) return;
        var car = Driving.transform;
        foreach (float side in new[] { -1.6f, 1.6f })   // driver's door first
        {
            var at = car.position + car.right * side + Vector3.up * 0.1f;
            if (Physics.CheckCapsule(at + Vector3.up * 0.45f, at + Vector3.up * 1.5f, 0.3f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore)) continue;
            Driving.Park(); Driving = null;
            transform.SetPositionAndRotation(at, Quaternion.Euler(0, car.eulerAngles.y, 0));
            yaw = car.eulerAngles.y;
            body.enabled = true; fall = 0;
            if (gun) gun.gameObject.SetActive(true);
            if (pouch) pouch.gameObject.SetActive(true);
            Debug.Log("CAR out");
            return;
        }
    }

    void DriveUpdate(Vector2 stick)
    {
        Driving.Drive(stick, Time.deltaTime);
        Speed = Mathf.Abs(Driving.Speed);
        transform.SetPositionAndRotation(Driving.transform.position, Driving.transform.rotation);
        if (Speed > 1 && Time.time > noiseAt) { noiseAt = Time.time + 1; Guard.HearAll(transform.position, 14); }
        Animate(0);
    }

    // Seated: thighs forward, shins down, hands on the wheel. The view follows behind the car.
    void DrivePose()
    {
        var car = Driving.transform;
        var right = car.right;
        void Bend(HumanBodyBones bone, float angle) { var b = Bone(bone); b.rotation = Quaternion.AngleAxis(angle, right) * b.rotation; }
        Bend(HumanBodyBones.Spine, -10);
        foreach (var (upper, lower) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg) })
        {
            Bend(upper, -82);
            Bend(lower, 58);
        }
        transform.position += car.TransformPoint(-0.37f, 0.52f, -0.08f) - Bone(HumanBodyBones.Hips).position;

        var wheel = car.TransformPoint(-0.36f, 0.84f, 0.55f);
        var axis = car.TransformDirection(new Vector3(0, -0.3f, 1)).normalized;
        var spin = Quaternion.AngleAxis(-Driving.Steer * 70, axis);
        foreach (int side in new[] { 0, 1 })
        {
            float s = side == 0 ? -1 : 1;
            var rim = wheel + spin * (right * s * 0.17f + car.up * 0.07f);
            Hold(side, rim - car.forward * 0.06f, car.forward, car.up, -right * s, 1);
        }

        float dt = Time.deltaTime;
        carLook = Mathf.MoveTowards(carLook, 0, (Mathf.Abs(Driving.Speed) > 2 ? 60 : 0) * dt);
        var turn = Quaternion.Euler(14, car.eulerAngles.y + carLook, 0);
        var pivot = car.position + Vector3.up * 1.6f;
        float free = 6.5f;
        foreach (var hit in Physics.SphereCastAll(pivot, 0.25f, turn * Vector3.back, free, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore))
            if (hit.distance < free && !hit.transform.IsChildOf(car) && hit.collider.name != "barrier") free = hit.distance;
        cam.fieldOfView = cam.aspect < 1 ? 75 : 60;
        cam.transform.SetPositionAndRotation(pivot + turn * Vector3.back * Mathf.Max(2, free), turn);
        yaw = car.eulerAngles.y + carLook;
    }
}

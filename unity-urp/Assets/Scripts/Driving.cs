using UnityEngine;

// Getting in, sitting at the wheel, driving off and getting out again.
public partial class Player
{
    public Car Driving { get; private set; }
    Car carNear;
    float carLook, noiseAt, carTime;

    // Recorded moves: at the wheel, getting in, getting out (see PlayerClips).
    const int DriveMove = 23, EnterMove = 24, ExitMove = 25;
    const float Pace_ = 1.4f;   // the recorded moves are unhurried
    enum Seat { Out, GettingIn, AtWheel, GettingOut }
    Seat seat;
    Vector3 fromPos; Quaternion fromTurn;
    public bool AtWheel => seat == Seat.AtWheel;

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
        seat = Seat.GettingIn; carTime = 0;
        fromPos = transform.position; fromTurn = transform.rotation;
        body.enabled = false;
        if (gun) gun.gameObject.SetActive(false);
        if (pouch) pouch.gameObject.SetActive(false);
        Debug.Log("CAR getting in");
    }

    void GetOut()
    {
        if (!Driving || seat != Seat.AtWheel || Mathf.Abs(Driving.Speed) > 1.5f) return;
        var car = Driving.transform;
        var beside = car.position - car.right * 2.2f + Vector3.up * 0.1f;   // the driver's side
        if (Physics.CheckCapsule(beside + Vector3.up * 0.45f, beside + Vector3.up * 1.5f, 0.3f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore)) return;
        Driving.Park();
        seat = Seat.GettingOut; carTime = 0;
        Debug.Log("CAR getting out");
    }

    float MoveTime(int move) => Mathf.Clamp01(carTime * Pace_ / clips[move].length);

    static float Window(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

    void DriveUpdate(Vector2 stick)
    {
        var car = Driving.transform;
        carTime += Time.deltaTime;
        if (seat == Seat.GettingIn)
        {
            float t = MoveTime(EnterMove);
            act = EnterMove; actTime = Mathf.Min(t, 0.999f);
            // Where the recording starts: beside the door, facing the car.
            var start = car.TransformPoint(-2.23f, 0, 0.07f); start.y = car.position.y;
            float settle = Mathf.Clamp01(carTime / 0.35f);
            transform.SetPositionAndRotation(Vector3.Lerp(fromPos, start, settle), Quaternion.Slerp(fromTurn, car.rotation * Quaternion.Euler(0, 90, 0), settle));
            Driving.Open(Window(0.06f, 0.22f, t) * (1 - Window(0.78f, 0.95f, t)));
            if (t >= 1) { seat = Seat.AtWheel; carTime = 0; if (Driving.lamp) Driving.lamp.enabled = true; Say("dry", 0.8f); Debug.Log("CAR in"); }
        }
        else if (seat == Seat.AtWheel)
        {
            act = DriveMove; actTime = Mathf.Repeat(carTime / clips[DriveMove].length, 1);
            Driving.Drive(stick, Time.deltaTime);
            transform.SetPositionAndRotation(car.position, car.rotation);
            if (Mathf.Abs(Driving.Speed) > 1 && Time.time > noiseAt) { noiseAt = Time.time + 1; Guard.HearAll(transform.position, 14); }
        }
        else
        {
            float t = MoveTime(ExitMove);
            act = ExitMove; actTime = Mathf.Min(t, 0.999f);
            transform.SetPositionAndRotation(car.TransformPoint(-0.37f, 0, -0.08f), car.rotation);
            Driving.Open(Window(0, 0.15f, t) * (1 - Window(0.72f, 0.9f, t)));
            if (t >= 1) { Stand(); return; }
        }
        Speed = seat == Seat.AtWheel ? Mathf.Abs(Driving.Speed) : 0;
        Animate(0);
    }

    // On his feet again where the recording left him.
    void Stand()
    {
        var car = Driving.transform;
        var hips = Bone(HumanBodyBones.Hips).position;
        Driving.Open(0);
        Driving = null; seat = Seat.Out; act = -1;
        transform.SetPositionAndRotation(new Vector3(hips.x, car.position.y + 0.08f, hips.z), Quaternion.Euler(0, car.eulerAngles.y - 90, 0));
        yaw = car.eulerAngles.y - 90;
        body.enabled = true; fall = 0;
        if (gun) gun.gameObject.SetActive(true);
        if (pouch) pouch.gameObject.SetActive(true);
        Debug.Log("CAR out");
    }

    // After the recording: his hips to the seat, hands to the wheel, and the view from outside.
    void DrivePose()
    {
        var car = Driving.transform;
        var right = car.right;
        float hold = seat == Seat.AtWheel ? 1 : seat == Seat.GettingIn ? Window(0.45f, 0.85f, MoveTime(EnterMove)) : 1 - Window(0.1f, 0.55f, MoveTime(ExitMove));
        transform.position += (car.TransformPoint(-0.37f, 0.41f, -0.08f) - Bone(HumanBodyBones.Hips).position) * hold;

        if (seat == Seat.AtWheel)
        {
            var wheel = car.TransformPoint(-0.36f, 0.84f, 0.55f);
            var axis = car.TransformDirection(new Vector3(0, -0.3f, 1)).normalized;
            var spin = Quaternion.AngleAxis(-Driving.Steer * 70, axis);
            foreach (int side in new[] { 0, 1 })
            {
                float s = side == 0 ? -1 : 1;
                var rim = wheel + spin * (right * s * 0.17f + car.up * 0.07f);
                Hold(side, rim - car.forward * 0.06f, car.forward, car.up, -right * s, 1);
            }
        }

        float dt = Time.deltaTime;
        carLook = Mathf.MoveTowards(carLook, 0, (Mathf.Abs(Driving.Speed) > 2 ? 60 : 0) * dt);
        // From the driver's side while he gets in or out; behind the car once he drives.
        bool wheeling = seat == Seat.AtWheel;
        var turn = Quaternion.Euler(14, car.eulerAngles.y + (wheeling ? carLook : 65), 0);
        var pivot = car.position + Vector3.up * (wheeling ? 1.6f : 1.1f);
        float free = wheeling ? 6.5f : 4.6f;
        foreach (var hit in Physics.SphereCastAll(pivot, 0.25f, turn * Vector3.back, free, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore))
            if (hit.distance < free && !hit.transform.IsChildOf(car) && hit.collider.name != "barrier") free = hit.distance;
        cam.fieldOfView = cam.aspect < 1 ? 75 : 60;
        var want = pivot + turn * Vector3.back * Mathf.Max(2, free);
        float ease = 1 - Mathf.Exp(-8 * dt);
        bool settling = carTime < 0.8f;
        cam.transform.SetPositionAndRotation(settling ? Vector3.Lerp(cam.transform.position, want, ease) : want,
            settling ? Quaternion.Slerp(cam.transform.rotation, turn, ease) : turn);
        yaw = car.eulerAngles.y + carLook;
    }
}

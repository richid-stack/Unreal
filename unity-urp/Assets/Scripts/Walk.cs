using UnityEngine;

// First-person walking: left half of the screen moves, right half looks around. WASD/arrows + mouse on a computer.
public class Walk : MonoBehaviour
{
    float yaw, pitch;
    int moveId = -1;
    Vector2 moveStart, stick, lastMouse;

    void Start()
    {
        Application.targetFrameRate = 60;
        var e = transform.eulerAngles;
        yaw = e.y; pitch = Mathf.DeltaAngle(0, e.x);
    }

    void Update()
    {
        var cam = GetComponent<Camera>();
        cam.fieldOfView = cam.aspect < 1 ? 75 : 55;   // keep a wide enough view on an upright phone
        stick = Vector2.zero;
        float unit = Mathf.Min(Screen.width, Screen.height);
        bool moving = false;
        foreach (var t in Input.touches)
        {
            if (t.phase == TouchPhase.Began && t.position.x < Screen.width / 2 && moveId < 0) { moveId = t.fingerId; moveStart = t.position; }
            if (t.fingerId == moveId)
            {
                moving = true;
                stick = Vector2.ClampMagnitude((t.position - moveStart) / (unit * 0.18f), 1);
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) moveId = -1;
            }
            else Look(t.deltaPosition / unit);
        }
        if (!moving) moveId = -1;
        if (Input.touchCount == 0)
        {
            Vector2 m = Input.mousePosition;
            if (Input.GetMouseButton(0) && !Input.GetMouseButtonDown(0) && !Application.isMobilePlatform) Look((m - lastMouse) / unit);
            lastMouse = m;
        }
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) stick.y += 1;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) stick.y -= 1;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) stick.x += 1;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) stick.x -= 1;

        transform.rotation = Quaternion.Euler(pitch, yaw, 0);
        var step = Quaternion.Euler(0, yaw, 0) * new Vector3(stick.x, 0, stick.y) * 3.5f * Time.deltaTime;
        var p = transform.position;
        // Move one axis at a time so you slide along walls.
        if (Open(p.x + step.x, p.z)) p.x += step.x;
        if (Open(p.x, p.z + step.z)) p.z += step.z;
        float ground = (p.x < -4f || (p.x > 4f && p.z > 9f)) ? 0.15f : 0f;
        p.y = Mathf.MoveTowards(p.y, ground + 1.6f, Time.deltaTime);
        transform.position = p;
    }

    void Look(Vector2 d)
    {
        yaw += d.x * 140;
        pitch = Mathf.Clamp(pitch - d.y * 100, -55, 55);
    }

    static bool Open(float x, float z) =>
        x > -8.6f && x < 30 && z > -12 && z < 41.4f && !(x > 4.6f && z > 12.5f && z < 17.6f);

    void OnGUI()
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.width / 40), alignment = TextAnchor.UpperCenter };
        if (Time.timeSinceLevelLoad < 8)
            GUI.Label(new Rect(0, 20, Screen.width, 80), "Left side: drag to walk\nRight side: drag to look", style);
    }
}

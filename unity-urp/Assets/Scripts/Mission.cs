using UnityEngine;

// Tonight's case: over the wall, search the house, work out where the missing man is, get away.
public partial class Player
{
    public Vector3 getaway;          // where the car waits

    int stage, wrong;
    float missionStart, doneAt;
    Clue[] clues;
    Clue near;                       // what EXAMINE would look at
    public Clue Reading { get; private set; }
    public bool Deciding { get; private set; }
    string notice;
    float noticeAt = -9;

    public const string Question = "Kofi Asante is alive, and they move him before light.\nWhere do you send the police?";

    public int Stage => stage;
    public bool Complete => stage == 4;
    public int Found { get { int n = 0; foreach (var c in clues) if (c.found) n++; return n; } }
    public string Objective => stage == 0 ? "GET OVER THE WALL"
        : stage == 1 ? $"SEARCH THE HOUSE FOR KOFI ASANTE   EVIDENCE {Found}/{clues.Length}"
        : stage == 2 ? "DECIDE WHERE HE IS" : stage == 3 ? "GET BACK OUT TO YOUR CAR" : "CASE CLOSED";
    // While searching there is no arrow to the evidence: only to the house until you are in it.
    public bool ShowGoal => stage != 1 || transform.position.z < 8.2f;
    public Vector3 Goal => stage == 0 ? new Vector3(-6, 2.9f, -18) : stage == 1 ? new Vector3(2, 1.3f, 8.2f) : getaway + Vector3.up;
    public string Result => wrong == 0 ? "Police found him aboard the canoe ADOM at Jamestown, minutes before the tide." : "He was found at Jamestown, but the wrong call cost an hour he nearly did not have.";

    void MissionStart() => clues = FindObjectsByType<Clue>(FindObjectsSortMode.None);

    void MissionUpdate()
    {
        if (clues.Length == 0) return;
        if (missionStart == 0) missionStart = Time.time;
        var p = transform.position;
        bool inside = p.z > -17.7f && Mathf.Abs(p.x) < 18;
        if (stage == 0 && inside) Next(1);
        else if (stage == 3 && Flat(p - getaway) < 2.6f)
        {
            Next(4);
            doneAt = Time.time;
            Frozen = true;
        }
        else if (stage == 4 && Time.time > doneAt + 10) UnityEngine.SceneManagement.SceneManager.LoadScene(0);

        near = null;
        if (stage != 1 || climb != Climb.None || inWater || droneOut) return;
        var eye = p + Vector3.up * (crouched ? 1.0f : 1.5f);
        float best = 1.9f;
        foreach (var c in clues)
        {
            float d = Flat(c.transform.position - p);
            if (c.found || d >= best || !Visible(eye, c)) continue;
            best = d; near = c;
        }
        if (Input.GetKeyDown(KeyCode.T)) Examine();
    }

    // Nothing solid between his eyes and it (the thing it lies on does not count).
    bool Visible(Vector3 eye, Clue c)
    {
        var at = c.transform.position + Vector3.up * 0.1f;
        var to = at - eye;
        return !Physics.Raycast(eye, to.normalized, out _, Mathf.Max(0, to.magnitude - 0.45f), ~((1 << 1) | (1 << 2)), QueryTriggerInteraction.Ignore);
    }

    void Examine()
    {
        if (!near) return;
        if (near.locked && Found < 4)
        {
            notice = "THE SAFE IS LOCKED. SOMEWHERE IN THE HOUSE IS THE COMBINATION.";
            noticeAt = Time.time;
            Say("dry", 0.8f);
            return;
        }
        Say("dry", 0.8f);
        near.found = true;
        Reading = near;
        Pause(true);
        Debug.Log($"CASE found {near.title} ({Found}/{clues.Length})");
    }

    void CloseReading()
    {
        Reading = null;
        Pause(false);
        if (stage == 1 && Found == clues.Length)
        {
            Next(2);
            Deciding = true;
            Pause(true);
        }
    }

    // 1 is the canoe at Jamestown.
    void Answer(int choice)
    {
        if (choice != 1)
        {
            wrong++;
            notice = "THAT DOES NOT FIT THE EVIDENCE. READ THE MESSAGE AND THE RECEIPT AGAIN.";
            noticeAt = Time.unscaledTime;
            return;
        }
        Deciding = false;
        Pause(false);
        Next(3);
    }

    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    void Next(int s)
    {
        stage = s;
        Debug.Log("MISSION stage " + s);
    }

    public float MissionTime => (stage == 4 ? doneAt : Time.time) - missionStart;

    // ?casetest: no guards, standing in the dining room.
    void CaseTest()
    {
        foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
        body.enabled = false;
        var url = Application.absoluteURL;
        var at = new Vector3(1.6f, 0.2f, 11.4f); float face = 0;
        if (url.Contains("study")) { at = new Vector3(6.3f, 0.2f, 10.6f); face = 85; }
        if (url.Contains("bedroom")) { at = new Vector3(6.9f, 0.2f, 15f); face = 25; }
        if (url.Contains("safe"))
        {
            at = new Vector3(8.6f, 0.2f, 9.2f); face = 90;
            foreach (var c in clues) c.found = !c.locked;
        }
        transform.position = at; transform.rotation = Quaternion.Euler(0, face, 0); yaw = face; pitch = 18;
        body.enabled = true;
        stage = 1;
    }
}

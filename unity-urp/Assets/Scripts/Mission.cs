using UnityEngine;

// Tonight's case: over the wall, search the house, work out where the missing man is, get away.
public partial class Player
{
    public Vector3 getaway;          // where the car waits
    public bool warehouse;           // the gang's place: find their book, get back out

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
    public string Objective => harbour ? HarbourObjective : warehouse ? (stage == 1 ? "FIND THE GANG'S BOOK" : stage == 3 ? "GET OUT THE WAY YOU CAME" : "CASE CLOSED") : stage == 0 ? "GET OVER THE WALL"
        : stage == 1 ? $"SEARCH THE HOUSE FOR KOFI ASANTE   EVIDENCE {Found}/{clues.Length}"
        : stage == 2 ? "DECIDE WHERE HE IS" : stage == 3 ? Driving ? "DRIVE AWAY" : "GET BACK OUT TO YOUR CAR" : "CASE CLOSED";
    // While searching there is no arrow to the evidence: only to the house until you are in it.
    public bool ShowGoal => warehouse ? stage == 3 : harbour || stage != 1 || transform.position.z < 8.2f;
    public Vector3 Goal => harbour ? HarbourGoal : stage == 0 ? new Vector3(-6, 2.9f, -18) : stage == 1 ? new Vector3(2, 1.3f, 8.2f) : getaway + Vector3.up;
    public string Result => warehouse ? "You have their book, and you know where he is." : harbour ? "Kofi Asante is alive and safe. The men who took him will answer for it." : wrong == 0 ? "He is alive, tied in the canoe ADOM at Jamestown. The tide will not wait." : "You know where he is, but the wrong call cost time he does not have.";

    void MissionStart()
    {
        clues = FindObjectsByType<Clue>(FindObjectsSortMode.None);
        if (warehouse) stage = 1;
    }

    void MissionUpdate()
    {
        if (harbour) { HarbourUpdate(); return; }
        if (clues.Length == 0) return;
        if (missionStart == 0) missionStart = Time.time;
        var p = transform.position;
        bool inside = p.z > -17.7f && Mathf.Abs(p.x) < 18;
        if (warehouse)
        {
            if (stage == 3 && Flat(p - getaway) < 2) { Next(4); doneAt = Time.time; Frozen = true; }
            else if (stage == 4 && Time.time > doneAt + 10) UnityEngine.SceneManagement.SceneManager.LoadScene(0);
        }
        else if (stage == 0 && inside) Next(1);
        else if (stage == 3 && Driving && Flat(p - getaway) > 14)   // in the car and away
        {
            Next(4);
            doneAt = Time.time;
            Frozen = true;
            caseTime = Time.time - missionStart;
        }
        else if (stage == 4 && Time.time > doneAt + 6) ToJamestown();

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
        if (CanFree) { Free(); return; }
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
        if (warehouse) { if (stage == 1 && Found == clues.Length) Next(3); return; }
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

    // Out of the house and down to the shore.
    static void ToJamestown()
    {
        if (Application.CanStreamedLevelBeLoaded("harbour")) UnityEngine.SceneManagement.SceneManager.LoadScene("harbour");
        else GoToPage("harbour/");
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void GoToPage(string url);
#else
    static void GoToPage(string url) => UnityEngine.SceneManagement.SceneManager.LoadScene(0);
#endif

    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    void Next(int s)
    {
        stage = s;
        Debug.Log("MISSION stage " + s);
    }

    public float MissionTime => (stage == 4 ? doneAt : Time.time) - missionStart + (harbour ? caseTime : 0);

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

using UnityEngine;

// Tonight's job: over the wall, take the file from the living room, get back to the car.
public partial class Player
{
    public Transform intel;          // the file
    public Vector3 getaway;          // where the car waits

    int stage;
    float missionStart, doneAt;

    public int Stage => stage;
    public bool Complete => stage == 3;
    public string Objective => stage == 0 ? "GET OVER THE WALL" : stage == 1 ? "TAKE THE FILE FROM THE LIVING ROOM"
                             : stage == 2 ? "GET BACK OUT TO YOUR CAR" : "MISSION COMPLETE";
    public Vector3 Goal => stage == 0 ? new Vector3(-6, 2.9f, -18) : stage == 1 && intel ? intel.position : getaway + Vector3.up;

    void MissionUpdate()
    {
        if (!intel) return;
        if (missionStart == 0) missionStart = Time.time;
        var p = transform.position;
        bool inside = p.z > -17.7f && Mathf.Abs(p.x) < 18;
        if (stage == 0 && inside) Next(1);
        else if (stage == 1 && Flat(p - intel.position) < 1.3f && climb == Climb.None)
        {
            intel.gameObject.SetActive(false);
            Say("dry", 0.8f);
            Next(2);
        }
        else if (stage == 2 && Flat(p - getaway) < 2.6f)
        {
            Next(3);
            doneAt = Time.time;
            Frozen = true;
        }
        else if (stage == 3 && Time.time > doneAt + 8) UnityEngine.SceneManagement.SceneManager.LoadScene(0);
    }

    static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

    void Next(int s)
    {
        stage = s;
        Debug.Log("MISSION stage " + s);
    }

    public float MissionTime => (stage == 3 ? doneAt : Time.time) - missionStart;
}

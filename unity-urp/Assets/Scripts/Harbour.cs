using UnityEngine;

// Jamestown: find the canoe before the tide takes it, cut Kofi Asante loose and walk him to the car.
public partial class Player
{
    public bool harbour;             // set when this is the beach
    public Captive captive;
    public Transform canoe;          // the one he is lying in; the tide lifts it and drags it out
    public const float TideSeconds = 360;

    public static float caseTime;    // how long the house took, carried over to the end screen
    float tideStart;
    Vector3 canoeHome;
    public bool TideLost { get; private set; }

    public bool CanFree => harbour && stage == 1 && !inWaterDeep && captive && Flat(captive.transform.position - transform.position) < 2.2f;
    bool inWaterDeep => swimming;

    string Clock(float s) => Mathf.FloorToInt(s / 60) + ":" + Mathf.FloorToInt(s % 60).ToString("00");
    float TideLeft => Mathf.Max(0, TideSeconds - (Time.time - tideStart));
    string HarbourObjective => stage == 1 ? $"FIND KOFI IN THE CANOE ADOM   TIDE TURNS IN {Clock(TideLeft)}"
        : stage == 2 ? "BRING KOFI BACK TO THE CAR" : "CASE CLOSED";
    Vector3 HarbourGoal => stage == 1 && canoe ? canoe.position + Vector3.up * 1.6f : getaway + Vector3.up;

    void HarbourStart()
    {
        if (!harbour) return;
        stage = 1;
        tideStart = missionStart = Time.time;
        if (canoe) canoeHome = canoe.position;
        // Testing: ?harbourtest starts beside the canoe with no guards; ?tidetest has a short tide.
        var url = Application.absoluteURL;
        if (url.Contains("harbourtest"))
        {
            foreach (var g in FindObjectsByType<Guard>(FindObjectsSortMode.None)) g.gameObject.SetActive(false);
            body.enabled = false;
            transform.position = canoeHome + new Vector3(2.2f, 0.8f, -3.5f);
            yaw = -25; transform.rotation = Quaternion.Euler(0, yaw, 0); pitch = 18;
            body.enabled = true;
        }
        if (url.Contains("tidetest")) tideStart = Time.time - TideSeconds + 20;
    }

    void HarbourUpdate()
    {
        if (stage == 1)
        {
            // The sea creeps in: the canoe lifts and works its way off the sand.
            float gone = 1 - TideLeft / TideSeconds;
            if (canoe) canoe.position = canoeHome + new Vector3(0, gone * 0.12f, gone * gone * 1.6f);
            if (Input.GetKeyDown(KeyCode.T) && CanFree) Free();
            if (TideLeft <= 0 && !TideLost)
            {
                TideLost = true; Frozen = true; doneAt = Time.time;
                Debug.Log("CASE tide lost");
            }
        }
        else if (stage == 2 && Flat(transform.position - getaway) < 3.2f && captive && Flat(captive.transform.position - getaway) < 6)
        {
            Next(4);
            doneAt = Time.time; Frozen = true;
        }
        if (TideLost && Time.time > doneAt + 6) UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        if (stage == 4 && Time.time > doneAt + 14) UnityEngine.SceneManagement.SceneManager.LoadScene(0);
    }

    void Free()
    {
        Say("dry", 0.8f);
        captive.Free(this);
        notice = "KOFI: \"THANK GOD. MY LEGS ARE NUMB... STAY WITH ME. DON'T LET THEM TAKE ME AGAIN.\"";
        noticeAt = Time.time;
        Next(2);
    }
}

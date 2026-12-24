using UnityEngine;

// Keeps a walking character on a straight line: the mocap clip moves the hips, this puts them where we want.
public class Walker : MonoBehaviour
{
    public Transform hips;
    public float distance = 6, speed = 1.3f;
    Vector3 start, dir;
    float travelled;
    int way = 1;

    void Start()
    {
        start = new Vector3(hips.position.x, 0, hips.position.z);
        dir = Quaternion.Euler(0, 0, 0) * transform.forward;
        dir.y = 0; dir.Normalize();
    }

    void LateUpdate()
    {
        travelled += way * speed * Time.deltaTime;
        if (travelled > distance || travelled < 0)
        {
            way = -way;
            travelled = Mathf.Clamp(travelled, 0, distance);
            transform.RotateAround(hips.position, Vector3.up, 180);
        }
        var want = start + dir * travelled;
        transform.position += new Vector3(want.x - hips.position.x, 0, want.z - hips.position.z);
    }
}

using UnityEngine;

// The lighthouse beam going round.
public class Spin : MonoBehaviour
{
    public float degreesPerSecond = 24;
    void Update() => transform.Rotate(0, degreesPerSecond * Time.deltaTime, 0, Space.World);
}

using UnityEngine;

// Tells the sea where the lamps out on the water are, so it can streak their light.
public class SeaLamps : MonoBehaviour
{
    public Vector3[] lamps;

    void Start()
    {
        var all = new Vector4[4];
        for (int i = 0; i < 4 && i < lamps.Length; i++) all[i] = new Vector4(lamps[i].x, lamps[i].y, lamps[i].z, 1);
        Shader.SetGlobalVectorArray("_Lamps", all);
    }
}

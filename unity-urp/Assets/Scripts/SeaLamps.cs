using UnityEngine;

// Tells the sea where the lamps out on the water are, so it can streak their light, and where the
// canoes are, so that no water is drawn inside them.
public class SeaLamps : MonoBehaviour
{
    public Vector3[] lamps;
    public Transform[] hulls;     // each lies along its own z
    public float[] halfLengths;

    readonly Vector4[] at = new Vector4[5], way = new Vector4[5];

    void Start() => Lamps();
    void Update() => Hulls();

    // Also called for the still pictures taken when the game is built, where nothing is running.
    public void Show() { Lamps(); Hulls(); }

    void Lamps()
    {
        var all = new Vector4[4];
        for (int i = 0; i < 4 && i < lamps.Length; i++) all[i] = new Vector4(lamps[i].x, lamps[i].y, lamps[i].z, 1);
        Shader.SetGlobalVectorArray("_Lamps", all);
    }

    void Hulls()
    {
        for (int i = 0; i < 5; i++)
        {
            at[i] = way[i] = Vector4.zero;
            if (i >= hulls.Length || !hulls[i]) continue;
            var p = hulls[i].position; var f = hulls[i].forward;
            var flat = new Vector2(f.x, f.z).normalized;
            at[i] = new Vector4(p.x, p.z, p.y, halfLengths[i]);
            way[i] = new Vector4(flat.x, flat.y, 0, 0);
        }
        Shader.SetGlobalVectorArray("_Hulls", at);
        Shader.SetGlobalVectorArray("_HullWays", way);
    }
}

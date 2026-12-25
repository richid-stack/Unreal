using UnityEngine;
using UnityEngine.AI;

// Loads the walkable-floor map that was baked when the game was built.
[DefaultExecutionOrder(-100)]
public class NavData : MonoBehaviour
{
    public NavMeshData data;
    NavMeshDataInstance added;
    void OnEnable() { added = NavMesh.AddNavMeshData(data); }
    void OnDisable() { added.Remove(); }
}

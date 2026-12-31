using UnityEngine;

// Drops left where someone was dragged away.
public class Bloodstain : MonoBehaviour
{
    public Vector3 to;

    void Start() => Invoke(nameof(Spill), 0.2f);   // after the blood material is ready

    void Spill()
    {
        for (int i = 0; i <= 5; i++)
        {
            var at = Vector3.Lerp(transform.position, to, i / 5f) + new Vector3(Random.Range(-0.12f, 0.12f), 0, Random.Range(-0.12f, 0.12f));
            var drop = Gore.Pool(at, Vector3.up);
            drop.localScale = Vector3.one * (i == 0 ? 0.55f : Random.Range(0.08f, 0.2f));
        }
    }
}

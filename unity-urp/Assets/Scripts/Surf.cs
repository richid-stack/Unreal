using UnityEngine;

// The sound of the sea: swelling and falling noise, made here so nothing has to be downloaded.
public class Surf : MonoBehaviour
{
    void Start()
    {
        const int rate = 22050, seconds = 16;
        var data = new float[rate * seconds];
        var random = new System.Random(7);
        float low = 0, deep = 0;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)rate, white = (float)random.NextDouble() * 2 - 1;
            // Two waves to the loop, each rising slowly and breaking with a hiss.
            float swell = Mathf.Pow(0.5f - 0.5f * Mathf.Cos(t / seconds * Mathf.PI * 4), 3);
            low += (white - low) * (0.02f + 0.22f * swell);
            deep += (low - deep) * 0.01f;
            data[i] = Mathf.Clamp(low * (0.12f + 0.75f * swell) + deep * 1.2f, -1, 1);
        }
        var clip = AudioClip.Create("surf", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip; source.loop = true; source.volume = 0.8f;
        source.spatialBlend = 0.6f; source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 8; source.maxDistance = 70;
        source.Play();
    }
}

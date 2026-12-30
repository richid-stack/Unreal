using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Keeps the game responsive: if the phone struggles, draw a little softer; sharpen again when it can.
public partial class Player
{
    const float Softest = 0.7f;

    UniversalRenderPipelineAsset pipeline;
    float paceTime, worst, authoredScale = 1;
    int paceFrames, goodSeconds;

    public int Fps { get; private set; }
    public int Sharpness => pipeline ? Mathf.RoundToInt(pipeline.renderScale * 100) : 100;

    void PaceStart()
    {
        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline) authoredScale = pipeline.renderScale;
        if (Application.platform != RuntimePlatform.Android) return;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        // Modern phone screens are far denser than the eye needs here: draw about 900 lines.
        if (pipeline) pipeline.renderScale = authoredScale = Mathf.Min(1, 900f / Mathf.Min(Screen.width, Screen.height));
    }

    void PaceUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt > 0.5f) return;   // loading, or the tab was away
        paceTime += dt; paceFrames++;
        if (paceTime < 1) return;
        Fps = Mathf.RoundToInt(paceFrames / paceTime);
        paceTime = 0; paceFrames = 0;
        if (!pipeline || Time.timeSinceLevelLoad < 4) return;
        if (Fps < 40) { goodSeconds = 0; pipeline.renderScale = Mathf.Max(authoredScale * Softest, pipeline.renderScale - 0.1f); }
        else if (Fps > 52 && ++goodSeconds >= 3) { goodSeconds = 0; pipeline.renderScale = Mathf.Min(authoredScale, pipeline.renderScale + 0.05f); }
    }
}

using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class Shot
{
    // Pass 1: switch the project to HDRP (Linear colour, Vulkan).
    public static void Setup()
    {
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64, new[] { GraphicsDeviceType.Vulkan });
        var rp = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
        AssetDatabase.CreateAsset(rp, "Assets/HDRP.asset");
        GraphicsSettings.defaultRenderPipeline = rp;
        QualitySettings.renderPipeline = rp;
        AssetDatabase.SaveAssets();
        Debug.Log("SHOT setup done");
    }

    static Material Mat(Color c, float metal, float smooth)
    {
        var m = new Material(Shader.Find("HDRP/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        return m;
    }

    static void Prim(PrimitiveType t, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(t);
        g.transform.position = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
    }

    // Pass 2: build a small scene and render it to /out.
    public static void Render()
    {
        ShaderUtil.allowAsyncCompilation = false;
        Debug.Log("SHOT device: " + SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType
                  + " pipeline: " + (GraphicsSettings.currentRenderPipeline ? GraphicsSettings.currentRenderPipeline.name : "none"));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Prim(PrimitiveType.Plane, Vector3.zero, new Vector3(3, 1, 3), Mat(new Color(0.35f, 0.34f, 0.32f), 0f, 0.55f));
        Prim(PrimitiveType.Cube, new Vector3(0, 2, 6), new Vector3(14, 4, 0.5f), Mat(new Color(0.6f, 0.58f, 0.55f), 0f, 0.2f));
        Prim(PrimitiveType.Sphere, new Vector3(-2.2f, 1, 1), Vector3.one * 2, Mat(new Color(0.8f, 0.05f, 0.05f), 0f, 0.85f));
        Prim(PrimitiveType.Sphere, new Vector3(0.2f, 1, 2), Vector3.one * 2, Mat(new Color(1f, 0.77f, 0.34f), 1f, 0.9f));
        Prim(PrimitiveType.Sphere, new Vector3(2.6f, 1, 1), Vector3.one * 2, Mat(new Color(0.95f, 0.95f, 0.97f), 1f, 0.97f));
        Prim(PrimitiveType.Cylinder, new Vector3(4.8f, 1, 2.5f), new Vector3(1, 1, 1), Mat(new Color(0.05f, 0.2f, 0.7f), 0f, 0.7f));
        Prim(PrimitiveType.Cube, new Vector3(-4.6f, 0.75f, 2), Vector3.one * 1.5f, Mat(Color.white * 0.8f, 0f, 0.4f));

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.gameObject.AddComponent<HDAdditionalLightData>();
        sun.lightUnit = LightUnit.Lux;
        sun.intensity = 60000f;
        sun.color = new Color(1f, 0.93f, 0.82f);
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(38, -35, 0);

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        var env = profile.Add<VisualEnvironment>(true);
        env.skyType.value = (int)SkyType.PhysicallyBased;
        profile.Add<PhysicallyBasedSky>(true);
        var ex = profile.Add<Exposure>(true);
        ex.mode.value = ExposureMode.Fixed;
        ex.fixedExposure.value = 13.5f;
        profile.Add<ScreenSpaceAmbientOcclusion>(true).intensity.value = 1f;
        profile.Add<Tonemapping>(true).mode.value = TonemappingMode.ACES;
        var vol = new GameObject("Volume").AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.gameObject.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cam.transform.position = new Vector3(0, 3.2f, -8.5f);
        cam.transform.rotation = Quaternion.Euler(13, 0, 0);
        cam.fieldOfView = 50;
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt;

        // Several frames so sky lighting and temporal effects settle.
        for (int i = 0; i < 12; i++) { cam.Render(); Debug.Log("SHOT frame " + i); }

        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        File.WriteAllBytes("/out/unity_hdrp.png", tex.EncodeToPNG());
        Debug.Log("SHOT saved");
    }
}

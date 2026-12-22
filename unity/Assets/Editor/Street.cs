using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

public static class Street
{
    static Texture2D Tex(string path, bool normal = false, bool linear = false, bool readable = false)
    {
        if (!File.Exists(path)) return null;
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !(linear || normal);
            imp.isReadable = readable;
            imp.maxTextureSize = 2048;
            imp.anisoLevel = 8;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // HDRP mask map: R metallic, G occlusion, A smoothness.
    static Texture2D Mask(string name, Texture2D ao, Texture2D rough, Texture2D arm)
    {
        var src = arm ? arm : rough;
        if (!src) return null;
        int w = src.width, h = src.height;
        var outp = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                if (arm) { var c = arm.GetPixelBilinear(u, v); px[y * w + x] = new Color(c.b, c.r, 1, 1 - c.g); }
                else px[y * w + x] = new Color(0, ao ? ao.GetPixelBilinear(u, v).r : 1, 1, 1 - rough.GetPixelBilinear(u, v).r);
            }
        outp.SetPixels(px);
        var path = "Assets/PH/mask_" + name + ".png";
        File.WriteAllBytes(path, outp.EncodeToPNG());
        AssetDatabase.ImportAsset(path);
        return Tex(path, false, true);
    }

    static Material Lit(string name, Color color, float metal, float smooth, Texture2D diff = null, Texture2D nor = null, Texture2D mask = null)
    {
        var m = new Material(Shader.Find("HDRP/Lit")) { name = name };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        if (diff) m.SetTexture("_BaseColorMap", diff);
        if (nor) m.SetTexture("_NormalMap", nor);
        if (mask) m.SetTexture("_MaskMap", mask);
        HDMaterial.ValidateMaterial(m);
        AssetDatabase.CreateAsset(m, "Assets/PH/m_" + name + ".mat");
        return m;
    }

    static Material Surface(string role, Color tint)
    {
        var p = "Assets/PH/tex/" + role + "_";
        var mask = Mask(role, Tex(p + "ao.jpg", false, true, true), Tex(p + "rough.jpg", false, true, true), null);
        return Lit(role, tint, 0, 0.3f, Tex(p + "diff.jpg"), Tex(p + "nor.jpg", true), mask);
    }

    static int meshId;

    // Box with UVs in metres, so textures keep their real size on every face.
    static GameObject Box(Vector3 center, Vector3 size, Material mat, float tile = 2f)
    {
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        var h = size / 2;
        void Face(Vector3 n, Vector3 right, Vector3 up, float w, float hh)
        {
            var c = Vector3.Scale(n, h);
            var r = right * (w / 2); var u = up * (hh / 2);
            int i = v.Count;
            v.Add(c - r - u); v.Add(c - r + u); v.Add(c + r + u); v.Add(c + r - u);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, hh / tile)); uv.Add(new Vector2(w / tile, hh / tile)); uv.Add(new Vector2(w / tile, 0));
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        Face(Vector3.back, Vector3.right, Vector3.up, size.x, size.y);
        Face(Vector3.forward, Vector3.left, Vector3.up, size.x, size.y);
        Face(Vector3.left, Vector3.back, Vector3.up, size.z, size.y);
        Face(Vector3.right, Vector3.forward, Vector3.up, size.z, size.y);
        Face(Vector3.up, Vector3.right, Vector3.forward, size.x, size.z);
        Face(Vector3.down, Vector3.right, Vector3.back, size.x, size.z);
        var mesh = new Mesh { name = "box" + meshId };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        Unwrapping.GenerateSecondaryUVSet(mesh);
        AssetDatabase.CreateAsset(mesh, "Assets/PH/box" + (meshId++) + ".asset");
        var g = new GameObject("box");
        g.transform.position = center;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
        return g;
    }

    // A building whose street face looks along `face`; windows, frames, sills and a ledge are real geometry.
    static void Building(Vector3 origin, Vector3 along, Vector3 face, float width, float height, Material wall, Material glass, Material frame, Material trim)
    {
        Vector3 S(float w, float h, float d) => new Vector3(Mathf.Abs(along.x) * w + Mathf.Abs(face.x) * d, h, Mathf.Abs(along.z) * w + Mathf.Abs(face.z) * d);
        Vector3 P(float a, float y, float out_) => origin + along * a + Vector3.up * y + face * out_;
        Box(P(width / 2, height / 2, -2f), S(width, height, 4f), wall);
        Box(P(width / 2, height + 0.15f, 0.05f), S(width + 0.3f, 0.3f, 0.4f), trim);
        Box(P(width / 2, 3.35f, 0.1f), S(width, 0.22f, 0.25f), trim);
        for (float a = 1.3f; a < width - 0.8f; a += 2.2f)
        {
            for (float y = 4.9f; y < height - 1f; y += 2.7f)
            {
                Box(P(a, y, 0.01f), S(1.15f, 1.65f, 0.06f), frame);
                Box(P(a, y, 0.05f), S(0.98f, 1.48f, 0.04f), glass);
                Box(P(a, y, 0.08f), S(0.05f, 1.48f, 0.04f), frame);
                Box(P(a, y - 0.92f, 0.1f), S(1.35f, 0.12f, 0.24f), trim);
            }
            Box(P(a, 1.55f, 0.02f), S(1.7f, 2.5f, 0.08f), frame);
            Box(P(a, 1.62f, 0.07f), S(1.5f, 2.2f, 0.04f), glass);
        }
    }

    static void Props(string role, Vector3 pos, float yaw)
    {
        var dir = "Assets/PH/models/" + role;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/" + role + ".fbx");
        if (!prefab) { Debug.Log("SHOT missing model " + role); return; }
        var g = UnityEngine.Object.Instantiate(prefab);
        g.transform.rotation = Quaternion.Euler(0, yaw, 0) * prefab.transform.rotation;
        var files = Directory.Exists(dir + "/textures") ? Directory.GetFiles(dir + "/textures").Where(f => !f.EndsWith(".meta")).ToArray() : new string[0];
        foreach (var r in g.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var key = mats[i] ? mats[i].name.ToLower() : "";
                string Find(string kind) =>
                    files.FirstOrDefault(f => key.Length > 0 && Path.GetFileName(f).ToLower().StartsWith(key + "_" + kind))
                    ?? files.FirstOrDefault(f => Path.GetFileName(f).ToLower().Contains("_" + kind));
                var d = Find("diff"); var n = Find("nor_gl"); var arm = Find("arm"); var ro = Find("rough");
                var tag = role + "_" + i + "_" + key.Replace("/", "_");
                var path = "Assets/PH/m_" + tag + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                    m = Lit(tag, Color.white, 0, 0.4f, d != null ? Tex(d) : null, n != null ? Tex(n, true) : null,
                            Mask(tag, null, ro != null ? Tex(ro, false, true, true) : null, arm != null ? Tex(arm, false, true, true) : null));
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        var rs = g.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        g.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
        Debug.Log("SHOT model " + role + " size " + b.size);
    }

    static void Snap(Camera cam, string name)
    {
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt;
        for (int i = 0; i < 10; i++) cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        File.WriteAllBytes("/out/" + name + ".png", tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Debug.Log("SHOT saved " + name);
    }

    public static void Render()
    {
        ShaderUtil.allowAsyncCompilation = false;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AssetDatabase.Refresh();

        var road = Surface("road", new Color(0.75f, 0.75f, 0.75f));
        var walk = Surface("sidewalk", Color.white);
        var brick = Surface("brick", Color.white);
        var plaster = Surface("plaster", new Color(0.92f, 0.85f, 0.72f));
        var glass = Lit("glass", new Color(0.02f, 0.03f, 0.04f), 0.6f, 0.96f);
        var frame = Lit("frame", new Color(0.07f, 0.09f, 0.08f), 0.1f, 0.45f);
        var trim = Lit("trim", new Color(0.55f, 0.53f, 0.48f), 0, 0.25f);
        var paint = Lit("paint", new Color(0.75f, 0.74f, 0.68f), 0, 0.35f);
        var yellow = Lit("yellow", new Color(0.8f, 0.55f, 0.05f), 0, 0.35f);

        // Ground: roads, two sidewalks meeting at the corner, markings.
        Box(new Vector3(0, -0.5f, 10), new Vector3(80, 1, 80), road, 4f);
        Box(new Vector3(-10.5f, 0.075f, 14), new Vector3(13, 0.15f, 36), walk);
        Box(new Vector3(8f, 0.075f, 20.5f), new Vector3(24, 0.15f, 23), walk);
        for (float z = -8; z < 40; z += 4) Box(new Vector3(0, 0.003f, z), new Vector3(0.15f, 0.006f, 2.2f), yellow);
        for (float x = -3.4f; x <= 3.4f; x += 1.1f) Box(new Vector3(x, 0.003f, 6.5f), new Vector3(0.55f, 0.006f, 3f), paint);

        Building(new Vector3(-9, 0.15f, 2), Vector3.forward, Vector3.right, 14, 11.5f, brick, glass, frame, trim);
        Building(new Vector3(-9, 0.15f, 17), Vector3.forward, Vector3.right, 14, 9f, plaster, glass, frame, trim);
        Building(new Vector3(5, 0.15f, 13), Vector3.right, Vector3.back, 13, 10f, plaster, glass, frame, trim);
        Building(new Vector3(19, 0.15f, 13), Vector3.right, Vector3.back, 10, 13f, brick, glass, frame, trim);
        Building(new Vector3(-9, 0.15f, 42), Vector3.right, Vector3.back, 26, 14f, brick, glass, frame, trim);

        Props("lamp", new Vector3(-4.7f, 0.15f, 4), 90);
        Props("lamp", new Vector3(-4.7f, 0.15f, 18), 90);
        Props("lamp", new Vector3(6, 0.15f, 9.8f), 180);
        Props("hydrant", new Vector3(-4.8f, 0.15f, 1.5f), 0);
        Props("bench", new Vector3(-7.8f, 0.15f, 7), 90);
        Props("trash", new Vector3(-7.8f, 0.15f, 9.2f), 0);
        Props("barrel", new Vector3(6.2f, 0.15f, 12.2f), 20);
        Props("barrel", new Vector3(7.0f, 0.15f, 12.4f), 70);
        Props("crate", new Vector3(8.2f, 0.15f, 12.2f), 15);
        Props("bollard", new Vector3(4.6f, 0.15f, 9.5f), 0);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.gameObject.AddComponent<HDAdditionalLightData>();
        sun.lightUnit = LightUnit.Lux;
        sun.intensity = 45000f;
        sun.color = new Color(1f, 0.87f, 0.68f);
        sun.shadows = LightShadows.Soft;
        sun.lightmapBakeType = LightmapBakeType.Mixed;
        sun.transform.rotation = Quaternion.Euler(32, -48, 0);

        const string hdri = "Assets/PH/sky/sky.hdr";
        var imp = (TextureImporter)AssetImporter.GetAtPath(hdri);
        imp.textureShape = TextureImporterShape.TextureCube; imp.maxTextureSize = 2048; imp.SaveAndReimport();

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, "Assets/PH/volume.asset");
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        var env = Add<VisualEnvironment>(); env.skyType.Override((int)SkyType.HDRI);
        var sky = Add<HDRISky>();
        sky.hdriSky.Override(AssetDatabase.LoadAssetAtPath<Cubemap>(hdri));
        sky.skyIntensityMode.Override(SkyIntensityMode.Lux);
        sky.desiredLuxValue.Override(18000f);
        var ex = Add<Exposure>(); ex.mode.Override(ExposureMode.Fixed); ex.fixedExposure.Override(13f);
        Add<ScreenSpaceAmbientOcclusion>().intensity.Override(1.2f);
        Add<ScreenSpaceReflection>().enabled.Override(true);
        Add<ContactShadows>().enable.Override(true);
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        Add<Bloom>().intensity.Override(0.12f);
        var fog = Add<Fog>(); fog.enabled.Override(true); fog.meanFreePath.Override(250f);
        AssetDatabase.SaveAssets();
        var vol = new GameObject("Volume").AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.gameObject.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cam.transform.position = new Vector3(2.2f, 2.3f, -6.5f);
        cam.transform.rotation = Quaternion.Euler(-3, -17, 0);
        cam.fieldOfView = 55;

        Snap(cam, "street");   // saved first, so there is an image even if baking fails

        try
        {
            var sls = new GameObject("BakeSky").AddComponent<StaticLightingSky>();
            var so = new SerializedObject(sls);
            var p1 = so.FindProperty("m_Profile"); var p2 = so.FindProperty("m_StaticLightingSkyUniqueID");
            if (p1 != null && p2 != null) { p1.objectReferenceValue = profile; p2.intValue = (int)SkyType.HDRI; so.ApplyModifiedProperties(); }
            else Debug.Log("SHOT static sky fields not found");
            var ls = new LightingSettings
            {
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                bakedGI = true, realtimeGI = false,
                mixedBakeMode = MixedLightingMode.IndirectOnly,
                lightmapResolution = 8, lightmapMaxSize = 1024,
                directSampleCount = 16, indirectSampleCount = 128, environmentSampleCount = 128, maxBounces = 3
            };
            EditorSceneManager.SaveScene(scene, "Assets/PH/street.unity");
            Lightmapping.lightingSettings = ls;
            var t0 = DateTime.Now;
            bool ok = Lightmapping.Bake();
            Debug.Log("SHOT bake ok=" + ok + " maps=" + LightmapSettings.lightmaps.Length + " seconds=" + (DateTime.Now - t0).TotalSeconds);
            if (ok) Snap(cam, "street_baked");
        }
        catch (Exception e) { Debug.Log("SHOT bake failed: " + e.Message); }
    }
}

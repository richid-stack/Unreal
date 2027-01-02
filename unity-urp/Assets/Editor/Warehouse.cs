using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The abandoned warehouse at night: pools of lamp light, moonlight through the holed roof, a wet floor.
public static partial class UrpStreet
{
    static void Unwrap(string path)   // baked light needs a second, non-overlapping layout on every model
    {
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp != null && !imp.generateSecondaryUV) { imp.generateSecondaryUV = true; imp.SaveAndReimport(); }
    }

    // A soft irregular patch (a puddle or a stain): colour with a noisy, fading edge.
    static Material Patch(string name, Color c, float smooth, int seed, float cover)
    {
        const int n = 256;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (n - 1f) * 2 - 1, v = y / (n - 1f) * 2 - 1;
                float noise = Mathf.PerlinNoise(x * 0.025f + seed * 7, y * 0.025f) * 0.7f + Mathf.PerlinNoise(x * 0.09f, y * 0.09f + seed) * 0.3f;
                float edge = 1 - Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01((edge * 1.6f + noise - 1.1f + cover) * 4) * Mathf.Clamp01(edge * 6);
                t.SetPixel(x, y, new Color(c.r, c.g, c.b, a * c.a));
            }
        t.Apply(); t.wrapMode = TextureWrapMode.Clamp;
        AssetDatabase.CreateAsset(t, "Assets/PH/t_" + name + ".asset");
        var m = Lit(name, Color.white, 0, smooth, t);
        m.SetFloat("_Surface", 1); m.SetFloat("_SrcBlend", 5); m.SetFloat("_DstBlend", 10); m.SetFloat("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
        return m;
    }

    static void Decal(Material m, float x, float z, float w, float d, float yaw, float y)
    {
        var mesh = new Mesh
        {
            vertices = new[] { new Vector3(-w / 2, 0, -d / 2), new Vector3(-w / 2, 0, d / 2), new Vector3(w / 2, 0, d / 2), new Vector3(w / 2, 0, -d / 2) },
            uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
        var g = Shape("patch", Keep(mesh), m, new Vector3(x, y, z));
        g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // A slatted wooden pallet.
    static void Pallet(Vector3 at, float yaw, Material wood)
    {
        var root = new GameObject("pallet").transform;
        void Plank(Vector3 p, Vector3 s) { var b = Box(Vector3.zero, s, wood, 1); b.transform.SetParent(root, false); b.transform.localPosition = p; }
        for (int i = 0; i < 6; i++) Plank(new Vector3(-0.525f + i * 0.21f, 0.132f, 0), new Vector3(0.14f, 0.022f, 0.8f));
        foreach (var z in new[] { -0.36f, 0, 0.36f })
        {
            Plank(new Vector3(0, 0.011f, z), new Vector3(1.2f, 0.022f, 0.09f));
            foreach (var x in new[] { -0.55f, 0, 0.55f }) Plank(new Vector3(x, 0.072f, z), new Vector3(0.1f, 0.098f, 0.09f));
        }
        root.position = at; root.rotation = Quaternion.Euler(0, yaw, 0);
    }

    static Material beam;

    // A metal shade on its cord, the bulb in it, the light it throws and the dust that light shows up.
    static void Hanging(float x, float y, float z, Color c, float power, Material dark, Material bulb)
    {
        var cord = Box(new Vector3(x, y + 0.75f, z), new Vector3(0.015f, 1.4f, 0.015f), dark);
        UnityEngine.Object.DestroyImmediate(cord.GetComponent<Collider>());
        Shape("shade", Tube(0.34f, 0.08f, 0.24f), dark, new Vector3(x, y - 0.06f, z));
        var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        b.transform.position = new Vector3(x, y, z); b.transform.localScale = Vector3.one * 0.14f;
        b.GetComponent<Renderer>().sharedMaterial = bulb; UnityEngine.Object.DestroyImmediate(b.GetComponent<Collider>());
        var l = Lamp(new Vector3(x, y - 0.12f, z), c, power, 11, true, true);
        l.spotAngle = 132; l.innerSpotAngle = 30; l.range = 14;
        var cone = Shape("light shaft", Tube(2.6f, 0.22f, y - 0.1f, 32), beam, new Vector3(x, 0.05f, z));
        cone.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    public static void RenderWarehouse()
    {
        ShaderUtil.allowAsyncCompilation = false;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AssetDatabase.Refresh();
        foreach (var path in Directory.GetFiles("Assets/Private", "*.obj")) Unwrap(path);
        foreach (var path in Directory.GetFiles("Assets/PH/models", "*.fbx", SearchOption.AllDirectories)) Unwrap(path);

        var concrete = Surface("whfloor", new Color(0.82f, 0.8f, 0.78f));
        var wood = Surface("whwood", new Color(0.7f, 0.62f, 0.52f));
        var earth = Surface("dirt", new Color(0.35f, 0.3f, 0.27f));
        var dark = Lit("whdark", new Color(0.04f, 0.045f, 0.05f), 0.8f, 0.45f);
        var bulb = Glow("whbulb", new Color(1f, 0.78f, 0.5f), 6f);

        // The shaft of dust under a lamp: bright at the shade, gone at the floor.
        var fade = new Texture2D(4, 64, TextureFormat.RGBA32, false);
        for (int y = 0; y < 64; y++) for (int x = 0; x < 4; x++) fade.SetPixel(x, y, new Color(1, 0.8f, 0.55f, 0.13f * Mathf.Pow(y / 63f, 2)));
        fade.Apply(); fade.wrapMode = TextureWrapMode.Clamp;
        AssetDatabase.CreateAsset(fade, "Assets/PH/t_shaft.asset");
        beam = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        beam.SetTexture("_BaseMap", fade); beam.SetTextureScale("_BaseMap", new Vector2(1, 2f / 5));
        beam.SetFloat("_Surface", 1); beam.SetFloat("_SrcBlend", 5); beam.SetFloat("_DstBlend", 1); beam.SetFloat("_ZWrite", 0);
        beam.SetFloat("_Cull", 2); beam.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); beam.renderQueue = 3100;
        AssetDatabase.CreateAsset(beam, "Assets/PH/m_shaft.mat");

        // The building itself. Its floor is flat grey, so a cracked concrete floor goes just over it.
        var house = Model("warehouse", 35.7f, true);
        house.position = new Vector3(0, -0.38f, 0);
        foreach (var r in house.GetComponentsInChildren<Renderer>())
        {
            foreach (var m in r.sharedMaterials) { m.SetFloat("_Metallic", 0.1f); m.SetFloat("_Smoothness", 0.3f); }
            if (r.GetComponent<MeshFilter>()) r.gameObject.AddComponent<MeshCollider>();
        }
        Slab(-15.2f, 14f, 3.65f, 17.65f, 0.02f, 0.1f, concrete, 2.4f);
        Slab(-15.2f, -0.1f, -15.35f, 3.65f, 0.02f, 0.1f, concrete, 2.4f);
        Slab(-45, 45, -45, 45, -0.12f, 0.2f, earth, 4f);

        // Water lying where the roof leaks, oil and grime where work was done.
        var rnd2 = new System.Random(11);
        float Q(float a, float b) => a + (float)rnd2.NextDouble() * (b - a);
        var water = new[] { 1, 2, 3 }.Select(i => Patch("puddle" + i, new Color(0.05f, 0.06f, 0.07f, 0.62f), 1f, i, 0)).ToArray();
        var stain = new[] { 4, 5, 6 }.Select(i => Patch("stain" + i, new Color(0.09f, 0.065f, 0.045f, 0.4f), 0.35f, i, -0.12f)).ToArray();
        (float x, float z, float s)[] wet = { (-8, -7, 4.5f), (-5.5f, -1, 3), (-10, 5, 5), (-2, 9, 4), (5, 12, 5.5f), (10, 7, 3), (-7, -12, 2.5f) };
        for (int i = 0; i < wet.Length; i++) Decal(water[i % 3], wet[i].x, wet[i].z, wet[i].s, wet[i].s * Q(0.5f, 0.9f), Q(0, 360), 0.031f);
        for (int i = 0; i < 24; i++)
        {
            bool narrow = i % 2 == 0;
            Decal(stain[i % 3], narrow ? Q(-14.5f, -1) : Q(-14, 13), narrow ? Q(-14.5f, 3) : Q(4, 17), Q(0.5f, 2.2f), Q(0.5f, 2.2f), Q(0, 360), 0.022f + i * 0.0001f);
        }

        // Cargo: things to hide behind.
        void Put(string name, float size, float x, float y, float z, float yaw)
        {
            var t = Model(name, size, true);
            t.position = new Vector3(x, y, z); t.rotation = Quaternion.Euler(0, yaw, 0);
        }
        Put("container", 6f, 8.5f, 0.02f, 14.5f, 96);
        Put("container2", 6f, -12.6f, 0.02f, -2.5f, 3);
        Put("crates", 2.2f, -3f, 0.02f, -6f, 25);
        Put("crates", 2.2f, 2.5f, 0.02f, 8.5f, 110);
        Put("generator", 1.9f, -13.2f, 0.02f, 6.5f, 80);
        Put("dumpster", 2f, 12.3f, 0.02f, 5.2f, 185);

        (float x, float z, float yaw)[] stacks = { (-2, -11, 10), (-9.5f, -4.5f, 85), (-4.5f, 5.5f, 40), (6.5f, 7.5f, 5), (-12, -12.5f, 70) };
        foreach (var s in stacks)
        {
            int high = 1 + rnd2.Next(4);
            for (int i = 0; i < high; i++) Pallet(new Vector3(s.x + Q(-0.06f, 0.06f), 0.02f + i * 0.145f, s.z + Q(-0.06f, 0.06f)), s.yaw + Q(-7, 7), wood);
            Props("cardboard", new Vector3(s.x, 0.02f + high * 0.145f, s.z), Q(0, 360));
        }
        (float x, float z)[] drums = { (-1.4f, -3.2f), (-2.2f, -3f), (-1.8f, -2.3f), (-13.8f, 2.4f), (-13.1f, 2.9f), (12.6f, 16.4f), (11.8f, 16.6f), (-6.2f, -14.2f), (3.6f, 15.8f) };
        foreach (var d in drums) Props(rnd2.Next(2) == 0 ? "drum" : "drum2", new Vector3(d.x, 0.02f, d.z), Q(0, 360));
        (float x, float z, float yaw)[] shelves = { (-14.5f, -8, 90), (-14.5f, -6, 90), (-14.5f, 12, 90), (1, 17, 180), (-1, -9, -90), (-1, -7, -90) };
        foreach (var s in shelves)
        {
            var g = Props("rack", new Vector3(s.x, 0.02f, s.z), s.yaw);
            if (g) Props("cardboard", new Vector3(s.x, 0.5f, s.z), s.yaw + Q(-20, 20));
        }
        (float x, float z)[] crate = { (-7.4f, 2.2f), (-6.6f, 2.6f), (9.5f, 10.5f), (-11, 14.5f), (0.5f, 12.8f) };
        foreach (var c in crate) Props("woodcrate", new Vector3(c.x, 0.02f, c.z), Q(0, 360));
        foreach (var (name, x, z) in new[] { ("toolchest", -13.9f, 9.2f), ("jerrycan", -2.6f, -2f), ("jerrycan", 7.6f, 11.8f),
            ("stool", -5f, -7.5f), ("table", -5.8f, -8f), ("ladder", -14.6f, 0.5f), ("extinguisher", -0.6f, 2.8f) })
            Props(name, new Vector3(x, 0.02f, z), Q(0, 360));

        // Rubbish underfoot: bits of board and grit.
        for (int i = 0; i < 260; i++)
        {
            bool narrow = i % 2 == 0;
            var at = new Vector3(narrow ? Q(-14.8f, -0.5f) : Q(-14, 13.5f), 0.028f, narrow ? Q(-15, 3) : Q(4, 17.2f));
            var bit = Box(at, new Vector3(Q(0.02f, 0.22f), Q(0.004f, 0.018f), Q(0.01f, 0.07f)), i % 3 == 0 ? wood : earth, 0.5f);
            bit.transform.rotation = Quaternion.Euler(Q(-4, 4), Q(0, 360), Q(-4, 4));
            UnityEngine.Object.DestroyImmediate(bit.GetComponent<Collider>());
        }

        // Lamps that still work, with dark between them to move in.
        var sodium = new Color(1f, 0.66f, 0.34f);
        var tube = new Color(0.72f, 0.86f, 1f);
        // Each in the middle of a bay, well clear of the steel columns, or the paint on them burns white.
        Hanging(-7.6f, 4.1f, -6.7f, sodium, 26, dark, bulb);
        Hanging(-7.6f, 4.1f, 0, sodium, 20, dark, bulb);
        Hanging(-7.4f, 4.1f, 6.6f, tube, 17, dark, bulb);
        Hanging(2.6f, 4.1f, 13, sodium, 24, dark, bulb);
        Hanging(11.7f, 4.1f, 11, tube, 14, dark, bulb);
        // Small fittings on the walls, so the walls can be read.
        foreach (var (at, c) in new[] { (new Vector3(-14.5f, 2.9f, -6), tube), (new Vector3(-14.5f, 2.9f, 8), sodium), (new Vector3(7, 2.9f, 17), tube), (new Vector3(-1, 2.9f, -12), sodium), (new Vector3(13.4f, 2.9f, 6.2f), sodium) })
        {
            var lens = Box(at, new Vector3(0.1f, 0.16f, 0.3f), bulb);
            UnityEngine.Object.DestroyImmediate(lens.GetComponent<Collider>());
            var inward = (new Vector3(-6, at.y, 6) - at).normalized;
            Lamp(at + inward * 0.5f, c, 5, 8);
        }
        Lamp(new Vector3(-10.5f, 5f, 13), new Color(1f, 0.72f, 0.42f), 9, 7);   // the office up the stairs
        Lamp(new Vector3(-3, 3f, -13.8f), new Color(1f, 0.25f, 0.12f), 4, 6);   // an exit lamp

        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional; moon.color = new Color(0.52f, 0.66f, 1f); moon.intensity = 1.8f;
        moon.shadows = LightShadows.Soft; moon.lightmapBakeType = LightmapBakeType.Mixed;
        moon.transform.rotation = Quaternion.Euler(58, 40, 0);

        const string hdri = "Assets/PH/sky/night.hdr";
        var imp = (TextureImporter)AssetImporter.GetAtPath(hdri);
        imp.textureShape = TextureImporterShape.TextureCube; imp.maxTextureSize = 1024; imp.SaveAndReimport();
        var sky = new Material(Shader.Find("Skybox/Cubemap"));
        sky.SetTexture("_Tex", AssetDatabase.LoadAssetAtPath<Cubemap>(hdri));
        sky.SetFloat("_Exposure", 0.5f);
        AssetDatabase.CreateAsset(sky, "Assets/PH/whsky.mat");
        RenderSettings.skybox = sky; RenderSettings.sun = moon;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.22f, 0.28f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.17f, 0.2f, 0.27f);
        RenderSettings.ambientGroundColor = new Color(0.11f, 0.105f, 0.1f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.018f; RenderSettings.fogColor = new Color(0.025f, 0.04f, 0.065f);

        void Probe(Vector3 at, Vector3 size)
        {
            var p = new GameObject("Probe").AddComponent<ReflectionProbe>();
            p.transform.position = at; p.size = size; p.boxProjection = true; p.resolution = 256;
        }
        Probe(new Vector3(-7.6f, 2.2f, -6), new Vector3(15.2f, 7, 19.4f));
        Probe(new Vector3(-0.6f, 2.2f, 10.6f), new Vector3(29.4f, 7, 14.2f));

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, "Assets/PH/whvolume.asset");
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>(); bloom.intensity.Override(0.9f); bloom.threshold.Override(1.05f); bloom.scatter.Override(0.7f);
        var grade = Add<ColorAdjustments>(); grade.postExposure.Override(0.55f); grade.contrast.Override(10f); grade.saturation.Override(-30f);
        var split = Add<SplitToning>(); split.shadows.Override(new Color(0.44f, 0.5f, 0.57f)); split.highlights.Override(new Color(0.56f, 0.51f, 0.45f));
        var grain = Add<FilmGrain>(); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.25f);
        Add<Vignette>().intensity.Override(0.34f);
        AssetDatabase.SaveAssets();
        var vol = new GameObject("Volume").AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        cam.allowHDR = true;

        // Everything here stands still, so all of it takes baked light; the shafts and patches only receive the live kind.
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (r.sharedMaterial && r.sharedMaterial.renderQueue >= 3000) continue;
            var s = r.bounds.size;
            bool big = Mathf.Max(s.x, s.y, s.z) > 0.3f;
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, big ? StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic : StaticEditorFlags.ReflectionProbeStatic);
        }
        var probes = new System.Collections.Generic.List<Vector3>();
        Physics.SyncTransforms();
        for (float x = -14.5f; x <= 13.5f; x += 2f)
            for (float z = -14.5f; z <= 17f; z += 2f)
                foreach (var y in new[] { 0.4f, 1.6f, 3f })
                    if ((z > 3.65f || x < -0.1f) && !Physics.CheckSphere(new Vector3(x, y, z), 0.08f)) probes.Add(new Vector3(x, y, z));
        new GameObject("light probes").AddComponent<LightProbeGroup>().probePositions = probes.ToArray();

        // The walls have open gates: nobody walks out into the night.
        Barrier(new Vector3(-15.4f, 2, 1.2f), new Vector3(0.4f, 4, 33.4f));
        Barrier(new Vector3(-7.6f, 2, -15.55f), new Vector3(15.6f, 4, 0.4f));
        Barrier(new Vector3(0.1f, 2, -5.9f), new Vector3(0.4f, 4, 19));
        Barrier(new Vector3(7.1f, 2, 3.5f), new Vector3(14.2f, 4, 0.4f));
        Barrier(new Vector3(14.2f, 2, 10.7f), new Vector3(0.4f, 4, 14.4f));
        Barrier(new Vector3(-0.6f, 2, 17.85f), new Vector3(29.6f, 4, 0.4f));

        // The gang's book lies on a table by the far wall.
        Props("table", new Vector3(1.5f, 0.02f, 15.4f), 0);
        Physics.SyncTransforms();
        float top = Physics.Raycast(new Vector3(1.5f, 2, 15.4f), Vector3.down, out var under, 3) ? under.point.y : 0.8f;
        var cover = Lit("ledger", new Color(0.28f, 0.03f, 0.02f), 0, 0.35f);
        var book = Box(new Vector3(1.5f, top + 0.025f, 15.4f), new Vector3(0.24f, 0.05f, 0.32f), cover);
        var clue = book.AddComponent<Clue>();
        clue.title = "THE GANG'S BOOK";
        clue.text = "Names, sums, dates.\nThe last page: 'AUDITOR. Move him to the shore. Canoe ADOM. Before light.'";

        // Where the five of them are when he comes in: two walking, three passing the night.
        var spots = new (string who, string doing, float yaw, Vector3[] route)[]
        {
            ("Male_Adult_02", "gestic_talk_relaxed_01", 70, new[] { new Vector3(-6.6f, 0.03f, -0.6f) }),
            ("Male_Adult_05", "drink_idle", 250, new[] { new Vector3(-5.4f, 0.03f, -0.2f) }),
            ("Male_Adult_07", "cell_phone_talk_01", 200, new[] { new Vector3(3.2f, 0.03f, 12.5f) }),
            ("Male_Adult_10", "idle_look_around_01", 90, new[] { new Vector3(-8, 0.03f, 8), new Vector3(-2, 0.03f, 13), new Vector3(8, 0.03f, 11), new Vector3(-2, 0.03f, 7) }),
            ("Male_Adult_14", "idle_waiting_01", 180, new[] { new Vector3(-7, 0.03f, -7.5f), new Vector3(-2.5f, 0.03f, -8.5f), new Vector3(-2, 0.03f, 1), new Vector3(-9, 0.03f, 4) }),
        };
        var round = spots[3].route.Concat(spots[4].route).ToArray();
        var nav = BakeFloor(round, "whfloor_nav");

        EditorSceneManager.SaveScene(scene, "Assets/PH/warehouse.unity");
        bool draft = EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL;   // the browser copy is only for play testing
        Lightmapping.lightingSettings = new LightingSettings
        {
            lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
            bakedGI = true, realtimeGI = false,
            mixedBakeMode = MixedLightingMode.IndirectOnly,
            lightmapResolution = draft ? 5 : 16, lightmapMaxSize = draft ? 1024 : 2048, ao = true, aoMaxDistance = 1.2f,
            directSampleCount = draft ? 12 : 32, indirectSampleCount = draft ? 64 : 192, environmentSampleCount = 64, maxBounces = 3
        };
        Debug.Log("SHOT bake ok=" + Lightmapping.Bake() + " maps=" + LightmapSettings.lightmaps.Length);

        // The people go in after the light is baked: they move, so they take theirs from the probes.
        new GameObject("Floor map").AddComponent<NavData>().data = nav;
        var clips = PlayerClips();
        Humanoid(Hero_);
        var start = new Vector3(-12.3f, 0.05f, -13);
        var hero = AddPlayer(cam, clips, start);
        hero.transform.rotation = Quaternion.Euler(0, 25, 0);
        var player = hero.GetComponent<Player>();
        player.warehouse = true;
        player.getaway = new Vector3(-12.6f, 0, -14);
        var moves = Equip(player, clips);
        Wardrobe(hero);
        var posed = new System.Collections.Generic.List<(GameObject who, AnimationClip clip)> { (hero, clips[0]) };
        foreach (var s in spots)
        {
            var model = "Assets/PH/people/" + s.who + "/" + s.who + ".fbx";
            Humanoid(model);
            var mine = moves.ToArray();
            mine[0] = Idle("m_" + s.doing) ?? moves[0];
            var man = AddGuard(hero, model, s.route, mine, false);
            man.transform.rotation = Quaternion.Euler(0, s.yaw, 0);
            posed.Add((man, mine[0]));
        }
        EditorSceneManager.SaveScene(scene, "Assets/PH/warehouse.unity");
        if (draft) { Publish(scene, "Assets/PH/warehouse.unity", "Warehouse"); return; }

        // Still pictures: stand everyone mid-move.
        AnimationMode.StartAnimationMode();
        var graphs = new System.Collections.Generic.List<UnityEngine.Playables.PlayableGraph>();
        foreach (var (who, clip) in posed)
        {
            var graph = UnityEngine.Playables.PlayableGraph.Create();
            var play = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
            UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "o", who.GetComponent<Animator>()).SetSourcePlayable(play);
            AnimationMode.BeginSampling();
            AnimationMode.SamplePlayableGraph(graph, 0, clip.length * 0.35f);
            AnimationMode.EndSampling();
            graphs.Add(graph);
        }
        void Shot(string name, Vector3 from, Vector3 look, float fov)
        {
            cam.transform.position = from; cam.transform.LookAt(look); cam.fieldOfView = fov;
            Snap(cam, name, 4);
        }
        Shot("wh_start", new Vector3(-13.2f, 1.9f, -15), new Vector3(-9, 1.2f, -5), 58);
        Shot("wh_gang", new Vector3(-9.5f, 1.6f, -3.5f), new Vector3(-5.5f, 1.1f, 0), 50);
        Shot("wh_hall", new Vector3(12.5f, 2.2f, 5), new Vector3(-6, 1.4f, 13), 65);
        Shot("wh_high", new Vector3(-1.2f, 4.4f, -14), new Vector3(-9, 0.5f, 4), 65);
        AnimationMode.StopAnimationMode();
        foreach (var g in graphs) g.Destroy();
    }

    // One of the Rocketbox "doing something" clips, made to loop.
    static AnimationClip Idle(string name)
    {
        var path = "Assets/PH/people/anim/" + name + ".fbx";
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi == null) { Debug.Log("SHOT missing idle " + name); return null; }
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        var takes = mi.defaultClipAnimations;
        foreach (var t in takes) { t.loopTime = true; t.lockRootRotation = t.lockRootHeightY = t.lockRootPositionXZ = true; t.keepOriginalOrientation = t.keepOriginalPositionY = true; }
        mi.clipAnimations = takes;
        mi.SaveAndReimport();
        var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__"));
        Debug.Log("SHOT idle " + name + " " + (clip ? clip.humanMotion + " " + clip.length : "none"));
        return clip;
    }
}

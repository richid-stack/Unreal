using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Step 2: our own night villa with a pool, warm windows and moonlight.
public static partial class UrpStreet
{
    static readonly Color Warm = new Color(1f, 0.8f, 0.58f);
    static readonly Color Pool = new Color(0.25f, 0.85f, 1f);

    // A surface that simply shines (bright enough to bloom); the real light comes from the Light beside it.
    static Material Glow(string name, Color c, float power)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
        m.SetColor("_BaseColor", new Color(c.r * power, c.g * power, c.b * power, 1));
        AssetDatabase.CreateAsset(m, "Assets/PH/m_" + name + ".mat");
        return m;
    }

    static Material Glass(string name, Color c)
    {
        var m = Lit(name, c, 0f, 0.95f);
        m.SetFloat("_Surface", 1);
        m.SetFloat("_Blend", 1);   // premultiplied, so reflections stay bright on clear glass
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = 3000;
        return m;
    }

    // A grid of light samples, so people and loose objects are lit by the painted lamps too.
    static void LightProbes_()
    {
        Physics.SyncTransforms();
        var at = new System.Collections.Generic.List<Vector3>();
        for (float x = -24; x <= 24; x += 1.7f)
            for (float z = -31; z <= 19; z += 1.7f)
                foreach (var y in new[] { -1.4f, -0.4f, 0.3f, 1.5f, 2.7f })
                {
                    var p = new Vector3(x, y, z);
                    bool inPool = x > -10 && x < -2 && z > -6 && z < 6;
                    if (y < 0 && !inPool) continue;
                    if (!Physics.CheckSphere(p, 0.08f, ~(1 << 2))) at.Add(p);   // a sample inside a wall would be black
                }
        new GameObject("light probes").AddComponent<LightProbeGroup>().probePositions = at.ToArray();
        Debug.Log("SHOT light probes " + at.Count);
    }

    static Light Lamp(Vector3 at, Color c, float power, float range, bool spotDown = false, bool shadows = false)
    {
        var l = new GameObject("lamp light").AddComponent<Light>();
        l.transform.position = at;
        l.type = spotDown ? LightType.Spot : LightType.Point;
        if (spotDown) { l.transform.rotation = Quaternion.Euler(90, 0, 0); l.spotAngle = 110; l.innerSpotAngle = 60; }
        l.color = c; l.intensity = power; l.range = range;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        l.lightmapBakeType = Web ? LightmapBakeType.Baked : LightmapBakeType.Mixed;
        return l;
    }

    // Block the way without being seen; the camera ignores it (Ignore Raycast layer).
    static void Barrier(Vector3 at, Vector3 size)
    {
        var e = new GameObject("barrier") { layer = 2 };
        e.transform.position = at;
        e.AddComponent<BoxCollider>().size = size;
    }

    // A flat area given by its edges, with its top at `top`.
    static GameObject Slab(float x0, float x1, float z0, float z1, float top, float thick, Material m, float tile = 2f) =>
        Box(new Vector3((x0 + x1) / 2, top - thick / 2, (z0 + z1) / 2), new Vector3(x1 - x0, thick, z1 - z0), m, tile);

    static NavMeshData BakeFloor(Vector3[] route, string asset = "floor", int layers = ~0)
    {
        Physics.SyncTransforms();
        var bounds = new Bounds(new Vector3(0, 1.2f, -5), new Vector3(58, 3.4f, 62));
        var sources = new System.Collections.Generic.List<NavMeshBuildSource>();
        UnityEngine.AI.NavMeshBuilder.CollectSources(bounds, layers, NavMeshCollectGeometry.PhysicsColliders, 0, new System.Collections.Generic.List<NavMeshBuildMarkup>(), sources);
        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.35f; settings.agentHeight = 1.8f; settings.agentClimb = 0.25f;
        var data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        AssetDatabase.CreateAsset(data, "Assets/PH/" + asset + ".asset");
        // Prove the guard can walk every leg of his round.
        var added = NavMesh.AddNavMeshData(data);
        var path = new NavMeshPath();
        for (int i = 0; i < route.Length; i++)
        {
            var a = route[i]; var b = route[(i + 1) % route.Length];
            bool found = NavMesh.SamplePosition(a, out var ha, 1, NavMesh.AllAreas) & NavMesh.SamplePosition(b, out var hb, 1, NavMesh.AllAreas);
            if (found) NavMesh.CalculatePath(ha.position, hb.position, NavMesh.AllAreas, path);
            Debug.Log("SHOT route leg " + i + " " + (found ? path.status.ToString() : "off the floor"));
        }
        added.Remove();
        return data;
    }

    static GameObject AddGuard(GameObject hero, string model, Vector3[] route, AnimationClip[] clips, bool withTorch = true)
    {
        string dir = System.IO.Path.GetDirectoryName(model);
        var g = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
        g.name = "Guard";
        foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.updateWhenOffscreen = true;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var key = mats[i] ? mats[i].name : "";
                var path = "Assets/PH/m_guard_" + key + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    m = Lit("guard_" + key, Color.white, 0, 0.25f, Tex(dir + "/" + key + "_color.tga"), Tex(dir + "/" + key + "_normal.tga", true));
                    if (key.Contains("opacity"))   // hair and lashes: cut out of their cards
                    {
                        m.SetFloat("_Smoothness", 0.12f); m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.4f); m.SetFloat("_Cull", 0);
                        m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450;
                    }
                    Debug.Log("SHOT guard material " + key + " colour=" + System.IO.File.Exists(dir + "/" + key + "_color.tga"));
                }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        g.transform.position = route[0];
        g.transform.rotation = Quaternion.Euler(0, 90, 0);
        g.layer = 2;
        var solid = g.AddComponent<CapsuleCollider>();
        solid.radius = 0.3f; solid.height = 1.8f; solid.center = Vector3.up * 0.9f;

        Light torch = null;
        if (withTorch)
        {
        torch = new GameObject("torch").AddComponent<Light>();
        torch.transform.SetParent(g.transform, false);
        torch.transform.localPosition = new Vector3(0.2f, 1.35f, 0.35f);
        torch.transform.localRotation = Quaternion.Euler(14, 0, 0);
        torch.type = LightType.Spot; torch.spotAngle = 50; torch.innerSpotAngle = 25; torch.range = 14; torch.intensity = 14;
        torch.color = new Color(0.92f, 0.95f, 1f); torch.shadows = LightShadows.Soft;
        }

        var guard = g.AddComponent<Guard>();
        guard.player = hero.GetComponent<Player>(); guard.route = route; guard.clips = clips; guard.torch = torch;
        guard.legs = BakeGait(clips, new[] { 0, 1, 2 }, g.GetComponent<Animator>());
        return g;
    }

    // Button pictures: sharp at any size, with see-through edges.
    static void Icons()
    {
        foreach (var file in System.IO.Directory.GetFiles("Assets/Resources/UI", "*.png"))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
            ti.textureType = TextureImporterType.GUI;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }
    }

    // What he carries, the same in every place. Returns the moves a guard is given.
    static AnimationClip[] Equip(Player player, AnimationClip[] clips)
    {
        player.gun = Pistol();
        player.grenade = Model("grenade", 0.12f, false);
        player.drone = Model("drone", 0.45f, false);
        player.puffLook = Puff();
        player.bloodLook = BloodLook();
        player.boomSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Private/boom.ogg");
        player.sounds = System.IO.Directory.GetFiles("Assets/Private/sfx", "*.wav").OrderBy(f => f)
            .Select(f => AssetDatabase.LoadAssetAtPath<AudioClip>(f.Replace('\\', '/'))).ToArray();
        Debug.Log("SHOT sounds " + player.sounds.Count(c => c));
        var moves = clips.Take(3).Concat(DeathClips()).ToArray();
        player.deathClip = moves[3];
        return moves;
    }

    public static void RenderVilla()
    {
        ShaderUtil.allowAsyncCompilation = false;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AssetDatabase.Refresh();
        Icons();
        LegReport();

        var grass = Surface("grass", new Color(1.5f, 1.7f, 1.4f));
        var paving = Surface("paving", new Color(0.8f, 0.8f, 0.82f));
        var deck = Surface("deck", new Color(0.85f, 0.75f, 0.65f));
        var floor = Surface("floor", Color.white);
        var tiles = Surface("pooltile", new Color(0.55f, 0.85f, 0.95f));
        var stone = Surface("stone", new Color(0.75f, 0.73f, 0.7f));
        var white = Surface("plaster", new Color(0.93f, 0.92f, 0.9f));
        var dark = Lit("darkmetal", new Color(0.05f, 0.055f, 0.06f), 0.6f, 0.5f);
        var glass = Glass("clearglass", new Color(0.02f, 0.03f, 0.04f, 0.12f));
        var blind = Glow("litroom", Warm, 0.9f);
        var bulb = Glow("bulb", Warm, 1.8f);
        var poolBulb = Glow("poolbulb", Pool, 2f);
        var night = Lit("nightglass", new Color(0.12f, 0.16f, 0.22f), 0.9f, 0.95f);

        // Ground with a hole for the pool (x -10..-2, z -6..6).
        const float px0 = -10, px1 = -2, pz0 = -6, pz1 = 6, depth = 2.4f, shallow = 1.25f;
        Slab(-30, px0, -18.2f, 34, 0, 2, grass, 3);
        Slab(px1, 30, -18.2f, 34, 0, 2, grass, 3);
        Slab(px0, px1, -18.2f, pz0, 0, 2, grass, 3);
        Slab(px0, px1, pz1, 34, 0, 2, grass, 3);

        // Pool: tiled floor and walls, stone rim, water, lights under the surface.
        Slab(px0, px1, pz0, pz1, -depth, 0.3f, tiles, 1);
        Slab(px0, px1, 0, pz1, -shallow, depth - shallow, tiles, 1);
        Box(new Vector3(px0 + 0.02f, -depth / 2, (pz0 + pz1) / 2), new Vector3(0.04f, depth, pz1 - pz0), tiles, 1);
        Box(new Vector3(px1 - 0.02f, -depth / 2, (pz0 + pz1) / 2), new Vector3(0.04f, depth, pz1 - pz0), tiles, 1);
        Box(new Vector3((px0 + px1) / 2, -depth / 2, pz0 + 0.02f), new Vector3(px1 - px0, depth, 0.04f), tiles, 1);
        Box(new Vector3((px0 + px1) / 2, -depth / 2, pz1 - 0.02f), new Vector3(px1 - px0, depth, 0.04f), tiles, 1);
        Slab(px0 - 0.4f, px1 + 0.4f, pz0 - 0.4f, pz0, 0.1f, 0.1f, stone, 1);
        Slab(px0 - 0.4f, px1 + 0.4f, pz1, pz1 + 0.4f, 0.1f, 0.1f, stone, 1);
        Slab(px0 - 0.4f, px0, pz0, pz1, 0.1f, 0.1f, stone, 1);
        Slab(px1, px1 + 0.4f, pz0, pz1, 0.1f, 0.1f, stone, 1);
        foreach (var z in new[] { -3f, 3f })
        {
            Box(new Vector3(px0 + 0.06f, -0.8f, z), new Vector3(0.04f, 0.18f, 0.35f), poolBulb);
            Lamp(new Vector3(px0 + 0.8f, -0.8f, z), Pool, 5, 8);
            Box(new Vector3(px1 - 0.06f, -0.8f, z), new Vector3(0.04f, 0.18f, 0.35f), poolBulb);
        }
        Lamp(new Vector3(px1 - 0.8f, -0.8f, 0), Pool, 4, 8);
        var waterMat = new Material(Shader.Find("Game/Water"));
        AssetDatabase.CreateAsset(waterMat, "Assets/PH/m_water.mat");
        var water = GameObject.CreatePrimitive(PrimitiveType.Quad);
        water.name = "water";
        UnityEngine.Object.DestroyImmediate(water.GetComponent<Collider>());
        water.transform.SetPositionAndRotation(new Vector3((px0 + px1) / 2, -0.12f, (pz0 + pz1) / 2), Quaternion.Euler(90, 0, 0));
        water.transform.localScale = new Vector3(px1 - px0, pz1 - pz0, 1);
        water.GetComponent<MeshRenderer>().sharedMaterial = waterMat;
        water.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        // Terrace and the path from the gate.
        Slab(px1 + 0.4f, 9, -7.5f, 8, 0.04f, 0.06f, deck);
        Slab(-11.5f, px1 + 0.4f, pz1 + 0.4f, 8, 0.04f, 0.06f, deck);
        Slab(1, 4, -18, -7.5f, 0.03f, 0.05f, paving);

        // House: open living room downstairs, bedrooms above. Front faces the pool (-z).
        Slab(-11, 11, 8, 19, 0.15f, 0.2f, floor);
        Box(new Vector3(0, 1.75f, 18.85f), new Vector3(22, 3.2f, 0.3f), white);
        Box(new Vector3(-10.85f, 1.75f, 13.6f), new Vector3(0.3f, 3.2f, 10.8f), white);
        Box(new Vector3(10.85f, 1.75f, 13.6f), new Vector3(0.3f, 3.2f, 10.8f), white);
        // Glass front with a 2.4 m doorway at x 0.8..3.2.
        foreach (var x in new[] { -10.85f, -7f, -3.1f, 0.8f, 3.2f, 7f, 10.85f }) Box(new Vector3(x, 1.75f, 8.2f), new Vector3(0.14f, 3.2f, 0.18f), dark);
        void Pane(float a, float b) { Box(new Vector3((a + b) / 2, 1.7f, 8.2f), new Vector3(b - a - 0.14f, 3.1f, 0.04f), glass).layer = 1; }   // see-through for the guard
        Pane(-10.85f, -7); Pane(-7, -3.1f); Pane(-3.1f, 0.8f); Pane(3.2f, 7); Pane(7, 10.85f);
        Slab(-12, 12, 6.8f, 19.6f, 3.7f, 0.35f, white);
        Box(new Vector3(0, 3.33f, 7), new Vector3(23.6f, 0.04f, 0.08f), bulb);   // light strip under the overhang
        // Upper floor, set back, with a glass balcony rail.
        Box(new Vector3(0, 5.25f, 14.5f), new Vector3(20, 3.1f, 9), white);
        Slab(-10.8f, 10.8f, 9.2f, 19.6f, 7.1f, 0.3f, white);
        for (float x = -7.5f; x <= 7.6f; x += 3.75f)
        {
            bool on = x > -1 && x < 5;
            Box(new Vector3(x, 5.1f, 9.98f), new Vector3(2.6f, 2.1f, 0.03f), on ? blind : night);
            Box(new Vector3(x, 5.1f, 9.95f), new Vector3(0.08f, 2.1f, 0.03f), dark);
            Box(new Vector3(x, 6.2f, 9.95f), new Vector3(2.75f, 0.1f, 0.05f), dark);
        }
        Box(new Vector3(0, 4.25f, 6.85f), new Vector3(23.9f, 1.05f, 0.03f), glass);
        Box(new Vector3(0, 4.8f, 6.85f), new Vector3(23.9f, 0.05f, 0.08f), dark);

        // Living room.
        Props("sofa", new Vector3(-5.5f, 0.15f, 15.5f), 180);
        Props("armchair", new Vector3(-8.5f, 0.15f, 13), 90);
        Props("armchair", new Vector3(-2.5f, 0.15f, 13), -90);
        Props("coffeetable", new Vector3(-5.5f, 0.15f, 13.2f), 0);
        Props("cabinet", new Vector3(8, 0.15f, 18.2f), 180);
        var rug = Lit("rug", new Color(0.16f, 0.18f, 0.24f), 0, 0.05f);
        var art = Lit("art", new Color(0.35f, 0.08f, 0.06f), 0, 0.3f);
        Box(new Vector3(-5.5f, 0.165f, 13.8f), new Vector3(5.6f, 0.03f, 4.4f), rug);
        Props("sofa", new Vector3(-5.5f, 0.15f, 11.3f), 0);
        Props("cabinet", new Vector3(-5.5f, 0.15f, 18.3f), 180);
        Box(new Vector3(-5.5f, 1.75f, 18.66f), new Vector3(2.2f, 1.25f, 0.06f), night);   // television
        foreach (var x in new[] { -9f, -2f }) { Box(new Vector3(x, 1.8f, 18.66f), new Vector3(1.1f, 1.5f, 0.05f), dark); Box(new Vector3(x, 1.8f, 18.62f), new Vector3(0.9f, 1.3f, 0.03f), art); }
        Props("plant", new Vector3(-10, 0.15f, 17.8f), 0);
        Props("plant", new Vector3(4.6f, 0.15f, 9.2f), 40);
        House(white, stone, dark, bulb);

        // Terrace furniture and planting.
        Props("patio", new Vector3(5.5f, 0.04f, 1), 20);
        var cushion = Lit("cushion", new Color(0.82f, 0.8f, 0.74f), 0, 0.15f);
        foreach (var z in new[] { -3.2f, -0.8f })
        {
            Box(new Vector3(0.2f, 0.3f, z), new Vector3(1.9f, 0.1f, 0.75f), deck);
            Box(new Vector3(0.3f, 0.4f, z), new Vector3(1.5f, 0.1f, 0.68f), cushion);
            var back = Box(new Vector3(-0.62f, 0.62f, z), new Vector3(0.65f, 0.1f, 0.68f), cushion);
            back.transform.rotation = Quaternion.Euler(0, 0, -48);
            foreach (var x in new[] { -0.6f, 1f }) Box(new Vector3(x, 0.15f, z), new Vector3(0.1f, 0.22f, 0.7f), deck);
        }
        Props("plant", new Vector3(-0.4f, 0.04f, 6.8f), 0);
        Props("plant", new Vector3(8.4f, 0.04f, 7.2f), 90);
        foreach (var at in new[] { new Vector3(-14, 0, -10), new Vector3(-15, 0, 2), new Vector3(-14, 0, 12), new Vector3(14, 0, -9), new Vector3(15, 0, 3), new Vector3(13.5f, 0, 14), new Vector3(-6, 0, -12), new Vector3(10, 0, -13) })
        {
            Props("shrub", at, at.x * 37);
        }

        // Garden wall with a closed gate.
        void Wall(Vector3 c, Vector3 s) { Box(c, s, stone); Box(c + Vector3.up * (s.y / 2 + 0.08f), new Vector3(s.x + 0.15f, 0.16f, s.z + 0.15f), dark); }
        Wall(new Vector3(-18, 1.3f, 3), new Vector3(0.4f, 2.6f, 42));
        Wall(new Vector3(18, 1.3f, 3), new Vector3(0.4f, 2.6f, 42));
        Wall(new Vector3(0, 1.3f, 24), new Vector3(36, 2.6f, 0.4f));
        Wall(new Vector3(-8.6f, 1.3f, -18), new Vector3(18.8f, 2.6f, 0.4f));
        Wall(new Vector3(11.1f, 1.3f, -18), new Vector3(13.8f, 2.6f, 0.4f));
        for (float x = 0.9f; x <= 4.1f; x += 0.22f) Box(new Vector3(x, 1.15f, -18), new Vector3(0.05f, 2.3f, 0.05f), dark);
        Box(new Vector3(2.5f, 2.2f, -18), new Vector3(3.4f, 0.08f, 0.08f), dark);
        Barrier(new Vector3(2.5f, 1.3f, -18), new Vector3(3.6f, 2.6f, 0.3f));
        // Things to climb: a garden store (grab, hang, pull up) and a low wall (vault).
        Box(new Vector3(14, 1.2f, -3), new Vector3(3, 2.4f, 3), white);
        Box(new Vector3(14, 2.45f, -3), new Vector3(3.2f, 0.1f, 3.2f), dark);
        Box(new Vector3(9, 0.55f, -12), new Vector3(3.5f, 1.1f, 0.45f), stone);
        // Now that the wall can be climbed: stop at the edge of the ground instead of falling off it.
        Barrier(new Vector3(-29.5f, 3, 8), new Vector3(1, 10, 52));
        Barrier(new Vector3(29.5f, 3, 8), new Vector3(1, 10, 52));
        Barrier(new Vector3(0, 3, -38.6f), new Vector3(60, 10, 1));
        Barrier(new Vector3(0, 3, 33.5f), new Vector3(60, 10, 1));
        if (Web) AccraStreet(stone);
        // Lights on the wall and along the path.
        foreach (var at in new[] { new Vector3(0.3f, 2.2f, -17.7f), new Vector3(4.7f, 2.2f, -17.7f) })
        { Box(at, new Vector3(0.18f, 0.3f, 0.12f), bulb); Lamp(at + new Vector3(0, -0.1f, 0.35f), Warm, 4, 7); }
        foreach (var at in new[] { new Vector3(0.6f, 0, -14), new Vector3(4.4f, 0, -10.5f), new Vector3(7.5f, 0, -5), new Vector3(8.6f, 0, 5.5f) })
        {
            Box(at + Vector3.up * 0.3f, new Vector3(0.12f, 0.6f, 0.12f), dark);
            Box(at + Vector3.up * 0.65f, new Vector3(0.14f, 0.1f, 0.14f), bulb);
            Lamp(at + Vector3.up * 0.9f, Warm, 2.2f, 5);
        }
        Lamp(new Vector3(-6, 3.2f, 7.3f), Warm, 6, 7, true, true);
        Lamp(new Vector3(6, 3.2f, 7.3f), Warm, 6, 7, true, true);

        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.intensity = 1.0f;
        moon.color = new Color(0.55f, 0.68f, 1f);
        moon.shadows = LightShadows.Soft;
        moon.lightmapBakeType = LightmapBakeType.Mixed;
        moon.transform.rotation = Quaternion.Euler(42, -35, 0);

        const string hdri = "Assets/PH/sky/night.hdr";
        var imp = (TextureImporter)AssetImporter.GetAtPath(hdri);
        imp.textureShape = TextureImporterShape.TextureCube; imp.maxTextureSize = 2048; imp.SaveAndReimport();
        var sky = new Material(Shader.Find("Skybox/Cubemap"));
        sky.SetTexture("_Tex", AssetDatabase.LoadAssetAtPath<Cubemap>(hdri));
        sky.SetFloat("_Exposure", 0.7f);
        AssetDatabase.CreateAsset(sky, "Assets/PH/nightsky.mat");
        RenderSettings.skybox = sky;
        RenderSettings.sun = moon;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.26f, 0.34f, 0.55f);
        RenderSettings.ambientEquatorColor = new Color(0.18f, 0.23f, 0.36f);
        RenderSettings.ambientGroundColor = new Color(0.10f, 0.11f, 0.14f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.012f; RenderSettings.fogColor = new Color(0.035f, 0.055f, 0.1f);

        ReflectionProbe Probe(Vector3 at, Vector3 size)
        {
            var p = new GameObject("Probe").AddComponent<ReflectionProbe>();
            p.transform.position = at; p.size = size; p.boxProjection = true; p.resolution = 256;
            return p;
        }
        var outside = Probe(new Vector3(-6, 1.6f, 0), new Vector3(48, 24, 54));
        Probe(new Vector3(0, 1.8f, 13.5f), new Vector3(22, 3.4f, 11));

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, "Assets/PH/nightvolume.asset");
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>(); bloom.intensity.Override(0.7f); bloom.threshold.Override(1f); bloom.scatter.Override(0.65f);
        var grade = Add<ColorAdjustments>(); grade.postExposure.Override(0.45f); grade.contrast.Override(10f); grade.saturation.Override(-5f);
        Add<Vignette>().intensity.Override(0.3f);
        AssetDatabase.SaveAssets();
        var vol = new GameObject("Volume").AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        cam.allowHDR = true;

        try
        {
            if (Web) LightProbes_();
            EditorSceneManager.SaveScene(scene, "Assets/PH/villa.unity");
            Lightmapping.lightingSettings = new LightingSettings
            {
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                bakedGI = true, realtimeGI = false,
                mixedBakeMode = MixedLightingMode.IndirectOnly,
                lightmapResolution = Web ? 10 : 6, lightmapMaxSize = Web ? 2048 : 1024,
                directSampleCount = Web ? 32 : 16, indirectSampleCount = 128, environmentSampleCount = 64, maxBounces = 2
            };
            Debug.Log("SHOT bake ok=" + Lightmapping.Bake() + " maps=" + LightmapSettings.lightmaps.Length);
        }
        catch (Exception e) { Debug.Log("SHOT bake failed: " + e.Message); }

        // The pool mirrors what the outside probe saw.
        var seen = outside.texture;
        Debug.Log("SHOT water reflection=" + (seen != null));
        if (seen)
        {
            waterMat.SetTexture("_Cube", seen);
            waterMat.SetVector("_Cube_HDR", outside.textureHDRDecodeValues);
        }
        waterMat.SetVector("_Centre", outside.transform.position);
        waterMat.SetVector("_Size", outside.size);
        EditorUtility.SetDirty(waterMat);
        AssetDatabase.SaveAssets();

        void Shot(string name, Vector3 from, Vector3 look, float fov)
        {
            cam.transform.position = from; cam.transform.LookAt(look); cam.fieldOfView = fov;
            Snap(cam, name, 4);
        }
        Shot("villa_front", new Vector3(3.5f, 2.6f, -16), new Vector3(-2, 1.8f, 8), 55);
        Shot("street_left", new Vector3(8, 3.2f, -19.5f), new Vector3(-12, 3, -34), 65);
        Shot("street_right", new Vector3(-2, 3.2f, -19.5f), new Vector3(17, 3, -34), 65);
        Shot("villa_pool", new Vector3(-13, 2.2f, -8), new Vector3(0, 1, 9), 60);
        Shot("villa_inside", new Vector3(2, 1.8f, 9), new Vector3(-6, 1, 15), 65);

        var clips = PlayerClips();
        Humanoid(Hero_);
        PushTest(
            ("garden wall", new Vector3(-15, 0.05f, 0), new Vector3(-20, 0.05f, 0)),
            ("house side wall", new Vector3(-8, 0.2f, 11), new Vector3(-13, 0.2f, 11)),
            ("pool", new Vector3(1, 0.1f, 2), new Vector3(-5, 0.1f, 2)),
            ("glass front", new Vector3(-5, 0.1f, 6), new Vector3(-5, 0.2f, 11)),
            ("closed gate", new Vector3(2.5f, 0.05f, -15), new Vector3(2.5f, 0.05f, -20)),
            ("doorway (should pass)", new Vector3(2, 0.1f, 6), new Vector3(2, 0.2f, 11)));

        // The guard's round: terrace, poolside, through the living room and back.
        Vector3[] route = { new Vector3(-3, 0.15f, 10.5f), new Vector3(2, 0.15f, 11), new Vector3(2, 0.05f, 6), new Vector3(6, 0.05f, -4),
                            new Vector3(2, 0.05f, -9), new Vector3(-12, 0, -8), new Vector3(-12.5f, 0, 7.5f), new Vector3(2, 0.05f, 7) };
        // Red barrels go in before the floor map, so the guard walks round them.
        if (Web)
            foreach (var spot in new[] { new Vector3(8.4f, 3, -3.4f), new Vector3(-2, 3, -10.6f), new Vector3(12.3f, 3, -3) })
            {
                var barrel = Model("barrel", 0.9f, true);
                barrel.position = Physics.Raycast(spot, Vector3.down, out var under, 6) ? under.point : new Vector3(spot.x, 0, spot.z);
                var col = barrel.gameObject.AddComponent<CapsuleCollider>();
                col.center = new Vector3(0, 0.45f, 0); col.radius = 0.29f; col.height = 0.9f;
                barrel.gameObject.AddComponent<Barrel>();
                Debug.Log("SHOT barrel at " + barrel.position);
            }
        var nav = BakeFloor(route);
        const string guardModel = "Assets/PH/people/Security_Male_01/Security_Male_01.fbx";
        Humanoid(guardModel);

        if (Web)
        {
            new GameObject("Floor map").AddComponent<NavData>().data = nav;
            // Start in a dark corner inside the wall, facing the house.
            var hero = AddPlayer(cam, clips, new Vector3(-11.5f, 0.08f, -28));
            hero.transform.rotation = Quaternion.Euler(0, 20, 0);
            var player = hero.GetComponent<Player>();
            player.pool = new Vector4(-10, -2, -6, 6);
            var moves = Equip(player, clips);
        Wardrobe(hero);
            AddGuard(hero, guardModel, route, moves);
            // A second man walks the front yard inside the wall.
            AddGuard(hero, guardModel, new[] { new Vector3(14, 0, -13), new Vector3(3, 0, -15.5f), new Vector3(-13, 0, -15), new Vector3(2.5f, 0, -13) }, moves);
            // And a third inside the house, between the living room, the dining room and the study.
            AddGuard(hero, guardModel, new[] { new Vector3(0, 0.15f, 9.4f), new Vector3(2.8f, 0.15f, 17.6f), new Vector3(-3.2f, 0.15f, 9.4f), new Vector3(7.4f, 0.15f, 10.4f) }, moves);
            player.getaway = new Vector3(-23, 0, -25.4f);
            if (Android)
            {
                // The app carries both places; the house comes first.
                EditorSceneManager.SaveScene(scene, "Assets/PH/villa.unity");
                reuse = true;
                var shore = BuildHarbour();
                PublishApk("Night Villa", "Assets/PH/villa.unity", shore);
            }
            else Publish(scene, "Assets/PH/villa.unity", "Night Villa");
        }
    }
}

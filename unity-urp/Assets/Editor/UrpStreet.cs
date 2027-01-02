using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static partial class UrpStreet
{
    // Web: the builds that run on a phone (browser or app), with lighter settings.
    static bool Web => EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL || Android;
    static bool Android => EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;

    static Texture2D Tex(string path, bool normal = false, bool linear = false, bool readable = false)
    {
        if (!File.Exists(path)) return null;
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !(linear || normal);
            imp.isReadable = readable;
            // Furniture is small on a phone screen; full-size pictures of it only fill the download.
            bool prop = path.StartsWith("Assets/PH/models/") || path.StartsWith("Assets/PH/mask_")
                || (path.StartsWith("Assets/Private/") && (path.Contains("_color.") || path.Contains("_normal.")));
            imp.maxTextureSize = prop ? (Web ? 512 : 1024) : Web ? 1024 : 2048;
            if (path.Contains("warehouse_")) imp.maxTextureSize = 2048;   // the walls and floor fill the screen
            if (Web && path.Contains("corolla_")) imp.maxTextureSize = 256;   // the download is near its limit
            if (Web && !Android) imp.textureCompression = TextureImporterCompression.CompressedLQ;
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

    static bool reuse;   // a second scene keeps the materials the first one made, or it would break them

    static Material Lit(string name, Color color, float metal, float smooth, Texture2D diff = null, Texture2D nor = null, Texture2D mask = null)
    {
        if (reuse) { var old = AssetDatabase.LoadAssetAtPath<Material>("Assets/PH/m_" + name + ".mat"); if (old) return old; }
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        if (diff) m.SetTexture("_BaseMap", diff);
        if (nor) { m.SetTexture("_BumpMap", nor); m.EnableKeyword("_NORMALMAP"); }
        if (mask)
        {
            m.SetTexture("_MetallicGlossMap", mask); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetTexture("_OcclusionMap", mask); m.EnableKeyword("_OCCLUSIONMAP");
            m.SetFloat("_Smoothness", 1f);
        }
        AssetDatabase.CreateAsset(m, "Assets/PH/m_" + name + ".mat");
        return m;
    }

    static Material Surface(string role, Color tint, string name = null)
    {
        var p = "Assets/PH/tex/" + role + "_";
        var mask = Mask(role, Tex(p + "ao.jpg", false, true, true), Tex(p + "rough.jpg", false, true, true), null);
        return Lit(name ?? role, tint, 0, 0.3f, Tex(p + "diff.jpg"), Tex(p + "nor.jpg", true), mask);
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
            float u0 = Vector3.Dot(center + c - r - u, right) / tile, v0 = Vector3.Dot(center + c - r - u, up) / tile;
            uv.Add(new Vector2(u0, v0)); uv.Add(new Vector2(u0, v0 + hh / tile)); uv.Add(new Vector2(u0 + w / tile, v0 + hh / tile)); uv.Add(new Vector2(u0 + w / tile, v0));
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
        if (!Web) { mesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw; mesh.indexBufferTarget |= GraphicsBuffer.Target.Raw; }
        AssetDatabase.CreateAsset(mesh, "Assets/PH/box" + (meshId++) + ".asset");
        var g = new GameObject("box");
        g.transform.position = center;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (size.y >= 0.05f) g.AddComponent<BoxCollider>().size = size;   // flat paint markings need none
        GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
        return g;
    }

    // A building whose street face looks along `face`; windows, frames, sills and a ledge are real geometry.
    static void Building(Vector3 origin, Vector3 along, Vector3 face, float width, float height, Material wall, Material glass, Material frame, Material trim)
    {
        Vector3 S(float w, float h, float d) => new Vector3(Mathf.Abs(along.x) * w + Mathf.Abs(face.x) * d, h, Mathf.Abs(along.z) * w + Mathf.Abs(face.z) * d);
        Vector3 P(float a, float y, float out_) => origin + along * a + Vector3.up * y + face * out_;
        Box(P(width / 2, height / 2, -2.125f), S(width, height, 3.75f), wall);
        // The front 25 cm of wall is built around the openings, so windows and doors sit back in the wall.
        void Piece(float a0, float a1, float y0, float y1) { if (a1 - a0 > 0.01f && y1 - y0 > 0.01f) Box(P((a0 + a1) / 2, (y0 + y1) / 2, -0.125f), S(a1 - a0, y1 - y0, 0.25f), wall); }
        void Floor(float y0, float y1, float openWidth, List<Vector2> rows)
        {
            float last = 0;
            for (float a = 1.3f; a < width - 0.8f; a += 2.2f)
            {
                float left = a - openWidth / 2, right = Mathf.Min(width, a + openWidth / 2);
                Piece(last, left, y0, y1);
                float low = y0;
                foreach (var row in rows) { Piece(left, right, low, row.x); low = row.y; }
                Piece(left, right, low, y1);
                last = right;
            }
            Piece(last, width, y0, y1);
        }
        var upper = new List<Vector2>();
        for (float y = 4.9f; y < height - 1f; y += 2.7f) upper.Add(new Vector2(y - 0.825f, y + 0.825f));
        Floor(0f, 3.3f, 1.7f, new List<Vector2> { new Vector2(0.3f, 2.8f) });
        Floor(3.3f, height, 1.15f, upper);
        Box(P(width / 2, height + 0.15f, 0.05f), S(width + 0.3f, 0.3f, 0.4f), trim);
        Box(P(width / 2, 3.35f, 0.1f), S(width, 0.22f, 0.25f), trim);
        for (float a = 1.3f; a < width - 0.8f; a += 2.2f)
        {
            for (float y = 4.9f; y < height - 1f; y += 2.7f)
            {
                Box(P(a, y, -0.22f), S(1.15f, 1.65f, 0.06f), frame);
                Box(P(a, y, -0.19f), S(0.98f, 1.48f, 0.04f), glass);
                Box(P(a, y, -0.165f), S(0.05f, 1.48f, 0.04f), frame);
                Box(P(a, y - 0.89f, -0.04f), S(1.35f, 0.12f, 0.36f), trim);
            }
            Box(P(a, 1.55f, -0.22f), S(1.7f, 2.5f, 0.06f), frame);
            Box(P(a, 1.62f, -0.18f), S(1.5f, 2.2f, 0.04f), glass);
            var awning = Box(P(a, 2.9f, 0.55f), S(1.9f, 0.07f, 1.1f), ((int)(a * 3 + width)) % 2 == 0 ? awningA : awningB);
            awning.transform.RotateAround(P(a, 2.9f, 0.55f), along, -22f);
        }
        for (float a = 1.3f; a < width - 0.8f; a += 2.2f)
        {
            int k = (int)(a * 7 + height * 3);
            if (k % 3 == 0) Box(P(a, 4.9f + 2.7f * (k % 2), -0.16f), S(0.9f, 1.4f, 0.005f), lit);
            if (k % 4 == 1) Box(P(a, 4.9f - 1.15f, 0.22f), S(0.8f, 0.45f, 0.4f), metalBox);
        }
        Box(P(0.25f, height / 2, 0.1f), S(0.12f, height, 0.12f), metalBox);
        Box(P(width - 0.25f, height / 2, 0.1f), S(0.12f, height, 0.12f), metalBox);
        Box(P(width / 2, 0.18f, 0.06f), S(width, 0.36f, 0.14f), grime);
        for (float a = 2f; a < width - 2f; a += 4.5f) Box(P(a, height + 0.8f, -1.5f), S(1.4f, 1.0f, 1.2f), metalBox);
    }

    static Material awningA, awningB, lit, metalBox, grime;

    static GameObject Props(string role, Vector3 pos, float yaw)
    {
        var dir = "Assets/PH/models/" + role;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/" + role + ".fbx");
        if (!prefab) { Debug.Log("SHOT missing model " + role); return null; }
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
        g.name = role;
        if (role == "plant" || role == "shrub") Leaves(g, role == "plant");
        else foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        g.name = role;   // the game camera looks past plants and shrubs by name
        Debug.Log("SHOT model " + role + " size " + b.size);
        return g;
    }

    static void Leaves(GameObject g, bool potted)
    {
        var rs = g.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        // Sway about the foot of the plant, not wherever the model's own origin is.
        var root = new GameObject(g.name).transform;
        root.position = new Vector3(b.center.x, b.min.y, b.center.z);
        g.transform.SetParent(root, true);
        var leaves = root.gameObject.AddComponent<Foliage>();
        leaves.radius = Mathf.Max(b.extents.x, b.extents.z) + 0.15f;
        leaves.height = b.size.y;
        if (!potted) return;
        // The pot: as wide as the lowest part of the model.
        float wide = 0;
        foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
            foreach (var v in mf.sharedMesh.vertices)
            {
                var p = mf.transform.TransformPoint(v) - root.position;
                if (p.y < b.size.y * 0.15f) wide = Mathf.Max(wide, new Vector2(p.x, p.z).magnitude);
            }
        var pot = new GameObject("pot").AddComponent<CapsuleCollider>();
        pot.transform.position = root.position;
        pot.radius = Mathf.Clamp(wide, 0.1f, 0.4f);
        pot.height = Mathf.Max(0.45f, b.size.y * 0.3f);
        pot.center = Vector3.up * pot.height / 2;
        Debug.Log("SHOT pot radius " + pot.radius + " plant " + b.size);
    }

    // A Rocketbox character, posed from a mocap clip and stood on the pavement.
    static void Person(string name, string clipName, float time, Vector3 feet, float yaw)
    {
        string dir = "Assets/PH/people/" + name, anim = "Assets/PH/people/anim/" + clipName + ".fbx", model = dir + "/" + name + ".fbx";
        foreach (var path in new[] { model, anim })
            if (AssetImporter.GetAtPath(path) is ModelImporter mi && mi.animationType != ModelImporterAnimationType.Legacy)
            { mi.animationType = ModelImporterAnimationType.Legacy; mi.SaveAndReimport(); }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(model);
        if (!prefab) { Debug.Log("SHOT missing person " + name); return; }
        var g = UnityEngine.Object.Instantiate(prefab);
        var clip = AssetDatabase.LoadAllAssetsAtPath(anim).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__"));
        var bones = g.GetComponentsInChildren<Transform>();
        var arm = bones.FirstOrDefault(b => b.name.EndsWith("L UpperArm"));
        var before = arm ? arm.rotation : Quaternion.identity;
        if (clip) clip.SampleAnimation(g, Mathf.Min(time, clip.length));
        Debug.Log("SHOT person " + name + " clip=" + (clip ? clip.name : "none") + " armMoved=" + (arm ? Quaternion.Angle(before, arm.rotation) : -1));
        foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.updateWhenOffscreen = true;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var key = mats[i] ? mats[i].name : "";
                var path = "Assets/PH/m_" + name + "_" + key + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    string col = dir + "/" + key + "_color.tga", nor = dir + "/" + key + "_normal.tga";
                    bool hair = key.Contains("opacity");
                    m = Lit(name + "_" + key, Color.white, 0, hair ? 0.15f : 0.3f, Tex(col), Tex(nor, true));
                    if (hair) { m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.4f); m.SetFloat("_Cull", 0); m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450; }
                    Debug.Log("SHOT material " + key + " colour=" + File.Exists(col));
                }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        // Turn, then move so the hips are over the spot and the lowest toe touches the ground.
        g.transform.rotation = Quaternion.Euler(0, yaw, 0) * g.transform.rotation;
        var hips = bones.FirstOrDefault(b => b.name.EndsWith("Pelvis")) ?? g.transform;
        var toes = bones.Where(b => b.name.Contains("Toe")).ToArray();
        float low = toes.Length > 0 ? toes.Min(b => b.position.y) : g.transform.position.y;
        g.transform.position += new Vector3(feet.x - hips.position.x, feet.y + 0.02f - low, feet.z - hips.position.z);
        Debug.Log("SHOT person height " + (hips.position.y - feet.y));
        var solid = new GameObject(name + " solid");
        solid.transform.position = new Vector3(hips.position.x, feet.y, hips.position.z);
        var capsule = solid.AddComponent<CapsuleCollider>();
        capsule.radius = 0.28f; capsule.height = 1.8f; capsule.center = Vector3.up * 0.9f;
        if (Web && clip)
        {
            var player = g.GetComponent<Animation>(); if (!player) player = g.AddComponent<Animation>();
            clip.wrapMode = WrapMode.Loop;
            player.AddClip(clip, "move"); player.clip = player.GetClip("move"); player.playAutomatically = true; player.wrapMode = WrapMode.Loop;
            player.cullingType = AnimationCullingType.AlwaysAnimate;
            if (clipName.EndsWith("walk")) { var w = g.AddComponent<Walker>(); w.hips = hips; w.solid = solid.transform; w.distance = name.StartsWith("Male") ? 6.5f : 7f; }
        }
    }

    const string Library = "Assets/PH/ual/UAL1_Standard.fbx";

    static void Humanoid(string path)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.SaveAndReimport();
        // Bullets are tested against a character's skin, which must then be readable in the game.
        if (path.StartsWith("Assets/PH/people/") && !path.Contains("/anim/")) { mi.isReadable = true; mi.SaveAndReimport(); }
    }

    // Motion-captured walking and running (from the private library): the first six, in the order Player expects.
    static readonly string[] Moves = { "gh_Breathing_Idle", "cmu_walk", "cmu_run", "gh_Fast_Run", "Crouch_Idle", "cmu_crouch" };
    // Stepping sideways and backwards while aiming; these go after all the other moves.
    static readonly string[] AimMoves = { "gh_Left_Strafe_Walking", "gh_Right_Strafe_Walking", "gh_Walking_Backwards" };

    // Falling, treading water and swimming.
    static readonly string[] WaterMoves = { "gh_Falling_Idle", "gh_Treading_Water", "gh_Swimming" };

    static AnimationClip Loop(string name)
    {
        // Free CMU captures are kept in the project; the rest come from the private library.
        var file = (name.StartsWith("cmu_") ? "Assets/Moves/" : "Assets/Private/") + name + ".fbx";
        Humanoid(file);
        var mi = (ModelImporter)AssetImporter.GetAtPath(file);
        var takes = mi.defaultClipAnimations;
        foreach (var t in takes)
        {
            t.loopTime = true;
            t.loopPose = name.StartsWith("cmu_");   // close the small seam where a stride was cut out
            // The body faces the way the actor faced; the travel is left out, the game moves him itself.
            t.lockRootRotation = t.keepOriginalOrientation = true;
            t.lockRootHeightY = true; t.keepOriginalPositionY = false; t.heightFromFeet = true;
            t.lockRootPositionXZ = t.keepOriginalPositionXZ = false;
        }
        mi.clipAnimations = takes;
        mi.SaveAndReimport();
        var c = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__"));
        Debug.Log("SHOT clip " + name + " found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : ""));
        if (!c || !c.humanMotion) throw new Exception("move not usable: " + name);
        return c;
    }

    static AnimationClip[] PlayerClips() =>
        Moves.Select(Loop).Concat(ClimbClips()).Concat(PrivateClips()).Concat(CoverClips()).Concat(ThrowClips()).Concat(WaterMoves.Select(Loop)).Concat(CarClips()).Concat(AimMoves.Select(Loop)).ToArray();

    // At the wheel, getting in and getting out, with the travel left in the pose.
    static AnimationClip[] CarClips() => new[] { "car_drive", "car_enter", "car_exit" }.Select(name =>
    {
        var file = "Assets/Private/" + name + ".fbx";
        Humanoid(file);
        var mi = (ModelImporter)AssetImporter.GetAtPath(file);
        var takes = mi.defaultClipAnimations;
        foreach (var t in takes)
        {
            t.loopTime = name == "car_drive";
            t.lockRootRotation = t.keepOriginalOrientation = true;
            t.lockRootHeightY = true; t.keepOriginalPositionY = false; t.heightFromFeet = true;
            t.lockRootPositionXZ = true; t.keepOriginalPositionXZ = false;
        }
        mi.clipAnimations = takes;
        mi.SaveAndReimport();
        var c = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__"));
        Debug.Log("SHOT clip " + name + " found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : ""));
        if (!c || !c.humanMotion) throw new Exception("move not usable: " + name);
        return c;
    }).ToArray();

    // One-off moves for climbing and jumping, in the order Player expects after the walking clips.
    static AnimationClip[] ClimbClips()
    {
        const string file = "Assets/Moves/ClimbMoves.fbx";
        Humanoid(file);
        var mi = (ModelImporter)AssetImporter.GetAtPath(file);
        var takes = mi.defaultClipAnimations;
        foreach (var t in takes)
        {
            t.loopTime = false;
            t.lockRootRotation = t.lockRootHeightY = t.lockRootPositionXZ = true;
            t.keepOriginalOrientation = t.keepOriginalPositionY = t.keepOriginalPositionXZ = false;
            t.heightFromFeet = true;
        }
        mi.clipAnimations = takes;
        mi.SaveAndReimport();
        var all = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToArray();
        return new[] { "ClimbUp_1m" }.Select(n => { var c = all.FirstOrDefault(x => x.name.Split('|').Last() == n);
            Debug.Log("SHOT clip " + n + " found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : "")); return c; }).ToArray();
    }

    // Mixamo moves from the private library (scripts/fetch_private.py), in the order Player expects.
    // They keep their own motion baked into the pose, except the shimmies, which are played on the spot.
    static AnimationClip[] PrivateClips()
    {
        var names = new[] { "Idle_To_Braced_Hang", "Braced_Hang", "Braced_Hang_Shimmy", "Braced_Hang_Shimmy_2", "Braced_Hang_To_Crouch", "Braced_Hang_Drop" };
        return names.Select(n =>
        {
            var file = "Assets/Private/" + n + ".fbx";
            Humanoid(file);
            var mi = (ModelImporter)AssetImporter.GetAtPath(file);
            var takes = mi.defaultClipAnimations;
            foreach (var t in takes)
            {
                t.loopTime = false;
                t.lockRootRotation = t.lockRootHeightY = true;
                t.lockRootPositionXZ = !n.Contains("Shimmy");
                t.keepOriginalOrientation = t.keepOriginalPositionY = t.keepOriginalPositionXZ = true;
                t.heightFromFeet = false;
            }
            mi.clipAnimations = takes;
            mi.SaveAndReimport();
            var c = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__"));
            Debug.Log("SHOT clip " + n + " found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : ""));
            if (!c || !c.humanMotion) throw new Exception("climbing move not usable: " + n);
            return c;
        }).ToArray();
    }

    // Cover moves, also from the private library. The "Mirror" ones are the same move for the other side.
    static AnimationClip[] CoverClips()
    {
        var names = new[] { "Cover_Idle", "Cover_Idle_Mirror", "Crouch_Look_Around_Corner", "Crouch_Look_Around_Corner_Mirror",
            "Crouched_Sneaking_Left", "Crouched_Sneaking_Right" };
        return names.Select(n =>
        {
            var file = "Assets/Private/" + n + ".fbx";
            bool mirror = n.EndsWith("_Mirror");
            if (mirror && !File.Exists(file)) AssetDatabase.CopyAsset("Assets/Private/" + n.Replace("_Mirror", "") + ".fbx", file);
            Humanoid(file);
            var mi = (ModelImporter)AssetImporter.GetAtPath(file);
            var takes = mi.defaultClipAnimations;
            foreach (var t in takes)
            {
                t.loopTime = false;
                t.mirror = mirror;
                t.lockRootRotation = t.lockRootHeightY = true;
                t.lockRootPositionXZ = !n.Contains("Sneaking");   // sidesteps are played on the spot
                // Turned to face the way the body faces: the sidesteps were recorded facing backwards.
                t.keepOriginalOrientation = t.keepOriginalPositionXZ = false;
                t.keepOriginalPositionY = true;
                t.heightFromFeet = false;
            }
            mi.clipAnimations = takes;
            mi.SaveAndReimport();
            var c = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__"));
            Debug.Log("SHOT clip " + n + " found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : ""));
            if (!c || !c.humanMotion) throw new Exception("cover move not usable: " + n);
            return c;
        }).ToArray();
    }

    // How the guard falls when shot (private library).
    static AnimationClip[] DeathClips() => new[] { "Death_From_The_Front", "Death_From_The_Back" }.Select(n =>
    {
        var file = "Assets/Private/" + n + ".fbx";
        Humanoid(file);
        var mi = (ModelImporter)AssetImporter.GetAtPath(file);
        var takes = mi.defaultClipAnimations;
        foreach (var t in takes)
        {
            t.loopTime = false;
            t.lockRootRotation = t.lockRootHeightY = t.lockRootPositionXZ = true;
            t.keepOriginalOrientation = t.keepOriginalPositionY = t.keepOriginalPositionXZ = false;
            t.heightFromFeet = true;
        }
        mi.clipAnimations = takes;
        mi.SaveAndReimport();
        var c = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__"));
        Debug.Log("SHOT clip " + n + " found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : ""));
        if (!c || !c.humanMotion) throw new Exception("death move not usable: " + n);
        return c;
    }).ToArray();

    // The pistol, barrel along +z with the grip at the origin, with a suppressor on the end.
    static Transform Pistol()
    {
        const string dir = "Assets/Private/";
        // The first textured material in the converter's list covers the whole gun.
        var f = File.ReadAllLines(dir + "pistol.txt").Select(l => l.Split(' ')).OrderByDescending(l => l[4] != "-").First();
        var colour = f[4] != "-" ? Tex(dir + f[4]) : null;
        var normal = f[5] != "-" ? Tex(dir + f[5], true) : null;
        AssetDatabase.Refresh();
        var skin = Lit("pistol", Color.white, 0.4f, 0.5f, colour, normal);
        var root = new GameObject("pistol").transform;
        var model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(dir + "pistol.obj"), root);
        model.transform.localRotation = Quaternion.Euler(0, 90, 0);   // the muzzle is along -x as imported
        foreach (var r in model.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => skin).ToArray();
        var can = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        UnityEngine.Object.DestroyImmediate(can.GetComponent<Collider>());
        can.name = "suppressor";
        can.transform.SetParent(root, false);
        can.transform.localPosition = new Vector3(0, 0.077f, 0.21f);
        can.transform.localRotation = Quaternion.Euler(90, 0, 0);
        can.transform.localScale = new Vector3(0.034f, 0.078f, 0.034f);
        can.GetComponent<Renderer>().sharedMaterial = Lit("suppressor", new Color(0.03f, 0.03f, 0.035f), 0.8f, 0.45f);
        return root;
    }

    static AnimationClip[] ThrowClips()
    {
        const string file = "Assets/Private/Grenade_Throw.fbx";
        Humanoid(file);
        var mi = (ModelImporter)AssetImporter.GetAtPath(file);
        var takes = mi.defaultClipAnimations;
        foreach (var t in takes)
        {
            t.loopTime = false;
            t.lockRootRotation = t.lockRootHeightY = t.lockRootPositionXZ = true;
            t.keepOriginalOrientation = t.keepOriginalPositionXZ = false;
            t.keepOriginalPositionY = true;
            t.heightFromFeet = false;
        }
        mi.clipAnimations = takes;
        mi.SaveAndReimport();
        var c = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__"));
        Debug.Log("SHOT clip throw found=" + (c != null) + (c ? " human=" + c.humanMotion + " length=" + c.length : ""));
        if (!c || !c.humanMotion) throw new Exception("throw move not usable");
        return new[] { c };
    }

    // A library model made by scripts/glb2obj.py, scaled so its largest side is 'size' metres.
    // The returned object's origin is the model's middle, or the middle of its base if 'standing'.
    static readonly Dictionary<string, Material> made = new Dictionary<string, Material>();
    static Transform Model(string name, float size, bool standing)
    {
        const string dir = "Assets/Private/";
        var root = new GameObject(name).transform;
        var model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(dir + name + ".obj"), root);
        var skins = new System.Collections.Generic.Dictionary<string, Material>();
        foreach (var line in File.ReadAllLines(dir + name + ".txt"))
        {
            var f = line.Split(' ');
            float N(int i) => float.Parse(f[i], System.Globalization.CultureInfo.InvariantCulture);
            var colour = f[4] != "-" ? Tex(dir + f[4]) : null;
            var normal = f[5] != "-" ? Tex(dir + f[5], true) : null;
            // One material asset per name: making it again would destroy the one earlier copies are wearing.
            if (!made.TryGetValue(name + f[0], out var skin) || !skin)
                made[name + f[0]] = skin = Lit(name + f[0], new Color(N(1), N(2), N(3)), colour ? 0.3f : 0.6f, 0.45f, colour, normal);
            if (name == "redhouse" || name == "oldhouse" || name == "brickshop")
            {
                made[name + f[0]].SetFloat("_Metallic", 0); made[name + f[0]].SetFloat("_Smoothness", 0.15f);
            }
            if (name == "corolla" && !colour && (f[0] == "m2" || f[0] == "m3"))
            {   // white paint glares under the street lamps: a silver blue-grey instead
                var paint = made[name + f[0]];
                paint.SetColor("_BaseColor", new Color(0.36f, 0.41f, 0.49f));
                paint.SetFloat("_Metallic", 0.25f); paint.SetFloat("_Smoothness", 0.72f);
            }
            if (name == "brickshop" && colour)
            {   // too big for its share of the lamps: let the brick keep a little light of its own
                var brick = made[name + f[0]];
                brick.SetTexture("_EmissionMap", colour); brick.SetColor("_EmissionColor", new Color(0.16f, 0.13f, 0.11f));
                brick.EnableKeyword("_EMISSION"); brick.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            if (f.Length > 6 && N(6) < 0.99f) Glass(made[name + f[0]], N(6));
            if (name.StartsWith("palm") || name == "tree" || name == "bush")
            {
                var leaf = made[name + f[0]];
                leaf.SetFloat("_Metallic", 0); leaf.SetFloat("_Smoothness", 0.15f);
                leaf.SetFloat("_AlphaClip", 1); leaf.SetFloat("_Cutoff", 0.4f); leaf.SetFloat("_Cull", 0);
                leaf.EnableKeyword("_ALPHATEST_ON"); leaf.renderQueue = 2450;
            }
            skins[f[0]] = skin;
        }
        var parts = model.GetComponentsInChildren<Renderer>();
        foreach (var r in parts) r.sharedMaterials = r.sharedMaterials.Select(m => m && skins.TryGetValue(m.name, out var s) ? s : skins.Values.First()).ToArray();
        var b = parts[0].bounds;
        foreach (var r in parts) b.Encapsulate(r.bounds);
        float scale = size / Mathf.Max(b.size.x, b.size.y, b.size.z);
        model.transform.localScale *= scale;
        var centre = (b.center - (standing ? Vector3.up * b.extents.y : Vector3.zero)) * scale;
        model.transform.localPosition -= centre;
        Debug.Log("SHOT private model " + name + " size " + b.size * scale);
        return root;
    }

    static void Glass(Material m, float alpha)
    {
        var c = m.GetColor("_BaseColor"); c.a = Mathf.Min(alpha, 0.35f);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", 1); m.SetFloat("_SrcBlend", 5); m.SetFloat("_DstBlend", 10); m.SetFloat("_ZWrite", 0);
        m.SetFloat("_Metallic", 0); m.SetFloat("_Smoothness", 0.92f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
    }

    // The Corolla he drives: the body, and each wheel on its own pivot so it can roll and steer.
    static void Saloon(Vector3 at, float yaw)
    {
        var root = Model("corolla", 4.34f, true);
        var car = root.gameObject.AddComponent<Car>();
        var parts = root.GetComponentsInChildren<Renderer>();
        car.wheels = new Transform[4];
        string[] corners = { "wheel_FL", "wheel_FR", "wheel_RL", "wheel_RR" };
        for (int i = 0; i < 4; i++)
        {
            var mine = parts.Where(r => r.name.StartsWith(corners[i])).ToArray();
            if (mine.Length == 0) { Debug.LogWarning("SHOT car has no " + corners[i]); continue; }
            var b = mine[0].bounds; foreach (var r in mine) b.Encapsulate(r.bounds);
            var pivot = new GameObject(corners[i] + " pivot").transform;
            pivot.SetParent(root, false); pivot.position = b.center;
            foreach (var r in mine) r.transform.SetParent(pivot, true);
            car.wheels[i] = pivot;
        }
        var panel = parts.Where(r => r.name.StartsWith("door")).ToArray();
        if (panel.Length > 0)
        {
            var hinge = new GameObject("door hinge").transform;
            hinge.SetParent(root, false); hinge.position = new Vector3(-0.86f, 0.7f, 0.85f);
            foreach (var r in panel)
            {
                r.transform.SetParent(hinge, true);
                // A single skin: show it from inside too once it swings open.
                r.sharedMaterials = r.sharedMaterials.Select(m => { var two = new Material(m); two.SetFloat("_Cull", 0); two.doubleSidedGI = true; return two; }).ToArray();
            }
            car.door = hinge;
        }
        Debug.Log("SHOT saloon door parts " + panel.Length);
        var body = root.gameObject.AddComponent<BoxCollider>();
        body.center = new Vector3(0, 0.75f, 0); body.size = new Vector3(1.8f, 1.2f, 4.3f);
        var lamp = new GameObject("headlamps").AddComponent<Light>();
        lamp.transform.SetParent(root, false);
        lamp.transform.localPosition = new Vector3(0, 0.75f, 2.2f); lamp.transform.localRotation = Quaternion.Euler(6, 0, 0);
        lamp.type = LightType.Spot; lamp.spotAngle = 70; lamp.range = 24; lamp.intensity = 40; lamp.color = new Color(1f, 0.95f, 0.85f);
        lamp.enabled = false;
        car.lamp = lamp;
        root.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        foreach (var t in root.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        Debug.Log("SHOT saloon wheels " + car.wheels.Count(w => w));
    }

    // A soft, slightly ragged round sprite for fire, smoke and scorch marks.
    static Material Puff()
    {
        if (reuse) { var old = AssetDatabase.LoadAssetAtPath<Material>("Assets/Private/puff.mat"); if (old) return old; }
        const int n = 128;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x - n / 2f, y - n / 2f).magnitude / (n / 2f);
                float ragged = 0.55f + 0.9f * Mathf.PerlinNoise(x * 0.07f, y * 0.07f);
                float a = Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1 - d), 1.3f) * ragged * 1.4f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        t.SetPixels32(px); t.Apply();
        const string file = "Assets/Private/puff.png";
        File.WriteAllBytes(file, t.EncodeToPNG());
        AssetDatabase.ImportAsset(file);
        var ti = (TextureImporter)AssetImporter.GetAtPath(file);
        ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
        var m = new Material(Shader.Find("Night/Puff")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(file) };
        AssetDatabase.CreateAsset(m, "Assets/Private/puff.mat");
        return m;
    }

    const string Hero_ = "Assets/PH/people/Military_Male_01/Military_Male_01.fbx";

    static GameObject Hero(Vector3 feet)
    {
        const string name = "Military_Male_01";
        string dir = "Assets/PH/people/" + name, model = dir + "/" + name + ".fbx";
        var g = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
        g.name = "Player";
        foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.updateWhenOffscreen = true;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var key = mats[i] ? mats[i].name : "";
                var path = "Assets/PH/m_hero_" + key + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!m)
                {
                    string col = dir + "/" + key + "_color.tga";
                    if (!File.Exists(col)) col = dir + "/" + key + "_color_acu.tga";
                    // Darkened clothing for night work; the face keeps its colour.
                    var tint = key.Contains("head") ? Color.white : new Color(0.55f, 0.58f, 0.65f);
                    m = Lit("hero_" + key, tint, 0, 0.25f, Tex(col), Tex(dir + "/" + key + "_normal.tga", true));
                    Debug.Log("SHOT hero material " + key + " colour=" + File.Exists(col));
                }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        g.transform.position = feet;
        return g;
    }

    // Four copies frozen mid-move, to check the retargeted animations by eye.
    static void PoseSheet(Camera cam, AnimationClip[] clips)
    {
        var made = new List<GameObject>();
        var graphs = new List<UnityEngine.Playables.PlayableGraph>();
        int[] shown = { 0, 2, 4, 5 };
        AnimationMode.StartAnimationMode();
        for (int i = 0; i < shown.Length; i++)
        {
            var g = Hero(new Vector3(-2.4f + 1.6f * i, 0, 1.5f));
            g.transform.rotation = Quaternion.Euler(0, 130, 0);
            made.Add(g);
            var animator = g.GetComponent<Animator>();
            Debug.Log("SHOT hero avatar valid=" + (animator && animator.avatar && animator.avatar.isValid && animator.avatar.isHuman));
            var graph = UnityEngine.Playables.PlayableGraph.Create();
            var clip = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clips[shown[i]]);
            UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "o", animator).SetSourcePlayable(clip);
            AnimationMode.BeginSampling();
            AnimationMode.SamplePlayableGraph(graph, 0, clips[shown[i]].length * 0.3f);
            AnimationMode.EndSampling();
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Debug.Log("SHOT hero pose " + clips[shown[i]].name + " head=" + head.position.y.ToString("F2") + " foot=" + foot.position.y.ToString("F2"));
            graphs.Add(graph);
        }
        var pos = cam.transform.position; var rot = cam.transform.rotation; var fov = cam.fieldOfView;
        cam.transform.position = new Vector3(0, 1.3f, -3.2f); cam.transform.rotation = Quaternion.Euler(5, 0, 0); cam.fieldOfView = 50;
        Snap(cam, "street_poses", 3);
        cam.transform.position = pos; cam.transform.rotation = rot; cam.fieldOfView = fov;
        AnimationMode.StopAnimationMode();
        foreach (var g in graphs) g.Destroy();
        foreach (var g in made) UnityEngine.Object.DestroyImmediate(g);
    }

    // Push a test body at solid things and report where it stops.
    static void PushTest(params (string what, Vector3 from, Vector3 to)[] cases)
    {
        var g = new GameObject("probe body");
        var c = g.AddComponent<CharacterController>();
        c.height = 1.8f; c.radius = 0.3f; c.center = Vector3.up * 0.9f;
        void Push(string what, Vector3 from, Vector3 to)
        {
            c.enabled = false; g.transform.position = from; c.enabled = true;
            Physics.SyncTransforms();
            var step = (to - from).normalized * 0.05f;
            for (int i = 0; i < Mathf.CeilToInt((to - from).magnitude / 0.05f); i++) c.Move(step + Vector3.down * 0.02f);
            var left = to - g.transform.position; left.y = 0;
            Debug.Log("SHOT collide " + what + " blocked=" + (left.magnitude > 0.2f) + " stoppedAt=" + g.transform.position.ToString("F2"));
        }
        foreach (var t in cases) Push(t.what, t.from, t.to);
        UnityEngine.Object.DestroyImmediate(g);
    }

    static void Snap(Camera cam, string name, int frames)
    {
        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt;
        for (int i = 0; i < frames; i++) cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        File.WriteAllBytes("/out/" + name + ".png", tex.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Debug.Log("SHOT saved " + name);
    }

    static UniversalRendererData Renderer_() => AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Renderer.asset");

    static bool AddFeature(string match)
    {
        var type = TypeCache.GetTypesDerivedFrom<ScriptableRendererFeature>().FirstOrDefault(x => !x.IsAbstract && x.Name.Contains(match));
        if (type == null) { Debug.Log("SHOT no renderer feature like " + match); return false; }
        var data = Renderer_();
        var f = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
        f.name = type.Name;
        AssetDatabase.AddObjectToAsset(f, data);
        data.rendererFeatures.Add(f);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out string _, out long id);
        var so = new SerializedObject(data); so.Update();
        var map = so.FindProperty("m_RendererFeatureMap");
        if (map != null) { map.arraySize = data.rendererFeatures.Count; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id; so.ApplyModifiedProperties(); }
        data.SetDirty(); EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
        Debug.Log("SHOT added feature " + type.FullName);
        return true;
    }

    public static void Setup()
    {
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64, new[] { GraphicsDeviceType.Vulkan });
        var data = ScriptableObject.CreateInstance<UniversalRendererData>();
        data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
        AssetDatabase.CreateAsset(data, "Assets/Renderer.asset");
        data.renderingMode = RenderingMode.ForwardPlus;
        var rp = UniversalRenderPipelineAsset.Create(data);
        AssetDatabase.CreateAsset(rp, "Assets/URP.asset");
        var so = new SerializedObject(rp);
        void Set(string n, int v) { var p = so.FindProperty(n); if (p == null) { Debug.Log("SHOT no field " + n); return; }
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v != 0; else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = v; else p.intValue = v; }
        Set("m_SupportsHDR", 1); Set("m_MSAA", Web ? 2 : 4); Set("m_ShadowDistance", Web ? 36 : 70); Set("m_ShadowCascadeCount", Web ? 2 : 4);
        Set("m_AdditionalLightShadowsSupported", 1); Set("m_AdditionalLightsShadowmapResolution", Web ? 1024 : 2048);
        Set("m_MainLightShadowmapResolution", Web ? 2048 : 4096); Set("m_SoftShadowsSupported", 1);
        so.ApplyModifiedProperties();
        GraphicsSettings.defaultRenderPipeline = rp;
        QualitySettings.renderPipeline = rp;
        var project = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
        var input = project.FindProperty("activeInputHandler");
        if (input != null) { input.intValue = 0; project.ApplyModifiedPropertiesWithoutUndo(); }
        AssetDatabase.SaveAssets();
        if (!Web) UnityEditor.Rendering.EditorGraphicsSettings.defaultMeshBufferTarget = UnityEditor.Rendering.DefaultMeshBufferTarget.Raw;
        AssetDatabase.SaveAssets();
        Debug.Log("SHOT setting meshBufferTarget=" + UnityEditor.Rendering.EditorGraphicsSettings.defaultMeshBufferTarget);
        Debug.Log("SHOT setup done");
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
        var glass = Lit("glass", new Color(0.5f, 0.58f, 0.66f), 0.92f, 0.96f);
        var frame = Lit("frame", new Color(0.07f, 0.09f, 0.08f), 0.1f, 0.45f);
        var trim = Lit("trim", new Color(0.55f, 0.53f, 0.48f), 0, 0.25f);
        var paint = Lit("paint", new Color(0.75f, 0.74f, 0.68f), 0, 0.35f);
        var yellow = Lit("yellow", new Color(0.8f, 0.55f, 0.05f), 0, 0.35f);
        awningA = Lit("awningA", new Color(0.35f, 0.05f, 0.04f), 0, 0.2f);
        awningB = Lit("awningB", new Color(0.05f, 0.2f, 0.14f), 0, 0.2f);
        metalBox = Lit("metalbox", new Color(0.3f, 0.31f, 0.32f), 0.7f, 0.45f);
        grime = Lit("grime", new Color(0.09f, 0.075f, 0.06f), 0, 0.1f);
        lit = Lit("litwindow", new Color(0.2f, 0.14f, 0.07f), 0, 0.6f);
        lit.EnableKeyword("_EMISSION"); lit.SetColor("_EmissionColor", new Color(0.9f, 0.62f, 0.3f) * 0.7f);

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
        Props("car", new Vector3(-2.6f, 0f, 13f), 0);

        Person("Male_Adult_12", "m_idle", 1.5f, new Vector3(-5.9f, 0.15f, 3.2f), 140);
        Person("Female_Adult_01", "f_idle", 3.0f, new Vector3(-6.6f, 0.15f, 2.4f), 40);
        Person("Male_Adult_17", "m_walk", 0.4f, new Vector3(0.2f, 0f, 6.4f), 90);
        Person("Female_Adult_07", "f_walk", 0.7f, new Vector3(-6.5f, 0.15f, 11f), 180);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 2.2f;
        sun.color = new Color(1f, 0.89f, 0.72f);
        sun.shadows = LightShadows.Soft;
        sun.lightmapBakeType = LightmapBakeType.Mixed;
        sun.transform.rotation = Quaternion.Euler(34, -48, 0);

        const string hdri = "Assets/PH/sky/sky.hdr";
        var imp = (TextureImporter)AssetImporter.GetAtPath(hdri);
        imp.textureShape = TextureImporterShape.TextureCube; imp.maxTextureSize = 2048; imp.SaveAndReimport();
        var skyMat = new Material(Shader.Find("Skybox/Cubemap"));
        skyMat.SetTexture("_Tex", AssetDatabase.LoadAssetAtPath<Cubemap>(hdri));
        AssetDatabase.CreateAsset(skyMat, "Assets/PH/skybox.mat");
        RenderSettings.skybox = skyMat;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.006f; RenderSettings.fogColor = new Color(0.66f, 0.72f, 0.78f);
        DynamicGI.UpdateEnvironment();

        var probe = new GameObject("Probe").AddComponent<ReflectionProbe>();
        probe.transform.position = new Vector3(0, 3, 8);
        probe.size = new Vector3(60, 30, 80); probe.boxProjection = true; probe.resolution = 512;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, "Assets/PH/volume.asset");
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        Add<Bloom>().intensity.Override(0.25f);
        var grade = Add<ColorAdjustments>(); grade.postExposure.Override(0.25f); grade.contrast.Override(8f);
        Add<Vignette>().intensity.Override(0.2f);
        AssetDatabase.SaveAssets();
        var vol = new GameObject("Volume").AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        if (!Web) AddFeature("ScreenSpaceAmbientOcclusion");

        var cam = new GameObject("Cam").AddComponent<Camera>();
        var cd = cam.GetUniversalAdditionalCameraData();
        cd.renderPostProcessing = true;
        cam.allowHDR = true;
        cam.transform.position = new Vector3(2.2f, 2.3f, -6.5f);
        cam.transform.rotation = Quaternion.Euler(-3, -17, 0);
        cam.fieldOfView = 55;

        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            if (!Web && mf.sharedMesh) { mf.sharedMesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw; mf.sharedMesh.indexBufferTarget |= GraphicsBuffer.Target.Raw; }

        Snap(cam, "street_urp", 6);

        try
        {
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
            bool ok = Lightmapping.Bake();
            Debug.Log("SHOT bake ok=" + ok + " maps=" + LightmapSettings.lightmaps.Length);
            if (ok)
            {
                Snap(cam, "street_urp_baked", 6);
                cam.transform.position = new Vector3(-2.8f, 1.6f, -0.6f);
                cam.transform.rotation = Quaternion.Euler(3, -42, 0);
                cam.fieldOfView = 45;
                Snap(cam, "street_urp_people", 6);
            }
        }
        catch (Exception e) { Debug.Log("SHOT bake failed: " + e.Message); }

        // Invisible walls at the edge of the play area.
        void Edge(Vector3 at, Vector3 size) { var e = new GameObject("edge"); e.transform.position = at; e.AddComponent<BoxCollider>().size = size; }
        Edge(new Vector3(-9.1f, 3, 15), new Vector3(1, 6, 56));
        Edge(new Vector3(30.5f, 3, 15), new Vector3(1, 6, 56));
        Edge(new Vector3(10, 3, -12.5f), new Vector3(42, 6, 1));
        Edge(new Vector3(10, 3, 42.2f), new Vector3(42, 6, 1));

        var clips = PlayerClips();
        Humanoid("Assets/PH/people/Military_Male_01/Military_Male_01.fbx");
        PushTest(
            ("building", new Vector3(-6f, 0.2f, 14.5f), new Vector3(-10f, 0.2f, 14.5f)),
            ("car", new Vector3(0.5f, 0.05f, 13f), new Vector3(-4.5f, 0.05f, 13f)),
            ("open road (should pass)", new Vector3(1f, 0.05f, -2f), new Vector3(1f, 0.05f, 4f)));
        PoseSheet(cam, clips);

        if (Web) BuildWeb(scene, cam, clips);
    }

    static GameObject AddPlayer(Camera cam, AnimationClip[] clips, Vector3 feet)
    {
        cam.targetTexture = null;
        cam.gameObject.tag = "MainCamera";
        cam.nearClipPlane = 0.1f;
        var hero = Hero(feet);
        hero.layer = 2;   // Ignore Raycast: the camera and head-room checks skip the player
        var body = hero.AddComponent<CharacterController>();
        body.height = 1.8f; body.radius = 0.3f; body.center = Vector3.up * 0.9f; body.stepOffset = 0.3f; body.skinWidth = 0.03f;
        var player = hero.AddComponent<Player>();
        hero.GetComponent<Animator>().applyRootMotion = false;
        player.cam = cam; player.clips = clips;
        player.legs = BakeGait(clips, new[] { 0, 1, 2, 3, 4, 5, clips.Length - 3, clips.Length - 2, clips.Length - 1 }, hero.GetComponent<Animator>());
        cam.fieldOfView = 55;
        cam.transform.position = feet + new Vector3(0.35f, 2f, -3.2f);
        cam.transform.rotation = Quaternion.Euler(12, 0, 0);
        return hero;
    }

    static void Publish(UnityEngine.SceneManagement.Scene scene, string path, string title)
    {
        EditorSceneManager.SaveScene(scene, path);
        if (Android) { PublishApk(title, path); return; }
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;   // GitHub Pages sends no Content-Encoding header
        EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;   // phone GPUs
        PlayerSettings.productName = title;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { path }, locationPathName = "/out/web",
            target = BuildTarget.WebGL, options = BuildOptions.None
        });
        Debug.Log("SHOT build " + report.summary.result + " size " + report.summary.totalSize + " errors " + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    // The installable app: 64-bit, landscape, everything inside so it plays with no network.
    static void PublishApk(string title, params string[] scenes)
    {
        var android = UnityEditor.Build.NamedBuildTarget.Android;
        PlayerSettings.productName = title;
        PlayerSettings.companyName = "richid";
        PlayerSettings.SetApplicationIdentifier(android, "com.richid.nightvilla");
        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Minimal);
        PlayerSettings.stripEngineCode = false;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
        int number = int.TryParse(Environment.GetEnvironmentVariable("BUILD_NUMBER"), out var n) ? n : 1;
        PlayerSettings.bundleVersion = "0." + number;
        PlayerSettings.Android.bundleVersionCode = number;
        // The same key every time, so a new build installs over the old one.
        var key = Environment.GetEnvironmentVariable("KEYSTORE");
        if (!string.IsNullOrEmpty(key) && File.Exists(key))
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = key;
            PlayerSettings.Android.keystorePass = PlayerSettings.Android.keyaliasPass = "android";
            PlayerSettings.Android.keyaliasName = "game";
        }
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        EditorUserBuildSettings.buildAppBundle = false;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes, locationPathName = "/out/NightVilla.apk",
            target = BuildTarget.Android, options = BuildOptions.CompressWithLz4HC
        });
        Debug.Log("SHOT build " + report.summary.result + " size " + report.summary.totalSize + " errors " + report.summary.totalErrors);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    static void BuildWeb(UnityEngine.SceneManagement.Scene scene, Camera cam, AnimationClip[] clips)
    {
        AddPlayer(cam, clips, new Vector3(0.5f, 0.02f, -3f));
        Publish(scene, "Assets/PH/street.unity", "Street");
    }
}

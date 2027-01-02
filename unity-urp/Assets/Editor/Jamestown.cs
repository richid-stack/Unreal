using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Step 3: the shore at Jamestown, Accra, at night: painted canoes on the sand, the red-and-white
// lighthouse, the old fort, shacks and nets, and a man to be got out of a canoe before the tide.
public static partial class UrpStreet
{
    const float SeaY = -0.12f, ShoreZ = 9, SlopeFrom = 8, SlopeTo = 26, SeaFloor = -2.2f;
    static System.Random rnd;
    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

    // For the browser: the shore on its own, as a page of its own.
    public static void RenderHarbour()
    {
        ShaderUtil.allowAsyncCompilation = false;
        AssetDatabase.Refresh();
        Icons();
        var path = BuildHarbour();
        var scene = EditorSceneManager.OpenScene(path);
        Publish(scene, path, "Night Villa - Jamestown");
    }

    static Mesh Keep(Mesh mesh)
    {
        mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        if (!Web) { mesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw; mesh.indexBufferTarget |= GraphicsBuffer.Target.Raw; }
        AssetDatabase.CreateAsset(mesh, "Assets/PH/shape" + (meshId++) + ".asset");
        return mesh;
    }

    static GameObject Shape(string name, Mesh mesh, Material m, Vector3 at, Transform parent = null, bool solid = false)
    {
        var g = new GameObject(name);
        if (parent) g.transform.SetParent(parent, false);
        g.transform.localPosition = at;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
        if (solid) g.AddComponent<MeshCollider>().sharedMesh = mesh;
        return g;
    }

    // A surface made row by row: `point(i, j)` gives each corner; `flip` turns it to face the other way.
    static Mesh Sheet(int across, int down, Func<int, int, Vector3> point, Func<int, int, Vector2> uv, bool flip = false)
    {
        var v = new Vector3[(across + 1) * (down + 1)];
        var u = new Vector2[v.Length];
        var t = new List<int>();
        for (int j = 0; j <= down; j++)
            for (int i = 0; i <= across; i++)
            {
                v[j * (across + 1) + i] = point(i, j);
                u[j * (across + 1) + i] = uv(i, j);
                if (i == across || j == down) continue;
                int a = j * (across + 1) + i, b = a + 1, c = a + across + 1, d = c + 1;
                t.AddRange(flip ? new[] { a, b, c, b, d, c } : new[] { a, c, b, b, c, d });
            }
        var mesh = new Mesh { vertices = v, uv = u, triangles = t.ToArray() };
        return mesh;
    }

    // A ring-shaped wall from radius r0 at the bottom to r1 at the top.
    static Mesh Tube(float r0, float r1, float height, int sides = 24) => Keep(Sheet(sides, 1,
        (i, j) => { float a = i * Mathf.PI * 2 / sides, r = j == 0 ? r0 : r1; return new Vector3(Mathf.Cos(a) * r, j * height, Mathf.Sin(a) * r); },
        (i, j) => new Vector2(i * 6f / sides, j * height / 2)));

    static Material Painted(string name, int w, int h, Func<int, int, Color> pixel, float smooth, bool cut = false)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, !cut);   // small copies of a net would lose its cords
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) t.SetPixel(x, y, pixel(x, y));
        t.Apply();
        AssetDatabase.CreateAsset(t, "Assets/PH/t_" + name + ".asset");
        var m = Lit(name, Color.white, 0, smooth, t);
        if (cut)
        {
            m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.5f); m.SetFloat("_Cull", 0);
            m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = 2450;
        }
        return m;
    }

    static Material ink;
    static Material Ink(Font font)
    {
        if (ink) return ink;
        ink = new Material(Shader.Find("Night/Words")) { mainTexture = font.material.mainTexture };
        AssetDatabase.CreateAsset(ink, "Assets/PH/m_ink.mat");
        return ink;
    }

    static void Words(string words, Vector3 at, float yaw, float size, Color c, Transform parent)
    {
        var font = Resources.Load<Font>("UI/rajdhani");
        var t = new GameObject("words " + words).AddComponent<TextMesh>();
        t.font = font; t.text = words; t.fontSize = 64; t.anchor = TextAnchor.MiddleCenter; t.color = c;
        t.GetComponent<MeshRenderer>().sharedMaterial = Ink(font);
        t.characterSize = size;
        t.transform.SetParent(parent, false);
        t.transform.localPosition = at;
        t.transform.localRotation = Quaternion.Euler(0, yaw, 0);
    }

    // A dug-out fishing canoe: long, deep, both ends swept up, painted in bands, its name on each side.
    static Transform Canoe(string name, Vector3 at, float yaw, float length, Color band, Color trim, Material wood, int number)
    {
        var root = new GameObject("canoe " + name).transform;
        float half = length / 2, beam = 0.78f;
        float Width(float s) => beam * Mathf.Pow(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Abs(s), 2.4f)), 0.75f) + 0.03f;
        float Keel(float s) => 0.5f * Mathf.Pow(Mathf.Abs(s), 3.5f);
        float Rim(float s) => 0.78f + 0.65f * Mathf.Pow(Mathf.Abs(s), 3);
        const int across = 16, down = 28;
        // Round the section from one rim, down under the keel, up to the other.
        Vector3 Point(int i, int j, float inset, float floor)
        {
            float s = j * 2f / down - 1, a = i * Mathf.PI / across;
            float x = Mathf.Cos(a), deep = Mathf.Pow(Mathf.Max(0, Mathf.Sin(a)), 0.6f);
            float top = Rim(s), bottom = Mathf.Min(top - 0.05f, Keel(s) + floor);
            return new Vector3(x * Mathf.Max(0.01f, Width(s) - inset), top - (top - bottom) * deep, s * half);
        }
        Vector2 Uv(int i, int j) => new Vector2(j / (float)down, 1 - Mathf.Pow(Mathf.Max(0, Mathf.Sin(i * Mathf.PI / across)), 0.6f));
        var dark = new Color(0.05f, 0.04f, 0.035f);
        var paint = Painted("canoe" + number, 512, 64, (x, y) =>
        {
            float v = y / 63f, grain = 0.82f + 0.3f * Mathf.PerlinNoise(x * 0.03f + number, y * 0.3f);
            Color c = v > 0.9f ? trim : v > 0.62f ? band : v > 0.55f ? trim : v > 0.47f ? Color.white * 0.75f : dark * 2.2f;
            if (v <= 0.9f && v > 0.62f && (x / 18 + y / 6) % 7 == 0) c = trim;   // painted diamonds
            if (Mathf.PerlinNoise(x * 0.09f, y * 0.12f + number) > 0.72f) c *= 0.6f;   // worn paint
            c *= grain; c.a = 1; return c;
        }, 0.25f);
        Shape("hull", Keep(Sheet(across, down, (i, j) => Point(i, j, 0, 0), Uv)), paint, Vector3.zero, root, true);
        Shape("inside", Keep(Sheet(across, down, (i, j) => Point(i, j, 0.08f, 0.28f), (i, j) => new Vector2(j * length / down, i / 6f), true)), wood, Vector3.zero, root, true);
        foreach (var side in new[] { 0, across })
            Shape("rim", Keep(Sheet(1, down, (i, j) => Point(side, j, i * 0.09f, 0) + Vector3.up * 0.012f,
                (i, j) => new Vector2(i * 0.1f, j * length / down), side != 0)), wood, Vector3.zero, root);
        foreach (var s in new[] { -1f, 1f })
        {
            var stem = Box(Vector3.zero, new Vector3(0.11f, Rim(1) - Keel(1) + 0.16f, 0.14f), wood, 1);
            stem.transform.SetParent(root, false);
            stem.transform.localPosition = new Vector3(0, (Rim(1) + Keel(1)) / 2 + 0.06f, s * (half - 0.04f));
            GameObjectUtility.SetStaticEditorFlags(stem, 0);
        }
        foreach (var s in new[] { -0.55f, -0.18f, 0.42f })
        {
            var plank = Box(Vector3.zero, new Vector3(Width(s) * 1.9f, 0.06f, 0.24f), wood, 1);
            plank.transform.SetParent(root, false);
            plank.transform.localPosition = new Vector3(0, Rim(s) - 0.17f, s * half);
            GameObjectUtility.SetStaticEditorFlags(plank, 0);
        }
        var letters = band.grayscale > 0.55f ? Color.black : Color.white;
        foreach (var side in new[] { -1f, 1f })
            Words(name, new Vector3(side * (Width(0.05f) * 0.96f + 0.035f), 0.56f, 0.2f), -90 * side, 0.036f, letters, root);
        root.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        return root;
    }

    static void Flag(Transform canoe, Vector3 foot, Material pole, Material cloth)
    {
        var stick = Box(Vector3.zero, new Vector3(0.05f, 2.2f, 0.05f), pole, 1);
        stick.transform.SetParent(canoe, false); stick.transform.localPosition = foot + Vector3.up * 1.1f;
        GameObjectUtility.SetStaticEditorFlags(stick, 0);
        var flag = Shape("flag", Keep(Sheet(8, 3, (i, j) => new Vector3(Mathf.Sin(i * 0.9f) * 0.06f * i / 8f, j * 0.17f, -i * 0.1f),
            (i, j) => new Vector2(i / 8f, j / 3f))), cloth, Vector3.zero, canoe);
        flag.transform.localPosition = foot + Vector3.up * 1.62f;
        flag.AddComponent<Bob>().height = 0.01f;
    }

    static void Rock(Vector3 at, Vector3 size, Material m)
    {
        float seed = R(0, 100);
        var mesh = Keep(Sheet(14, 9, (i, j) =>
        {
            float a = (i % 14) * Mathf.PI * 2 / 14, b = j * Mathf.PI / 9 - Mathf.PI / 2;
            var p = new Vector3(Mathf.Cos(b) * Mathf.Cos(a), Mathf.Sin(b), Mathf.Cos(b) * Mathf.Sin(a));
            float bump = 0.65f + 0.75f * Mathf.PerlinNoise(p.x * 1.7f + seed + p.y, p.z * 1.7f + seed);
            return Vector3.Scale(p * bump, size / 2);
        }, (i, j) => new Vector2(i * size.x / 7f, j * size.y / 4f)));
        Shape("rock", mesh, m, at, null, true);
    }

    // A net hung between two poles, sagging in the middle.
    static void Net(Vector3 a, Vector3 b, Material mesh, Material pole)
    {
        foreach (var p in new[] { a, b }) Box(p + Vector3.up * 0.9f, new Vector3(0.1f, 1.8f, 0.1f), pole, 1);
        float wide = Vector3.Distance(a, b);
        Shape("net", Keep(Sheet(16, 6, (i, j) =>
        {
            float s = i / 16f, sag = Mathf.Sin(s * Mathf.PI);
            return Vector3.Lerp(a, b, s) + new Vector3(Mathf.Sin(i * 2.1f) * 0.05f, 1.7f - sag * 0.25f - j / 6f * (0.5f + 0.9f * sag), 0.12f * sag * Mathf.Sin(j * 1.3f));
        }, (i, j) => new Vector2(i / 16f * wide * 2, j / 6f * 2.6f))), mesh, Vector3.zero);
    }

    // Planks and roofing sheets, open at the front.
    static void Shack(Vector3 at, float yaw, float w, float d, Material wall, Material roof, Material wood, Material lampGlow, bool lit)
    {
        var root = new GameObject("shack").transform;
        root.position = at;
        void Part(Vector3 c, Vector3 s, Material m, float tilt = 0)
        {
            var b = Box(at + c, s, m, 1.6f);
            if (tilt != 0) b.transform.rotation = Quaternion.Euler(tilt, 0, 0);
            b.transform.SetParent(root, true);
        }
        Part(new Vector3(0, 1.15f, -d / 2), new Vector3(w, 2.3f, 0.08f), wall);
        foreach (var s in new[] { -1f, 1f })
        {
            Part(new Vector3(s * w / 2, 1.15f, 0), new Vector3(0.08f, 2.3f, d), wall);
            Part(new Vector3(s * (w / 2 - 0.08f), 1.2f, d / 2 + 0.3f), new Vector3(0.11f, 2.4f, 0.11f), wood);
        }
        Part(new Vector3(0, 2.46f, 0.2f), new Vector3(w + 0.4f, 0.06f, d + 1), roof, 6);
        Part(new Vector3(-w * 0.2f, 0.45f, -d / 2 + 0.45f), new Vector3(w * 0.45f, 0.08f, 0.6f), wood);
        if (lit)
        {
            Box(at + new Vector3(0, 2.1f, 0), new Vector3(0.14f, 0.2f, 0.14f), lampGlow).transform.SetParent(root, true);
            var l = Lamp(at + new Vector3(0, 1.95f, 0.2f), new Color(1f, 0.66f, 0.32f), 2.6f, 7);
            l.transform.SetParent(root, true);
        }
        root.rotation = Quaternion.Euler(0, yaw, 0);
    }

    static void Smoke(Vector3 at, Material puff)
    {
        var p = new GameObject("smoke").AddComponent<ParticleSystem>();
        p.transform.position = at;
        var main = p.main;
        main.startLifetime = 6; main.startSpeed = 0.1f; main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
        main.startColor = new Color(0.45f, 0.47f, 0.52f, 0.16f); main.maxParticles = 40; main.prewarm = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var rate = p.emission; rate.rateOverTime = 4;
        var shape = p.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.1f;
        var rise = p.velocityOverLifetime; rise.enabled = true;
        rise.x = new ParticleSystem.MinMaxCurve(0.18f, 0.18f); rise.y = new ParticleSystem.MinMaxCurve(0.45f, 0.45f); rise.z = new ParticleSystem.MinMaxCurve(0, 0);
        var grow = p.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 3));
        var fade = p.colorOverLifetime; fade.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                  new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0, 1) });
        fade.color = g;
        p.GetComponent<ParticleSystemRenderer>().sharedMaterial = puff;
    }

    static void Lighthouse(Vector3 foot, Material white, Material red, Material dark, Material glow)
    {
        var root = new GameObject("lighthouse").transform;
        root.position = foot;
        const int bands = 7;
        const float each = 2.6f;
        for (int i = 0; i < bands; i++)
            Shape("band", Tube(Mathf.Lerp(2.4f, 1.5f, i / (float)bands), Mathf.Lerp(2.4f, 1.5f, (i + 1) / (float)bands), each), i % 2 == 0 ? red : white, Vector3.up * i * each, root);
        float top = bands * each;
        Shape("gallery", Tube(2.1f, 2.1f, 0.25f), dark, Vector3.up * top, root);
        Shape("gallery floor", Tube(2.1f, 0.01f, 0.01f), dark, Vector3.up * (top + 0.25f), root);
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI / 6;
            Box(foot + new Vector3(Mathf.Cos(a) * 2, top + 0.75f, Mathf.Sin(a) * 2), new Vector3(0.07f, 1, 0.07f), dark).transform.SetParent(root, true);
        }
        Shape("lantern", Tube(0.95f, 0.95f, 1.5f), glow, Vector3.up * (top + 0.25f), root);
        Shape("cap", Tube(1.35f, 0.05f, 1.1f), red, Vector3.up * (top + 1.75f), root);
        var body = new GameObject("lighthouse solid").AddComponent<CapsuleCollider>();
        body.transform.position = foot + Vector3.up * 5; body.radius = 2.4f; body.height = 16;
        // Windows up the side facing the beach.
        foreach (var y in new[] { 4f, 9.2f, 14.4f }) Box(foot + new Vector3(-Mathf.Lerp(2.4f, 1.5f, y / top), y, 0), new Vector3(0.1f, 0.8f, 0.5f), glow);
        // Two beams, turning.
        var turn = new GameObject("beams").transform;
        turn.SetParent(root, false); turn.localPosition = Vector3.up * (top + 1);
        turn.gameObject.AddComponent<Spin>();
        var air = new Material(Shader.Find("Night/Beam"));
        AssetDatabase.CreateAsset(air, "Assets/PH/m_beam.mat");
        var cone = Keep(Sheet(16, 6, (i, j) => { float a = i * Mathf.PI / 8, s = j / 6f, r = 0.5f + 2.6f * s; return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r - s * 2.5f, 0.8f + 38 * s); },
            (i, j) => new Vector2(j / 6f, i / 16f)));
        foreach (var yaw in new[] { 0f, 180f })
        {
            var beam = Shape("beam", cone, air, Vector3.zero, turn);
            beam.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var l = new GameObject("beam light").AddComponent<Light>();
            l.transform.SetParent(beam.transform, false);
            l.transform.localRotation = Quaternion.Euler(32, 0, 0);
            l.type = LightType.Spot; l.spotAngle = 22; l.innerSpotAngle = 8; l.range = 60; l.intensity = 90;
            l.color = new Color(1f, 0.93f, 0.78f); l.shadows = LightShadows.None;
        }
    }

    // Turn a bone so that the next joint along lies in the wanted direction.
    static void PointBone(Transform bone, Transform next, Vector3 want) =>
        bone.rotation = Quaternion.FromToRotation(next.position - bone.position, want) * bone.rotation;

    // Several turns of rope round something: `axis` runs through the loops, `wide` is the longer way across.
    static void Binding(Transform parent, Vector3 at, Vector3 axis, Vector3 wide, float a, float b, int turns, Material rope)
    {
        axis.Normalize();
        wide = Vector3.ProjectOnPlane(wide, axis).normalized;
        var thin = Vector3.Cross(axis, wide);
        const float cord = 0.012f;
        var mesh = Keep(Sheet(24, 6, (i, j) =>
        {
            float t = i * Mathf.PI / 12, u = j * Mathf.PI / 3;
            var outward = wide * Mathf.Cos(t) + thin * Mathf.Sin(t);
            return wide * (a * Mathf.Cos(t)) + thin * (b * Mathf.Sin(t)) + (outward * Mathf.Cos(u) + axis * Mathf.Sin(u)) * cord;
        }, (i, j) => new Vector2(i / 3f, j / 6f)));
        for (int k = 0; k < turns; k++)
        {
            var loop = Shape("turn", mesh, rope, Vector3.zero);
            loop.transform.position = at + axis * ((k - (turns - 1) / 2f) * cord * 2.1f);
            loop.transform.SetParent(parent, true);
        }
    }

    // On his side in the bottom of the canoe: wrists tied behind him, ankles and knees roped, gagged.
    static void Truss(Animator man, Transform canoe, Transform ties, Material rope, Material cloth)
    {
        Transform B(HumanBodyBones b) => man.GetBoneTransform(b);
        Vector3 head = canoe.forward, front = canoe.right, up = canoe.up;
        man.transform.rotation = Quaternion.LookRotation(front, head);
        // Set his hips on the floor of the hull.
        man.transform.position += canoe.TransformPoint(new Vector3(0.05f, 0.5f, 0.5f)) - B(HumanBodyBones.Hips).position;

        // Legs drawn up a little, together.
        foreach (var (thigh, shin, foot, side) in new[] {
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 1f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, -1f) })
        {
            var knee = B(HumanBodyBones.Hips).position - head * 0.34f + front * 0.25f + up * (-side * 0.055f);
            PointBone(B(thigh), B(shin), knee - B(thigh).position);
            var ankle = B(HumanBodyBones.Hips).position - head * 0.72f + front * 0.03f + up * (-side * 0.045f - 0.03f);
            PointBone(B(shin), B(foot), ankle - B(shin).position);
        }
        // Curled forward, and his face turned back over his shoulder towards whoever comes.
        B(HumanBodyBones.Spine).rotation = Quaternion.AngleAxis(12, up) * B(HumanBodyBones.Spine).rotation;
        var neck = B(HumanBodyBones.Head);
        neck.rotation = Quaternion.AngleAxis(65, head) * neck.rotation;

        // Arms pulled behind his back, wrists crossed.
        var small = Vector3.Lerp(B(HumanBodyBones.Hips).position, B(HumanBodyBones.Spine).position, 0.6f) - front * 0.19f;
        foreach (var (top, mid, hand, side) in new[] {
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 1f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, -1f) })
        {
            var shoulder = B(top).position;
            float reach = Vector3.Distance(shoulder, B(mid).position), fore = Vector3.Distance(B(mid).position, B(hand).position);
            var wrist = small + up * (-side * 0.025f) + head * (side * 0.015f);
            // Where the elbow must be so both lengths fit, bent out to the back.
            var to = wrist - shoulder; float d = Mathf.Min(to.magnitude, reach + fore - 0.005f);
            float along = (reach * reach - fore * fore + d * d) / (2 * d), off = Mathf.Sqrt(Mathf.Max(0, reach * reach - along * along));
            var bend = Vector3.ProjectOnPlane(-front - up * side * 0.5f, to).normalized;
            var elbow = shoulder + to.normalized * along + bend * off;
            PointBone(B(top), B(mid), elbow - shoulder);
            PointBone(B(mid), B(hand), wrist - B(mid).position);
        }

        void Pair(HumanBodyBones l, HumanBodyBones r, HumanBodyBones from, float thick, int turns)
        {
            Vector3 p = B(l).position, q = B(r).position, mid = (p + q) / 2;
            var axis = mid - (B(from).position);
            Binding(ties, mid, axis, q - p, Vector3.Distance(p, q) / 2 + thick, thick, turns, rope);
        }
        Pair(HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftLowerArm, 0.048f, 4);
        Pair(HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerLeg, 0.074f, 5);
        Pair(HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftUpperLeg, 0.084f, 3);
        // Round his chest, pinning his arms.
        var chest = B(HumanBodyBones.Chest) ? B(HumanBodyBones.Chest) : B(HumanBodyBones.Spine);
        Binding(ties, chest.position + head * 0.05f, head, up, 0.215f, 0.17f, 3, rope);
        // A strip of cloth across his mouth.
        var face = B(HumanBodyBones.Head);
        var gaze = Quaternion.AngleAxis(65, head) * front;
        var crown = (face.position - B(HumanBodyBones.Neck).position).normalized;
        // One flat band, knotted at the back.
        var mouth = face.position + crown * 0.045f + gaze * 0.015f;
        var ear = Vector3.Cross(crown, gaze).normalized;
        var look = Vector3.ProjectOnPlane(gaze, crown).normalized;
        var band = Shape("gag", Keep(Sheet(28, 1, (i, j) =>
        {
            float t = i * Mathf.PI / 14;
            return look * (0.104f * Mathf.Cos(t)) + ear * (0.083f * Mathf.Sin(t)) + crown * ((j - 0.5f) * 0.045f);
        }, (i, j) => new Vector2(i / 7f, j))), cloth, Vector3.zero);
        band.transform.position = mouth; band.transform.SetParent(ties, true);
        var knot = Box(mouth - look * 0.108f, Vector3.one * 0.035f, cloth, 1);
        UnityEngine.Object.DestroyImmediate(knot.GetComponent<Collider>());
        GameObjectUtility.SetStaticEditorFlags(knot, 0);
        knot.transform.SetParent(ties, true);
        // A line from his ankles to the thwart, so he cannot roll over the side.
        var feet = (B(HumanBodyBones.LeftFoot).position + B(HumanBodyBones.RightFoot).position) / 2;
        var post = canoe.TransformPoint(new Vector3(0, 0.6f, -0.81f));
        // Slack rope lies along the boards rather than standing out like a rod.
        var sag = Shape("line", Keep(Sheet(6, 24, (i, j) =>
        {
            float t = j / 24f, turn = i * Mathf.PI / 3;
            var p = Vector3.Lerp(feet, post, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * 0.2f) + canoe.right * (Mathf.Sin(t * 9) * 0.035f);
            return p + (canoe.right * Mathf.Cos(turn) + canoe.up * Mathf.Sin(turn)) * 0.011f;
        }, (i, j) => new Vector2(i / 6f, j / 4f))), rope, Vector3.zero);
        sag.transform.SetParent(ties, true);
    }

    static Captive Prisoner(Transform canoe, AnimationClip[] clips, Material rope)
    {
        const string name = "Male_Adult_12";
        string dir = "Assets/PH/people/" + name, model = dir + "/" + name + ".fbx";
        Humanoid(model);
        var g = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(model));
        g.name = "Kofi";
        foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.updateWhenOffscreen = true;
            r.sharedMaterials = r.sharedMaterials.Select(m =>
            {
                var key = m ? m.name : "";
                return Lit("captive_" + key, Color.white, 0, 0.25f, Tex(dir + "/" + key + "_color.tga"), Tex(dir + "/" + key + "_normal.tga", true));
            }).ToArray();
        }
        g.layer = 2;
        var ties = new GameObject("ropes").transform;
        var gag = Lit("h_gag", new Color(0.5f, 0.47f, 0.4f), 0, 0.1f);
        Truss(g.GetComponent<Animator>(), canoe, ties, rope, gag);
        g.transform.SetParent(canoe, true);
        ties.SetParent(canoe, true);

        // Folded sacking and old net under him, and the lantern his keepers left.
        var sack = Lit("h_sack", new Color(0.23f, 0.18f, 0.11f), 0, 0.08f);
        Shape("sacking", Keep(Sheet(20, 40, (i, j) =>
        {
            float u = i / 20f - 0.5f, w = j / 40f - 0.5f;
            float ragged = 1 + (Mathf.PerlinNoise(j * 0.23f, i * 0.31f) - 0.5f) * 0.35f;
            float crease = (Mathf.PerlinNoise(i * 0.4f + 5, j * 0.4f) - 0.5f) * 0.035f;
            float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(w)) * 2;
            return new Vector3(u * 0.74f * ragged, 0.335f + crease - edge * edge * edge * 0.025f, 0.45f + w * 1.85f * ragged);
        }, (i, j) => new Vector2(i / 10f, j / 10f))), sack, Vector3.zero, canoe);
        var lantern = new GameObject("lantern").transform;
        lantern.SetParent(canoe, false);
        lantern.localPosition = new Vector3(0.36f, 0.44f, 1.68f);
        var iron = Lit("h_lantern", new Color(0.05f, 0.045f, 0.04f), 0.7f, 0.4f);
        Shape("base", Tube(0.07f, 0.07f, 0.04f), iron, Vector3.down * 0.09f, lantern);
        Shape("glass", Tube(0.045f, 0.035f, 0.12f), Glow("h_flame", new Color(1f, 0.62f, 0.22f), 2.4f), Vector3.down * 0.05f, lantern);
        Shape("cap", Tube(0.06f, 0.012f, 0.05f), iron, Vector3.up * 0.07f, lantern);
        var l = new GameObject("lantern light").AddComponent<Light>();
        l.transform.SetParent(lantern, false);
        l.transform.localPosition = new Vector3(-0.12f, 0.25f, -0.25f);
        l.type = LightType.Point; l.range = 3.2f; l.intensity = 1.4f; l.color = new Color(1f, 0.64f, 0.3f);
        l.lightmapBakeType = LightmapBakeType.Realtime;

        var captive = g.AddComponent<Captive>();
        captive.ropes = ties.gameObject;
        captive.clips = new[] { clips[4], clips[0], clips[1], clips[2] };
        captive.legs = BakeGait(captive.clips, new[] { 2, 3 }, g.GetComponent<Animator>());
        return captive;
    }

    static void Boulder(Vector3 at, float size) =>
        Scan(rnd.Next(2) == 0 ? "boulder" : "boulder2", at, size, new Vector3(R(-10, 10), R(0, 360), R(-10, 10)), 0.22f);

    static string BuildHarbour()
    {
        rnd = new System.Random(1877);   // the same beach every time (James Town's own age, more or less)
        const string path = "Assets/PH/harbour.unity";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var sand = Surface("sand", new Color(0.82f, 0.7f, 0.52f), "h_grass_sand");
        var wet = Surface("sand", new Color(0.42f, 0.35f, 0.27f), "h_grass_wetsand");
        var wood = Surface("deck", new Color(0.62f, 0.47f, 0.33f), "h_deck");
        var stone = Surface("stone", new Color(0.8f, 0.74f, 0.66f), "h_stone");
        var iron = Surface("iron", new Color(0.62f, 0.55f, 0.5f), "h_iron");
        var rust = Surface("iron", new Color(0.6f, 0.3f, 0.18f), "h_rust");
        var rock = Surface("rock", new Color(0.5f, 0.47f, 0.43f), "h_rock");
        var white = Surface("plaster", new Color(0.95f, 0.94f, 0.9f), "h_white");
        var red = Surface("plaster", new Color(0.66f, 0.08f, 0.06f), "h_red");
        var clay = Surface("plaster", new Color(0.26f, 0.15f, 0.1f), "h_clay");
        var dark = Lit("h_dark", new Color(0.04f, 0.042f, 0.046f), 0.5f, 0.4f);
        var rope = Lit("h_rope", new Color(0.35f, 0.26f, 0.13f), 0, 0.1f);
        var bulb = Glow("h_bulb", Warm, 1.9f);
        var window = Glow("h_window", Warm, 0.8f);
        var ember = Glow("h_ember", new Color(1f, 0.36f, 0.08f), 2.2f);
        var puff = Puff();

        // Dry sand, then the beach running down into the sea.
        var floorSlab = Slab(-30, 30, -36, SlopeFrom, 0, 1, sand, 3);
        floorSlab.GetComponent<MeshRenderer>().enabled = false;
        floorSlab.name = "h_grass_floor";
        Slab(-90, -30, -90, SlopeFrom, -0.02f, 1, sand, 3);
        Slab(30, 90, -90, SlopeFrom, -0.02f, 1, sand, 3);
        Slab(-30, 30, -90, -36, -0.02f, 1, sand, 3);
        float run = SlopeTo - SlopeFrom, tilt = Mathf.Atan2(-SeaFloor, run) * Mathf.Rad2Deg;
        var lean = Quaternion.Euler(tilt, 0, 0);
        var slope = Box(new Vector3(0, SeaFloor / 2, (SlopeFrom + SlopeTo) / 2) - lean * Vector3.up * 0.3f, new Vector3(180, 0.6f, Mathf.Sqrt(run * run + SeaFloor * SeaFloor)), wet, 3);
        slope.transform.rotation = lean;
        slope.layer = 4;   // no guard walks into the sea
        Slab(-90, 90, SlopeTo, 46, SeaFloor, 1, wet, 3).layer = 4;

        // The sea, under a sky of our own: nothing but water out to the horizon.
        var moonTurn = Quaternion.Euler(22, 196, 0);
        var sky = new Material(Shader.Find("Night/Sky"));
        sky.SetVector("_Moon", moonTurn * Vector3.back);
        AssetDatabase.CreateAsset(sky, "Assets/PH/m_shoresky.mat");
        new GameObject("surf").AddComponent<Surf>().transform.position = new Vector3(0, 0.3f, ShoreZ);

        // Canoes drawn up on the sand, and ADOM at the water's edge.
        var cloth = Painted("h_flag", 96, 64, (x, y) =>
        {
            float dx = x - 48, dy = y - 32, a = Mathf.Atan2(dx, dy), r = Mathf.Sqrt(dx * dx + dy * dy);
            float star = 10 * (0.6f + 0.4f * Mathf.Cos(a * 5));
            return r < star ? Color.black : y > 42 ? new Color(0.75f, 0.06f, 0.08f) : y > 21 ? new Color(0.98f, 0.8f, 0.08f) : new Color(0.02f, 0.45f, 0.2f);
        }, 0.1f);
        cloth.SetFloat("_Cull", 0);
        Color red_ = new Color(0.75f, 0.08f, 0.06f), gold = new Color(0.95f, 0.72f, 0.08f), green = new Color(0.04f, 0.45f, 0.2f),
              blue = new Color(0.05f, 0.22f, 0.65f), cream = new Color(0.85f, 0.82f, 0.7f);
        var adom = Canoe("ADOM", new Vector3(3, -0.34f, 11.4f), 4, 9, gold, blue, wood, 0);
        Flag(adom, new Vector3(0, 0.9f, 3.5f), wood, cloth);
        adom.rotation *= Quaternion.Euler(0, 0, 9);   // leaning on the sand, open towards the beach
        adom.gameObject.AddComponent<Bob>();
        adom.GetComponent<Bob>().roll = 1.2f;
        adom.GetComponent<Bob>().height = 0;   // the tide moves this one
        var fleet = new (string name, float x, float z, float yaw, float len, Color a, Color b)[]
        {
            ("SEA NEVER DRY", -13, 2.5f, -12, 8.6f, blue, cream), ("GOD IS ABLE", -7, 3.5f, 6, 9.4f, red_, gold),
            ("EBENEZER", -2.5f, 1.5f, -4, 7.8f, green, gold), ("PSALM 23", 9.5f, 2.5f, 14, 9, cream, blue),
            ("ONYAME WO HO", 15, 4, -8, 8.4f, red_, cream), ("STILL GOD", -20, 3, 20, 8, green, cream),
        };
        for (int i = 0; i < fleet.Length; i++)
        {
            var f = fleet[i];
            var c = Canoe(f.name, new Vector3(f.x, -0.04f, f.z), f.yaw, f.len, f.a, f.b, wood, i + 1);
            c.rotation *= Quaternion.Euler(0, 0, R(-7, 7));   // each leans on the sand its own way
            if (i % 2 == 0) Flag(c, new Vector3(0, 0.9f, f.len * 0.36f), wood, cloth);
            foreach (var s in new[] { -1f, 1f })   // wedged upright
                Box(c.TransformPoint(new Vector3(s * 0.95f, 0.22f, 0)), new Vector3(0.2f, 0.45f, 0.2f), wood, 1);
        }
        // More of the fleet riding offshore with a lamp each.
        var offshore = new Vector3[4];
        var afloat = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            var at = new Vector3(-30 + i * 19 + R(-4, 4), -0.22f, R(34, 62));
            var c = Canoe("", at, R(-60, 60), 8.5f, i % 2 == 0 ? blue : red_, gold, wood, 10 + i);
            foreach (var col in c.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(col);
            c.gameObject.AddComponent<Bob>().height = 0.09f;
            afloat[i] = c;
            offshore[i] = at + Vector3.up * 1.6f;
            var lamp = Box(offshore[i], new Vector3(0.14f, 0.2f, 0.14f), bulb);
            lamp.transform.SetParent(c, true);
        }

        var water = Sea(moonTurn * Vector3.back, offshore);
        water.hulls = afloat.Prepend(adom).ToArray();
        water.halfLengths = new[] { 4.5f, 4.25f, 4.25f, 4.25f, 4.25f };

        // Sculpted sand: footprints, the grooves left by hauling the canoes up, shells and wrack.
        var drags = fleet.Select(f => new Vector2(f.x, f.z - f.len * 0.3f)).Append(new Vector2(3, 8)).ToArray();
        Beach(sand, drags);
        var shell = Lit("h_shell", new Color(0.55f, 0.5f, 0.42f), 0, 0.45f);
        var weed = Lit("h_weed", new Color(0.035f, 0.05f, 0.025f), 0, 0.5f);
        Litter("pebbles", rock, 700, 0.03f, 0.11f, new Vector3(1, 0.55f, 0.8f), () => new Vector3(R(-28, 27), 0.03f, R(-24, 7.6f)));
        // The tide line: what the last high water left behind.
        Vector3 Line(float spread) { float x = R(-28, 27); return new Vector3(x, 0.02f, 6.4f + Mathf.Sin(x * 0.23f) * 0.7f + Mathf.Sin(x * 0.9f) * 0.2f + R(-spread, spread)); }
        Litter("shells", shell, 900, 0.015f, 0.05f, new Vector3(1, 0.35f, 0.75f), () => Line(0.5f));
        Litter("weed", weed, 500, 0.05f, 0.2f, new Vector3(1.6f, 0.12f, 0.5f), () => Line(0.3f));
        Litter("sticks", wood, 120, 0.1f, 0.4f, new Vector3(1.8f, 0.12f, 0.14f), () => Line(0.8f));

        // Lighthouse on its rocks, and the rocky ends of the beach.
        foreach (var (x, z, s) in new[] { (22f, -8f, 5f), (25f, -5f, 4f), (19f, -11f, 3.5f), (26f, -11f, 4.5f), (23.5f, -3f, 2.5f) })
            Boulder(new Vector3(x, 0, z), s);
        Lighthouse(new Vector3(23, 0.6f, -8), white, red, dark, bulb);
        for (float z = -2; z < 21; z += 2.6f)
        {
            Boulder(new Vector3(-29 + R(-1, 1), z < 9 ? 0 : -1f, z), R(2.8f, 4.2f));
            Boulder(new Vector3(28 + R(-1, 1.5f), z < 9 ? 0 : -1f, z), R(2.8f, 4.6f));
        }

        // The old fort: thick walls, battlements, a few lit slits.
        foreach (var (x, z, size, yaw) in new[] { (-9f, 6.6f, 3.2f, 70f), (12.5f, 6.8f, 2.4f, 20f), (-15f, -4f, 2f, 130f) })
            Scan("driftwood", new Vector3(x, 0, z), size, new Vector3(0, yaw, 0), 0.12f);
        foreach (var (x, z) in new[] { (-12.5f, -10f), (-12f, -10.7f), (6f, -13f), (-3.6f, -16.4f), (10f, -24.5f), (4.4f, 2.2f), (-4.6f, 4.4f) })
            Scan("bucket", new Vector3(x, 0, z), R(0.38f, 0.5f), new Vector3(0, x * 47, 0), 0.04f);

        void Fort(Vector3 c, Vector3 s)
        {
            Box(c, s, stone, 3);
            bool along = s.z > s.x;
            for (float k = -(along ? s.z : s.x) / 2 + 0.6f; k < (along ? s.z : s.x) / 2; k += 2)
                Box(c + new Vector3(along ? 0 : k, s.y / 2 + 0.45f, along ? k : 0), new Vector3(along ? s.x : 1, 0.9f, along ? 1 : s.z), stone, 3);
        }
        Fort(new Vector3(-27, 3.5f, -23), new Vector3(3, 7, 24));
        Fort(new Vector3(-23, 3, -35), new Vector3(8, 6, 3));
        Fort(new Vector3(-26, 5, -12), new Vector3(5, 10, 5));
        foreach (var z in new[] { -30f, -24f, -18f }) Box(new Vector3(-25.45f, 4.3f, z), new Vector3(0.08f, 0.9f, 0.45f), window);

        // Shacks, stores and nets behind the canoes.
        Shack(new Vector3(-14, 0, -12), 10, 4, 3, iron, rust, wood, bulb, true);
        Shack(new Vector3(-8.5f, 0, -13.5f), -6, 3.4f, 2.8f, rust, iron, wood, bulb, false);
        Shack(new Vector3(8, 0, -14), -14, 4.4f, 3, iron, iron, wood, bulb, true);
        Shack(new Vector3(14.5f, 0, -20), -40, 3.6f, 3, wood, rust, wood, bulb, false);
        Shack(new Vector3(-17, 0, -23), 70, 5, 3.2f, rust, rust, wood, bulb, true);
        Shack(new Vector3(9, 0, -27), -90, 4, 3, iron, rust, wood, bulb, false);
        var mesh = Painted("h_net", 64, 64, (x, y) =>
        {
            bool cord = (x + y) % 16 < 3 || (x - y + 64) % 16 < 3;
            return new Color(0.16f, 0.24f, 0.22f, cord ? 1 : 0);
        }, 0.1f, true);
        mesh.mainTexture.wrapMode = TextureWrapMode.Repeat;
        Net(new Vector3(-4.5f, 0, -9), new Vector3(1.5f, 0, -10), mesh, wood);
        Net(new Vector3(13, 0, -5), new Vector3(17, 0, -1.5f), mesh, wood);
        Net(new Vector3(-19, 0, -6), new Vector3(-16, 0, -2), mesh, wood);
        foreach (var at in new[] { new Vector3(-3, 0, -7), new Vector3(14, 0, -2), new Vector3(-17, 0, -3), new Vector3(5, 0, 4.5f) })
            for (int i = 0; i < 7; i++)   // net floats and coiled net in heaps
                Rock(at + new Vector3(R(-0.7f, 0.7f), 0.1f, R(-0.5f, 0.5f)), Vector3.one * R(0.2f, 0.4f), i % 3 == 0 ? red : i % 3 == 1 ? rope : dark);

        // Fish-smoking ovens, still glowing.
        foreach (var at in new[] { new Vector3(-2, 0, -17), new Vector3(0.2f, 0, -17.6f), new Vector3(2.4f, 0, -17.2f) })
        {
            Shape("oven", Tube(0.75f, 0.62f, 0.85f), clay, at);
            Box(at + Vector3.up * 0.86f, new Vector3(1.1f, 0.04f, 1.1f), dark);
            Box(at + new Vector3(0, 0.28f, 0.73f), new Vector3(0.34f, 0.28f, 0.06f), ember);
            var solid = new GameObject("oven solid").AddComponent<CapsuleCollider>();
            solid.transform.position = at + Vector3.up * 0.5f; solid.radius = 0.7f; solid.height = 1.4f;
            Lamp(at + new Vector3(0, 0.4f, 1), new Color(1f, 0.45f, 0.15f), 1.1f, 3.5f);
            Smoke(at + Vector3.up, puff);
        }

        // Crates, barrels and palms.
        foreach (var (x, z, s) in new[] { (-11.5f, -9.5f, 1.3f), (5.5f, -12f, 1.1f), (-5.5f, -13f, 1.2f), (11.5f, -24f, 1.4f), (-13f, -25f, 1.2f), (17f, -13f, 1.1f) })
        {
            var crates = Model("crates", s, true);
            crates.SetPositionAndRotation(new Vector3(x, 0, z), Quaternion.Euler(0, x * 31, 0));
            var rs = crates.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var box = new GameObject("crates solid").AddComponent<BoxCollider>();
            box.transform.position = b.center; box.size = b.size * 0.9f;
        }
        foreach (var spot in new[] { new Vector3(10.5f, 0, -10.5f), new Vector3(-10.5f, 0, -4) })
        {
            var barrel = Model("barrel", 0.9f, true);
            barrel.position = spot;
            var col = barrel.gameObject.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.45f, 0); col.radius = 0.29f; col.height = 0.9f;
            barrel.gameObject.AddComponent<Barrel>();
        }
        foreach (var (x, z, s) in new[] { (-21f, -30f, 8f), (19f, -27f, 7f), (24f, -20f, 8.5f), (-22f, -9f, 6.5f), (17f, -33f, 7.5f), (-8f, -34f, 8f) })
        {
            var palm = Model("palm", s, true);
            palm.SetPositionAndRotation(new Vector3(x, 0, z), Quaternion.Euler(0, x * 29, 0));
            var trunk = new GameObject("trunk").AddComponent<CapsuleCollider>();
            trunk.transform.position = new Vector3(x, 1.5f, z); trunk.radius = 0.22f; trunk.height = 3;
        }

        // The town behind: dark walls with a window lit here and there.
        for (float x = -34; x < 36; x += R(5, 7))
        {
            float high = R(3, 8), z = R(-48, -42);
            Box(new Vector3(x, high / 2, z), new Vector3(R(4.5f, 6), high, 5), rnd.Next(3) == 0 ? rust : stone, 3);
            for (int i = 0; i < 3; i++)
                if (rnd.Next(2) == 0) Box(new Vector3(x + R(-1.6f, 1.6f), R(1.2f, high - 0.8f), z + 2.53f), new Vector3(0.6f, 0.8f, 0.04f), window);
        }
        foreach (var x in new[] { -16f, 4f, 16f })
        {
            Box(new Vector3(x, 2.4f, -33), new Vector3(0.14f, 4.8f, 0.14f), wood);
            Box(new Vector3(x, 4.75f, -32.7f), new Vector3(0.3f, 0.14f, 0.55f), bulb);
            Lamp(new Vector3(x, 4.5f, -32.4f), new Color(1f, 0.66f, 0.3f), 12, 12, true, true);
        }
        Lamp(new Vector3(-6, 3.2f, -2), new Color(1f, 0.7f, 0.4f), 5, 9, true, true);
        Lamp(new Vector3(11, 3.2f, 0), new Color(1f, 0.7f, 0.4f), 5, 9, true, true);
        foreach (var at in new[] { new Vector3(-6, 0, -2), new Vector3(11, 0, 0) })
        {
            Box(at + Vector3.up * 1.65f, new Vector3(0.1f, 3.3f, 0.1f), wood);
            Box(at + Vector3.up * 3.35f, new Vector3(0.18f, 0.18f, 0.18f), bulb);
        }

        // His car, waiting at the top of the beach.
        Saloon(new Vector3(-2, 0.02f, -31), 90);

        Barrier(new Vector3(-31, 3, -10), new Vector3(1, 14, 76));
        Barrier(new Vector3(31, 3, -10), new Vector3(1, 14, 76));
        Barrier(new Vector3(0, 3, -37.5f), new Vector3(64, 14, 1));
        Barrier(new Vector3(0, 3, 30), new Vector3(64, 14, 1));

        // Night.
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.009f; RenderSettings.fogColor = new Color(0.035f, 0.06f, 0.11f);
        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional; moon.intensity = 1.25f; moon.color = new Color(0.55f, 0.68f, 1f);
        moon.shadows = LightShadows.Soft; moon.lightmapBakeType = LightmapBakeType.Mixed;
        moon.transform.rotation = moonTurn;
        RenderSettings.skybox = sky; RenderSettings.sun = moon;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.42f, 0.54f, 0.82f);
        RenderSettings.ambientEquatorColor = new Color(0.36f, 0.45f, 0.66f);
        RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.23f);
        var probe = new GameObject("Probe").AddComponent<ReflectionProbe>();
        probe.transform.position = new Vector3(0, 3, -6); probe.size = new Vector3(66, 30, 90); probe.resolution = 128;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, "Assets/PH/harbourvolume.asset");
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(false); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>(); bloom.intensity.Override(0.8f); bloom.threshold.Override(1f); bloom.scatter.Override(0.68f);
        var grade = Add<ColorAdjustments>(); grade.postExposure.Override(0.75f); grade.contrast.Override(10f); grade.saturation.Override(-4f);
        Add<Vignette>().intensity.Override(0.3f);
        AssetDatabase.SaveAssets();
        var vol = new GameObject("Volume").AddComponent<Volume>();
        vol.isGlobal = true; vol.sharedProfile = profile;

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        cam.allowHDR = true; cam.farClipPlane = 800;

        Physics.SyncTransforms();
        var samples = new List<Vector3>();
        for (float x = -28; x <= 28; x += 2.6f)
            for (float z = -35; z <= 18; z += 2.6f)
                foreach (var y in new[] { 0.3f, 1.5f, 3f })
                    if (!Physics.CheckSphere(new Vector3(x, y, z), 0.08f, ~(1 << 2))) samples.Add(new Vector3(x, y, z));
        new GameObject("light probes").AddComponent<LightProbeGroup>().probePositions = samples.ToArray();

        EditorSceneManager.SaveScene(scene, path);
        try
        {
            Lightmapping.lightingSettings = new LightingSettings
            {
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                bakedGI = true, realtimeGI = false, mixedBakeMode = MixedLightingMode.IndirectOnly,
                lightmapResolution = 4, lightmapMaxSize = 1024,
                directSampleCount = 16, indirectSampleCount = 64, environmentSampleCount = 32, maxBounces = 2
            };
            Debug.Log("SHOT harbour bake ok=" + Lightmapping.Bake() + " maps=" + LightmapSettings.lightmaps.Length);
        }
        catch (Exception e) { Debug.Log("SHOT bake failed: " + e.Message); }

        void Shot(string name, Vector3 from, Vector3 look, float fov)
        {
            cam.transform.position = from; cam.transform.LookAt(look); cam.fieldOfView = fov;
            Snap(cam, name, 4);
        }
        Shot("harbour_arrive", new Vector3(-2, 3.2f, -28), new Vector3(3, 1.5f, 6), 60);
        Shot("harbour_canoes", new Vector3(-15, 3, -6), new Vector3(2, 0.6f, 10), 60);
        Shot("harbour_adom", new Vector3(7.5f, 2.2f, 6), new Vector3(2.5f, 0.3f, 12.5f), 55);

        // The men holding him, walking the beach.
        Vector3[] round = { new Vector3(-10, 0, 7.5f), new Vector3(0, 0, 6.5f), new Vector3(7, 0, 7.5f), new Vector3(0, 0, -4) };
        var nav = BakeFloor(round, "shore", ~(1 << 4));
        var clips = PlayerClips();
        Humanoid(Hero_);
        const string guardModel = "Assets/PH/people/Security_Male_01/Security_Male_01.fbx";
        Humanoid(guardModel);
        new GameObject("Floor map").AddComponent<NavData>().data = nav;
        var hero = AddPlayer(cam, clips, new Vector3(1, 0.08f, -29));
        Wardrobe(hero);
        var player = hero.GetComponent<Player>();
        var moves = Equip(player, clips);
        player.harbour = true;
        player.pool = new Vector4(-29, 29, ShoreZ - 0.5f, 31);
        player.getaway = new Vector3(-2, 0, -29.6f);
        player.canoe = adom;
        var cord = Lit("h_cord", new Color(0.75f, 0.55f, 0.14f), 0, 0.2f);   // the yellow nylon line fishermen use
        player.captive = Prisoner(adom, clips, cord);
        water.Show();
        Shot("harbour_sea", new Vector3(1, 1.8f, -2), new Vector3(8, 1, 30), 65);
        Shot("harbour_kofi", new Vector3(1.1f, 1.7f, 10.6f), new Vector3(3, 0.05f, 12), 55);
        Shot("harbour_kofi_top", new Vector3(2.4f, 2.4f, 11.6f), new Vector3(3.05f, 0, 12.05f), 55);
        Shot("harbour_surf", new Vector3(-6, 1.7f, 5), new Vector3(1, 0, 16), 60);
        Shot("harbour_sand", new Vector3(-7, 1.6f, -5), new Vector3(-4, 0, 5), 55);
        var man = player.captive.GetComponent<Animator>();
        Vector3 skull = man.GetBoneTransform(HumanBodyBones.Head).position, hand = man.GetBoneTransform(HumanBodyBones.RightHand).position,
                foot = man.GetBoneTransform(HumanBodyBones.RightFoot).position;
        Shot("harbour_kofi_face", skull + new Vector3(-0.65f, 0.55f, 0.15f), skull, 40);
        Shot("harbour_kofi_hands", hand + new Vector3(-0.6f, 0.65f, -0.1f), hand, 45);
        Shot("harbour_kofi_feet", foot + new Vector3(-0.55f, 0.6f, -0.3f), foot, 45);
        Shot("harbour_light", new Vector3(4, 2, -12), new Vector3(23, 9, -8), 65);
        AddGuard(hero, guardModel, round, moves);
        AddGuard(hero, guardModel, new[] { new Vector3(-16, 0, -8), new Vector3(-6, 0, -11), new Vector3(-4, 0, -4), new Vector3(-16, 0, 0) }, moves);
        AddGuard(hero, guardModel, new[] { new Vector3(12, 0, -12), new Vector3(16, 0, -5), new Vector3(7, 0, -3), new Vector3(5, 0, -10) }, moves);
        EditorSceneManager.SaveScene(scene, path);
        AssetDatabase.SaveAssets();
        return path;
    }
}

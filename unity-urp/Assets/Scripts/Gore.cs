using UnityEngine;

// Where a bullet really meets a body, and the wounds and blood it leaves.
public static class Gore
{
    public static Material Look;   // wet, dark red, cut to the shape of its picture
    static Texture2D[] splats, wounds, pools;
    static Mesh quad;
    static MeshCollider probe;

    // Test the ray against the body's skin as it is posed right now.
    public static bool Strike(GameObject man, Ray ray, out Vector3 point, out Vector3 normal)
    {
        point = default; normal = -ray.direction;
        if (!probe)
        {
            probe = new GameObject("skin probe").AddComponent<MeshCollider>();
            probe.gameObject.layer = 2;
        }
        probe.gameObject.SetActive(true);
        float best = float.MaxValue;
        foreach (var skin in man.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mesh = new Mesh();
            skin.BakeMesh(mesh, true);
            probe.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
            probe.sharedMesh = mesh;
            Physics.SyncTransforms();
            if (probe.Raycast(ray, out var hit, 80) && hit.distance < best) { best = hit.distance; point = hit.point; normal = hit.normal; }
            probe.sharedMesh = null;
            Object.Destroy(mesh);
        }
        probe.gameObject.SetActive(false);
        return best < float.MaxValue;
    }

    public enum Part { Head, Torso, Arm, Leg }

    // Which part of him a point belongs to: the nearest bone.
    public static Part Where(Animator man, Vector3 p, out Transform bone)
    {
        Transform B(HumanBodyBones b) => man.GetBoneTransform(b);
        var best = Part.Torso; float near = float.MaxValue; Transform found = B(HumanBodyBones.Spine);
        void Try(Part part, Vector3 a, Vector3 b, float thick, Transform t)
        {
            var ab = b - a;
            var on = a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            float d = Vector3.Distance(p, on) - thick;
            if (d < near) { near = d; best = part; found = t; }
        }
        var head = B(HumanBodyBones.Head);
        Try(Part.Head, head.position, head.position + Vector3.up * 0.14f, 0.11f, head);
        Try(Part.Torso, B(HumanBodyBones.Hips).position, B(HumanBodyBones.Spine).position, 0.16f, B(HumanBodyBones.Hips));
        Try(Part.Torso, B(HumanBodyBones.Spine).position, head.position - Vector3.up * 0.08f, 0.17f, B(HumanBodyBones.Spine));
        foreach (var side in new[] { 0, 3 })
        {
            Transform upper = B(Arms.Limbs[side]), lower = B(Arms.Limbs[side + 1]), hand = B(Arms.Limbs[side + 2]);
            Try(Part.Arm, upper.position, lower.position, 0.055f, upper);
            Try(Part.Arm, lower.position, hand.position, 0.045f, lower);
        }
        foreach (var leg in new[] { new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot },
                                    new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot } })
        {
            Try(Part.Leg, B(leg[0]).position, B(leg[1]).position, 0.085f, B(leg[0]));
            Try(Part.Leg, B(leg[1]).position, B(leg[2]).position, 0.06f, B(leg[1]));
        }
        bone = found;
        return best;
    }

    // A hole in the cloth with blood soaking round it, which moves with the limb.
    public static void Wound(Vector3 point, Vector3 normal, Transform bone)
    {
        Make();
        Patch(wounds[Random.Range(0, wounds.Length)], point + normal * 0.012f, normal, 0.11f, bone, new Color(0.11f, 0.004f, 0.004f));
        Patch(wounds[0], point + normal * 0.016f, normal, 0.028f, bone, new Color(0.012f, 0, 0));
    }

    // Spray carried through him onto whatever stands behind, and drops on the floor.
    public static void Spatter(Vector3 point, Vector3 dir)
    {
        Make();
        const int solid = ~((1 << 1) | (1 << 2));
        if (Physics.Raycast(point + dir * 0.25f, dir, out var wall, 2.5f, solid, QueryTriggerInteraction.Ignore))
            Patch(splats[Random.Range(0, splats.Length)], wall.point + wall.normal * 0.012f, wall.normal, Random.Range(0.35f, 0.65f), null, new Color(0.14f, 0.004f, 0.004f));
        if (Physics.Raycast(point + dir * Random.Range(0.3f, 0.9f), Vector3.down, out var floor, 3, solid, QueryTriggerInteraction.Ignore))
            Patch(splats[Random.Range(0, splats.Length)], floor.point + floor.normal * 0.012f, floor.normal, Random.Range(0.25f, 0.5f), null, new Color(0.12f, 0.003f, 0.003f));
    }

    // The pool under a body; the caller widens it as it bleeds.
    public static Transform Pool(Vector3 floor, Vector3 up)
    {
        Make();
        return Patch(pools[Random.Range(0, pools.Length)], floor + up * 0.009f, up, 0.1f, null, new Color(0.09f, 0.002f, 0.002f));
    }

    static readonly System.Collections.Generic.Queue<GameObject> left = new System.Collections.Generic.Queue<GameObject>();

    static Transform Patch(Texture2D shape, Vector3 at, Vector3 normal, float size, Transform parent, Color colour)
    {
        var g = new GameObject("blood");
        g.layer = 2;
        g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0, 360f)));
        g.transform.localScale = Vector3.one * size;
        if (parent) g.transform.SetParent(parent, true);
        g.AddComponent<MeshFilter>().sharedMesh = quad;
        var r = g.AddComponent<MeshRenderer>();
        var m = new Material(Look);
        m.SetTexture("_BaseMap", shape); m.SetColor("_BaseColor", colour);
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        left.Enqueue(g);
        if (left.Count > 80) { var old = left.Dequeue(); if (old) Object.Destroy(old); }   // a phone can only draw so much
        return g.transform;
    }

    static void Make()
    {
        if (quad && splats != null && splats[0]) return;
        quad = new Mesh
        {
            vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) },
            uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
            triangles = new[] { 0, 2, 1, 2, 3, 1 }
        };
        quad.RecalculateNormals(); quad.RecalculateTangents();
        splats = new[] { Shape(3, 46, 0.2f), Shape(11, 60, 0.16f), Shape(29, 35, 0.24f) };
        wounds = new[] { Shape(5, 0, 0.34f), Shape(17, 8, 0.3f) };
        pools = new[] { Shape(41, 0, 0.4f), Shape(53, 4, 0.38f) };
    }

    // An irregular blot with thrown drops around it, drawn into the alpha channel.
    static Texture2D Shape(int seed, int drops, float core)
    {
        const int n = 128;
        var was = Random.state; Random.InitState(seed);
        var alpha = new float[n * n];
        void Dot(Vector2 c, float r)
        {
            for (int y = Mathf.Max(0, (int)(c.y - r)); y < Mathf.Min(n, c.y + r + 1); y++)
                for (int x = Mathf.Max(0, (int)(c.x - r)); x < Mathf.Min(n, c.x + r + 1); x++)
                    if (Vector2.Distance(new Vector2(x, y), c) <= r) alpha[y * n + x] = 1;
        }
        var mid = new Vector2(n / 2f, n / 2f);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var d = new Vector2(x, y) - mid;
                float a = Mathf.Atan2(d.y, d.x);
                float edge = core * n * (0.55f + 0.9f * Mathf.PerlinNoise(seed + Mathf.Cos(a) * 2.3f, seed + Mathf.Sin(a) * 2.3f));
                if (d.magnitude < edge) alpha[y * n + x] = 1;
            }
        for (int i = 0; i < drops; i++)
        {
            float a = Random.Range(0, 6.283f), far = Random.Range(core * 0.8f, 0.47f) * n;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float r = Random.Range(0.8f, 4.5f) * (1.2f - far / n);
            Dot(mid + dir * far, r);
            if (i % 4 == 0) for (float s = core * n * 0.6f; s < far; s += 2) Dot(mid + dir * s, r * 0.45f);   // a thrown streak
        }
        Random.state = was;
        var px = new Color32[n * n];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, (byte)(alpha[i] * 255));
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        t.SetPixels32(px); t.Apply();
        return t;
    }
}

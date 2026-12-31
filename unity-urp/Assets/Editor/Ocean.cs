using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// What the sea and the beach are made of, worked out here when the game is built (nothing downloaded):
// wind ripples from the Phillips ocean spectrum, lacy foam, and sand with footprints and drag marks.
public static partial class UrpStreet
{
    static Texture2D Data(string name, int n, Color32[] px)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
        t.SetPixels32(px); t.Apply();
        AssetDatabase.CreateAsset(t, "Assets/PH/t_" + name + ".asset");
        return t;
    }

    static void Fft(double[] re, double[] im, int start, int step, int n)
    {
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i >= j) continue;
            int a = start + i * step, b = start + j * step;
            (re[a], re[b]) = (re[b], re[a]); (im[a], im[b]) = (im[b], im[a]);
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = 2 * Math.PI / len;
            for (int i = 0; i < n; i += len)
                for (int k = 0; k < len / 2; k++)
                {
                    double c = Math.Cos(ang * k), s = Math.Sin(ang * k);
                    int a = start + (i + k) * step, b = start + (i + k + len / 2) * step;
                    double vr = re[b] * c - im[b] * s, vi = re[b] * s + im[b] * c;
                    re[b] = re[a] - vr; im[b] = im[a] - vi; re[a] += vr; im[a] += vi;
                }
        }
    }

    // A tiling patch of wind-blown water, stored as its slopes (red across, green along).
    static Texture2D Ripples()
    {
        const int n = 256;
        var random = new System.Random(5);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var re = new double[2][] { new double[n * n], new double[n * n] };
        var im = new double[2][] { new double[n * n], new double[n * n] };
        const double peak = 9;   // waves per patch that carry most of the energy
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int kx = x < n / 2 ? x : x - n, ky = y < n / 2 ? y : y - n;
                double k = Math.Sqrt(kx * kx + ky * ky);
                if (k < 1) continue;
                double along = -ky / k;                         // the wind blows towards the shore
                double spread = 0.25 + 0.75 * along * along;
                double p = Math.Exp(-(peak * peak) / (k * k)) / (k * k * k * k) * spread * Math.Exp(-k * k / 8000);
                double amp = Math.Sqrt(p), hr = Gauss() * amp, hi = Gauss() * amp;
                // slope = i * k * height
                re[0][y * n + x] = -kx * hi; im[0][y * n + x] = kx * hr;
                re[1][y * n + x] = -ky * hi; im[1][y * n + x] = ky * hr;
            }
        double sum = 0;
        for (int c = 0; c < 2; c++)
        {
            for (int y = 0; y < n; y++) Fft(re[c], im[c], y * n, 1, n);
            for (int x = 0; x < n; x++) Fft(re[c], im[c], x, n, n);
            foreach (var v in re[c]) sum += v * v;
        }
        double scale = 0.33 / Math.Sqrt(sum / (2 * n * n));   // a third of full range for a typical slope
        var px = new Color32[n * n];
        byte To(double v) => (byte)Math.Max(0, Math.Min(255, (v * scale * 0.5 + 0.5) * 255));
        for (int i = 0; i < n * n; i++) px[i] = new Color32(To(re[0][i]), To(re[1][i]), 255, 255);
        return Data("ripples", n, px);
    }

    // Bubbly lace: bright on the walls between cells, at two sizes.
    static Texture2D FoamLace()
    {
        const int n = 256;
        var random = new System.Random(11);
        float[] Cells(int count)
        {
            var pts = new Vector2[count * count];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            var o = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x, y) * count / n;
                    int cx = (int)p.x, cy = (int)p.y;
                    float first = 9, second = 9;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                        {
                            int gx = (cx + i + count) % count, gy = (cy + j + count) % count;
                            float d = Vector2.Distance(p, new Vector2(cx + i, cy + j) + pts[gy * count + gx]);
                            if (d < first) { second = first; first = d; } else if (d < second) second = d;
                        }
                    o[y * n + x] = 1 - Mathf.Clamp01((second - first) * 2.2f);
                }
            return o;
        }
        var big = Cells(9); var small = Cells(31);
        var px = new Color32[n * n];
        for (int i = 0; i < n * n; i++)
        {
            byte v = (byte)(Mathf.Clamp01(Mathf.Pow(big[i], 1.6f) * 0.7f + small[i] * 0.45f) * 255);
            px[i] = new Color32(v, v, v, 255);
        }
        return Data("foam", n, px);
    }

    // A grid whose lines are close together near the beach and far apart towards the horizon.
    static float[] Spread(float from, float to, float fine, float fineTo, float grow)
    {
        var at = new List<float> { from };
        float step = fine;
        while (at[at.Count - 1] < to)
        {
            if (at[at.Count - 1] > fineTo) step *= grow;
            at.Add(Mathf.Min(to, at[at.Count - 1] + step));
        }
        return at.ToArray();
    }

    static SeaLamps Sea(Vector3 moonAt, Vector3[] lamps)
    {
        var look = new Material(Shader.Find("Game/Sea"));
        look.SetTexture("_Ripples", Ripples()); look.SetTexture("_Foam", FoamLace());
        look.SetFloat("_Shore", ShoreZ);
        look.SetVector("_Moon", moonAt);
        AssetDatabase.CreateAsset(look, "Assets/PH/m_sea.mat");
        var right = Spread(0, 520, 0.55f, 34, 1.09f);
        var xs = new List<float>();
        for (int i = right.Length - 1; i > 0; i--) xs.Add(-right[i]);
        xs.AddRange(right);
        var zs = Spread(ShoreZ - 1.6f, 560, 0.3f, 30, 1.07f);
        var mesh = Keep(Sheet(xs.Count - 1, zs.Length - 1, (i, j) => new Vector3(xs[i], 0, zs[j]), (i, j) => new Vector2(xs[i], zs[j])));
        mesh.bounds = new Bounds(new Vector3(0, 0, 280), new Vector3(1100, 3, 580));
        var sea = Shape("sea", mesh, look, new Vector3(0, SeaY, 0));
        var r = sea.GetComponent<MeshRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        var lit = sea.AddComponent<SeaLamps>();
        lit.lamps = lamps;
        return lit;
    }

    // How far the sand stands above flat at a spot: heaps and hollows, footprints, canoe drag marks.
    static float Lumps(float x, float z, List<Vector3> prints, Vector2[] drags)
    {
        float h = 0.012f + Mathf.PerlinNoise(x * 0.35f + 40, z * 0.35f + 40) * 0.035f + Mathf.PerlinNoise(x * 1.9f, z * 1.9f) * 0.012f;
        foreach (var p in prints)
        {
            float dx = x - p.x, dz = z - p.y;
            if (dx * dx + dz * dz > 0.09f) continue;
            float a = p.z, along = dx * Mathf.Sin(a) + dz * Mathf.Cos(a), across = dx * Mathf.Cos(a) - dz * Mathf.Sin(a);
            float d = along * along / 0.022f + across * across / 0.005f;
            if (d < 1) h -= 0.02f * (1 - d);
            else if (d < 2) h += 0.005f * (1 - Mathf.Abs(d - 1.5f) * 2);
        }
        foreach (var c in drags)
        {
            float off = Mathf.Abs(x - c.x);
            if (off > 0.7f || z > c.y || z < c.y - 6) continue;
            float fade = Mathf.Clamp01((z - (c.y - 6)) / 3);
            h += (off < 0.35f ? -0.018f : 0.014f) * (1 - off / 0.7f) * fade;
        }
        return Mathf.Max(0.003f, h);
    }

    // The sand you see (what he stands on is the flat slab below it).
    static void Beach(Material sand, Vector2[] drags)
    {
        var prints = new List<Vector3>();
        for (int walk = 0; walk < 26; walk++)
        {
            var p = new Vector2(R(-22, 20), R(-28, 6));
            float way = R(0, Mathf.PI * 2);
            for (int step = 0; step < 16; step++)
            {
                way += R(-0.18f, 0.18f);
                var go = new Vector2(Mathf.Sin(way), Mathf.Cos(way));
                p += go * 0.55f;
                var side = new Vector2(go.y, -go.x) * (step % 2 == 0 ? 0.11f : -0.11f);
                prints.Add(new Vector3(p.x + side.x, p.y + side.y, way));
            }
        }
        const float x0 = -30, x1 = 30, z0 = -36, z1 = 8, cell = 0.18f;
        // In strips, so that sand behind you is not drawn.
        for (float left = x0; left < x1 - 0.1f; left += 10)
        {
            float l = left;
            for (float near = z0; near < z1 - 0.1f; near += 11)
            {
                float b = near;
                int across = Mathf.RoundToInt(10 / cell), down = Mathf.RoundToInt(11 / cell);
                var mine = prints.FindAll(p => p.x > l - 0.4f && p.x < l + 10.4f && p.y > b - 0.4f && p.y < b + 11.4f);
                var mesh = Sheet(across, down,
                    (i, j) => { float x = l + i * 10f / across, z = b + j * 11f / down; return new Vector3(x, z > z1 - 0.3f ? 0.003f : Lumps(x, z, mine, drags), z); },
                    (i, j) => new Vector2((l + i * 10f / across) / 2.6f, (b + j * 11f / down) / 2.6f));
                mesh.RecalculateNormals(); mesh.RecalculateTangents();
                Unwrapping.GenerateSecondaryUVSet(mesh);
                var g = Shape("h_grass_beach", Keep(mesh), sand, Vector3.zero);
                GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
            }
        }
    }

    // Thousands of small things (pebbles, shells, bits of wood) gathered into one mesh per kind.
    static void Litter(string name, Material m, int count, float small, float big, Vector3 squash, Func<Vector3> where)
    {
        var lump = Sheet(6, 4, (i, j) =>
        {
            float a = (i % 6) * Mathf.PI / 3, b = j * Mathf.PI / 4 - Mathf.PI / 2;
            return new Vector3(Mathf.Cos(b) * Mathf.Cos(a), Mathf.Sin(b), Mathf.Cos(b) * Mathf.Sin(a)) * 0.5f;
        }, (i, j) => new Vector2(i / 6f, j / 4f));
        lump.RecalculateNormals();
        var all = new CombineInstance[count];
        for (int i = 0; i < count; i++)
            all[i] = new CombineInstance { mesh = lump, transform = Matrix4x4.TRS(where(), Quaternion.Euler(R(-15, 15), R(0, 360), R(-15, 15)), squash * R(small, big)) };
        var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        mesh.CombineMeshes(all);
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, "Assets/PH/shape" + (meshId++) + ".asset");
        Shape(name, mesh, m, Vector3.zero);
    }

    // Scans are far too fine for a phone: merge the points that fall in the same small cell.
    static readonly Dictionary<Mesh, Mesh> lightened = new Dictionary<Mesh, Mesh>();
    static Mesh Lighten(Mesh full, int cells)
    {
        if (lightened.TryGetValue(full, out var done) && done) return done;
        var v = full.vertices; var uv = full.uv;
        float cell = Mathf.Max(full.bounds.size.x, full.bounds.size.y, full.bounds.size.z) / cells;
        var found = new Dictionary<(int, int, int, int, int), int>();
        var map = new int[v.Length];
        var nv = new List<Vector3>(); var nu = new List<Vector2>();
        for (int i = 0; i < v.Length; i++)
        {
            var u = uv.Length == v.Length ? uv[i] : Vector2.zero;
            var p = v[i] / cell;
            // The picture position is part of the key, so seams in the texture stay seams.
            var key = (Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), Mathf.FloorToInt(p.z), Mathf.FloorToInt(u.x * 6), Mathf.FloorToInt(u.y * 6));
            if (!found.TryGetValue(key, out var at)) { at = nv.Count; found[key] = at; nv.Add(v[i]); nu.Add(u); }
            map[i] = at;
        }
        var t = new List<int>();
        var old = full.triangles;
        for (int i = 0; i < old.Length; i += 3)
        {
            int a = map[old[i]], b = map[old[i + 1]], c = map[old[i + 2]];
            if (a != b && b != c && a != c) t.AddRange(new[] { a, b, c });
        }
        var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(nv); mesh.SetUVs(0, nu); mesh.SetTriangles(t, 0);
        return lightened[full] = Keep(mesh);
    }

    // A scanned object set down at a spot, sized by its longest side, part-buried if asked.
    static GameObject Scan(string role, Vector3 at, float size, Vector3 turn, float sink)
    {
        var file = "Assets/PH/models/" + role + "/" + role + ".fbx";
        var importer = AssetImporter.GetAtPath(file) as ModelImporter;
        if (importer && !importer.isReadable) { importer.isReadable = true; importer.SaveAndReimport(); }
        var g = Props(role, at, 0);
        if (!g) return null;
        foreach (var f in g.GetComponentsInChildren<MeshFilter>())
        {
            if (f.sharedMesh.triangles.Length < 24000) continue;
            f.sharedMesh = Lighten(f.sharedMesh, 22);
            var hit = f.GetComponent<MeshCollider>();
            if (hit) hit.sharedMesh = f.sharedMesh;
        }
        var rs = g.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        var root = new GameObject(role).transform;
        root.position = b.center;
        g.transform.SetParent(root, true);
        root.localScale = Vector3.one * (size / Mathf.Max(b.size.x, b.size.y, b.size.z));
        root.rotation = Quaternion.Euler(turn);
        b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        root.position += new Vector3(at.x - b.center.x, at.y - b.min.y - b.size.y * sink, at.z - b.center.z);
        Debug.Log("SHOT scan " + role + " triangles " + root.GetComponentsInChildren<MeshFilter>().Sum(f => (long)f.sharedMesh.triangles.Length / 3));
        return root.gameObject;
    }
}

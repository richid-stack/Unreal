using System.Linq;
using UnityEditor;
using UnityEngine;

// The Accra night street outside the mansion wall: chop bars and kiosks under iron roofs, a tarred road,
// power poles, palms and the car he has to get back to.
public static partial class UrpStreet
{
    static void AccraStreet(Material stone)
    {
        var tar = Surface("road", new Color(0.55f, 0.55f, 0.58f));
        var walk = Surface("sidewalk", new Color(0.7f, 0.68f, 0.65f));
        var dirt = Surface("dirt", new Color(0.85f, 0.7f, 0.6f));
        var iron = Surface("iron", new Color(0.8f, 0.78f, 0.75f));
        var rust = Surface("iron", new Color(0.55f, 0.32f, 0.22f), "rustiron");
        var blockwork = Surface("plaster", new Color(0.55f, 0.53f, 0.5f), "blockwork");
        var dark = Lit("streetdark", new Color(0.05f, 0.05f, 0.055f), 0.4f, 0.35f);
        var paint = Lit("roadpaint", new Color(0.55f, 0.52f, 0.4f), 0, 0.2f);
        var lit = Glow("shoplight", new Color(1f, 0.86f, 0.62f), 0.85f);
        var tv = Glow("tvlight", new Color(0.55f, 0.72f, 1f), 0.7f);
        var sodium = Glow("streetbulb", new Color(1f, 0.68f, 0.32f), 2.2f);
        var shut = Lit("window", new Color(0.04f, 0.05f, 0.07f), 0.2f, 0.85f);

        // The road is still wet from the evening rain: it picks up the lamps and shop lights.
        tar.SetFloat("_Smoothness", 0.72f);

        // Ground from the wall out to the backs of the shops.
        Slab(-36, 36, -66, -18.2f, 0, 2, dirt, 3);
        Slab(-28, 28, -21.2f, -18.2f, 0.04f, 0.06f, walk);
        Slab(-28, 28, -28.8f, -21.2f, 0.02f, 0.04f, tar, 4);
        Slab(-28, 28, -31, -28.8f, 0.06f, 0.08f, walk);
        for (float x = -26; x < 27; x += 4) Slab(x, x + 1.8f, -25.06f, -24.94f, 0.025f, 0.008f, paint);

        // A row of shops and houses across the road, no two alike.
        Color[] washes = { new Color(0.86f, 0.62f, 0.45f), new Color(0.55f, 0.75f, 0.62f), new Color(0.55f, 0.68f, 0.85f),
                           new Color(0.9f, 0.84f, 0.66f), new Color(0.82f, 0.62f, 0.25f), new Color(0.82f, 0.8f, 0.76f) };
        var paints = washes.Select((c, i) => Surface("plaster", c, "wash" + i)).ToArray();
        string[] names = { "GOD'S TIME PHONES", "AUNTIE EFUA CHOP BAR", "MOBILE MONEY", "NO WEAPON COLD STORE", "KOJO ELECTRICALS", "BLESSED HANDS SALON", "PROVISIONS" };
        var rand = new System.Random(11);
        // Stretches of the row taken by real buildings; the plain shops fill what is left between them.
        var taken = new[] { (-18f, -8f), (-1f, 5.4f), (14f, 25f) };
        float at = -28;
        for (int n = 0; at < 26; n++)
        {
            float wide = 5.5f + (float)rand.NextDouble() * 3, tall = n % 3 == 1 ? 6.4f : 3.3f, front = -31.4f - (float)rand.NextDouble() * 0.6f;
            var next = taken.FirstOrDefault(t => t.Item2 > at);
            if (next != default)
            {
                if (at >= next.Item1 - 2.5f) { at = next.Item2; n--; continue; }
                wide = Mathf.Min(wide, next.Item1 - at);
            }
            wide = Mathf.Min(wide, 28 - at);
            float mid = at + wide / 2;
            var wall = paints[n % paints.Length];
            Box(new Vector3(mid, tall / 2, front - 2.5f), new Vector3(wide - 0.15f, tall, 5), wall);
            // Painted band along the foot, the way shop walls carry the splash of the road.
            Box(new Vector3(mid, 0.3f, front + 0.012f), new Vector3(wide - 0.15f, 0.6f, 0.02f), blockwork);
            bool open = n % 4 == 1;
            Box(new Vector3(mid - wide * 0.18f, 1.15f, front + 0.02f), new Vector3(1.7f, 2.2f, 0.06f), open ? lit : n % 2 == 0 ? iron : rust, 1);
            Box(new Vector3(mid + wide * 0.24f, 1.6f, front + 0.02f), new Vector3(1.2f, 1.0f, 0.05f), n % 5 == 2 ? tv : shut);
            for (float bar = -0.45f; bar <= 0.46f; bar += 0.15f) Box(new Vector3(mid + wide * 0.24f + bar, 1.6f, front + 0.07f), new Vector3(0.02f, 1.02f, 0.02f), dark);
            if (open) Lamp(new Vector3(mid - wide * 0.18f, 2.0f, front + 0.9f), Warm, 3.5f, 6);
            // Iron awning on two thin posts.
            var roof = Box(new Vector3(mid, 2.75f, front + 0.85f), new Vector3(wide - 0.3f, 0.05f, 1.8f), n % 3 == 0 ? rust : iron, 1.2f);
            roof.transform.rotation = Quaternion.Euler(10, 0, 0);
            foreach (var side in new[] { -1, 1 }) Box(new Vector3(mid + side * (wide / 2 - 0.35f), 1.28f, front + 1.6f), new Vector3(0.08f, 2.56f, 0.08f), dark);
            var top = Box(new Vector3(mid, tall + 0.18f, front - 2.4f), new Vector3(wide + 0.2f, 0.07f, 5.6f), n % 2 == 0 ? rust : iron, 1.2f);
            top.transform.rotation = Quaternion.Euler(n % 2 == 0 ? 5 : -5, 0, 0);
            if (tall > 4)
                for (float wx = -wide / 2 + 1.2f; wx < wide / 2 - 0.8f; wx += 1.9f)
                {
                    Box(new Vector3(mid + wx, 4.7f, front + 0.02f), new Vector3(1.1f, 1.2f, 0.05f), rand.Next(4) == 0 ? lit : shut);
                    Box(new Vector3(mid + wx, 4.05f, front + 0.1f), new Vector3(1.3f, 0.08f, 0.2f), blockwork);
                }
            // Signboard.
            float sw = Mathf.Min(wide - 1, 4.6f);
            Box(new Vector3(mid, 3.05f, front + 0.07f), new Vector3(sw, 0.55f, 0.06f), paints[(n + 3) % paints.Length]);
            Sign(names[n % names.Length], new Vector3(mid, 3.05f, front + 0.11f), sw - 0.3f);
            at += wide;
        }
        // Water tanks on the flat roofs and air conditioners on the walls.
        var tank = Lit("polytank", new Color(0.03f, 0.03f, 0.035f), 0.1f, 0.5f);
        var white = Lit("acunit", new Color(0.6f, 0.6f, 0.58f), 0.2f, 0.4f);
        for (float x = -22; x < 25; x += 11.5f)
        {
            if (taken.Any(t => x > t.Item1 - 2 && x < t.Item2 + 2)) continue;
            foreach (var side in new[] { -0.5f, 0.5f })
                foreach (var end in new[] { -0.5f, 0.5f })
                    Box(new Vector3(x + side, 3.9f, -35.5f + end), new Vector3(0.1f, 1.4f, 0.1f), dark);
            var drum = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(drum.GetComponent<Collider>());
            drum.transform.position = new Vector3(x, 5.4f, -35.5f);
            drum.transform.localScale = new Vector3(1.5f, 0.85f, 1.5f);
            drum.GetComponent<Renderer>().sharedMaterial = tank;
            Box(new Vector3(x + 2.7f, 2.35f, -31.25f), new Vector3(0.8f, 0.45f, 0.35f), white);
        }
        // The town beyond the shops: dark blocks with a few windows still lit, and the mosque.
        var far = Lit("farblock", new Color(0.09f, 0.085f, 0.095f), 0, 0.15f);
        var town = new System.Random(29);
        for (float x = -34; x < 34; x += 6.5f)
        {
            float h = 5 + (float)town.NextDouble() * 7, z = -49 - (float)town.NextDouble() * 9;
            if (Mathf.Abs(x + 3) < 12) continue;   // leave the mosque in view
            Box(new Vector3(x, h / 2, z), new Vector3(5.5f, h, 5), far);
            for (float y = 3.6f; y < h - 0.8f; y += 1.8f)
                for (float wx = -1.7f; wx <= 1.8f; wx += 1.7f)
                    if (town.Next(5) == 0) Box(new Vector3(x + wx, y, z + 2.52f), new Vector3(0.7f, 0.8f, 0.03f), lit);
        }

        // Block the gaps behind the row.
        Box(new Vector3(0, 1.4f, -39), new Vector3(60, 2.8f, 0.3f), blockwork);

        // Power poles with sagging lines, and yellow street lamps with dark stretches between them.
        for (float x = -24; x <= 25; x += 12)
        {
            var pole = Model("pole", 8, true);
            pole.position = new Vector3(x, 0, -20.6f);
            var post = pole.gameObject.AddComponent<CapsuleCollider>();
            post.radius = 0.16f; post.height = 8; post.center = Vector3.up * 4;
        }
        for (float x = -24; x < 24; x += 12)
            foreach (var (y, z) in new[] { (7.6f, -20.2f), (7.6f, -21f), (6.7f, -20.6f) })
                for (int i = 0; i < 6; i++)
                {
                    Vector3 P(float t) => new Vector3(x + 12 * t, y - 4 * 0.45f * t * (1 - t), z);
                    var a = P(i / 6f); var b = P((i + 1) / 6f);
                    var wire = Box((a + b) / 2, new Vector3((b - a).magnitude, 0.015f, 0.015f), dark);
                    wire.transform.rotation = Quaternion.FromToRotation(Vector3.right, b - a);
                    GameObjectUtility.SetStaticEditorFlags(wire, 0);
                }
        foreach (var x in new[] { -20f, -3f, 9f, 21f })
        {
            Box(new Vector3(x, 2.6f, -28.9f), new Vector3(0.14f, 5.2f, 0.14f), dark);
            Box(new Vector3(x, 5.15f, -28.3f), new Vector3(0.1f, 0.1f, 1.3f), dark);
            Box(new Vector3(x, 5.05f, -27.7f), new Vector3(0.45f, 0.14f, 0.25f), sodium);
            Lamp(new Vector3(x, 4.8f, -27.7f), new Color(1f, 0.66f, 0.3f), 14, 13, true, true);
        }

        // Life on the pavement.
        void Put(string name, float size, Vector3 pos, float yaw, bool solid = true)
        {
            var m = Model(name, size, true);
            m.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            if (!solid) return;
            var rs = m.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var box = new GameObject(name + " solid").AddComponent<BoxCollider>();
            box.transform.position = b.center; box.size = b.size * 0.92f;
        }
        Put("redhouse", 11, new Vector3(19.5f, 0, -37.2f), 0);
        Put("oldhouse", 10, new Vector3(-13, 0, -36.2f), 180);
        Put("brickshop", 20, new Vector3(2.2f, 0, -41.6f), 90);
        foreach (var x in new[] { -13f, 2.2f, 19.5f }) Lamp(new Vector3(x, 2.6f, -30.4f), Warm, 7, 9);
        Put("cart", 2.2f, new Vector3(-5, 0.06f, -29.8f), 15);
        Put("cart", 2.0f, new Vector3(12.5f, 0.06f, -30), -30);
        Put("container", 6, new Vector3(-24, 0, -35), 90);
        Put("crates", 1.4f, new Vector3(2.8f, 0.06f, -30.4f), 20);
        Put("crates", 1.2f, new Vector3(-15, 0.04f, -19), 70);
        Put("generator", 1.1f, new Vector3(9.5f, 0.06f, -30.3f), 0);
        Put("busstop", 3.2f, new Vector3(17.5f, 0.06f, -30.1f), 0);
        Put("dumpster", 1.9f, new Vector3(-10.5f, 0.06f, -30.2f), 90);
        Put("container2", 6, new Vector3(25.5f, 0, -20.2f), 0);
        Put("mosque", 30, new Vector3(-3, 0, -56), 0, false);
        foreach (var x in new[] { -13f, 6f, 15f }) Put("bush", 1.5f, new Vector3(x, 0, -18.9f), x * 40, false);
        Put("lamppole", 5, new Vector3(-14, 0.06f, -30.6f), 0, false);
        Put("lamppole", 5, new Vector3(3.5f, 0.06f, -30.6f), 0, false);

        // Trunks only are solid; the leaves hang over.
        foreach (var (name, size, x, z) in new[] { ("palm", 7.5f, -22f, -19.4f), ("palm", 6.5f, 20f, -19.6f), ("palm", 8f, 27f, -30f), ("tree", 6f, -27f, -23f), ("tree", 5.5f, 24f, -16f), ("palm", 7f, -24f, -14f), ("palm2", 6f, 14f, -19.5f), ("palm2", 7f, -27f, -31f) })
        {
            Put(name, size, new Vector3(x, 0, z), x * 29, false);
            var trunk = new GameObject("trunk").AddComponent<CapsuleCollider>();
            trunk.transform.position = new Vector3(x, 1.5f, z); trunk.radius = 0.22f; trunk.height = 3;
        }

        // His way out: a car under a cover, parked in the dark.
        Props("car", new Vector3(-23, 0.02f, -26.8f), 90);

        Barrier(new Vector3(-28.5f, 3, -30), new Vector3(1, 10, 24));
        Barrier(new Vector3(28.5f, 3, -30), new Vector3(1, 10, 24));
    }

    // Painted lettering on a board that faces the road (+z).
    static void Sign(string words, Vector3 at, float wide)
    {
        var font = Resources.Load<Font>("UI/rajdhani");
        var t = new GameObject("sign " + words).AddComponent<TextMesh>();
        t.font = font; t.text = words; t.fontSize = 64; t.anchor = TextAnchor.MiddleCenter;
        t.color = new Color(0.1f, 0.07f, 0.06f);
        t.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        float each = 0.055f;
        float length = words.Sum(c => { font.RequestCharactersInTexture(words, 64); return font.GetCharacterInfo(c, out var info, 64) ? info.advance : 32; }) * each * 0.1f;
        t.characterSize = each * Mathf.Min(1, wide / Mathf.Max(length, 0.1f));
        t.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 180, 0));
    }
}

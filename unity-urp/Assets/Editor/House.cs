using UnityEditor;
using UnityEngine;

// The ground floor: living room, dining room and kitchen, study and bedroom, with the evidence in them.
public static partial class UrpStreet
{
    const float Floor = 0.15f, Ceiling = 3.35f;

    // A wall along x or z with doorways cut into it (each given as the start of a 1.6 m gap).
    static void Partition(bool alongZ, float at, float from, float to, Material m, Material trim, params float[] doors)
    {
        const float wide = 1.6f, high = 2.4f, thick = 0.18f;
        void Piece(float a, float b, float y0, float y1, Material mat, float t)
        {
            if (b - a < 0.02f) return;
            var c = new Vector3(alongZ ? at : (a + b) / 2, (y0 + y1) / 2, alongZ ? (a + b) / 2 : at);
            Box(c, alongZ ? new Vector3(t, y1 - y0, b - a) : new Vector3(b - a, y1 - y0, t), mat);
        }
        float start = from;
        foreach (var d in doors)
        {
            Piece(start, d, Floor, Ceiling, m, thick);
            Piece(d, d + wide, Floor + high, Ceiling, m, thick);
            // Door frame.
            Piece(d - 0.07f, d, Floor, Floor + high, trim, thick + 0.05f);
            Piece(d + wide, d + wide + 0.07f, Floor, Floor + high, trim, thick + 0.05f);
            Piece(d - 0.07f, d + wide + 0.07f, Floor + high, Floor + high + 0.09f, trim, thick + 0.05f);
            Piece(start, d - 0.07f, Floor, Floor + 0.11f, trim, thick + 0.03f);   // skirting
            start = d + wide;
        }
        Piece(start, to, Floor, Ceiling, m, thick);
        Piece(start + 0.07f, to, Floor, Floor + 0.11f, trim, thick + 0.03f);
    }

    // Stand a thing on whatever is under the spot.
    static void Put(string model, float x, float z, float yaw)
    {
        Physics.SyncTransforms();
        float y = Physics.Raycast(new Vector3(x, 2.3f, z), Vector3.down, out var under, 3) ? under.point.y : Floor;
        Props(model, new Vector3(x, y, z), yaw);
    }

    static void Table(float x, float z, float wide, float deep, Material top, Material legs)
    {
        Box(new Vector3(x, Floor + 0.74f, z), new Vector3(wide, 0.05f, deep), top, 1);
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                Box(new Vector3(x + sx * (wide / 2 - 0.07f), Floor + 0.36f, z + sz * (deep / 2 - 0.07f)), new Vector3(0.06f, 0.72f, 0.06f), legs);
    }

    static Clue Evidence(string title, string text, float x, float z, float from, bool locked, GameObject shown)
    {
        Physics.SyncTransforms();
        var at = new Vector3(x, Physics.Raycast(new Vector3(x, from, z), Vector3.down, out var under, 3) ? under.point.y : Floor, z);
        var clue = new GameObject("clue " + title).AddComponent<Clue>();
        clue.transform.position = at + Vector3.up * 0.06f;
        clue.title = title; clue.text = text; clue.locked = locked;
        if (shown) { shown.transform.position += at; shown.transform.SetParent(clue.transform, true); GameObjectUtility.SetStaticEditorFlags(shown, 0); }
        return clue;
    }

    // A small flat object made of a box or two, built round the origin and moved onto its surface.
    static GameObject Item(Material m, params (Vector3 at, Vector3 size)[] parts)
    {
        var root = new GameObject("item");
        foreach (var p in parts)
        {
            var b = Box(p.at, p.size, m);
            Object.DestroyImmediate(b.GetComponent<Collider>());
            GameObjectUtility.SetStaticEditorFlags(b, 0);
            b.transform.SetParent(root.transform, true);
        }
        return root;
    }

    static void House(Material wall, Material stone, Material dark, Material glow)
    {
        var wood = Surface("deck", new Color(0.5f, 0.36f, 0.26f), "trim");
        Partition(true, -1.5f, 8.3f, 18.7f, wall, wood, 9.8f);
        Partition(true, 5.5f, 8.3f, 18.7f, wall, wood, 9.6f);
        Partition(false, 14f, 5.6f, 10.7f, wall, wood, 6.1f);
        foreach (var at in new[] { new Vector2(-7, 13), new Vector2(2, 13), new Vector2(8, 11), new Vector2(8, 16.5f) })
        {
            Box(new Vector3(at.x, Ceiling - 0.02f, at.y), new Vector3(0.45f, 0.04f, 0.45f), glow);
            Lamp(new Vector3(at.x, 2.9f, at.y), Warm, 3, 7.5f, false, false);
        }

        // Dining room and kitchen.
        Table(1.6f, 13.6f, 1f, 1.7f, wood, dark);
        Put("dining_chair_02", 0.55f, 13.6f, 90);
        Put("dining_chair_02", 2.65f, 13.6f, -90);
        Put("dining_chair_02", 1.6f, 14.55f, 180);
        Put("wine_bottles_01", 1.95f, 13.8f, 20);
        Put("brass_candleholders", 1.3f, 18.35f, 180);
        Put("vintage_grandfather_clock_01", -0.7f, 18.35f, 180);
        Put("painted_wooden_cabinet", 1.3f, 18.35f, 180);
        Box(new Vector3(4.2f, 0.6f, 16.2f), new Vector3(1.1f, 0.9f, 2.6f), wall);
        Box(new Vector3(4.2f, 1.09f, 16.2f), new Vector3(1.3f, 0.08f, 2.8f), stone, 1);
        Put("fancy_picture_frame_01", 4.2f, 17.1f, -90);
        Put("jug_01", 4.2f, 15.3f, 0);

        // Study.
        Table(8.9f, 11.4f, 0.75f, 1.7f, wood, dark);
        Put("GreenChair_01", 9.85f, 11.4f, -90);
        Put("desk_lamp_arm_01", 8.85f, 12.05f, 210);
        Lamp(new Vector3(8.8f, 1.5f, 11.9f), Warm, 1.6f, 3.5f);
        Put("steel_frame_shelves_01", 10.4f, 13.2f, -90);
        Put("side_table_01", 6.2f, 13.45f, 0);
        Put("Television_01", 6.2f, 13.45f, 180);
        Put("cardboard_box_01", 6.1f, 8.9f, 25);
        // The safe: a steel box with a dial, in the corner.
        Box(new Vector3(10.35f, Floor + 0.42f, 9.0f), new Vector3(0.62f, 0.84f, 0.62f), dark);
        Box(new Vector3(10.02f, Floor + 0.5f, 9.0f), new Vector3(0.04f, 0.14f, 0.14f), stone);
        Box(new Vector3(10.0f, Floor + 0.5f, 9.18f), new Vector3(0.05f, 0.03f, 0.14f), stone);

        // Bedroom.
        Put("GothicBed_01", 9.3f, 17.4f, 180);
        Put("ClassicNightstand_01", 7.75f, 18.35f, 180);
        Put("vintage_cabinet_01", 6.25f, 18.3f, 180);

        // Pictures, rugs and curtains, so the rooms look lived in.
        var frame = Lit("frame", new Color(0.12f, 0.08f, 0.05f), 0.1f, 0.45f);
        var rugRed = Lit("rug_red", new Color(0.22f, 0.05f, 0.04f), 0, 0.04f);
        var curtain = Lit("curtain", new Color(0.3f, 0.24f, 0.17f), 0, 0.08f);
        var tones = new[] { new Color(0.45f, 0.26f, 0.08f), new Color(0.06f, 0.2f, 0.22f), new Color(0.35f, 0.33f, 0.28f) };
        int hung = 0;
        void Picture(Vector3 at, Vector3 facing, float w, float h)
        {
            var side = Vector3.Cross(Vector3.up, facing);
            Vector3 Size(float wide, float tall, float thick) => new Vector3(Mathf.Abs(side.x) * wide + Mathf.Abs(facing.x) * thick, tall, Mathf.Abs(side.z) * wide + Mathf.Abs(facing.z) * thick);
            Box(at + facing * 0.11f, Size(w, h, 0.04f), frame);
            Box(at + facing * 0.135f, Size(w - 0.14f, h - 0.14f, 0.012f), Lit("picture" + hung, tones[hung % 3], 0, 0.35f));
            hung++;
        }
        Picture(new Vector3(-1.5f, 1.85f, 14.2f), Vector3.right, 1.5f, 1f);
        Picture(new Vector3(-1.5f, 1.85f, 14.2f), Vector3.left, 1f, 1.3f);
        Picture(new Vector3(5.5f, 1.85f, 13.2f), Vector3.left, 1.3f, 0.9f);
        Picture(new Vector3(8.8f, 1.95f, 14f), Vector3.back, 1.2f, 0.8f);
        Picture(new Vector3(5.5f, 1.85f, 16.4f), Vector3.right, 0.8f, 1.1f);
        Picture(new Vector3(2.6f, 1.9f, 18.75f), Vector3.back, 0.7f, 0.9f);
        Box(new Vector3(1.6f, Floor + 0.006f, 13.6f), new Vector3(2.8f, 0.012f, 3f), rugRed);
        Box(new Vector3(8.6f, Floor + 0.006f, 16.8f), new Vector3(3f, 0.012f, 2.6f), rugRed);
        foreach (var x in new[] { -10.35f, -2.05f, 6.05f, 10.35f })
            for (int fold = 0; fold < 5; fold++)
                Object.DestroyImmediate(Box(new Vector3(x - 0.2f + fold * 0.1f, 1.7f, 8.4f + (fold % 2) * 0.05f), new Vector3(0.1f, 3.1f, 0.05f), curtain).GetComponent<Collider>());

        // ---- the evidence ----
        var paper = Lit("paper", new Color(0.78f, 0.74f, 0.62f), 0, 0.15f);
        var cover = Lit("ledger", new Color(0.09f, 0.16f, 0.12f), 0, 0.35f);
        var steel = Lit("frames", new Color(0.5f, 0.45f, 0.35f), 0.9f, 0.7f);
        var screen = Glow("phonescreen", new Color(0.55f, 0.75f, 1f), 1.1f);

        var ledger = Item(cover, (new Vector3(0, 0.02f, 0), new Vector3(0.36f, 0.04f, 0.26f)));
        Item(paper, (new Vector3(0, 0.043f, 0), new Vector3(0.33f, 0.006f, 0.23f))).transform.SetParent(ledger.transform, true);
        Evidence("SHIPPING LEDGER", "Forty containers cleared Tema port this month.\nThe official list shows only twelve.\n\nAcross the last page, in red: K. ASANTE HAS THE COPIES.",
            1.3f, 13.25f, 2.3f, false, ledger);

        var glasses = Item(steel, (new Vector3(-0.04f, 0.012f, 0), new Vector3(0.06f, 0.008f, 0.045f)), (new Vector3(0.04f, 0.012f, 0), new Vector3(0.06f, 0.008f, 0.045f)),
            (new Vector3(0, 0.012f, 0), new Vector3(0.025f, 0.006f, 0.006f)), (new Vector3(0.075f, 0.012f, -0.06f), new Vector3(0.008f, 0.006f, 0.1f)));
        Evidence("BROKEN GLASSES", "Wire frames, one lens cracked. Drops of blood lead from the desk to the door.\n\nKofi Asante, the port auditor missing since Tuesday, wore glasses like these.",
            7.7f, 11.2f, 1.0f, false, glasses);
        var spill = new GameObject("old blood").transform;
        spill.position = new Vector3(7.7f, Floor, 11.2f);
        spill.gameObject.AddComponent<Bloodstain>().to = new Vector3(6.2f, Floor, 10.4f);

        var phone = Item(dark, (new Vector3(0, 0.008f, 0), new Vector3(0.075f, 0.016f, 0.15f)));
        Item(screen, (new Vector3(0, 0.018f, 0), new Vector3(0.066f, 0.002f, 0.135f))).transform.SetParent(phone.transform, true);
        Evidence("A PHONE, STILL UNLOCKED", "Last message, 01:52, from a number with no name:\n\n\"The auditor talks tonight. Move him before light.\nNot the house. The water.\"",
            7.75f, 18.2f, 2.3f, false, phone);

        Evidence("THE STOPPED CLOCK", "The clock was stopped by hand at 2:40.\n\nA slip is wedged behind the pendulum door:\n\"Safe - same as the clock. Canoe leaves on the tide.\"",
            -0.7f, 17.75f, 1.0f, false, null).transform.position += Vector3.up * 0.8f;

        var slip = Item(paper, (new Vector3(0, 0.004f, 0), new Vector3(0.1f, 0.006f, 0.2f)));
        Evidence("FUEL RECEIPT", "Outboard fuel, 60 litres, paid in cash yesterday.\n\nJAMESTOWN LANDING BEACH.",
            8.75f, 10.9f, 2.3f, false, slip);

        Evidence("THE SAFE: A PHOTOGRAPH", "Kofi Asante, tied, a cut over one eye, alive.\nHe is sitting on wet boards among fishing nets.\n\nBehind him, painted on the wood: ADOM.",
            9.95f, 9.0f, 0.5f, true, null).transform.position += Vector3.up * 0.4f;
    }
}

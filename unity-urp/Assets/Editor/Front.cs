using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// The heroes, and the front screen where one is chosen.
public static partial class UrpStreet
{
    static readonly (string model, string name, string line)[] Cast =
    {
        ("Military_Male_01", "THE DRIFTER", "Ex-army. No address. Reads a room before he enters it."),
        ("Military_Female_01", "THE SERGEANT", "Twelve years in uniform. Does not ask twice."),
        ("Military_Male_03", "THE OPERATOR", "Works alone, after dark, and leaves nothing behind."),
        ("Military_Female_02", "THE TRACKER", "If someone took him, she will find the road they used."),
    };

    static string HeroPath(string who) => "Assets/PH/people/" + who + "/" + who + ".fbx";

    // The other heroes ride along, switched off, for HeroSwap to put on the player.
    static void Wardrobe(GameObject player)
    {
        var swap = player.AddComponent<HeroSwap>();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath(Cast[0].model)).transform;
        var names = Enumerable.Range(0, model.childCount).Select(i => model.GetChild(i).name).ToHashSet();
        swap.body = Enumerable.Range(0, player.transform.childCount).Select(i => player.transform.GetChild(i).gameObject).Where(c => names.Contains(c.name)).ToArray();
        var others = new List<GameObject>();
        var avatars = new List<Avatar>();
        foreach (var c in Cast.Skip(1))
        {
            Humanoid(HeroPath(c.model));
            var g = Hero(player.transform.position, c.model);
            g.name = "Wardrobe " + c.model;
            avatars.Add(g.GetComponent<Animator>().avatar);
            g.SetActive(false);
            others.Add(g);
        }
        swap.others = others.ToArray(); swap.avatars = avatars.ToArray();
    }

    public static void RenderMenu()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var idle = PlayerClips()[0];

        var floor = Lit("menu_floor", new Color(0.09f, 0.09f, 0.1f), 0.1f, 0.82f);
        Box(new Vector3(0, -0.5f, 0), new Vector3(40, 1, 40), floor);
        Box(new Vector3(0, 4, 7), new Vector3(40, 10, 1), Lit("menu_wall", new Color(0.05f, 0.045f, 0.045f), 0, 0.15f));

        var heroes = new List<GameObject>();
        foreach (var c in Cast)
        {
            Humanoid(HeroPath(c.model));
            var g = Hero(new Vector3(0.9f, 0, 0), c.model);
            g.name = c.name;
            g.transform.rotation = Quaternion.Euler(0, 196, 0);
            var animator = g.GetComponent<Animator>();
            var play = g.AddComponent<StandIdle>();
            play.clip = idle;
            animator.applyRootMotion = false;
            heroes.Add(g);
        }

        void Spot(Vector3 at, Vector3 look, Color colour, float power, float angle, bool shadow)
        {
            var l = new GameObject("spot").AddComponent<Light>();
            l.type = LightType.Spot; l.transform.position = at; l.transform.LookAt(look);
            l.color = colour; l.intensity = power; l.range = 20; l.spotAngle = angle; l.innerSpotAngle = angle * 0.4f;
            l.shadows = shadow ? LightShadows.Soft : LightShadows.None;
        }
        Spot(new Vector3(-1.6f, 3.4f, -2.2f), new Vector3(0.9f, 1.3f, 0), new Color(1f, 0.82f, 0.62f), 32, 48, true);   // key
        Spot(new Vector3(3.4f, 2.8f, 2.2f), new Vector3(0.9f, 1.4f, 0), new Color(1f, 0.12f, 0.08f), 70, 55, false);    // red edge
        Spot(new Vector3(-2.6f, 2.2f, 2.4f), new Vector3(0.9f, 1.2f, 0), new Color(0.25f, 0.45f, 1f), 40, 60, false);   // cold edge
        Spot(new Vector3(0, 5, 3), new Vector3(-1, 0, 7), new Color(0.8f, 0.2f, 0.15f), 25, 80, false);                 // on the wall
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.04f, 0.045f, 0.06f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.04f; RenderSettings.fogColor = new Color(0.015f, 0.014f, 0.018f);

        var cam = new GameObject("Cam").AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.transform.position = new Vector3(0, 1.25f, -3.4f);
        cam.transform.rotation = Quaternion.Euler(2, 0, 0);
        cam.fieldOfView = 36; cam.nearClipPlane = 0.1f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        cam.gameObject.AddComponent<AudioListener>();
        var data = cam.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, "Assets/PH/menu_look.asset");
        var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.7f); bloom.threshold.Override(1f);
        var colour = profile.Add<ColorAdjustments>(true); colour.contrast.Override(14); colour.saturation.Override(-22); colour.postExposure.Override(0.2f);
        var grain = profile.Add<FilmGrain>(true); grain.intensity.Override(0.5f); grain.type.Override(FilmGrainLookup.Medium3);
        var edge = profile.Add<Vignette>(true); edge.intensity.Override(0.42f); edge.smoothness.Override(0.5f);
        foreach (var part in profile.components) AssetDatabase.AddObjectToAsset(part, profile);
        var volume = new GameObject("Look").AddComponent<Volume>();
        volume.isGlobal = true; volume.sharedProfile = profile;

        // ---- the writing on top, laid out for a 1600 x 720 phone ----
        var font = Resources.Load<Font>("UI/bebas");
        var canvas = new GameObject("Screen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 0.5f;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1600, 720); scaler.matchWidthOrHeight = 1;
        new GameObject("Events", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.EventSystems.StandaloneInputModule));

        RectTransform Place(GameObject g, Vector2 anchor, Vector2 at, Vector2 size)
        {
            var r = g.GetComponent<RectTransform>();
            r.SetParent(canvas.transform, false);
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = at; r.sizeDelta = size;
            return r;
        }
        Image Block(Vector2 anchor, Vector2 at, Vector2 size, Color c)
        {
            var g = new GameObject("block", typeof(Image));
            Place(g, anchor, at, size);
            var i = g.GetComponent<Image>(); i.color = c; i.raycastTarget = false;
            return i;
        }
        Text Write(string words, Vector2 anchor, Vector2 at, Vector2 size, int height, Color c, TextAnchor side)
        {
            var g = new GameObject("text", typeof(Text));
            Place(g, anchor, at, size);
            var t = g.GetComponent<Text>();
            t.font = font; t.text = words; t.fontSize = height; t.color = c; t.alignment = side; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
        Button Press(string words, Vector2 anchor, Vector2 at, Vector2 size, int height, Color back)
        {
            var g = new GameObject(words, typeof(Image), typeof(Button));
            var r = Place(g, anchor, at, size);
            g.GetComponent<Image>().color = back;
            var t = Write(words, anchor, at, size, height, new Color(0.93f, 0.9f, 0.84f), TextAnchor.MiddleCenter);
            t.rectTransform.SetParent(r, false);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            return g.GetComponent<Button>();
        }

        Vector2 tl = new Vector2(0, 1), bl = Vector2.zero, br = new Vector2(1, 0), bm = new Vector2(0.5f, 0);
        var paper = new Color(0.93f, 0.9f, 0.84f);
        var blood = new Color(0.72f, 0.08f, 0.05f);
        Write("NIGHT VILLA", tl, new Vector2(70, -30), new Vector2(640, 130), 128, paper, TextAnchor.UpperLeft);
        Block(tl, new Vector2(72, -162), new Vector2(430, 7), blood);
        Write("NOBODY SENT HIM.  NOBODY WILL.", tl, new Vector2(72, -178), new Vector2(640, 40), 30, new Color(paper.r, paper.g, paper.b, 0.6f), TextAnchor.UpperLeft);

        Write("THE JOB", tl, new Vector2(72, -240), new Vector2(300, 40), 30, blood, TextAnchor.UpperLeft);
        var jobs = new[] { "THE VILLA", "THE WAREHOUSE", "THE SHORE" };
        var missions = jobs.Select((j, i) => Press(j, tl, new Vector2(72, -282 - i * 82), new Vector2(390, 70), 38, new Color(0, 0, 0, 0.6f))).ToArray();

        var nameText = Write(Cast[0].name, bm, new Vector2(145, 92), new Vector2(520, 70), 60, paper, TextAnchor.MiddleCenter);
        var lineText = Write(Cast[0].line, bm, new Vector2(145, 30), new Vector2(620, 60), 27, new Color(paper.r, paper.g, paper.b, 0.65f), TextAnchor.UpperCenter);
        var previous = Press("<", bm, new Vector2(-160, 95), new Vector2(72, 72), 48, new Color(0, 0, 0, 0.6f));
        var next = Press(">", bm, new Vector2(450, 95), new Vector2(72, 72), 48, new Color(0, 0, 0, 0.6f));
        var start = Press("GO IN", br, new Vector2(-60, 60), new Vector2(300, 110), 66, new Color(blood.r, blood.g, blood.b, 0.95f));
        var loading = Write("", br, new Vector2(-60, 185), new Vector2(300, 40), 30, paper, TextAnchor.MiddleCenter);

        var menu = new GameObject("Menu").AddComponent<Menu>();
        menu.heroes = heroes.ToArray();
        menu.heroNames = Cast.Select(c => c.name).ToArray();
        menu.heroLines = Cast.Select(c => c.line).ToArray();
        menu.previous = previous; menu.next = next; menu.start = start; menu.missions = missions;
        menu.nameText = nameText; menu.lineText = lineText; menu.loading = loading;
        menu.scenes = new[] { "villa", "warehouse", "harbour" };
        missions[0].image.color = new Color(0.62f, 0.06f, 0.04f, 0.95f);
        EditorSceneManager.SaveScene(scene, "Assets/PH/menu.unity");

        // Stills of each hero on the screen.
        AnimationMode.StartAnimationMode();
        for (int i = 0; i < heroes.Count; i++)
        {
            for (int k = 0; k < heroes.Count; k++) heroes[k].SetActive(k == i);
            var graph = UnityEngine.Playables.PlayableGraph.Create();
            var play = UnityEngine.Animations.AnimationClipPlayable.Create(graph, idle);
            UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "o", heroes[i].GetComponent<Animator>()).SetSourcePlayable(play);
            AnimationMode.BeginSampling();
            AnimationMode.SamplePlayableGraph(graph, 0, idle.length * 0.3f);
            AnimationMode.EndSampling();
            nameText.text = Cast[i].name; lineText.text = Cast[i].line;
            Canvas.ForceUpdateCanvases();
            Snap(cam, "menu_" + (i + 1), 4);
            graph.Destroy();
        }
        AnimationMode.StopAnimationMode();
    }
}

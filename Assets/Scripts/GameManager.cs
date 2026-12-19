using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Prototype game loop. Everything (world, UI, audio) is built from code with stock primitives,
// so there is nothing to hand-wire in the scene. Data comes from Resources/customers.json.
public class GameManager : MonoBehaviour
{
    // ---------- tunables: all of these now come from Resources/game-params.json (see GameConfig.cs for defaults) ----------
    GameParams P => Rules.P;
    int MaxLine => P.round.maxCustomersInLine;
    float SpawnGap => P.round.spawnGapSeconds;
    float WalkSpeed => P.movement.walkSpeed;
    float LineStartX => P.movement.lineStartX;
    float LineSpacing => P.movement.lineSpacing;
    float SpawnX => P.movement.spawnX;
    float DoorX => P.movement.doorX;
    float DoorZ => P.movement.doorZ;
    float LeaveSpeed => P.movement.leaveSpeed;
    float[] PatienceMult => P.stages.patienceMultiplier;
    int[] ClassicTarget => P.stages.classicTarget;
    int EndlessBaseTarget => P.endless.baseTarget;
    float EndlessGrowth => P.endless.growth;
    GameText T = new GameText();                       // all player-facing text, from Resources/game-text.json
    string StageName(int s) => T.StageName(s);
    static readonly Key[] SlotKeys = { Key.Q, Key.W, Key.E, Key.R, Key.U, Key.I, Key.O, Key.P };
    static readonly string[] SlotLabels = { "Q", "W", "E", "R", "U", "I", "O", "P" };

    enum State { Menu, Playing, Paused, Confirm, Result }

    class Cust
    {
        public CustomerDef def; public OrderDef order; public string[] ids;
        public bool isSuper, atFront, leaving;
        public float patience, frontTime, leaveT, vanishT;
        public GameObject go; public float baseY;
        public RectTransform bubble; public Image bubbleBg; public Text bubbleText; public RectTransform bar; public Outline bubbleFrame;
        public Transform shadow; public bool billboard; public float headY = 1.9f;   // headY: world height of the top of the picture
    }

    class Row { public RectTransform card; public Image icon; public Text name; public Image tick1, tick2; }

    // ---------- data ----------
    GameDataRoot data;
    Dictionary<string, IngredientDef> ing;

    // ---------- scene/ui refs ----------
    Camera cam; Canvas canvas; RectTransform canvasRect; Font font, titleFont; Material baseMat, spriteMat;
    Image[] panelHi = new Image[4];     // yellow highlight bar behind the selected menu item
    CanvasGroup hudGroup, panelGroup;
    GameObject panelRoot;
    Text panelTitle, panelSub; Text[] panelItems = new Text[4];
    Text timerText, scoreText, stageText, buffText, popupText, boxTitle, wrongText;
    Image buffBar, timerFill; Image[] btnBg = new Image[8], btnShape = new Image[8]; Text[] btnName = new Text[8];
    Dictionary<string, Sprite> shapes;
    Row[] rows = new Row[6]; Image crossImg;
    GameObject orderBox; RectTransform orderRt;
    Sprite tickSprite, crossSprite, whiteSprite;
    Transform bubbleRoot;
    GameObject tigerStand, tigerSleep; Transform tigerShadow;   // the stall tiger and the sleeping-in-bed picture shown on the win screen
    Transform oyenStar, busT; float busBounce; Sprite shadowSprite;

    // ---------- audio ----------
    AudioSource audioSrc, bgmSrc; AudioClip[] notes = new AudioClip[8]; AudioClip kaching, crumple, buzz, blip, fanfare, tickClip, tockClip;
    int lastTickSecond = -1;
    float serveAt = -1f;                 // when the finished order is served (-1 = nothing pending)

    // ---------- state ----------
    State state = State.Menu;
    bool endless; int stage = 1; int round = 1;
    int score, bankedScore, target;
    float roundTime, buffTimer, spawnTimer, popupT, wrongT;
    readonly List<Cust> custs = new List<Cust>();
    string[] layout = new string[8];
    readonly List<string> selection = new List<string>();
    int wrongKeys, discards;
    float[] pressUntil = new float[8];            // Time.unscaledTime until which each button shows its pressed look
    Outline[] btnGlow = new Outline[8];           // yellow outline around each button while pressed
    float autoMenuTimer = -1f;

    // panel
    string[] panelStrings = new string[0]; int panelSel; Action<int> panelCb; Action panelBack; bool panelOpen;
    // confirm
    Action confirmYes;

    int StageLevel => endless ? Mathf.Min(5, (round + 1) / 2) : stage;

    // Creates the game automatically when any scene loads, so no scene wiring is needed.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindAnyObjectByType<GameManager>() == null)
            new GameObject("GameManager").AddComponent<GameManager>();
    }

    void Awake()
    {
        // Unity WebGL captures keyboard input by default, so Space/Backspace do not scroll the page or navigate back.
        Application.targetFrameRate = 60;
    }

    void Start()
    {
        Rules.P = GameParams.Load();
        T = GameText.Load();
        data = GameDataRoot.Load();
        if (data == null) { enabled = false; return; }
        ing = data.ingredients.ToDictionary(i => i.id);
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        titleFont = Resources.Load<Font>(data.assets.font);   // Luckiest Guy (Apache 2.0, Assets/ThirdParty/LuckiestGuy/LICENSE.txt)
        if (titleFont == null) titleFont = font;
        stage = Mathf.Clamp(PlayerPrefs.GetInt("classic_stage", 1), 1, 5);
        BuildSprites();
        BuildAudio();
        BuildWorld();
        BuildUI();
        ShowMainMenu();
    }

    // =====================================================================================
    // Building
    // =====================================================================================
    void BuildSprites()
    {
        whiteSprite = MakeSprite(t => { for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) t.SetPixel(x, y, Color.white); }, 8);
        tickSprite = MakeSprite(t => { Line(t, 10, 32, 26, 14); Line(t, 26, 14, 54, 52); }, 64);
        crossSprite = MakeSprite(t => { Line(t, 14, 14, 50, 50); Line(t, 14, 50, 50, 14); }, 64);

        // One distinct silhouette per ingredient, so food can be matched by shape (placeholder for real art).
        shapes = new Dictionary<string, Sprite>
        {
            { "nasi",         ShapeSprite((u, v) => u * u + v * v < 0.81f) },                                              // circle
            { "nasi_biryani", ShapeSprite((u, v) => { float r2 = u * u + v * v; return r2 < 0.85f && r2 > 0.2f; }) },     // ring
            { "ayam",         ShapeSprite((u, v) => v > -0.8f && Mathf.Abs(u) < (0.95f - v) / 1.75f * 0.95f) },           // triangle
            { "daging",       ShapeSprite((u, v) => Mathf.Abs(u) < 0.75f && Mathf.Abs(v) < 0.75f) },                      // square
            { "mutton",       ShapeSprite((u, v) => Mathf.Abs(u) + Mathf.Abs(v) < 0.95f) },                               // diamond
            { "sotong",       ShapeSprite(StarInside) },                                                                   // star
            { "telur",        ShapeSprite((u, v) => (u / 0.68f) * (u / 0.68f) + (v / 0.92f) * (v / 0.92f) < 1f) },        // oval
            { "peria",        ShapeSprite((u, v) => Mathf.Abs(v) < 0.86f && 0.866f * Mathf.Abs(u) + 0.5f * Mathf.Abs(v) < 0.86f) }, // hexagon
            { "tandoori",     ShapeSprite((u, v) => u * u + v * v < 0.85f && v > -0.1f) },                                 // half disc
            { "lambshank",    ShapeSprite((u, v) => v > -0.8f && v < 0.8f && Mathf.Abs(u) < 0.35f + (v + 0.8f) * 0.35f) }, // trapezoid
            { "bendi",        ShapeSprite((u, v) => CapsuleInside((u - v) * 0.7071f, (u + v) * 0.7071f)) },                // slanted pill
            { "cabbage",      ShapeSprite((u, v) => (Mathf.Abs(u) < 0.3f && Mathf.Abs(v) < 0.9f) || (Mathf.Abs(v) < 0.3f && Mathf.Abs(u) < 0.9f)) }, // plus
            { "papadam",      ShapeSprite((u, v) => u * u + v * v < 0.85f && (u - 0.42f) * (u - 0.42f) + v * v > 0.6f) },  // crescent
            { "kuah",         ShapeSprite(DropInside) },                                                                   // droplet
            { "sambal",       ShapeSprite(HeartInside) },                                                                  // heart
        };
    }

    // Ingredient box: the painted panel (path in customers.json), or the plain white square if it is missing.
    Sprite panelSprite;
    Sprite PanelSprite()
    {
        if (panelSprite != null) return panelSprite;
        var tex = Resources.Load<Texture2D>(data.assets.buttonPanel);
        if (tex == null) return panelSprite = whiteSprite;
        tex.filterMode = FilterMode.Bilinear; tex.wrapMode = TextureWrapMode.Clamp;
        return panelSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    // White rounded rectangle, nine-sliced, so one small texture gives any size with the same corner radius. Tint it with Image.color.
    Sprite roundedSprite;
    Sprite RoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;
        const int N = 64, R = 24;       // texture size and its corner radius in texels
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false); var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, R, N - R), cy = Mathf.Clamp(y + 0.5f, R, N - R);
                float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                px[y * N + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(R - d + 0.5f));   // 1 texel of anti-aliasing
            }
        t.SetPixels(px); t.Apply(); t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
        return roundedSprite = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
    }

    // Painted ingredient art (the "sprite" path of the ingredient in customers.json) if present, otherwise the placeholder silhouette.
    Dictionary<string, Sprite> foodArt = new Dictionary<string, Sprite>();
    string IngredientPath(string id) => ing != null && ing.TryGetValue(id, out var d) && !string.IsNullOrEmpty(d.sprite) ? d.sprite : "Art/ing_" + id;
    Sprite ShapeOf(string id)
    {
        if (!foodArt.TryGetValue(id, out var art))
        {
            var tex = Resources.Load<Texture2D>(IngredientPath(id));
            art = null;
            if (tex != null)
            {
                tex.filterMode = FilterMode.Bilinear; tex.wrapMode = TextureWrapMode.Clamp;
                art = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            foodArt[id] = art;
        }
        if (art != null) return art;
        return shapes != null && shapes.TryGetValue(id, out var s) ? s : whiteSprite;
    }
    bool HasFoodArt(string id) { ShapeOf(id); return foodArt.TryGetValue(id, out var a) && a != null; }

    // u and v run from -1 to 1 across the sprite. 2x2 supersampling keeps the edges smooth.
    static Sprite ShapeSprite(Func<float, float, bool> inside)
    {
        const int N = 64;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < 2; sy++)
                    for (int sx = 0; sx < 2; sx++)
                    {
                        float u = (x + (sx + 0.5f) / 2f) / N * 2f - 1f;
                        float v = (y + (sy + 0.5f) / 2f) / N * 2f - 1f;
                        if (inside(u, v)) hit++;
                    }
                px[y * N + x] = new Color(1f, 1f, 1f, hit / 4f);
            }
        t.SetPixels(px); t.Apply();
        t.filterMode = FilterMode.Bilinear; t.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
    }

    static bool StarInside(float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        if (r < 0.0001f) return true;
        float sector = 2f * Mathf.PI / 5f;
        float a = Mathf.Repeat(Mathf.Atan2(v, u) - Mathf.PI / 2f, sector) / sector;   // 0 at a point, 0.5 at a valley
        float d = Mathf.Min(a, 1f - a) * 2f;                                           // 0 at a point, 1 at a valley
        return r < Mathf.Lerp(0.98f, 0.42f, d);
    }

    static bool CapsuleInside(float u, float v)
    {
        float cy = Mathf.Clamp(v, -0.55f, 0.55f);
        return u * u + (v - cy) * (v - cy) < 0.38f * 0.38f;
    }

    static bool DropInside(float u, float v)
    {
        if (u * u + (v + 0.28f) * (v + 0.28f) < 0.62f * 0.62f) return true;
        return v > -0.28f && Mathf.Abs(u) < 0.62f * (0.95f - v) / 1.23f;
    }

    static bool HeartInside(float u, float v)
    {
        float x = u * 1.25f, y = v * 1.25f + 0.15f;
        float a = x * x + y * y - 1f;
        return a * a * a - x * x * y * y * y <= 0f;
    }

    static Sprite MakeSprite(Action<Texture2D> draw, int size)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var clear = new Color[size * size];
        t.SetPixels(clear);
        draw(t);
        t.Apply();
        t.filterMode = FilterMode.Bilinear;
        return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    static void Line(Texture2D t, int x0, int y0, int x1, int y1)
    {
        int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2;
        for (int s = 0; s <= steps; s++)
        {
            float f = s / (float)steps;
            int cx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, f)), cy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, f));
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (dx * dx + dy * dy <= 9) t.SetPixel(cx + dx, cy + dy, Color.white);
        }
    }

    void BuildAudio()
    {
        audioSrc = gameObject.AddComponent<AudioSource>();
        for (int i = 0; i < 8; i++) notes[i] = Sfx.Note(i);
        kaching = Sfx.Kaching(); crumple = Sfx.Crumple(); buzz = Sfx.Buzz(); blip = Sfx.Blip(); fanfare = Sfx.Fanfare();
        tickClip = Sfx.Tick(false); tockClip = Sfx.Tick(true);

        // Background music: loops for the whole session (menu and game). Path and volume come from customers.json / game-params.json.
        var bgm = Resources.Load<AudioClip>(data.assets.bgm);
        if (bgm == null) { Debug.LogWarning("BGM not found at Resources/" + data.assets.bgm); return; }
        bgmSrc = gameObject.AddComponent<AudioSource>();
        bgmSrc.clip = bgm; bgmSrc.loop = true; bgmSrc.playOnAwake = false; bgmSrc.volume = Rules.P.audio.bgmVolume;
        bgmSrc.ignoreListenerPause = true;
        bgmSrc.Play();
    }

    void Play(AudioClip c, float vol = 1f) { if (c != null) audioSrc.PlayOneShot(c, vol); }

    Material Mat(Color c)
    {
        // Assets/Resources/BaseLit.mat references the URP Lit shader, so the shader is always included in builds.
        if (baseMat == null) baseMat = Resources.Load<Material>("BaseLit");
        var m = new Material(baseMat);
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        return m;
    }

    // Applies a tiling texture from Resources/Art to a primitive (tint stays white so the picture shows as drawn). No-op if the texture is missing.
    void ApplyTexture(GameObject g, string artPath, float tilesX, float tilesY, Color tint)
    {
        var tex = Resources.Load<Texture2D>(artPath);
        if (tex == null) return;
        tex.wrapMode = TextureWrapMode.Repeat; tex.filterMode = FilterMode.Bilinear;
        var m = g.GetComponent<Renderer>().material;
        m.color = tint; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
        m.mainTexture = tex; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.mainTextureScale = new Vector2(tilesX, tilesY);
        if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", new Vector2(tilesX, tilesY));
    }

    GameObject Prim(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color c, Transform parent = null)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        var col = g.GetComponent<Collider>(); if (col) Destroy(col);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos; g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = Mat(c);
        return g;
    }

    void BuildWorld()
    {
        cam = Camera.main;
        if (cam == null) { var cg = new GameObject("Main Camera", typeof(Camera)); cg.tag = "MainCamera"; cam = cg.GetComponent<Camera>(); }
        cam.orthographic = false; cam.fieldOfView = 40f;
        cam.transform.position = new Vector3(0f, 2.6f, -12f);
        cam.transform.rotation = Quaternion.Euler(8.2f, 0f, 0f);
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.16f, 0.12f, 0.1f);

        var root = new GameObject("World").transform;
        // Outdoor kampung street: one painted backdrop (the "backdrop" path in customers.json) that always covers the screen.
        // Without the art, fall back to the old plain floor and wall so the scene is never an empty void.
        if (!MakeBackdrop(data.assets.backdrop, root))
        {
            Prim(PrimitiveType.Cube, "Floor", new Vector3(0, -0.1f, 2f), new Vector3(34, 0.2f, 14), new Color(0.78f, 0.7f, 0.55f), root);
            Prim(PrimitiveType.Cube, "BackWall", new Vector3(0, 4f, 7f), new Vector3(34, 10, 0.3f), new Color(0.95f, 0.88f, 0.7f), root);
        }
        // stall (left), turned toward the camera so the whole tiger server can be seen
        var stall = new GameObject("Stall").transform; stall.SetParent(root, false);
        stall.position = new Vector3(-5.9f, 0f, 0.6f);
        stall.rotation = Quaternion.Euler(0f, -35f, 0f);
        var wood = new Color(0.45f, 0.27f, 0.14f);
        // painted textures (Resources/Art): planks for the booth, thatch for the roof. Without them the flat colours stay.
        ApplyTexture(Prim(PrimitiveType.Cube, "Counter", new Vector3(0f, 0.6f, 0f), new Vector3(2.4f, 1.2f, 1.8f), wood, stall), data.assets.stallPlanks, 2f, 1f, Color.white);
        ApplyTexture(Prim(PrimitiveType.Cube, "CounterTop", new Vector3(0f, 1.22f, 0f), new Vector3(2.6f, 0.1f, 2f), new Color(0.62f, 0.4f, 0.22f), stall), data.assets.stallPlanks, 2f, 2f, new Color(1f, 0.92f, 0.8f));
        ApplyTexture(Prim(PrimitiveType.Cube, "Roof", new Vector3(0f, 3.9f, 0f), new Vector3(3.8f, 0.2f, 2.6f), new Color(0.7f, 0.15f, 0.15f), stall), data.assets.stallThatch, 3f, 2f, Color.white);
        for (int s = -1; s <= 1; s += 2)
            ApplyTexture(Prim(PrimitiveType.Cylinder, "Post", new Vector3(s * 1.8f, 1.95f, 1.1f), new Vector3(0.14f, 1.95f, 0.14f), wood, stall), data.assets.stallPlanks, 1f, 3f, Color.white);
        string[] potCols = { "c0392b", "e67e22", "27ae60", "f1c40f" };
        for (int i = 0; i < 4; i++)
        {
            ColorUtility.TryParseHtmlString("#" + potCols[i], out var pc);
            Prim(PrimitiveType.Cylinder, "Pot" + i, new Vector3(-0.9f + i * 0.6f, 1.34f, 0.15f), new Vector3(0.45f, 0.12f, 0.45f), pc, stall);
        }
        // the tiger server stands on the floor beside the counter, nothing in front of him.
        // Hand-drawn art (the "tiger" path in customers.json) if present, otherwise the old primitive tiger below.
        var tigerWorldPos = stall.TransformPoint(new Vector3(1.55f, 0f, -0.3f));
        var tigerArt = MakeBillboard(data.assets.tiger, 3.4f, tigerWorldPos, root);
        var tiger = new GameObject("Tiger").transform; tiger.SetParent(stall, false);
        tiger.localPosition = new Vector3(1.55f, 0f, -0.3f);
        if (tigerArt != null) tiger.gameObject.SetActive(false);   // keep the primitive version built but hidden, as a fallback
        tigerStand = tigerArt != null ? tigerArt : tiger.gameObject;
        var orange = new Color(0.95f, 0.55f, 0.1f); var dark = new Color(0.1f, 0.07f, 0.05f); var cream = new Color(0.98f, 0.92f, 0.8f);
        Prim(PrimitiveType.Capsule, "Body", new Vector3(0f, 1f, 0f), new Vector3(0.95f, 1f, 0.8f), orange, tiger);
        for (int i = 0; i < 3; i++)   // stripes: thin discs just wider than the body
            Prim(PrimitiveType.Cylinder, "Stripe" + i, new Vector3(0f, 0.6f + i * 0.36f, 0f), new Vector3(0.97f, 0.05f, 0.82f), dark, tiger);
        for (int s = -1; s <= 1; s += 2)
        {
            var arm = Prim(PrimitiveType.Capsule, "Arm", new Vector3(s * 0.62f, 1.15f, -0.1f), new Vector3(0.24f, 0.45f, 0.24f), orange, tiger);
            arm.transform.localRotation = Quaternion.Euler(0f, 0f, -s * 15f);
            Prim(PrimitiveType.Sphere, "Foot", new Vector3(s * 0.25f, 0.1f, -0.15f), new Vector3(0.3f, 0.2f, 0.4f), cream, tiger);
            Prim(PrimitiveType.Sphere, "Ear", new Vector3(s * 0.34f, 2.58f, 0f), Vector3.one * 0.28f, orange, tiger);
            Prim(PrimitiveType.Sphere, "EarIn", new Vector3(s * 0.34f, 2.58f, -0.08f), Vector3.one * 0.16f, cream, tiger);
            Prim(PrimitiveType.Sphere, "Eye", new Vector3(s * 0.2f, 2.22f, -0.43f), Vector3.one * 0.18f, Color.white, tiger);
            Prim(PrimitiveType.Sphere, "Pupil", new Vector3(s * 0.2f, 2.22f, -0.5f), Vector3.one * 0.09f, dark, tiger);
        }
        Prim(PrimitiveType.Sphere, "Head", new Vector3(0f, 2.15f, -0.02f), Vector3.one * 0.95f, orange, tiger);
        Prim(PrimitiveType.Sphere, "Muzzle", new Vector3(0f, 2.04f, -0.38f), new Vector3(0.42f, 0.26f, 0.22f), cream, tiger);
        Prim(PrimitiveType.Sphere, "Nose", new Vector3(0f, 2.1f, -0.47f), Vector3.one * 0.12f, new Color(0.35f, 0.12f, 0.12f), tiger);
        for (int i = -1; i <= 1; i++)
            Prim(PrimitiveType.Cube, "HeadStripe", new Vector3(i * 0.12f, 2.5f + (i == 0 ? 0.02f : 0f), -0.33f), new Vector3(0.04f, 0.16f, 0.04f), dark, tiger);

        // Yellow minibus parked behind the front-of-line spot. Customers walk to its open sliding door and vanish into it.
        // 0.402 = where the open door's centre sits across the picture, so the door lines up with (DoorX, DoorZ).
        var bus = MakeBillboard(data.assets.minibus, 3.3f, new Vector3(DoorX, 0f, DoorZ + 0.3f), root, -60, 0.402f);
        if (bus != null) busT = bus.transform;
        // soft blob shadow under the tiger so he stands on the painted ground
        tigerShadow = MakeShadow(new Vector3(tigerWorldPos.x, 0.03f, tigerWorldPos.z), 1.9f, 1.3f);
        // The winning picture: the tiger asleep in bed. Hidden until the player clears stage 5 (see SetTigerSleeping).
        tigerSleep = MakeBillboard(data.assets.tigerSleep, P.scene.sleepHeight, new Vector3(P.scene.sleepX, 0f, P.scene.sleepZ), root, 5);
        if (tigerSleep != null) tigerSleep.SetActive(false);

        // Oyen's marker star (moved onto Oyen when he is in line)
        var star = Prim(PrimitiveType.Cube, "OyenStar", Vector3.zero, Vector3.one * 0.35f, new Color(1f, 0.85f, 0.2f), root);
        star.SetActive(false); oyenStar = star.transform;
    }

    // ---------- art swap helpers ----------
    // Flat picture standing in the 3D scene. Billboard = always faces the camera, but stays upright (no tilt), so the fixed 3D layout is untouched.
    // Art paths come from customers.json (relative to Assets/Resources, no extension); if a file is missing the caller falls back to the old primitive art.
    class Billboard : MonoBehaviour
    {
        public Transform cam;
        void LateUpdate() { if (cam) transform.rotation = Quaternion.Euler(0f, cam.eulerAngles.y, 0f); }
    }

    // Loads the picture at a Resources path (from customers.json), or null. The sprite's pivot is bottom-centre so feet sit on the floor at the object's position.
    Sprite LoadArt(string path, float pixelsPerUnit)
    {
        var tex = Resources.Load<Texture2D>(path);
        if (tex == null) return null;
        tex.filterMode = FilterMode.Bilinear; tex.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), pixelsPerUnit);
    }

    // heightUnits = how tall the picture should be in world units. Returns the object, or null if the art is missing.
    // sortOrder: sprites are drawn in this order (higher = in front). pivotX: where along the picture's width the object's position sits
    // (0.5 = centre; the minibus uses its open door's position so the door lands exactly on the walk-to point).
    GameObject MakeBillboard(string artPath, float heightUnits, Vector3 pos, Transform parent, int sortOrder = 0, float pivotX = 0.5f)
    {
        var tex = Resources.Load<Texture2D>(artPath);
        if (tex == null) return null;
        tex.filterMode = FilterMode.Bilinear; tex.wrapMode = TextureWrapMode.Clamp;
        var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(pivotX, 0f), tex.height / heightUnits);
        var go = new GameObject("Art_" + System.IO.Path.GetFileName(artPath));
        go.transform.SetParent(parent, false); go.transform.position = pos;
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = spr; sr.sortingOrder = sortOrder;
        sr.sharedMaterial = SpriteMat();
        var bb = go.AddComponent<Billboard>(); bb.cam = cam.transform;
        return go;
    }

    Material SpriteMat() { return spriteMat != null ? spriteMat : (spriteMat = Resources.Load<Material>("SpriteLit")); }

    // Full-screen painted backdrop. Sized from the camera's field of view so it exactly fills the view at a fixed distance
    // behind everything, whatever the window shape. Cover-fit: it crops the picture's edges rather than stretching it.
    GameObject MakeBackdrop(string artPath, Transform parent)
    {
        var tex = Resources.Load<Texture2D>(artPath);
        if (tex == null) return null;
        tex.filterMode = FilterMode.Bilinear; tex.wrapMode = TextureWrapMode.Clamp;
        var go = new GameObject("Backdrop_" + System.IO.Path.GetFileName(artPath));
        go.transform.SetParent(cam.transform, false);              // child of the camera, so it always fills the view
        float dist = 30f;
        go.transform.localPosition = new Vector3(0f, 0f, dist); go.transform.localRotation = Quaternion.identity;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
        q.transform.SetParent(go.transform, false);
        var m = new Material(Resources.Load<Material>("SpriteLit")) { mainTexture = tex };
        m.SetTexture("_BaseMap", tex);
        m.SetFloat("_Surface", 0f); m.SetFloat("_ZWrite", 1f); m.renderQueue = 1000;   // opaque, drawn first
        m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        q.GetComponent<Renderer>().sharedMaterial = m;
        backdrop = q.transform; backdropTex = tex;
        FitBackdrop(dist);
        return go;
    }

    Transform backdrop; Texture2D backdropTex; float lastAspect;
    void FitBackdrop(float dist = 30f)
    {
        if (backdrop == null) return;
        float vh = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float vw = vh * cam.aspect;
        float ta = (float)backdropTex.width / backdropTex.height;
        // cover-fit: scale up until the picture covers the whole view, crop the rest
        float w = vw, h = vw / ta;
        if (h < vh) { h = vh; w = vh * ta; }
        backdrop.localScale = new Vector3(w, h, 1f);
        // game-params.json scene.backdropY is the picture's own Y position, like the Y field in the Inspector: it is a child of the camera,
        // so +7 slides the picture 7 units up in the camera's frame (the view is about 21.8 units tall at this distance, so that is
        // roughly a third of the screen). The painted road moves up with it, which puts the tiger and the minibus on the road.
        float lift = P.scene.backdropY;
        float needH = vh + 2f * Mathf.Abs(lift);     // tall enough that sliding by 'lift' never shows the picture's edge
        if (h < needH) { h = needH; w = h * ta; }
        backdrop.localScale = new Vector3(w, h, 1f);
        backdrop.localPosition = new Vector3(0f, lift, 0f);
        lastAspect = cam.aspect;
    }


    // Soft dark oval on the ground, so a flat picture appears to stand on the street.
    Transform MakeShadow(Vector3 pos, float width, float depth)
    {
        if (shadowSprite == null)
        {
            const int N = 64; var t = new Texture2D(N, N, TextureFormat.RGBA32, false); var px = new Color[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f; float a = Mathf.Clamp01(1f - (u * u + v * v)); px[y * N + x] = new Color(0f, 0f, 0f, a * a * 0.55f); }
            t.SetPixels(px); t.Apply(); t.wrapMode = TextureWrapMode.Clamp;
            shadowSprite = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
        }
        var go = new GameObject("Shadow"); go.transform.position = pos; go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(width, depth, 1f);
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = shadowSprite; sr.sharedMaterial = SpriteMat(); sr.sortingOrder = -50;
        return go.transform;
    }

    // ----- UI helpers -----
    Text MakeText(Transform parent, string s, int size, TextAnchor anchor, Color col, Vector2 aMin, Vector2 aMax, bool outline = true)
    {
        var go = new GameObject("Text", typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform; rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var t = go.AddComponent<Text>(); t.font = titleFont != null ? titleFont : font; t.text = s; t.fontSize = size; t.alignment = anchor; t.color = col;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        if (outline) AddOutline(t, Mathf.Max(1.5f, size * 0.07f));     // every piece of text shares one look: Luckiest Guy, black outline
        return t;
    }

    // Black border around text. ONE Outline component: Unity draws it as 4 offset copies (one per corner), which is plenty.
    // (Stacking several components multiplies the copies and overflows Unity's 65000-vertex mesh limit on big text.)
    static void AddOutline(Text t, float d)
    {
        var o = t.gameObject.AddComponent<Outline>(); o.effectColor = Color.black; o.effectDistance = new Vector2(d, -d); o.useGraphicAlpha = false;
    }

    Image MakeImage(Transform parent, Color col, Vector2 aMin, Vector2 aMax, Sprite spr = null)
    {
        var go = new GameObject("Image", typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform; rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var im = go.AddComponent<Image>(); im.sprite = spr != null ? spr : whiteSprite; im.color = col; im.raycastTarget = false;
        return im;
    }

    // Long food names shrink to fit their box instead of spilling out of it.
    static void Fit(Text t, int min, int max)
    {
        t.resizeTextForBestFit = true; t.resizeTextMinSize = min; t.resizeTextMaxSize = max;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
    }

    static string ShortName(string n) { int i = n.IndexOf(" ("); return i > 0 ? n.Substring(0, i) : n; }

    static Color GroupColor(string g)
    {
        switch (g)
        {
            case "rice": return new Color(0.93f, 0.9f, 0.8f);
            case "meat": return new Color(0.85f, 0.55f, 0.35f);
            case "seafood": return new Color(0.5f, 0.75f, 0.9f);
            case "egg": return new Color(1f, 0.92f, 0.45f);
            case "vegetable": return new Color(0.5f, 0.8f, 0.45f);
            case "side": return new Color(0.9f, 0.75f, 0.4f);
            case "sauce": return new Color(0.85f, 0.35f, 0.3f);
        }
        return Color.white;
    }

    void BuildUI()
    {
        var cgo = new GameObject("Canvas", typeof(RectTransform));
        canvas = cgo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1f;
        canvas.sortingOrder = 500; // always above the sprites (customers use sorting order 10), so popups and the pause menu are never hidden
        var scaler = cgo.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
        canvasRect = (RectTransform)cgo.transform;

        var hud = new GameObject("HUD", typeof(RectTransform)); hud.transform.SetParent(cgo.transform, false);
        var hrt = (RectTransform)hud.transform; hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one; hrt.offsetMin = hrt.offsetMax = Vector2.zero;
        hudGroup = hud.AddComponent<CanvasGroup>(); hudGroup.alpha = 0f;

        bubbleRoot = new GameObject("Bubbles", typeof(RectTransform)).transform; bubbleRoot.SetParent(hud.transform, false);
        var brt = (RectTransform)bubbleRoot; brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one; brt.offsetMin = brt.offsetMax = Vector2.zero;

        // top bar (top 15%): the time bar runs along its bottom edge, score / clock / stage sit above it
        MakeImage(hud.transform, new Color(0f, 0f, 0f, 0.55f), new Vector2(0, 0.85f), new Vector2(1, 1));
        MakeImage(hud.transform, new Color(1f, 1f, 1f, 0.15f), new Vector2(0.02f, 0.858f), new Vector2(0.98f, 0.888f));   // bar track
        timerFill = MakeImage(hud.transform, new Color(0.3f, 0.8f, 0.35f), new Vector2(0.02f, 0.858f), new Vector2(0.98f, 0.888f));
        scoreText = MakeText(hud.transform, "", 44, TextAnchor.MiddleLeft, Color.white, new Vector2(0.02f, 0.89f), new Vector2(0.4f, 1));
        timerText = MakeText(hud.transform, "", 56, TextAnchor.MiddleCenter, Color.white, new Vector2(0.4f, 0.89f), new Vector2(0.6f, 1));
        stageText = MakeText(hud.transform, "", 40, TextAnchor.MiddleRight, new Color(1f, 0.9f, 0.6f), new Vector2(0.6f, 0.89f), new Vector2(0.98f, 1));
        buffBar = MakeImage(hud.transform, new Color(1f, 0.8f, 0.1f), new Vector2(0.4f, 0.84f), new Vector2(0.6f, 0.85f));
        buffText = MakeText(hud.transform, "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.2f), new Vector2(0.4f, 0.79f), new Vector2(0.6f, 0.84f));
        popupText = MakeText(hud.transform, "", 72, TextAnchor.MiddleCenter, Color.white, new Vector2(0.2f, 0.62f), new Vector2(0.6f, 0.78f));

        // bottom 25%: 8 fixed buttons
        MakeImage(hud.transform, new Color(0f, 0f, 0f, 0.6f), new Vector2(0, 0), new Vector2(1, 0.25f));
        for (int i = 0; i < 8; i++)
        {
            float x0 = 0.03f + i * 0.1215f;
            var bg = MakeImage(hud.transform, Color.white, new Vector2(x0, 0.085f), new Vector2(x0 + 0.112f, 0.245f), PanelSprite());
            btnBg[i] = bg;
            // yellow outline: Unity's Outline effect draws offset copies of the card BEHIND it, which gives a border around the edge.
            // (A child image would draw on top of the card and cover its colour.) Switched on only while the key is down.
            var glow = bg.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(1f, 0.92f, 0.1f, 1f); glow.useGraphicAlpha = false;
            glow.effectDistance = new Vector2(P.ui.pressHighlight, -P.ui.pressHighlight);
            glow.enabled = false; btnGlow[i] = glow;
            // The panel is tinted by the food group: its white screen takes the colour, its dark frame stays dark.
            // Screen = the food picture (as big as it can be). Dark base = the food name. The key letter sits below the panel, outside it.
            btnShape[i] = MakeImage(bg.transform, new Color(0.12f, 0.09f, 0.08f), new Vector2(0.12f, 0.33f), new Vector2(0.88f, 0.93f));
            btnShape[i].preserveAspect = true; btnShape[i].enabled = false;
            btnName[i] = MakeText(bg.transform, "", 28, TextAnchor.MiddleCenter, Color.white, new Vector2(0.06f, 0.03f), new Vector2(0.94f, 0.29f));
            Fit(btnName[i], 12, 28);
            MakeText(hud.transform, SlotLabels[i], 44, TextAnchor.MiddleCenter, Color.white, new Vector2(x0, 0.005f), new Vector2(x0 + 0.112f, 0.08f));
        }

        // The strip is a rounded, translucent box that shrinks to fit the cards of the current order (see RefreshOrderBox).
        orderBox = new GameObject("RecipeStrip", typeof(RectTransform)); orderBox.transform.SetParent(hud.transform, false);
        orderRt = (RectTransform)orderBox.transform;
        orderRt.anchorMin = orderRt.anchorMax = new Vector2(0.5f, P.ui.recipeBoxBottom); orderRt.pivot = new Vector2(0.5f, 0f);
        orderRt.anchoredPosition = Vector2.zero;
        var obg = MakeImage(orderBox.transform, new Color(0.08f, 0.06f, 0.05f, 0.82f), Vector2.zero, Vector2.one, RoundedSprite());
        obg.type = Image.Type.Sliced; obg.pixelsPerUnitMultiplier = 24f / Mathf.Max(1f, P.ui.recipeCorner);   // 24 = the corner radius baked into the texture
        boxTitle = MakeText(orderBox.transform, "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.6f), new Vector2(0.02f, 0.1f), new Vector2(0.98f, 0.9f));
        for (int i = 0; i < 6; i++)
        {
            var r = new Row();
            var card = new GameObject("Card" + i, typeof(RectTransform)); card.transform.SetParent(orderBox.transform, false);
            var crt = (RectTransform)card.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(0f, 0.5f); crt.pivot = new Vector2(0f, 0.5f);
            crt.sizeDelta = new Vector2(P.ui.recipeCardSize, P.ui.recipeCardSize);
            r.card = crt;
            r.icon = MakeImage(card.transform, Color.white, new Vector2(0f, 0f), new Vector2(1f, 1f));
            r.icon.preserveAspect = true; r.icon.enabled = false;
            r.name = MakeText(card.transform, "", 24, TextAnchor.MiddleCenter, Color.white, new Vector2(0f, 0f), new Vector2(1f, 0.001f));   // kept empty: the name is not shown here (the button already has it)
            // ticks sit on the lower-right corner of the shape, right beside the food that was pressed
            r.tick1 = MakeImage(card.transform, Color.white, new Vector2(0.50f, 0.02f), new Vector2(0.80f, 0.40f), tickSprite);
            r.tick2 = MakeImage(card.transform, Color.white, new Vector2(0.70f, 0.02f), new Vector2(1.00f, 0.40f), tickSprite);
            rows[i] = r;
        }
        wrongText = MakeText(hud.transform, "", 34, TextAnchor.MiddleCenter, new Color(1f, 0.4f, 0.4f), new Vector2(0.3f, 0.465f), new Vector2(0.7f, 0.52f));
        crossImg = MakeImage(hud.transform, new Color(0.9f, 0.15f, 0.15f), new Vector2(0.465f, 0.405f), new Vector2(0.535f, 0.465f), crossSprite);
        crossImg.gameObject.SetActive(false);

        // panel (menu / pause / confirm / result)
        panelRoot = new GameObject("Panel", typeof(RectTransform)); panelRoot.transform.SetParent(cgo.transform, false);
        var prt = (RectTransform)panelRoot.transform; prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = prt.offsetMax = Vector2.zero;
        panelGroup = panelRoot.AddComponent<CanvasGroup>(); panelGroup.alpha = 0f;
        MakeImage(panelRoot.transform, new Color(0.05f, 0.03f, 0.02f, 0.5f), Vector2.zero, Vector2.one);
        // Menu text: Luckiest Guy, white with a thick black outline so it reads over any background.
        // The selected item flips to black text on a yellow bar (highest contrast).
        panelTitle = MakeText(panelRoot.transform, "", 100, TextAnchor.MiddleCenter, Color.white, new Vector2(0.05f, 0.66f), new Vector2(0.95f, 0.9f));
        StyleMenuText(panelTitle, 6f);
        panelSub = MakeText(panelRoot.transform, "", 40, TextAnchor.MiddleCenter, Color.white, new Vector2(0.1f, 0.57f), new Vector2(0.9f, 0.66f));
        StyleMenuText(panelSub, 3.5f);
        for (int i = 0; i < 4; i++)
        {
            float y1 = 0.54f - i * 0.1f;
            var hi = MakeImage(panelRoot.transform, new Color(1f, 0.88f, 0.05f), new Vector2(0.2f, y1 - 0.088f), new Vector2(0.8f, y1 - 0.002f));
            var hiOut = hi.gameObject.AddComponent<Outline>(); hiOut.effectColor = Color.black; hiOut.effectDistance = new Vector2(4f, -4f);
            hi.enabled = false; panelHi[i] = hi;
            panelItems[i] = MakeText(panelRoot.transform, "", 56, TextAnchor.MiddleCenter, Color.white, new Vector2(0.2f, y1 - 0.09f), new Vector2(0.8f, y1));
            StyleMenuText(panelItems[i], 4f);
        }
        var helpTxt = MakeText(panelRoot.transform, T.menu.footer, 30, TextAnchor.MiddleCenter, Color.white, new Vector2(0, 0.03f), new Vector2(1, 0.1f));
        StyleMenuText(helpTxt, 3f);
        panelRoot.SetActive(false);
    }

    // =====================================================================================
    // Panels
    // =====================================================================================
    void ShowPanel(string title, string sub, string[] items, Action<int> onSelect, Action onBack = null)
    {
        if (helpLayoutActive) ResetPanelLayout();
        panelTitle.text = title; panelSub.text = sub;
        panelStrings = items; panelSel = 0; panelCb = onSelect; panelBack = onBack; panelOpen = true;
        for (int i = 0; i < panelItems.Length; i++) panelItems[i].gameObject.SetActive(i < items.Length);
        RefreshPanel();
    }

    void ClosePanel() { panelOpen = false; }

    // Put the menu text boxes back where BuildUI placed them (the help screen moves them).
    void ResetPanelLayout()
    {
        helpLayoutActive = false;
        var r = panelSub.rectTransform; r.anchorMin = new Vector2(0.1f, 0.57f); r.anchorMax = new Vector2(0.9f, 0.66f); r.offsetMin = r.offsetMax = Vector2.zero;
        panelSub.fontSize = 40;
        float y1 = 0.54f;
        var item = panelItems[0].rectTransform; item.anchorMin = new Vector2(0.2f, y1 - 0.09f); item.anchorMax = new Vector2(0.8f, y1); item.offsetMin = item.offsetMax = Vector2.zero;
        var hi = panelHi[0].rectTransform; hi.anchorMin = new Vector2(0.2f, y1 - 0.088f); hi.anchorMax = new Vector2(0.8f, y1 - 0.002f); hi.offsetMin = hi.offsetMax = Vector2.zero;
    }

    // MakeText already applies Luckiest Guy + a black outline to every text. This only changes the thickness for big menu text.
    void StyleMenuText(Text t, float outline)
    {
        foreach (var o in t.GetComponents<Outline>()) { o.effectDistance = new Vector2(outline, -outline); }
    }

    void RefreshPanel()
    {
        for (int i = 0; i < panelItems.Length; i++) if (panelHi[i]) panelHi[i].enabled = false;
        for (int i = 0; i < panelStrings.Length; i++)
        {
            bool sel = i == panelSel;
            panelItems[i].text = panelStrings[i];
            panelItems[i].color = sel ? Color.black : Color.white;          // selected: black on yellow. Others: white with the black outline.
            foreach (var ol in panelItems[i].GetComponents<Outline>()) ol.enabled = !sel;   // no outline on black text: the yellow bar is the contrast
            if (panelHi[i]) panelHi[i].enabled = sel;
        }
    }

    void UpdatePanel()
    {
        var kb = Keyboard.current; if (kb == null) return;
        if (kb.upArrowKey.wasPressedThisFrame) { panelSel = (panelSel + panelStrings.Length - 1) % panelStrings.Length; Play(blip); RefreshPanel(); }
        else if (kb.downArrowKey.wasPressedThisFrame) { panelSel = (panelSel + 1) % panelStrings.Length; Play(blip); RefreshPanel(); }
        else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { Play(blip); panelCb?.Invoke(panelSel); }
        else if (kb.backspaceKey.wasPressedThisFrame) { panelBack?.Invoke(); }
    }

    // The win screen swaps the standing tiger (and his shadow) for the tiger asleep in bed. The main menu swaps them back.
    // Without the sleeping picture, the standing tiger simply stays.
    bool winScreen;
    void SetTigerSleeping(bool sleeping)
    {
        winScreen = sleeping;
        if (tigerSleep == null) return;
        tigerSleep.SetActive(sleeping);
        if (tigerStand != null) tigerStand.SetActive(!sleeping);
        if (tigerShadow != null) tigerShadow.gameObject.SetActive(!sleeping);
    }

    void ShowMainMenu()
    {
        state = State.Menu; autoMenuTimer = -1f;
        SetTigerSleeping(false);
        ClearCustomers();
        string classicLabel = GameText.Fmt(T.menu.classic, "stage", stage, "stageName", StageName(stage));
        string endlessLabel = GameText.Fmt(T.menu.endless, "best", PlayerPrefs.GetInt("endless_best", 0));
        ShowPanel(T.gameTitle, T.tagline, new[] { classicLabel, endlessLabel, T.menu.help },
            i => { if (i == 2) ShowHelp(); else StartMode(i == 1); });
    }

    // How to play: the controls, in the game's own words (game-text.json "help"). Backspace or Enter returns to the main menu.
    void ShowHelp()
    {
        ShowPanel(T.help.title, "", new[] { T.help.back }, i => ShowMainMenu(), ShowMainMenu);
        panelSub.text = string.Join("\n", T.help.lines);
        panelSub.fontSize = 34; panelSub.resizeTextForBestFit = false;
        // the lines need more room than the usual one-line subtitle
        var r = panelSub.rectTransform; r.anchorMin = new Vector2(0.08f, 0.22f); r.anchorMax = new Vector2(0.92f, 0.68f);
        // move the single "Back" item to the bottom so it does not overlap the lines
        var item = panelItems[0].rectTransform; item.anchorMin = new Vector2(0.3f, 0.1f); item.anchorMax = new Vector2(0.7f, 0.2f);
        panelHi[0].rectTransform.anchorMin = new Vector2(0.3f, 0.105f); panelHi[0].rectTransform.anchorMax = new Vector2(0.7f, 0.195f);
        helpLayoutActive = true;
    }
    bool helpLayoutActive;

    void StartMode(bool isEndless)
    {
        endless = isEndless; round = 1; bankedScore = 0;
        if (!endless) stage = Mathf.Clamp(PlayerPrefs.GetInt("classic_stage", 1), 1, 5);
        ClosePanel();
        SetupRound();
        state = State.Playing;
    }

    void SetupRound()
    {
        ClearCustomers();
        score = 0; roundTime = Rules.RoundSeconds; buffTimer = 0f; spawnTimer = 0.6f; lastTickSecond = -1; serveAt = -1f;
        selection.Clear(); wrongKeys = discards = 0; popupT = 0f;
        target = endless ? Mathf.RoundToInt(EndlessBaseTarget * Mathf.Pow(EndlessGrowth, round - 1)) : ClassicTarget[stage - 1];
        for (int i = 0; i < 8; i++) { layout[i] = null; btnName[i].text = ""; btnShape[i].enabled = false; btnBg[i].color = new Color(0.6f, 0.6f, 0.6f); }
        RefreshOrderBox(null);
    }

    void OpenPause()
    {
        state = State.Paused;
        ShowPanel(T.pause.title, "", new[] { T.pause.resume, T.pause.reset, T.pause.endMode },
            i =>
            {
                if (i == 0) Resume();
                else if (i == 1) AskConfirm(T.pause.resetConfirmTitle, T.pause.resetConfirmSub, () => { ClosePanel(); SetupRound(); state = State.Playing; });
                else AskConfirm(T.pause.endConfirmTitle, T.pause.endConfirmSub, EndModeNow);
            }, Resume);
    }

    void Resume() { ClosePanel(); state = State.Playing; }

#if UNITY_EDITOR
    // Editor-only test hooks (compiled out of builds): let tools start a round and press a slot without real key events.
    public void DebugStart(bool isEndless) { StartMode(isEndless); }
    public void DebugPressSlot(int i)
    {
        var front = custs.FirstOrDefault(c => !c.leaving);
        Play(notes[i]); pressUntil[i] = Time.unscaledTime + P.ui.pressMinSeconds;
        if (front == null || !front.atFront) return;
        string id = layout[i];
        if (Rules.CanAdd(front.ids, selection, id)) selection.Add(id);
        else { wrongKeys++; wrongT = 0.5f; Play(buzz, 0.6f); }
        RefreshOrderBox(front);
        if (selection.Count == front.ids.Length && serveAt < 0f) serveAt = Time.time + P.round.autoServeDelaySeconds;
    }
    public string DebugTickLog = "";
    public void DebugSetTime(float t) { roundTime = t; }
    public void DebugSetBackdropY(float y) { P.scene.backdropY = y; FitBackdrop(); }
    public string DebugBackdropInfo() { return backdrop == null ? "none" : "worldY=" + backdrop.position.y.ToString("F2") + " scale=" + backdrop.localScale.x.ToString("F1") + "x" + backdrop.localScale.y.ToString("F1"); }
    public void DebugOpenHelp() { ShowHelp(); }
    public void DebugBackToMenu() { ShowMainMenu(); }
    public void DebugPause() { OpenPause(); }
    public void DebugPopup() { ShowPopup(T.hud.leftAngry, new Color(1f, 0.4f, 0.4f)); }
    public int DebugScore() { return score; }
    public int DebugCustomersLeaving() { return custs.Count(c => c.leaving); }
    public bool DebugFrontPending() { return serveAt >= 0f; }
    public void DebugServe() { var f = custs.FirstOrDefault(c => !c.leaving && c.atFront); if (f != null) Serve(f); }
    public string DebugLayout() => string.Join(",", layout.Select(l => l ?? "-"));
    public string DebugOrder() { var f = custs.FirstOrDefault(c => !c.leaving && c.atFront); return f == null ? "" : string.Join(",", f.ids); }
#endif

    void AskConfirm(string title, string sub, Action yes)
    {
        state = State.Confirm; confirmYes = yes;
        ShowPanel(title, sub, new[] { T.pause.no, T.pause.yes }, i => { if (i == 1) confirmYes(); else OpenPause(); }, OpenPause);
    }

    void EndModeNow()
    {
        if (endless) SaveEndlessBest(bankedScore + score);
        ClearCustomers();
        state = State.Result; autoMenuTimer = 1.6f;
        ShowPanel(T.result.gameOver, endless ? GameText.Fmt(T.result.gameOverEndless, "total", bankedScore + score) : GameText.Fmt(T.result.gameOverClassic, "score", score), new string[0], null);
    }

    void SaveEndlessBest(int total)
    {
        if (total > PlayerPrefs.GetInt("endless_best", 0)) { PlayerPrefs.SetInt("endless_best", total); PlayerPrefs.Save(); }
    }

    void EndRound()
    {
        ClearCustomers();
        state = State.Result;
        bool pass = score >= target;
        string sub = GameText.Fmt(T.result.scoreLine, "score", score, "target", target);
        if (pass) Play(fanfare);
        Action<int> retryOrMenu = i => { if (i == 0) { ClosePanel(); SetupRound(); state = State.Playing; } else ShowMainMenu(); };
        if (!endless)
        {
            if (pass && stage >= 5)
            {
                PlayerPrefs.SetInt("classic_stage", 1); PlayerPrefs.Save(); stage = 1;
                SetTigerSleeping(true);
                ShowPanel(T.result.win, GameText.Fmt(T.result.winSub, "scoreLine", sub), new[] { T.result.mainMenu }, i => ShowMainMenu());
            }
            else if (pass)
            {
                stage++; PlayerPrefs.SetInt("classic_stage", stage); PlayerPrefs.Save();
                ShowPanel(T.result.stageCleared, sub, new[] { GameText.Fmt(T.result.nextStage, "stageName", StageName(stage)), T.result.mainMenu }, retryOrMenu);
            }
            else
                ShowPanel(T.result.timesUp, sub, new[] { T.result.tryAgain, T.result.mainMenu }, retryOrMenu);
        }
        else
        {
            if (pass)
            {
                bankedScore += score; round++;
                SaveEndlessBest(bankedScore);
                int nextTarget = Mathf.RoundToInt(EndlessBaseTarget * Mathf.Pow(EndlessGrowth, round - 1));
                ShowPanel(T.result.roundCleared, GameText.Fmt(T.result.scoreLineTotal, "scoreLine", sub, "total", bankedScore),
                          new[] { GameText.Fmt(T.result.nextRound, "target", nextTarget), T.result.mainMenu }, retryOrMenu);
            }
            else
            {
                SaveEndlessBest(bankedScore + score);
                ShowPanel(T.result.gameOver, GameText.Fmt(T.result.scoreLineTotal, "scoreLine", sub, "total", bankedScore + score), new[] { T.result.mainMenu }, i => ShowMainMenu());
            }
        }
    }

    // =====================================================================================
    // Update
    // =====================================================================================
    void Update()
    {
        float dt = Time.deltaTime;
        UpdateFades(dt);
        if (autoMenuTimer > 0f) { autoMenuTimer -= dt; if (autoMenuTimer <= 0f) ShowMainMenu(); }

        if (panelOpen) UpdatePanel();
        else if (state == State.Playing) TickPlaying(dt);

        UpdateHud(dt);
    }

    void UpdateFades(float dt)
    {
        float hudTarget = state == State.Menu || winScreen ? 0f : 1f;   // the win screen hides the HUD (ingredient buttons, order strip) so the sleeping tiger is clear
        hudGroup.alpha = Mathf.MoveTowards(hudGroup.alpha, hudTarget, dt * 2.5f);
        panelGroup.alpha = Mathf.MoveTowards(panelGroup.alpha, panelOpen ? 1f : 0f, dt * 2.5f);
        bool vis = panelOpen || panelGroup.alpha > 0.01f;
        if (panelRoot.activeSelf != vis) panelRoot.SetActive(vis);
    }

    void TickPlaying(float dt)
    {
        var kb = Keyboard.current;
        if (kb != null && kb.backspaceKey.wasPressedThisFrame) { OpenPause(); return; }

        roundTime -= dt;
        if (buffTimer > 0f) buffTimer = Mathf.Max(0f, buffTimer - dt);
        if (roundTime <= 0f) { roundTime = 0f; EndRound(); return; }

        // clock ticking for the last N seconds (game-params.json: round.tickSecondsLeft). Pausing stops it, because roundTime stops.
        int secLeft = Mathf.CeilToInt(roundTime);
        if (secLeft <= P.round.tickSecondsLeft && secLeft != lastTickSecond)
        {
            lastTickSecond = secLeft;
            Play((secLeft & 1) == 0 ? tickClip : tockClip, 0.9f);
#if UNITY_EDITOR
            DebugTickLog += secLeft + ",";
#endif
        }

        // spawn
        spawnTimer -= dt;
        int inLine = custs.Count(c => !c.leaving);
        if (spawnTimer <= 0f && inLine < MaxLine) { SpawnCustomer(); spawnTimer = SpawnGap; }

        // move + front logic
        int idx = 0;
        foreach (var c in custs.ToList())
        {
            if (c.leaving)
            {
                // walk to the minibus's open door, then step inside: they shrink into the doorway and the bus bounces once
                c.leaveT += dt;
                var lp = Vector3.MoveTowards(c.go.transform.position, new Vector3(DoorX, c.baseY, DoorZ), LeaveSpeed * dt);
                lp.y = c.baseY + Mathf.Abs(Mathf.Sin(c.leaveT * 11f)) * 0.15f;
                c.go.transform.position = lp;
                if (c.shadow) c.shadow.position = new Vector3(lp.x, 0.03f, lp.z);
                if (Mathf.Abs(lp.z - DoorZ) < 0.02f && Mathf.Abs(lp.x - DoorX) < 0.05f)
                {
                    if (c.vanishT == 0f) busBounce = 1f;
                    c.vanishT += dt;
                    c.go.transform.localScale = (c.billboard ? Vector3.one : new Vector3(1f, 1.1f, 1f)) * Mathf.Clamp01(1f - c.vanishT / 0.18f);
                    if (c.vanishT >= 0.18f) RemoveCustomer(c);
                }
                continue;
            }
            float tx = LineStartX + idx * LineSpacing;
            var p = c.go.transform.position;
            p.x = Mathf.MoveTowards(p.x, tx, WalkSpeed * dt);
            p.y = c.baseY + Mathf.Abs(Mathf.Sin(Time.time * 9f + idx)) * (Mathf.Abs(p.x - tx) > 0.01f ? 0.15f : 0f);
            c.go.transform.position = p;
            if (c.shadow) c.shadow.position = new Vector3(p.x, 0.03f, p.z);
            if (idx == 0 && Mathf.Abs(p.x - tx) < 0.02f)
            {
                if (!c.atFront) OnReachFront(c);
                else
                {
                    c.frontTime += dt;
                    if (c.frontTime >= c.patience * P.round.angryLeaveMultiplier) { Play(buzz); ShowPopup(T.hud.leftAngry, new Color(1f, 0.4f, 0.4f)); StartLeave(c); }
                }
            }
            idx++;
        }

        HandleKeys(kb);
    }

    void OnReachFront(Cust c)
    {
        c.atFront = true; c.frontTime = 0f;
        selection.Clear(); wrongKeys = 0; discards = 0;
        layout = Rules.BuildLayout(c.ids, data.ingredients);
        for (int i = 0; i < 8; i++)
        {
            var d = ing[layout[i]];
            btnName[i].text = ShortName(d.name);
            btnShape[i].sprite = ShapeOf(layout[i]); btnShape[i].enabled = true;
            btnShape[i].color = HasFoodArt(layout[i]) ? Color.white : new Color(0.12f, 0.09f, 0.08f);   // painted art keeps its own colours
            btnBg[i].color = GroupColor(d.group);
        }
        RefreshOrderBox(c);
    }

    void HandleKeys(Keyboard kb)
    {
        if (kb == null) return;
        var front = custs.FirstOrDefault(c => !c.leaving);
        bool active = front != null && front.atFront;

        for (int i = 0; i < 8; i++)
        {
            if (!kb[SlotKeys[i]].wasPressedThisFrame) continue;
            Play(notes[i]); pressUntil[i] = Time.unscaledTime + P.ui.pressMinSeconds;       // every press is audible, even before a customer is ready
            if (!active) continue;
            string id = layout[i];
            if (Rules.CanAdd(front.ids, selection, id)) selection.Add(id);
            else { wrongKeys++; wrongT = 0.5f; Play(buzz, 0.6f); }
            RefreshOrderBox(front);
            if (selection.Count == front.ids.Length && serveAt < 0f) serveAt = Time.time + P.round.autoServeDelaySeconds;   // order complete: serve automatically
        }
        if (!active) return;

        // auto-serve: a very short beat after the last ingredient, so the final tick is visible, then the order goes out
        if (serveAt >= 0f && Time.time >= serveAt)
        {
            serveAt = -1f;
            if (selection.Count == front.ids.Length) Serve(front);
        }

        if (kb.gKey.wasPressedThisFrame && selection.Count > 0)
        {
            selection.Clear(); discards++; Play(crumple); serveAt = -1f;
            RefreshOrderBox(front);
        }
    }

    void Serve(Cust c)
    {
        bool complete = selection.Count == c.ids.Length;
        if (!complete)
        {
            Play(buzz); ShowPopup(T.hud.zeroPoints, new Color(1f, 0.4f, 0.4f));
            StartLeave(c); return;
        }
        var mood = Rules.GetMood(c.frontTime, c.patience);
        bool inOrder = Rules.IsInOrder(c.ids, selection);
        bool doubled = buffTimer > 0f;
        int pts = Rules.Score(c.ids.Length, data.basePointsPerIngredient, inOrder, mood,
                              c.def.happyBonusPercent, c.def.angryPenaltyPercent, wrongKeys, discards, c.frontTime, doubled);
        score += pts;
        Play(kaching);
        ShowPopup(GameText.Fmt(doubled ? T.hud.plusPointsDoubled : T.hud.plusPoints, "points", pts), mood == Mood.Angry ? new Color(1f, 0.6f, 0.4f) : new Color(0.6f, 1f, 0.6f));
        if (c.isSuper && c.def.reward != null && c.def.reward.type == "doublePoints" && mood == Mood.Happy)
        {
            buffTimer = c.def.reward.durationSeconds > 0 ? c.def.reward.durationSeconds : Rules.BuffSeconds;
            ShowPopup(GameText.Fmt(T.hud.plusPointsBuff, "points", pts), new Color(1f, 0.85f, 0.2f));
        }
        StartLeave(c);
    }

    void StartLeave(Cust c)
    {
        c.leaving = true; c.leaveT = 0f; c.atFront = false; serveAt = -1f;
        if (c.bubble) c.bubble.gameObject.SetActive(false);
        selection.Clear();
        RefreshOrderBox(null);
    }

    // =====================================================================================
    // Customers
    // =====================================================================================
    void SpawnCustomer()
    {
        int lvl = StageLevel;
        CustomerDef def; bool sup = false;
        var oyen = data.superCustomers != null ? data.superCustomers.FirstOrDefault() : null;
        bool oyenOut = custs.Any(c => c.isSuper);
        if (oyen != null && !oyenOut && lvl >= oyen.minStage && UnityEngine.Random.value * 100f < oyen.spawnChancePercent) { def = oyen; sup = true; }
        else
        {
            var pool = data.customers.Where(c => c.minStage <= lvl).ToArray();
            // the newcomer joins the back of the line, so never pick the same animal as the one standing there (no two orang utan side by side)
            var last = custs.LastOrDefault(c => !c.leaving);
            if (last != null && pool.Length > 1) pool = pool.Where(c => c.id != last.def.id).ToArray();
            def = pool[UnityEngine.Random.Range(0, pool.Length)];
        }
        var order = def.orders[UnityEngine.Random.Range(0, def.orders.Length)];
        var cu = new Cust { def = def, order = order, ids = order.ingredients, isSuper = sup };
        cu.patience = def.patienceSeconds * PatienceMult[lvl - 1];

        // body
        Color col = sup ? new Color(1f, 0.55f, 0.1f) : Color.HSVToRGB(Mathf.Abs(def.id.GetHashCode() % 1000) / 1000f, 0.45f, 0.85f);
        // Hand-drawn character (the customer's "sprite" path in customers.json) if it exists; otherwise the old capsule.
        // Heights are in world units, tuned so a tall animal and a short one both read at a glance (tapir and orang utan are big, kancil is small).
        float artHeight = ArtHeight(def.id, sup);
        var go = MakeBillboard(string.IsNullOrEmpty(def.sprite) ? "Art/" + def.id : def.sprite, artHeight, new Vector3(SpawnX, 0f, 0.3f), null, 10);
        if (go != null)
        {
            go.name = "Cust_" + def.id;
            cu.baseY = 0f;       // sprite pivot is at the feet, so the object sits on the ground (the capsule's centre sat at 1.1)
            cu.billboard = true; cu.headY = artHeight;
        }
        else
        {
            go = new GameObject("Cust_" + def.id); go.transform.position = new Vector3(SpawnX, 1.1f, 0.3f);
            cu.baseY = 1.1f;
            go.transform.localScale = new Vector3(1f, 1.1f, 1f);
            Prim(PrimitiveType.Capsule, "Body", Vector3.zero, Vector3.one, col, go.transform);
            Prim(PrimitiveType.Sphere, "EyeL", new Vector3(-0.2f, 0.55f, -0.42f), Vector3.one * 0.15f, Color.white, go.transform);
            Prim(PrimitiveType.Sphere, "EyeR", new Vector3(0.2f, 0.55f, -0.42f), Vector3.one * 0.15f, Color.white, go.transform);
            Prim(PrimitiveType.Sphere, "Nose", new Vector3(0f, 0.38f, -0.48f), Vector3.one * 0.14f, new Color(0.2f, 0.1f, 0.1f), go.transform);
            Prim(PrimitiveType.Sphere, "EarL", new Vector3(-0.3f, 0.95f, 0), Vector3.one * 0.25f, col, go.transform);
            Prim(PrimitiveType.Sphere, "EarR", new Vector3(0.3f, 0.95f, 0), Vector3.one * 0.25f, col, go.transform);
        }
        cu.go = go;
        cu.shadow = MakeShadow(new Vector3(SpawnX, 0.03f, 0.3f), 1.5f, 0.9f);

        // bubble
        var b = new GameObject("Bubble", typeof(RectTransform)); b.transform.SetParent(bubbleRoot, false);
        var brt = (RectTransform)b.transform; brt.anchorMin = brt.anchorMax = Vector2.zero; brt.pivot = new Vector2(0.5f, 0f); brt.sizeDelta = new Vector2(196, 104);
        cu.bubble = brt;
        cu.bubbleBg = b.AddComponent<Image>(); cu.bubbleBg.sprite = whiteSprite; cu.bubbleBg.color = new Color(0.1f, 0.07f, 0.05f, 0.88f); cu.bubbleBg.raycastTarget = false;
        cu.bubbleFrame = b.AddComponent<Outline>(); cu.bubbleFrame.effectColor = new Color(1f, 1f, 1f, 0.9f); cu.bubbleFrame.effectDistance = new Vector2(4f, -4f); cu.bubbleFrame.useGraphicAlpha = false;
        // the animal is already on screen as art, so the bubble only names the dish (and marks Oyen with stars)
        string label = sup ? "* " + order.name + " *" : order.name;
        cu.bubbleText = MakeText(b.transform, label, 26, TextAnchor.MiddleCenter, Color.white, new Vector2(0.03f, 0.2f), new Vector2(0.97f, 0.97f));
        Fit(cu.bubbleText, 14, 26);
        var bar = MakeImage(b.transform, new Color(0.2f, 0.7f, 0.3f), new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.12f));
        cu.bar = (RectTransform)bar.transform;
        custs.Add(cu);
    }

    // How tall each character is drawn, in world units. The line is 1.65 apart and the customers stand ~2 units tall, so the
    // small animals stay readable and the big ones do not hide their neighbours.
    float ArtHeight(string id, bool super)
    {
        switch (id)
        {
            case "kancil": return 2.1f;
            case "tenggiling": return 1.9f;
            case "kenyalang": return 2.2f;
            case "memerang": return 1.9f;
            case "monyet_belanda": return 2.3f;
            case "orang_utan": return 2.4f;
            case "beruang_madu": return 2.2f;
            case "tapir": return 2.4f;
            case "oyen": return 1.9f;
        }
        return 2.1f;
    }

    void RemoveCustomer(Cust c)
    {
        if (c.go) Destroy(c.go);
        if (c.shadow) Destroy(c.shadow.gameObject);
        if (c.bubble) Destroy(c.bubble.gameObject);
        custs.Remove(c);
    }

    void ClearCustomers()
    {
        foreach (var c in custs.ToList()) RemoveCustomer(c);
        custs.Clear();
        selection.Clear();
        if (oyenStar) oyenStar.gameObject.SetActive(false);
    }

    // =====================================================================================
    // HUD
    // =====================================================================================
    void ShowPopup(string s, Color c) { popupText.text = s; popupText.color = c; popupT = 1.2f; }

    void RefreshOrderBox(Cust c)
    {
        float card = P.ui.recipeCardSize, gap = P.ui.recipeCardGap, pad = P.ui.recipePadding;
        if (c == null || c.leaving)
        {
            boxTitle.text = T.hud.waiting;
            orderRt.sizeDelta = new Vector2(560f, card + 2f * pad);
            foreach (var r in rows) { r.name.text = ""; r.icon.enabled = false; r.tick1.enabled = r.tick2.enabled = false; r.card.gameObject.SetActive(false); }
            return;
        }
        boxTitle.text = "";   // the order is already shown in the customer bubble; the strip only shows the food
        // Each pressed ingredient marks the card of that food, so you can see what is still missing.
        // 2 = pressed in the right position (double blue tick + greyed out), 1 = pressed but out of order (greyed out only, no tick).
        int n = c.ids.Length;
        var mark = new int[n];
        var claimed = new bool[n];
        for (int j = 0; j < selection.Count && j < n; j++)          // exact-position matches claim their own card first
            if (selection[j] == c.ids[j]) { claimed[j] = true; mark[j] = 2; }
        for (int j = 0; j < selection.Count; j++)                   // the rest claim the first free card with the same food
        {
            if (j < n && claimed[j] && mark[j] == 2 && selection[j] == c.ids[j]) continue;
            for (int i = 0; i < n; i++)
                if (!claimed[i] && c.ids[i] == selection[j]) { claimed[i] = true; mark[i] = 1; break; }
        }
        // The box is exactly as wide as this order's cards, so it never takes more space than it needs.
        orderRt.sizeDelta = new Vector2(n * card + (n - 1) * gap + 2f * pad, card + 2f * pad);
        for (int i = 0; i < 6; i++)
        {
            var r = rows[i];
            if (i >= n) { r.name.text = ""; r.icon.enabled = false; r.tick1.enabled = r.tick2.enabled = false; r.card.gameObject.SetActive(false); continue; }
            r.card.gameObject.SetActive(true);
            r.card.anchoredPosition = new Vector2(pad + i * (card + gap), 0f);
            r.icon.sprite = ShapeOf(c.ids[i]); r.icon.enabled = true;
            // any pressed food is greyed out, so what is still missing stands out
            r.icon.color = mark[i] >= 1 ? new Color(0.4f, 0.4f, 0.4f, 0.55f)
                         : HasFoodArt(c.ids[i]) ? Color.white : GroupColor(ing[c.ids[i]].group);
            r.tick1.enabled = r.tick2.enabled = mark[i] == 2;     // ticks only when it was pressed in the right position
            if (mark[i] == 2) r.tick1.color = r.tick2.color = new Color(0.3f, 0.6f, 1f);
        }
    }

    void UpdateHud(float dt)
    {
        int shown = Mathf.CeilToInt(Mathf.Max(0f, roundTime));
        timerText.text = (shown / 60) + ":" + (shown % 60).ToString("00");
        timerText.color = roundTime <= P.round.warnSecondsLeft && state != State.Menu ? new Color(1f, 0.4f, 0.4f) : Color.white;
        // time bar: drains left as the round runs out, green -> yellow -> pulsing red
        float frac = Mathf.Clamp01(roundTime / Rules.RoundSeconds);
        timerFill.rectTransform.anchorMax = new Vector2(0.02f + 0.96f * frac, 0.888f);
        timerFill.color = frac > 0.5f ? new Color(0.3f, 0.8f, 0.35f)
                        : frac > 0.2f ? new Color(0.95f, 0.75f, 0.2f)
                        : Color.Lerp(new Color(0.85f, 0.15f, 0.15f), new Color(1f, 0.45f, 0.4f), 0.5f + 0.5f * Mathf.Sin(Time.time * 10f));
        scoreText.text = endless ? GameText.Fmt(T.hud.scoreEndless, "score", score, "target", target, "total", bankedScore + score) : GameText.Fmt(T.hud.score, "score", score, "target", target);
        stageText.text = endless ? GameText.Fmt(T.hud.stageEndless, "round", round) : GameText.Fmt(T.hud.stageClassic, "stage", stage, "stageName", StageName(stage));

        // buff
        bool buff = buffTimer > 0f;
        buffBar.enabled = buff; buffText.text = buff ? GameText.Fmt(T.hud.doublePoints, "seconds", buffTimer.ToString("0.0")) : "";
        if (buff) { var rt = (RectTransform)buffBar.transform; rt.anchorMax = new Vector2(0.4f + 0.2f * (buffTimer / Rules.BuffSeconds), 0.85f); }

        // popup
        if (popupT > 0f) { popupT -= dt; var pc = popupText.color; pc.a = Mathf.Clamp01(popupT / 0.5f); popupText.color = pc; if (popupT <= 0f) popupText.text = ""; }

        // wrong-key cross
        if (wrongT > 0f) { wrongT -= dt; crossImg.gameObject.SetActive(true); wrongText.text = T.hud.wrongIngredient; if (wrongT <= 0f) { crossImg.gameObject.SetActive(false); wrongText.text = ""; } }

        // button press feedback: while its key is held (and for a short minimum after a tap) the button shrinks
        // and gets a bright yellow outline, so you can see which one you pressed.
        var kbNow = Keyboard.current;
        for (int i = 0; i < 8; i++)
        {
            bool held = kbNow != null && kbNow[SlotKeys[i]].isPressed;
            bool down = held || Time.unscaledTime < pressUntil[i];
            if (layout[i] != null) btnBg[i].color = GroupColor(ing[layout[i]].group);
            // ease toward the target so it feels springy rather than snapping
            float tgt = down ? P.ui.pressedScale : 1f;
            float cur = btnBg[i].transform.localScale.x;
            float nxt = Mathf.MoveTowards(cur, tgt, dt * 9f);
            btnBg[i].transform.localScale = Vector3.one * nxt;
            if (btnGlow[i]) btnGlow[i].enabled = down;
        }

        // minibus: a little bounce on its springs when somebody climbs in, then settles
        if (busT)
        {
            busBounce = Mathf.MoveTowards(busBounce, 0f, dt * 2.6f);
            float bob = Mathf.Sin(busBounce * 22f) * busBounce * 0.07f;
            busT.position = new Vector3(DoorX, Mathf.Max(0f, bob), DoorZ + 0.3f);
        }
        if (backdrop && Mathf.Abs(cam.aspect - lastAspect) > 0.001f) FitBackdrop();   // window was resized

        // bubbles + oyen star
        bool starSet = false;
        int idx = 0;
        foreach (var c in custs)
        {
            if (c.leaving) continue;
            // All bubbles sit in ONE row at a fixed screen height just under the top bar, centred over their animal. That keeps them clear
            // of the animals' heads (the animals are different heights) and of the HUD, and neighbouring bubbles never stack on each other.
            var vp = cam.WorldToViewportPoint(c.go.transform.position);
            float rowY = P.ui.bubbleRowY * canvasRect.rect.height;
            float bw = c.bubble.sizeDelta.x, cw = canvasRect.rect.width;
            float bx = Mathf.Clamp(vp.x * cw, bw * 0.5f + 8f, cw - bw * 0.5f - 8f);
            c.bubble.anchoredPosition = new Vector2(bx, rowY);
            if (c.atFront)
            {
                var mood = Rules.GetMood(c.frontTime, c.patience);
                var moodCol = mood == Mood.Happy ? new Color(0.25f, 0.85f, 0.35f) : mood == Mood.Neutral ? new Color(1f, 0.85f, 0.15f) : new Color(0.95f, 0.25f, 0.2f);
                c.bubbleFrame.effectColor = moodCol; c.bubbleFrame.effectDistance = new Vector2(6f, -6f);   // thicker coloured frame = how patient they are
                float left = Mathf.Clamp01(1f - c.frontTime / (c.patience * P.round.angryLeaveMultiplier));
                c.bar.anchorMax = new Vector2(0.04f + 0.92f * left, 0.12f);
                c.bar.GetComponent<Image>().color = moodCol;
            }
            else { c.bubbleFrame.effectColor = new Color(1f, 1f, 1f, 0.9f); c.bubbleFrame.effectDistance = new Vector2(4f, -4f); }
            if (c.isSuper && oyenStar)
            {
                oyenStar.gameObject.SetActive(true);
                oyenStar.position = c.go.transform.position + Vector3.up * (c.billboard ? c.headY + 0.5f : 1.55f);
                oyenStar.Rotate(0f, 180f * dt, 45f * dt);
                starSet = true;
            }
            idx++;
        }
        if (!starSet && oyenStar) oyenStar.gameObject.SetActive(false);
    }
}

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
        public RectTransform bubble; public Image bubbleBg; public Text bubbleText; public RectTransform bar;
    }

    class Row { public RectTransform card; public Image icon; public Text name; public Image tick1, tick2; }

    // ---------- data ----------
    GameDataRoot data;
    Dictionary<string, IngredientDef> ing;

    // ---------- scene/ui refs ----------
    Camera cam; Canvas canvas; RectTransform canvasRect; Font font; Material baseMat, spriteMat;
    CanvasGroup hudGroup, panelGroup;
    GameObject panelRoot;
    Text panelTitle, panelSub; Text[] panelItems = new Text[4];
    Text timerText, scoreText, stageText, buffText, popupText, boxTitle, wrongText;
    Image buffBar, timerFill; Image[] btnBg = new Image[8], btnShape = new Image[8]; Text[] btnName = new Text[8];
    Dictionary<string, Sprite> shapes;
    Row[] rows = new Row[6]; Image crossImg;
    GameObject orderBox;
    Sprite tickSprite, crossSprite, whiteSprite;
    Transform bubbleRoot;
    Transform oyenStar, doorPivot; float doorAngle;

    // ---------- audio ----------
    AudioSource audioSrc; AudioClip[] notes = new AudioClip[8]; AudioClip kaching, crumple, buzz, blip, fanfare, tickClip, tockClip;
    int lastTickSecond = -1;

    // ---------- state ----------
    State state = State.Menu;
    bool endless; int stage = 1; int round = 1;
    int score, bankedScore, target;
    float roundTime, buffTimer, spawnTimer, popupT, wrongT;
    readonly List<Cust> custs = new List<Cust>();
    string[] layout = new string[8];
    readonly List<string> selection = new List<string>();
    int wrongKeys, discards;
    float[] flash = new float[8];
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
            { "telur_mata",   ShapeSprite((u, v) => Mathf.Abs(v) < 0.86f && 0.866f * Mathf.Abs(u) + 0.5f * Mathf.Abs(v) < 0.86f) }, // hexagon
            { "bendi",        ShapeSprite((u, v) => CapsuleInside((u - v) * 0.7071f, (u + v) * 0.7071f)) },                // slanted pill
            { "cabbage",      ShapeSprite((u, v) => (Mathf.Abs(u) < 0.3f && Mathf.Abs(v) < 0.9f) || (Mathf.Abs(v) < 0.3f && Mathf.Abs(u) < 0.9f)) }, // plus
            { "papadam",      ShapeSprite((u, v) => u * u + v * v < 0.85f && (u - 0.42f) * (u - 0.42f) + v * v > 0.6f) },  // crescent
            { "kuah",         ShapeSprite(DropInside) },                                                                   // droplet
            { "sambal",       ShapeSprite(HeartInside) },                                                                  // heart
        };
    }

    Sprite ShapeOf(string id) { return shapes != null && shapes.TryGetValue(id, out var s) ? s : whiteSprite; }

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
        Prim(PrimitiveType.Cube, "Floor", new Vector3(0, -0.1f, 2f), new Vector3(34, 0.2f, 14), new Color(0.78f, 0.7f, 0.55f), root);
        Prim(PrimitiveType.Cube, "BackWall", new Vector3(0, 4f, 7f), new Vector3(34, 10, 0.3f), new Color(0.95f, 0.88f, 0.7f), root);
        Prim(PrimitiveType.Cube, "WallStripe", new Vector3(0, 1.2f, 6.8f), new Vector3(34, 0.5f, 0.1f), new Color(0.15f, 0.45f, 0.4f), root);
        // sign
        var sign = new GameObject("Sign"); sign.transform.SetParent(root, false);
        sign.transform.position = new Vector3(3.2f, 4.1f, 6.6f);
        var tm = sign.AddComponent<TextMesh>(); tm.text = T.wallSign; tm.font = font; tm.fontSize = 90; tm.characterSize = 0.1f;
        tm.anchor = TextAnchor.MiddleCenter; tm.color = new Color(0.55f, 0.1f, 0.1f);
        sign.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        // stall (left), turned toward the camera so the whole tiger server can be seen
        var stall = new GameObject("Stall").transform; stall.SetParent(root, false);
        stall.position = new Vector3(-5.9f, 0f, 0.6f);
        stall.rotation = Quaternion.Euler(0f, -35f, 0f);
        var wood = new Color(0.45f, 0.27f, 0.14f);
        Prim(PrimitiveType.Cube, "Counter", new Vector3(0f, 0.6f, 0f), new Vector3(2.4f, 1.2f, 1.8f), wood, stall);
        Prim(PrimitiveType.Cube, "CounterTop", new Vector3(0f, 1.22f, 0f), new Vector3(2.6f, 0.1f, 2f), new Color(0.62f, 0.4f, 0.22f), stall);
        Prim(PrimitiveType.Cube, "Roof", new Vector3(0f, 3.9f, 0f), new Vector3(3.8f, 0.2f, 2.6f), new Color(0.7f, 0.15f, 0.15f), stall);
        for (int s = -1; s <= 1; s += 2)
            Prim(PrimitiveType.Cylinder, "Post", new Vector3(s * 1.8f, 1.95f, 1.1f), new Vector3(0.14f, 1.95f, 0.14f), wood, stall);
        string[] potCols = { "c0392b", "e67e22", "27ae60", "f1c40f" };
        for (int i = 0; i < 4; i++)
        {
            ColorUtility.TryParseHtmlString("#" + potCols[i], out var pc);
            Prim(PrimitiveType.Cylinder, "Pot" + i, new Vector3(-0.9f + i * 0.6f, 1.34f, 0.15f), new Vector3(0.45f, 0.12f, 0.45f), pc, stall);
        }
        // the tiger server stands on the floor beside the counter, nothing in front of him.
        // Hand-drawn art (Resources/Art/tiger.png) if present, otherwise the old primitive tiger below.
        var tigerWorldPos = stall.TransformPoint(new Vector3(1.55f, 0f, -0.3f));
        var tigerArt = MakeBillboard("tiger", 3.4f, tigerWorldPos, root);
        var tiger = new GameObject("Tiger").transform; tiger.SetParent(stall, false);
        tiger.localPosition = new Vector3(1.55f, 0f, -0.3f);
        if (tigerArt != null) tiger.gameObject.SetActive(false);   // keep the primitive version built but hidden, as a fallback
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

        // exit door in the back wall, directly north of the front-of-line spot. The leaf swings open when a customer leaves.
        var doorWood = new Color(0.3f, 0.18f, 0.1f);
        Prim(PrimitiveType.Cube, "DoorFrame", new Vector3(DoorX, 1.75f, 6.66f), new Vector3(2.3f, 3.6f, 0.14f), doorWood, root);
        Prim(PrimitiveType.Cube, "Doorway", new Vector3(DoorX, 1.6f, 6.7f), new Vector3(1.9f, 3.2f, 0.14f), new Color(0.04f, 0.03f, 0.03f), root);
        doorPivot = new GameObject("DoorPivot").transform; doorPivot.SetParent(root, false);
        doorPivot.position = new Vector3(DoorX - 0.9f, 0f, 6.55f);     // hinge on the left edge
        Prim(PrimitiveType.Cube, "DoorLeaf", new Vector3(0.9f, 1.6f, 0f), new Vector3(1.8f, 3.2f, 0.08f), new Color(0.55f, 0.3f, 0.15f), doorPivot);
        Prim(PrimitiveType.Sphere, "DoorHandle", new Vector3(1.6f, 1.5f, -0.07f), Vector3.one * 0.14f, new Color(0.95f, 0.8f, 0.3f), doorPivot);
        var exitSign = new GameObject("ExitSign"); exitSign.transform.SetParent(root, false);
        exitSign.transform.position = new Vector3(DoorX, 3.95f, 6.5f);
        var et = exitSign.AddComponent<TextMesh>(); et.text = T.exitSign; et.font = font; et.fontSize = 90; et.characterSize = 0.07f;
        et.anchor = TextAnchor.MiddleCenter; et.color = new Color(0.1f, 0.6f, 0.25f);
        exitSign.GetComponent<MeshRenderer>().sharedMaterial = font.material;

        // decor tables
        for (int i = 0; i < 3; i++)
        {
            Prim(PrimitiveType.Cylinder, "TableTop" + i, new Vector3(-1.5f + i * 4.2f, 1.1f, 4.6f), new Vector3(1.8f, 0.08f, 1.8f), new Color(0.55f, 0.35f, 0.2f), root);
            Prim(PrimitiveType.Cylinder, "TableLeg" + i, new Vector3(-1.5f + i * 4.2f, 0.55f, 4.6f), new Vector3(0.15f, 0.55f, 0.15f), new Color(0.3f, 0.2f, 0.12f), root);
        }
        // Oyen's marker star (moved onto Oyen when he is in line)
        var star = Prim(PrimitiveType.Cube, "OyenStar", Vector3.zero, Vector3.one * 0.35f, new Color(1f, 0.85f, 0.2f), root);
        star.SetActive(false); oyenStar = star.transform;
    }

    // ---------- art swap helpers ----------
    // Flat picture standing in the 3D scene. Billboard = always faces the camera, but stays upright (no tilt), so the fixed 3D layout is untouched.
    // Art lives in Resources/Art/<name>.png; if a file is missing the caller falls back to the old primitive art.
    class Billboard : MonoBehaviour
    {
        public Transform cam;
        void LateUpdate() { if (cam) transform.rotation = Quaternion.Euler(0f, cam.eulerAngles.y, 0f); }
    }

    // Loads Art/<name>.png, or null. The sprite's pivot is bottom-centre so feet sit on the floor at the object's position.
    Sprite LoadArt(string name, float pixelsPerUnit)
    {
        var tex = Resources.Load<Texture2D>("Art/" + name);
        if (tex == null) return null;
        tex.filterMode = FilterMode.Bilinear; tex.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), pixelsPerUnit);
    }

    // heightUnits = how tall the picture should be in world units. Returns the object, or null if the art is missing.
    GameObject MakeBillboard(string artName, float heightUnits, Vector3 pos, Transform parent)
    {
        var tex = Resources.Load<Texture2D>("Art/" + artName);
        if (tex == null) return null;
        var spr = LoadArt(artName, tex.height / heightUnits);
        var go = new GameObject("Art_" + artName);
        go.transform.SetParent(parent, false); go.transform.position = pos;
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = spr;
        sr.sharedMaterial = spriteMat != null ? spriteMat : (spriteMat = Resources.Load<Material>("SpriteLit"));
        var bb = go.AddComponent<Billboard>(); bb.cam = cam.transform;
        return go;
    }

    // ----- UI helpers -----
    Text MakeText(Transform parent, string s, int size, TextAnchor anchor, Color col, Vector2 aMin, Vector2 aMax)
    {
        var go = new GameObject("Text", typeof(RectTransform)); go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform; rt.anchorMin = aMin; rt.anchorMax = aMax; rt.offsetMin = rt.offsetMax = Vector2.zero;
        var t = go.AddComponent<Text>(); t.font = font; t.text = s; t.fontSize = size; t.alignment = anchor; t.color = col;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        return t;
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
        popupText.fontStyle = FontStyle.Bold;

        // bottom 25%: 8 fixed buttons
        MakeImage(hud.transform, new Color(0f, 0f, 0f, 0.6f), new Vector2(0, 0), new Vector2(1, 0.25f));
        for (int i = 0; i < 8; i++)
        {
            float x0 = 0.03f + i * 0.1215f;
            var bg = MakeImage(hud.transform, Color.white, new Vector2(x0, 0.04f), new Vector2(x0 + 0.112f, 0.22f));
            btnBg[i] = bg;
            // what you match on: the shape on top, the food name under it. The key is only a small badge at the bottom.
            btnShape[i] = MakeImage(bg.transform, new Color(0.12f, 0.09f, 0.08f), new Vector2(0.12f, 0.5f), new Vector2(0.88f, 0.97f));
            btnShape[i].preserveAspect = true; btnShape[i].enabled = false;
            btnName[i] = MakeText(bg.transform, "", 30, TextAnchor.MiddleCenter, new Color(0.1f, 0.1f, 0.1f), new Vector2(0.02f, 0.25f), new Vector2(0.98f, 0.5f));
            btnName[i].fontStyle = FontStyle.Bold; Fit(btnName[i], 14, 30);
            var badge = MakeImage(bg.transform, new Color(0.1f, 0.1f, 0.1f, 0.85f), new Vector2(0.3f, 0.03f), new Vector2(0.7f, 0.23f));
            MakeText(badge.transform, SlotLabels[i], 32, TextAnchor.MiddleCenter, Color.white, Vector2.zero, Vector2.one);
        }

        // recipe strip: sits directly above the button row, so the eyes only hop a short way up and down.
        // One card per ingredient: big shape, name under it, tick(s) overlaid on the shape. Cards are re-centred per order.
        orderBox = new GameObject("RecipeStrip", typeof(RectTransform)); orderBox.transform.SetParent(hud.transform, false);
        var ort = (RectTransform)orderBox.transform; ort.anchorMin = new Vector2(0.03f, 0.255f); ort.anchorMax = new Vector2(0.97f, 0.40f); ort.offsetMin = ort.offsetMax = Vector2.zero;
        MakeImage(orderBox.transform, new Color(0.08f, 0.06f, 0.05f, 0.82f), Vector2.zero, Vector2.one);
        boxTitle = MakeText(orderBox.transform, "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.6f), new Vector2(0.02f, 0.3f), new Vector2(0.98f, 0.7f));
        for (int i = 0; i < 6; i++)
        {
            var r = new Row();
            var card = new GameObject("Card" + i, typeof(RectTransform)); card.transform.SetParent(orderBox.transform, false);
            var crt = (RectTransform)card.transform; crt.anchorMin = new Vector2(0, 0.04f); crt.anchorMax = new Vector2(0.14f, 0.96f); crt.offsetMin = crt.offsetMax = Vector2.zero;
            r.card = crt;
            r.icon = MakeImage(card.transform, Color.white, new Vector2(0.1f, 0.3f), new Vector2(0.9f, 1f));
            r.icon.preserveAspect = true; r.icon.enabled = false;
            r.name = MakeText(card.transform, "", 24, TextAnchor.MiddleCenter, Color.white, new Vector2(0f, 0f), new Vector2(1f, 0.3f));
            Fit(r.name, 12, 24);
            // ticks sit on the lower-right corner of the shape, right beside the food that was pressed
            r.tick1 = MakeImage(card.transform, Color.white, new Vector2(0.52f, 0.28f), new Vector2(0.82f, 0.62f), tickSprite);
            r.tick2 = MakeImage(card.transform, Color.white, new Vector2(0.72f, 0.28f), new Vector2(1.02f, 0.62f), tickSprite);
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
        panelTitle = MakeText(panelRoot.transform, "", 96, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f), new Vector2(0.1f, 0.68f), new Vector2(0.9f, 0.88f));
        panelTitle.fontStyle = FontStyle.Bold;
        panelSub = MakeText(panelRoot.transform, "", 36, TextAnchor.MiddleCenter, Color.white, new Vector2(0.1f, 0.58f), new Vector2(0.9f, 0.68f));
        for (int i = 0; i < 4; i++)
        {
            float y1 = 0.54f - i * 0.1f;
            panelItems[i] = MakeText(panelRoot.transform, "", 52, TextAnchor.MiddleCenter, Color.white, new Vector2(0.2f, y1 - 0.09f), new Vector2(0.8f, y1));
        }
        MakeText(panelRoot.transform, T.menu.help, 28, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f), new Vector2(0, 0.03f), new Vector2(1, 0.1f));
        panelRoot.SetActive(false);
    }

    // =====================================================================================
    // Panels
    // =====================================================================================
    void ShowPanel(string title, string sub, string[] items, Action<int> onSelect, Action onBack = null)
    {
        panelTitle.text = title; panelSub.text = sub;
        panelStrings = items; panelSel = 0; panelCb = onSelect; panelBack = onBack; panelOpen = true;
        for (int i = 0; i < panelItems.Length; i++) panelItems[i].gameObject.SetActive(i < items.Length);
        RefreshPanel();
    }

    void ClosePanel() { panelOpen = false; }

    void RefreshPanel()
    {
        for (int i = 0; i < panelStrings.Length; i++)
        {
            bool sel = i == panelSel;
            panelItems[i].text = sel ? "> " + panelStrings[i] + " <" : panelStrings[i];
            panelItems[i].color = sel ? new Color(1f, 0.85f, 0.3f) : new Color(1, 1, 1, 0.85f);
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

    void ShowMainMenu()
    {
        state = State.Menu; autoMenuTimer = -1f;
        ClearCustomers();
        string classicLabel = GameText.Fmt(T.menu.classic, "stage", stage, "stageName", StageName(stage));
        string endlessLabel = GameText.Fmt(T.menu.endless, "best", PlayerPrefs.GetInt("endless_best", 0));
        ShowPanel(T.gameTitle, T.tagline, new[] { classicLabel, endlessLabel },
            i => StartMode(i == 1));
    }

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
        score = 0; roundTime = Rules.RoundSeconds; buffTimer = 0f; spawnTimer = 0.6f; lastTickSecond = -1;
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
        Play(notes[i]); flash[i] = 1f;
        if (front == null || !front.atFront) return;
        string id = layout[i];
        if (Rules.CanAdd(front.ids, selection, id)) selection.Add(id);
        else { wrongKeys++; wrongT = 0.5f; Play(buzz, 0.6f); }
        RefreshOrderBox(front);
    }
    public string DebugTickLog = "";
    public void DebugSetTime(float t) { roundTime = t; }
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
        float hudTarget = state == State.Menu ? 0f : 1f;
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
                // walk north to the exit door, then vanish through it
                c.leaveT += dt;
                var lp = Vector3.MoveTowards(c.go.transform.position, new Vector3(DoorX, c.baseY, DoorZ), LeaveSpeed * dt);   // straight line to the door
                lp.y = c.baseY + Mathf.Abs(Mathf.Sin(c.leaveT * 11f)) * 0.15f;
                c.go.transform.position = lp;
                if (Mathf.Abs(lp.z - DoorZ) < 0.02f)
                {
                    c.vanishT += dt;
                    c.go.transform.localScale = new Vector3(1f, 1.1f, 1f) * Mathf.Clamp01(1f - c.vanishT / 0.2f);
                    if (c.vanishT >= 0.2f) RemoveCustomer(c);
                }
                continue;
            }
            float tx = LineStartX + idx * LineSpacing;
            var p = c.go.transform.position;
            p.x = Mathf.MoveTowards(p.x, tx, WalkSpeed * dt);
            p.y = c.baseY + Mathf.Abs(Mathf.Sin(Time.time * 9f + idx)) * (Mathf.Abs(p.x - tx) > 0.01f ? 0.15f : 0f);
            c.go.transform.position = p;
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
            Play(notes[i]); flash[i] = 1f;       // every press is audible, even before a customer is ready
            if (!active) continue;
            string id = layout[i];
            if (Rules.CanAdd(front.ids, selection, id)) selection.Add(id);
            else { wrongKeys++; wrongT = 0.5f; Play(buzz, 0.6f); }
            RefreshOrderBox(front);
        }
        if (!active) return;

        if (kb.gKey.wasPressedThisFrame && selection.Count > 0)
        {
            selection.Clear(); discards++; Play(crumple);
            RefreshOrderBox(front);
        }
        if (kb.spaceKey.wasPressedThisFrame) Serve(front);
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
        c.leaving = true; c.leaveT = 0f; c.atFront = false;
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
            def = pool[UnityEngine.Random.Range(0, pool.Length)];
        }
        var order = def.orders[UnityEngine.Random.Range(0, def.orders.Length)];
        var cu = new Cust { def = def, order = order, ids = order.ingredients, isSuper = sup };
        cu.patience = def.patienceSeconds * PatienceMult[lvl - 1];

        // body
        Color col = sup ? new Color(1f, 0.55f, 0.1f) : Color.HSVToRGB(Mathf.Abs(def.id.GetHashCode() % 1000) / 1000f, 0.45f, 0.85f);
        var go = new GameObject("Cust_" + def.id); go.transform.position = new Vector3(SpawnX, 1.1f, 0.3f);
        cu.baseY = 1.1f;
        go.transform.localScale = new Vector3(1f, 1.1f, 1f);
        Prim(PrimitiveType.Capsule, "Body", Vector3.zero, Vector3.one, col, go.transform);
        Prim(PrimitiveType.Sphere, "EyeL", new Vector3(-0.2f, 0.55f, -0.42f), Vector3.one * 0.15f, Color.white, go.transform);
        Prim(PrimitiveType.Sphere, "EyeR", new Vector3(0.2f, 0.55f, -0.42f), Vector3.one * 0.15f, Color.white, go.transform);
        Prim(PrimitiveType.Sphere, "Nose", new Vector3(0f, 0.38f, -0.48f), Vector3.one * 0.14f, new Color(0.2f, 0.1f, 0.1f), go.transform);
        Prim(PrimitiveType.Sphere, "EarL", new Vector3(-0.3f, 0.95f, 0), Vector3.one * 0.25f, col, go.transform);
        Prim(PrimitiveType.Sphere, "EarR", new Vector3(0.3f, 0.95f, 0), Vector3.one * 0.25f, col, go.transform);
        cu.go = go;

        // bubble
        var b = new GameObject("Bubble", typeof(RectTransform)); b.transform.SetParent(bubbleRoot, false);
        var brt = (RectTransform)b.transform; brt.anchorMin = brt.anchorMax = Vector2.zero; brt.pivot = new Vector2(0.5f, 0f); brt.sizeDelta = new Vector2(188, 112);
        cu.bubble = brt;
        cu.bubbleBg = b.AddComponent<Image>(); cu.bubbleBg.sprite = whiteSprite; cu.bubbleBg.color = Color.white; cu.bubbleBg.raycastTarget = false;
        string label = sup ? "* " + ShortName(def.name) + " *" : ShortName(def.name);
        cu.bubbleText = MakeText(b.transform, label + "\n" + order.name, 24, TextAnchor.MiddleCenter, new Color(0.1f, 0.1f, 0.1f), new Vector2(0, 0.12f), new Vector2(1, 1));
        Fit(cu.bubbleText, 11, 22);
        var bar = MakeImage(b.transform, new Color(0.2f, 0.7f, 0.3f), new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.12f));
        cu.bar = (RectTransform)bar.transform;
        custs.Add(cu);
    }

    void RemoveCustomer(Cust c)
    {
        if (c.go) Destroy(c.go);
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
        if (c == null || c.leaving)
        {
            boxTitle.text = T.hud.waiting;
            foreach (var r in rows) { r.name.text = ""; r.icon.enabled = false; r.tick1.enabled = r.tick2.enabled = false; r.card.gameObject.SetActive(false); }
            return;
        }
        boxTitle.text = "";   // the order is already shown in the customer bubble; the strip only shows the food
        // Each pressed ingredient marks the card of that food, so you can see what is still missing.
        // 2 = pressed in the right position (double blue tick), 1 = pressed but out of order (single green tick).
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
        // lay the n cards out centred across the strip
        const float cardW = 0.14f, gap = 0.012f;
        float startX = 0.5f - (n * cardW + (n - 1) * gap) / 2f;
        for (int i = 0; i < 6; i++)
        {
            var r = rows[i];
            if (i >= n) { r.name.text = ""; r.icon.enabled = false; r.tick1.enabled = r.tick2.enabled = false; r.card.gameObject.SetActive(false); continue; }
            r.card.gameObject.SetActive(true);
            float x0 = startX + i * (cardW + gap);
            r.card.anchorMin = new Vector2(x0, 0.04f); r.card.anchorMax = new Vector2(x0 + cardW, 0.96f);
            r.icon.sprite = ShapeOf(c.ids[i]); r.icon.color = GroupColor(ing[c.ids[i]].group); r.icon.enabled = true;
            r.name.text = ShortName(ing[c.ids[i]].name);
            r.tick1.enabled = mark[i] >= 1;
            r.tick2.enabled = mark[i] == 2;
            if (mark[i] == 2) r.tick1.color = r.tick2.color = new Color(0.3f, 0.6f, 1f);
            else if (mark[i] == 1) r.tick1.color = new Color(0.3f, 0.85f, 0.4f);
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

        // button flash
        for (int i = 0; i < 8; i++)
        {
            if (flash[i] > 0f) flash[i] = Mathf.Max(0f, flash[i] - dt * 5f);
            if (layout[i] != null)
            {
                var baseC = GroupColor(ing[layout[i]].group);
                btnBg[i].color = Color.Lerp(baseC, new Color(1f, 1f, 0.6f), flash[i]);
                btnBg[i].transform.localScale = Vector3.one * (1f + 0.08f * flash[i]);
            }
        }

        // exit door: swings open while somebody is walking out, closes again after
        if (doorPivot)
        {
            bool someoneLeaving = custs.Any(x => x.leaving && x.go && x.go.transform.position.z > 3.5f);
            doorAngle = Mathf.MoveTowards(doorAngle, someoneLeaving ? 75f : 0f, 320f * dt);
            doorPivot.localRotation = Quaternion.Euler(0f, doorAngle, 0f);
        }

        // bubbles + oyen star
        bool starSet = false;
        int idx = 0;
        foreach (var c in custs)
        {
            if (c.leaving) continue;
            var head = c.go.transform.position + Vector3.up * 1.9f;
            var vp = cam.WorldToViewportPoint(head);
            c.bubble.anchoredPosition = new Vector2(vp.x * canvasRect.rect.width, vp.y * canvasRect.rect.height);
            if (c.atFront)
            {
                var mood = Rules.GetMood(c.frontTime, c.patience);
                c.bubbleBg.color = mood == Mood.Happy ? new Color(0.75f, 1f, 0.75f) : mood == Mood.Neutral ? new Color(1f, 0.95f, 0.65f) : new Color(1f, 0.6f, 0.55f);
                float left = Mathf.Clamp01(1f - c.frontTime / (c.patience * P.round.angryLeaveMultiplier));
                c.bar.anchorMax = new Vector2(0.04f + 0.92f * left, 0.12f);
                c.bar.GetComponent<Image>().color = mood == Mood.Happy ? new Color(0.2f, 0.7f, 0.3f) : mood == Mood.Neutral ? new Color(0.9f, 0.7f, 0.1f) : new Color(0.85f, 0.2f, 0.2f);
            }
            else { c.bubbleBg.color = new Color(1f, 1f, 1f, 0.9f); }
            if (c.isSuper && oyenStar)
            {
                oyenStar.gameObject.SetActive(true);
                oyenStar.position = c.go.transform.position + Vector3.up * 1.55f;
                oyenStar.Rotate(0f, 180f * dt, 45f * dt);
                starSet = true;
            }
            idx++;
        }
        if (!starSet && oyenStar) oyenStar.gameObject.SetActive(false);
    }
}

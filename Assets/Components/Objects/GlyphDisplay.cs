using UnityEngine;

// A 5x5 board of double-sided tiles (dark on one side, light on the other) that shows the glyph for whichever
// code button the player presses, like the translation chart in Fez. Only the 3x3 in the middle changes; the
// rim around it stays light. The tiles flip over to make each new picture, and a while after the last press
// they flip back to a checker pattern.
//
// Put it on an empty object; it builds its own tiles. The tiles are seen from the -Z side of the object, so
// point the object's forward (blue arrow) away from the viewer, e.g. into the wall it hangs on.
public class GlyphDisplay : MonoBehaviour
{
    const int Size = 5;   // the board is 5x5 tiles
    const int Inner = 3;  // the 3x3 in the middle shows the glyphs; the rim around it stays light

    // The glyphs, as on the chart. Each is a picture of the 3x3, top row first, X = a dark tile. They all sit
    // in the bottom-left corner, which is why A is the 2x2 square down there.
    static readonly string[] glyphUp = { ".X.", "XXX", "..." };
    static readonly string[] glyphDown = { "...", "XXX", ".X." };
    static readonly string[] glyphLeft = { ".X.", "XX.", ".X." };
    static readonly string[] glyphRight = { ".X.", ".XX", ".X." };
    static readonly string[] glyphRotateLeft = { "...", "XX.", ".XX" };   // LT
    static readonly string[] glyphRotateRight = { "...", ".XX", "XX." };  // RT
    static readonly string[] glyphAction = { "...", "XX.", "XX." };       // A

    [SerializeField] InputTrackerSystem input;

    [Header("Look")]
    [SerializeField] float tileSize = 1f;            // distance between tile centres
    [SerializeField] float gap = 0.06f;              // the space left between neighbouring tiles
    [SerializeField] Color darkColor = new Color(0.07f, 0.07f, 0.07f, 1f);
    [SerializeField] Color lightColor = new Color(0.93f, 0.93f, 0.93f, 1f);
    [SerializeField] Material tileMaterial;          // optional (an unlit one looks best); empty = the default quad material

    [Header("Flip")]
    [SerializeField] float flipTime = 0.35f;         // how long one tile takes to turn over
    [SerializeField] float flipStagger = 0.05f;      // delay per step of a wave that runs from the bottom-left corner
    [SerializeField] float liftWhileFlipping = 0.5f; // a tile comes toward the viewer a little as it turns

    [Header("Reset")]
    [SerializeField] float revertTime = 3f;          // seconds after the last press before it goes back to the checker

    class Tile
    {
        public Transform pivot;
        public Vector3 home;        // resting position
        public bool showingDark;    // which side faces the viewer (once any flip in progress is done)
        public bool wantDark;       // which side it should show
        public float wait;          // delay before it starts its next flip
        public bool flipping;
        public float t;             // 0 to 1 through the flip
        public float angle;         // resting angle: 0 shows the dark side, 180 the light side
        public float fromAngle, toAngle;
    }

    Tile[,] tiles = new Tile[Size, Size];
    bool glyphShown;
    float revertTimer;

    void Reset() => input = FindFirstObjectByType<InputTrackerSystem>();

    void Awake()
    {
        for (int cy = 0; cy < Size; cy++)
        {
            for (int cx = 0; cx < Size; cx++)
            {
                Tile tile = BuildTile(cx, cy);
                tile.angle = 180f; // starts on its light side; the middle ones are set to the checker below
                Pose(tile);
                tiles[cx, cy] = tile;
            }
        }

        ShowChecker(true);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    void OnEnable()
    {
        if (input == null) input = FindFirstObjectByType<InputTrackerSystem>();
        if (input != null) input.DisplayButtonPressed += Show;
    }

    void OnDisable()
    {
        if (input != null) input.DisplayButtonPressed -= Show;
    }

    // Shows the glyph for a button (the same one the code system hears)
    public void Show(CodeButton button)
    {
        string[] glyph = GlyphFor(button);

        glyphShown = true;
        revertTimer = revertTime;

        SetPattern((gx, gy) => glyph[Inner - 1 - gy][gx] == 'X', false);
    }

    // Back to the checker pattern
    public void ShowChecker(bool instant = false)
    {
        glyphShown = false;

        SetPattern((gx, gy) => (gx + gy) % 2 == 0, instant);
    }

    // Update is called once per frame
    void Update()
    {
        if (glyphShown)
        {
            revertTimer -= Time.deltaTime;
            if (revertTimer <= 0f) ShowChecker();
        }

        // Only the middle 3x3 ever flips; the rim stays light
        for (int cy = 1; cy <= Inner; cy++)
            for (int cx = 1; cx <= Inner; cx++)
                Step(tiles[cx, cy]);
    }

    static string[] GlyphFor(CodeButton button)
    {
        switch (button)
        {
            case CodeButton.Up: return glyphUp;
            case CodeButton.Down: return glyphDown;
            case CodeButton.Left: return glyphLeft;
            case CodeButton.Right: return glyphRight;
            case CodeButton.RotateLeft: return glyphRotateLeft;
            case CodeButton.RotateRight: return glyphRotateRight;
            default: return glyphAction;
        }
    }

    // darkAt(gx, gy) says whether the tile at column gx, row gy (counted from the bottom-left of the 3x3) is dark.
    // Tiles that already show the right side stay put; the others flip, in a wave from the bottom-left.
    void SetPattern(System.Func<int, int, bool> darkAt, bool instant)
    {
        for (int gy = 0; gy < Inner; gy++)
        {
            for (int gx = 0; gx < Inner; gx++)
            {
                Tile tile = tiles[gx + 1, gy + 1];

                tile.wantDark = darkAt(gx, gy);
                tile.wait = (gx + gy) * flipStagger;

                if (instant)
                {
                    tile.showingDark = tile.wantDark;
                    tile.flipping = false;
                    tile.angle = tile.wantDark ? 0f : 180f;
                    Pose(tile);
                }
            }
        }
    }

    void Step(Tile tile)
    {
        if (tile.flipping)
        {
            tile.t += Time.deltaTime / Mathf.Max(0.01f, flipTime);

            if (tile.t >= 1f)
            {
                tile.flipping = false;
                tile.t = 0f;
                tile.angle = tile.toAngle % 360f;
                tile.showingDark = !tile.showingDark;
            }

            Pose(tile);
        }
        else if (tile.showingDark != tile.wantDark)
        {
            tile.wait -= Time.deltaTime;
            if (tile.wait > 0f) return;

            // Always turns the same way round, half a turn at a time
            tile.fromAngle = tile.angle;
            tile.toAngle = tile.angle + 180f;
            tile.t = 0f;
            tile.flipping = true;
        }
    }

    void Pose(Tile tile)
    {
        float angle = tile.angle;
        float lift = 0f;

        if (tile.flipping)
        {
            angle = Mathf.Lerp(tile.fromAngle, tile.toAngle, Mathf.SmoothStep(0f, 1f, tile.t));
            lift = Mathf.Sin(tile.t * Mathf.PI) * liftWhileFlipping;
        }

        tile.pivot.localPosition = tile.home + Vector3.back * lift; // back = toward the viewer
        tile.pivot.localRotation = Quaternion.Euler(0f, angle, 0f);
    }

    // Where a tile rests: the board is centred on this object, with row 0 at the bottom
    Vector3 HomeOf(int cx, int cy)
    {
        return new Vector3((cx - (Size - 1) * 0.5f) * tileSize,
                           (cy - (Size - 1) * 0.5f) * tileSize, 0f);
    }

    Tile BuildTile(int cx, int cy)
    {
        Transform pivot = new GameObject($"Tile {cx},{cy}").transform;
        pivot.SetParent(transform, false);

        // The board is centred on this object, with row 0 at the bottom
        Vector3 home = HomeOf(cx, cy);
        pivot.localPosition = home;

        // A quad is only visible from its -Z side. The dark one faces the viewer; the light one is turned
        // round to face the other way, back to back with it. Turning the tile over swaps them.
        MakeQuad(pivot, "Dark", darkColor, 0f);
        MakeQuad(pivot, "Light", lightColor, 180f);

        return new Tile { pivot = pivot, home = home };
    }

    void MakeQuad(Transform parent, string quadName, Color color, float yaw)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = quadName;
        Destroy(quad.GetComponent<Collider>()); // for looking at only

        quad.transform.SetParent(parent, false);
        quad.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        quad.transform.localScale = Vector3.one * Mathf.Max(0.01f, tileSize - gap);

        Renderer quadRenderer = quad.GetComponent<Renderer>();
        if (tileMaterial != null) quadRenderer.sharedMaterial = tileMaterial;
        quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quadRenderer.receiveShadows = false;

        FirewallWall.Tint(quadRenderer, color);
    }

#if UNITY_EDITOR
// A preview of the area the board covers, drawn in the Scene view while the game isn't running (once it
// is, the real tiles are there): the rim, the checker pattern, and which way the board faces
void OnDrawGizmos()
{
    if (Application.isPlaying) return;

    Gizmos.matrix = transform.localToWorldMatrix;

    float face = Mathf.Max(0.01f, tileSize - gap);

    for (int cy = 0; cy < Size; cy++)
    {
        for (int cx = 0; cx < Size; cx++)
        {
            bool inner = cx >= 1 && cx <= Inner && cy >= 1 && cy <= Inner;
            bool dark = inner && ((cx - 1) + (cy - 1)) % 2 == 0; // the checker, like the real board starts

            Gizmos.color = dark ? darkColor : lightColor;
            Gizmos.DrawCube(HomeOf(cx, cy), new Vector3(face, face, 0.001f));
        }
    }

    // The whole area, and the middle 3x3 that shows the glyphs
    Gizmos.color = Color.yellow;
    Gizmos.DrawWireCube(Vector3.zero, new Vector3(Size * tileSize, Size * tileSize, 0f));
    Gizmos.DrawWireCube(Vector3.zero, new Vector3(Inner * tileSize, Inner * tileSize, 0f));

    // The side the tiles are seen from (-Z): a line out of the middle toward the viewer
    Vector3 toViewer = Vector3.back * tileSize;
    Gizmos.DrawLine(Vector3.zero, toViewer);
    Gizmos.DrawSphere(toViewer, tileSize * 0.08f);
}
#endif
}

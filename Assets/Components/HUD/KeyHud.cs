using UnityEngine;
using UnityEngine.UI;

// Shows how many keys the player has: a small key and a count in the top-left corner.
// Builds its own canvas, like Firepowerhud, so there's no UI to set up by hand. Put it on any object
// in the scene.
public class KeyHud : MonoBehaviour
{
    [SerializeField] EquipSystem equip;
    [SerializeField] Vector2 margin = new Vector2(70f, 70f); // the key's ring, from the top-left corner
    [SerializeField] int fontSize = 36;

    static readonly Color keyColor = new Color(0.95f, 0.85f, 0.30f, 1f); // matches the firepower cursor

    Canvas canvas;
    Text count;
    Sprite ringSprite;
    int shown = -1; // forces the first update

    void Reset() => equip = FindFirstObjectByType<EquipSystem>();

    void Awake()
    {
        if (equip == null) equip = FindFirstObjectByType<EquipSystem>();

        ringSprite = MakeRingSprite(64, 8f);

        BuildUI();
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    void OnDestroy()
    {
        if (ringSprite != null) Destroy(ringSprite.texture);
    }

    // Update is called once per frame
    void Update()
    {
        // The map screen covers everything
        canvas.enabled = !DungeonMapSystem.IsEditing;

        if (equip == null) return;

        if (equip.Keys != shown)
        {
            shown = equip.Keys;
            count.text = "x " + shown;
        }
    }

    void BuildUI()
    {
        var canvasGo = new GameObject("KeyHUDCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);

        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1; // under the equip menu (0) and the map (50)

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        // Everything is placed from the middle of the key's ring, in the top-left corner
        RectTransform root = MakeImage(canvasGo.transform, "Key", Color.clear, null);
        root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = new Vector2(margin.x, -margin.y);
        root.sizeDelta = Vector2.zero;

        // The key lies on its side: a ring, a shaft, and two teeth hanging down from the end
        PlaceImage(root, "Ring", ringSprite, new Vector2(0f, 0f), new Vector2(30f, 30f));
        PlaceImage(root, "Shaft", null, new Vector2(32f, 0f), new Vector2(40f, 7f));
        PlaceImage(root, "Tooth 1", null, new Vector2(40f, -10f), new Vector2(7f, 14f));
        PlaceImage(root, "Tooth 2", null, new Vector2(52f, -10f), new Vector2(7f, 14f));

        count = MakeText(root, "Count", fontSize, TextAnchor.MiddleLeft);
        count.rectTransform.pivot = new Vector2(0f, 0.5f);
        count.rectTransform.sizeDelta = new Vector2(200f, 50f);
        count.rectTransform.anchoredPosition = new Vector2(70f, 0f);
        count.text = "x 0";
    }

    static void PlaceImage(Transform parent, string name, Sprite sprite, Vector2 position, Vector2 size)
    {
        RectTransform part = MakeImage(parent, name, keyColor, sprite);
        part.anchoredPosition = position;
        part.sizeDelta = size;
    }

    static RectTransform MakeImage(Transform parent, string name, Color color, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false; // never steal clicks from other UI

        return (RectTransform)go.transform;
    }

    static Text MakeText(Transform parent, string name, int size, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
        go.transform.SetParent(parent, false);

        var text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.raycastTarget = false;

        return text;
    }

    // A white ring with a soft edge, so no art is needed
    static Sprite MakeRingSprite(int size, float ringWidth)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;

        float radius = size * 0.5f;
        float inner = radius - ringWidth;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius));

                float alpha = Mathf.Clamp01(radius - distance);   // the outer edge
                alpha *= Mathf.Clamp01(distance - inner);        // the hole in the middle

                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}

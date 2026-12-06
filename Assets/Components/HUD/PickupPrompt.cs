using UnityEngine;
using UnityEngine.UI;

// The UI for interactable pickups, built at runtime (nothing to set up by hand):
//   - a small bubble above the player while an interactable pickup is in reach
//   - a yes/no pop-up when the player presses interact next to it. It pauses the game, like the equip menu.
//     Left/Right (or Up/Down) picks Yes or No, interact confirms, and the menu button says no.
// Pickups find it with PickupPrompt.Get(), which makes one if the scene hasn't got one.
public class PickupPrompt : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    static PickupPrompt instance;

    public static PickupPrompt Get()
    {
        if (instance == null) instance = FindFirstObjectByType<PickupPrompt>();
        if (instance == null) instance = new GameObject("PickupPrompt").AddComponent<PickupPrompt>();
        return instance;
    }

    [SerializeField] InputTrackerSystem input;
    [SerializeField] string bubbleText = "!";
    [SerializeField] float bubbleHeight = 0.4f;   // above the top of the player
    [SerializeField] Color highlightColor = new Color(0.95f, 0.85f, 0.30f, 1f); // the chosen button

    Canvas canvas;
    RectTransform bubble, popup, yesBox, noBox;
    Text question, hint, yesLabel, noLabel;
    Image yesImage, noImage;

    Pickup target;
    bool yesSelected = true;
    bool showingNote;       // "can't take that right now", after a yes the rosary couldn't take
    float previousTimeScale = 1f;
    int bubbleFrame = -1;

    EquipSystem equip;
    CharacterController body;
    Camera cam;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        IsOpen = false;

        BuildUI();
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    void OnEnable()
    {
        if (input == null) input = FindFirstObjectByType<InputTrackerSystem>();
        if (input == null) return;

        input.PopupDPadPressed += OnDirection;
        input.PopupConfirmPressed += OnConfirm;
        input.PopupCancelPressed += OnCancel;
    }

    void OnDisable()
    {
        if (input != null)
        {
            input.PopupDPadPressed -= OnDirection;
            input.PopupConfirmPressed -= OnConfirm;
            input.PopupCancelPressed -= OnCancel;
        }

        if (IsOpen) Close();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    // A pickup in reach calls this every frame; the bubble shows while it keeps being called
    public void ShowBubble() => bubbleFrame = Time.frameCount;

    // Opens the yes/no pop-up for a pickup
    public void Ask(Pickup pickup)
    {
        if (IsOpen) return;

        target = pickup;
        yesSelected = true;
        showingNote = false;

        IsOpen = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        popup.gameObject.SetActive(true);
        Refresh();
    }

    void Close()
    {
        IsOpen = false;
        Time.timeScale = previousTimeScale;

        popup.gameObject.SetActive(false);
        target = null;
    }

    void OnDirection(Vector2Int dir)
    {
        if (!IsOpen || showingNote) return;

        if (dir.x < 0) yesSelected = true;
        else if (dir.x > 0) yesSelected = false;
        else yesSelected = !yesSelected;

        Refresh();
    }

    void OnConfirm()
    {
        if (!IsOpen) return;

        if (showingNote || !yesSelected)
        {
            Close();
            return;
        }

        if (target != null && target.TryTake())
        {
            Close();
            return;
        }

        // The player can't take it right now (a full set of beads, say); the pickup stays where it is
        showingNote = true;
        Refresh();
    }

    void OnCancel()
    {
        if (IsOpen) Close();
    }

    void LateUpdate()
    {
        // Pickups run their Update before this, so a request made this frame is already in
        bool show = bubbleFrame == Time.frameCount && !IsOpen && !EquipMenu.IsOpen && !DungeonMapSystem.IsEditing
                    && !PerspectiveShiftSystem.IsTransitioning && !Door.IsTransitioning;

        if (show) show = PlaceBubble();

        bubble.gameObject.SetActive(show);
    }

    // Puts the bubble over the player's head on the screen. False if it can't be placed.
    bool PlaceBubble()
    {
        if (equip == null)
        {
            equip = FindFirstObjectByType<EquipSystem>();
            if (equip == null) return false;

            body = equip.GetComponent<CharacterController>();
        }

        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        Vector3 head = body != null
            ? new Vector3(body.bounds.center.x, body.bounds.max.y + bubbleHeight, body.bounds.center.z)
            : equip.transform.position + Vector3.up * 2.5f;

        Vector3 screen = cam.WorldToScreenPoint(head);
        if (screen.z <= 0f) return false; // behind the camera

        bubble.anchoredPosition = new Vector2(screen.x, screen.y) / canvas.scaleFactor;
        return true;
    }

    void Refresh()
    {
        question.text = showingNote ? (target != null ? target.RefusalNote : "Can't take that right now.")
                            : (target != null ? target.Question : "");

        yesBox.gameObject.SetActive(!showingNote);
        noBox.gameObject.SetActive(!showingNote);

        if (!showingNote)
        {
            SetBox(yesImage, yesLabel, yesSelected);
            SetBox(noImage, noLabel, !yesSelected);
        }

        hint.text = showingNote ? "Interact: close" : "Left / Right: choose     Interact: confirm     Menu: no";
    }

    void SetBox(Image box, Text label, bool selected)
    {
        box.color = selected ? highlightColor : new Color(0.25f, 0.25f, 0.25f, 1f);
        label.color = selected ? Color.black : Color.white;
    }

    void BuildUI()
    {
        GameObject canvasGo = new GameObject("PickupPromptCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);

        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5; // over the HUD (-1) and the equip menu (0), under the map (50)

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        // The bubble over the player: placed from the bottom-left of the screen, standing on its bottom edge
        bubble = MakeImage(canvasGo.transform, "Bubble", new Color(0f, 0f, 0f, 0.7f));
        bubble.anchorMin = bubble.anchorMax = Vector2.zero;
        bubble.pivot = new Vector2(0.5f, 0f);
        bubble.sizeDelta = new Vector2(56f, 56f);

        Text bubbleLabel = MakeText(bubble, "Text", 40, TextAnchor.MiddleCenter);
        Stretch(bubbleLabel.rectTransform);
        bubbleLabel.text = bubbleText;

        bubble.gameObject.SetActive(false);

        // The pop-up, in the middle of the screen
        popup = MakeImage(canvasGo.transform, "Popup", new Color(0f, 0f, 0f, 0.88f));
        popup.anchorMin = popup.anchorMax = popup.pivot = new Vector2(0.5f, 0.5f);
        popup.anchoredPosition = Vector2.zero;
        popup.sizeDelta = new Vector2(620f, 260f);

        question = MakeText(popup, "Question", 40, TextAnchor.MiddleCenter);
        question.rectTransform.anchoredPosition = new Vector2(0f, 60f);
        question.rectTransform.sizeDelta = new Vector2(580f, 90f);

        yesBox = MakeButton(popup, "Yes", "Yes", new Vector2(-130f, -35f), out yesImage, out yesLabel);
        noBox = MakeButton(popup, "No", "No", new Vector2(130f, -35f), out noImage, out noLabel);

        hint = MakeText(popup, "Hint", 22, TextAnchor.MiddleCenter);
        hint.color = new Color(0.7f, 0.7f, 0.7f, 1f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -100f);
        hint.rectTransform.sizeDelta = new Vector2(600f, 40f);

        popup.gameObject.SetActive(false);
    }

    RectTransform MakeButton(RectTransform parent, string boxName, string text, Vector2 position,
                             out Image image, out Text label)
    {
        RectTransform box = MakeImage(parent, boxName, new Color(0.25f, 0.25f, 0.25f, 1f));
        box.anchoredPosition = position;
        box.sizeDelta = new Vector2(200f, 70f);

        image = box.GetComponent<Image>();

        label = MakeText(box, "Text", 36, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        label.text = text;

        return box;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    static RectTransform MakeImage(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false; // never steal clicks from other UI

        return (RectTransform)go.transform;
    }

    static Text MakeText(Transform parent, string name, int size, TextAnchor anchor)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        Text text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.raycastTarget = false;

        return text;
    }
}

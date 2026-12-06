using UnityEngine;

// A chest the player opens with the jump/dash button (through an InteractZone on the same object).
// Opening it gives whatever is inside:
//   equipItem    - an equip item (sword, fez, rosary, heart sword...) goes straight into the player's owned items
//   pickup       - a rosary pickup (bead, big bead or decade) goes straight into the rosary, no object spawned
// A chest can hold either or both. It opens once. If the rosary can't use the pickup right now (beads full, every
// decade collected), the chest stays closed, like a pickup that stays where it is.
// Locks work like a door's: none, singleSwitch, multiSwitch, key (call Unlock()), demon (hidden and locked
// while the demon is hiding it).
[RequireComponent(typeof(InteractZone))]
public class Chest : MonoBehaviour, IInteractable
{
    enum LockType { none, singleSwitch, multiSwitch, key, demon }

    [Header("Contents")]
    [SerializeField] EquipItem equipItem;       // given straight to the player
    [SerializeField] bool givePickup;           // tick to put a pickup in the chest
    [SerializeField] PickupKind pickup;         // Bead, BigBead, Decade or Key
    [SerializeField] int pickupAmount = 1;      // how many (beads and keys)

    [Header("Lock")]
    [SerializeField] LockType lockType;
    [SerializeField] Switch[] switches;         // singleSwitch uses the first one; multiSwitch needs all of them on
    [SerializeField] EnemyAISystem demon;       // demon: the chest is hidden (and locked) while the demon is hiding
    [SerializeField] GameObject lockedVisual;   // optional: shown while the chest is locked (not while it is hidden)

    [Header("Look")]
    [SerializeField] Transform lid;             // optional: the lid pivot, swings open. Empty = a placeholder chest is built
    [SerializeField] float openAngle = 100f;
    [SerializeField] float openTime = 0.4f;

    bool opened;
    bool keyUnlocked;       // key lock: set by Unlock()
    bool hiddenShown;
    bool hiddenApplied;     // the hidden state has been applied at least once
    float lidAmount;        // 0 closed, 1 open
    Renderer[] renderers;
    EquipSystem equip;

    public bool IsOpen => opened;

    // A chest a demon is hiding isn't drawn and can't be opened
    public bool IsHidden => lockType == LockType.demon && demon != null && demon.IsHiding;

    public bool IsLocked
    {
        get
        {
            switch (lockType)
            {
                case LockType.singleSwitch:
                    return switches != null && switches.Length > 0 && switches[0] != null && !switches[0].IsActive;

                case LockType.multiSwitch:
                    if (switches == null) return false;
                    foreach (Switch s in switches)
                        if (s != null && !s.IsActive) return true;
                    return false;

                case LockType.key:
                    return !keyUnlocked;

                case LockType.demon:
                    return IsHidden;

                default:
                    return false;
            }
        }
    }

    // Key lock: whatever opens it (a key item, later) calls this
    public void Unlock() => keyUnlocked = true;

    void Awake()
    {
        if ((lockType == LockType.singleSwitch || lockType == LockType.multiSwitch) &&
            (switches == null || switches.Length == 0))
            Debug.LogWarning($"{name}: lock is {lockType} but no switches are assigned.", this);
        if (lockType == LockType.demon && demon == null)
            Debug.LogWarning($"{name}: lock is demon but no demon is assigned.", this);
        if (equipItem == null && !givePickup)
            Debug.LogWarning($"{name}: the chest is empty (no equip item and no pickup ticked).", this);

        if (lid == null) BuildPlaceholder();

        renderers = GetComponentsInChildren<Renderer>(true);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        // Frozen during a rotation or mode switch, like everything else
        if (PerspectiveShiftSystem.IsTransitioning || Door.IsTransitioning) return;

        // Hidden by a demon: not drawn
        bool hidden = IsHidden;
        if (!hiddenApplied || hidden != hiddenShown)
        {
            hiddenApplied = true;
            hiddenShown = hidden;
            foreach (Renderer r in renderers)
                if (r != null) r.enabled = !hidden;
        }

        if (lockedVisual != null)
            lockedVisual.SetActive(!hidden && !opened && IsLocked);

        // Swing the lid
        if (lid != null)
        {
            lidAmount = Mathf.MoveTowards(lidAmount, opened ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, openTime));
            float eased = Mathf.SmoothStep(0f, 1f, lidAmount);
            lid.localRotation = Quaternion.Euler(-openAngle * eased, 0f, 0f);
        }
    }

    // Called by the InteractZone when the player presses jump/dash next to the chest
    public void Interact()
    {
        if (opened || IsHidden) return;
        if (PerspectiveShiftSystem.IsTransitioning || Door.IsTransitioning) return;

        // A key lock is opened by spending a key
        if (IsLocked && !TryKeyUnlock())
        {
            Debug.Log($"{name} is locked.", this);
            return;
        }

        Open();
    }

    void Open()
    {
        if (equip == null) equip = FindFirstObjectByType<EquipSystem>();
        if (equip == null) return;

        // The pickup first: if the rosary can't take it, the chest stays closed and nothing is given
        if (givePickup && !equip.Collect(pickup, pickupAmount, equipItem))
        {
            Debug.Log($"{name}: the player can't take the {pickup} right now.", this);
            return;
        }

        opened = true;

        if (equipItem != null)
            equip.Give(equipItem); // does nothing if the player already owns it
    }

    // Key lock: spend one of the player's keys to open it. Once opened it stays unlocked, even if the
    // chest then can't give its pickup yet.
    bool TryKeyUnlock()
    {
        if (lockType != LockType.key || keyUnlocked) return false;

        if (equip == null) equip = FindFirstObjectByType<EquipSystem>();
        if (equip == null || !equip.TryUseKey()) return false;

        keyUnlocked = true;
        return true;
    }

    // A placeholder: a box with a flat lid on a hinge at the back. The chest faces local +Z.
    void BuildPlaceholder()
    {
        MakePart("Chest Base", transform, new Vector3(0f, 0.3f, 0f), new Vector3(1f, 0.6f, 0.7f));

        Transform pivot = new GameObject("Lid Pivot").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(0f, 0.6f, -0.35f);
        lid = pivot;

        MakePart("Chest Lid", pivot, new Vector3(0f, 0.075f, 0.35f), new Vector3(1f, 0.15f, 0.7f));
    }

    static void MakePart(string partName, Transform parent, Vector3 localPosition, Vector3 localScale)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = partName;
        Destroy(part.GetComponent<Collider>()); // for looking at only
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
    }
}

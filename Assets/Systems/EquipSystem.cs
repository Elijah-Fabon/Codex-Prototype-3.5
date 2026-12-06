using System;
using System.Collections.Generic;
using UnityEngine;

public class EquipSystem : MonoBehaviour
{
    [SerializeField] InputTrackerSystem input;
    [SerializeField] PerspectiveShiftSystem perspective;
    [SerializeField] Transform muzzle; // where projectiles spawn
    [SerializeField] List<EquipItem> owned = new(); // everything the player has found

    // Indexed by EquipSlot: West, North, East
    [SerializeField] EquipItem[] slots = new EquipItem[3];
    readonly float[] nextUse = new float[3];

    RosaryTrailSystem rosaryTrail;
    EquipSlot? activeRosarySlot;
    RosaryItem rosary; // the player's rosary. It keeps the beads.
    // Keys: picked up like anything else, spent by key locks (doors and chests)
    int keys;

    public event Action SlotsChanged;

    public IReadOnlyList<EquipItem> Owned => owned;
    public PerspectiveShiftSystem Perspective => perspective;
    public Transform Muzzle => muzzle;
    public Transform User => transform;
    public RosaryItem Rosary => rosary;
    public int Keys => keys;

    void Awake()
    {
        rosaryTrail = GetComponent<RosaryTrailSystem>();

        if (rosaryTrail == null)
            rosaryTrail = gameObject.AddComponent<RosaryTrailSystem>();

        FindRosary(); // starts fresh each time the game starts
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (!activeRosarySlot.HasValue) return;

        if (PerspectiveShiftSystem.IsTransitioning ||
            Door.IsTransitioning ||
            EquipMenu.IsOpen ||
            DungeonMapSystem.IsEditing)
        {
            StopRosaryTrail();
            return;
        }

        EquipSlot slot = activeRosarySlot.Value;

        if (!rosaryTrail.IsLaying)
        {
            activeRosarySlot = null;
            return;
        }

        if (input.IsEquipHeld(slot))
            rosaryTrail.ContinueTrail();
        else
            StopRosaryTrail();
    }

    void OnEnable() => input.EquipPressed += OnEquipPressed;
    void OnDisable()
    {
        input.EquipPressed -= OnEquipPressed;

        if (activeRosarySlot.HasValue)
            StopRosaryTrail();
    }

    void OnEquipPressed(EquipSlot slot)
    {
        if (PerspectiveShiftSystem.IsTransitioning) return;

        int i = (int)slot;
        var item = slots[i];
        if (item == null || Time.time < nextUse[i] || !item.CanUse(this)) return;

        nextUse[i] = Time.time + item.cooldown;
        item.Use(this);
    }

    public EquipItem GetSlot(int index) => slots[index];

    // Pass null to empty a slot. An item already in another slot swaps places.
    public void Equip(EquipItem item, EquipSlot slot)
    {
        int i = (int)slot;

        if (item != null)
        {
            for (int j = 0; j < slots.Length; j++)
            {
                if (j != i && slots[j] == item)
                {
                    slots[j] = slots[i];
                    break;
                }
            }
        }

        slots[i] = item;
        FindRosary();
        SlotsChanged?.Invoke();
    }

    // For pickups later
    public void Give(EquipItem item)
    {
        if (item == null || owned.Contains(item)) return;
        owned.Add(item);
        FindRosary();
        SlotsChanged?.Invoke();
    }

    // Collecting. Each returns false if the rosary can't use it right now, so the pickup stays where it is.
    public bool CollectBead() => rosary != null && rosary.TryAddBead();
    public bool CollectBigBead() => rosary != null && rosary.TryAddBigBead();
    public bool CollectDecade() => rosary != null && rosary.TryAddDecade();

    public bool TryUseKey()
    {
        if (keys <= 0) return false;

        keys--;
        return true;
    }

    // One way in for every kind of pickup, used by world pickups and chests alike. Returns false if
    // the player can't take it right now (the pickup stays where it is, the chest stays closed).
    // amount is for beads (as many as fit; it counts if at least one did) and keys.
    public bool Collect(PickupKind kind, int amount = 1, EquipItem item = null)
    {
        amount = Mathf.Max(1, amount);

        switch (kind)
        {
            case PickupKind.Bead:
                {
                    int given = 0;
                    for (int i = 0; i < amount; i++)
                    {
                        if (!CollectBead()) break;
                        given++;
                    }
                    return given > 0;
                }

            case PickupKind.BigBead: return CollectBigBead();
            case PickupKind.Decade: return CollectDecade();
            case PickupKind.Equip: return CollectItem(item);
            case PickupKind.Key:
                keys += amount;
                return true;

            default: return false;
        }
    }

    // An equip item. False if there isn't one, or the player already has it.
    public bool CollectItem(EquipItem item)
    {
        if (item == null || owned.Contains(item)) return false;

        Give(item);
        return true;
    }

    // The rosary is whichever one is equipped, or else owned. One that is new to the player starts
    // fresh (3 beads, no decades).
    void FindRosary()
    {
        RosaryItem found = null;

        foreach (EquipItem item in slots)
            if (found == null && item is RosaryItem equipped) found = equipped;

        foreach (EquipItem item in owned)
            if (found == null && item is RosaryItem ownedRosary) found = ownedRosary;

        if (found != null && found != rosary) found.ResetBeads();

        rosary = found;
    }

    public void BeginRosaryTrail()
    {
        if (rosaryTrail == null || !rosaryTrail.BeginTrail())
            return;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] is RosaryItem &&
                input.IsEquipHeld((EquipSlot)i))
            {
                activeRosarySlot = (EquipSlot)i;
                break;
            }
        }
    }

    void StopRosaryTrail()
    {
        if (rosaryTrail != null)
            rosaryTrail.ReleaseTrail();

        activeRosarySlot = null;
    }
}

using System.Collections.Generic;
using UnityEngine;

// One pickup a zone can spawn: where, and what
[System.Serializable]
public class PickupSpawn
{
    public Transform point;      // where it appears (put the point inside the room, so the pickup goes with the room)
    public Pickup prefab;        // the pickup prefab: its kind, amount and model all come from it
}

// A spot where codes work. It can have codes of its own that only work while the player is standing in
// it, with onMatched wired to things in the scene (a door, a platform...). Codes on the
// CodeInputSystem with "anywhere" off still work inside any zone, as before.
// It can also spawn pickups: when the code named in spawnOnCode is entered while the player is in the zone,
// or whenever SpawnPickups() is called (wire it to a code's onMatched, or anything else).
[RequireComponent(typeof(Collider))]
public class CodeZone : MonoBehaviour
{
    [SerializeField] CodeInputSystem codes;

    [Tooltip("Codes that only work while the player is in this zone (their 'anywhere' setting is ignored)")]
    [SerializeField] List<InputCode> zoneCodes = new();

    [Header("Spawn pickups")]
    [Tooltip("Spawn the pickups when the code with this name is entered while the player is in the zone. Empty = only when SpawnPickups is called.")]
    [SerializeField] string spawnOnCode;
    [SerializeField] List<PickupSpawn> pickupSpawns = new();
    [Tooltip("Spawn them only the first time")]
    [SerializeField] bool spawnOnce = true;

    int inside; // how many of the player's colliders are in the zone right now
    bool spawned;

    void Awake()
    {
        if (codes == null) codes = FindFirstObjectByType<CodeInputSystem>();
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    void Reset() => GetComponent<Collider>().isTrigger = true;

    void OnEnable() => CodeInputSystem.CodeMatched += OnCodeMatched;

    void OnCodeMatched(string codeName)
    {
        if (inside <= 0 || string.IsNullOrEmpty(spawnOnCode) || codeName != spawnOnCode) return;

        SpawnPickups();
    }

    // Puts every pickup in the list at its point
    public void SpawnPickups()
    {
        if (spawnOnce && spawned) return;
        spawned = true;

        foreach (PickupSpawn spawn in pickupSpawns)
        {
            if (spawn.point == null || spawn.prefab == null) continue;

            // Parented to whatever the point is in (the room), so it slides with the room
            Instantiate(spawn.prefab, spawn.point.position, spawn.point.rotation, spawn.point.parent);
        }
    }

    // Shows the spawn points in the Scene view while the zone is selected
    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;

        foreach (PickupSpawn spawn in pickupSpawns)
            if (spawn.point != null) Gizmos.DrawWireSphere(spawn.point.position, 0.3f);
    }

    void OnTriggerEnter(Collider other)
    {
        if (codes == null || !other.CompareTag("Player")) return;

        if (inside++ == 0) codes.EnterZone(zoneCodes);
    }

    void OnTriggerExit(Collider other)
    {
        if (codes == null || !other.CompareTag("Player")) return;

        if (inside > 0 && --inside == 0) codes.ExitZone(zoneCodes);
    }

    // Disabled or destroyed with the player inside: it can't leave any more, so let go of its codes
    void OnDisable()
    {
        CodeInputSystem.CodeMatched -= OnCodeMatched;

        if (inside > 0 && codes != null) codes.ExitZone(zoneCodes);
        inside = 0;
    }
}

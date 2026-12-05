using UnityEngine;

public enum PickupKind { Bead, BigBead, Decade, Key }

// A rosary collectible, picked up by touching it:
//   Bead    - a single bead. Ten of them plus a big bead make a decade.
//   BigBead - the big bead that goes with ten single ones.
//   Decade  - a whole decade at once.
// Only decades raise the rosary's maximum (by 10, up to 53), so beads and big beads just build toward
// one. A pickup the rosary can't use right now (every decade is already collected, or it is already
// holding a full set of beads / a big bead) stays where it is.
// It bobs up and down and turns. Beads (single and big) tumble on two axes, a decade just spins on one.
public class Pickup : MonoBehaviour
{
    [SerializeField] PickupKind kind;
    [SerializeField] GameObject model;          // shown in place of the placeholder sphere
    [SerializeField] float pickupRadius = 0.6f; // the touch area, if the object has no collider of its own
    [SerializeField] int amount = 1;            // beads and keys: how many it gives

    [Header("Motion")]
    [SerializeField] float bobHeight = 0.15f;   // how far it moves up and down from where it is placed
    [SerializeField] float bobSpeed = 0.6f;     // bobs per second
    [SerializeField] float spinSpeed = 60f;     // degrees per second around the vertical axis
    [SerializeField] float tumbleSpeed = 35f;   // degrees per second around the second axis (beads only)

    Transform visual;   // everything you see; it moves so the touch area on this object stays put
    float bobPhase;     // so a row of pickups doesn't bob in step
    float spinAngle;
    float tumbleAngle;

    bool collected;

    EquipSystem equip;
    CharacterController playerBody;
    DungeonRoom room;

    void Awake()
    {
        BuildVisual();

        room = GetComponentInParent<DungeonRoom>();

        bobPhase = Random.value * Mathf.PI * 2f;
        spinAngle = Random.value * 360f;
        tumbleAngle = Random.value * 360f;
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

        TryCollect();

        float dt = Time.deltaTime;

        // Bob
        bobPhase += bobSpeed * Mathf.PI * 2f * dt;
        visual.localPosition = new Vector3(0f, Mathf.Sin(bobPhase) * bobHeight, 0f);

        // Turn: beads (single and big) tumble on two axes, a decade only spins
        spinAngle += spinSpeed * dt;

        if (kind == PickupKind.Decade || kind == PickupKind.Key)
        {
            visual.localRotation = Quaternion.Euler(0f, spinAngle, 0f);
        }
        else
        {
            tumbleAngle += tumbleSpeed * dt;
            visual.localRotation = Quaternion.Euler(tumbleAngle, spinAngle, 0f);
        }
    }

    void BuildVisual()
    {
        visual = new GameObject("Visual").transform;
        visual.SetParent(transform, false);

        if (model != null)
        {
            GameObject instance = Instantiate(model, visual);
            instance.transform.localPosition = Vector3.zero;

            // The model is only for looking at
            foreach (Collider c in instance.GetComponentsInChildren<Collider>())
                Destroy(c);

            return;
        }

        // Placeholder: a sphere, bigger for the bigger pickups
        GameObject shape;

        if (kind == PickupKind.Key)
        {
            shape = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shape.transform.localScale = new Vector3(0.25f, 0.55f, 0.08f);
        }
        else
        {
            float size = kind == PickupKind.Bead ? 0.25f
                       : kind == PickupKind.BigBead ? 0.45f
                       : 0.8f;

            shape = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shape.transform.localScale = Vector3.one * size;
        }

        shape.name = "Placeholder";
        Destroy(shape.GetComponent<Collider>());
        shape.transform.SetParent(visual, false);
    }

    // Touching it collects it. The player's body is checked directly, and in the sidescroller depth
    // doesn't count (like targeting and enemies), so a pickup deeper in the scene than the player
    // still works. It needs no collider.
    void TryCollect()
    {
        if (collected) return;

        // Only the room the player is in (in the sidescroller, rooms behind it line up with it)
        if (room != null && room != DungeonRoom.Current) return;

        if (equip == null)
        {
            equip = FindFirstObjectByType<EquipSystem>();
            if (equip == null) return;

            playerBody = equip.GetComponent<CharacterController>();
        }

        Bounds body = playerBody != null
            ? playerBody.bounds
            : new Bounds(equip.transform.position + Vector3.up, new Vector3(1f, 2f, 1f));

        body.Expand(pickupRadius * 2f); // the radius, on every side

        Vector3 point = transform.position;

        if (PerspectiveShiftSystem.CurrentSidescroller)
        {
            // Slide it along the view onto the player's plane
            Vector3 view = PerspectiveShiftSystem.CurrentViewForward.normalized;
            point -= view * Vector3.Dot(point - body.center, view);
        }

        if (!body.Contains(point)) return;

        if (!equip.Collect(kind, amount)) return;

        collected = true;
        Destroy(gameObject);
    }
}

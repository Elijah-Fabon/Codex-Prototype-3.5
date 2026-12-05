using UnityEngine;

// The rosary, by what you hold with it:
//   pillar direction + Target -> the pillar under the player, and nothing else applies
//   targeted match grid  -> starts a chain
//   D-pad direction      -> that firepower (no target needed)
//   Target button        -> the ordinary projectile
//   nothing              -> lays a bead trail
[CreateAssetMenu(menuName = "Equip/Rosary")]
public class RosaryItem : EquipItem
{
    public Projectile prefab;
    public float speed = 14f;

    [Header("Testing")]
    [Tooltip("Decades the rosary starts the game with, to test with more beads. Leave at 0 for the real start (3 beads). 5 gives the full 53.")]
    [SerializeField, Range(0, MaxDecades)] int startingDecades = 0;

    public const int AbsoluteMaxBeads = 53;  // a rosary never holds more than this
    public const int StartingMaxBeads = 3;   // what every rosary starts with
    public const int DecadeSize = 10;        // single beads in a decade (and each decade adds this to the max)
    public const int MaxDecades = (AbsoluteMaxBeads - StartingMaxBeads) / DecadeSize; // 5

    // Runtime state. It isn't saved in the asset: EquipSystem calls ResetBeads() when the game starts
    int decades;         // decades collected
    int looseBeads;      // single beads collected toward the next decade
    int bigBeads;        // big beads collected toward the next decade
    int beads;           // beads available right now
    float nextBeadReturn;

    public int Decades => decades;
    public int LooseBeads => looseBeads;
    public int BigBeads => bigBeads;
    public int Beads => beads;
    public int MaxBeads => Mathf.Min(AbsoluteMaxBeads, StartingMaxBeads + decades * DecadeSize);
    public bool IsComplete => decades >= MaxDecades; // nothing more to collect

    public override void Use(EquipSystem owner)
    {
        // A targeted match grid takes priority: the D-pad is moving its cursor, so start a chain instead
        TargetingSystem targeting = owner.GetComponent<TargetingSystem>();
        FirepowerSystem firepowers = owner.GetComponent<FirepowerSystem>();

        // A targeted match grid takes priority: the D-pad is moving its cursor, so start a chain
        if (targeting != null && targeting.IsTargetingGrid)
        {
            targeting.TryBeginChain();
            return;
        }

        // Rosary + D-pad direction
        if (firepowers != null && firepowers.TryUseSelected(owner)) return;

        // Rosary + Target
        if (targeting != null && targeting.IsTargeting)
        {
            if (prefab == null)
            {
                Debug.Log("Rosary: no projectile assigned.");
                return;
            }

            // Fired from the muzzle, toward whatever is targeted (otherwise the way the player faces)
            bool aimed = targeting.AimMuzzle();
            Vector3 origin = owner.Muzzle != null ? owner.Muzzle.position : owner.User.position;
            Vector3 direction = aimed ? owner.Muzzle.forward : owner.User.forward;
            Quaternion rotation = aimed ? owner.Muzzle.rotation : owner.User.rotation;

            Projectile p = Instantiate(prefab, origin, rotation);
            p.Launch(direction * speed);
            return;
        }

        // Rosary alone
        owner.BeginRosaryTrail();
    }

    public void ResetBeads()
    {
        decades = Mathf.Min(startingDecades, MaxDecades);
        looseBeads = 0;
        bigBeads = 0;
        beads = MaxBeads;
        nextBeadReturn = 0f;
    }

    public bool TryAddBead()
    {
        if (IsComplete || looseBeads >= DecadeSize) return false; // already holding a full set, waiting for the big bead

        looseBeads++;
        BuildDecades();
        return true;
    }

    public bool TryAddBigBead()
    {
        if (IsComplete || bigBeads >= 1) return false; // already holding it, waiting for the beads

        bigBeads++;
        BuildDecades();
        return true;
    }

    public bool TryAddDecade()
    {
        if (IsComplete) return false;

        decades++;
        Debug.Log($"Rosary: decade collected, max beads {MaxBeads}");
        return true;
    }

    // 10 single beads and a big bead make a decade
    void BuildDecades()
    {
        while (!IsComplete && looseBeads >= DecadeSize && bigBeads >= 1)
        {
            looseBeads -= DecadeSize;
            bigBeads -= 1;
            decades++;
            Debug.Log($"Rosary: decade built, max beads {MaxBeads}");
        }
    }

    public void SpendBead() => beads = Mathf.Max(0, beads - 1);

    // Beads come back one at a time, and the wait starts over whenever one is spent
    public void DelayRegen(float seconds) => nextBeadReturn = Time.time + seconds;

    public void TickRegen(float interval)
    {
        if (beads >= MaxBeads || Time.time < nextBeadReturn) return;

        beads++;
        nextBeadReturn = Time.time + interval;
    }
}

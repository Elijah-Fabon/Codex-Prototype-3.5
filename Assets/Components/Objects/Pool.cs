using UnityEngine;

// A pool of water that fills up inside whatever object this is attached to. The water is a cube or
// a cylinder that is a little smaller than the object (it is sized from the meshes on this object
// and its children), and it rises from the bottom as it fills.
//
// How it connects:
//   Waterway cell -> pool   Put this pool in a Waterway Cell's "Pool" slot on the WaterwaySystem.
//                           The pool fills while water is reaching that cell.
//   Pool -> waterway        Put a waterway in "Fills Waterway". That waterway starts dry
//                           and its source turns on once the pool is full.
//   Pool -> platforms       Put platforms in "Platforms". They float on the water: only their
//                           height changes, following the water's surface.
//
//   Shape        = Cube, or Cylinder (the cylinder fits inside the smaller of the width and depth).
//   Size From    = optional. Use only the meshes under this object to size the water, for example
//                  the inside of a basin, so the basin's walls aren't counted.
//   Shrink       = how much smaller the water is than the object, as a fraction of its size.
//   Water Height = how high the water gets when the pool is full, as a fraction of the pool's
//                  height (1 = all the way up). Can also be changed while playing (SetWaterHeight).
//   Fill Time    = seconds to go from empty to full. Drain Time is the way back.
//   Drains When Dry = the water goes back down when no water is reaching the pool any more.
//   Float Offset = raises or lowers the platforms relative to the surface (a platform sits with its
//                  pivot at the surface plus this, so use it to line up its top with the water).
public class Pool : MonoBehaviour
{
    public enum PoolShape { Cube, Cylinder }

    [Header("Shape")]
    [SerializeField] PoolShape shape = PoolShape.Cube;
    [SerializeField] Transform sizeFrom;
    [SerializeField, Range(0f, 0.5f)] float shrink = 0.1f;
    [SerializeField, Range(0.05f, 1f)] float waterHeight = 1f; // how high the water gets when full, as a fraction of the pool's height

    [Header("Filling")]
    [SerializeField, Min(0.01f)] float fillTime = 2f;
    [SerializeField, Min(0.01f)] float drainTime = 1f;
    [SerializeField] bool drainsWhenDry = true;
    [SerializeField, Range(0.05f, 1f)] float fullAt = 1f; // how full it has to be to count as full

    [Header("Fills")]
    [SerializeField] WaterwaySystem fillsWaterway;        // optional: turned on while this pool is full

    [Header("Water")]
    [SerializeField] Material waterMaterial;              // optional; use a transparent one for see-through water
    [SerializeField] Color waterColor = new Color(0.2f, 0.55f, 1f, 0.85f);

    [Header("Floating platforms")]
    [SerializeField] PlatformSystem[] platforms;          // float on the water's surface (height only)
    [SerializeField] float floatOffset = 0f;              // platform height relative to the surface

    Transform water;
    Vector3 fullCenter;   // in this object's local space
    Vector3 fullSize;
    float fill;           // 0 = empty, 1 = full
    bool filling;

    public float Fill => fill;
    public bool IsFull => fill >= fullAt - 0.0001f;
    public float WaterHeight => waterHeight;

    // The waterway calls this every frame for the cell this pool is attached to
    public void SetFilling(bool value) => filling = value;

    // Changes how high the water gets when full (a fraction of the pool's height)
    public void SetWaterHeight(float fraction) => waterHeight = Mathf.Clamp(fraction, 0.05f, 1f);

    void Awake()
    {
        GetFullSize(out fullCenter, out fullSize);
        BuildWater();

        // The waterway stays dry until this pool is full
        if (fillsWaterway != null) fillsWaterway.SetFed(false);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    void BuildWater()
    {
        GameObject cube = GameObject.CreatePrimitive(shape == PoolShape.Cylinder ? PrimitiveType.Cylinder : PrimitiveType.Cube);
        cube.name = "Pool Water";
        Destroy(cube.GetComponent<Collider>());
        cube.transform.SetParent(transform, false);
        water = cube.transform;

        Renderer renderer = cube.GetComponent<Renderer>();
        if (waterMaterial != null) renderer.sharedMaterial = waterMaterial;
        FirewallWall.Tint(renderer, waterColor);

        cube.SetActive(false); // until there is some water in it
    }

    // Update is called once per frame
    void Update()
    {
        if (water == null) return;

        // Frozen during a rotation or mode switch, like the waterway
        if (PerspectiveShiftSystem.IsTransitioning || Door.IsTransitioning || DungeonMapSystem.IsEditing) return;

        if (filling) fill = Mathf.MoveTowards(fill, 1f, Time.deltaTime / fillTime);
        else if (drainsWhenDry) fill = Mathf.MoveTowards(fill, 0f, Time.deltaTime / drainTime);

        ApplyFill();
        FloatPlatforms();

        if (fillsWaterway != null) fillsWaterway.SetFed(IsFull);
    }

    // How tall the water is right now, in this object's local units
    float CurrentHeight => fullSize.y * waterHeight * fill;

    // The water rises from the bottom of the (shrunk) volume
    void ApplyFill()
    {
        float height = CurrentHeight;

        bool visible = fill > 0.001f && height > 0.0001f;
        water.gameObject.SetActive(visible);
        if (!visible) return;

        water.localPosition = new Vector3(fullCenter.x,
                                          fullCenter.y - fullSize.y * 0.5f + height * 0.5f,
                                          fullCenter.z);
        water.localRotation = Quaternion.identity;

        if (shape == PoolShape.Cube)
        {
            water.localScale = new Vector3(fullSize.x, height, fullSize.z);
        }
        else
        {
            // A Unity cylinder is 1 wide and 2 tall
            float diameter = Mathf.Min(fullSize.x, fullSize.z);
            water.localScale = new Vector3(diameter, height * 0.5f, diameter);
        }
    }

    // ---------------------------------------------------------------- platforms

    // The height of the water's surface in the world right now (the bottom of the pool when empty)
    float SurfaceWorldY()
    {
        Vector3 surface = new Vector3(fullCenter.x,
                                      fullCenter.y - fullSize.y * 0.5f + CurrentHeight,
                                      fullCenter.z);
        return transform.TransformPoint(surface).y;
    }

    // Platforms ride the surface. Only their height is touched.
    void FloatPlatforms()
    {
        if (platforms == null || platforms.Length == 0) return;

        float y = SurfaceWorldY() + floatOffset;

        foreach (PlatformSystem platform in platforms)
            if (platform != null) platform.SetFloatHeight(y);
    }

    // ---------------------------------------------------------------- size

    // The meshes' bounds in this object's local space, so a turned or scaled pool still fits
    bool TryGetLocalBounds(out Bounds result)
    {
        result = new Bounds();
        bool found = false;

        Transform root = sizeFrom != null ? sizeFrom : transform;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            if (water != null && mf.transform.IsChildOf(water)) continue; // not the water itself

            Matrix4x4 toLocal = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Vector3 min = mf.sharedMesh.bounds.min;
            Vector3 max = mf.sharedMesh.bounds.max;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x,
                                             (i & 2) == 0 ? min.y : max.y,
                                             (i & 4) == 0 ? min.z : max.z);
                Vector3 p = toLocal.MultiplyPoint3x4(corner);

                if (!found) { result = new Bounds(p, Vector3.zero); found = true; }
                else result.Encapsulate(p);
            }
        }

        return found;
    }

    void GetFullSize(out Vector3 center, out Vector3 size)
    {
        Bounds b = TryGetLocalBounds(out Bounds found) ? found : new Bounds(Vector3.zero, Vector3.one);

        center = b.center;
        size = b.size * (1f - shrink);
    }

#if UNITY_EDITOR
    // ---------------------------------------------------------------- editor preview

    // Outlines the water's full size in the Scene view, and draws a line to the waterway it fills
    void OnDrawGizmos()
    {
        if (Application.isPlaying) return;

        GetFullSize(out Vector3 center, out Vector3 size);

        float height = size.y * Mathf.Clamp(waterHeight, 0.05f, 1f);
        Vector3 waterSize = new Vector3(size.x, height, size.z);
        Vector3 waterCenter = new Vector3(center.x, center.y - size.y * 0.5f + height * 0.5f, center.z);

        Gizmos.matrix = transform.localToWorldMatrix;
        
        // The whole volume the water could use
        Gizmos.color = new Color(waterColor.r, waterColor.g, waterColor.b, 0.25f);
        DrawShape(center, size);

        // The water when full
        Gizmos.color = new Color(waterColor.r, waterColor.g, waterColor.b, 0.9f);
        DrawShape(waterCenter, waterSize);

        Gizmos.matrix = Matrix4x4.identity;

        if (fillsWaterway != null)
        {
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 1f);
            Gizmos.DrawLine(transform.TransformPoint(center), fillsWaterway.transform.position);
        }

        // Each platform, and the height it will sit at when the water is full
        if (platforms != null)
        {
            Vector3 surface = transform.TransformPoint(new Vector3(center.x, center.y - size.y * 0.5f + height, center.z));

            foreach (PlatformSystem platform in platforms)
            {
                if (platform == null) continue;

                Vector3 target = new Vector3(platform.transform.position.x, surface.y + floatOffset, platform.transform.position.z);

                Gizmos.color = new Color(0.3f, 1f, 0.6f, 1f);
                Gizmos.DrawLine(transform.TransformPoint(waterCenter), platform.transform.position);
                Gizmos.DrawWireSphere(target, 0.15f);
            }
        }
    }

    void DrawShape(Vector3 center, Vector3 size)
    {
        if (shape == PoolShape.Cube) Gizmos.DrawWireCube(center, size);
        else DrawWireCylinder(center, Mathf.Min(size.x, size.z) * 0.5f, size.y);
    }

    static void DrawWireCylinder(Vector3 center, float radius, float height)
    {
        const int segments = 24;
        float half = height * 0.5f;

        Vector3 prevTop = center + new Vector3(radius, half, 0f);
        Vector3 prevBottom = center + new Vector3(radius, -half, 0f);

        for (int i = 1; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Vector3 top = center + offset + Vector3.up * half;
            Vector3 bottom = center + offset - Vector3.up * half;

            Gizmos.DrawLine(prevTop, top);
            Gizmos.DrawLine(prevBottom, bottom);
            if (i % (segments / 4) == 0) Gizmos.DrawLine(top, bottom);

            prevTop = top;
            prevBottom = bottom;
        }
    }
#endif
}

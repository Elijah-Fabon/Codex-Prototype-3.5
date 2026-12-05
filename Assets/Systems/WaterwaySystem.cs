using System.Collections.Generic;
using UnityEngine;

// A row of blocks that works like a MatchGrid (it is one: it targets, chains and breaks the same way)
// with a stream of water running along it. Cells are open by default. The cells listed under Blocked
// Cells have a block in them, and the water can't get past a block. Clear the blocks by chaining
// them, like on the match grid, and the water carries on.
//
//   Columns      = how many cells long the waterway is. (Rows is always 1 and Cell Overrides is
//                  filled in from Blocked Cells, so ignore both.)
//   Source Cell  = where the water comes from. It spreads out from the middle of that cell.
//
//   Feeding      = if a Pool has this waterway in its "Fills Waterway" slot, the water stays
//                  off until that pool is full.
//   Waterway Cells -> Pool = a pool that fills while the water is reaching that cell (the bottom
//                  of the fall, for a waterfall cell).
//
// The cells are as long as the block prefab, so the blocks sit flush against each other, and the
// water is one smooth piece that is a little slimmer than the blocks.
public class WaterwaySystem : MatchGridSystem
{
    public enum FlowDirection { Both, Forward, Backward } // forward = toward the last cell

    [System.Serializable]
    public class BlockedCell
    {
        public int cell;                 // 0 is the first cell
        public bool locked;              // can't be matched
        public bool regenerates = true;  // comes back after being broken
    }

    [System.Serializable]
    public class WaterwayCell
    {
        public int cell;
        public WaterwayModule module = WaterwayModule.Straight;

        [Min(1)]
        public int waterfallLength = 1;

        public Pool pool;           // optional: fills while water is reaching this cell
    }

    public enum WaterwayModule
    {
        Straight,
        Left,
        Right,
        Waterfall
    }

    class WaterSegment
    {
        public Transform transform;
        public Vector3 start;
        public Vector3 direction;
        public float length;
        public float startDistance;
    }

    [Header("Waterway")]
    [SerializeField] int sourceCell = 0;
    [SerializeField] FlowDirection flow = FlowDirection.Both;
    [SerializeField] BlockedCell[] blockedCells;
    [SerializeField] bool sizeCellsFromPrefab = true; // cells as long as the block, so the blocks are seamless

    [Header("Waterway Modules")]
    [SerializeField] GameObject straightModule;       // optional: a piece for every cell, the trough the water runs in (open side up)
    [SerializeField] GameObject leftModule;
    [SerializeField] GameObject rightModule;
    [SerializeField] GameObject waterfallTopModule;
    [SerializeField] GameObject waterfallBottomModule;     
    [SerializeField] Vector3 channelRotation;         // turns that piece (degrees) so its channel runs along the waterway

    [SerializeField] WaterwayCell[] waterwayCells;

    [Header("Water")]
    [SerializeField] Material waterMaterial;          // optional; use a transparent one for see-through water
    [SerializeField] Color waterColor = new Color(0.2f, 0.55f, 1f, 0.85f);
    [SerializeField, Range(0.2f, 1f)] float waterThickness = 0.8f; // of the block's height and depth
    [SerializeField] float flowSpeed = 3f;            // cells per second the water advances
    [SerializeField] float drainSpeed = 6f;           // cells per second it pulls back when a block is in the way again

    Transform water;                  // the stretched cube
    Vector3 blockSize = Vector3.one;

    Vector3[] cellPositions;
    Vector3[] waterfallBottomPositions;
    Quaternion[] cellRotations;

    WaterSegment[] waterSegments;
    Vector3[] waterPathPoints;
    float[] waterPathDistances;

    float[] cellDistances;
    float[] cellExitDistances;

    float sourceDistance;
    float reachForward;               // how far the water has got from the source's middle, in cells
    float reachBackward;

    bool fed = true;                  // false while it is waiting for its pool to fill

    BoxCollider[] cellTriggers;       // one per cell that can hold a block; on only while the block is there

    protected override void Awake()
    {
        base.Awake();

        rows = 1;
        sourceCell = Mathf.Clamp(sourceCell, 0, Mathf.Max(0, columns - 1));

        ApplyCellSize();
        BuildOverrides();
        BuildCellPath();
        BuildWaterPath();
        BuildChannel();
        BuildWater();
        BuildCellTriggers();
    }

    // A WaterPool calls this: true turns the source on, false shuts it off again
    public void SetFed(bool value) => fed = value;

    // ---------------------------------------------------------------- setup

    // The source cell sits at this object's origin and the rest of the row is built outward from it
    protected override Vector3 CellToLocal(Vector2Int c)
    {
        BuildCellPathIfNeeded();
        return cellPositions[Mathf.Clamp(c.x, 0, columns - 1)];
    }

    // The match grid's one big box isn't used. Each blocked cell gets its own small trigger instead
    // (see BuildCellTriggers), so the targeting volume is only ever around the blocks.
    protected override void FitTrigger()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null) box.enabled = false;
    }

    // A trigger the size of the cell for every cell that is ever blocked, on the waterway's layer so
    // targeting finds it
    void BuildCellTriggers()
    {
        BuildCellPathIfNeeded();
        cellTriggers = new BoxCollider[columns];

        for (int x = 0; x < columns; x++)
        {
            if (FindBlocked(x) == null) continue;

            GameObject cell = new GameObject($"Targeting {x}");
            cell.layer = gameObject.layer;
            cell.transform.SetParent(transform, false);
            cell.transform.localPosition = cellPositions[x];

            BoxCollider box = cell.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(cellSize.x, blockSize.y, cellSize.x);
            box.enabled = false;

            cellTriggers[x] = box;
        }
    }

    // A cell's trigger is on only while its block is there, so a cleared cell stops counting
    void UpdateCellTriggers()
    {
        if (cellTriggers == null) return;

        for (int x = 0; x < cellTriggers.Length; x++)
            if (cellTriggers[x] != null)
                cellTriggers[x].enabled = IsBlockedNow(x);
    }

    // The nearest point on a block that is still there. (The match grid would use its one box.)
    public override Vector3 ClosestPoint(Vector3 point)
    {
        BuildCellPathIfNeeded();

        Vector3 local = transform.InverseTransformPoint(point);
        Vector3 size = new Vector3(cellSize.x, blockSize.y, cellSize.x);

        Vector3 best = transform.position;
        float bestDistance = float.MaxValue;

        for (int x = 0; x < columns; x++)
        {
            if (!IsBlockedNow(x)) continue;

            Vector3 closest = new Bounds(cellPositions[x], size).ClosestPoint(local);
            float distance = (closest - local).sqrMagnitude;
            if (distance >= bestDistance) continue;

            bestDistance = distance;
            best = transform.TransformPoint(closest);
        }

        return best;
    }

    void BuildCellPathIfNeeded()
    {
        if (cellPositions != null && cellPositions.Length == columns)
            return;

        BuildCellPath();
    }

    WaterwayModule GetModule(int x)
    {
        if (waterwayCells != null)
        {
            foreach (WaterwayCell entry in waterwayCells)
            {
                if (entry != null && entry.cell == x)
                    return entry.module;
            }
        }

        return WaterwayModule.Straight;
    }

    int GetWaterfallLength(int x)
    {
        if (waterwayCells != null)
        {
            foreach (WaterwayCell entry in waterwayCells)
            {
                if (entry != null && entry.cell == x)
                    return Mathf.Max(1, entry.waterfallLength);
            }
        }

        return 1;
    }

    void BuildCellPath()
    {
        cellPositions = new Vector3[columns];
        cellRotations = new Quaternion[columns];
        waterfallBottomPositions = new Vector3[columns];

        Vector3 position = Vector3.zero;
        Vector3 direction = Vector3.right;

        for (int x = 0; x < columns; x++)
        {
            cellPositions[x] = position;

            // Turned about the vertical axis only. FromToRotation is ambiguous for a piece heading
            // straight back along -X and can leave it upside down.
            cellRotations[x] = Quaternion.Euler(0f, -Mathf.Atan2(direction.z, direction.x) * Mathf.Rad2Deg, 0f);

            WaterwayModule module = GetModule(x);

            if (module == WaterwayModule.Waterfall)
            {
                int length = GetWaterfallLength(x);

                // Bottom module sits after the intermediate straight pieces.
                waterfallBottomPositions[x] =
                    position + Vector3.down * ((length + 1) * cellSize.x);

                // The next logical cell starts after the waterfall bottom.
                position = waterfallBottomPositions[x] + direction * cellSize.x;
            }
            else
            {
                if (module == WaterwayModule.Left)
                    direction = Quaternion.Euler(0f, -90f, 0f) * direction;

                else if (module == WaterwayModule.Right)
                    direction = Quaternion.Euler(0f, 90f, 0f) * direction;

                position += direction * cellSize.x;
            }
        }

        // Keep the source cell at the object's origin.
        int originCell = Mathf.Clamp(sourceCell, 0, columns - 1);
        Vector3 offset = cellPositions[originCell];

        for (int x = 0; x < columns; x++)
        {
            cellPositions[x] -= offset;
            waterfallBottomPositions[x] -= offset;
        }
    }

    // The block prefab's size, so the cells can be made to fit it
    static bool TryGetMeshSize(GameObject prefab, Quaternion rotation, out Vector3 size)
    {
        size = Vector3.one;
        if (prefab == null) return false;

        MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return false;

        Vector3 turned = rotation * Vector3.Scale(mf.sharedMesh.bounds.size, mf.transform.lossyScale);
        size = new Vector3(Mathf.Abs(turned.x), Mathf.Abs(turned.y), Mathf.Abs(turned.z));
        return true;
    }

    void ApplyCellSize()
    {
        GameObject blockObject = blockPrefab != null ? blockPrefab.gameObject : null;

        if (TryGetMeshSize(blockObject, Quaternion.identity, out Vector3 block))
            blockSize = block;
        else
            blockSize = new Vector3(cellSize.x, cellSize.y, Mathf.Min(cellSize.x, cellSize.y));

        if (!sizeCellsFromPrefab) return;

        float length = blockSize.x;
        if (TryGetMeshSize(straightModule, Quaternion.Euler(channelRotation), out Vector3 channel))
            length = channel.x;

        cellSize = new Vector2(length, blockSize.y);
    }

    BlockedCell FindBlocked(int x)
    {
        if (blockedCells == null) return null;

        foreach (BlockedCell b in blockedCells)
            if (b != null && b.cell == x) return b;

        return null;
    }

    // The match grid makes a block in every cell except the empty ones, so every cell that isn't
    // listed as blocked is marked empty
    void BuildOverrides()
    {
        overrides = new CellOverride[columns];

        for (int x = 0; x < columns; x++)
        {
            BlockedCell blocked = FindBlocked(x);

            overrides[x] = new CellOverride
            {
                cell = new Vector2Int(x, 0),
                empty = blocked == null,
                locked = blocked != null && blocked.locked,
                regenerates = blocked == null || blocked.regenerates
            };
        }
    }

    void BuildChannel()
    {
        BuildCellPathIfNeeded();

        for (int x = 0; x < columns; x++)
        {
            WaterwayModule module = GetModule(x);

            if (module == WaterwayModule.Waterfall)
            {
                int length = GetWaterfallLength(x);

                // Top module
                CreateChannelPiece(
                    waterfallTopModule,
                    $"Waterfall Top {x}",
                    cellPositions[x],
                    cellRotations[x]
                );

                // Same orientation as the top module, dropped straight down: pitched about its own
                // side axis, so the open side faces the way the top's does whichever way it is heading
                Quaternion verticalRotation = cellRotations[x] * Quaternion.Euler(0f, 0f, -90f);

                for (int i = 1; i <= length; i++)
                {
                    Vector3 position =
                        cellPositions[x] + Vector3.down * (i * cellSize.x);

                    CreateChannelPiece(
                        straightModule,
                        $"Waterfall Straight {x}_{i}",
                        position,
                        verticalRotation
                    );
                }

                // Bottom module
                CreateChannelPiece(
                    waterfallBottomModule,
                    $"Waterfall Bottom {x}",
                    waterfallBottomPositions[x],
                    cellRotations[x]
                );

                continue;
            }

            GameObject prefab = straightModule;

            switch (module)
            {
                case WaterwayModule.Left:
                    prefab = leftModule;
                    break;

                case WaterwayModule.Right:
                    prefab = rightModule;
                    break;
            }

            CreateChannelPiece(
                prefab,
                $"Waterway {module} {x}",
                cellPositions[x],
                cellRotations[x]
            );
        }
    }

    void CreateChannelPiece(
        GameObject prefab,
        string pieceName,
        Vector3 position,
        Quaternion rotation)
    {
        if (prefab == null) return;

        GameObject piece = Instantiate(prefab, transform);
        piece.name = pieceName;

        piece.transform.localPosition = position;
        piece.transform.localRotation =
            rotation * Quaternion.Euler(channelRotation);
    }

    void BuildWaterPath()
    {
        List<Vector3> points = new List<Vector3>();

        cellDistances = new float[columns];
        cellExitDistances = new float[columns];

        // Extend the beginning half a cell before the first module.
        Vector3 startDirection = cellRotations[0] * Vector3.right;
        Vector3 startPosition = cellPositions[0] - startDirection * (cellSize.x * 0.5f);

        points.Add(startPosition);

        float distance = 0f;

        for (int x = 0; x < columns; x++)
        {
            Vector3 position = cellPositions[x];

            distance += Vector3.Distance(points[points.Count - 1], position);

            points.Add(position);
            cellDistances[x] = distance;

            if (GetModule(x) == WaterwayModule.Waterfall)
            {
                int length = GetWaterfallLength(x);

                for (int i = 1; i <= length + 1; i++)
                {
                    Vector3 next = position + Vector3.down * (i * cellSize.x);

                    distance += Vector3.Distance(
                        points[points.Count - 1],
                        next
                    );

                    points.Add(next);
                }
            }

            cellExitDistances[x] = distance;
        }

        // Extend the end half a cell beyond the final module.
        Vector3 endDirection;

        int lastCell = columns - 1;
        WaterwayModule lastModule = GetModule(lastCell);

        if (lastModule == WaterwayModule.Waterfall)
        {
            endDirection = Vector3.down;
        }
        else
        {
            endDirection = cellRotations[lastCell] * Vector3.right;

            if (lastModule == WaterwayModule.Left)
                endDirection = Quaternion.Euler(0f, -90f, 0f) * endDirection;
            else if (lastModule == WaterwayModule.Right)
                endDirection = Quaternion.Euler(0f, 90f, 0f) * endDirection;
        }

        Vector3 endPosition = points[points.Count - 1]
            + endDirection * (cellSize.x * 0.5f);

        points.Add(endPosition);

        waterPathPoints = points.ToArray();
        waterPathDistances = new float[waterPathPoints.Length];

        float totalDistance = 0f;

        for (int i = 0; i < waterPathPoints.Length; i++)
        {
            if (i > 0)
                totalDistance += Vector3.Distance(
                    waterPathPoints[i - 1],
                    waterPathPoints[i]
                );

            waterPathDistances[i] = totalDistance;
        }

        sourceDistance = cellDistances[sourceCell];
    }

    void BuildWater()
    {
        waterSegments = new WaterSegment[waterPathPoints.Length - 1];

        for (int i = 0; i < waterSegments.Length; i++)
        {
            Vector3 start = waterPathPoints[i];
            Vector3 end = waterPathPoints[i + 1];

            Vector3 difference = end - start;
            float length = difference.magnitude;

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = $"Water Segment {i}";

            Destroy(cube.GetComponent<Collider>());

            cube.transform.SetParent(transform, false);

            Renderer renderer = cube.GetComponent<Renderer>();

            if (waterMaterial != null)
                renderer.sharedMaterial = waterMaterial;

            FirewallWall.Tint(renderer, waterColor);

            waterSegments[i] = new WaterSegment
            {
                transform = cube.transform,
                start = start,
                direction = difference.normalized,
                length = length,
                startDistance = waterPathDistances[i]
            };

            cube.SetActive(false);
        }
    }

    // ---------------------------------------------------------------- the water

    void Update()
    {
        if (waterSegments == null) return;

        UpdateCellTriggers();  

        if (PerspectiveShiftSystem.IsTransitioning ||
            Door.IsTransitioning ||
            DungeonMapSystem.IsEditing)
            return;

        float targetForward = 0f;
        float targetBackward = 0f;

        // No water while the source is blocked, or while it is still waiting for its pool to fill
        if (fed && !IsBlockedNow(sourceCell))
        {
            // Forward: toward the last logical cell.
            if (flow != FlowDirection.Backward)
            {
                targetForward = GetReach(+1);
            }

            // Backward: toward the first logical cell.
            if (flow != FlowDirection.Forward)
            {
                targetBackward = GetReach(-1);
            }
        }

        float speed = flowSpeed * cellSize.x;
        float drain = drainSpeed * cellSize.x;

        reachForward = Mathf.MoveTowards(
            reachForward,
            targetForward,
            (targetForward >= reachForward ? speed : drain) * Time.deltaTime
        );

        reachBackward = Mathf.MoveTowards(
            reachBackward,
            targetBackward,
            (targetBackward >= reachBackward ? speed : drain) * Time.deltaTime
        );

        UpdatePools();

        float waterStart = sourceDistance - reachBackward;
        float waterEnd = sourceDistance + reachForward;

        for (int i = 0; i < waterSegments.Length; i++)
        {
            WaterSegment segment = waterSegments[i];

            float segmentStart = segment.startDistance;
            float segmentEnd = segmentStart + segment.length;

            float visibleStart = Mathf.Max(segmentStart, waterStart);
            float visibleEnd = Mathf.Min(segmentEnd, waterEnd);

            float visibleLength = visibleEnd - visibleStart;

            if (visibleLength <= 0.001f)
            {
                segment.transform.gameObject.SetActive(false);
                continue;
            }

            float offset = visibleStart - segmentStart;

            segment.transform.gameObject.SetActive(true);

            segment.transform.localPosition =
                segment.start +
                segment.direction * (offset + visibleLength * 0.5f);

            segment.transform.localRotation =
                Quaternion.FromToRotation(Vector3.right, segment.direction);

            segment.transform.localScale = new Vector3(
                visibleLength,
                blockSize.y * waterThickness,
                blockSize.z * waterThickness
            );
        }
    }

    bool IsBlockedNow(int x) => BlockAt(new Vector2Int(x, 0)) != null;

    // Tells each cell's pool whether water is reaching its cell right now
    void UpdatePools()
    {
        if (waterwayCells == null) return;

        foreach (WaterwayCell entry in waterwayCells)
            if (entry != null && entry.pool != null)
                entry.pool.SetFilling(IsWet(entry.cell));
    }

    // Has the water got to this cell? That is the middle of the cell, or the bottom of the fall for
    // a waterfall cell (that is where the cell's exit distance is).
    bool IsWet(int x)
    {
        if (x < 0 || x >= columns) return false;
        if (reachForward + reachBackward <= 0.001f) return false;
        if (IsBlockedNow(x)) return false;

        float distance = cellExitDistances[x];

        return distance >= sourceDistance - reachBackward - 0.001f
            && distance <= sourceDistance + reachForward + 0.001f;
    }

    // How far the water can reach from the source cell's middle, in cells: up to the near edge of
    // the first block in the way, or to the end of the waterway
    float GetReach(int direction)
    {
        if (direction > 0)
        {
            for (int x = sourceCell + 1; x < columns; x++)
            {
                if (IsBlockedNow(x))
                {
                    float boundary =
                        (cellExitDistances[x - 1] + cellDistances[x]) * 0.5f;

                    return Mathf.Max(0f, boundary - sourceDistance);
                }
            }

            return waterPathDistances[waterPathDistances.Length - 1] - sourceDistance;
        }

        for (int x = sourceCell - 1; x >= 0; x--)
        {
            if (IsBlockedNow(x))
            {
                float boundary;

                if (x > 0)
                {
                    boundary =
                        (cellExitDistances[x - 1] + cellDistances[x]) * 0.5f;
                }
                else
                {
                    boundary = cellDistances[0];
                }

                return Mathf.Max(0f, sourceDistance - boundary);
            }
        }

        return sourceDistance;
    }

    float GetPreviewReach(int direction)
    {
        if (direction > 0)
        {
            for (int x = sourceCell + 1; x < columns; x++)
            {
                if (IsBlockedByDesign(x))
                {
                    float boundary =
                        (cellExitDistances[x - 1] + cellDistances[x]) * 0.5f;

                    return Mathf.Max(0f, boundary - sourceDistance);
                }
            }

            return waterPathDistances[waterPathDistances.Length - 1] - sourceDistance;
        }

        for (int x = sourceCell - 1; x >= 0; x--)
        {
            if (IsBlockedByDesign(x))
            {
                float boundary = x > 0
                    ? (cellExitDistances[x - 1] + cellDistances[x]) * 0.5f
                    : cellDistances[0];

                return Mathf.Max(0f, sourceDistance - boundary);
            }
        }

        return sourceDistance;
    }

#if UNITY_EDITOR
    // ---------------------------------------------------------------- editor preview

    protected override void OnValidate()
    {
        rows = 1;
        sourceCell = Mathf.Clamp(sourceCell, 0, Mathf.Max(0, columns - 1));
        flowSpeed = Mathf.Max(0.01f, flowSpeed);
        drainSpeed = Mathf.Max(0.01f, drainSpeed);

        ApplyCellSize();
        cellPositions = null;
        cellRotations = null;
        waterfallBottomPositions = null;

        BuildCellPath();

        if (waterwayCells != null)
        {
            foreach (WaterwayCell entry in waterwayCells)
            {
                if (entry != null)
                {
                    entry.cell = Mathf.Clamp(entry.cell, 0, columns - 1);
                    entry.waterfallLength = Mathf.Max(1, entry.waterfallLength);
                }
            }
        }
        base.OnValidate();
    }

    bool IsBlockedByDesign(int x) => FindBlocked(x) != null;

    // Draws the waterway in the Scene view while editing: a ghost block in each blocked cell (cyan =
    // normal, grey = locked, yellow = doesn't regenerate), an outline for each open cell, the
    // source, and the stretch of water that would run with those blocks in place.
    void OnDrawGizmos()
    {
        if (!showPreview || Application.isPlaying) return;

        // Same idea as the match grid: the block prefab's own mesh if it has one, otherwise a box
        Mesh mesh = null;
        Matrix4x4 meshOffset = Matrix4x4.identity;
        Vector3 prefabScale = Vector3.one;

        if (blockPrefab != null)
        {
            prefabScale = blockPrefab.transform.localScale;

            MeshFilter mf = blockPrefab.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                mesh = mf.sharedMesh;
                meshOffset = blockPrefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            }
        }

        Matrix4x4 toWorld = transform.localToWorldMatrix;

        for (int x = 0; x < columns; x++)
        {
            Vector3 local = CellToLocal(new Vector2Int(x, 0));
            BlockedCell blocked = FindBlocked(x);

            if (blocked == null)
            {
                // An open cell: just an outline
                Gizmos.matrix = toWorld;
                Gizmos.color = new Color(1f, 1f, 1f, 0.25f);
                Gizmos.DrawWireCube(local, blockSize);
                continue;
            }

            Color color = new Color(0.2f, 0.9f, 1f);
            if (blocked.locked) color = new Color(0.6f, 0.6f, 0.65f);
            else if (!blocked.regenerates) color = new Color(1f, 0.85f, 0.2f);

            if (mesh != null)
            {
                Gizmos.matrix = toWorld * Matrix4x4.TRS(local, Quaternion.identity, prefabScale) * meshOffset;

                Gizmos.color = new Color(color.r, color.g, color.b, 0.25f);
                Gizmos.DrawMesh(mesh);
                Gizmos.color = new Color(color.r, color.g, color.b, 0.9f);
                Gizmos.DrawWireMesh(mesh);
            }
            else
            {
                Gizmos.matrix = toWorld;
                Gizmos.color = new Color(color.r, color.g, color.b, 0.25f);
                Gizmos.DrawCube(local, blockSize * 0.9f);
                Gizmos.color = new Color(color.r, color.g, color.b, 0.9f);
                Gizmos.DrawWireCube(local, blockSize * 0.9f);
            }
        }

        // A line from each cell to the pool it fills
        if (waterwayCells != null)
        {
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 1f);

            foreach (WaterwayCell entry in waterwayCells)
            {
                if (entry == null || entry.pool == null) continue;

                Vector3 cellWorld = toWorld.MultiplyPoint3x4(CellToLocal(new Vector2Int(entry.cell, 0)));
                Gizmos.DrawLine(cellWorld, entry.pool.transform.position);
            }
        }

        // The water as it would run once everything has settled
        BuildCellPathIfNeeded();
        BuildWaterPath();

        float forward = 0f;
        float backward = 0f;

        if (!IsBlockedByDesign(sourceCell))
        {
            if (flow != FlowDirection.Backward)
                forward = GetPreviewReach(+1);

            if (flow != FlowDirection.Forward)
                backward = GetPreviewReach(-1);
        }

        float waterStart = sourceDistance - backward;
        float waterEnd = sourceDistance + forward;

        Gizmos.matrix = toWorld;

        for (int i = 0; i < waterPathPoints.Length - 1; i++)
        {
            float segmentStart = waterPathDistances[i];
            float segmentEnd = waterPathDistances[i + 1];

            float visibleStart = Mathf.Max(segmentStart, waterStart);
            float visibleEnd = Mathf.Min(segmentEnd, waterEnd);

            if (visibleEnd <= visibleStart) continue;

            Vector3 start = Vector3.Lerp(
                waterPathPoints[i],
                waterPathPoints[i + 1],
                (visibleStart - segmentStart) / (segmentEnd - segmentStart)
            );

            Vector3 end = Vector3.Lerp(
                waterPathPoints[i],
                waterPathPoints[i + 1],
                (visibleEnd - segmentStart) / (segmentEnd - segmentStart)
            );

            Vector3 difference = end - start;

            Vector3 center = (start + end) * 0.5f;

            Vector3 size = new Vector3(
                difference.magnitude,
                blockSize.y * waterThickness,
                blockSize.z * waterThickness
            );

            Quaternion rotation =
                Quaternion.FromToRotation(Vector3.right, difference.normalized);

            Gizmos.color = new Color(
                waterColor.r, waterColor.g, waterColor.b, 0.35f
            );

            Gizmos.matrix = toWorld * Matrix4x4.TRS(
                center, rotation, Vector3.one
            );

            Gizmos.DrawCube(Vector3.zero, size);

            Gizmos.color = new Color(
                waterColor.r, waterColor.g, waterColor.b, 0.9f
            );

            Gizmos.DrawWireCube(Vector3.zero, size);
        }

        // Restore the matrix for the source marker.
        Gizmos.matrix = toWorld;

        Vector3 source = CellToLocal(new Vector2Int(sourceCell, 0));

        Gizmos.color = new Color(0.3f, 0.7f, 1f, 1f);
        Gizmos.DrawWireSphere(source, cellSize.y * 0.3f);

        Gizmos.matrix = Matrix4x4.identity;
        UnityEditor.Handles.Label(toWorld.MultiplyPoint3x4(source + Vector3.up * cellSize.y * 0.6f), "source");
    }
#endif
}

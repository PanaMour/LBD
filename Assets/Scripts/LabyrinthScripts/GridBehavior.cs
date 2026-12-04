using Mirror;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class GridBehavior : MonoBehaviour
{
    public bool findDistance = false;
    public int rows = 16;
    public int columns = 11;
    public int scale = 1;
    public GameObject gridPrefab;
    public Vector3 leftBottomLocation = new Vector3(0, 0, 0);
    public GameObject[,] gridArray;
    public int startX = 0;
    public int startY = 0;
    public int endX = 2;
    public int endY = 2;
    public List<GameObject> path = new List<GameObject>();
    public GameObject objectToMove;
    public int spaces;
    public GameObject cardWaitingToSpawn;

    // Generated in Start, not Awake: Mirror's editor-only OnPostProcessScene runs
    // after Awake when entering play mode, and would flag these runtime-created
    // tiles as scene objects with no valid sceneId.
    void Start()
    {
        gridArray = new GameObject[columns, rows];
        if (gridPrefab) GenerateGrid();
        else Debug.LogError("Missing gridPrefab!");

        gridReady = true;

        // Every game gets its own random interior. The server rolls it here;
        // a joining client built its grid from the scene's authored reference
        // layout and asks the server for the real one once its local player
        // spawns (PlayerManager.CmdRequestMazeLayout), which may land before
        // or after this Start -- hence pendingLayout.
        if (Mirror.NetworkServer.active)
        {
            ApplyMazeLayout(RegenerateServerLayout());
        }
        else if (pendingLayout != null)
        {
            int[] layout = pendingLayout;
            pendingLayout = null;
            ApplyMazeLayout(layout);
        }
    }

    void Update()
    {
        if (findDistance && objectToMove != null)
        {
            SetDistance();
            SetPath();

            objectToMove.transform.SetParent(gridArray[endX, endY].transform);

            objectToMove.transform.localPosition = new Vector3(0, 0.5f, 0);

            startX = objectToMove.transform.parent.GetComponent<GridStat>().x;
            startY = objectToMove.transform.parent.GetComponent<GridStat>().y;
            findDistance = false;
            objectToMove = null;
        }
    }

    void GenerateGrid()
    {
        Transform refContainer = transform.Find("GridContainer");
        if (refContainer == null)
        {
            foreach (Transform child in transform)
            {
                if (child.name.Contains("GridContainer"))
                {
                    refContainer = child;
                    break;
                }
            }
        }

        if (refContainer != null) refContainer.gameObject.SetActive(false);

        if (gridPrefab == null)
        {
            Debug.LogError("Missing gridPrefab!");
            return;
        }

        gridArray = new GameObject[columns, rows];
        float spacing = 1f;

        bool isClient = Mirror.NetworkClient.active && !Mirror.NetworkServer.active;

        for (int i = 0; i < columns; i++)
        {
            for (int j = 0; j < rows; j++)
            {
                Vector3 pos;
                Quaternion rot;

                if (isClient)
                {
                    float physX = (columns - 1 - i) * spacing;
                    float physZ = (rows - 1 - j) * spacing;

                    pos = new Vector3(leftBottomLocation.x + physX, 0, leftBottomLocation.z + physZ);
                    rot = Quaternion.Euler(0, 180, 0);
                }
                else
                {
                    pos = new Vector3(leftBottomLocation.x + (i * spacing), 0, leftBottomLocation.z + (j * spacing));
                    rot = Quaternion.identity;
                }

                GameObject obj = Instantiate(gridPrefab, pos, rot);
                obj.transform.SetParent(this.transform);

                obj.name = "GridObject(" + i + "," + j + ")";

                GridStat stat = obj.GetComponent<GridStat>();
                if (stat != null)
                {
                    stat.x = i;
                    stat.y = j;
                }
                if (refContainer != null)
                {
                    Transform refTile = refContainer.transform.Find(obj.name);
                    if (refTile != null)
                    {
                        Texture texToCopy = null;
                        if (refTile.GetComponentInChildren<Renderer>() != null)
                            texToCopy = refTile.GetComponentInChildren<Renderer>().material.mainTexture;
                        else if (refTile.GetComponent<UnityEngine.UI.Image>() != null)
                            texToCopy = refTile.GetComponent<UnityEngine.UI.Image>().sprite.texture;

                        if (texToCopy != null)
                        {
                            Transform realQuad = obj.transform.Find("Quad");
                            if (realQuad != null)
                                realQuad.GetComponent<Renderer>().material.mainTexture = texToCopy;

                            string texName = texToCopy.name;
                            string idStr = texName.Replace("labyrinthblock", "");
                            int bID = 0;
                            if (!string.IsNullOrEmpty(idStr)) int.TryParse(idStr, out bID);

                            if (stat != null) stat.blockID = bID;
                        }
                    }
                }

                gridArray[i, j] = obj;
            }
        }
        if (refContainer != null)
        {
            Destroy(refContainer.gameObject);
        }
    }
    void SetDistance()
    {
        InitialSetUp();
        if (MonsterHasProperty(objectToMove, Property.Hydrowalk) && AnyFlood())
        {
            SetDistanceHydrowalk();
            return;
        }
        int x = startX;
        int y = startY;
        int[] testArray = new int[rows * columns];
        for (int step = 1; step < rows *columns; step++)
        {
            foreach (GameObject obj in gridArray)
            {
                if (obj&&obj.GetComponent<GridStat>().visited == step - 1)
                    TestFourDirections(obj.GetComponent<GridStat>().x, obj.GetComponent<GridStat>().y, step);
            }
        }
    }
    void SetPath()
    {
        int step;
        int x = endX;
        int y = endY;
        List<GameObject> tempList = new List<GameObject>();
        path.Clear();
        if(gridArray[endX,endY]&&gridArray[endX,endY].GetComponent<GridStat>().visited > 0)
        {
            path.Add(gridArray[x, y]);
            step = gridArray[x, y].GetComponent<GridStat>().visited - 1;
            Debug.Log("STEP IS " + step + 1);
            Debug.Log("SPACE IS " + spaces);
            if (step > spaces - 1)
            {
                print("Can't reach the desired location"+spaces+step);
                return;
            }

        }
        else
        {
            print("Can't reach the desired location");
            return;
        }
        for(int i = step; step > -1; step--)
        {
            if (TestDirection(x, y, step, 1))
                tempList.Add(gridArray[x, y + 1]);
            if (TestDirection(x, y, step, 2))
                tempList.Add(gridArray[x+1, y]);
            if (TestDirection(x, y, step, 3))
                tempList.Add(gridArray[x, y - 1]);
            if (TestDirection(x, y, step, 4))
                tempList.Add(gridArray[x-1, y]);
            GameObject tempObj = FindClosest(gridArray[endX, endY].transform, tempList);
            path.Add(tempObj);
            //tempObj.transform.GetComponent<Image>().sprite = Resources.Load<Sprite>("steppedblock");
            x = tempObj.GetComponent<GridStat>().x;
            y = tempObj.GetComponent<GridStat>().y;
            tempList.Clear();
        }
    }
    void InitialSetUp()
    {
        foreach(GameObject obj in gridArray)
        {
            obj.GetComponent<GridStat>().visited = -1;
        }
        gridArray[startX, startY].GetComponent<GridStat>().visited = 0;
    }

    // Which "labyrinthblockN" floor-texture IDs paint a wall on which side of
    // the tile. This is the single source of truth for the maze's actual
    // walkable structure -- there is no separate wall geometry, the picture
    // on the floor IS the collision data (see BlocksDirection below and
    // GenerateInteriorMazeLayout, which both key off these same sets so they
    // can never disagree with each other).
    static readonly HashSet<int> TopWallIds = new HashSet<int> { 1, 6, 8, 10, 11, 12, 14, 19, 20, 28, 29, 37 };
    static readonly HashSet<int> BottomWallIds = new HashSet<int> { 3, 5, 9, 10, 11, 12, 13, 23, 24, 27, 30, 40 };
    static readonly HashSet<int> LeftWallIds = new HashSet<int> { 2, 7, 8, 9, 12, 13, 14, 21, 22, 29, 30, 38 };
    static readonly HashSet<int> RightWallIds = new HashSet<int> { 4, 5, 6, 7, 11, 13, 14, 25, 26, 27, 28, 39 };

    // Every "labyrinthblockN" id that exists as a Resources texture (0..45)
    // but isn't in any of the four sets above is a plain open floor tile --
    // several exist purely for visual variety among otherwise-identical
    // open cells.
    const int MaxBlockId = 45;

    int GetBlockId(int x, int y)
    {
        if (gridArray[x, y] == null) return -1;

        Transform quad = gridArray[x, y].transform.Find("Quad");
        if (quad == null) return -1;

        Texture tex = quad.GetComponent<Renderer>().material.mainTexture;
        if (tex == null) return -1;

        string idStr = tex.name.Replace("labyrinthblock", "");
        int id = -1;
        if (string.IsNullOrEmpty(idStr)) id = 0;
        else int.TryParse(idStr, out id);
        return id;
    }

    bool IsWallOnSide(int id, string side)
    {
        switch (side)
        {
            case "Top": return TopWallIds.Contains(id);
            case "Bottom": return BottomWallIds.Contains(id);
            case "Left": return LeftWallIds.Contains(id);
            case "Right": return RightWallIds.Contains(id);
        }
        return false;
    }

    bool BlocksDirection(int x, int y, string side)
    {
        if (gridArray[x, y] == null) return true;
        int id = GetBlockId(x, y);
        if (id < 0) return false;
        return IsWallOnSide(id, side);
    }

    // Which corners of each "labyrinthblockN" texture are painted black, in
    // the order top-left, top-right, bottom-left, bottom-right (decoded from
    // the PNGs). A corner is black either because one of the tile's own walls
    // runs through it, or as a "dot" continuing a neighbouring tile's wall
    // that ends at that corner -- the dots are what make walls look joined up.
    static readonly string[] BlockCorners =
    {
        "0000", "1100", "1010", "0011", "0101", "0111", "1101", "1111", "1110", "1011", // 0-9
        "1111", "1111", "1111", "1111", "1111", "1000", "0100", "0001", "0010", "1110", // 10-19
        "1101", "1110", "1011", "1011", "0111", "1101", "0111", "1111", "1111", "1111", // 20-29
        "1111", "1100", "1010", "1001", "0110", "0101", "0011", "1111", "1111", "1111", // 30-39
        "1111", "1110", "1101", "1011", "0111", "1111",                                 // 40-45
    };

    static Dictionary<(bool, bool, bool, bool, string), int> signatureToId;

    static Dictionary<(bool, bool, bool, bool, string), int> SignatureToId
    {
        get
        {
            if (signatureToId == null)
            {
                signatureToId = new Dictionary<(bool, bool, bool, bool, string), int>();
                for (int id = 0; id <= MaxBlockId; id++)
                {
                    signatureToId[(TopWallIds.Contains(id), BottomWallIds.Contains(id), LeftWallIds.Contains(id), RightWallIds.Contains(id), BlockCorners[id])] = id;
                }
            }
            return signatureToId;
        }
    }

    // Walls plus which corners must be black. Returns -1 if no texture
    // matches -- the only gap is a tile walled on all four sides, which the
    // generator never produces (every cell gets at least one opening).
    int PickBlockIdForSignature(bool wallTop, bool wallBottom, bool wallLeft, bool wallRight, bool cTL, bool cTR, bool cBL, bool cBR)
    {
        string corners = (cTL ? "1" : "0") + (cTR ? "1" : "0") + (cBL ? "1" : "0") + (cBR ? "1" : "0");
        return SignatureToId.TryGetValue((wallTop, wallBottom, wallLeft, wallRight, corners), out int id) ? id : -1;
    }

    void SetOpenSide(bool[,] top, bool[,] bottom, bool[,] left, bool[,] right, int x, int y, string side, bool value)
    {
        switch (side)
        {
            case "Top": top[x, y] = value; break;
            case "Bottom": bottom[x, y] = value; break;
            case "Left": left[x, y] = value; break;
            case "Right": right[x, y] = value; break;
        }
    }

    // The server's authoritative copy of the current interior layout (see
    // GenerateInteriorMazeLayout for the format). Tiles are plain local
    // Instantiate()s on every machine rather than network-spawned objects, so
    // nothing replicates them automatically -- the server decides a layout
    // and PlayerManager ships it to clients (RpcApplyMazeLayout for everyone
    // on Labyrinth Morph, TargetApplyMazeLayout for a client that joins
    // after the host already rolled the starting maze).
    int[] serverLayout;
    int[] pendingLayout;
    bool gridReady;

    public int[] CurrentServerLayout => serverLayout;

    public int[] RegenerateServerLayout()
    {
        serverLayout = GenerateInteriorMazeLayout();
        return serverLayout;
    }

    // Applies a layout from GenerateInteriorMazeLayout to this machine's own
    // tiles: swaps each tile's floor texture (which is what BlocksDirection
    // reads) and its blockID (which Intercept's wall check reads). Monsters
    // are parented to the tile GameObjects themselves, which are never
    // replaced, so they stay exactly where they are.
    public void ApplyMazeLayout(int[] layout)
    {
        if (layout == null || layout.Length != columns * rows) return;

        if (!gridReady)
        {
            pendingLayout = layout;
            return;
        }

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                int id = layout[x * rows + y];
                if (id < 0 || gridArray[x, y] == null) continue;

                Texture2D tex = Resources.Load<Texture2D>(id == 0 ? "labyrinthblock" : "labyrinthblock" + id);
                if (tex == null)
                {
                    Debug.LogError($"ApplyMazeLayout: missing Resources texture for block id {id}");
                    continue;
                }

                Transform quad = gridArray[x, y].transform.Find("Quad");
                if (quad != null) quad.GetComponent<Renderer>().material.mainTexture = tex;

                GridStat stat = gridArray[x, y].GetComponent<GridStat>();
                if (stat != null) stat.blockID = id;
            }
        }
    }

    // ---- Flooding ----
    // Water spreads from a Card Base along open paths (never through walls)
    // up to `reach` steps, so squares behind walls or too far away stay dry.
    // The server computes the flooded squares once and sends them to every
    // machine; floodTurnsLeft is only counted down on the server.
    const float FloodStepDelay = 0.12f;
    WaterTile[,] water;
    public int floodTurnsLeft;
    static Material waterMaterial;

    public bool IsFlooded(int x, int y) => water != null && water[x, y] != null;

    public int[] BaseRowCells(int baseY)
    {
        int[] seeds = new int[columns];
        for (int x = 0; x < columns; x++) seeds[x] = x * rows + baseY;
        return seeds;
    }

    // seeds are cells as x * rows + y: a whole Card Base row for flood
    // cards, or the single square a Flood monster was summoned on.
    public void ComputeFlood(int[] seeds, int reach, out int[] cells, out int[] steps)
    {
        int[,] dist = new int[columns, rows];
        for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
                dist[x, y] = -1;

        var queue = new Queue<(int x, int y)>();
        foreach (int seed in seeds)
        {
            int sx = seed / rows, sy = seed % rows;
            if (dist[sx, sy] == 0) continue;
            dist[sx, sy] = 0;
            queue.Enqueue((sx, sy));
        }

        int[] dx = { 0, 0, -1, 1 };
        int[] dy = { 1, -1, 0, 0 };
        string[] side = { "Top", "Bottom", "Left", "Right" };
        string[] back = { "Bottom", "Top", "Right", "Left" };

        var cellList = new List<int>();
        var stepList = new List<int>();
        while (queue.Count > 0)
        {
            (int cx, int cy) = queue.Dequeue();
            cellList.Add(cx * rows + cy);
            stepList.Add(dist[cx, cy]);
            if (dist[cx, cy] >= reach) continue;

            for (int i = 0; i < 4; i++)
            {
                int nx = cx + dx[i], ny = cy + dy[i];
                if (nx < 0 || ny < 0 || nx >= columns || ny >= rows || dist[nx, ny] >= 0) continue;
                if (BlocksDirection(cx, cy, side[i]) || BlocksDirection(nx, ny, back[i])) continue;
                dist[nx, ny] = dist[cx, cy] + 1;
                queue.Enqueue((nx, ny));
            }
        }

        cells = cellList.ToArray();
        steps = stepList.ToArray();
    }

    public void ApplyFlood(int[] cells, int[] steps)
    {
        if (gridArray == null || cells == null || steps == null || cells.Length != steps.Length) return;
        if (water == null) water = new WaterTile[columns, rows];

        for (int i = 0; i < cells.Length; i++)
        {
            int x = cells[i] / rows, y = cells[i] % rows;
            if (x < 0 || x >= columns || y < 0 || y >= rows || water[x, y] != null || gridArray[x, y] == null) continue;
            water[x, y] = CreateWater(gridArray[x, y], steps[i] * FloodStepDelay);
        }
    }

    public void ClearFlood()
    {
        if (water == null) return;
        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                if (water[x, y] != null) water[x, y].Drain();
                water[x, y] = null;
            }
        }
    }

    bool AnyFlood()
    {
        if (water == null) return false;
        foreach (WaterTile w in water) if (w != null) return true;
        return false;
    }

    static bool MonsterHasProperty(GameObject monster, Property property)
    {
        if (monster == null) return false;
        LabyrinthObject lo = monster.GetComponent<LabyrinthObject>();
        if (lo == null || lo.card == null) return false;
        ThisCard c = lo.card.GetComponent<ThisCard>();
        return c != null && c.cardProperty == property;
    }

    public static bool MonsterHasWallwalk(GameObject monster)
    {
        if (monster == null) return false;
        LabyrinthObject lo = monster.GetComponent<LabyrinthObject>();
        if (lo == null || lo.card == null) return false;
        ThisCard c = lo.card.GetComponent<ThisCard>();
        return c != null && (c.cardProperty == Property.Wallwalk || c.grantedWallwalk);
    }

    static readonly int[] StepDX = { 0, 0, -1, 1 };
    static readonly int[] StepDY = { 1, -1, 0, 0 };
    static readonly string[] StepSide = { "Top", "Bottom", "Left", "Right" };
    static readonly string[] StepBack = { "Bottom", "Top", "Right", "Left" };

    bool PathOpen(int x, int y, int dir, bool wallwalk)
    {
        int nx = x + StepDX[dir], ny = y + StepDY[dir];
        if (nx < 0 || ny < 0 || nx >= columns || ny >= rows || gridArray[nx, ny] == null) return false;
        if (wallwalk) return true;
        return !BlocksDirection(x, y, StepSide[dir]) && !BlocksDirection(nx, ny, StepBack[dir]);
    }

    // Hydrowalk: entering a flooded square costs no movement, so the monster
    // can ride any connected water in one move. A square still shows as at
    // least 1 step away, since 0 is reserved for the monster's own square.
    void SetDistanceHydrowalk()
    {
        bool wallwalk = MonsterHasWallwalk(objectToMove);
        int[,] cost = new int[columns, rows];
        for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
                cost[x, y] = int.MaxValue;

        var deque = new LinkedList<(int x, int y)>();
        cost[startX, startY] = 0;
        deque.AddFirst((startX, startY));

        while (deque.Count > 0)
        {
            (int cx, int cy) = deque.First.Value;
            deque.RemoveFirst();

            for (int d = 0; d < 4; d++)
            {
                if (!PathOpen(cx, cy, d, wallwalk)) continue;
                int nx = cx + StepDX[d], ny = cy + StepDY[d];
                if (IsOccupied(nx, ny)) continue;

                int step = IsFlooded(nx, ny) ? 0 : 1;
                if (cost[cx, cy] + step >= cost[nx, ny]) continue;
                cost[nx, ny] = cost[cx, cy] + step;
                if (step == 0) deque.AddFirst((nx, ny));
                else deque.AddLast((nx, ny));
            }
        }

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                if (gridArray[x, y] == null || (x == startX && y == startY) || cost[x, y] == int.MaxValue) continue;
                gridArray[x, y].GetComponent<GridStat>().visited = Mathf.Max(1, cost[x, y]);
            }
        }
    }

    // The body of water a square belongs to: flooded squares linked by open
    // paths (the same way the water spread).
    List<GameObject> ConnectedWater(int sx, int sy)
    {
        var result = new List<GameObject>();
        if (!IsFlooded(sx, sy)) return result;

        bool[,] seen = new bool[columns, rows];
        var queue = new Queue<(int x, int y)>();
        seen[sx, sy] = true;
        queue.Enqueue((sx, sy));
        while (queue.Count > 0)
        {
            (int cx, int cy) = queue.Dequeue();
            result.Add(gridArray[cx, cy]);
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + StepDX[d], ny = cy + StepDY[d];
                if (!PathOpen(cx, cy, d, false) || seen[nx, ny] || !IsFlooded(nx, ny)) continue;
                seen[nx, ny] = true;
                queue.Enqueue((nx, ny));
            }
        }
        return result;
    }

    // Voltstream: while standing in water, it can strike any enemy monster
    // standing in the same connected body of water, however far away.
    List<GameObject> VoltstreamTargetTiles(LabyrinthObject attacker)
    {
        var targets = new List<GameObject>();
        if (attacker == null || !MonsterHasProperty(attacker.gameObject, Property.Voltstream)) return targets;

        GridStat here = attacker.GetComponentInParent<GridStat>();
        if (here == null) return targets;

        foreach (GameObject tile in ConnectedWater(here.x, here.y))
        {
            LabyrinthObject other = tile.GetComponentInChildren<LabyrinthObject>();
            if (other != null && other.hasAuthority != attacker.hasAuthority) targets.Add(tile);
        }
        return targets;
    }

    WaterTile CreateWater(GameObject tile, float delay)
    {
        Transform floor = tile.transform.Find("Quad");
        GameObject w = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(w.GetComponent<Collider>()); // must not swallow tile clicks
        w.name = "Water";
        w.transform.SetParent(floor != null ? floor : tile.transform, false);
        w.transform.localPosition = new Vector3(0f, 0f, -0.01f);
        w.transform.localRotation = Quaternion.identity;

        WaterTile wt = w.AddComponent<WaterTile>();
        wt.Begin(GetWaterMaterial(), delay);
        return wt;
    }

    static Material GetWaterMaterial()
    {
        if (waterMaterial != null) return waterMaterial;

        Material baseMat = Resources.Load<Material>("WaterFlood");
        waterMaterial = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Sprites/Default"));
        waterMaterial.mainTexture = BuildWaterTexture();
        return waterMaterial;
    }

    // Tileable ripple pattern (whole sine periods per tile), so neighbouring
    // flooded squares read as one continuous body of water.
    static Texture2D BuildWaterTexture()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;

        float tau = Mathf.PI * 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                float w = Mathf.Sin(tau * (2 * u + v)) + Mathf.Sin(tau * (u - 3 * v)) * 0.7f + Mathf.Sin(tau * (3 * u + 2 * v)) * 0.4f;
                float crest = Mathf.Clamp01((w - 0.9f) / 1.2f);
                float shade = 0.72f + 0.28f * crest;
                tex.SetPixel(x, y, new Color(shade, shade, 1f, 0.85f + 0.15f * crest));
            }
        }
        tex.Apply();
        return tex;
    }

    // Builds a fresh random maze for the interior (rows 1-14; the two Card
    // Base rows, 0 and 15, keep their authored layout so summoning/tribute
    // zones are never accidentally walled off). Returns a flat array indexed
    // [x * rows + y] holding the block id to paint on each tile, with -1 for
    // tiles to leave unchanged. Pure: it doesn't touch any tile itself --
    // only the server should call it, then ApplyMazeLayout on every machine.
    public int[] GenerateInteriorMazeLayout()
    {
        int minY = 1, maxY = rows - 2; // interior rows; 0 and rows-1 are Card Base, untouched
        int midY = rows / 2 - 1;       // last row of the bottom player's half
        bool[,] visited = new bool[columns, rows];
        bool[,] openTop = new bool[columns, rows];
        bool[,] openBottom = new bool[columns, rows];
        bool[,] openLeft = new bool[columns, rows];
        bool[,] openRight = new bool[columns, rows];

        // Fairness: the board is 180-degree rotationally symmetric, so each
        // player faces exactly the same maze from their own Card Base (the
        // authored base rows are already symmetric this way). Every opening
        // is applied together with its rotated twin.
        System.Action<int, int, string> openEdge = (x, y, side) =>
        {
            int nx = x, ny = y;
            string back;
            switch (side)
            {
                case "Top": ny = y + 1; back = "Bottom"; break;
                case "Bottom": ny = y - 1; back = "Top"; break;
                case "Left": nx = x - 1; back = "Right"; break;
                default: nx = x + 1; back = "Left"; break;
            }
            SetOpenSide(openTop, openBottom, openLeft, openRight, x, y, side, true);
            SetOpenSide(openTop, openBottom, openLeft, openRight, nx, ny, back, true);
            SetOpenSide(openTop, openBottom, openLeft, openRight, columns - 1 - x, rows - 1 - y, back, true);
            SetOpenSide(openTop, openBottom, openLeft, openRight, columns - 1 - nx, rows - 1 - ny, side, true);
        };

        // Randomized recursive backtracker over the bottom half only -- a
        // spanning tree, so every cell of that half is reachable. openEdge
        // copies each carve into the top half, making it a spanning tree too.
        var stack = new List<(int x, int y)>();
        int startX = UnityEngine.Random.Range(0, columns);
        int startY = UnityEngine.Random.Range(minY, midY + 1);
        visited[startX, startY] = true;
        stack.Add((startX, startY));

        while (stack.Count > 0)
        {
            (int cx, int cy) = stack[stack.Count - 1];

            var candidates = new List<(int nx, int ny, string side)>();
            if (cy + 1 <= midY && !visited[cx, cy + 1]) candidates.Add((cx, cy + 1, "Top"));
            if (cy - 1 >= minY && !visited[cx, cy - 1]) candidates.Add((cx, cy - 1, "Bottom"));
            if (cx - 1 >= 0 && !visited[cx - 1, cy]) candidates.Add((cx - 1, cy, "Left"));
            if (cx + 1 < columns && !visited[cx + 1, cy]) candidates.Add((cx + 1, cy, "Right"));

            if (candidates.Count == 0)
            {
                stack.RemoveAt(stack.Count - 1);
                continue;
            }

            (int nx, int ny, string side) = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            openEdge(cx, cy, side);
            visited[nx, ny] = true;
            stack.Add((nx, ny));
        }

        // Join the two halves across the middle (the twin crossing is added
        // automatically, so there are one or two symmetric passages).
        openEdge(UnityEngine.Random.Range(0, columns), midY, "Top");

        // Loosen the perfect maze: a per-game share of the remaining walls is
        // knocked out (creating loops), plus a few small open rooms, so boards
        // range from twisty to fairly open. Only the bottom half's edges are
        // rolled; their twins cover the top half.
        float openness = UnityEngine.Random.Range(0.12f, 0.32f);
        for (int x = 0; x < columns; x++)
        {
            for (int y = minY; y <= midY; y++)
            {
                if (!openTop[x, y] && UnityEngine.Random.value < openness) openEdge(x, y, "Top");
                if (x + 1 < columns && !openRight[x, y] && UnityEngine.Random.value < openness) openEdge(x, y, "Right");
            }
        }

        int rooms = UnityEngine.Random.Range(1, 3);
        for (int r = 0; r < rooms; r++)
        {
            int w = UnityEngine.Random.Range(2, 4);
            int h = UnityEngine.Random.Range(2, 4);
            int rx = UnityEngine.Random.Range(0, columns - w + 1);
            int ry = UnityEngine.Random.Range(minY + 1, maxY - h + 1);
            for (int x = rx; x < rx + w; x++)
            {
                for (int y = ry; y < ry + h; y++)
                {
                    if (x + 1 < rx + w) openEdge(x, y, "Right");
                    if (y + 1 < ry + h) openEdge(x, y, "Top");
                }
            }
        }

        // The rows touching each Card Base mirror its openings exactly, so
        // every wall along the base edge is drawn on both sides (as in the
        // authored board) and every base entrance leads into the maze.
        for (int x = 0; x < columns; x++)
        {
            openBottom[x, minY] = !IsWallOnSide(GetBlockId(x, 0), "Top");
            openTop[x, maxY] = !IsWallOnSide(GetBlockId(x, rows - 1), "Bottom");
        }

        // Card Base rows keep their walls; read them from the current tiles so
        // the corner-dot pass below sees the whole board.
        foreach (int baseY in new[] { 0, rows - 1 })
        {
            for (int x = 0; x < columns; x++)
            {
                int id = GetBlockId(x, baseY);
                openTop[x, baseY] = !IsWallOnSide(id, "Top");
                openBottom[x, baseY] = !IsWallOnSide(id, "Bottom");
                openLeft[x, baseY] = !IsWallOnSide(id, "Left");
                openRight[x, baseY] = !IsWallOnSide(id, "Right");
            }
        }

        // A wall segment exists if either tile sharing it draws it.
        System.Func<int, int, string, bool> wallAt = (x, y, side) =>
        {
            if (x < 0 || y < 0 || x >= columns || y >= rows) return false;
            switch (side)
            {
                case "Top": return !openTop[x, y] || (y + 1 < rows && !openBottom[x, y + 1]);
                case "Bottom": return !openBottom[x, y] || (y - 1 >= 0 && !openTop[x, y - 1]);
                case "Left": return !openLeft[x, y] || (x - 1 >= 0 && !openRight[x - 1, y]);
                case "Right": return !openRight[x, y] || (x + 1 < columns && !openLeft[x + 1, y]);
            }
            return false;
        };

        int[] layout = new int[columns * rows];
        for (int i = 0; i < layout.Length; i++) layout[i] = -1;

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                bool wallTop = !openTop[x, y];
                bool wallBottom = !openBottom[x, y];
                bool wallLeft = !openLeft[x, y];
                bool wallRight = !openRight[x, y];

                // A corner is black if this tile's own wall covers it, or if
                // any neighbouring wall ends at that grid point.
                bool sTop = wallAt(x, y, "Top"), sBottom = wallAt(x, y, "Bottom");
                bool sLeft = wallAt(x, y, "Left"), sRight = wallAt(x, y, "Right");
                bool cTL = sTop || sLeft || wallAt(x - 1, y, "Top") || wallAt(x, y + 1, "Left");
                bool cTR = sTop || sRight || wallAt(x + 1, y, "Top") || wallAt(x, y + 1, "Right");
                bool cBL = sBottom || sLeft || wallAt(x - 1, y, "Bottom") || wallAt(x, y - 1, "Left");
                bool cBR = sBottom || sRight || wallAt(x + 1, y, "Bottom") || wallAt(x, y - 1, "Right");

                int id = PickBlockIdForSignature(wallTop, wallBottom, wallLeft, wallRight, cTL, cTR, cBL, cBR);
                if (id < 0)
                {
                    if (y >= minY && y <= maxY)
                        Debug.LogError($"GenerateInteriorMazeLayout: no texture for T{wallTop} B{wallBottom} L{wallLeft} R{wallRight} at ({x},{y}) -- leaving that tile unchanged.");
                    continue;
                }

                layout[x * rows + y] = id;
            }
        }

        return layout;
    }
    public void ShowSummonZone(GameObject card)
    {
        cardWaitingToSpawn = card;
        HighlightRange(false);

        int row = Mirror.NetworkServer.active ? 0 : 15;

        for (int col = 2; col <= 8; col++)
        {
            if (IsFreeSummonTile(col, row))
            {
                gridArray[col, row].GetComponent<LabyrinthTile>().GlowBlock();
            }
        }
    }

    // Turn change: drop any monster selection and clear every move, attack
    // and summon highlight still showing from the turn that just ended.
    // ---- helpers for the CPU player (server side) ----

    // Squares this monster could walk to this turn, with how many steps each
    // takes: through open passages (any wall with Wallwalk), never through an
    // occupied square, never into the opponent's Card Base.
    // rangeOverride: walk this many squares instead of the monster's own range
    // (Rattlesnake moves any monster up to 3).
    public Dictionary<GridStat, int> ReachableSquares(LabyrinthObject monster, int rangeOverride = -1)
    {
        var result = new Dictionary<GridStat, int>();
        GridStat start = monster != null ? monster.GetComponentInParent<GridStat>() : null;
        if (start == null || gridArray == null) return result;

        bool wallwalk = MonsterHasWallwalk(monster.gameObject);
        int range = rangeOverride >= 0 ? rangeOverride : monster.moveRange;
        var steps = new int[columns, rows];
        for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
                steps[x, y] = -1;

        var queue = new Queue<(int x, int y)>();
        steps[start.x, start.y] = 0;
        queue.Enqueue((start.x, start.y));
        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            if (steps[x, y] >= range) continue;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + StepDX[d], ny = y + StepDY[d];
                if (!PathOpen(x, y, d, wallwalk)) continue; // also rejects off-board squares
                if (steps[nx, ny] >= 0) continue;
                GameObject tile = gridArray[nx, ny];
                if (tile.GetComponentInChildren<LabyrinthObject>() != null) continue;
                if (IsEnemyBaseSquare(monster, nx, ny)) continue;
                steps[nx, ny] = steps[x, y] + 1;
                result[tile.GetComponent<GridStat>()] = steps[nx, ny];
                queue.Enqueue((nx, ny));
            }
        }
        return result;
    }

    // Is the way between two neighbouring squares open for this monster?
    public bool OpenBetween(LabyrinthObject monster, int x, int y, int nx, int ny)
    {
        int d = AdjacentDirection(x, y, nx, ny);
        return d >= 0 && PathOpen(x, y, d, MonsterHasWallwalk(monster.gameObject));
    }

    public GridStat SquareAt(int x, int y)
    {
        if (gridArray == null || x < 0 || y < 0 || x >= columns || y >= rows || gridArray[x, y] == null) return null;
        return gridArray[x, y].GetComponent<GridStat>();
    }

    public void ClearSelection()
    {
        objectToMove = null;
        cardWaitingToSpawn = null;
        foreach (GameObject tile in gridArray)
        {
            if (tile == null) continue;
            LabyrinthTile lt = tile.GetComponent<LabyrinthTile>();
            if (lt != null && (lt.isHighlighted || lt.isAttackTarget)) lt.StopGlowBlock();
        }
        ResetTileColors();
    }

    // A refused summon: stop waiting for a summon square.
    public void CancelSummonZone()
    {
        cardWaitingToSpawn = null;
        HighlightRange(false);
    }

    bool IsFreeSummonTile(int x, int y)
    {
        return gridArray[x, y] != null && gridArray[x, y].GetComponentInChildren<LabyrinthObject>() == null;
    }

    public bool HasFreeSummonTile()
    {
        int row = Mirror.NetworkServer.active ? 0 : 15;
        for (int col = 2; col <= 8; col++)
            if (IsFreeSummonTile(col, row)) return true;
        return false;
    }

    public void OnTileClicked(int x, int y)
    {
        if (cardWaitingToSpawn != null)
        {
            int validRow = Mirror.NetworkServer.active ? 0 : 15;
            if (y == validRow && x >= 2 && x <= 8 && IsFreeSummonTile(x, y))
            {
                int cardId = cardWaitingToSpawn.GetComponent<ThisCard>().thisId;
                NetworkIdentity ni = cardWaitingToSpawn.GetComponent<NetworkIdentity>();
                string tileName = gridArray[x, y].name;
                PlayerManager pm = Mirror.NetworkClient.connection.identity.GetComponent<PlayerManager>();
                pm.CmdSpawnMonster(cardId, tileName, ni);

                // Clear the summon-square highlight first: on-summon effects
                // (Rattlesnake, Shadow Imp) light up their own targets inside
                // CompleteSummonSequence, and clearing afterwards hid them.
                HighlightRange(false);
                cardWaitingToSpawn = null;
                pm.CompleteSummonSequence();
            }
            else
            {
                Debug.Log("Invalid Spawn Tile! Pick a green tile.");
            }
        }
        else if (objectToMove != null)
        {
            GridStat clickedStat = gridArray[x, y].GetComponent<GridStat>();

            if (clickedStat.visited > 0 && clickedStat.visited <= spaces)
            {
                FindDistanceTrue(x, y);
            }
            else if (clickedStat.visited == 999)
            {
                LabyrinthObject attacker = objectToMove.GetComponent<LabyrinthObject>();
                LabyrinthObject defender = gridArray[x, y].GetComponentInChildren<LabyrinthObject>();

                if (attacker != null && defender != null)
                {
                    attacker.CmdAttackMonster(defender.gameObject);

                    HighlightRange(false);
                    objectToMove = null;
                }
            }
            else if (clickedStat.visited == 888)
            {
                LabyrinthObject attacker = objectToMove.GetComponent<LabyrinthObject>();
                attacker.CmdDirectAttack();

                HighlightRange(false);
                objectToMove = null;
            }
        }
    }
    bool TestDirection(int x, int y, int step, int direction)
    {
        bool hasWallwalk = false;
        if (objectToMove != null)
        {
            LabyrinthObject labScript = objectToMove.GetComponent<LabyrinthObject>();
            if (labScript != null && labScript.card != null)
            {
                ThisCard cardData = labScript.card.GetComponent<ThisCard>();
                if (cardData != null && (cardData.cardProperty == Property.Wallwalk || cardData.grantedWallwalk))
                {
                    hasWallwalk = true;
                }
            }
        }

        switch (direction)
        {
            case 4: // Attempting to move LEFT (Check x-1)
                if (x - 1 > -1 && gridArray[x - 1, y] && gridArray[x - 1, y].GetComponent<GridStat>().visited == step)
                {
                    if (!hasWallwalk)
                    {
                        if (BlocksDirection(x, y, "Left") || BlocksDirection(x - 1, y, "Right")) return false;
                    }

                    if (IsOccupied(x - 1, y)) return false;
                    return true;
                }
                return false;

            case 3: // Attempting to move DOWN (Check y-1)
                if (y - 1 > -1 && gridArray[x, y - 1] && gridArray[x, y - 1].GetComponent<GridStat>().visited == step)
                {
                    if (!hasWallwalk)
                    {
                        if (BlocksDirection(x, y, "Bottom") || BlocksDirection(x, y - 1, "Top")) return false;
                    }

                    if (IsOccupied(x, y - 1)) return false;
                    return true;
                }
                return false;

            case 2: // Attempting to move RIGHT (Check x+1)
                if (x + 1 < columns && gridArray[x + 1, y] && gridArray[x + 1, y].GetComponent<GridStat>().visited == step)
                {
                    if (!hasWallwalk)
                    {
                        if (BlocksDirection(x, y, "Right") || BlocksDirection(x + 1, y, "Left")) return false;
                    }

                    if (IsOccupied(x + 1, y)) return false;
                    return true;
                }
                return false;

            case 1: // Attempting to move UP (Check y+1)
                if (y + 1 < rows && gridArray[x, y + 1] && gridArray[x, y + 1].GetComponent<GridStat>().visited == step)
                {
                    if (!hasWallwalk)
                    {
                        if (BlocksDirection(x, y, "Top") || BlocksDirection(x, y + 1, "Bottom")) return false;
                    }
                    if (IsOccupied(x, y + 1)) return false;
                    return true;
                }
                return false;
        }
        return false;
    }
    void TestFourDirections(int x,int y, int step)
    {
        if (TestDirection(x, y, -1, 1))
            SetVisited(x, y + 1, step);
        if (TestDirection(x, y, -1, 2))
            SetVisited(x + 1, y, step);
        if (TestDirection(x, y, -1, 3))
            SetVisited(x, y - 1, step);
        if (TestDirection(x, y, -1, 4))
            SetVisited(x - 1, y, step);
    }
     void SetVisited (int x, int y, int step)
    {
        if (gridArray[x, y])
            gridArray[x, y].GetComponent<GridStat>().visited = step;
    }
    GameObject FindClosest(Transform targetLocation, List<GameObject> list)
    {
        float currentDistance = scale * rows * columns;
        int indexNumber = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (Vector3.Distance(targetLocation.position, list[i].transform.position) < currentDistance)
            {
                currentDistance = Vector3.Distance(targetLocation.position, list[i].transform.position);
                indexNumber = i;
            }
        }
        return list[indexNumber];
    }


    /*  Up,Down,Right,Left: 0, 15, 16, 17 ,18, 31, 32, 33, 34, 35, 36, 41, 42, 43, 44, 45, 46
     *  Up,Down,Right: 2, 21, 22, 38
     *  Up,Down,Left: 4, 25, 26, 39
     *  Up,Right,Left: 3, 23, 24, 40
     *  Down,Right,Left: 1, 19, 20, 37
     *  Up,Down: 7, 
     *  Up,Right: 9, 30
     *  Up,Left: 5, 27
     *  Down,Right: 8, 29
     *  Down,Left: 6, 28
     *  Right,Left: 10, 
     *  Up: 13, 
     *  Down: 14, 
     *  Right: 12, 
     *  Left: 11, 
     */

    public void FindDistanceTrue(int ENDX, int ENDY)
    {
        if (objectToMove == null) return;

        GameObject targetTile = gridArray[ENDX, ENDY];
        int dist = targetTile.GetComponent<GridStat>().visited;

        if (dist > 0 && dist <= spaces)
        {
            LabyrinthObject labScript = objectToMove.GetComponent<LabyrinthObject>();
            PlayerManager myPM = NetworkClient.connection.identity.GetComponent<PlayerManager>();

            if (labScript.hasAuthority)
            {
                labScript.CmdMoveToTile(targetTile.name);
            }
            else if (myPM != null && myPM.IsMyTurn)
            {
                myPM.CmdForceMoveMonster(objectToMove, targetTile.name);
            }

            if (labScript.card != null)
            {
                labScript.card.GetComponent<ThisCard>().hasMoved = true;
            }

            HighlightRange(false);
            objectToMove = null;
        }
    }

    public void HighlightRange(bool shouldShow)
    {
        SetDistance();

        foreach (GameObject obj in gridArray)
        {
            if (obj == null) continue;

            GridStat stat = obj.GetComponent<GridStat>();
            LabyrinthTile tile = obj.GetComponent<LabyrinthTile>();

            if (shouldShow)
            {
                if (stat.visited > 0 && stat.visited <= spaces)
                {
                    tile.GlowBlock();
                }
                else
                {
                    tile.StopGlowBlock();
                }
            }
            else
            {
                tile.StopGlowBlock();
            }
        }
    }

    public void ShowPossiblePaths(GameObject labyrinthObject, int forcedRange = -1)
    {
        HighlightRange(false);
        objectToMove = labyrinthObject;

        GridStat currentStat = objectToMove.transform.parent.GetComponent<GridStat>();
        startX = currentStat.x;
        startY = currentStat.y;

        LabyrinthObject labScript = labyrinthObject.GetComponent<LabyrinthObject>();

        if (forcedRange != -1)
        {
            spaces = forcedRange;
        }
        else
        {
            spaces = labScript.moveRange;
        }

        HighlightRange(true);
        CheckAttackableNeighbors(startX, startY);
    }

    // Pre-move attack options (shown together with movement): marks
    // attackable tiles with the visited codes OnTileClicked acts on.
    void CheckAttackableNeighbors(int x, int y)
    {
        if (objectToMove == null) return;
        LabyrinthObject attacker = objectToMove.GetComponent<LabyrinthObject>();
        if (attacker == null || !attacker.hasAuthority) return; // e.g. Rattlesnake moving an enemy

        foreach (LabyrinthObject target in FindObjectsOfType<LabyrinthObject>())
        {
            if (!CanAttackMonster(attacker, target)) continue;
            GridStat t = target.GetComponentInParent<GridStat>();
            gridArray[t.x, t.y].GetComponent<LabyrinthTile>().RedGlowBlock();
            gridArray[t.x, t.y].GetComponent<GridStat>().visited = 999;
        }
        foreach (GameObject tile in AttackableBaseTiles(attacker))
        {
            tile.GetComponent<LabyrinthTile>().RedGlowBlock();
            tile.GetComponent<GridStat>().visited = 888;
        }
    }

    // Squares a moving monster can't step onto: occupied squares, and the
    // opponent's Card Base.
    bool IsOccupied(int x, int y)
    {
        if (gridArray[x, y] == null) return true;
        if (objectToMove != null && IsEnemyBaseSquare(objectToMove.GetComponent<LabyrinthObject>(), x, y)) return true;
        LabyrinthObject monster = gridArray[x, y].GetComponentInChildren<LabyrinthObject>();

        if (monster != null)
        {
            if (monster.gameObject != objectToMove)
            {
                return true;
            }
        }
        return false;
    }

    // ---- Attack rules (shared by highlighting, clicks and the server) ----
    // A monster can attack an enemy on an adjacent square unless a wall is in
    // the way (Wallwalk ignores walls), or any enemy in its connected body of
    // water if it has Voltstream and stands in water.
    public bool CanAttackMonster(LabyrinthObject attacker, LabyrinthObject target)
    {
        if (attacker == null || target == null || attacker == target) return false;
        if (target.hasAuthority == attacker.hasAuthority) return false;

        GridStat a = attacker.GetComponentInParent<GridStat>();
        GridStat t = target.GetComponentInParent<GridStat>();
        if (a == null || t == null) return false;

        int dir = AdjacentDirection(a.x, a.y, t.x, t.y);
        if (dir >= 0 && PathOpen(a.x, a.y, dir, MonsterHasWallwalk(attacker.gameObject))) return true;

        // In front of the opponent's Card Base: any monster in that base.
        if (IsEnemyBaseSquare(attacker, t.x, t.y) && FrontBaseSquares(attacker).Count > 0) return true;

        return VoltstreamTargetTiles(attacker).Contains(gridArray[t.x, t.y]);
    }

    // The opponent's Card Base for this monster: row 15 (columns 2-8) for the
    // host's monsters, row 0 for the joining player's.
    public bool IsEnemyBaseSquare(LabyrinthObject monster, int x, int y)
    {
        if (monster == null || x < 2 || x > 8) return false;
        bool ownerIsHost = monster.hasAuthority == Mirror.NetworkServer.active;
        return y == (ownerIsHost ? rows - 1 : 0);
    }

    // Opponent Card Base squares directly next to the monster with no wall
    // in between (Wallwalk ignores walls): the monster is "in front of" the
    // base when this is not empty.
    List<GameObject> FrontBaseSquares(LabyrinthObject attacker)
    {
        var result = new List<GameObject>();
        GridStat a = attacker != null ? attacker.GetComponentInParent<GridStat>() : null;
        if (a == null) return result;
        bool wallwalk = MonsterHasWallwalk(attacker.gameObject);
        for (int d = 0; d < 4; d++)
        {
            int nx = a.x + StepDX[d], ny = a.y + StepDY[d];
            if (IsEnemyBaseSquare(attacker, nx, ny) && PathOpen(a.x, a.y, d, wallwalk)) result.Add(gridArray[nx, ny]);
        }
        return result;
    }

    bool EnemyBaseHasMonsters(LabyrinthObject attacker)
    {
        foreach (LabyrinthObject m in FindObjectsOfType<LabyrinthObject>())
        {
            if (m.hasAuthority == attacker.hasAuthority) continue;
            GridStat t = m.GetComponentInParent<GridStat>();
            if (t != null && IsEnemyBaseSquare(attacker, t.x, t.y)) return true;
        }
        return false;
    }

    // Base squares a direct attack can be made through: the ones the
    // attacker is in front of, and only while the opponent's Card Base has
    // no monsters in it (otherwise those monsters must be attacked first).
    public List<GameObject> AttackableBaseTiles(LabyrinthObject attacker)
    {
        var front = FrontBaseSquares(attacker);
        if (front.Count == 0 || EnemyBaseHasMonsters(attacker)) return new List<GameObject>();
        return front;
    }

    public bool CanDirectAttack(LabyrinthObject attacker) => AttackableBaseTiles(attacker).Count > 0;

    public bool IsAttackableBaseTile(LabyrinthObject attacker, int x, int y)
    {
        if (x < 0 || y < 0 || x >= columns || y >= rows) return false;
        return AttackableBaseTiles(attacker).Contains(gridArray[x, y]);
    }

    static int AdjacentDirection(int ax, int ay, int bx, int by)
    {
        for (int d = 0; d < 4; d++)
            if (ax + StepDX[d] == bx && ay + StepDY[d] == by) return d;
        return -1;
    }

    // Post-move attack options: colours attackable tiles; the click itself is
    // checked again with CanAttackMonster / IsAttackableBaseTile.
    public bool HighlightAttackOptions(LabyrinthObject attacker)
    {
        bool foundTarget = false;

        foreach (LabyrinthObject target in FindObjectsOfType<LabyrinthObject>())
        {
            if (!CanAttackMonster(attacker, target)) continue;
            target.GetComponentInParent<LabyrinthTile>().RedGlowBlock();
            foundTarget = true;
        }
        foreach (GameObject tile in AttackableBaseTiles(attacker))
        {
            tile.GetComponent<LabyrinthTile>().RedGlowBlock();
            foundTarget = true;
        }
        return foundTarget;
    }

    public void ResetTileColors()
    {
        foreach (GameObject tile in gridArray)
        {
            if (tile == null) continue;
            LabyrinthTile lt = tile.GetComponent<LabyrinthTile>();
            if (lt != null && lt.isAttackTarget) lt.StopGlowBlock();

            if (lt != null) lt.ShowRestColor();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    public enum Tile { Road, Lot, Water }
    public enum District { Downtown, Suburb, Desert, Farm, Park, Water, Industrial }
    public enum Surface { Asphalt, Pavement, Grass, Sand, Dirt, Water }

    /// <summary>
    /// Builds the voxel island in the style of Escape Road: a grid of wide 4-lane roads
    /// around open, drivable lots. Downtown sits in the middle, suburbs around it,
    /// desert to the east and farmland to the west, with parks and lakes mixed in.
    /// Only buildings, rocks and barns are solid. Also answers "what's here?"
    /// (tiles, surfaces, water), finds police paths, and fades buildings that block
    /// the camera.
    /// </summary>
    public class World : MonoBehaviour
    {
        public const float TileSize = 16f;         // a road is one tile wide: 4 lanes of 3.6 units plus shoulders
        public const int Block = 4;                // tiles per block, including its road
        public const int BlocksPerSide = 30;          // 30×30 blocks (user: 20×20 felt too small)
        public const int MapTiles = Block * BlocksPerSide + 1;   // +1 so both edges are roads
        public const float MapSize = TileSize * MapTiles;
        public const float Lot = TileSize * (Block - 1);          // a block's interior
        public const float Curb = 0.12f;           // sidewalk height
        public const float SeaLevel = -0.8f;
        public const int WallLayer = 0;            // solid scenery uses the Default layer

        /// <summary>How high the ground of a lot is (pavements are Curb).</summary>
        public const float LotGround = LotGroundY;
        const float LotGroundY = 0.05f;            // just above the road, so they never flicker
        const float NavCell = 4f;                  // police pathfinding resolution

        readonly District[,] _districts = new District[BlocksPerSide, BlocksPerSide];
        readonly Dictionary<Collider, List<MeshRenderer>> _colliderRenderers = new();
        readonly Dictionary<MeshRenderer, Material[]> _originalMaterials = new();
        readonly HashSet<Collider> _faded = new();
        readonly List<Collider> _solids = new();
        readonly List<Vector3> _lampLights = new();
        readonly List<(Vector3 pos, Quaternion rot)> _parkedCars = new();
        GridPathfinder _paths;
        int _navSize;
        System.Random _rng;
        GameObject _root;

        public IReadOnlyList<Vector3> LampLights => _lampLights;
        /// <summary>Spots where a parked car was placed in a driveway (empty vehicles to take).</summary>
        public IReadOnlyList<(Vector3 pos, Quaternion rot)> ParkedCars => _parkedCars.FindAll(c => !NearRail(c.pos, 3f));

        public void Generate(int seed)
        {
            _rng = new System.Random(seed);
            AssignDistricts();
            PickRail();
            PickFerry(seed);
            _root = new GameObject("Scenery");
            _root.transform.SetParent(transform, false);
            BuildSea();
            BuildRoads();
            BuildLots();
            BuildDocks();
            // Billboards can be knocked over, so they stay out of the merged scenery.
            var boards = new GameObject("Billboards").transform;
            boards.SetParent(transform, false);
            foreach (var b in _billboards)
                b.SetParent(boards, true);
            // Everything that never moves is merged into a few big draw calls.
            StaticBatchingUtility.Combine(_root);
            BuildNavigation();
        }

        // --- Districts ---

        void AssignDistricts()
        {
            float mid = (BlocksPerSide - 1) / 2f;
            int spawnLo = BlocksPerSide / 2 - 1, spawnHi = BlocksPerSide / 2;
            for (int by = 0; by < BlocksPerSide; by++)
            for (int bx = 0; bx < BlocksPerSide; bx++)
            {
                float dx = bx - mid, dz = by - mid;
                float scale = BlocksPerSide / 20f;                 // district sizes grow with the map
                var d = Mathf.Sqrt(dx * dx + dz * dz) < 3.8f * scale ? District.Downtown
                    : dx > 3.6f * scale ? District.Desert
                    : dx < -3.6f * scale ? District.Farm
                    : District.Suburb;
                double roll = _rng.NextDouble();
                bool nearSpawn = bx >= spawnLo - 1 && bx <= spawnHi + 1 && by >= spawnLo - 1 && by <= spawnHi + 1;
                if (!nearSpawn && roll < (d == District.Desert ? 0.02 : 0.05))
                    d = District.Water;
                else if (d != District.Desert && d != District.Downtown && roll < 0.22)
                    d = District.Park;
                _districts[bx, by] = d;
            }
            AddRiverAndSea();
            AddIndustryAndAirport();
            BuildTileGrid();
        }

        /// <summary>
        /// Big water: the sea along the whole south coast (two blocks deep), and a wide
        /// river (two blocks across) winding north from it down the east side of the
        /// city, between the suburbs and the desert. Roads that would cross open water
        /// become water too, except bridges every few streets.
        /// </summary>
        void AddRiverAndSea()
        {
            for (int bx = 0; bx < BlocksPerSide; bx++)
                for (int by = 0; by < SeaRows; by++)
                    _districts[bx, by] = District.Water;
            int x = BlocksPerSide / 2 + 3;
            for (int by = SeaRows; by < BlocksPerSide; by++)
            {
                if (by > SeaRows && _rng.NextDouble() < 0.35)
                    x = Mathf.Clamp(x + (_rng.NextDouble() < 0.5 ? -1 : 1), BlocksPerSide / 2 + 2, BlocksPerSide - 4);
                _districts[x, by] = District.Water;
                _districts[x + 1, by] = District.Water;
                _riverRows.Add(by);
            }
        }

        public const int SeaRows = 2;

        /// <summary>The railway: one straight line east-west through the middle of a block row (z), or -1.</summary>
        public float RailZ { get; private set; } = -1f;
        public bool HasRail => RailZ > 0f;
        /// <summary>Half-width of the strip kept clear of buildings and props along the tracks.</summary>
        public const float RailClear = 4.5f;

        public bool NearRail(Vector3 p, float margin = 0f) => HasRail && Mathf.Abs(p.z - RailZ) < RailClear + margin;

        /// <summary>
        /// The ferry crossing: the two junction tiles (west and east bank) of one street that stops at
        /// the river with no bridge. Their railings are left open, and nothing else is built there.
        /// </summary>
        public Vector2Int? FerryWest { get; private set; }
        public Vector2Int? FerryEast { get; private set; }

        void PickFerry(int seed)
        {
            FerryWest = FerryEast = null;
            var found = new List<(Vector2Int west, Vector2Int east)>();
            for (int ty = Block; ty < MapTiles - Block; ty += Block)
            {
                int x = 0;
                while (x < MapTiles - 1)
                {
                    var here = new Vector2Int(x, ty);
                    if (TileAt(here) == Tile.Road && !IsBridge(here) && TileAt(new Vector2Int(x + 1, ty)) == Tile.Water)
                    {
                        int end = x + 1;
                        while (end < MapTiles && TileAt(new Vector2Int(end, ty)) == Tile.Water)
                            end++;
                        int width = end - (x + 1);
                        var far = new Vector2Int(end, ty);
                        // A river's width (not the open sea), a junction on each bank, clear of the railway.
                        if (width >= 4 && width <= 12 && end < MapTiles && TileAt(far) == Tile.Road
                            && x % Block == 0 && end % Block == 0 && !NearRail(TileCenter(here), 24f))
                            found.Add((here, far));
                        x = end;
                        continue;
                    }
                    x++;
                }
            }
            if (found.Count == 0)
                return;
            // Its own random stream, so the rest of the map is exactly what the seed always gave.
            var pick = found[new System.Random(seed ^ 0xFE44).Next(found.Count)];
            FerryWest = pick.west;
            FerryEast = pick.east;
        }

        void PickRail()
        {
            int by = Mathf.RoundToInt(BlocksPerSide * 0.68f) + _rng.Next(0, 3);
            if (_airport is { } a && a.y == by)
                by++;
            RailZ = BlockCenter(0, by).z;
        }

        Vector2Int? _airport;

        /// <summary>Where the airport's jet waits on the runway (null if this map has no airport).</summary>
        public (Vector3 pos, Quaternion rot)? AirportSpot =>
            _airport is { } a ? (BlockCenter(a.x, a.y) + new Vector3(-9f, LotGroundY, 0f), Quaternion.LookRotation(Vector3.right)) : null;

        /// <summary>Is p on the airport's block?</summary>
        public bool IsAirport(Vector3 p)
        {
            if (_airport is not { } a)
                return false;
            var t = TileOf(p);
            return t.x / Block == a.x && t.y / Block == a.y;
        }

        /// <summary>
        /// The harbour's industrial strip: the two rows of blocks along the coast west of
        /// the centre become warehouses and container yards. One desert block (the one
        /// nearest the middle of the east side) becomes a small airfield.
        /// </summary>
        void AddIndustryAndAirport()
        {
            float mid = (BlocksPerSide - 1) / 2f;
            for (int by = SeaRows; by < SeaRows + 2; by++)
                for (int bx = 0; bx < BlocksPerSide; bx++)
                    if (bx < mid - 1.5f && _districts[bx, by] is District.Suburb or District.Farm or District.Park)
                        _districts[bx, by] = District.Industrial;
            float best = float.MaxValue;
            for (int by = SeaRows + 1; by < BlocksPerSide - 1; by++)
                for (int bx = 0; bx < BlocksPerSide; bx++)
                {
                    if (_districts[bx, by] != District.Desert)
                        continue;
                    float score = Mathf.Abs(by - mid) + Mathf.Abs(bx - (BlocksPerSide - 3)) * 0.5f;
                    if (score < best)
                    {
                        best = score;
                        _airport = new Vector2Int(bx, by);
                    }
                }
        }
        readonly HashSet<int> _riverRows = new();
        Tile[,] _tiles;
        bool[,] _boatWater;

        /// <summary>Is this block open water (out past the map edge counts as sea)?</summary>
        bool WaterBlock(int bx, int by) =>
            bx < 0 || by < 0 || bx >= BlocksPerSide || by >= BlocksPerSide || _districts[bx, by] == District.Water;

        /// <summary>
        /// A bridge: a road across the river (water on both sides), kept every third
        /// street so you can cross. Roads along the coast and through the sea are gone.
        /// </summary>
        public bool IsBridge(Vector2Int t)
        {
            if (t.y % Block != 0 || t.x % Block == 0)
                return false;                                    // only east-west stretches cross the river
            int bx = t.x / Block, by = t.y / Block;
            return by > SeaRows && by < BlocksPerSide && by % 3 == 0 && WaterBlock(bx, by - 1) && WaterBlock(bx, by)
                   && bx >= 0 && bx < BlocksPerSide && _riverRows.Contains(by);
        }

        void BuildTileGrid()
        {
            _tiles = new Tile[MapTiles, MapTiles];
            _boatWater = new bool[MapTiles, MapTiles];
            for (int y = 0; y < MapTiles; y++)
            for (int x = 0; x < MapTiles; x++)
            {
                var t = new Vector2Int(x, y);
                bool roadX = x % Block == 0, roadY = y % Block == 0;
                Tile tile;
                if (!roadX && !roadY)
                    tile = WaterBlock(x / Block, y / Block) ? Tile.Water : Tile.Lot;
                else if (roadX && roadY)
                    // A junction under water only if every block round it is water.
                    tile = WaterBlock(x / Block - 1, y / Block - 1) && WaterBlock(x / Block, y / Block - 1)
                        && WaterBlock(x / Block - 1, y / Block) && WaterBlock(x / Block, y / Block) ? Tile.Water : Tile.Road;
                else if (roadY)
                    tile = WaterBlock(x / Block, y / Block - 1) && WaterBlock(x / Block, y / Block) && !IsBridge(t) ? Tile.Water : Tile.Road;
                else
                    tile = WaterBlock(x / Block - 1, y / Block) && WaterBlock(x / Block, y / Block) ? Tile.Water : Tile.Road;
                _tiles[x, y] = tile;
                // Under a bridge it's still open water for boats.
                _boatWater[x, y] = tile == Tile.Water || roadY && !roadX && IsBridge(t);
            }
            // A bridge's two ends are junction tiles that might have been flooded: keep them as road.
            for (int y = 0; y < MapTiles; y += Block)
            for (int x = 0; x < MapTiles; x++)
                if (IsBridge(new Vector2Int(x, y)))
                {
                    if (x % Block == 1) _tiles[x - 1, y] = Tile.Road;
                    if (x % Block == Block - 1 && x + 1 < MapTiles) _tiles[x + 1, y] = Tile.Road;
                }
        }

        // --- Lookups ---

        public Vector3 SpawnPosition => TileCenter(new Vector2Int(MapTiles / 2, MapTiles / 2));

        public static Vector3 TileCenter(Vector2Int t) => new((t.x + 0.5f) * TileSize, 0f, (t.y + 0.5f) * TileSize);

        public static Vector2Int TileOf(Vector3 p) =>
            new(Mathf.FloorToInt(p.x / TileSize), Mathf.FloorToInt(p.z / TileSize));

        public Tile TileAt(Vector2Int t)
        {
            if (t.x < 0 || t.y < 0 || t.x >= MapTiles || t.y >= MapTiles)
                return Tile.Water;
            return _tiles[t.x, t.y];
        }

        public District DistrictAt(Vector3 p)
        {
            var t = TileOf(p);
            if (t.x < 0 || t.y < 0 || t.x >= MapTiles || t.y >= MapTiles)
                return District.Water;
            return _districts[Mathf.Clamp(t.x / Block, 0, BlocksPerSide - 1), Mathf.Clamp(t.y / Block, 0, BlocksPerSide - 1)];
        }

        /// <summary>What a tyre is touching here: drives skid marks, smoke and dust.</summary>
        public Surface SurfaceAt(Vector3 p)
        {
            if (OnDock(p))
                return Surface.Pavement;
            if (IsAirport(p) && _airport is { } a)
            {
                // The runway is tarmac and the apron concrete, not desert sand.
                var ac = BlockCenter(a.x, a.y);
                float dx = p.x - ac.x, dz = p.z - ac.z;
                if (Mathf.Abs(dx) <= 23f && dz >= -6f && dz <= 23f)
                    return dz <= 6f ? Surface.Asphalt : Surface.Pavement;
            }
            switch (TileAt(TileOf(p)))
            {
                case Tile.Road: return Surface.Asphalt;
                case Tile.Water: return Surface.Water;
            }
            return DistrictAt(p) switch
            {
                District.Downtown or District.Industrial => Surface.Pavement,
                District.Desert => Surface.Sand,
                District.Farm => Surface.Dirt,
                _ => Surface.Grass,
            };
        }

        /// <summary>
        /// Water a boat can float on: open water, including under bridges, but not the
        /// docks or anywhere off the map. With a margin, open water that far around too.
        /// </summary>
        public bool IsBoatWater(Vector3 p, float margin = 0f)
        {
            if (!BoatWaterAt(p))
                return false;
            if (margin > 0f)
                foreach (var o in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    if (!BoatWaterAt(p + o * margin))
                        return false;
            return true;
        }

        bool BoatWaterAt(Vector3 p)
        {
            if (p.x < 0f || p.z < 0f || p.x >= MapSize || p.z >= MapSize || OnDock(p))
                return false;
            var t = TileOf(p);
            return _boatWater[t.x, t.y];
        }

        /// <summary>Is p on (or under) a bridge?</summary>
        public bool UnderBridge(Vector3 p)
        {
            var t = TileOf(p);
            return t.x >= 0 && t.y >= 0 && t.x < MapTiles && t.y < MapTiles && _boatWater[t.x, t.y] && _tiles[t.x, t.y] == Tile.Road;
        }

        /// <summary>
        /// True if p is over water. With a margin, p must be at least that far past
        /// the shoreline (gives the player a little leeway at the edge).
        /// </summary>
        public bool IsWater(Vector3 p, float margin = 0f)
        {
            if (Ferry.DeckAt(p))
                return false;                                 // standing on the ferry's deck isn't being in the river
            if (TileAt(TileOf(p)) != Tile.Water || OnDock(p))   // you can stand and drive on the docks
                return false;
            if (margin > 0f)
                foreach (var o in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    if (TileAt(TileOf(p + o * margin)) != Tile.Water)
                        return false;
            return true;
        }

        /// <summary>True if a car-sized box at p would overlap a building, rock or barn.</summary>
        public static bool IsBlocked(Vector3 p, float radius = 1.2f) =>
            Physics.CheckSphere(p + Vector3.up * 1f, radius, Layers.WallMask, QueryTriggerInteraction.Ignore);

        public bool SegmentCrossesWater(Vector3 a, Vector3 b)
        {
            int steps = (int)(Vector3.Distance(a, b) / 2f);
            for (int i = 1; i < steps; i++)
                if (IsWater(Vector3.Lerp(a, b, (float)i / steps)))
                    return true;
            return false;
        }

        /// <summary>A random point on a road lane between minDist and maxDist from centre, or null.</summary>
        public Vector3? RandomRoadPositionNear(Vector3 center, float minDist, float maxDist)
        {
            for (int i = 0; i < 40; i++)
            {
                float angle = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(minDist, maxDist, (float)_rng.NextDouble());
                var t = TileOf(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist);
                if (TileAt(t) == Tile.Road)
                    return TileCenter(t);
            }
            return null;
        }

        /// <summary>Points from one place to another around buildings and water (for police).</summary>
        public List<Vector3> FindPath(Vector3 from, Vector3 to)
        {
            var points = new List<Vector3>();
            foreach (var c in _paths.FindPath(NavCellOf(from), NavCellOf(to)))
                points.Add(new Vector3((c.x + 0.5f) * NavCell, 0f, (c.y + 0.5f) * NavCell));
            return points;
        }

        Vector2Int NavCellOf(Vector3 p) => new(
            Mathf.Clamp(Mathf.FloorToInt(p.x / NavCell), 0, _navSize - 1),
            Mathf.Clamp(Mathf.FloorToInt(p.z / NavCell), 0, _navSize - 1));

        public static Vector3 BlockCenter(int bx, int by) =>
            new((bx * Block + 1) * TileSize + Lot / 2f, 0f, (by * Block + 1) * TileSize + Lot / 2f);

        // --- See-through buildings ---

        /// <summary>Fades these colliders' buildings to see-through; restores every other one.</summary>
        public void SetFaded(HashSet<Collider> colliders)
        {
            foreach (var c in _faded)
                if (c != null && !colliders.Contains(c) && _colliderRenderers.TryGetValue(c, out var list))
                    foreach (var r in list)
                        r.sharedMaterials = _originalMaterials[r];
            foreach (var c in colliders)
                if (!_faded.Contains(c) && _colliderRenderers.TryGetValue(c, out var list))
                    foreach (var r in list)
                    {
                        if (!_originalMaterials.ContainsKey(r))
                            _originalMaterials[r] = r.sharedMaterials;
                        var faded = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < faded.Length; i++)
                            faded[i] = Materials.Faded(_originalMaterials[r][i]);
                        r.sharedMaterials = faded;
                    }
            _faded.Clear();
            _faded.UnionWith(colliders);
        }

        public bool CanFade(Collider c) => _colliderRenderers.ContainsKey(c);

        // --- Map ---

        /// <summary>Map texture: this many world units per pixel.</summary>
        public const float MapUnitsPerPixel = 2f;

        /// <summary>
        /// A top-down picture of the whole island for the minimap and world map: roads,
        /// each district's ground colour, water, and buildings as dark blocks. x = world X,
        /// y = world Z.
        /// </summary>
        public Texture2D BuildMapTexture()
        {
            int n = Mathf.CeilToInt(MapSize / MapUnitsPerPixel);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "WorldMap" };
            var px = new Color32[n * n];
            Color road = Palette.Hex("C9CCD6"), water = Palette.Hex("2A78C4");   // light roads stand out on the dark lots
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector3((x + 0.5f) * MapUnitsPerPixel, 0f, (y + 0.5f) * MapUnitsPerPixel);
                Color c = TileAt(TileOf(p)) switch
                {
                    _ when NearRail(p, -3f) => Palette.Hex("6B4A2E"),   // the railway
                    Tile.Road => road,
                    Tile.Water => water,
                    _ => DistrictAt(p) switch
                    {
                        District.Downtown => Palette.Hex("3A3954"),
                        District.Desert => Palette.Hex("C9A060"),
                        District.Farm => Palette.Hex("6FA84E"),
                        District.Park => Palette.Hex("3C8A2C"),
                        District.Industrial => Palette.Hex("5A5E6B"),
                        _ => Palette.Hex("4E9E3A"),
                    },
                };
                px[y * n + x] = c;
            }
            // Buildings, barns and rocks: darker blocks.
            foreach (var solid in _solids)
            {
                var b = solid.bounds;
                int x0 = Mathf.Clamp((int)(b.min.x / MapUnitsPerPixel), 0, n - 1), x1 = Mathf.Clamp((int)(b.max.x / MapUnitsPerPixel), 0, n - 1);
                int y0 = Mathf.Clamp((int)(b.min.z / MapUnitsPerPixel), 0, n - 1), y1 = Mathf.Clamp((int)(b.max.z / MapUnitsPerPixel), 0, n - 1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool edge = x == x0 || x == x1 || y == y0 || y == y1;
                    px[y * n + x] = edge ? new Color32(40, 42, 56, 255) : new Color32(92, 94, 112, 255);
                }
            }
            // Docks: wooden jetties out into the lakes.
            foreach (var d in _docks)
                for (int y = Mathf.Clamp((int)(d.min.z / MapUnitsPerPixel), 0, n - 1); y <= Mathf.Clamp((int)(d.max.z / MapUnitsPerPixel), 0, n - 1); y++)
                for (int x = Mathf.Clamp((int)(d.min.x / MapUnitsPerPixel), 0, n - 1); x <= Mathf.Clamp((int)(d.max.x / MapUnitsPerPixel), 0, n - 1); x++)
                    px[y * n + x] = Palette.Wood;
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // --- Docks ---

        readonly List<Bounds> _docks = new();
        readonly List<(Vector3 pos, Quaternion rot)> _dockBerths = new();

        /// <summary>Water spots beside the docks where boats are moored, facing out to the water.</summary>
        public IReadOnlyList<(Vector3 pos, Quaternion rot)> DockBerths => _dockBerths;

        public bool OnDock(Vector3 p)
        {
            foreach (var d in _docks)
                if (p.x >= d.min.x && p.x <= d.max.x && p.z >= d.min.z && p.z <= d.max.z)
                    return true;
            return false;
        }

        /// <summary>
        /// A wooden jetty off the road into every lake (two on bigger shores), with a
        /// berth either side for a boat. You can walk and drive on them.
        /// </summary>
        void BuildDocks()
        {
            var mb = new MeshBuilder();
            var plank = Palette.Wood;
            var plankDark = Color.Lerp(Palette.Wood, Color.black, 0.2f);
            var post = Color.Lerp(Palette.Wood, Color.black, 0.45f);
            foreach (var (spot, rot) in ShoreSpots())
            {
                if (_rng.NextDouble() < 0.35)
                    continue;                                   // not every shore gets a jetty
                var f = rot * Vector3.forward;                  // into the water
                var side = Vector3.Cross(Vector3.up, f);
                var start = spot - f * 3f + f * (TileSize / 2f - 1f);   // the road edge (spot is 3 into the road tile)
                const float length = 15f, half = 1.8f;
                // Deck planks across the jetty, alternating shades.
                for (float a = 0f; a < length; a += 0.9f)
                {
                    var p0 = start + f * a - side * half;
                    var p1 = start + f * Mathf.Min(a + 0.8f, length) + side * half;
                    Voxel.AddBox(mb, MinMax(Vector3.Min(p0, p1) + Vector3.down * 0.25f, Vector3.Max(p0, p1) + Vector3.up * 0.1f),
                        ((int)(a / 0.9f)) % 2 == 0 ? plank : plankDark);
                }
                // Posts down into the water, and bollards at the end.
                for (float a = 0f; a <= length; a += 3.75f)
                    foreach (float s in new[] { -half, half })
                    {
                        var c = start + f * a + side * s;
                        Voxel.AddBox(mb, MinMax(c - new Vector3(0.22f, 2.2f, 0.22f), c + new Vector3(0.22f, 0.35f, 0.22f)), post);
                    }
                var dockCentre = start + f * (length / 2f);
                var ext = (f * length / 2f) + side * (half + 0.2f);
                _docks.Add(MinMax(dockCentre - Abs(ext), dockCentre + Abs(ext)));
                // Moorings either side of the outer half.
                foreach (float s in new[] { -1f, 1f })
                    _dockBerths.Add((start + f * (length * 0.7f) + side * s * (half + 2.1f), Quaternion.LookRotation(f)));
            }
            AddMesh("Docks", mb, castShadows: true);
        }

        static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y) + 1f, Mathf.Abs(v.z));

        /// <summary>A random spot on open water between minDist and maxDist from centre, reachable by water in a straight line.</summary>
        public Vector3? RandomWaterPositionNear(Vector3 center, float minDist, float maxDist)
        {
            for (int i = 0; i < 40; i++)
            {
                float angle = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(minDist, maxDist, (float)_rng.NextDouble());
                var p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
                if (IsBoatWater(p, 3f) && AllWater(center, p) && !Ferry.BlocksBoat(p, 3f))     // (never inside the ferry)
                    return p;
            }
            return null;
        }

        bool AllWater(Vector3 a, Vector3 b)
        {
            int steps = Mathf.Max(2, (int)(Vector3.Distance(a, b) / 2f));
            for (int i = 0; i <= steps; i++)
                if (!IsBoatWater(Vector3.Lerp(a, b, (float)i / steps)))
                    return false;
            return true;
        }

        // --- Spots for map vehicles ---

        /// <summary>Road spots at the edge of each lake, facing the water (for boats).</summary>
        public List<(Vector3 pos, Quaternion rot)> ShoreSpots()
        {
            var spots = new List<(Vector3, Quaternion)>();
            for (int by = 0; by < BlocksPerSide; by++)
            for (int bx = 0; bx < BlocksPerSide; bx++)
            {
                if (_districts[bx, by] != District.Water)
                    continue;
                var mid = new Vector2Int(bx * Block + Block / 2, by * Block + Block / 2);
                var sides = new[]
                {
                    (new Vector2Int(mid.x, by * Block), Vector3.forward),
                    (new Vector2Int(mid.x, (by + 1) * Block), Vector3.back),
                    (new Vector2Int(bx * Block, mid.y), Vector3.right),
                    (new Vector2Int((bx + 1) * Block, mid.y), Vector3.left),
                };
                foreach (var (tile, facing) in sides)
                {
                    // A real shore: a road with land on its far side (not a bridge between two waters).
                    var across = new Vector2Int(bx - (int)facing.x, by - (int)facing.z);
                    if (TileAt(tile) == Tile.Road && !IsBridge(tile) && !WaterBlock(across.x, across.y))
                        spots.Add((TileCenter(tile) + facing * 3f, Quaternion.LookRotation(facing)));
                }
            }
            return spots;
        }

        /// <summary>Open ground for jets and UFOs: the middle of every park.</summary>
        public List<Vector3> ParkSpots()
        {
            var spots = new List<Vector3>();
            for (int by = 0; by < BlocksPerSide; by++)
            for (int bx = 0; bx < BlocksPerSide; bx++)
                if (_districts[bx, by] == District.Park && !NearRail(BlockCenter(bx, by), 8f))
                    spots.Add(BlockCenter(bx, by) + Vector3.up * LotGroundY);
            return spots;
        }

        // --- Construction: sea and roads ---

        void BuildSea()
        {
            var water = new GameObject("Water");
            water.transform.SetParent(transform, false);
            water.AddComponent<MeshFilter>().sharedMesh = WaterGrid();
            var r = water.AddComponent<MeshRenderer>();
            r.sharedMaterial = Materials.Water();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Invisible floor so crash debris has something to land on.
            var floor = new GameObject("DebrisFloor").AddComponent<BoxCollider>();
            floor.transform.SetParent(transform, false);
            floor.center = new Vector3(MapSize / 2f, -0.5f, MapSize / 2f);
            floor.size = new Vector3(MapSize, 1f, MapSize);
            floor.gameObject.layer = Layers.Debris;
        }

        /// <summary>A flat grid the water shader moves to make waves (one vertex every 6 units).</summary>
        static Mesh WaterGrid()
        {
            const float cell = 6f;
            float size = MapSize * 2f;
            int n = Mathf.CeilToInt(size / cell);
            var origin = new Vector3(MapSize / 2f - size / 2f, SeaLevel, MapSize / 2f - size / 2f);
            var verts = new Vector3[(n + 1) * (n + 1)];
            for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
                verts[z * (n + 1) + x] = origin + new Vector3(x * cell, 0f, z * cell);
            var tris = new int[n * n * 6];
            for (int z = 0, t = 0; z < n; z++)
            for (int x = 0; x < n; x++, t += 6)
            {
                int i = z * (n + 1) + x;
                tris[t] = i; tris[t + 1] = i + n + 1; tris[t + 2] = i + 1;
                tris[t + 3] = i + 1; tris[t + 4] = i + n + 1; tris[t + 5] = i + n + 2;
            }
            var mesh = new Mesh { name = "WaterGrid", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(new Vector3(MapSize / 2f, SeaLevel, MapSize / 2f), new Vector3(size, 2f, size));
            return mesh;
        }

        /// <summary>
        /// 4-lane roads in the Escape Road style: white edge lines, yellow dashed lane
        /// lines, and yellow crossing bars where town roads meet. Drawn stretch by stretch,
        /// so roads stop at the water; river crossings are bridges with railings and
        /// pillars. One merged mesh.
        /// </summary>
        void BuildRoads()
        {
            var mb = new MeshBuilder();
            const float paintY = 0.012f;
            var rail = Palette.Hex("D8D6E8");
            var railDark = Palette.Hex("8C8AA0");
            var rails = new List<Bounds>();
            // A railing: drawn, and solid (cars can't drive through it into the water).
            void Rail(Bounds b)
            {
                Voxel.AddBox(mb, b, rail);
                rails.Add(b);
            }
            for (int i = 0; i < MapTiles; i += Block)
            {
                float a = i * TileSize, c = a + TileSize / 2f;
                // Junctions along this road line. Where a junction meets water (the middle of a
                // river bridge, the coast, the map edge), a railing closes that side off.
                for (int j = 0; j < MapTiles; j += Block)
                {
                    if (TileAt(new Vector2Int(i, j)) != Tile.Road)
                        continue;
                    float z0 = j * TileSize, z1 = z0 + TileSize;
                    Voxel.AddBox(mb, MinMax(new Vector3(a, -0.6f, z0), new Vector3(a + TileSize, 0f, z1)), Palette.RoadAsphalt);
                    if (TileAt(new Vector2Int(i, j - 1)) == Tile.Water) Rail(MinMax(new Vector3(a, 0f, z0 + 0.1f), new Vector3(a + TileSize, 0.9f, z0 + 0.5f)));
                    if (TileAt(new Vector2Int(i, j + 1)) == Tile.Water) Rail(MinMax(new Vector3(a, 0f, z1 - 0.5f), new Vector3(a + TileSize, 0.9f, z1 - 0.1f)));
                    // (No railing where the ferry lands.)
                    var junction = new Vector2Int(i, j);
                    if (TileAt(new Vector2Int(i - 1, j)) == Tile.Water && FerryEast != junction) Rail(MinMax(new Vector3(a + 0.1f, 0f, z0), new Vector3(a + 0.5f, 0.9f, z1)));
                    if (TileAt(new Vector2Int(i + 1, j)) == Tile.Water && FerryWest != junction) Rail(MinMax(new Vector3(a + TileSize - 0.5f, 0f, z0), new Vector3(a + TileSize - 0.1f, 0.9f, z1)));
                }

                // Each stretch between junctions, both directions of road.
                for (int j = 0; j < MapTiles - 1; j += Block)
                {
                    float s0 = (j + 1) * TileSize, s1 = (j + Block) * TileSize;
                    // (town is worked out per direction below: the blocks beside the road differ by axis)
                    for (int axis = 0; axis < 2; axis++)
                    {
                        // axis 0: road runs along X at z = c; axis 1: along Z at x = c.
                        bool town = axis == 0
                            ? IsTown(j / Block, i / Block - 1) || IsTown(j / Block, i / Block)
                            : IsTown(i / Block - 1, j / Block) || IsTown(i / Block, j / Block);
                        var probe = axis == 0 ? new Vector2Int(j + Block / 2, i) : new Vector2Int(i, j + Block / 2);
                        if (TileAt(probe) != Tile.Road)
                            continue;                                // under water
                        bool bridge = IsBridge(probe);
                        void Paint(float along0, float along1, float across0, float across1, Color col)
                        {
                            if (axis == 0) Voxel.AddTop(mb, along0, across0, along1, across1, paintY, col);
                            else Voxel.AddTop(mb, across0, along0, across1, along1, paintY, col);
                        }
                        Bounds Box(float along0, float along1, float across0, float across1, float y0, float y1, Color col)
                        {
                            var b = axis == 0
                                ? MinMax(new Vector3(along0, y0, across0), new Vector3(along1, y1, across1))
                                : MinMax(new Vector3(across0, y0, along0), new Vector3(across1, y1, along1));
                            Voxel.AddBox(mb, b, col);
                            return b;
                        }
                        Box(s0, s1, a, a + TileSize, bridge ? -1.4f : -0.6f, 0f, Palette.RoadAsphalt);
                        if (bridge)
                        {
                            // Railings with posts along both sides, and pillars down into the water.
                            foreach (float edge in new[] { a + 0.1f, a + TileSize - 0.5f })
                            {
                                rails.Add(Box(s0, s1, edge, edge + 0.4f, 0f, 0.9f, rail));
                                for (float p = s0 + 2f; p < s1; p += 4f)
                                    Box(p, p + 0.4f, edge - 0.05f, edge + 0.45f, 0f, 1.1f, railDark);
                            }
                            for (float p = s0 + 6f; p < s1 - 2f; p += 12f)
                                foreach (float off in new[] { 2.5f, TileSize - 4.5f })
                                    Box(p, p + 2f, a + off, a + off + 2f, -4f, -1.4f, railDark);
                        }
                        float m0 = s0 + (town ? 3.2f : 0.8f), m1 = s1 - (town ? 3.2f : 0.8f);
                        Paint(m0, m1, c - 7.35f, c - 7.15f, Palette.RoadWhite);            // edge lines
                        Paint(m0, m1, c + 7.15f, c + 7.35f, Palette.RoadWhite);
                        Paint(m0, m1, c - 0.18f, c - 0.06f, Palette.RoadYellow);           // double yellow centre
                        Paint(m0, m1, c + 0.06f, c + 0.18f, Palette.RoadYellow);
                        for (float d = m0 + 1f; d + 2f <= m1; d += 4.5f)                    // yellow lane dashes
                        {
                            Paint(d, d + 2.4f, c - 3.7f, c - 3.5f, Palette.RoadYellow);
                            Paint(d, d + 2.4f, c + 3.5f, c + 3.7f, Palette.RoadYellow);
                        }
                        if (!town)
                            continue;
                        // Yellow crossing bars at both ends of the stretch.
                        foreach (float z0 in new[] { s0 + 0.5f, s1 - 2.5f })
                            for (float x = c - 7f; x < c + 7f; x += 1.2f)
                                Paint(z0, z0 + 2f, x, x + 0.55f, Palette.RoadYellow);
                    }
                }
            }
            AddMesh("Roads", mb, castShadows: true);
            // Railings are solid walls (never faded, never in the police nav: they only line road edges).
            var railRoot = new GameObject("Railings");
            railRoot.transform.SetParent(transform, false);
            foreach (var b in rails)
            {
                var box = railRoot.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size + Vector3.up * 1.5f;     // tall enough to stop any car
            }
            railRoot.layer = WallLayer;
            _railColliders.AddRange(railRoot.GetComponents<BoxCollider>());
        }

        bool IsTown(int bx, int by)
        {
            if (bx < 0 || by < 0 || bx >= BlocksPerSide || by >= BlocksPerSide)
                return false;
            var d = _districts[bx, by];
            return d == District.Downtown || d == District.Suburb || d == District.Park || d == District.Industrial;
        }

        // --- Construction: lots ---

        void BuildLots()
        {
            var ground = new MeshBuilder();
            for (int by = 0; by < BlocksPerSide; by++)
            for (int bx = 0; bx < BlocksPerSide; bx++)
            {
                var d = _districts[bx, by];
                if (d == District.Water)
                    continue;
                var c = BlockCenter(bx, by);
                float h = Lot / 2f;
                var lot = MinMax(c - new Vector3(h, 0.6f, h), c + new Vector3(h, LotGroundY, h));
                switch (d)
                {
                    case District.Downtown:
                        Voxel.AddBox(ground, lot, Palette.CitySidewalk);
                        Voxel.AddBox(ground, Inset(lot, 1.6f, Curb), Palette.CityGround);
                        Voxel.AddTop(ground, c.x - 6f, c.z - 6f, c.x + 6f, c.z + 6f, Curb + 0.01f, Palette.CityPlaza);
                        BuildDowntown(bx, by, c, ground);
                        break;
                    case District.Suburb:
                        Voxel.AddBox(ground, lot, Palette.SuburbSidewalk);
                        Voxel.AddBox(ground, Inset(lot, 1.6f, Curb), Palette.Lawn);
                        BuildSuburb(bx, by, c, ground);
                        DesertFringe(bx, by, c, ground, Curb);
                        break;
                    case District.Park:
                        Voxel.AddBox(ground, lot, Palette.SuburbSidewalk);
                        Voxel.AddBox(ground, Inset(lot, 1.6f, Curb), Palette.Grass);
                        BuildPark(bx, by, c, ground);
                        DesertFringe(bx, by, c, ground, Curb);
                        break;
                    case District.Desert:
                        Voxel.AddBox(ground, lot, Palette.Sand);
                        if (_airport == new Vector2Int(bx, by))
                            BuildAirport(c, ground);
                        else
                            BuildDesert(c, ground);
                        break;
                    case District.Industrial:
                        Voxel.AddBox(ground, lot, Palette.CitySidewalk);
                        Voxel.AddBox(ground, Inset(lot, 1.6f, Curb), Palette.Hex("70747E"));
                        BuildIndustrial(c, ground);
                        break;
                    case District.Farm:
                        Voxel.AddBox(ground, lot, Palette.FarmGrass);
                        BuildFarm(c, ground);
                        DesertFringe(bx, by, c, ground, LotGroundY);
                        break;
                }
            }
            AddMesh("Ground", ground, castShadows: false);
        }

        static Bounds Inset(Bounds b, float by, float top)
        {
            var r = MinMax(b.min + new Vector3(by, 0f, by), b.max - new Vector3(by, 0f, by));
            r.max = new Vector3(r.max.x, top, r.max.z);
            return r;
        }

        static readonly Vector3[] Quadrants = { new(-1, 0, -1), new(1, 0, -1), new(-1, 0, 1), new(1, 0, 1) };

        /// <summary>The rotation that turns a model's front (+Z) toward the nearest road of its quadrant.</summary>
        static Quaternion FaceRoad(Vector3 quadrant, bool alongX) =>
            Quaternion.LookRotation(alongX ? new Vector3(quadrant.x, 0, 0) : new Vector3(0, 0, quadrant.z));

        /// <summary>
        /// A container yard: a warehouse facing the road in one corner, stacks of shipping
        /// containers in rows (with lanes to drive between), sometimes a gantry crane.
        /// </summary>
        void BuildIndustrial(Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * Curb;
            var corner = Quadrants[_rng.Next(4)];
            bool alongX = _rng.NextDouble() < 0.5;
            Solid(VoxelProps.Warehouse(_rng.Next(3)), top + new Vector3(corner.x * 11f, 0f, corner.z * 12f), FaceRoad(corner, !alongX));
            // Yellow lane markings across the yard.
            for (float z = -20f; z <= 20f; z += 10f)
                Voxel.AddTop(ground, c.x - 21f, c.z + z, c.x + 21f, c.z + z + 0.3f, Curb + 0.01f, Palette.RoadYellow);
            // Container rows on the other side, along X: two rows of 2-3 stacks, 1-3 high.
            float zSide = -corner.z * 9f;
            for (int row = 0; row < 2; row++)
            {
                float z = zSide + (row == 0 ? -4.5f : 4.5f);
                int stacks = _rng.Next(2, 4);
                for (int s = 0; s < stacks; s++)
                {
                    float x = -14f + s * 10f + (float)_rng.NextDouble() * 2f;
                    int height = _rng.Next(1, 4);
                    for (int h = 0; h < height; h++)
                        Solid(VoxelProps.Container(_rng.Next(VoxelProps.ContainerColorCount)), top + new Vector3(x, h * 2.5f, z), Quaternion.identity);
                }
            }
            if (_rng.NextDouble() < 0.45)
            {
                // A gantry crane straddling both container rows: a leg either side (clear of the
                // lane between the rows), the beam across the top resting on them.
                var p = top + new Vector3(-2f, 0f, zSide);
                foreach (float side in new[] { -7.5f, 7.5f })
                    Solid(VoxelProps.CraneLeg(), p + new Vector3(0f, 0f, side), Quaternion.identity);
                // The beam's origin is its hook (11 voxels below the bar), so lower it to sit on the 16 m legs.
                Decor(VoxelProps.CraneBeam(), p + Vector3.up * (16f - 11f * VoxelProps.Size), Quaternion.Euler(0f, 90f, 0f));
            }
        }

        /// <summary>The airfield: a runway with markings, a hangar and a control tower; the jet waits on the runway.</summary>
        void BuildAirport(Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * LotGroundY;
            float y = LotGroundY + 0.01f;
            Voxel.AddTop(ground, c.x - 23f, c.z - 6f, c.x + 23f, c.z + 6f, y, Palette.RoadAsphalt);          // runway
            for (float x = -19f; x < 19f; x += 5f)
                Voxel.AddTop(ground, c.x + x, c.z - 0.2f, c.x + x + 2.6f, c.z + 0.2f, y + 0.002f, Palette.RoadWhite);   // centre line
            foreach (float end in new[] { -22f, 20f })
                for (float z = -5f; z < 5f; z += 1.4f)
                    Voxel.AddTop(ground, c.x + end, c.z + z, c.x + end + 1.8f, c.z + z + 0.7f, y + 0.002f, Palette.RoadWhite);   // threshold bars
            Voxel.AddTop(ground, c.x - 23f, c.z + 6f, c.x + 23f, c.z + 23f, y - 0.005f, Palette.Hex("8C8F96"));   // apron
            Solid(VoxelProps.Hangar(), top + new Vector3(-9f, 0f, 15f), Quaternion.LookRotation(Vector3.back));
            Solid(VoxelProps.ControlTower(), top + new Vector3(15f, 0f, 15f), Quaternion.identity);
        }

        void BuildDowntown(int bx, int by, Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * Curb;
            if (_rng.NextDouble() < 0.25)
            {
                // One big tower block on a plaza.
                Solid(VoxelArt.Building(52, 52, _rng.Next(4, 8), _rng.Next()), top, RandomTurn());
            }
            else
            {
                foreach (var q in Quadrants)
                {
                    int size = 22 + _rng.Next(0, 5) * 2;
                    if (_rng.NextDouble() < 0.28)
                        ParkingLot(top + q * 11.5f, ground);              // some corners are car parks
                    else
                        Solid(VoxelArt.Building(size, size, _rng.Next(2, 6), _rng.Next()), top + q * 11.5f,
                            FaceRoad(q, _rng.NextDouble() < 0.5));
                }
            }
            Decor(VoxelArt.Tree(_rng.Next(4)), top + new Vector3(-1.5f, 0, 0));
            Decor(VoxelProps.Bench(), top + new Vector3(1.5f, 0, 1.5f), RandomTurn());
            Streetlamp(bx, by);
        }

        /// <summary>
        /// A car park on a downtown corner: an asphalt pad with two rows of white-lined
        /// bays facing a centre aisle; about half the bays have a parked car you can take.
        /// </summary>
        readonly List<Vector3> _parkingLots = new();
        readonly List<Collider> _railColliders = new();

        /// <summary>Boats pass under the bridges: their hull never touches the railings.</summary>
        public void IgnoreRails(Collider hull, bool ignore = true)
        {
            foreach (var r in _railColliders)
                if (r != null)
                    Physics.IgnoreCollision(hull, r, ignore);
        }

        /// <summary>Is there a railing (bridge side, coast, map edge) between a and b?</summary>
        public bool RailBetween(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0.5f;
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.01f)
                return false;
            var ray = new Ray(a, d / len);
            foreach (var r in _railColliders)
                if (r != null && r.Raycast(ray, out _, len))
                    return true;
            return false;
        }

        /// <summary>The middle of every downtown car park (a 21 m square pad: two rows of bays along x, an aisle between them).</summary>
        public IReadOnlyList<Vector3> ParkingLots => _parkingLots;

        /// <summary>Is p on (or within margin of) a downtown car park?</summary>
        public bool InParkingLot(Vector3 p, float margin = 0f)
        {
            foreach (var c in _parkingLots)
                if (Mathf.Abs(p.x - c.x) < 10.5f + margin && Mathf.Abs(p.z - c.z) < 10.5f + margin)
                    return true;
            return false;
        }

        void ParkingLot(Vector3 centre, MeshBuilder ground)
        {
            _parkingLots.Add(centre);
            float y = Curb + 0.01f;
            Voxel.AddTop(ground, centre.x - 10.5f, centre.z - 10.5f, centre.x + 10.5f, centre.z + 10.5f, y, Palette.RoadAsphalt);
            foreach (float row in new[] { -1f, 1f })
            {
                float z0 = centre.z + row * 3f, z1 = centre.z + row * 9f;
                for (int k = 0; k <= 6; k++)
                {
                    float x = centre.x - 9.6f + k * 3.2f;
                    Voxel.AddTop(ground, x - 0.08f, Mathf.Min(z0, z1), x + 0.08f, Mathf.Max(z0, z1), y + 0.004f, Palette.RoadWhite);
                    if (k < 6 && _rng.NextDouble() < 0.5)
                        _parkedCars.Add((new Vector3(x + 1.6f, 0f, centre.z + row * 6f), Quaternion.LookRotation(new Vector3(0f, 0f, -row))));
                }
                Voxel.AddTop(ground, centre.x - 9.6f, z1 - 0.08f, centre.x + 9.6f, z1 + 0.08f, y + 0.004f, Palette.RoadWhite);
            }
        }

        void BuildSuburb(int bx, int by, Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * Curb;
            foreach (var q in Quadrants)
            {
                if (_rng.NextDouble() < 0.5)            // half the plots stay open: lawns and trees
                {
                    Decor(VoxelArt.Tree(_rng.Next(4)), top + q * 11f);
                    continue;
                }
                bool alongX = _rng.NextDouble() < 0.5;
                var rot = FaceRoad(q, alongX);
                var pos = top + q * 12f;
                Solid(VoxelProps.House(_rng.Next(0, 12)), pos, rot);
                // Driveway out to the road, sometimes with a parked car on it.
                var toRoad = rot * Vector3.forward;
                var drive = pos + toRoad * 7.5f + rot * Vector3.right * 4f;
                var span = new Vector3(Mathf.Abs(toRoad.x) > 0 ? 4.5f : 1.6f, 0, Mathf.Abs(toRoad.z) > 0 ? 4.5f : 1.6f);
                Voxel.AddTop(ground, drive.x - span.x, drive.z - span.z, drive.x + span.x, drive.z + span.z, Curb + 0.01f, Palette.Driveway);
                if (_rng.NextDouble() < 0.4)
                    _parkedCars.Add((drive + Vector3.down * Curb, Quaternion.LookRotation(toRoad)));
                for (int i = 0; i < 2; i++)
                    Decor(VoxelProps.Bush(_rng.Next(6)), pos + toRoad * 5.5f + rot * Vector3.right * (i == 0 ? -4f : -1.5f), RandomTurn());
                if (_rng.NextDouble() < 0.6)
                    Decor(VoxelArt.Tree(_rng.Next(4)), pos - toRoad * 6f + rot * Vector3.right * (_rng.Next(2) * 2 - 1) * 4f);
            }
            Streetlamp(bx, by);
        }

        void BuildPark(int bx, int by, Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * Curb;
            // A cross of paths, trees around the edge, benches, flower bushes. The middle stays open.
            Voxel.AddTop(ground, c.x - 1.2f, c.z - 22f, c.x + 1.2f, c.z + 22f, Curb + 0.01f, Palette.Driveway);
            Voxel.AddTop(ground, c.x - 22f, c.z - 1.2f, c.x + 22f, c.z + 1.2f, Curb + 0.01f, Palette.Driveway);
            int trees = _rng.Next(8, 14);
            for (int i = 0; i < trees; i++)
            {
                var p = new Vector3(Mathf.Lerp(-20f, 20f, (float)_rng.NextDouble()), 0, Mathf.Lerp(-20f, 20f, (float)_rng.NextDouble()));
                if (Mathf.Abs(p.x) < 8f && Mathf.Abs(p.z) < 8f)
                    continue;                       // keep the centre clear for jets and UFOs
                Decor(_rng.NextDouble() < 0.7 ? VoxelArt.Tree(_rng.Next(4)) : VoxelProps.Bush(_rng.Next(6)), top + p, RandomTurn());
            }
            Decor(VoxelProps.Bench(), top + new Vector3(3f, 0, 7f));
            Decor(VoxelProps.Bench(), top + new Vector3(-7f, 0, -3f), Quaternion.Euler(0, 90, 0));
            Streetlamp(bx, by);
        }

        void BuildDesert(Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * LotGroundY;
            float paint = LotGroundY + 0.005f;
            for (int i = 0; i < 6; i++)                                   // darker sand patches
            {
                var p = c + RandomInLot(20f);
                float s = Mathf.Lerp(1.5f, 4f, (float)_rng.NextDouble());
                Voxel.AddTop(ground, p.x - s, p.z - s * 0.7f, p.x + s, p.z + s * 0.7f, paint, Palette.SandDark);
            }
            // Wind-rippled dune fields: bands of pale sand inside an oval.
            int fields = _rng.Next(1, 4);
            for (int f = 0; f < fields; f++)
            {
                var p = c + RandomInLot(14f);
                float rx = Mathf.Lerp(5f, 9f, (float)_rng.NextDouble()), rz = Mathf.Lerp(3f, 6f, (float)_rng.NextDouble());
                for (float z = -rz; z <= rz; z += 1.1f)
                {
                    float half = rx * Mathf.Sqrt(Mathf.Max(0f, 1f - z * z / (rz * rz)));
                    if (half > 0.5f)
                        Voxel.AddTop(ground, p.x - half, p.z + z, p.x + half, p.z + z + 0.45f, paint + 0.002f, Palette.SandLight);
                }
            }
            // Old tyre tracks crossing the lot.
            if (_rng.NextDouble() < 0.6)
            {
                bool alongX = _rng.NextDouble() < 0.5;
                float off = Mathf.Lerp(-15f, 15f, (float)_rng.NextDouble());
                foreach (float lane in new[] { off, off + 1.6f })
                    if (alongX) Voxel.AddTop(ground, c.x - 23f, c.z + lane, c.x + 23f, c.z + lane + 0.3f, paint + 0.003f, Palette.SandDark);
                    else Voxel.AddTop(ground, c.x + lane, c.z - 23f, c.x + lane + 0.3f, c.z + 23f, paint + 0.003f, Palette.SandDark);
            }
            int mesas = _rng.Next(0, 3);
            for (int i = 0; i < mesas; i++)
                Solid(VoxelProps.Mesa(_rng.Next(0, 8)), top + RandomInLot(12f), RandomTurn());
            double landmark = _rng.NextDouble();
            if (landmark < 0.25)
                Solid(VoxelProps.Shack(_rng.Next(2)), top + RandomInLot(11f), RandomTurn());
            else if (landmark < 0.4)
                Solid(VoxelProps.PumpJack(), top + RandomInLot(12f), RandomTurn());
            else if (landmark < 0.6)
                Solid(VoxelProps.Wreck(_rng.Next(2)), top + RandomInLot(16f), Quaternion.Euler(0f, _rng.Next(360), 0f));
            if (_rng.NextDouble() < 0.2)
            {
                // A billboard by the road, facing it.
                var q = Quadrants[_rng.Next(4)];
                var board = Decor(VoxelProps.Billboard(_rng.Next(5)), top + new Vector3(q.x * 19f, 0f, q.z * 21.5f), Quaternion.LookRotation(new Vector3(0f, 0f, q.z)));
                if (board != null)
                    _billboards.Add(board.transform);
            }
            int cacti = _rng.Next(4, 9);
            for (int i = 0; i < cacti; i++)
                Decor(VoxelProps.Cactus(_rng.Next(0, 6)), top + RandomInLot(21f), RandomTurn());
            int scrub = _rng.Next(5, 11);
            for (int i = 0; i < scrub; i++)
                Decor(VoxelProps.Scrub(_rng.Next(0, 6)), top + RandomInLot(22f), RandomTurn());
            int rocks = _rng.Next(2, 6);
            for (int i = 0; i < rocks; i++)
                Decor(VoxelProps.DesertRock(_rng.Next(0, 5)), top + RandomInLot(21f), RandomTurn());
        }

        /// <summary>
        /// Where a green block meets the desert, the grass dries out toward it: a strip
        /// of pale sand at the edge, then dry grass, in uneven lengths so the line
        /// between the two isn't a ruler-straight cut.
        /// </summary>
        void DesertFringe(int bx, int by, Vector3 c, MeshBuilder ground, float y)
        {
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = bx + dx, nz = by + dz;
                if (nx < 0 || nz < 0 || nx >= BlocksPerSide || nz >= BlocksPerSide || _districts[nx, nz] != District.Desert)
                    continue;
                var outward = new Vector3(dx, 0f, dz);
                var along = new Vector3(dz, 0f, dx);
                const float edge = Lot / 2f - 1.6f;
                for (float t = -edge; t < edge; t += 4f)
                {
                    float sand = Mathf.Lerp(2f, 5f, (float)_rng.NextDouble());
                    float dry = sand + Mathf.Lerp(3f, 8f, (float)_rng.NextDouble());
                    Strip(ground, c, outward, along, edge - sand, edge, t, t + 4f, y + 0.004f, Color.Lerp(Palette.Sand, Palette.DryGrass, 0.25f));
                    Strip(ground, c, outward, along, edge - dry, edge - sand, t, t + 4f, y + 0.002f, Palette.DryGrass);
                }
            }
        }

        static void Strip(MeshBuilder mb, Vector3 c, Vector3 outward, Vector3 along, float in0, float in1, float a0, float a1, float y, Color color)
        {
            var p0 = c + outward * in0 + along * a0;
            var p1 = c + outward * in1 + along * a1;
            Voxel.AddTop(mb, Mathf.Min(p0.x, p1.x), Mathf.Min(p0.z, p1.z), Mathf.Max(p0.x, p1.x), Mathf.Max(p0.z, p1.z), y, color);
        }

        void BuildFarm(Vector3 c, MeshBuilder ground)
        {
            var top = c + Vector3.up * LotGroundY;
            // Barn and silo in one corner; crop rows across the rest of the field.
            var corner = Quadrants[_rng.Next(4)];
            var barnRot = FaceRoad(corner, _rng.NextDouble() < 0.5);
            Solid(VoxelProps.Barn(), top + corner * 11f, barnRot);
            Solid(VoxelProps.Silo(), top + corner * 11f + barnRot * new Vector3(6.5f, 0, -3f), Quaternion.identity);
            Decor(VoxelProps.HayBale(), top + corner * 11f + barnRot * new Vector3(-5.5f, 0, 6f), RandomTurn());
            var cropColor = _rng.NextDouble() < 0.5 ? Palette.Crop : Palette.Wheat;
            bool rowsAlongX = _rng.NextDouble() < 0.5;
            for (float r = -21.5f; r < 21.5f; r += 1.6f)
            {
                // Skip the part of the field the farmyard occupies.
                float from = -21.5f, to = 21.5f;
                float cornerAcross = rowsAlongX ? corner.z : corner.x;
                if (Mathf.Sign(r) == cornerAcross)
                {
                    float cornerAlong = rowsAlongX ? corner.x : corner.z;
                    if (cornerAlong < 0) from = 1f; else to = -1f;
                }
                if (rowsAlongX)
                    Voxel.AddBox(ground, MinMax(new Vector3(c.x + from, 0, c.z + r), new Vector3(c.x + to, 0.32f, c.z + r + 0.8f)), cropColor);
                else
                    Voxel.AddBox(ground, MinMax(new Vector3(c.x + r, 0, c.z + from), new Vector3(c.x + r + 0.8f, 0.32f, c.z + to)), cropColor);
            }
            if (_rng.NextDouble() < 0.5)
                Decor(VoxelArt.Tree(_rng.Next(4)), top + new Vector3(-corner.x, 0, -corner.z) * 21f);
        }

        Vector3 RandomInLot(float half) =>
            new(Mathf.Lerp(-half, half, (float)_rng.NextDouble()), 0f, Mathf.Lerp(-half, half, (float)_rng.NextDouble()));

        Quaternion RandomTurn() => Quaternion.Euler(0f, _rng.Next(4) * 90f, 0f);

        /// <summary>A streetlamp on the lot's corner by its south-west intersection, arm over the road.</summary>
        void Streetlamp(int bx, int by)
        {
            var crossing = TileCenter(new Vector2Int(bx * Block, by * Block));
            var foot = crossing + new Vector3(TileSize / 2f + 0.8f, Curb, TileSize / 2f + 0.8f);
            var rot = Quaternion.LookRotation(new Vector3(-1f, 0f, -1f));
            Decor(VoxelArt.StreetLamp(), foot + rot * new Vector3(0f, 0f, VoxelArt.LampPoleOffset), rot);
            _lampLights.Add(foot + rot * VoxelArt.LampHeadOffset + Vector3.down * 0.4f);
        }

        // --- Placing models ---

        readonly List<Transform> _billboards = new();
        /// <summary>The roadside billboards (they can be knocked down).</summary>
        public IReadOnlyList<Transform> Billboards => _billboards;

        MeshRenderer Decor((Mesh mesh, Material[] mats) model, Vector3 pos, Quaternion? rotation = null)
        {
            var go = new GameObject(model.mesh.name);
            go.transform.SetParent(_root.transform, false);
            go.transform.SetPositionAndRotation(pos, rotation ?? RandomTurn());
            go.AddComponent<MeshFilter>().sharedMesh = model.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = model.mats;
            // Nothing is built across the railway.
            var b = r.bounds;
            if (HasRail && b.min.z < RailZ + RailClear && b.max.z > RailZ - RailClear)
            {
                DestroyImmediate(go);
                return null;
            }
            // Remembered, so things placed later (stunt hoops...) don't end up with a tree or a cactus through them.
            if (b.size.y > 0.6f)
                _scenery.Add((new Vector3(pos.x, 0f, pos.z), Mathf.Max(b.extents.x, b.extents.z), go));
            return r;
        }

        readonly List<(Vector3 pos, float radius, GameObject go)> _scenery = new();

        /// <summary>Takes away the trees, cacti and rocks standing within radius of p (something is being built there).</summary>
        public int ClearScenery(Vector3 p, float radius)
        {
            int cleared = 0;
            for (int i = _scenery.Count - 1; i >= 0; i--)
            {
                float dx = _scenery[i].pos.x - p.x, dz = _scenery[i].pos.z - p.z;
                if (dx * dx + dz * dz > radius * radius)
                    continue;
                if (_scenery[i].go != null)
                    Destroy(_scenery[i].go);
                _scenery.RemoveAt(i);
                cleared++;
            }
            return cleared;
        }

        /// <summary>Is any tree, cactus, lamp, sign or building within clearance of p? (Most scenery has no collider.)</summary>
        public bool NearScenery(Vector3 p, float clearance)
        {
            foreach (var (pos, radius, _) in _scenery)
            {
                float dx = pos.x - p.x, dz = pos.z - p.z, r = radius + clearance;
                if (dx * dx + dz * dz < r * r)
                    return true;
            }
            return false;
        }

        /// <summary>A model you can crash into: gets a box collider that also drives the camera fade.</summary>
        void Solid((Mesh mesh, Material[] mats) model, Vector3 pos, Quaternion rotation)
        {
            var r = Decor(model, pos, rotation);
            if (r == null)
                return;                                       // it was on the railway
            var box = r.gameObject.AddComponent<BoxCollider>();      // sized from the mesh automatically
            box.gameObject.layer = WallLayer;
            _colliderRenderers[box] = new List<MeshRenderer> { r };
            _solids.Add(box);
        }

        void BuildNavigation()
        {
            _navSize = Mathf.CeilToInt(MapSize / NavCell);
            _paths = new GridPathfinder(_navSize);
            for (int z = 0; z < _navSize; z++)
            for (int x = 0; x < _navSize; x++)
            {
                var p = new Vector3((x + 0.5f) * NavCell, 0f, (z + 0.5f) * NavCell);
                if (IsWater(p))
                    _paths.SetSolid(new Vector2Int(x, z), true);
            }
            foreach (var c in _solids)
            {
                // Mark every cell under the obstacle (plus a little clearance) as blocked.
                var b = c.bounds;
                var lo = NavCellOf(b.min - Vector3.one * 1f);
                var hi = NavCellOf(b.max + Vector3.one * 1f);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                    _paths.SetSolid(new Vector2Int(x, z), true);
            }
        }

        void AddMesh(string name, MeshBuilder mb, bool castShadows)
        {
            var (mesh, mats) = mb.Commit(name);
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Bounds MinMax(Vector3 min, Vector3 max)
        {
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }
    }
}

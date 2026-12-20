using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Slalom: five big cones down the white line of a quiet straight street - and, for boats, five buoys down
    /// the middle of a stretch of river. Start at either end and pass every one on the other side from the
    /// last, in order, without touching any, and it pays; do it fast and it pays more. Touch one and it goes
    /// flying (it is stood back up later) and the run is off. Nothing here is solid. Where the courses are
    /// comes from the map seed.
    /// </summary>
    public class Slalom : MonoBehaviour
    {
        public const int Marks = 5, Bonus = 150, FastBonus = 50;
        public const float RoadGap = 10f, WaterGap = 14f, RoadFast = 3.6f, WaterFast = 6.5f, MinSpeed = 7f, Timeout = 15f, ColdFor = 40f, StandsUpAfter = 8f, StandsUpClear = 12f;

        class Mark
        {
            public Transform T;
            public Vector3 At, Velocity, Spin;
            public float DownFor = -1f;         // < 0: standing
        }

        class Course
        {
            public Vector3 At, Along, Side;
            public bool Water;
            public float Gap, LastAlong = float.NaN, Started, ColdUntil;
            public readonly List<Mark> Marks = new();
            public int Count, LastIndex, Dir;
            public float LastSide;
        }

        readonly List<Course> _courses = new();
        World _world;
        Car _lastCar;
        int _teleports;

        public int Count => _courses.Count;
        public int Completed { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var c in _courses) yield return c.At; } }
        public Vector3 Position(int i) => _courses[i].At;
        public Vector3 Direction(int i) => _courses[i].Along;
        public bool OnWater(int i) => _courses[i].Water;
        public Vector3 MarkAt(int course, int mark) => _courses[course].Marks[mark].At;
        public bool Standing(int course, int mark) => _courses[course].Marks[mark].DownFor < 0f;
        /// <summary>How many marks of course i the player has passed in the run under way.</summary>
        public int Passed(int i) => _courses[i].Count;

        /// <summary>The player is two marks into a course (which one).</summary>
        public event System.Action<int> Under;
        /// <summary>A course is done: was it the river one, how long it took, and was that fast.</summary>
        public event System.Action<bool, float, bool> Done;
        /// <summary>The player has knocked a mark over.</summary>
        public event System.Action Knocked;

        /// <summary>Where mark k of a course stands: in a line along it, the middle one at its middle.</summary>
        public static Vector3 MarkAt(Vector3 at, Vector3 along, float gap, int k) => at + along * ((k - (Marks - 1) * 0.5f) * gap);

        /// <summary>
        /// Is passing mark index on this side the next right move? count: marks passed so far; last/lastSide: the one
        /// before and which side it was passed on; dir: +1 up the line, -1 down it.
        /// </summary>
        public static bool NextIs(int count, int last, float lastSide, int dir, int index, float side) =>
            count == 0 ? index == 0 || index == Marks - 1 : index == last + dir && side == -lastSide;

        /// <summary>
        /// Where the courses are: one down the middle of a straight street that is not downtown (the middle tile of a
        /// block, a straight tile each side of it), and one down the middle of a straight reach of open water; both
        /// far from the start and from everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, bool water)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x51A10B);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var roads = new List<(Vector2Int t, bool eastWest)>();
            var waters = new List<(Vector2Int t, bool eastWest)>();
            for (int y = 3; y < World.MapTiles - 3; y++)
                for (int x = 3; x < World.MapTiles - 3; x++)
                {
                    var t = new Vector2Int(x, y);
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 24f) || Vector3.Distance(c, start) < 90f || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 44f))
                        continue;
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest != northSouth && (eastWest ? x : y) % World.Block == World.Block / 2 && world.TileAt(t) == Tile.Road)
                    {
                        var step = eastWest ? Vector2Int.right : Vector2Int.up;
                        var across = eastWest ? Vector3.forward : Vector3.right;
                        if (world.TileAt(t + step) == Tile.Road && world.TileAt(t - step) == Tile.Road && !world.IsBridge(t) && !world.IsBridge(t + step) && !world.IsBridge(t - step)
                            && world.DistrictAt(c + across * 20f) is not (District.Downtown or District.Water) && world.DistrictAt(c - across * 20f) is not (District.Downtown or District.Water))
                            roads.Add((t, eastWest));
                    }
                    else if (world.TileAt(t) == Tile.Water)
                        foreach (bool ew in new[] { true, false })
                        {
                            // Open water for two tiles each way along the line, and a tile each side of it, the whole way.
                            var step = ew ? Vector2Int.right : Vector2Int.up;
                            var side = ew ? Vector2Int.up : Vector2Int.right;
                            bool open = true;
                            for (int k = -2; k <= 2; k++)
                                foreach (int s in new[] { -1, 0, 1 })
                                    open &= world.TileAt(t + step * k + side * s) == Tile.Water && !world.IsBridge(t + step * k + side * s);
                            if (open)
                                waters.Add((t, ew));
                        }
                }
            var spots = new List<(Vector3, Vector3, bool)>();
            if (roads.Count > 0)
            {
                var (t, ew) = roads[rng.Next(roads.Count)];
                spots.Add((World.TileCenter(t), ew ? Vector3.right : Vector3.forward, false));
            }
            if (waters.Count > 0)
            {
                var (t, ew) = waters[rng.Next(waters.Count)];
                spots.Add((World.TileCenter(t), ew ? Vector3.right : Vector3.forward, true));
            }
            for (int i = 0; i < spots.Count; i++)
                spots[i] = (new Vector3(spots[i].Item1.x, 0f, spots[i].Item1.z), spots[i].Item2, spots[i].Item3);
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _world = world;
            var orange = Materials.For(Palette.Hex("FF7A1A"));
            var white = Materials.For(Palette.White);
            var red = Materials.For(Palette.Hex("E2483C"));
            var dark = Materials.For(Palette.Hex("2A2D34"));
            foreach (var (at, along, water) in Place(world, seed, start, avoid))
            {
                var c = new Course { At = at, Along = along, Side = Vector3.Cross(Vector3.up, along), Water = water, Gap = water ? WaterGap : RoadGap };
                for (int k = 0; k < Marks; k++)
                {
                    var m = new Mark { At = MarkAt(at, along, c.Gap, k) };
                    m.T = new GameObject(water ? "SlalomBuoy" : "SlalomCone").transform;
                    m.T.SetParent(transform, false);
                    m.T.position = m.At;
                    if (water)
                    {
                        // A fat red float with a white band and a little mast.
                        Part(m.T, PrimitiveType.Sphere, new Vector3(0f, 0.3f, 0f), new Vector3(1.7f, 1.3f, 1.7f), red);
                        Part(m.T, PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(1.74f, 0.12f, 1.74f), white);
                        Part(m.T, PrimitiveType.Cylinder, new Vector3(0f, 1.5f, 0f), new Vector3(0.12f, 0.7f, 0.12f), dark);
                        Part(m.T, PrimitiveType.Sphere, new Vector3(0f, 2.25f, 0f), new Vector3(0.4f, 0.4f, 0.4f), white);
                    }
                    else
                    {
                        // A big road cone: a black foot and three orange tiers with a white band.
                        Part(m.T, PrimitiveType.Cube, new Vector3(0f, 0.06f, 0f), new Vector3(1.1f, 0.12f, 1.1f), dark);
                        Part(m.T, PrimitiveType.Cylinder, new Vector3(0f, 0.4f, 0f), new Vector3(0.85f, 0.3f, 0.85f), orange);
                        Part(m.T, PrimitiveType.Cylinder, new Vector3(0f, 0.95f, 0f), new Vector3(0.6f, 0.26f, 0.6f), white);
                        Part(m.T, PrimitiveType.Cylinder, new Vector3(0f, 1.45f, 0f), new Vector3(0.36f, 0.26f, 0.36f), orange);
                    }
                    c.Marks.Add(m);
                }
                _courses.Add(c);
            }
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Off(Course c)
        {
            c.Count = 0;
            c.Dir = 0;
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            bool jumped = car != _lastCar || car != null && car.TeleportCount != _teleports;
            _lastCar = car;
            _teleports = car != null ? car.TeleportCount : 0;
            foreach (var c in _courses)
            {
                float away = where.HasValue ? new Vector2(where.Value.x - c.At.x, where.Value.z - c.At.z).magnitude : float.MaxValue;
                // The marks: bobbing (buoys), flying (knocked), or put back when nobody is near.
                foreach (var m in c.Marks)
                {
                    if (m.DownFor < 0f)
                    {
                        if (c.Water && away < 150f)
                            m.T.position = m.At + Vector3.up * (Mathf.Sin(Time.time * 1.6f + m.At.x) * 0.12f - 0.1f);
                        continue;
                    }
                    m.DownFor += dt;
                    if (m.DownFor < 2.5f)
                    {
                        m.Velocity += Vector3.down * (20f * dt);
                        var p = m.T.position + m.Velocity * dt;
                        if (p.y < 0.3f)
                        {
                            p.y = 0.3f;
                            m.Velocity = new Vector3(m.Velocity.x * 0.5f, 0f, m.Velocity.z * 0.5f);
                        }
                        else
                            m.T.Rotate(m.Spin * dt, Space.Self);
                        m.T.position = p;
                    }
                    // (Put back soon, as long as the car is not on top of it: a course with a cone missing cannot be won,
                    // and a player who clipped one wants to turn round and try again, not drive off and wait.)
                    if (m.DownFor > StandsUpAfter && (car == null || new Vector2(car.transform.position.x - m.At.x, car.transform.position.z - m.At.z).sqrMagnitude > StandsUpClear * StandsUpClear))
                    {
                        m.DownFor = -1f;
                        m.T.SetPositionAndRotation(m.At, Quaternion.identity);
                    }
                }
                bool onIt = car != null && !car.Flying && !car.Hidden && car.Altitude < 1.2f && (c.Water ? _world.IsWater(car.transform.position) : !car.IsBoatHull && !_world.IsWater(car.transform.position));
                if (!onIt || jumped)
                {
                    Off(c);
                    c.LastAlong = float.NaN;
                    continue;
                }
                var rel = car.transform.position - c.At;
                float along = Vector3.Dot(rel, c.Along), side = Vector3.Dot(rel, c.Side);
                float half = (Marks - 1) * 0.5f * c.Gap;
                if (Mathf.Abs(side) > (c.Water ? 14f : 7.6f) || Mathf.Abs(along) > half + 14f || c.Count > 0 && Time.time - c.Started > Timeout)
                    Off(c);
                // Touching one sends it flying, and that run is off.
                for (int k = 0; k < c.Marks.Count; k++)
                {
                    var m = c.Marks[k];
                    if (m.DownFor >= 0f)
                        continue;
                    var local = car.transform.InverseTransformPoint(new Vector3(m.At.x, car.transform.position.y, m.At.z));
                    if (Mathf.Abs(local.x) > car.Size.extents.x + 0.45f || Mathf.Abs(local.z) > car.Size.extents.z + 0.45f)
                        continue;
                    m.DownFor = 0f;
                    m.Velocity = new Vector3(car.Velocity.x, 0f, car.Velocity.z) * 0.7f + Vector3.up * (c.Water ? 4f : 7f);
                    m.Spin = new Vector3(300f, 120f, 240f);
                    Sound.Play(c.Water ? Sfx.Splash : Sfx.Thud, m.At, 0.7f, 1.3f);
                    Off(c);
                    Knocked?.Invoke();
                }
                // Past one: on the right side, in the right order?
                if (!float.IsNaN(c.LastAlong) && car.Speed >= MinSpeed && Time.time >= c.ColdUntil)
                    for (int k = 0; k < c.Marks.Count; k++)
                    {
                        float at = (k - (Marks - 1) * 0.5f) * c.Gap;
                        if (c.LastAlong < at == along < at || c.Marks[k].DownFor >= 0f)
                            continue;
                        float s = Mathf.Sign(side);
                        if (NextIs(c.Count, c.LastIndex, c.LastSide, c.Dir, k, s))
                        {
                            if (c.Count == 0)
                            {
                                c.Dir = k == 0 ? 1 : -1;
                                c.Started = Time.time;
                            }
                            c.Count++;
                            c.LastIndex = k;
                            c.LastSide = s;
                            if (c.Count == 2)
                                Under?.Invoke(_courses.IndexOf(c));
                            if (c.Count == Marks)
                            {
                                float took = Time.time - c.Started;
                                Completed++;
                                c.ColdUntil = Time.time + ColdFor;
                                Off(c);
                                Sound.Play(Sfx.Quest, null, 0.6f, 1.2f);
                                Done?.Invoke(c.Water, took, took <= (c.Water ? WaterFast : RoadFast));
                            }
                        }
                        else
                        {
                            // Wrong side or out of turn: start again (from here, if this is an end one).
                            Off(c);
                            if (NextIs(0, 0, 0f, 0, k, s))
                            {
                                c.Dir = k == 0 ? 1 : -1;
                                c.Started = Time.time;
                                c.Count = 1;
                                c.LastIndex = k;
                                c.LastSide = s;
                            }
                        }
                    }
                c.LastAlong = along;
            }
        }
    }
}

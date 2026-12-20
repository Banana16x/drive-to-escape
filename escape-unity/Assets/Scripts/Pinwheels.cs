using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The pinwheels: a row of six giant garden pinwheels on tall poles along the verge of a suburban street,
    /// each a different colour. They stand still until the player's car rushes past close by - then the wind
    /// of it sets them whirling, faster for a faster car, and they run down again over a few seconds. Set
    /// all six spinning in one pass for a prize. Nothing here is solid. Which street, and which side of it,
    /// comes from the map seed.
    /// </summary>
    public class Pinwheels : MonoBehaviour
    {
        public const int Count = 6, AllBonus = 50;
        public const float Out = 8.6f, Gap = 7.5f, Wind = 8.5f, MinSpeed = 12f, TopSpin = 1300f, RunsDown = 4f, Spinning = 250f, Window = 5f, PaysEvery = 30f, Pole = 5f,
            KeepClear = 40f, FromStart = 100f;

        static readonly Color[] Colours =
        {
            Palette.Hex("E8323C"), Palette.Hex("FF8A1E"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("2F8FD8"), Palette.Hex("9B4FE0"),
        };

        Vector3 _at, _along, _side;
        readonly Transform[] _wheels = new Transform[Count];
        readonly float[] _spin = new float[Count], _setAt = new float[Count];
        float _ready, _lastAll = -99f;

        public bool Exists { get; private set; }
        /// <summary>The middle of the street beside the row, the way the street runs, and the way from it to the row.</summary>
        public Vector3 Position => _at;
        public Vector3 Along => _along;
        public Vector3 Side => _side;
        public Vector3 WheelSpot(int i) => SpotAt(_at, _along, _side, i);
        /// <summary>How fast pinwheel i is turning (degrees a second).</summary>
        public float Spin(int i) => _spin[i];
        public int Turning { get { int n = 0; foreach (float s in _spin) if (s >= Spinning) n++; return n; } }

        /// <summary>All six are spinning from the one pass (true: this one pays).</summary>
        public event System.Action<bool> AllSpinning;

        /// <summary>
        /// Where pinwheel i stands: in a row along the street, on the strip of verge between the kerb and the line people
        /// walk along - and spaced so that the driveways of the houses fall between poles.
        /// </summary>
        public static Vector3 SpotAt(Vector3 street, Vector3 along, Vector3 side, int i) => street + side * Out + along * ((i - (Count - 1) * 0.5f) * Gap);

        /// <summary>Does a car this far from a pinwheel, going this fast, set it spinning?</summary>
        public static bool Catches(float distance, float speed) => distance <= Wind && speed >= MinSpeed;

        /// <summary>How fast (degrees a second) the wind of a car going this fast spins one.</summary>
        public static float SpinFor(float speed) => Mathf.Min(TopSpin, speed * 50f);

        /// <summary>How fast one that was spinning this fast is turning, this long after.</summary>
        public static float RunDown(float spin, float seconds) => spin * Mathf.Exp(-seconds / RunsDown);

        /// <summary>Were they all set going within the window - the one pass?</summary>
        public static bool OnePass(IReadOnlyList<float> setAt, float now)
        {
            foreach (float t in setAt)
                if (now - t > Window)
                    return false;
            return true;
        }

        /// <summary>
        /// Which street: half-way along a straight suburban street (suburb both sides, not a bridge, not by the
        /// railway or the water), the whole row on clear verge, far from the start and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along, out Vector3 side)
        {
            var rng = new System.Random(seed ^ 0x9124EE);
            at = default;
            along = Vector3.right;
            side = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    if (world.TileAt(t) == Tile.Road && !world.IsBridge(t))
                        tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            foreach (var t in tiles)
            {
                var c = World.TileCenter(t);
                c.y = 0f;
                bool eastWest = t.y % World.Block == 0;
                var a = eastWest ? Vector3.right : Vector3.forward;
                var across = eastWest ? Vector3.forward : Vector3.right;
                float first = rng.Next(2) == 0 ? 1f : -1f;
                if (world.DistrictAt(c + across * 14f) != District.Suburb || world.DistrictAt(c - across * 14f) != District.Suburb || world.NearRail(c, 24f) || world.IsWater(c, 20f)
                    || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                foreach (float k in new[] { first, -first })
                {
                    var s = across * k;
                    bool clear = true;
                    for (int i = 0; i < Count && clear; i++)
                    {
                        var p = SpotAt(c, a, s, i);
                        clear = world.TileAt(World.TileOf(p)) == Tile.Lot && world.DistrictAt(p) == District.Suburb && !World.IsBlocked(p, 1.5f);
                    }
                    if (!clear)
                        continue;
                    at = c;
                    along = a;
                    side = s;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _along, out _side))
                return;
            var pole = Materials.For(Palette.Hex("F7F3E8"));
            var hub = Materials.For(Palette.Hex("23262E"));
            for (int i = 0; i < Count; i++)
            {
                var p = WheelSpot(i);
                world.ClearScenery(p, 1.6f);
                var root = new GameObject("Pinwheel").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(p + Vector3.up * World.Curb, Quaternion.LookRotation(-_side));      // facing the street
                Part(root, PrimitiveType.Cube, new Vector3(0f, Pole * 0.5f, 0f), new Vector3(0.16f, Pole, 0.16f), pole, Quaternion.identity);
                // The wheel: four vanes round a hub, each a kite shape in its colour with a paler tip, turning about the way it faces.
                var wheel = new GameObject("Wheel").transform;
                wheel.SetParent(root, false);
                wheel.localPosition = new Vector3(0f, Pole, 0.25f);
                var bright = Materials.For(Colours[i]);
                var pale = Materials.For(Color.Lerp(Colours[i], Palette.White, 0.55f));
                for (int v = 0; v < 4; v++)
                {
                    var q = Quaternion.Euler(0f, 0f, v * 90f);
                    Part(wheel, PrimitiveType.Cube, q * new Vector3(0.45f, 0.45f, 0f), new Vector3(1.25f, 0.55f, 0.06f), bright, q * Quaternion.Euler(0f, 0f, 45f));
                    Part(wheel, PrimitiveType.Cube, q * new Vector3(0.95f, 0.5f, 0.03f), new Vector3(0.5f, 0.3f, 0.06f), pale, q * Quaternion.Euler(0f, 0f, 20f));
                }
                Part(wheel, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.06f), Vector3.one * 0.32f, hub, Quaternion.identity);
                wheel.localRotation = Quaternion.Euler(0f, 0f, i * 23f);
                wheel.localScale = Vector3.one * 1.5f;      // (big enough to be seen turning from the air)
                _wheels[i] = wheel;
                _setAt[i] = -99f;
            }
            Exists = true;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The run is over: every one of them still.</summary>
        public void Clear()
        {
            for (int i = 0; i < Count; i++)
            {
                _spin[i] = 0f;
                _setAt[i] = -99f;
            }
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            bool near = where.HasValue && Flat(where.Value - _at).sqrMagnitude < 150f * 150f;
            bool blowing = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.InCannonFlight;
            bool fresh = false;
            for (int i = 0; i < Count; i++)
            {
                // The wind of the car going by: it sets this one whirling (or faster than it was).
                if (blowing && Catches(Flat(car.transform.position - WheelSpot(i)).magnitude, car.Speed))
                {
                    bool was = _spin[i] >= Spinning && Time.time - _setAt[i] <= Window;
                    _spin[i] = Mathf.Max(_spin[i], SpinFor(car.Speed));
                    if (!was)
                    {
                        _setAt[i] = Time.time;
                        fresh = true;
                        Sound.Play(Sfx.Whoosh, WheelSpot(i) + Vector3.up * Pole, 0.5f, 1.2f + i * 0.12f);
                    }
                }
                else
                    _spin[i] = RunDown(_spin[i], dt);
                if (near && _spin[i] > 1f)
                    _wheels[i].Rotate(0f, 0f, _spin[i] * dt, Space.Self);
            }
            // The last of the six set going, and the first still spinning from the same pass: all six at once.
            if (!fresh || Turning < Count || !OnePass(_setAt, Time.time) || Time.time - _lastAll < Window + 1f)
                return;
            _lastAll = Time.time;
            bool pays = Time.time >= _ready;
            if (pays)
                _ready = Time.time + PaysEvery;
            // (So that the same six are not counted again as they run down.)
            for (int i = 0; i < Count; i++)
                _setAt[i] = Time.time - Window * 0.5f;
            AllSpinning?.Invoke(pays);
        }
    }
}

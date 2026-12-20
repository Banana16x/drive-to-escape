using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The light-up floor: nine big glass tiles, three by three, each as big as a car, set in the grass of a park. Drive on to it and
    /// it wakes: a few tiles light up one after another - each next to the last - and then it is the car's
    /// turn to drive over the same tiles in the same order. Get it right and the next pattern is one tile
    /// longer and worth more; put a wheel on the wrong tile, or dither, and it is over. After the longest
    /// pattern, or a mistake, the floor rests a while. Nothing here is solid. Which park comes from the map
    /// seed; the patterns are chance.
    /// </summary>
    public class LightFloor : MonoBehaviour
    {
        public const int Side = 3, Tiles = Side * Side, FirstLength = 3, LastLength = 6, PerLevel = 20;
        public const float TileSize = 5f, Pitch = 5.5f, Inset = 0.6f, ShowOn = 0.5f, ShowOff = 0.18f, StepTime = 7f, Between = 1f, Rests = 30f, QuietRest = 5f, LeavesAt = 19f, KeepClear = 19f;

        enum State { Idle, Showing, Playing, Pause }

        static readonly Color[] Hues =
        {
            Palette.Hex("E8323C"), Palette.Hex("FF8A1E"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("2FD8C8"), Palette.Hex("2F8FD8"), Palette.Hex("4B4FD8"), Palette.Hex("9B4FE0"),
            Palette.Hex("FF4FE0"),
        };

        Vector3 _at;
        readonly MeshRenderer[] _tiles = new MeshRenderer[Tiles];
        Material[] _dim, _lit;
        Material _wrong;
        readonly List<int> _pattern = new();
        State _state;
        int _length = FirstLength, _step, _onTile = -1;
        float _t, _restUntil = -99f;
        readonly float[] _glow = new float[Tiles];

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>A game is on (showing a pattern or waiting for the car to drive it).</summary>
        public bool Awake_ => _state != State.Idle;
        /// <summary>It is the car's turn.</summary>
        public bool YourTurn => _state == State.Playing;
        /// <summary>The pattern being played (tile numbers 0-8, row by row).</summary>
        public IReadOnlyList<int> Pattern => _pattern;
        public int Stepped => _step;
        public int Length => _length;
        public bool Resting => Time.time < _restUntil;
        /// <summary>How far the corners of the floor (frame and all) are from its middle.</summary>
        public static float Reach => (Pitch * 1.5f + 0.25f) * 1.4143f;
        public Vector3 TileSpot(int i) => TileAt(_at, i);

        /// <summary>The floor has woken and is showing its first pattern.</summary>
        public event System.Action Started;
        /// <summary>A pattern has been driven right: how long it was, and what it pays.</summary>
        public event System.Action<int, int> Cleared;
        /// <summary>The game is over: by a wrong tile (first true), by leaving the floor - driving off, getting out, being thrown (second true) - or by taking too long (both false).</summary>
        public event System.Action<bool, bool> Failed;

        /// <summary>Where the middle of tile i (0-8, row by row) is.</summary>
        public static Vector3 TileAt(Vector3 at, int i) => at + new Vector3((i % Side - 1) * Pitch, 0f, (i / Side - 1) * Pitch);

        /// <summary>Which tile a point is on (well on: not within Inset of its edge) - or -1.</summary>
        public static int TileUnder(Vector3 at, Vector3 p)
        {
            for (int i = 0; i < Tiles; i++)
            {
                var c = TileAt(at, i);
                if (Mathf.Abs(p.x - c.x) < TileSize * 0.5f - Inset && Mathf.Abs(p.z - c.z) < TileSize * 0.5f - Inset)
                    return i;
            }
            return -1;
        }

        /// <summary>Are two tiles next to each other (side by side or corner to corner)?</summary>
        public static bool Neighbours(int a, int b) => a != b && Mathf.Abs(a % Side - b % Side) <= 1 && Mathf.Abs(a / Side - b / Side) <= 1;

        /// <summary>What driving a pattern this long pays.</summary>
        public static int PrizeFor(int length) => PerLevel * Mathf.Clamp(length - FirstLength + 1, 1, LastLength - FirstLength + 1);

        /// <summary>
        /// A pattern this long: every tile next to the one before it, never straight back to the one before that (so
        /// the car can drive it without crossing a tile out of turn). pick(n) chooses a number from 0 to n-1.
        /// </summary>
        public static List<int> MakePattern(int length, System.Func<int, int> pick)
        {
            var p = new List<int> { pick(Tiles) };
            var next = new List<int>();
            while (p.Count < length)
            {
                next.Clear();
                for (int i = 0; i < Tiles; i++)
                    if (Neighbours(p[p.Count - 1], i) && (p.Count < 2 || i != p[p.Count - 2]))
                        next.Add(i);
                p.Add(next[pick(next.Count)]);
            }
            return p;
        }

        /// <summary>
        /// Where it lies: in a park - towards a corner or the middle of a side - on clear grass, away from the railway
        /// and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at)
        {
            var rng = new System.Random(seed ^ 0xF1002);
            at = default;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var parks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Park)
                        parks.Add(c);
                }
            for (int i = parks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (parks[i], parks[j]) = (parks[j], parks[i]);
            }
            var offsets = new[]
            {
                new Vector3(-12f, 0f, -12f), new Vector3(12f, 0f, -12f), new Vector3(-12f, 0f, 12f), new Vector3(12f, 0f, 12f),
                new Vector3(-13f, 0f, 0f), new Vector3(13f, 0f, 0f), new Vector3(0f, 0f, -13f), new Vector3(0f, 0f, 13f),
            };
            // (The corners first: there the floor is clear of the park's paths. The middle of a side only if no park has a corner free.)
            int[] firsts = new int[parks.Count];
            for (int i = 0; i < parks.Count; i++)
                firsts[i] = rng.Next(4);
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < parks.Count; i++)
            {
                var park = parks[i];
                for (int k = 0; k < 4; k++)
                {
                    var c = park + offsets[pass * 4 + (firsts[i] + k) % 4];
                    if (world.NearRail(c, 14f) || World.IsBlocked(c, Reach + 0.5f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park || world.TileAt(World.TileOf(c)) != Tile.Lot
                        || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < KeepClear))
                        continue;
                    at = c;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at))
                return;
            world.ClearScenery(_at, Reach + 2.5f);        // (out past the corners, and the trees that would hang over them)
            _dim = new Material[Tiles];
            _lit = new Material[Tiles];
            for (int i = 0; i < Tiles; i++)
            {
                _dim[i] = Materials.For(Color.Lerp(Hues[i], Palette.Hex("23262E"), 0.72f));
                _lit[i] = Materials.Emissive(Hues[i], 2.4f);
            }
            _wrong = Materials.Emissive(Palette.Hex("FF2020"), 3f);
            var root = new GameObject("LightFloor").transform;
            root.SetParent(transform, false);
            root.position = _at + Vector3.up * World.Curb;
            // A dark frame, and the nine tiles in it.
            Part(root, new Vector3(0f, 0.03f, 0f), new Vector3(Pitch * 3f + 0.5f, 0.04f, Pitch * 3f + 0.5f), Materials.For(Palette.Hex("15171C")));
            for (int i = 0; i < Tiles; i++)
            {
                var c = TileAt(Vector3.zero, i);
                _tiles[i] = Part(root, new Vector3(c.x, 0.07f, c.z), new Vector3(TileSize, 0.06f, TileSize), _dim[i]);
            }
            Exists = true;
        }

        static MeshRenderer Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Light(int i, float seconds, bool wrong = false)
        {
            _tiles[i].sharedMaterial = wrong ? _wrong : _lit[i];
            _glow[i] = seconds;
        }

        /// <summary>The game is over (or the run is): every tile dark, the floor asleep.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _state = State.Idle;
            _length = FirstLength;
            for (int i = 0; i < Tiles; i++)
            {
                _glow[i] = 0f;
                _tiles[i].sharedMaterial = _dim[i];
            }
        }

        void Fail(bool wrongTile, bool left = false)
        {
            _state = State.Idle;
            _length = FirstLength;
            _restUntil = Time.time + Rests;
            Sound.Play(Sfx.Thud, _at, 0.8f, 0.6f);
            Failed?.Invoke(wrongTile, left);
        }

        void Show(int length)
        {
            _pattern.Clear();
            _pattern.AddRange(MakePattern(length, n => Random.Range(0, n)));
            _state = State.Showing;
            _step = 0;
            _t = -0.5f;         // (a breath before the first tile)
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            // Tiles that were lit, going dark again.
            for (int i = 0; i < Tiles; i++)
                if (_glow[i] > 0f && (_glow[i] -= dt) <= 0f)
                    _tiles[i].sharedMaterial = _dim[i];
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull;
            float away = car != null ? Flat(car.transform.position - _at).magnitude : float.MaxValue;
            int under = driving && !car.Hopping && car.Altitude < 1f ? TileUnder(_at, car.transform.position) : -1;
            switch (_state)
            {
                case State.Idle:
                    // On to the floor, and it is rested: it wakes.
                    if (under < 0 || Resting)
                        break;
                    _length = FirstLength;
                    Show(_length);
                    Started?.Invoke();
                    break;
                case State.Showing:
                {
                    if (!driving || away > LeavesAt)
                    {
                        // (A car that only crossed the floor on its way somewhere else: no fuss, and it wakes again soon.)
                        if (_length == FirstLength)
                        {
                            Clear();
                            _restUntil = Time.time + QuietRest;
                        }
                        else
                            Fail(false, true);
                        break;
                    }
                    // One tile after another: on for a moment, off for a moment.
                    float before = _t;
                    _t += dt;
                    int k = Mathf.FloorToInt(_t / (ShowOn + ShowOff));
                    if (_t >= 0f && (before < 0f || k != Mathf.FloorToInt(before / (ShowOn + ShowOff))) && k < _pattern.Count)
                    {
                        Light(_pattern[k], ShowOn);
                        Sound.Play(Sfx.Note, TileAt(_at, _pattern[k]), 0.7f, Mathf.Pow(2f, _pattern[k] / 12f));
                    }
                    if (_t < _pattern.Count * (ShowOn + ShowOff))
                        break;
                    // The car's turn. (The tile it is standing on now does not count until it has left it and come back.)
                    _state = State.Playing;
                    _step = 0;
                    _t = 0f;
                    _onTile = under;
                    break;
                }
                case State.Playing:
                    _t += dt;
                    if (!driving || away > LeavesAt || _t > StepTime)
                    {
                        Fail(false, !driving || away > LeavesAt);
                        break;
                    }
                    if (under == _onTile || under < 0)
                    {
                        if (under < 0)
                            _onTile = -1;
                        break;
                    }
                    _onTile = under;
                    if (under != _pattern[_step])
                    {
                        // Before the first tile of the pattern has been reached, anything goes: it has to be driven to.
                        // (Nor does rolling back on to the tile just driven: it is the next one that matters.)
                        if (_step == 0 || under == _pattern[_step - 1])
                            break;
                        Light(under, 0.6f, true);
                        Fail(true);
                        break;
                    }
                    Light(under, 0.5f);
                    Sound.Play(Sfx.Note, TileAt(_at, under), 0.9f, Mathf.Pow(2f, under / 12f));
                    _step++;
                    _t = 0f;
                    if (_step < _pattern.Count)
                        break;
                    // Right! One longer next time - or, after the longest, a rest.
                    int prize = PrizeFor(_length);
                    Cleared?.Invoke(_length, prize);
                    if (_length >= LastLength)
                    {
                        _state = State.Idle;
                        _length = FirstLength;
                        _restUntil = Time.time + Rests;
                        for (int i = 0; i < Tiles; i++)
                            Light(i, 1.2f);
                        break;
                    }
                    _length++;
                    _state = State.Pause;
                    _t = 0f;
                    break;
                case State.Pause:
                    _t += dt;
                    if (!driving || away > LeavesAt)
                    {
                        Fail(false, true);
                        break;
                    }
                    if (_t >= Between)
                        Show(_length);
                    break;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The fruit machine: a giant one-armed bandit on a downtown pavement, three storeys of red cabinet with
    /// three reel windows facing the street and a lever on its side, set back from the kerb so that people
    /// walking the pavement pass in front of it. It is solid. Ram it and the lever comes
    /// down: the reels spin and stop one after another. Two alike pays a little, three alike pays well, three
    /// sevens is the jackpot - in points, only ever points. It gives three goes, then has to be left alone a
    /// while. Ramming it never hurts the car. Which street comes from the map seed; what the reels show is luck.
    /// </summary>
    public class FruitMachine : MonoBehaviour
    {
        public const int Symbols = 5, Seven = 4, Jackpot = 300, ThreeBonus = 120, TwoBonus = 20, Goes = 3;
        public const float Width = 4.6f, Depth = 2.2f, Height = 6.5f, Out = 12f, Touching = 0.9f, RamSpeed = 6f, Rearm = 0.9f, FirstStop = 1f, NextStop = 0.6f, Rests = 45f,
            KeepClear = 16f, FromStart = 100f;

        static readonly string[] Names = { "CHERRIES", "LEMONS", "BELLS", "DIAMONDS", "SEVENS" };

        Vector3 _at, _front, _along;
        readonly Transform[][] _faces = new Transform[3][];
        readonly int[] _result = new int[3], _showing = new int[3];
        Transform _lever;
        PlayerCar _boxOf;
        BoxCollider _box;
        float _rearm, _spin = -1f, _wasClosing, _flick, _spellEnds = -99f, _pulled = 99f;      // _spin: seconds since the lever was pulled (< 0: not spinning)
        int _goes;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way from the machine to the street it faces.</summary>
        public Vector3 Front => _front;
        public bool Spinning => _spin >= 0f;
        /// <summary>Goes left before it has to be left alone.</summary>
        public int GoesLeft => Time.time >= _spellEnds ? Goes : Mathf.Max(0, Goes - _goes);
        public int Pulls { get; private set; }

        /// <summary>The lever has been pulled (how many goes are left after this one).</summary>
        public event System.Action<int> Pulled;
        /// <summary>It has been rammed with no goes left.</summary>
        public event System.Action Refused;
        /// <summary>The reels have stopped: what they show, and what it pays.</summary>
        public event System.Action<int, int, int, int> Stopped;

        public static string NameOf(int symbol) => Names[Mathf.Clamp(symbol, 0, Symbols - 1)];

        /// <summary>What three reels showing these pay: three sevens the jackpot, three alike well, two alike a little.</summary>
        public static int PrizeFor(int a, int b, int c) =>
            a == b && b == c ? (a == Seven ? Jackpot : ThreeBonus) : a == b || b == c || a == c ? TwoBonus : 0;

        /// <summary>The symbol two or more of the reels show (-1 if all three differ).</summary>
        public static int Matched(int a, int b, int c) => a == b || a == c ? a : b == c ? b : -1;

        /// <summary>
        /// One pull: one time in ten all three alike, four in ten two alike, the rest nothing. pick(n) chooses a
        /// number from 0 to n-1.
        /// </summary>
        public static (int a, int b, int c) Spin(System.Func<int, int> pick)
        {
            int roll = pick(100), first = pick(Symbols);
            if (roll < 10)
                return (first, first, first);
            int second = (first + 1 + pick(Symbols - 1)) % Symbols;
            if (roll < 50)
            {
                // Two alike: which reel is the odd one out.
                int odd = pick(3);
                return odd == 0 ? (second, first, first) : odd == 1 ? (first, second, first) : (first, first, second);
            }
            // All different: the third is one of those the first two are not.
            int third = pick(Symbols - 2);
            for (int s = 0; s < Symbols; s++)
            {
                if (s == first || s == second)
                    continue;
                if (third-- == 0)
                    return (first, second, s);
            }
            return (first, second, first);      // (not reached)
        }

        /// <summary>When reel i stops, after the pull.</summary>
        public static float StopsAt(int reel) => FirstStop + reel * NextStop;

        /// <summary>
        /// Where it stands: on the pavement half-way along a downtown street (downtown on both sides, no bridge, not
        /// by the railway or the water), clear of buildings and of everything in avoid, facing the street - and the
        /// camera, which looks from the south-west. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 front)
        {
            var rng = new System.Random(seed ^ 0xF2017);
            at = default;
            front = Vector3.forward;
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
                var across = eastWest ? Vector3.forward : Vector3.right;
                if (world.DistrictAt(c + across * 20f) != District.Downtown || world.DistrictAt(c - across * 20f) != District.Downtown || world.NearRail(c, 20f) || world.IsWater(c, 20f)
                    || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart)
                    continue;
                // (Always on the side of the street from which its front - the reels - faces the camera: looking south or west.)
                foreach (float k in new[] { 1f })
                {
                    var spot = c + across * (k * Out);
                    if (world.TileAt(World.TileOf(spot)) != Tile.Lot || World.IsBlocked(spot, Width * 0.5f + 1.1f) || world.InParkingLot(spot, 3f)
                        || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), spot) < KeepClear))
                        continue;
                    at = spot;
                    front = across * -k;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _front))
                return;
            _along = Vector3.Cross(Vector3.up, _front);
            world.ClearScenery(_at, Width * 0.5f + 1.5f);
            var red = Materials.For(Palette.Hex("D8262F"));
            var gold = Materials.Emissive(Palette.Hex("F2C230"), 1.3f);
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var chrome = Materials.For(Palette.Hex("C9CED6"));
            var root = new GameObject("FruitMachine").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_front));      // local z: out towards the street
            // It is solid: the cabinet.
            var wall = root.gameObject.AddComponent<BoxCollider>();
            wall.center = new Vector3(0f, Height * 0.5f, 0f);
            wall.size = new Vector3(Width, Height, Depth);
            Part(root, PrimitiveType.Cube, new Vector3(0f, Height * 0.5f, 0f), new Vector3(Width, Height, Depth), red, Quaternion.identity);
            // A gold sign across the top with three bulbs, a dark panel for the reels, a chrome tray at the bottom.
            Part(root, PrimitiveType.Cube, new Vector3(0f, Height - 0.7f, 0.06f), new Vector3(Width + 0.3f, 1.1f, Depth + 0.1f), gold, Quaternion.identity);
            for (int k = -1; k <= 1; k++)
                Part(root, PrimitiveType.Sphere, new Vector3(k * 1.4f, Height + 0.15f, 0f), Vector3.one * 0.7f, k == 0 ? red : white, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 3.7f, Depth * 0.5f + 0.02f), new Vector3(Width - 0.4f, 2f, 0.1f), dark, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 1.3f, Depth * 0.5f + 0.25f), new Vector3(Width - 1f, 0.3f, 0.7f), chrome, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 1.9f, Depth * 0.5f + 0.03f), new Vector3(Width - 1.4f, 0.7f, 0.08f), dark, Quaternion.identity);
            // The three reels: a white window each, and behind the glass one of each symbol (only one shown at a time).
            for (int r = 0; r < 3; r++)
            {
                float x = (r - 1) * 1.36f;
                Part(root, PrimitiveType.Cube, new Vector3(x, 3.7f, Depth * 0.5f + 0.07f), new Vector3(1.2f, 1.6f, 0.06f), white, Quaternion.identity);
                _faces[r] = new Transform[Symbols];
                for (int s = 0; s < Symbols; s++)
                {
                    var face = new GameObject("Symbol").transform;
                    face.SetParent(root, false);
                    face.localPosition = new Vector3(x, 3.7f, Depth * 0.5f + 0.2f);
                    BuildSymbol(face, s);
                    face.gameObject.SetActive(false);
                    _faces[r][s] = face;
                }
                _showing[r] = -1;
                Face(r, (r * 2 + 1) % Symbols);
            }
            // The lever on its side: an arm with a red ball on top.
            _lever = new GameObject("Lever").transform;
            _lever.SetParent(root, false);
            _lever.localPosition = new Vector3(Width * 0.5f + 0.3f, 2.9f, 0f);
            Part(root, PrimitiveType.Cube, new Vector3(Width * 0.5f + 0.15f, 2.9f, 0f), new Vector3(0.4f, 0.5f, 0.5f), chrome, Quaternion.identity);
            Part(_lever, PrimitiveType.Cube, new Vector3(0f, 1.1f, 0f), new Vector3(0.2f, 2.2f, 0.2f), chrome, Quaternion.identity);
            Part(_lever, PrimitiveType.Sphere, new Vector3(0f, 2.35f, 0f), Vector3.one * 0.75f, red, Quaternion.identity);
            Exists = true;
        }

        /// <summary>One symbol, about a metre across, flat against the glass.</summary>
        static void BuildSymbol(Transform face, int symbol)
        {
            var red = Materials.For(Palette.Hex("E8323C"));
            var green = Materials.For(Palette.Hex("2FBF71"));
            var yellow = Materials.For(Palette.Hex("FFD21F"));
            var gold = Materials.For(Palette.Hex("E0A020"));
            var cyan = Materials.For(Palette.Hex("2FC8E8"));
            var dark = Materials.For(Palette.Hex("23262E"));
            switch (symbol)
            {
                case 0:     // cherries: two red balls on green stalks
                    Part(face, PrimitiveType.Sphere, new Vector3(-0.24f, -0.22f, 0f), new Vector3(0.48f, 0.48f, 0.2f), red, Quaternion.identity);
                    Part(face, PrimitiveType.Sphere, new Vector3(0.24f, -0.3f, 0f), new Vector3(0.48f, 0.48f, 0.2f), red, Quaternion.identity);
                    Part(face, PrimitiveType.Cube, new Vector3(-0.1f, 0.2f, 0f), new Vector3(0.07f, 0.6f, 0.08f), green, Quaternion.Euler(0f, 0f, -22f));
                    Part(face, PrimitiveType.Cube, new Vector3(0.14f, 0.16f, 0f), new Vector3(0.07f, 0.6f, 0.08f), green, Quaternion.Euler(0f, 0f, 16f));
                    break;
                case 1:     // a lemon
                    Part(face, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.95f, 0.66f, 0.2f), yellow, Quaternion.Euler(0f, 0f, 20f));
                    Part(face, PrimitiveType.Cube, new Vector3(0.42f, 0.2f, 0f), new Vector3(0.16f, 0.12f, 0.1f), green, Quaternion.Euler(0f, 0f, 20f));
                    break;
                case 2:     // a bell
                    Part(face, PrimitiveType.Sphere, new Vector3(0f, 0.08f, 0f), new Vector3(0.7f, 0.8f, 0.2f), gold, Quaternion.identity);
                    Part(face, PrimitiveType.Cube, new Vector3(0f, -0.3f, 0f), new Vector3(0.95f, 0.16f, 0.2f), gold, Quaternion.identity);
                    Part(face, PrimitiveType.Sphere, new Vector3(0f, -0.46f, 0f), new Vector3(0.2f, 0.2f, 0.12f), dark, Quaternion.identity);
                    break;
                case 3:     // a diamond
                    Part(face, PrimitiveType.Cube, Vector3.zero, new Vector3(0.66f, 0.66f, 0.16f), cyan, Quaternion.Euler(0f, 0f, 45f));
                    break;
                default:    // a seven
                    Part(face, PrimitiveType.Cube, new Vector3(0f, 0.36f, 0f), new Vector3(0.8f, 0.2f, 0.16f), red, Quaternion.identity);
                    Part(face, PrimitiveType.Cube, new Vector3(0.06f, -0.1f, 0f), new Vector3(0.2f, 0.95f, 0.16f), red, Quaternion.Euler(0f, 0f, -24f));
                    break;
            }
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

        /// <summary>Reel r shows this symbol.</summary>
        void Face(int r, int symbol)
        {
            if (_showing[r] == symbol)
                return;
            if (_showing[r] >= 0)
                _faces[r][_showing[r]].gameObject.SetActive(false);
            _faces[r][symbol].gameObject.SetActive(true);
            _showing[r] = symbol;
        }

        /// <summary>The run is over: the reels stand where they were going to stop, nothing more is paid.</summary>
        public void Clear()
        {
            if (!Exists || !Spinning)
                return;
            _spin = -1f;
            for (int r = 0; r < 3; r++)
                Face(r, _result[r]);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            // The lever: down with the pull, and back up.
            _pulled += dt;
            _lever.localRotation = Quaternion.Euler(Mathf.Clamp01(1f - Mathf.Abs(_pulled - 0.25f) / 0.25f) * 75f, 0f, 0f);
            if (Spinning)
            {
                float before = _spin;
                _spin += dt;
                // The reels still turning flick from one symbol to the next; each stops in its turn with a note.
                bool flick = (_flick -= dt) <= 0f;
                if (flick)
                    _flick = 0.07f;
                for (int r = 0; r < 3; r++)
                {
                    if (_spin >= StopsAt(r))
                    {
                        Face(r, _result[r]);
                        if (before < StopsAt(r))
                            Sound.Play(Sfx.Note, _at, 0.9f, Mathf.Pow(2f, r * 2 / 12f));
                    }
                    else if (flick)
                        Face(r, (_showing[r] + 1 + Random.Range(0, Symbols - 1)) % Symbols);
                }
                if (_spin >= StopsAt(2))
                {
                    _spin = -1f;
                    int prize = PrizeFor(_result[0], _result[1], _result[2]);
                    if (prize >= ThreeBonus)
                    {
                        Sound.Play(Sfx.Jingle, _at, 1f, 1f);
                        Effects.Sparkle(_at + _front * (Depth * 0.5f + 1f) + Vector3.up * 1.6f, Palette.Hex("F2C230"), prize >= Jackpot ? 60 : 30, 5f, Vector3.up * 4f + _front * 2f);
                    }
                    Stopped?.Invoke(_result[0], _result[1], _result[2], prize);
                }
            }
            _rearm -= dt;
            // (A car that is only hopping is still on the ground as far as the cabinet is concerned: it hits it like any other.)
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.InCannonFlight || (car.Altitude > 2f && !car.Hopping))
            {
                _wasClosing = 0f;
                return;
            }
            if (_rearm > 0f)
                return;
            // A ram: the car's own body against the cabinet, coming at it fast this frame or the last.
            if (car != _boxOf)
            {
                _boxOf = car;
                _box = car.GetComponent<BoxCollider>();
                _wasClosing = 0f;
            }
            var nearest = _box != null ? _box.ClosestPoint(_at + Vector3.up * car.transform.position.y) : car.transform.position;
            float dx = Vector3.Dot(nearest - _at, _along), dz = Vector3.Dot(nearest - _at, _front);
            // (The real distance from the car's nearest point to the cabinet, and the way out from the cabinet at that point:
            // the face it is opposite - or, off a corner, straight out from the corner.)
            float halfW = Width * 0.5f, halfD = Depth * 0.5f;
            float ox = dx - Mathf.Clamp(dx, -halfW, halfW), oz = dz - Mathf.Clamp(dz, -halfD, halfD);
            float gap = Mathf.Sqrt(ox * ox + oz * oz);
            var face = gap > 0.01f ? (_along * ox + _front * oz) / gap : halfW - Mathf.Abs(dx) < halfD - Mathf.Abs(dz) ? _along * Mathf.Sign(dx) : _front * Mathf.Sign(dz);
            float closing = -Vector3.Dot(Flat(car.Velocity), face);
            gap -= _box != null ? 0f : 2.2f;
            float fastest = Mathf.Max(closing, _wasClosing);
            _wasClosing = closing;
            // (Touching - or about to this frame: at speed the car covers more than the margin between two frames.)
            if (gap > Touching + Mathf.Max(0f, fastest) * Mathf.Max(dt, Time.fixedDeltaTime) || fastest < RamSpeed)
                return;
            _wasClosing = 0f;
            _rearm = Rearm;
            car.Cushion(0.8f);
            Effects.Dust(car.transform.position, face * 3f);
            if (Spinning)
            {
                Sound.Play(Sfx.Thud, _at, 0.6f, 0.8f);       // (the reels are still going)
                return;
            }
            if (Time.time >= _spellEnds)
            {
                _goes = 0;
                _spellEnds = Time.time + Rests;
            }
            if (_goes >= Goes)
            {
                Sound.Play(Sfx.Thud, _at, 0.6f, 0.6f);
                Refused?.Invoke();
                return;
            }
            // The lever comes down, and round they go.
            _goes++;
            Pulls++;
            _pulled = 0f;
            _spin = 0f;
            var (a, b, c) = Spin(n => Random.Range(0, n));
            _result[0] = a;
            _result[1] = b;
            _result[2] = c;
            Sound.Play(Sfx.Thud, _at, 0.9f, 1.3f);
            Sound.Play(Sfx.Whoosh, _at, 0.6f, 1.5f);
            Pulled?.Invoke(Goes - _goes);
        }
    }
}

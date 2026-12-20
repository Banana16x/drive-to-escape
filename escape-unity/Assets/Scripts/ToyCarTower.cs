using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The toy-car tower: a vending machine as tall as a house on a downtown pavement - an open rack of
    /// shelves with a bright toy car on each, on a cabinet with a big red button on its front. It is solid.
    /// Ram it and the button goes in: a prize capsule drops out of the chute, rolls away along the pavement
    /// and pops - a tank of nitro, a repair, or points (never cash). Then the button goes dark while the tower
    /// restocks. Ramming it never hurts the car. Which street comes from the map seed; which prize is luck.
    /// </summary>
    public class ToyCarTower : MonoBehaviour
    {
        public const int Points = 40, Shelves = 5;
        public const float Width = 3.6f, Height = 9.5f, Cabinet = 1.9f, Out = 12f, Touching = 0.9f, RamSpeed = 6f, Rearm = 0.9f, Restocks = 40f, RollTime = 1.1f, RollOut = 3.2f,
            KeepClear = 16f, Apart = 110f, FromStart = 100f;

        public enum Prize { Points, Nitro, Repair }

        Vector3 _at, _front, _along;
        Transform _button, _capsule;
        MeshRenderer _buttonFace;
        Material _lit, _dark;
        PlayerCar _boxOf;
        BoxCollider _box;
        float _rearm, _wasClosing, _readyAt = -99f, _roll = -1f, _pressed = 99f;      // _roll: seconds since the capsule dropped (< 0: none out)
        Prize _prize;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way from the tower to the street it faces.</summary>
        public Vector3 Front => _front;
        public bool Ready => Time.time >= _readyAt;
        public bool CapsuleOut => _roll >= 0f;
        public int Goes { get; private set; }

        /// <summary>The button has been pressed: a capsule is on its way out.</summary>
        public event System.Action Pressed;
        /// <summary>It has been rammed while it restocks.</summary>
        public event System.Action Refused;
        /// <summary>The capsule has popped: what was in it.</summary>
        public event System.Action<Prize> Popped;

        /// <summary>What is in a capsule: four times in ten points, three nitro, three a repair. roll: a number from 0 to 99.</summary>
        public static Prize PrizeFor(int roll) => roll < 40 ? Prize.Points : roll < 70 ? Prize.Nitro : Prize.Repair;

        /// <summary>
        /// What the driver really gets: a repair is no use to a car with nothing wrong with it, nor nitro to a full
        /// tank - then it is points instead.
        /// </summary>
        public static Prize Useful(Prize prize, bool damaged, bool tankFull) =>
            prize == Prize.Repair && !damaged ? Prize.Points : prize == Prize.Nitro && tankFull ? Prize.Points : prize;

        /// <summary>How far out from the chute the capsule has rolled (0-1), this long after it dropped.</summary>
        public static float RolledAt(float since) => Mathf.Clamp01(since / RollTime);

        /// <summary>
        /// Where it stands: on the pavement half-way along a downtown street (downtown on both sides, no bridge, not
        /// by the railway or the water), on the side from which its front faces the camera, clear of buildings and of
        /// everything in avoid, and a long way from everything in apart (the fruit machine). Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> apart, out Vector3 at, out Vector3 front)
        {
            var rng = new System.Random(seed ^ 0x70CA2);
            at = default;
            front = Vector3.back;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var far = new List<Vector3>();
            if (apart != null)
                far.AddRange(apart);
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
                // (Always on the north or east side of its street, so that its front looks south or west: at the camera.)
                var spot = c + across * Out;
                if (world.DistrictAt(c + across * 20f) != District.Downtown || world.DistrictAt(c - across * 20f) != District.Downtown || world.NearRail(c, 20f) || world.IsWater(c, 20f)
                    || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart
                    || world.TileAt(World.TileOf(spot)) != Tile.Lot || World.IsBlocked(spot, Width * 0.5f + 1.4f) || world.InParkingLot(spot, 3f)
                    || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), spot) < KeepClear)
                    || far.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), spot) < Apart))
                    continue;
                at = spot;
                front = -across;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> apart)
        {
            if (!Place(world, seed, start, avoid, apart, out _at, out _front))
                return;
            _along = Vector3.Cross(Vector3.up, _front);
            world.ClearScenery(_at, Width * 0.5f + 1.5f);
            var blue = Materials.For(Palette.Hex("2F6FD8"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var glass = Materials.For(Palette.Hex("BFE6F7"));
            var yellow = Materials.Emissive(Palette.Hex("FFD21F"), 1.2f);
            _lit = Materials.Emissive(Palette.Hex("FF2A2A"), 2.2f);
            _dark = Materials.For(Palette.Hex("5A1E1E"));
            var toys = new[] { Palette.Hex("E8323C"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("FF8A1E"), Palette.Hex("9B4FE0") };
            var root = new GameObject("ToyCarTower").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_front));      // local z: out towards the street
            // It is solid: cabinet and rack.
            var wall = root.gameObject.AddComponent<BoxCollider>();
            wall.center = new Vector3(0f, Height * 0.5f, 0f);
            wall.size = new Vector3(Width, Height, Width);
            // The cabinet: blue, a white band, the chute in the front, and the big red button.
            Part(root, PrimitiveType.Cube, new Vector3(0f, Cabinet * 0.5f, 0f), new Vector3(Width, Cabinet, Width), blue, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, Cabinet - 0.15f, 0f), new Vector3(Width + 0.08f, 0.3f, Width + 0.08f), white, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(-0.9f, 0.45f, Width * 0.5f + 0.02f), new Vector3(1.1f, 0.8f, 0.08f), dark, Quaternion.identity);
            _button = new GameObject("Button").transform;
            _button.SetParent(root, false);
            _button.localPosition = new Vector3(0.8f, 1f, Width * 0.5f);
            Part(_button, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.06f), new Vector3(1.25f, 0.08f, 1.25f), white, Quaternion.Euler(90f, 0f, 0f));
            _buttonFace = Part(_button, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.2f), new Vector3(1f, 0.14f, 1f), _lit, Quaternion.Euler(90f, 0f, 0f));
            // The rack: four posts, a shelf for each toy car, pale glass at the back, a yellow sign on top.
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                    Part(root, PrimitiveType.Cube, new Vector3(x * (Width * 0.5f - 0.12f), (Height + Cabinet) * 0.5f, z * (Width * 0.5f - 0.12f)), new Vector3(0.22f, Height - Cabinet, 0.22f), dark, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, (Height + Cabinet) * 0.5f, -Width * 0.5f + 0.1f), new Vector3(Width - 0.3f, Height - Cabinet, 0.08f), glass, Quaternion.identity);
            float step = (Height - Cabinet - 0.6f) / Shelves;
            for (int s = 0; s < Shelves; s++)
            {
                float y = Cabinet + 0.1f + s * step;
                Part(root, PrimitiveType.Cube, new Vector3(0f, y, 0f), new Vector3(Width - 0.2f, 0.1f, Width - 0.2f), white, Quaternion.identity);
                // A toy car: a body, a cabin, four dark wheels - side on to the street.
                var toy = Materials.For(toys[s % toys.Length]);
                Part(root, PrimitiveType.Cube, new Vector3(0f, y + 0.4f, 0.2f), new Vector3(2.4f, 0.5f, 1.2f), toy, Quaternion.identity);
                Part(root, PrimitiveType.Cube, new Vector3(-0.15f, y + 0.85f, 0.2f), new Vector3(1.2f, 0.45f, 1.05f), glass, Quaternion.identity);
                foreach (float x in new[] { -0.75f, 0.75f })
                    Part(root, PrimitiveType.Cylinder, new Vector3(x, y + 0.25f, 0.82f), new Vector3(0.5f, 0.06f, 0.5f), dark, Quaternion.Euler(90f, 0f, 0f));
            }
            Part(root, PrimitiveType.Cube, new Vector3(0f, Height - 0.25f, 0f), new Vector3(Width + 0.3f, 0.5f, Width + 0.3f), yellow, Quaternion.identity);
            // The capsule: a ball, half red and half white, that comes out of the chute.
            _capsule = new GameObject("Capsule").transform;
            _capsule.SetParent(root, false);
            Part(_capsule, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.9f, white, Quaternion.identity);
            Part(_capsule, PrimitiveType.Sphere, new Vector3(0f, 0.03f, 0f), new Vector3(0.92f, 0.5f, 0.92f), _lit, Quaternion.identity);
            _capsule.gameObject.SetActive(false);
            Exists = true;
        }

        static MeshRenderer Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The run is over: no capsule left rolling (and nothing more given).</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _roll = -1f;
            _capsule.gameObject.SetActive(false);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            // The button: in with the ram and out again; lit when the tower is ready, dark while it restocks.
            _pressed += dt;
            _button.localPosition = new Vector3(0.8f, 1f, Width * 0.5f - Mathf.Clamp01(1f - _pressed / 0.3f) * 0.12f);
            var face = Ready && !CapsuleOut ? _lit : _dark;
            if (_buttonFace.sharedMaterial != face)
                _buttonFace.sharedMaterial = face;
            // The capsule: out of the chute, a roll across the pavement, and pop.
            if (CapsuleOut)
            {
                _roll += dt;
                float r = RolledAt(_roll);
                // (Out of the chute and away along the pavement - not out under the car that rammed it.)
                _capsule.localPosition = new Vector3(-0.9f - r * RollOut, 0.45f + Mathf.Abs(Mathf.Sin(r * Mathf.PI * 2f)) * 0.3f * (1f - r), Width * 0.5f + 0.6f);
                _capsule.localRotation = Quaternion.Euler(0f, 0f, r * 540f);
                if (_roll >= RollTime)
                {
                    _roll = -1f;
                    _capsule.gameObject.SetActive(false);
                    var at = _at + _front * (Width * 0.5f + 0.6f) - _along * (0.9f + RollOut);
                    Sound.Play(Sfx.Pop, at, 1f, 1.1f);
                    Effects.Sparkle(at + Vector3.up * 0.6f, Palette.Hex("FFD21F"), 24, 4f, Vector3.up * 3f);
                    Popped?.Invoke(_prize);
                }
            }
            _rearm -= dt;
            // (A car that is only hopping is still on the ground as far as the tower is concerned: it hits it like any other.)
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.InCannonFlight || (car.Altitude > 2f && !car.Hopping))
            {
                _wasClosing = 0f;
                return;
            }
            if (_rearm > 0f)
                return;
            // A ram: the car's own body against the tower, coming at it fast this frame or the last.
            if (car != _boxOf)
            {
                _boxOf = car;
                _box = car.GetComponent<BoxCollider>();
                _wasClosing = 0f;
            }
            var nearest = _box != null ? _box.ClosestPoint(_at + Vector3.up * car.transform.position.y) : car.transform.position;
            float dx = Vector3.Dot(nearest - _at, _along), dz = Vector3.Dot(nearest - _at, _front);
            float half = Width * 0.5f;
            float ox = dx - Mathf.Clamp(dx, -half, half), oz = dz - Mathf.Clamp(dz, -half, half);
            float gap = Mathf.Sqrt(ox * ox + oz * oz);
            var side = gap > 0.01f ? (_along * ox + _front * oz) / gap : Mathf.Abs(dx) > Mathf.Abs(dz) ? _along * Mathf.Sign(dx) : _front * Mathf.Sign(dz);
            float closing = -Vector3.Dot(Flat(car.Velocity), side);
            gap -= _box != null ? 0f : 2.2f;
            float fastest = Mathf.Max(closing, _wasClosing);
            _wasClosing = closing;
            if (gap > Touching + Mathf.Max(0f, fastest) * Mathf.Max(dt, Time.fixedDeltaTime) || fastest < RamSpeed)
                return;
            _wasClosing = 0f;
            _rearm = Rearm;
            car.Cushion(0.8f);
            Effects.Dust(car.transform.position, side * 3f);
            if (!Ready || CapsuleOut)
            {
                Sound.Play(Sfx.Thud, _at, 0.6f, 0.7f);
                Refused?.Invoke();
                return;
            }
            // In goes the button, and out comes a capsule.
            Goes++;
            _readyAt = Time.time + Restocks;
            _pressed = 0f;
            _prize = PrizeFor(Random.Range(0, 100));
            _roll = 0f;
            _capsule.gameObject.SetActive(true);
            Sound.Play(Sfx.Thud, _at, 0.9f, 1.4f);
            Sound.Play(Sfx.Note, _at, 0.8f, 1.8f);
            Pressed?.Invoke();
        }
    }
}

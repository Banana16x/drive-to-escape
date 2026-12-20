using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Runaway balloons: a balloon seller stands on the kerb of a suburban street with a great bunch of balloons
    /// on strings. Tear past close by and the bunch is pulled out of their hand: up it goes, off over the
    /// rooftops on the wind of the car's passing, its shadow sliding along the ground under it - and a few
    /// seconds later it comes down again some way off. Be under it when it does and it is caught (points, and
    /// some of the balloons end up tied to the car); miss it and they pop on the ground. The seller has a new
    /// bunch later, when nobody is about. Nothing here is solid. Where the seller stands comes from the map seed.
    /// </summary>
    public class RunawayBalloons : MonoBehaviour
    {
        public const int Count = 8, CatchBonus = 120, TiedOn = 3;
        public const float KerbOut = 9.6f, PassRadius = 12f, TearSpeed = 16f, Flight = 9f, Drift = 70f, Cruise = 15f, HoldHeight = 4.4f, CatchHeight = 1.6f,
            UpTime = 1.5f, DownTime = 3f, CatchRadius = 5f, KerbClear = 2.5f, Restock = 60f, BackWhenAway = 80f, TiedFor = 15f;

        static readonly Color[] Colors =
        {
            Palette.Hex("E8323C"), Palette.Hex("2F8FD8"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("FF4FE0"), Palette.Hex("FF8A1E"),
        };

        enum State { Stocked, Flying, Gone }

        World _world;
        Vector3 _at, _side, _from, _land;
        Transform _seller, _arm, _bunch, _shadow;
        State _state;
        float _t, _gone;

        public bool Exists { get; private set; }
        /// <summary>Where the seller stands.</summary>
        public Vector3 Position => _at;
        /// <summary>The way from the road to the seller.</summary>
        public Vector3 Side => _side;
        public bool Stocked => Exists && _state == State.Stocked;
        public bool Flying => Exists && _state == State.Flying;
        /// <summary>Where the loose bunch will come down (while it is flying).</summary>
        public Vector3 Landing => _land;
        /// <summary>The point on the ground under the bunch right now.</summary>
        public Vector3 Under => Flying ? Vector3.Lerp(_from, _land, Mathf.Clamp01(_t / Flight)) : _at;
        public int Catches { get; private set; }
        public int Escapes { get; private set; }

        /// <summary>The bunch has been pulled loose.</summary>
        public event System.Action Loose;
        /// <summary>The player was under it when it came down.</summary>
        public event System.Action Caught;
        /// <summary>It came down with nobody under it.</summary>
        public event System.Action Missed;

        /// <summary>Does a car passing this far from the seller at this speed pull the bunch loose?</summary>
        public static bool Tears(float distance, float speed) => distance < PassRadius && speed >= TearSpeed;

        /// <summary>How high the bunch is, this long after it got loose: up fast, along, and slowly down.</summary>
        public static float HeightAt(float t)
        {
            if (t <= UpTime)
                return Mathf.Lerp(HoldHeight, Cruise, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / UpTime)));
            if (t >= Flight - DownTime)
                return Mathf.Lerp(Cruise, CatchHeight, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (Flight - DownTime)) / DownTime)));
            return Cruise;
        }

        /// <summary>
        /// Where the seller stands: on the kerb beside the middle of a straight suburban street, on clear pavement,
        /// away from the railway, the start and everything in avoid. side: the way from the road to the seller.
        /// Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 side) =>
            Place(world, seed, start, avoid, null, out at, out side);

        /// <summary>The same; kerbside: the hydrants, bins and cones on the pavements (no walls to be seen by) - not within KerbClear of one.</summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> kerbside, out Vector3 at, out Vector3 side)
        {
            var props = new List<Vector3>();
            if (kerbside != null)
                props.AddRange(kerbside);
            var rng = new System.Random(seed ^ 0xBA1100);
            at = default;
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
                var s = (t.y % World.Block == 0 ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var p = c + s * KerbOut;
                if (world.DistrictAt(p) != District.Suburb || world.DistrictAt(c - s * KerbOut) != District.Suburb || world.NearRail(c, 20f)
                    || Vector3.Distance(c, start) < 80f || World.IsBlocked(p, 2f) || world.IsWater(p)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < 30f)
                    || props.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < KerbClear))
                    continue;
                at = p;
                side = s;
                return true;
            }
            return false;
        }

        /// <summary>Can the bunch come down here? On the map, on dry open ground, off the railway.</summary>
        public static bool CanLand(World world, Vector3 p) =>
            p.x > 8f && p.z > 8f && p.x < World.MapSize - 8f && p.z < World.MapSize - 8f && !world.IsWater(p, 3f) && !world.NearRail(p, 6f)
            && world.TileAt(World.TileOf(p)) != Tile.Water && !World.IsBlocked(p, 3.5f);

        /// <summary>
        /// Where a bunch pulled loose here by a car going this way comes down: Drift metres off, more or less the way
        /// the car was going (pick chooses which of a few bearings is tried first) - the first that is open ground.
        /// </summary>
        public static Vector3 LandingFor(World world, Vector3 from, Vector3 way, int pick)
        {
            float[] bearings = { 0f, 25f, -25f, 50f, -50f };
            way.y = 0f;
            way = way.sqrMagnitude > 0.001f ? way.normalized : Vector3.forward;
            for (int k = 0; k < bearings.Length; k++)
                foreach (float far in new[] { Drift, Drift * 0.75f })
                {
                    var p = from + Quaternion.Euler(0f, bearings[(pick + k) % bearings.Length], 0f) * way * far;
                    p.y = 0f;
                    if (CanLand(world, p))
                        return p;
                }
            // Nowhere open that way: it comes down in the road, a little way along from where it was let go.
            return from + way * 25f;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> kerbside = null)
        {
            _world = world;
            if (!Place(world, seed, start, avoid, kerbside, out _at, out _side))
                return;
            world.ClearScenery(_at, 2.5f);
            var skin = Materials.For(Palette.Hex("E8B48A"));
            var coat = Materials.For(Palette.Hex("F4EBD0"));
            var stripe = Materials.For(Palette.Hex("D8322A"));
            var dark = Materials.For(Palette.Hex("2B3140"));
            var straw = Materials.For(Palette.Hex("E3C25A"));
            // The seller (drawn big): striped coat, straw hat, one arm up holding the strings. Facing the road.
            _seller = new GameObject("BalloonSeller").transform;
            _seller.SetParent(transform, false);
            _seller.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(-_side));
            _seller.localScale = Vector3.one * 1.35f;
            foreach (float x in new[] { -0.2f, 0.2f })
                Part(_seller, PrimitiveType.Cube, new Vector3(x, 0.4f, 0f), new Vector3(0.28f, 0.8f, 0.3f), dark);
            Part(_seller, PrimitiveType.Cube, new Vector3(0f, 1.2f, 0f), new Vector3(0.8f, 0.9f, 0.45f), coat);
            foreach (float x in new[] { -0.25f, 0f, 0.25f })
                Part(_seller, PrimitiveType.Cube, new Vector3(x, 1.2f, 0f), new Vector3(0.1f, 0.92f, 0.47f), stripe);
            Part(_seller, PrimitiveType.Sphere, new Vector3(0f, 1.95f, 0f), new Vector3(0.55f, 0.55f, 0.55f), skin);
            Part(_seller, PrimitiveType.Cylinder, new Vector3(0f, 2.22f, 0f), new Vector3(0.95f, 0.04f, 0.95f), straw);
            Part(_seller, PrimitiveType.Cylinder, new Vector3(0f, 2.32f, 0f), new Vector3(0.5f, 0.1f, 0.5f), straw);
            Part(_seller, PrimitiveType.Cube, new Vector3(-0.5f, 1.15f, 0f), new Vector3(0.2f, 0.8f, 0.22f), coat);
            _arm = new GameObject("Arm").transform;
            _arm.SetParent(_seller, false);
            _arm.localPosition = new Vector3(0.5f, 1.55f, 0f);
            Part(_arm, PrimitiveType.Cube, new Vector3(0f, 0.4f, 0f), new Vector3(0.2f, 0.8f, 0.22f), coat);
            Part(_arm, PrimitiveType.Sphere, new Vector3(0f, 0.85f, 0f), new Vector3(0.22f, 0.22f, 0.22f), skin);
            // The bunch: balloons in a dome, each on its string down to one knot.
            _bunch = new GameObject("BunchOfBalloons").transform;
            _bunch.SetParent(transform, false);
            var thread = Materials.For(Palette.Hex("F7F3E8"));
            for (int i = 0; i < Count; i++)
            {
                float a = i * (360f / (Count - 1));
                var p = i == 0 ? new Vector3(0f, 1.2f, 0f) : Quaternion.Euler(0f, a, 0f) * new Vector3(0f, i % 2 == 0 ? 0.3f : -0.25f, 1.45f);
                var ball = Part(_bunch, PrimitiveType.Sphere, p, new Vector3(1.6f, 1.9f, 1.6f), Materials.Paint(Colors[i % Colors.Length], PaintFinish.Gloss));
                ball.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var knot = new Vector3(0f, -2.6f, 0f);
                var line = Part(_bunch, PrimitiveType.Cube, (p + knot) * 0.5f, new Vector3(0.05f, 0.05f, (p - knot).magnitude), thread);
                line.localRotation = Quaternion.LookRotation(p - knot);
                line.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // Its shadow on the ground (only while it is loose).
            _shadow = Part(transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(3.4f, 0.02f, 3.4f), Materials.GlowShared(new Color(0f, 0f, 0f, 0.55f)));
            _shadow.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _shadow.gameObject.SetActive(false);
            Exists = true;
            Hold();
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The bunch back in the seller's hand.</summary>
        void Hold()
        {
            _state = State.Stocked;
            _bunch.gameObject.SetActive(true);
            _bunch.localScale = Vector3.one;
            _shadow.gameObject.SetActive(false);
            _arm.localRotation = Quaternion.identity;
            _bunch.SetPositionAndRotation(_seller.TransformPoint(new Vector3(0.5f, 2.4f, 0f)) + Vector3.up * 2.6f, Quaternion.identity);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _at).magnitude : float.MaxValue;
            switch (_state)
            {
                case State.Stocked:
                    if (away < 150f)
                        _bunch.SetPositionAndRotation(_seller.TransformPoint(new Vector3(0.5f, 2.4f, 0f)) + Vector3.up * (2.6f + Mathf.Sin(Time.time * 1.3f) * 0.12f),
                            Quaternion.Euler(Mathf.Sin(Time.time * 0.9f) * 5f, Time.time * 8f, Mathf.Sin(Time.time * 1.1f) * 5f));
                    if (car == null || car.Flying || car.Hidden || car.IsBoatHull || !Tears(Flat(car.transform.position - _at).magnitude, car.Speed))
                        break;
                    // Gone! Off the way the car is going, more or less, to come down on open ground.
                    _state = State.Flying;
                    _t = 0f;
                    _from = _at;
                    _land = LandingFor(_world, _at, car.Velocity, Random.Range(0, 5));
                    _shadow.gameObject.SetActive(true);
                    Sound.Play(Sfx.Whoosh, _at, 0.9f, 1.3f);
                    Sound.Play(Sfx.ClownHorn, _at, 0.5f, 0.8f);       // "hey!"
                    Loose?.Invoke();
                    break;
                case State.Flying:
                    _t += dt;
                    var under = Vector3.Lerp(_from, _land, Mathf.Clamp01(_t / Flight));
                    float high = HeightAt(_t);
                    _bunch.SetPositionAndRotation(under + Vector3.up * (high + 2.6f + Mathf.Sin(Time.time * 2.2f) * 0.2f),
                        Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 9f, Time.time * 25f, Mathf.Sin(Time.time * 1.3f) * 9f));
                    // The shadow: bigger and fainter the higher the bunch is.
                    // (Just above the pavements and the lots, which are a kerb higher than the road - or it is under them.)
                    _shadow.position = under + Vector3.up * (World.Curb + 0.06f);
                    float spread = Mathf.Lerp(3.4f, 5.4f, Mathf.InverseLerp(CatchHeight, Cruise, high));
                    _shadow.localScale = new Vector3(spread, 0.02f, spread);
                    _arm.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 14f) * 25f);      // shaking a fist after it
                    if (_t < Flight)
                        break;
                    // Down. Is the player under it?
                    _state = State.Gone;
                    _gone = 0f;
                    _shadow.gameObject.SetActive(false);
                    _bunch.gameObject.SetActive(false);
                    bool caught = where.HasValue && Flat(where.Value - _land).sqrMagnitude <= CatchRadius * CatchRadius;
                    if (caught)
                    {
                        Catches++;
                        Sound.Play(Sfx.Quest, null, 0.8f);
                        Effects.Sparkle(_land + Vector3.up * 2f, Palette.Hex("F2C230"), 22, 5f, Vector3.up * 3f);
                        if (car != null && !car.Flying && !car.Hidden)        // (nothing tied on to a car that is hiding)
                            Balloon.TieTo(car, TiedOn, TiedFor);
                        Caught?.Invoke();
                    }
                    else
                    {
                        Escapes++;
                        for (int i = 0; i < 4; i++)
                        {
                            var p = _land + new Vector3(Random.Range(-1.5f, 1.5f), 1.2f + i * 0.5f, Random.Range(-1.5f, 1.5f));
                            Effects.Debris(p, Colors[i % Colors.Length], 5, Vector3.up * 3f);
                            Sound.Play(Sfx.Pop, p, 0.8f, 0.9f + i * 0.15f);
                        }
                        Missed?.Invoke();
                    }
                    break;
                case State.Gone:
                    _gone += dt;
                    if (away < 80f && _gone < 6f)
                        _arm.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 14f) * 25f);
                    else
                        _arm.localRotation = Quaternion.Euler(0f, 0f, -150f);       // arm down: nothing to hold
                    // A new bunch later, when nobody is there to see it appear.
                    if (_gone > Restock && away > BackWhenAway)
                        Hold();
                    break;
            }
        }
    }
}

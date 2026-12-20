using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The duck family: a white duck and her five yellow ducklings, who live by a puddle on the verge of a
    /// quiet suburban street and every so often waddle across it in a line to the puddle on the other side.
    /// Stop and wait for them - without making any of them take off - and when the last one is safely over
    /// there is a good-driver bonus. Nothing ever hurts a duck: they have no bodies to hit, and when any car
    /// comes right up to one it flutters up over it and comes down again behind. To earn the bonus again the
    /// car has to have been away and come back: sitting by the puddle all day pays once. Which street comes
    /// from the map seed.
    /// </summary>
    public class DuckCrossing : MonoBehaviour
    {
        public const int Ducks = 6, GoodDriverBonus = 60;
        public const float Out = 10.6f, Gap = 1.3f, WalkSpeed = 1.6f, Interval = 38f, FirstAfter = 12f, RoadHalf = 8f, TooNear = 2f, FlutterHigh = 2.4f, WaitRange = 24f, WaitSpeed = 3f,
            NeedWait = 4f, FreshAt = 120f, AwakeWithin = 180f, KeepClear = 40f, FromStart = 100f;

        class Duck
        {
            public Transform T, WingL, WingR;
            public Vector3 Huddle;      // where it sits by the puddle, from the puddle's middle
            public float Up;            // 0 on the ground, 1 right up in the air
            public Vector3 Pos;
        }

        Vector3 _at, _along, _side;
        readonly Duck[] _ducks = new Duck[Ducks];
        readonly Collider[] _hits = new Collider[48];
        bool _onFarSide, _crossing, _spooked, _fresh = true;
        float _timer = FirstAfter, _s, _waited, _waitSide;      // _waitSide: which side of their line the car is waiting on (0: not yet seen)
        bool _droveThrough;

        public bool Exists { get; private set; }
        /// <summary>The middle of the street where they cross, and the way the street runs.</summary>
        public Vector3 Position => _at;
        public Vector3 Along => _along;
        /// <summary>The puddle on each verge (false: where they start the run; true: the far one).</summary>
        public Vector3 Puddle(bool far) => _at + _side * (far ? Out : -Out);
        public bool Crossing => _crossing;
        public bool OnFarSide => _onFarSide;
        /// <summary>Seconds until they next set off (when they are not crossing).</summary>
        public float SetsOffIn { get => _timer; set => _timer = value; }
        public Vector3 DuckAt(int i) => _ducks[i].Pos;
        public bool InTheAir(int i) => _ducks[i].Up > 0.3f;
        public int Crossings { get; private set; }

        /// <summary>They have set off across the street.</summary>
        public event System.Action SetOff;
        /// <summary>The player's car has made one of them take off (once a crossing).</summary>
        public event System.Action Spooked;
        /// <summary>The last one is over: true if the player waited for them like a good driver, and it pays.</summary>
        public event System.Action<bool> Over;

        /// <summary>How long the whole family takes to get over, from the first step to the last duckling home.</summary>
        public static float CrossingTime => (Out * 2f + (Ducks - 1) * Gap) / WalkSpeed;

        /// <summary>How far along the way over duck i is, when the mother has walked this far (they follow in a line, Gap apart).</summary>
        public static float Walked(float mother, int i) => Mathf.Clamp(mother - i * Gap, 0f, Out * 2f);

        /// <summary>Is a duck that has walked this far out on the road (rather than on one verge or the other)?</summary>
        public static bool OnRoad(float walked) => Mathf.Abs(walked - Out) < RoadHalf;

        /// <summary>
        /// Was that good driving? The car waited long enough, never made a duck take off, was still there when the last
        /// one got over - and had been away since the last time it was paid for this.
        /// </summary>
        public static bool GoodDriver(float waited, bool spooked, bool stillThere, bool fresh) => waited >= NeedWait && !spooked && stillThere && fresh;

        /// <summary>
        /// Is a car here (so far along the street from the crossing, so far across it, going this fast) waiting for them?
        /// (Creeping counts: a car that drives itself cannot stand quite still.)
        /// </summary>
        public static bool Waiting(float along, float across, float speed) => Mathf.Abs(along) < WaitRange && Mathf.Abs(across) < RoadHalf + 1f && speed < WaitSpeed;

        /// <summary>
        /// Which street: half-way along a straight suburban street (suburb both sides, not a bridge, not by the
        /// railway), both verges clear, far from the start and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0xD0C5);
            at = default;
            along = Vector3.right;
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
                var side = eastWest ? Vector3.forward : Vector3.right;
                if (world.DistrictAt(c + side * 14f) != District.Suburb || world.DistrictAt(c - side * 14f) != District.Suburb || world.NearRail(c, 24f) || world.IsWater(c, 20f)
                    || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart || World.IsBlocked(c, 6f)
                    || World.IsBlocked(c + side * Out, 2.4f) || World.IsBlocked(c - side * Out, 2.4f)
                    || world.TileAt(World.TileOf(c + side * Out)) != Tile.Lot || world.TileAt(World.TileOf(c - side * Out)) != Tile.Lot
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                at = c;
                along = eastWest ? Vector3.right : Vector3.forward;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _at, out _along))
                return;
            _side = Vector3.Cross(Vector3.up, _along);
            var water = Materials.For(Palette.Hex("4FB6E8"));
            var reed = Materials.For(Palette.Hex("3F8F4A"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var yellow = Materials.For(Palette.Hex("FFD84A"));
            var orange = Materials.For(Palette.Hex("F28A1E"));
            var dark = Materials.For(Palette.Hex("23262E"));
            // A puddle on each verge, with a few reeds.
            foreach (bool far in new[] { false, true })
            {
                world.ClearScenery(Puddle(far), 3f);
                var p = new GameObject("DuckPuddle").transform;
                p.SetParent(transform, false);
                p.position = Puddle(far) + Vector3.up * World.Curb;
                Part(p, PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(3.4f, 0.02f, 2.6f), water, Quaternion.identity);
                for (int k = 0; k < 4; k++)
                    Part(p, PrimitiveType.Cube, new Vector3(-1.5f + k * 0.25f, 0.45f, 1f - k * 0.12f), new Vector3(0.07f, 0.9f, 0.07f), reed, Quaternion.Euler(0f, 0f, (k - 1.5f) * 6f));
            }
            // The family (drawn big): the mother white, the ducklings yellow.
            for (int i = 0; i < Ducks; i++)
            {
                float k = i == 0 ? 1.5f : 0.8f;
                var body = i == 0 ? white : yellow;
                var d = new Duck();
                d.T = new GameObject(i == 0 ? "Duck" : "Duckling").transform;
                d.T.SetParent(transform, false);
                Part(d.T, PrimitiveType.Sphere, new Vector3(0f, 0.45f, 0f) * k, new Vector3(0.7f, 0.6f, 1f) * k, body, Quaternion.identity);
                Part(d.T, PrimitiveType.Sphere, new Vector3(0f, 0.95f, 0.4f) * k, Vector3.one * 0.44f * k, body, Quaternion.identity);
                Part(d.T, PrimitiveType.Cube, new Vector3(0f, 0.9f, 0.7f) * k, new Vector3(0.22f, 0.1f, 0.3f) * k, orange, Quaternion.identity);
                Part(d.T, PrimitiveType.Cube, new Vector3(0f, 0.62f, -0.5f) * k, new Vector3(0.3f, 0.12f, 0.36f) * k, body, Quaternion.Euler(-35f, 0f, 0f));
                foreach (float x in new[] { -1f, 1f })
                {
                    Part(d.T, PrimitiveType.Sphere, new Vector3(x * 0.1f, 1.02f, 0.56f) * k, Vector3.one * 0.08f * k, dark, Quaternion.identity);
                    Part(d.T, PrimitiveType.Cube, new Vector3(x * 0.16f, 0.06f, 0.08f) * k, new Vector3(0.18f, 0.08f, 0.3f) * k, orange, Quaternion.identity);
                    var wing = new GameObject("Wing").transform;
                    wing.SetParent(d.T, false);
                    wing.localPosition = new Vector3(x * 0.3f, 0.6f, 0f) * k;
                    Part(wing, PrimitiveType.Sphere, new Vector3(x * 0.22f, 0f, -0.05f) * k, new Vector3(0.5f, 0.1f, 0.7f) * k, body, Quaternion.identity);
                    if (x < 0f)
                        d.WingL = wing;
                    else
                        d.WingR = wing;
                }
                // (By the puddle they sit in a huddle: the mother in the middle, the ducklings round her.)
                float a = i * 72f * Mathf.Deg2Rad;
                d.Huddle = i == 0 ? Vector3.zero : new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 1.25f;
                _ducks[i] = d;
            }
            Exists = true;
            Show(0f, null);
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Where duck i is on the ground, the mother having walked this far.</summary>
        Vector3 Ground(int i, float mother)
        {
            float w = _crossing ? Walked(mother, i) : 0f;
            var from = Puddle(_onFarSide);
            var to = Puddle(!_onFarSide);
            // (In a line out on the road; in their huddle at either end.)
            float huddle = 1f - Mathf.Clamp01(Mathf.Min(w, Out * 2f - w) / 2f);
            return Vector3.Lerp(from, to, w / (Out * 2f)) + _ducks[i].Huddle * huddle;
        }

        /// <summary>
        /// Puts every duck where it is. Any car right up against one sends it up into the air (and it comes down again
        /// when the car has gone); if that car is the player's, says so.
        /// </summary>
        bool Show(float dt, PlayerCar player)
        {
            bool byPlayer = false;
            int n = dt > 0f ? Physics.OverlapSphereNonAlloc(_at + Vector3.up, Out + 4f, _hits) : 0;
            var heading = _side * (_onFarSide ? -1f : 1f);
            for (int i = 0; i < Ducks; i++)
            {
                var d = _ducks[i];
                var ground = Ground(i, _s);
                bool walking = _crossing && Walked(_s, i) > 0f && Walked(_s, i) < Out * 2f;
                bool up = false;
                for (int h = 0; h < n; h++)
                {
                    var body = _hits[h] != null ? _hits[h].attachedRigidbody : null;
                    if (body == null || !body.TryGetComponent<Car>(out var vehicle))
                        continue;
                    var nearest = _hits[h].ClosestPoint(ground + Vector3.up * 0.5f);
                    if (Flat(nearest - ground).sqrMagnitude > TooNear * TooNear)
                        continue;
                    up = true;
                    byPlayer |= player != null && vehicle == player;
                }
                d.Up = Mathf.MoveTowards(d.Up, up ? 1f : 0f, dt * (up ? 6f : 1.6f));
                d.Pos = ground;
                float waddle = walking && d.Up < 0.1f ? Mathf.Sin(Time.time * 11f + i * 1.7f) : 0f;
                float bob = walking ? Mathf.Abs(waddle) * 0.06f : Mathf.Sin(Time.time * 2f + i) * 0.02f + 0.02f;
                d.T.SetPositionAndRotation(ground + Vector3.up * (World.Curb * (OnRoad(_crossing ? Walked(_s, i) : 0f) ? 0f : 1f) + bob + d.Up * FlutterHigh),
                    Quaternion.LookRotation(heading) * Quaternion.Euler(0f, 0f, waddle * 10f));
                float flap = d.Up > 0.02f ? Mathf.Sin(Time.time * 40f + i) * 55f * Mathf.Clamp01(d.Up * 3f) : 0f;
                d.WingL.localRotation = Quaternion.Euler(0f, 0f, flap);
                d.WingR.localRotation = Quaternion.Euler(0f, 0f, -flap);
            }
            return byPlayer;
        }

        /// <summary>The run is over: the family by a puddle, nobody in the air.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            if (_crossing)
            {
                _crossing = false;
                _onFarSide = !_onFarSide;
            }
            _s = 0f;
            foreach (var d in _ducks)
                d.Up = 0f;
            Show(0f, null);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _at).magnitude : float.MaxValue;
            if (away > FreshAt)
                _fresh = true;
            if (!_crossing)
            {
                _timer -= dt;
                if (_timer > 0f)
                {
                    // (By the puddle: still they flutter up if a car comes over the verge at them - and one that is up comes down
                    // again even if the player has gone.)
                    bool anyUp = false;
                    foreach (var d in _ducks)
                        anyUp |= d.Up > 0f;
                    if (away < 40f || anyUp)
                        Show(dt, car);
                    return;
                }
                _timer = Interval;
                if (away > AwakeWithin)
                {
                    // Nobody about to see it: they are simply over on the other side.
                    _onFarSide = !_onFarSide;
                    foreach (var d in _ducks)
                        d.Up = 0f;
                    Show(0f, null);
                    return;
                }
                _crossing = true;
                _s = 0f;
                _waited = 0f;
                _spooked = false;
                _waitSide = 0f;
                _droveThrough = false;
                Crossings++;
                Sound.Play(Sfx.Honk, Puddle(_onFarSide), 0.5f, 2.4f);
                SetOff?.Invoke();
                return;
            }
            _s += WalkSpeed * dt;
            bool byPlayer = Show(dt, car);
            if (byPlayer && !_spooked)
            {
                _spooked = true;
                Sound.Play(Sfx.Honk, _at, 0.6f, 2.6f);
                Spooked?.Invoke();
            }
            // Is the player's car waiting for them?
            bool there = false;
            if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.Hopping)
            {
                var rel = car.transform.position - _at;
                float along = Vector3.Dot(rel, _along);
                there = Waiting(along, Vector3.Dot(rel, _side), car.Speed);
                // (Waiting is on one side of their line: a car that rolls on through it behind the last duckling has not waited.)
                if (Mathf.Abs(along) < WaitRange && Mathf.Abs(along) > 1f)
                {
                    if (_waitSide == 0f)
                        _waitSide = Mathf.Sign(along);
                    else if (Mathf.Sign(along) != _waitSide)
                        _droveThrough = true;
                }
                there &= !_droveThrough;
                bool anyOnRoad = false;
                for (int i = 0; i < Ducks; i++)
                    anyOnRoad |= OnRoad(Walked(_s, i));
                if (there && anyOnRoad)
                    _waited += dt;
            }
            if (_s < Out * 2f + (Ducks - 1) * Gap)
                return;
            // Over: every one of them on the far verge.
            _crossing = false;
            _onFarSide = !_onFarSide;
            _s = 0f;
            bool good = GoodDriver(_waited, _spooked, there, _fresh);
            if (good)
                _fresh = false;
            Over?.Invoke(good);
        }
    }
}

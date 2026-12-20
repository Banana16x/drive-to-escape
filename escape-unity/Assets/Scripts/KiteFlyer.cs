using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The kite flyer: a child in a corner of a park with a big red-and-yellow kite up on a long string. Drive
    /// through the string and the kite is snagged on the car: it flies along behind and above it for as long
    /// as the car keeps moving, and every second it stays up is worth a few points. Slow right down and it
    /// sinks and is lost; it comes down by itself in the end. The child has another kite later, when nobody
    /// is about. Nothing here is solid. Which park, and which way the string runs, come from the map seed.
    /// </summary>
    public class KiteFlyer : MonoBehaviour
    {
        public const int SnagBonus = 20, PerSecond = 5;
        public const float StringOut = 14f, KiteHeight = 11f, SnagFrom = 2.5f, SnagTo = 5f, LowAt = 4f, LowHeight = 1f, HandsAt = 0.4f, HandsHeight = 2.6f, SnagWide = 1.6f, SnagSpeed = 8f, MinFly = 10f, SinkAfter = 1.2f,
            MaxFly = 30f, Trail = 8f, LowFly = 3.5f, HighFly = 10f, NewKite = 60f, BackWhenAway = 80f, KeepClear = 16f;

        enum State { Held, Snagged, Falling, Gone }

        Vector3 _at, _dir, _kitePos, _fallVelocity;
        Transform _child, _armL, _armR, _kite, _tail;
        LineRenderer _string;
        State _state;
        PlayerCar _car;
        float _flown, _slow, _gone;
        int _paidSeconds;

        public bool Exists { get; private set; }
        /// <summary>Where the child stands.</summary>
        public Vector3 Position => _at;
        /// <summary>The way the string runs out from the child (along the ground).</summary>
        public Vector3 Direction => _dir;
        public bool Held => Exists && _state == State.Held;
        public bool Snagged => Exists && _state == State.Snagged;
        public Vector3 KiteAt => _kitePos;
        /// <summary>How long the kite has been flying behind the car.</summary>
        public float Flown => _flown;
        public int Snags { get; private set; }

        /// <summary>The player's car has caught the string.</summary>
        public event System.Action Caught;
        /// <summary>Another second in the air: this many points.</summary>
        public event System.Action<int> Paid;
        /// <summary>The kite is down: what it paid in all.</summary>
        public event System.Action<int> Down;

        /// <summary>
        /// Does a car this far along the string from the child, this far to one side of it, going this fast, catch it?
        /// (Not right beside the child, and not out past where the string is too high to reach: it sags from the child's
        /// hands to bonnet height a few metres out before it climbs to the kite - StringHeightAt.)
        /// </summary>
        public static bool Catches(float along, float aside, float speed) => along >= SnagFrom && along <= SnagTo && Mathf.Abs(aside) < SnagWide && speed >= SnagSpeed;

        /// <summary>How high off the ground the string is, this far out from the child, while the child holds it.</summary>
        public static float StringHeightAt(float along) =>
            along <= LowAt ? Mathf.Lerp(HandsHeight, LowHeight, Mathf.InverseLerp(HandsAt, LowAt, along)) : Mathf.Lerp(LowHeight, KiteHeight, Mathf.InverseLerp(LowAt, StringOut, along));

        /// <summary>How high the kite flies behind a car going this fast.</summary>
        public static float HeightFor(float speed) => Mathf.Lerp(LowFly, HighFly, Mathf.InverseLerp(MinFly, 26f, speed));

        /// <summary>What a kite kept up this long has paid in all.</summary>
        public static int PaidAfter(float seconds) => SnagBonus + PerSecond * Mathf.FloorToInt(Mathf.Clamp(seconds, 0f, MaxFly));

        /// <summary>
        /// Where the child stands: in a corner of a park, the string running in towards the middle of it, on clear
        /// grass all the way, away from the railway and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0xC17E);
            at = default;
            dir = Vector3.right;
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
            foreach (var park in parks)
            {
                int first = rng.Next(4);
                bool alongX = rng.Next(2) == 0;
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                    // In towards the middle of the park, along one side of it or the other.
                    var d = alongX ? Vector3.right * (corner % 2 == 0 ? 1f : -1f) : Vector3.forward * (corner / 2 == 0 ? 1f : -1f);
                    if (world.NearRail(c, 14f))
                        continue;
                    bool clear = true;
                    foreach (float s in new[] { 0f, StringOut * 0.5f, StringOut })
                    {
                        var p = c + d * s;
                        clear &= !World.IsBlocked(p, 3f) && world.DistrictAt(p) == District.Park && world.TileAt(World.TileOf(p)) == Tile.Lot && !world.IsWater(p)
                                 && !keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < (s == 0f ? KeepClear : KeepClear * 0.6f));
                    }
                    if (!clear)
                        continue;
                    at = c;
                    dir = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _dir))
                return;
            world.ClearScenery(_at, 2.5f);
            var skin = Materials.For(Palette.Hex("E8B48A"));
            var shirt = Materials.For(Palette.Hex("2F8FD8"));
            var shorts = Materials.For(Palette.Hex("2B3140"));
            var cap = Materials.For(Palette.Hex("FFD21F"));
            var red = Materials.For(Palette.Hex("E8323C"));
            var yellow = Materials.For(Palette.Hex("FFD21F"));
            // The child (drawn big), looking up the string.
            _child = new GameObject("KiteFlyer").transform;
            _child.SetParent(transform, false);
            _child.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_dir));
            _child.localScale = Vector3.one * 1.3f;
            foreach (float x in new[] { -0.17f, 0.17f })
                Part(_child, PrimitiveType.Cube, new Vector3(x, 0.3f, 0f), new Vector3(0.24f, 0.6f, 0.26f), shorts, true);
            Part(_child, PrimitiveType.Cube, new Vector3(0f, 0.95f, 0f), new Vector3(0.66f, 0.7f, 0.4f), shirt, true);
            Part(_child, PrimitiveType.Sphere, new Vector3(0f, 1.6f, 0f), new Vector3(0.52f, 0.52f, 0.52f), skin, true);
            Part(_child, PrimitiveType.Cylinder, new Vector3(0f, 1.84f, 0.04f), new Vector3(0.56f, 0.07f, 0.6f), cap, true);
            _armL = Arm(-0.42f, shirt, skin);
            _armR = Arm(0.42f, shirt, skin);
            // The kite: a red diamond with a yellow cross, and a tail of bows.
            _kite = new GameObject("Kite").transform;
            _kite.SetParent(transform, false);
            Part(_kite, PrimitiveType.Cube, Vector3.zero, new Vector3(2.3f, 2.3f, 0.08f), red, false).localRotation = Quaternion.Euler(0f, 0f, 45f);
            Part(_kite, PrimitiveType.Cube, Vector3.zero, new Vector3(0.14f, 3.2f, 0.12f), yellow, false);
            Part(_kite, PrimitiveType.Cube, Vector3.zero, new Vector3(3.2f, 0.14f, 0.12f), yellow, false);
            _tail = new GameObject("Tail").transform;
            _tail.SetParent(_kite, false);
            _tail.localPosition = new Vector3(0f, -1.6f, 0f);
            for (int i = 0; i < 4; i++)
                Part(_tail, PrimitiveType.Cube, new Vector3(0f, -0.5f - i * 0.6f, 0f), new Vector3(0.6f, 0.22f, 0.08f), i % 2 == 0 ? yellow : red, false).localRotation =
                    Quaternion.Euler(0f, 0f, i % 2 == 0 ? 20f : -20f);
            _string = _kite.gameObject.AddComponent<LineRenderer>();
            _string.positionCount = 3;
            _string.startWidth = _string.endWidth = 0.07f;
            _string.sharedMaterial = Materials.GlowShared(new Color(0.97f, 0.97f, 0.97f, 0.95f));
            _string.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Exists = true;
            Hold();
        }

        Transform Arm(float x, Material sleeve, Material skin)
        {
            var arm = new GameObject("Arm").transform;
            arm.SetParent(_child, false);
            arm.localPosition = new Vector3(x, 1.25f, 0f);
            Part(arm, PrimitiveType.Cube, new Vector3(0f, 0.3f, 0f), new Vector3(0.16f, 0.6f, 0.18f), sleeve, true);
            Part(arm, PrimitiveType.Sphere, new Vector3(0f, 0.66f, 0f), new Vector3(0.2f, 0.2f, 0.2f), skin, true);
            return arm;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, bool shadow)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            if (!shadow)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        Vector3 Hands => _child.TransformPoint(new Vector3(0f, 1.9f, 0.3f));

        /// <summary>A kite up on its string from the child's hands.</summary>
        void Hold()
        {
            _state = State.Held;
            _car = null;
            _kite.gameObject.SetActive(true);
            _string.enabled = true;
            _kitePos = _at + _dir * StringOut + Vector3.up * KiteHeight;
            // Both arms up and forward, holding the string.
            _armL.localRotation = _armR.localRotation = Quaternion.Euler(35f, 0f, 0f);
            Show(Hands, true);
        }

        /// <summary>Puts the kite where it is and runs the string to it from here.</summary>
        void Show(Vector3 from, bool held)
        {
            var back = Flat(from - _kitePos);
            var face = back.sqrMagnitude > 0.01f ? Quaternion.LookRotation(back.normalized) : Quaternion.identity;
            _kite.SetPositionAndRotation(_kitePos, face * Quaternion.Euler(-30f, 0f, Mathf.Sin(Time.time * 2.3f) * 8f));
            _tail.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 3.1f) * 14f - 20f, 0f, Mathf.Sin(Time.time * 2.6f) * 16f);
            // The string: sagging low a few metres out from the child (where a car catches it), or nearly straight from a car.
            _string.SetPosition(0, from);
            _string.SetPosition(1, held ? _at + _dir * LowAt + Vector3.up * (World.Curb + LowHeight) : Vector3.Lerp(from, _kitePos, 0.5f) + Vector3.down * 0.5f);
            _string.SetPosition(2, _kitePos);
        }

        void Drop()
        {
            _state = State.Falling;
            _string.enabled = false;
            _fallVelocity = (_car != null ? Flat(_car.Velocity) * 0.4f : Vector3.zero) + Vector3.down * 2f;
            _car = null;
            Down?.Invoke(PaidAfter(_paidSeconds));
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _at).magnitude : float.MaxValue;
            switch (_state)
            {
                case State.Held:
                    if (away < 180f)
                    {
                        // Riding the wind: a slow figure of eight at the end of the string.
                        _kitePos = _at + _dir * StringOut + Vector3.Cross(Vector3.up, _dir) * (Mathf.Sin(Time.time * 0.8f) * 1.6f)
                                   + Vector3.up * (KiteHeight + Mathf.Sin(Time.time * 1.6f) * 0.6f);
                        Show(Hands, true);
                    }
                    if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Altitude > 2f)
                        break;
                    var rel = Flat(car.transform.position - _at);
                    if (!Catches(Vector3.Dot(rel, _dir), Vector3.Dot(rel, Vector3.Cross(Vector3.up, _dir)), car.Speed))
                        break;
                    // Snagged: the string is the car's now.
                    _state = State.Snagged;
                    _car = car;
                    _flown = _slow = 0f;
                    _paidSeconds = 0;
                    Snags++;
                    _armL.localRotation = _armR.localRotation = Quaternion.Euler(170f, 0f, 0f);       // hands on head
                    Sound.Play(Sfx.Whoosh, _at, 0.8f, 1.6f);
                    Sound.Play(Sfx.ClownHorn, _at, 0.4f, 1.9f);        // "hey!"
                    Caught?.Invoke();
                    break;
                case State.Snagged:
                    if (car == null || car != _car || car.Flying || car.Hidden || car.IsBoatHull)
                    {
                        Drop();
                        break;
                    }
                    _flown += dt;
                    _slow = car.Speed < MinFly ? _slow + dt : 0f;
                    // Behind the car and above it - higher the faster it goes; sinking when it does not.
                    var back = Flat(car.Velocity).sqrMagnitude > 1f ? -Flat(car.Velocity).normalized : -Flat(car.transform.forward).normalized;
                    float high = car.Speed < MinFly ? Mathf.Lerp(LowFly, 1f, _slow / SinkAfter) : HeightFor(car.Speed);
                    var target = car.transform.position + back * Trail + Vector3.up * (high + Mathf.Sin(Time.time * 2.1f) * 0.4f)
                                 + Vector3.Cross(Vector3.up, back) * (Mathf.Sin(Time.time * 1.3f) * 1.2f);
                    _kitePos = Vector3.Lerp(_kitePos, target, 1f - Mathf.Exp(-4f * dt));
                    Show(car.transform.position + Vector3.up * 1.3f + back * 1.2f, false);       // (tied on at the back)
                    while (_paidSeconds < Mathf.FloorToInt(Mathf.Min(_flown, MaxFly)))
                    {
                        _paidSeconds++;
                        Paid?.Invoke(PerSecond);
                    }
                    if (_slow > SinkAfter || _flown >= MaxFly)
                        Drop();
                    break;
                case State.Falling:
                    // Fluttering down, and gone into the grass.
                    _fallVelocity = Vector3.Lerp(_fallVelocity, Vector3.down * 3f, dt * 1.5f);
                    _kitePos += _fallVelocity * dt;
                    _kite.SetPositionAndRotation(_kitePos, _kite.rotation * Quaternion.Euler(dt * 140f, 0f, dt * 90f));
                    if (_kitePos.y > 0.4f)
                        break;
                    _kite.gameObject.SetActive(false);
                    _state = State.Gone;
                    _gone = 0f;
                    break;
                case State.Gone:
                    _gone += dt;
                    // Another kite later, when nobody is there to see it go up.
                    if (_gone > NewKite && away > BackWhenAway)
                        Hold();
                    break;
            }
        }
    }
}

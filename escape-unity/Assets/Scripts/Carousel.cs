using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The carousel: a merry-go-round in a corner of a park - a striped canopy on a centre post, six painted
    /// horses on poles going round and up and down. It is solid. Ram it and it spins faster; ram it again and
    /// again and at full speed the horses fly off their poles in all directions - and if a police car is
    /// near, one of them comes down on it. Then it winds down, and the horses are back later, when nobody is
    /// about. Ramming it never hurts the car. Which park comes from the map seed.
    /// </summary>
    public class Carousel : MonoBehaviour
    {
        public const int Horses = 6, RamBonus = 10, FullBonus = 120, HorseBonus = 40, MaxPaidRams = 5;
        public const float Radius = 4.4f, Touching = 0.9f, RamSpeed = 6f, Rearm = 1f, Idle = 25f, PerRam = 70f, PerSpeed = 4f, Full = 360f, WindsDown = 22f,
            HorseRange = 70f, FlyTime = 1.5f, StunFor = 2.5f, HorsesBack = 60f, BackWhenAway = 80f, KeepClear = 17f;

        static readonly Color[] Coats =
        {
            Palette.Hex("F7F3E8"), Palette.Hex("E8323C"), Palette.Hex("2F8FD8"), Palette.Hex("FFD21F"), Palette.Hex("2FBF71"), Palette.Hex("FF4FE0"),
        };

        class Horse
        {
            public Transform T;
            public Vector3 From, To;
            public PoliceCar Cop;
            public float Fly = -1f, Gone;       // Fly: seconds into its flight (< 0: on its pole, or landed)
            public bool Off;
        }

        Vector3 _at;
        Transform _deck;
        readonly List<Horse> _horses = new();
        int _paid;
        PlayerCar _boxOf;
        BoxCollider _box;
        float _wasClosing;
        float _spin = Idle, _best = Idle, _turn, _rearm, _bare = -1f;       // _bare: seconds since the horses flew off (< 0: they are on)

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>How fast it is turning, degrees a second.</summary>
        public float Spin => _spin;
        public bool HorsesOn => _bare < 0f;
        public int Rams { get; private set; }

        /// <summary>
        /// The player has rammed it (how fast it is going now, 0-1 of full speed; true: this ram pays - it is going faster
        /// than it has since the horses were last put on, so letting it wind down and ramming it again earns nothing).
        /// </summary>
        public event System.Action<float, bool> Rammed;
        /// <summary>Full speed: the horses are off.</summary>
        public event System.Action HorsesOff;
        /// <summary>A horse has come down on this police car.</summary>
        public event System.Action<PoliceCar> HorseLanded;

        /// <summary>How fast it turns after a ram from a car going this fast.</summary>
        public static float SpinAfterRam(float spin, float speed) => Mathf.Min(Full, spin + PerRam + speed * PerSpeed);

        /// <summary>Where horse i rides, seen from the middle: round the deck, evenly.</summary>
        public static Vector3 HorseAt(int i) => Quaternion.Euler(0f, i * (360f / Horses), 0f) * (Vector3.forward * (Radius - 1.2f));

        /// <summary>
        /// Where it stands: in a corner of a park, on clear grass, away from the railway and from everything in avoid.
        /// Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at)
        {
            var rng = new System.Random(seed ^ 0xCA205);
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
            foreach (var park in parks)
            {
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                    if (world.NearRail(c, 14f) || World.IsBlocked(c, Radius + 3f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park
                        || world.TileAt(World.TileOf(c)) != Tile.Lot || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < KeepClear))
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
            world.ClearScenery(_at, Radius + 3f);
            var red = Materials.For(Palette.Hex("E8323C"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var gold = Materials.For(Palette.Hex("F2C230"));
            var wood = Materials.For(Palette.Hex("7A4A26"));
            var root = new GameObject("Carousel").transform;
            root.SetParent(transform, false);
            root.position = _at + Vector3.up * World.LotGround;
            // It is solid: one round wall the size of the deck.
            var wall = root.gameObject.AddComponent<CapsuleCollider>();
            wall.radius = Radius;
            wall.height = 14f;
            wall.center = new Vector3(0f, 3f, 0f);
            // The base and the centre post stand still; the deck, the canopy and the horses go round.
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.15f, 0f), new Vector3(Radius * 2f + 0.4f, 0.15f, Radius * 2f + 0.4f), wood);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 2.6f, 0f), new Vector3(0.7f, 2.6f, 0.7f), gold);
            _deck = new GameObject("Deck").transform;
            _deck.SetParent(root, false);
            Part(_deck, PrimitiveType.Cylinder, new Vector3(0f, 0.4f, 0f), new Vector3(Radius * 2f, 0.1f, Radius * 2f), red);
            Part(_deck, PrimitiveType.Cylinder, new Vector3(0f, 4.9f, 0f), new Vector3(Radius * 2f + 0.6f, 0.12f, Radius * 2f + 0.6f), gold);
            // The canopy: a striped cone, built as rings that get smaller towards the top, and a gold ball on the peak.
            for (int r = 0; r < 5; r++)
                Part(_deck, PrimitiveType.Cylinder, new Vector3(0f, 5.2f + r * 0.4f, 0f), new Vector3((Radius * 2f + 0.2f) * (1f - r * 0.19f), 0.2f, (Radius * 2f + 0.2f) * (1f - r * 0.19f)),
                    r % 2 == 0 ? red : white);
            Part(_deck, PrimitiveType.Sphere, new Vector3(0f, 7.3f, 0f), Vector3.one * 0.7f, gold);
            for (int i = 0; i < Horses; i++)
            {
                var p = HorseAt(i);
                Part(_deck, PrimitiveType.Cylinder, new Vector3(p.x, 2.65f, p.z), new Vector3(0.12f, 2.25f, 0.12f), gold);       // its pole
                // A horse (drawn big): a body, a neck and head, four legs, a gold saddle. Facing the way it goes round.
                var h = new Horse { T = new GameObject("Horse").transform };
                h.T.SetParent(_deck, false);
                var coat = Materials.For(Coats[i % Coats.Length]);
                Part(h.T, PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(0.6f, 0.7f, 1.7f), coat);
                Part(h.T, PrimitiveType.Cube, new Vector3(0f, 0.6f, 0.75f), new Vector3(0.4f, 0.9f, 0.45f), coat).transform.localRotation = Quaternion.Euler(25f, 0f, 0f);
                Part(h.T, PrimitiveType.Cube, new Vector3(0f, 1.05f, 1.1f), new Vector3(0.42f, 0.4f, 0.75f), coat);
                Part(h.T, PrimitiveType.Cube, new Vector3(0f, 0.42f, -0.1f), new Vector3(0.66f, 0.16f, 0.6f), gold);
                foreach (float x in new[] { -0.2f, 0.2f })
                    foreach (float z in new[] { -0.6f, 0.6f })
                        Part(h.T, PrimitiveType.Cube, new Vector3(x, -0.7f, z), new Vector3(0.16f, 0.8f, 0.16f), coat);
                _horses.Add(h);
            }
            Exists = true;
            Mount();
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Every horse back on its pole.</summary>
        void Mount()
        {
            _bare = -1f;
            _best = Idle;
            _paid = 0;
            for (int i = 0; i < _horses.Count; i++)
            {
                var h = _horses[i];
                h.Off = false;
                h.Fly = -1f;
                h.Cop = null;
                h.T.SetParent(_deck, false);
                h.T.gameObject.SetActive(true);
                h.T.localScale = Vector3.one * 1.25f;
                var p = HorseAt(i);
                h.T.localPosition = new Vector3(p.x, 2f, p.z);
                h.T.localRotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, p.normalized));
            }
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _at).magnitude : float.MaxValue;
            // Round it goes, winding down to its idle turn; the horses up and down on their poles.
            _spin = Mathf.Max(Idle, _spin - WindsDown * dt);
            _turn = Mathf.Repeat(_turn + _spin * dt, 360f);
            if (away < 200f)
            {
                _deck.localRotation = Quaternion.Euler(0f, _turn, 0f);
                for (int i = 0; i < _horses.Count; i++)
                    if (!_horses[i].Off)
                    {
                        var p = HorseAt(i);
                        _horses[i].T.localPosition = new Vector3(p.x, 2f + Mathf.Sin((_turn * 3f + i * 120f) * Mathf.Deg2Rad) * 0.45f, p.z);
                    }
            }
            // Horses in the air: out and down - one of them on to its police car, wherever that has got to.
            foreach (var h in _horses)
            {
                if (h.Fly < 0f)
                {
                    if (h.Off && h.T.gameObject.activeSelf && (h.Gone += dt) > 4f)
                        h.T.gameObject.SetActive(false);        // (lay on the grass a while, then gone)
                    continue;
                }
                h.Fly += dt;
                float through = Mathf.Clamp01(h.Fly / FlyTime);
                var to = h.Cop != null ? h.Cop.transform.position + Vector3.up * 1.4f : h.To;
                h.T.position = Vector3.Lerp(h.From, to, through) + Vector3.up * (Mathf.Sin(through * Mathf.PI) * 6f);
                h.T.Rotate(dt * 500f, dt * 200f, 0f, Space.Self);
                if (through < 1f)
                    continue;
                h.Fly = -1f;
                h.Gone = 0f;
                Sound.Play(Sfx.Thud, h.T.position, 0.7f, 1.2f);
                Effects.Dust(new Vector3(h.T.position.x, 0f, h.T.position.z), Vector3.up * 2f);
                if (h.Cop != null && !h.Cop.IsWrecked)
                {
                    h.Cop.Disable(StunFor);
                    h.T.gameObject.SetActive(false);
                    Effects.Debris(h.Cop.transform.position + Vector3.up * 1.5f, Coats[_horses.IndexOf(h) % Coats.Length], 10, Vector3.up * 4f);
                    HorseLanded?.Invoke(h.Cop);
                }
                h.Cop = null;
            }
            if (_bare >= 0f)
            {
                _bare += dt;
                if (_bare > HorsesBack && away > BackWhenAway)
                    Mount();
            }
            _rearm -= dt;
            // (Not a car in the air: one shot out of the cannon goes straight through it.)
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.InCannonFlight || (car.Altitude > 2f && !car.Hopping))
            {
                _wasClosing = 0f;
                return;
            }
            if (_rearm > 0f)
                return;
            // A ram: coming at it fast, and right up against it. (It never hurts: the canopy is canvas and the deck gives.)
            var toMiddle = Flat(_at - car.transform.position);
            float closing = toMiddle.sqrMagnitude > 0.01f ? Vector3.Dot(Flat(car.Velocity), toMiddle.normalized) : 0f;
            // (Touching it, by the car's own length - a bus's nose is a long way from its middle - and coming at it fast
            // this frame or the last: by the time it touches, the wall may already have stopped it.)
            if (car != _boxOf)
            {
                _boxOf = car;
                _wasClosing = 0f;
                _box = car.GetComponent<BoxCollider>();
            }
            float gap = _box != null ? Flat(_at - _box.ClosestPoint(_at + Vector3.up * car.transform.position.y)).magnitude - Radius : toMiddle.magnitude - Radius - 2.2f;
            float fastest = Mathf.Max(closing, _wasClosing);
            _wasClosing = closing;
            if (gap > Touching + Mathf.Max(0f, fastest) * Mathf.Max(dt, Time.fixedDeltaTime) || fastest < RamSpeed)
                return;
            closing = fastest;
            _wasClosing = 0f;
            _rearm = Rearm;
            car.Cushion(0.8f);
            Rams++;
            _spin = SpinAfterRam(_spin, closing);
            Sound.Play(Sfx.Jingle, _at, 0.7f, 0.8f + _spin / Full * 0.8f);
            Effects.Dust(car.transform.position, -toMiddle.normalized * 3f);
            bool pays = HorsesOn && _spin > _best + 1f && _paid < MaxPaidRams;
            if (pays)
            {
                _best = _spin;
                _paid++;
            }
            Rammed?.Invoke(Mathf.InverseLerp(Idle, Full, _spin), pays);
            if (_spin < Full || !HorsesOn)
                return;
            // Full speed: off they go, each straight out the way it was heading.
            _bare = 0f;
            PoliceCar target = null;
            float best = HorseRange * HorseRange;
            if (police != null)
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet)
                        continue;
                    float d = Flat(cop.transform.position - _at).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        target = cop;
                    }
                }
            for (int i = 0; i < _horses.Count; i++)
            {
                var h = _horses[i];
                h.Off = true;
                h.Fly = 0f;
                h.From = h.T.position;
                var out_ = Flat(h.T.position - _at).normalized;
                h.To = _at + out_ * Random.Range(9f, 14f) + Vector3.up * 0.6f;
                h.T.SetParent(transform, true);
                h.Cop = i == 0 ? target : null;
            }
            Sound.Play(Sfx.Whoosh, _at, 1f, 0.8f);
            HorsesOff?.Invoke();
        }
    }
}

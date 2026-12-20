using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The jack-in-the-box: a giant toy box in a park, bright panels and a crank on its side. It is solid. Every
    /// ram winds the crank a turn and plays the next bit of the tune; on the third the lid flies back and the
    /// clown springs out on his spring, taller than a house - and any police car right beside the box is boxed
    /// on the nose and sent rolling. He bobs there for a few seconds, then goes back in, and the box has to be
    /// left alone for a while before it will wind again. Ramming it never hurts the car. Which park comes from
    /// the map seed.
    /// </summary>
    public class JackInTheBox : MonoBehaviour
    {
        public const int Turns = 3, WindBonus = 10, PopBonus = 90, BoxedBonus = 40, MostBoxed = 2;
        public const float Size = 3.6f, Touching = 0.9f, RamSpeed = 6f, Rearm = 0.9f, Unwinds = 12f, UpFor = 6f, Rests = 40f, SpringHigh = 6.5f, BoxReach = 10f, StunFor = 2.5f,
            KeepClear = 15f;

        Vector3 _at;
        Transform _lid, _crank, _clown, _spring;
        readonly List<PoliceCar> _near = new();
        PlayerCar _boxOf;
        BoxCollider _box;
        int _wound;
        float _rearm, _lastRam = -99f, _out = -1f, _restUntil = -99f, _wasClosing, _crankTurn, _crankTo;      // _out: seconds since he sprang out (< 0: in the box)

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>Turns of the crank so far (0 to Turns).</summary>
        public int Wound => _wound;
        public bool Out => _out >= 0f;
        public bool Resting => Time.time < _restUntil;
        public int Pops { get; private set; }

        /// <summary>The player has rammed it and wound the crank a turn (which turn; the last one lets him out).</summary>
        public event System.Action<int> WoundUp;
        /// <summary>He is out.</summary>
        public event System.Action Popped;
        /// <summary>A police car beside the box has been boxed on the nose.</summary>
        public event System.Action<PoliceCar> Boxed;

        /// <summary>How far up his spring he is (0 in the box, about 1 at full stretch, bouncing), this long after the lid went back.</summary>
        public static float SpringAt(float since) => since <= 0f ? 0f : 1f - Mathf.Exp(-5f * since) * Mathf.Cos(13f * since);

        /// <summary>The pitch of the note the nth turn of the crank plays (a step up each time).</summary>
        public static float NoteOf(int nth) => Mathf.Pow(2f, (nth - 1) * 4 / 12f);

        /// <summary>
        /// Where it stands: in a park - towards a corner or the middle of a side - on clear grass, away from the
        /// railway and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at)
        {
            var rng = new System.Random(seed ^ 0x1ACB0);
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
                new Vector3(-14f, 0f, -14f), new Vector3(14f, 0f, -14f), new Vector3(-14f, 0f, 14f), new Vector3(14f, 0f, 14f),
                new Vector3(-15f, 0f, 0f), new Vector3(15f, 0f, 0f), new Vector3(0f, 0f, -15f), new Vector3(0f, 0f, 15f),
            };
            foreach (var park in parks)
            {
                int first = rng.Next(offsets.Length);
                for (int k = 0; k < offsets.Length; k++)
                {
                    var c = park + offsets[(first + k) % offsets.Length];
                    if (world.NearRail(c, 14f) || World.IsBlocked(c, Size + 3f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park || world.TileAt(World.TileOf(c)) != Tile.Lot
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
            world.ClearScenery(_at, Size + 3f);
            var red = Materials.For(Palette.Hex("E8323C"));
            var blue = Materials.For(Palette.Hex("2F6FD8"));
            var yellow = Materials.For(Palette.Hex("FFD21F"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var green = Materials.For(Palette.Hex("2FBF71"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var root = new GameObject("JackInTheBox").transform;
            root.SetParent(transform, false);
            root.position = _at + Vector3.up * World.Curb;
            // It is solid: the box itself.
            var wall = root.gameObject.AddComponent<BoxCollider>();
            wall.center = new Vector3(0f, Size * 0.5f, 0f);
            wall.size = new Vector3(Size, Size, Size);
            // The box: red, a blue band, a yellow star panel on each side, yellow corners.
            Part(root, PrimitiveType.Cube, new Vector3(0f, Size * 0.5f, 0f), new Vector3(Size, Size, Size), red, Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, Size * 0.5f, 0f), new Vector3(Size + 0.06f, 0.7f, Size + 0.06f), blue, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                    Part(root, PrimitiveType.Cube, new Vector3(x * Size * 0.5f, Size * 0.5f, z * Size * 0.5f), new Vector3(0.3f, Size + 0.04f, 0.3f), yellow, Quaternion.identity);
            for (int s = 0; s < 4; s++)
            {
                var q = Quaternion.Euler(0f, s * 90f, 0f);
                Part(root, PrimitiveType.Cube, q * new Vector3(0f, Size * 0.5f, Size * 0.5f + 0.02f), new Vector3(1.1f, 1.1f, 0.06f), yellow, q * Quaternion.Euler(0f, 0f, 45f));
            }
            // The crank on one side: an axle, an arm and a round handle.
            _crank = new GameObject("Crank").transform;
            _crank.SetParent(root, false);
            _crank.localPosition = new Vector3(Size * 0.5f + 0.25f, Size * 0.55f, 0f);
            Part(_crank, PrimitiveType.Cube, new Vector3(0.1f, 0f, 0f), new Vector3(0.5f, 0.22f, 0.22f), dark, Quaternion.identity);
            Part(_crank, PrimitiveType.Cube, new Vector3(0.35f, 0.45f, 0f), new Vector3(0.18f, 1.1f, 0.18f), dark, Quaternion.identity);
            Part(_crank, PrimitiveType.Sphere, new Vector3(0.6f, 0.95f, 0f), Vector3.one * 0.5f, yellow, Quaternion.identity);
            // The lid, hinged along the back edge.
            _lid = new GameObject("Lid").transform;
            _lid.SetParent(root, false);
            _lid.localPosition = new Vector3(0f, Size + 0.1f, -Size * 0.5f);
            Part(_lid, PrimitiveType.Cube, new Vector3(0f, 0f, Size * 0.5f), new Vector3(Size + 0.2f, 0.22f, Size + 0.2f), blue, Quaternion.identity);
            // The clown: a zig-zag spring, a ruff, a white face with a red nose and a tall pointed hat, two arms out wide.
            _clown = new GameObject("Jack").transform;
            _clown.SetParent(root, false);
            _spring = new GameObject("Spring").transform;
            _spring.SetParent(_clown, false);
            for (int k = 0; k < 8; k++)
                Part(_spring, PrimitiveType.Cylinder, new Vector3(0f, (k + 0.5f) / 8f, 0f), new Vector3(1.3f, 0.035f, 1.3f), k % 2 == 0 ? white : dark, Quaternion.Euler(k % 2 == 0 ? 9f : -9f, 0f, 0f));
            var head = new GameObject("Head").transform;
            head.SetParent(_clown, false);
            head.localPosition = Vector3.zero;
            Part(head, PrimitiveType.Cylinder, new Vector3(0f, 0.1f, 0f), new Vector3(2.4f, 0.12f, 2.4f), yellow, Quaternion.identity);
            Part(head, PrimitiveType.Cube, new Vector3(0f, 0.75f, 0f), new Vector3(1.5f, 1.2f, 1f), green, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(head, PrimitiveType.Cube, new Vector3(x * 1.35f, 1.1f, 0f), new Vector3(1.3f, 0.36f, 0.4f), green, Quaternion.Euler(0f, 0f, x * 25f));
                Part(head, PrimitiveType.Sphere, new Vector3(x * 2.05f, 1.42f, 0f), Vector3.one * 0.55f, white, Quaternion.identity);
                Part(head, PrimitiveType.Sphere, new Vector3(x * 0.38f, 2.2f, 0.68f), Vector3.one * 0.24f, dark, Quaternion.identity);
            }
            Part(head, PrimitiveType.Sphere, new Vector3(0f, 2f, 0f), Vector3.one * 1.6f, white, Quaternion.identity);
            Part(head, PrimitiveType.Sphere, new Vector3(0f, 1.9f, 0.8f), Vector3.one * 0.42f, red, Quaternion.identity);
            Part(head, PrimitiveType.Cube, new Vector3(0f, 1.5f, 0.72f), new Vector3(0.7f, 0.14f, 0.1f), red, Quaternion.identity);
            for (int k = 0; k < 4; k++)
                Part(head, PrimitiveType.Cylinder, new Vector3(0f, 2.9f + k * 0.42f, 0f), new Vector3(1.2f - k * 0.3f, 0.21f, 1.2f - k * 0.3f), k % 2 == 0 ? red : yellow, Quaternion.identity);
            _head = head;
            Exists = true;
            Show();
        }

        Transform _head;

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

        /// <summary>The lid, the spring and the clown where they are just now.</summary>
        void Show()
        {
            float up = _out < 0f ? 0f : _out < UpFor ? SpringAt(_out) : Mathf.Clamp01(1f - (_out - UpFor) / 0.8f);
            _lid.localRotation = Quaternion.Euler(-Mathf.Clamp01(up * 4f) * 110f, 0f, 0f);
            _clown.gameObject.SetActive(up > 0.01f);
            float h = Mathf.Max(0.05f, up) * SpringHigh;
            _clown.localPosition = new Vector3(0f, Size * 0.6f, 0f);
            _spring.localScale = new Vector3(1f, h, 1f);
            _head.localPosition = new Vector3(0f, h, 0f);
            _clown.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 3.1f) * 6f * up, Mathf.Sin(Time.time * 1.3f) * 20f * up, Mathf.Sin(Time.time * 2.3f) * 8f * up);
            _crankTurn = Mathf.MoveTowards(_crankTurn, _crankTo, 720f * Time.deltaTime);
            _crank.localRotation = Quaternion.Euler(_crankTurn, 0f, 0f);
        }

        /// <summary>The run is over (or he has been out long enough): back in the box.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _out = -1f;
            Show();
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            if (_out >= 0f)
            {
                _out += dt;
                if (_out > UpFor + 0.8f)
                {
                    _out = -1f;
                    _restUntil = Time.time + Rests;
                }
            }
            // Left alone, the crank runs back down.
            if (_wound > 0 && _out < 0f && Time.time - _lastRam > Unwinds)
            {
                _wound = 0;
                _crankTo = 0f;
            }
            Show();
            _rearm -= dt;
            // (A car that is only hopping is still on the ground as far as the box is concerned: it hits it like any other.)
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.InCannonFlight || (car.Altitude > 2f && !car.Hopping))
            {
                _wasClosing = 0f;
                return;
            }
            if (_rearm > 0f)
                return;
            // A ram: the car's own body against the box, coming at it fast this frame or the last.
            if (car != _boxOf)
            {
                _boxOf = car;
                _box = car.GetComponent<BoxCollider>();
                _wasClosing = 0f;
            }
            var toMiddle = Flat(_at - car.transform.position);
            var nearest = _box != null ? _box.ClosestPoint(_at + Vector3.up * car.transform.position.y) : car.transform.position;
            float dx = nearest.x - _at.x, dz = nearest.z - _at.z;
            // (How fast it is coming at the face it is nearest - not at the middle of the box: a car sliding along a face
            // beside it is not ramming it.)
            // (The real distance from the car's nearest point to the box, and the way out from the box at that point: the
            // face it is opposite - or, off a corner, straight out from the corner.)
            float half = Size * 0.5f;
            var outward = new Vector3(dx - Mathf.Clamp(dx, -half, half), 0f, dz - Mathf.Clamp(dz, -half, half));
            float gap = outward.magnitude;
            var face = gap > 0.01f ? outward / gap : Mathf.Abs(dx) >= Mathf.Abs(dz) ? Vector3.right * Mathf.Sign(dx) : Vector3.forward * Mathf.Sign(dz);
            float closing = -Vector3.Dot(Flat(car.Velocity), face);
            gap -= _box != null ? 0f : 2.2f;
            float fastest = Mathf.Max(closing, _wasClosing);
            _wasClosing = closing;
            // (Touching - or about to this frame: at speed the car covers more than the margin between two frames, and the
            // cushion has to be on before it lands.)
            if (gap > Touching + Mathf.Max(0f, fastest) * Mathf.Max(dt, Time.fixedDeltaTime) || fastest < RamSpeed)
                return;
            _wasClosing = 0f;
            _rearm = Rearm;
            car.Cushion(0.8f);
            Effects.Dust(car.transform.position, -toMiddle.normalized * 3f);
            if (Out || Resting)
            {
                Sound.Play(Sfx.Thud, _at, 0.6f, 0.8f);       // (nothing doing: he is out, or the works are run down)
                return;
            }
            _wound++;
            _lastRam = Time.time;
            _crankTo += 360f;
            Sound.Play(Sfx.Note, _at, 0.9f, NoteOf(_wound));
            WoundUp?.Invoke(_wound);
            if (_wound < Turns)
                return;
            // Pop! Out he comes - and the nearest police cars beside the box get it on the nose.
            _wound = 0;
            _out = 0f;
            Pops++;
            Sound.Play(Sfx.ClownHorn, null, 0.9f, 1f);
            Sound.Play(Sfx.Whoosh, _at, 0.8f, 1.3f);
            Effects.Sparkle(_at + Vector3.up * (Size + 2f), Palette.Hex("FFD21F"), 24, 5f, Vector3.up * 4f);
            Popped?.Invoke();
            if (police == null)
                return;
            // The nearest of them first (two at most).
            _near.Clear();
            foreach (var cop in police)
            {
                if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Disabled || Flat(cop.transform.position - _at).sqrMagnitude > BoxReach * BoxReach)
                    continue;
                _near.Add(cop);
            }
            _near.Sort((a, b) => Flat(a.transform.position - _at).sqrMagnitude.CompareTo(Flat(b.transform.position - _at).sqrMagnitude));
            for (int i = 0; i < _near.Count && i < MostBoxed; i++)
            {
                var cop = _near[i];
                var off = Flat(cop.transform.position - _at);
                cop.Knock((off.sqrMagnitude > 0.05f ? off.normalized : Vector3.forward) * 11f, 0.5f);
                cop.Disable(StunFor);
                Effects.Debris(cop.transform.position + Vector3.up * 1.4f, Palette.Hex("E8323C"), 8, Vector3.up * 3f);
                Boxed?.Invoke(cop);
            }
        }
    }
}

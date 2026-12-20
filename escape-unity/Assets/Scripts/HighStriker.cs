using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The high striker: a fairground try-your-strength tower in a park - a tall striped scale with a bell on
    /// top, and at its foot a padded lever lying beside it. Drive over the pad and the puck shoots up the
    /// tower: the faster the car, the higher it goes, and flat out it rings the bell. Each band of the scale
    /// is worth more than the one below it. Nothing here is solid. Which park comes from the map seed.
    /// </summary>
    public class HighStriker : MonoBehaviour
    {
        public const int BellBonus = 80, HighBonus = 30, LowBonus = 10;
        public const float Tower = 9f, PadOut = 3.2f, PadHalf = 1.5f, BellSpeed = 24f, HighSpeed = 17f, LowSpeed = 10f, MinSpeed = 4f, PaysEvery = 30f, Rearm = 1.5f, RiseTime = 0.5f,
            HangTime = 0.35f, FallTime = 0.9f, KeepClear = 15f;

        Vector3 _at, _side;
        Transform _puck, _bell, _lever;
        float _since = 99f, _reached, _ready, _rearm;
        bool _rang, _wasOn;
        int _paid;

        public bool Exists { get; private set; }
        /// <summary>Where the tower stands.</summary>
        public Vector3 Position => _at;
        /// <summary>The middle of the pad (beside the tower).</summary>
        public Vector3 Pad => _at + _side * PadOut;
        public int Strikes { get; private set; }

        /// <summary>The pad has been struck: which band the puck reached (0 nothing, 1 low, 2 high, 3 the bell), and what it pays (0: nothing this time).</summary>
        public event System.Action<int, int> Struck;

        /// <summary>How far up the tower (0-1) a car going this fast sends the puck.</summary>
        public static float HeightFor(float speed) => Mathf.Clamp01(Mathf.InverseLerp(MinSpeed, BellSpeed, speed));

        /// <summary>Which band that is.</summary>
        public static int BandFor(float speed) => speed >= BellSpeed ? 3 : speed >= HighSpeed ? 2 : speed >= LowSpeed ? 1 : 0;

        public static int PrizeFor(int band) => band >= 3 ? BellBonus : band == 2 ? HighBonus : band == 1 ? LowBonus : 0;

        /// <summary>How high the puck is (0-1 of what it reached), this long after the strike.</summary>
        public static float PuckAt(float since) =>
            since < 0f ? 0f : since < RiseTime ? 1f - (1f - since / RiseTime) * (1f - since / RiseTime) : since < RiseTime + HangTime ? 1f
            : Mathf.Clamp01(1f - (since - RiseTime - HangTime) / FallTime);

        /// <summary>
        /// Where it stands: in a park - towards a corner or the middle of a side - on clear grass with room for the
        /// pad beside it, away from the railway and from everything in avoid. side: the way from the tower to the
        /// pad (in towards the middle of the park). Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 side)
        {
            var rng = new System.Random(seed ^ 0x57121);
            at = default;
            side = Vector3.right;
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
                new Vector3(-15f, 0f, -15f), new Vector3(15f, 0f, -15f), new Vector3(-15f, 0f, 15f), new Vector3(15f, 0f, 15f),
                new Vector3(-17f, 0f, 0f), new Vector3(17f, 0f, 0f), new Vector3(0f, 0f, -17f), new Vector3(0f, 0f, 17f),
            };
            foreach (var park in parks)
            {
                int first = rng.Next(offsets.Length);
                for (int k = 0; k < offsets.Length; k++)
                {
                    var c = park + offsets[(first + k) % offsets.Length];
                    // (Towards the middle of the park, along whichever axis the tower is further out on.)
                    var o = park - c;
                    var s = Mathf.Abs(o.x) >= Mathf.Abs(o.z) ? Vector3.right * Mathf.Sign(o.x) : Vector3.forward * Mathf.Sign(o.z);
                    var pad = c + s * PadOut;
                    if (world.NearRail(c, 12f) || World.IsBlocked(c, 3f) || World.IsBlocked(pad, PadHalf + 2.5f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park
                        || world.TileAt(World.TileOf(c)) != Tile.Lot || world.TileAt(World.TileOf(pad)) != Tile.Lot
                        || keep.Exists(q => Vector3.Distance(new Vector3(q.x, 0f, q.z), c) < KeepClear || Vector3.Distance(new Vector3(q.x, 0f, q.z), pad) < KeepClear - 3f))
                        continue;
                    at = c;
                    side = s;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _side))
                return;
            world.ClearScenery(_at, PadOut + PadHalf + 2f);
            var red = Materials.For(Palette.Hex("E8323C"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var yellow = Materials.For(Palette.Hex("FFD21F"));
            var blue = Materials.For(Palette.Hex("2F6FD8"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var brass = Materials.Emissive(Palette.Hex("F2C230"), 1.2f);
            var root = new GameObject("HighStriker").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_side));       // local z runs from the tower to the pad
            // The tower: a base, a tall board in bands (blue, yellow, red towards the top), a rail for the puck, the bell on top.
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.3f, 0f), new Vector3(2f, 0.6f, 2f), dark);
            for (int b = 0; b < 9; b++)
                Part(root, PrimitiveType.Cube, new Vector3(0f, 0.6f + (b + 0.5f) * (Tower / 9f), -0.25f), new Vector3(1.5f, Tower / 9f - 0.06f, 0.3f), b < 3 ? blue : b < 6 ? yellow : b < 8 ? red : white);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.6f + Tower * 0.5f, 0f), new Vector3(0.16f, Tower, 0.16f), dark);
            _bell = Part(root, PrimitiveType.Sphere, new Vector3(0f, Tower + 1.2f, 0f), new Vector3(1.3f, 1.1f, 1.3f), brass);
            Part(root, PrimitiveType.Cube, new Vector3(0f, Tower + 0.55f, 0f), new Vector3(1.9f, 0.14f, 0.5f), dark);
            _puck = Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.8f, 0.12f), new Vector3(0.9f, 0.14f, 0.9f), red);
            // The lever: a beam from the foot of the tower out to a round red pad on the grass.
            _lever = new GameObject("Lever").transform;
            _lever.SetParent(root, false);
            _lever.localPosition = new Vector3(0f, 0.25f, 1f);
            Part(_lever, PrimitiveType.Cube, new Vector3(0f, 0f, (PadOut - 1f) * 0.5f), new Vector3(0.4f, 0.2f, PadOut - 1f), dark);
            Part(_lever, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, PadOut - 1f), new Vector3(PadHalf * 2f, 0.12f, PadHalf * 2f), red);
            Part(_lever, PrimitiveType.Cylinder, new Vector3(0f, 0.1f, PadOut - 1f), new Vector3(PadHalf * 1.2f, 0.14f, PadHalf * 1.2f), white);
            Exists = true;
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

        /// <summary>
        /// What a strike worth this much really pays: in any PaysEvery seconds only the best strike counts, so a better
        /// one pays the difference and a worse one nothing.
        /// </summary>
        int Pays(int worth)
        {
            if (Time.time >= _ready)
                _paid = 0;
            int pay = Topup(worth, _paid);
            // (Every strike that pays starts the spell again: two full prizes are never less than PaysEvery apart.)
            if (pay > 0)
                _ready = Time.time + PaysEvery;
            _paid = Mathf.Max(_paid, worth);
            return pay;
        }

        /// <summary>What a strike worth this much adds when this much has been paid already in the same spell.</summary>
        public static int Topup(int worth, int paidAlready) => Mathf.Max(0, worth - paidAlready);

        /// <summary>The run is over: the puck back at the bottom, the bell still.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _since = 99f;
            _rang = false;
            _puck.localPosition = new Vector3(0f, 0.8f, 0.12f);
            _lever.localRotation = Quaternion.identity;
            _bell.localRotation = Quaternion.identity;
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            // The puck: up to where it was sent, a moment there, and down again; the lever dips while it is up; the bell swings if rung.
            _since += dt;
            float up = PuckAt(_since) * _reached;
            _puck.localPosition = new Vector3(0f, 0.8f + up * (Tower - 0.4f), 0.12f);
            _lever.localRotation = Quaternion.Euler(Mathf.Clamp01(1f - _since / 0.4f) * 7f, 0f, 0f);
            _bell.localRotation = _rang && _since < 1.6f ? Quaternion.Euler(0f, 0f, Mathf.Sin(_since * 22f) * 22f * (1f - _since / 1.6f)) : Quaternion.identity;
            if (_rang && _since >= RiseTime && _since - dt < RiseTime)
            {
                Sound.Play(Sfx.Note, _at + Vector3.up * Tower, 1f, 2f);
                Sound.Play(Sfx.Note, _at + Vector3.up * Tower, 0.8f, 2.52f);
                Effects.Sparkle(_at + Vector3.up * (Tower + 1.5f), Palette.Hex("F2C230"), 20, 4f, Vector3.up * 3f);
            }
            _rearm -= dt;
            bool on = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.Hopping && car.Altitude < 1f && Flat(car.transform.position - Pad).sqrMagnitude < PadHalf * PadHalf * 1.7f;
            bool struck = on && !_wasOn && _rearm <= 0f && car.Speed >= MinSpeed;
            _wasOn = on;
            if (!struck)
                return;
            _rearm = Rearm;
            _since = 0f;
            _reached = HeightFor(car.Speed);
            int band = BandFor(car.Speed);
            _rang = band >= 3;
            Strikes++;
            Sound.Play(Sfx.Thud, Pad, 0.9f, 1.2f);
            Struck?.Invoke(band, Pays(PrizeFor(band)));
        }
    }
}

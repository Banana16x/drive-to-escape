using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The bullseye landing: a jump ramp out on a block of open desert, and a little way beyond it a great
    /// archery target painted on the sand - white, blue, red, and a gold bull in the middle. Take the ramp and
    /// where the car comes down is what counts: the nearer the middle, the more it pays. Too slow and the car
    /// lands short, too fast and it sails over. In any half-minute only the best landing counts. Nothing here
    /// is solid. Which block, and which way the ramp faces, comes from the map seed.
    /// </summary>
    public class Bullseye : MonoBehaviour
    {
        public const int BullBonus = 150, InnerBonus = 80, MiddleBonus = 40, OuterBonus = 15;
        public const float Distance = 22f, RampBack = 13f, Radius = 7.5f, MiddleRing = 5.2f, InnerRing = 3f, Bull = 1.2f, FromRamp = 4f, PaysEvery = 30f, KeepClear = 40f, FromStart = 120f,
            MarkLasts = 20f;

        Vector3 _ramp, _dir, _target;
        Transform _mark;
        PlayerCar _hopper;
        bool _wasHopping, _fromRamp;
        float _ready, _markFor;
        int _paid;

        public bool Exists { get; private set; }
        /// <summary>Where the ramp is, and the way it faces.</summary>
        public Vector3 Ramp => _ramp;
        public Vector3 Dir => _dir;
        /// <summary>The middle of the target.</summary>
        public Vector3 Target => _target;
        public int Landings { get; private set; }

        /// <summary>The car has come down off the ramp: which ring (0 missed, 1 outer, 2 middle, 3 inner, 4 the bull), and what it pays (0: nothing this time).</summary>
        public event System.Action<int, int> Landed;

        /// <summary>Which ring a landing this far from the middle is in.</summary>
        public static int BandFor(float fromMiddle) => fromMiddle <= Bull ? 4 : fromMiddle <= InnerRing ? 3 : fromMiddle <= MiddleRing ? 2 : fromMiddle <= Radius ? 1 : 0;

        public static int PrizeFor(int band) => band >= 4 ? BullBonus : band == 3 ? InnerBonus : band == 2 ? MiddleBonus : band == 1 ? OuterBonus : 0;

        /// <summary>What a landing worth this much adds when this much has been paid already in the same spell.</summary>
        public static int Topup(int worth, int paidAlready) => Mathf.Max(0, worth - paidAlready);

        /// <summary>
        /// About how far past the ramp a car that takes it at this steady speed comes down (an ordinary ramp jump
        /// lasts 0.7 s and 0.018 s more for each m/s, and begins a little before the ramp).
        /// </summary>
        public static float LandsAt(float speed) => speed * (0.7f + speed * 0.018f) - 1.5f;

        /// <summary>
        /// Where: a block of desert (not the airport), the ramp towards one side of it and the target towards the
        /// other, both on open sand, away from the railway, the start and everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 ramp, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0xB0115);
            ramp = default;
            dir = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Desert && !world.IsAirport(c))
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            var axes = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            foreach (var c in blocks)
            {
                int first = rng.Next(axes.Length);
                if (world.NearRail(c, 30f) || world.IsWater(c, World.Lot * 0.5f) || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                bool desert = true;
                foreach (var corner in new[] { new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) })
                    desert &= world.DistrictAt(c + corner * 20f) == District.Desert && world.TileAt(World.TileOf(c + corner * 20f)) == Tile.Lot;
                if (!desert)
                    continue;
                for (int k = 0; k < axes.Length; k++)
                {
                    var d = axes[(first + k) % axes.Length];
                    var r = c - d * RampBack;
                    var t = r + d * Distance;
                    // (Open sand for the run-up, the ramp, the flight and the whole of the target.)
                    if (World.IsBlocked(r - d * 6f, 4f) || World.IsBlocked(r, 5f) || World.IsBlocked((r + t) * 0.5f, 5f) || World.IsBlocked(t, Radius + 1.5f))
                        continue;
                    ramp = r;
                    dir = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _ramp, out _dir))
                return;
            _target = _ramp + _dir * Distance;
            world.ClearScenery(_target, Radius + 2.5f);
            world.ClearScenery(_ramp, 5f);
            world.ClearScenery(_ramp - _dir * 6f, 5f);
            world.ClearScenery((_ramp + _target) * 0.5f, 6f);
            var root = new GameObject("Bullseye").transform;
            root.SetParent(transform, false);
            root.position = _target + Vector3.up * World.LotGround;
            // The target: rings one on top of another, each a hair higher than the one outside it.
            Ring(root, Radius, 0.02f, Palette.Hex("F7F3E8"));
            Ring(root, MiddleRing, 0.03f, Palette.Hex("2F6FD8"));
            Ring(root, InnerRing, 0.04f, Palette.Hex("E8323C"));
            Ring(root, Bull, 0.05f, Palette.Hex("FFD21F"));
            // Where the last landing came down: a dark scuff, put there when there is one.
            _mark = Part(root, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.6f, 0.005f, 1.6f), Materials.For(Palette.Hex("23262E")));
            _mark.gameObject.SetActive(false);
            // A signpost beside the ramp: a little target on a pole.
            var sign = new GameObject("BullseyeSign").transform;
            sign.SetParent(transform, false);
            sign.SetPositionAndRotation(_ramp + Vector3.Cross(Vector3.up, _dir) * 4f + Vector3.up * World.LotGround, Quaternion.LookRotation(_dir));
            Part(sign, PrimitiveType.Cube, new Vector3(0f, 1.6f, 0f), new Vector3(0.18f, 3.2f, 0.18f), Materials.For(Palette.Hex("23262E")));
            var face = new GameObject("Face").transform;
            face.SetParent(sign, false);
            face.localPosition = new Vector3(0f, 3.6f, 0f);
            face.localRotation = Quaternion.Euler(-90f, 0f, 0f);       // (the discs stand on edge, facing the car coming up to the ramp)
            Ring(face, 1.1f, 0.05f, Palette.Hex("F7F3E8"));
            Ring(face, 0.78f, 0.07f, Palette.Hex("2F6FD8"));
            Ring(face, 0.46f, 0.09f, Palette.Hex("E8323C"));
            Ring(face, 0.2f, 0.11f, Palette.Hex("FFD21F"));
            Exists = true;
        }

        static void Ring(Transform parent, float radius, float thick, Color colour) =>
            Part(parent, PrimitiveType.Cylinder, new Vector3(0f, thick * 0.5f, 0f), new Vector3(radius * 2f, thick * 0.5f, radius * 2f), Materials.For(colour));

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// What a landing worth this much really pays: in any PaysEvery seconds only the best landing counts, so a
        /// better one pays the difference and a worse one nothing; every landing that pays starts the spell again.
        /// </summary>
        int Pays(int worth)
        {
            if (Time.time >= _ready)
                _paid = 0;
            int pay = Topup(worth, _paid);
            if (pay > 0)
                _ready = Time.time + PaysEvery;
            _paid = Mathf.Max(_paid, worth);
            return pay;
        }

        /// <summary>The run is over: no scuff left on the target, no jump half counted.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _wasHopping = false;
            _fromRamp = false;
            _markFor = 0f;
            _mark.gameObject.SetActive(false);
        }

        /// <summary>
        /// A car has just been sent up by an ordinary ramp (GameManager says so, before Tick): if it was this ramp, going
        /// the ramp's way, where it comes down counts. No other kind of hop does, wherever it starts.
        /// </summary>
        public void Launched(PlayerCar car)
        {
            if (!Exists || car == null)
                return;
            var v = Flat(car.Velocity);
            _hopper = car;
            _wasHopping = car.Hopping;
            _fromRamp = car.Hopping && !car.Flying && !car.IsBoatHull && Flat(car.transform.position - _ramp).sqrMagnitude < FromRamp * FromRamp
                && v.sqrMagnitude > 1f && Vector3.Dot(v.normalized, _dir) > 0.6f;
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            if (_markFor > 0f && (_markFor -= dt) <= 0f)
                _mark.gameObject.SetActive(false);
            if (car != _hopper)
            {
                // (Another car, or none: whatever jump was going on is not this one's.)
                _hopper = car;
                _wasHopping = car != null && car.Hopping;
                _fromRamp = false;
                return;
            }
            if (car == null)
                return;
            bool hopping = car.Hopping;
            // (A hop that Launched did not announce - hydraulics, a hover jump, a bus - is not a jump off this ramp.)
            if (hopping && !_wasHopping)
                _fromRamp = false;
            bool down = !hopping && _wasHopping && _fromRamp;
            _wasHopping = hopping;
            if (!down)
                return;
            _fromRamp = false;
            if (car.Flying || car.Hidden)
                return;
            // Down: how near the middle?
            float fromMiddle = Flat(car.transform.position - _target).magnitude;
            int band = BandFor(fromMiddle);
            Landings++;
            if (band > 0)
            {
                _mark.position = new Vector3(car.transform.position.x, _target.y + World.LotGround + 0.06f, car.transform.position.z);
                _mark.gameObject.SetActive(true);
                _markFor = MarkLasts;
                if (band >= 4)
                {
                    Sound.Play(Sfx.Note, _target, 1f, 2f);
                    Effects.Sparkle(_target + Vector3.up, Palette.Hex("FFD21F"), 30, 5f, Vector3.up * 4f);
                }
            }
            Landed?.Invoke(band, Pays(PrizeFor(band)));
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The skate park's half-pipe: a long concrete U in a park, open at both ends. Drive across it at a
    /// wall with some speed and the car rides up, takes the air, turns round in mid-flight and comes back
    /// down facing the other wall. Each air in a row without leaving the pipe is worth more. The walls are
    /// only shapes: what throws the car is this script (cars here have no real slopes to climb).
    /// Which park and which way it lies come from the map's seed.
    /// </summary>
    public class HalfPipe : MonoBehaviour
    {
        // (ChainTimeout: how long the car has to stay out of the pipe before a fresh row of airs can be earned.)
        public const float HalfLength = 13f, FlatHalf = 4f, WallWidth = 4.2f, WallHeight = 4f, MinSpeed = 6f, ChainTimeout = 4f;
        public const int AirPoints = 40, MaxChain = 5;

        Vector3 _centre, _along, _across;
        int _chain;
        float _outFor = 100f;
        // The air in progress: the car is turned round as it flies.
        PlayerCar _flying;
        Quaternion _fromRot, _toRot;
        float _airT, _airTime;

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        /// <summary>The way the pipe runs (its open ends are at +-HalfLength along this).</summary>
        public Vector3 Along => _along;
        /// <summary>From the middle towards one wall.</summary>
        public Vector3 Across => _across;
        public int Chain => _chain;
        public int Airs { get; private set; }

        /// <summary>The car has taken a paying air (which one in the row, and what it pays). A row is MaxChain airs per visit.</summary>
        public event System.Action<int, int> Air;

        /// <summary>What the nth air in a row pays.</summary>
        public static int Points(int chain) => AirPoints * Mathf.Clamp(chain, 1, MaxChain);

        /// <summary>
        /// Where the pipe goes: along one side of a park that has nothing from avoid in it, on clear ground.
        /// centre: the middle of the flat bottom. along: the way it runs. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0x4A1F919E);
            centre = default;
            along = Vector3.forward;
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
            float reach = FlatHalf + WallWidth + 1f;
            foreach (var park in parks)
            {
                if (keep.Exists(p => Mathf.Abs(p.x - park.x) < World.Lot * 0.5f + 4f && Mathf.Abs(p.z - park.z) < World.Lot * 0.5f + 4f))
                    continue;                                   // something else already has this park
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    var a = Quaternion.Euler(0f, (first + k) * 90f, 0f) * Vector3.forward;
                    var side = Vector3.Cross(Vector3.up, a);
                    var c = park + side * (World.Lot * 0.5f - reach - 1.5f);       // tucked against one edge of the park
                    bool clear = !world.NearRail(c, HalfLength + 6f);
                    for (float l = -HalfLength; l <= HalfLength && clear; l += 4.3f)
                        for (float w = -reach; w <= reach && clear; w += reach)
                            clear = !World.IsBlocked(c + a * l + side * w, 2.6f) && !world.IsWater(c + a * l + side * w, 3f);
                    if (!clear)
                        continue;
                    centre = c;
                    along = a;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _centre, out _along))
                return;
            _across = Vector3.Cross(Vector3.up, _along);
            world.ClearScenery(_centre, HalfLength + 5f);
            Build();
            Exists = true;
        }

        void Build()
        {
            var root = new GameObject("HalfPipe");
            root.transform.SetParent(transform, false);
            // Local frame: +z along the pipe, +x across it.
            root.transform.SetPositionAndRotation(_centre + Vector3.up * 0.12f, Quaternion.LookRotation(_along));
            root.layer = World.WallLayer;
            var concrete = Materials.For(Palette.Hex("B4B8C0"));
            var darker = Materials.For(Palette.Hex("8E929C"));
            var steel = Materials.For(Palette.Hex("E8ECF2"));
            var paints = new[] { Palette.Hex("FF4FE0"), Palette.Hex("4AF0FF"), Palette.Hex("FFE04A"), Palette.Hex("6BFF7A") };
            float length = HalfLength * 2f;
            Part(root.transform, new Vector3(0f, 0.03f, 0f), new Vector3(FlatHalf * 2f, 0.06f, length), concrete, Quaternion.identity);
            foreach (float s in new[] { -1f, 1f })
            {
                // The wall: four slabs, each steeper than the last, from the flat up to the lip.
                var angles = new[] { 18f, 42f, 66f, 86f };
                float x = FlatHalf, y = 0f, step = 1.45f;
                for (int i = 0; i < angles.Length; i++)
                {
                    float a = angles[i] * Mathf.Deg2Rad;
                    float dx = Mathf.Cos(a) * step, dy = Mathf.Sin(a) * step;
                    Part(root.transform, new Vector3(s * (x + dx * 0.5f), y + dy * 0.5f + 0.04f, 0f), new Vector3(step + 0.08f, 0.14f, length), i % 2 == 0 ? concrete : darker,
                        Quaternion.Euler(0f, 0f, s * angles[i]));
                    x += dx;
                    y += dy;
                }
                // The lip (a steel rail), the deck behind it and the back of the deck, which is solid.
                Part(root.transform, new Vector3(s * x, y + 0.08f, 0f), new Vector3(0.22f, 0.22f, length), steel, Quaternion.identity);
                Part(root.transform, new Vector3(s * (x + 1f), y, 0f), new Vector3(2f, 0.16f, length), darker, Quaternion.identity);
                Part(root.transform, new Vector3(s * (x + 2f), y * 0.5f, 0f), new Vector3(0.2f, y, length), concrete, Quaternion.identity);
                var back = root.AddComponent<BoxCollider>();
                back.center = new Vector3(s * (x + 1.4f), 1f, 0f);
                back.size = new Vector3(1.4f, 2f, length);
                // A splash of paint on each wall.
                for (int k = 0; k < 4; k++)
                    Part(root.transform, new Vector3(s * (FlatHalf + 1.5f), 0.75f, -HalfLength + 3.5f + k * 6.3f), new Vector3(0.9f, 0.05f, 2.4f), Materials.For(paints[(k + (s > 0 ? 1 : 0)) % paints.Length]),
                        Quaternion.Euler(0f, 0f, s * 34f));
            }
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>How high and how long an air is for a car that hits the wall this fast across the pipe.</summary>
        public static (float height, float time) AirFor(float acrossSpeed) =>
            (Mathf.Clamp(1.8f + acrossSpeed * 0.2f, 2.5f, 7f), Mathf.Clamp(0.9f + acrossSpeed * 0.03f, 1f, 1.6f));

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists)
                return;
            // Mid-air: the car comes round to face the way it is now going.
            if (_flying != null)
            {
                if (_flying != car || !car.Hopping)
                    _flying = null;
                else
                {
                    _airT += dt / _airTime;
                    car.Rb.rotation = Quaternion.Slerp(_fromRot, _toRot, Mathf.SmoothStep(0f, 1f, _airT));
                    car.Rb.angularVelocity = Vector3.zero;
                    return;
                }
            }
            if (car == null)
            {
                _chain = 0;
                return;
            }
            var rel = car.transform.position - _centre;
            float along = Vector3.Dot(rel, _along), across = Vector3.Dot(rel, _across);
            bool inPipe = Mathf.Abs(along) <= HalfLength && Mathf.Abs(across) <= FlatHalf + WallWidth + 0.5f;
            // A row of airs is one visit to the pipe: it only starts again once the car has been out of it for a while.
            // (Otherwise holding the throttle bounces wall to wall for points for ever.)
            _outFor = inPipe ? 0f : _outFor + dt;
            if (_outFor > ChainTimeout)
                _chain = 0;
            if (!inPipe || car.Flying || car.Hopping || car.Hidden || car.IsBoatHull)
                return;
            // At the foot of a wall and heading up it fast enough?
            float outward = Vector3.Dot(car.Velocity, _across) * Mathf.Sign(across);
            if (Mathf.Abs(across) < FlatHalf + 0.2f || outward < MinSpeed)
                return;
            var (height, time) = AirFor(outward);
            float wall = Mathf.Sign(across);
            // Up, round, and back down just the far side of the middle - carrying its speed along the pipe, as long as
            // that keeps it inside (never out over an open end in mid-air).
            float back = (Mathf.Abs(across) + 1.5f) / time;
            float alongSpeed = Vector3.Dot(car.Velocity, _along);
            float room = (alongSpeed >= 0f ? HalfLength - along : HalfLength + along) - 2f;
            float cap = Mathf.Max(0f, room) / time;
            // Racing down the length of the pipe and only brushing a wall: let it drive on (an air here would have to
            // throw most of its speed away to stay inside).
            if (Mathf.Abs(alongSpeed) > outward * 2f || Mathf.Abs(alongSpeed) > cap + 4f)
                return;
            alongSpeed = Mathf.Sign(alongSpeed) * Mathf.Min(Mathf.Abs(alongSpeed), cap);
            var velocity = _across * (-wall * back) + _along * alongSpeed;
            car.Launch(velocity, height, time);
            if (!car.Hopping)
                return;
            _flying = car;
            _airT = 0f;
            _airTime = time;
            _fromRot = car.Rb.rotation;
            _toRot = Quaternion.LookRotation(velocity.normalized);
            _chain++;
            Airs++;
            Sound.Play(Sfx.Ramp, null, 0.9f, 1f + 0.08f * Mathf.Min(_chain, MaxChain));
            Effects.Dust(car.transform.position, _across * wall * 3f);
            // The row pays up to its last step; after that the pipe is still there to play in, for nothing.
            if (_chain <= MaxChain)
                Air?.Invoke(_chain, Points(_chain));
        }
    }
}

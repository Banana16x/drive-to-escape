using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A bouncy castle in a park: a big inflatable in primary colours with a turret at each corner and an
    /// open front. Drive onto it and the floor gives and throws the car high into the air - a big soft
    /// bounce - with a shower of coloured play balls. It is all air: nothing about it is solid and it never
    /// hurts the car. Which park it stands in comes from the map's seed.
    /// </summary>
    public class BouncyCastle : MonoBehaviour
    {
        public const float HalfSize = 4.2f, MinSpeed = 3f, Rest = 4f;
        public const int FirstBounce = 60, LaterBounce = 20, Balls = 28;

        static readonly Color[] Colours = { Palette.Hex("E2483C"), Palette.Hex("F2C230"), Palette.Hex("2F8FD8"), Palette.Hex("2FBF71"), Palette.Hex("B58CFF") };

        class Ball
        {
            public Transform T;
            public Vector3 Velocity;
            public float Life;
        }

        Vector3 _at, _facing, _park;
        Transform _floor;
        readonly List<Ball> _balls = new();
        readonly Stack<Transform> _spare = new();
        float _squash, _squashSpeed, _ready;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way in: from the open front towards the back wall.</summary>
        public Vector3 Facing => _facing;
        public int Bounces { get; private set; }

        /// <summary>The car has been thrown up (the bounce number this run, from 1, and how high in metres).</summary>
        public event System.Action<int, float> Bounced;

        /// <summary>How high and how long a car arriving this fast is thrown.</summary>
        public static (float height, float time) BounceFor(float speed) =>
            (Mathf.Clamp(4f + speed * 0.1f, 4f, 7.5f), Mathf.Clamp(1f + speed * 0.012f, 1f, 1.45f));

        /// <summary>
        /// Where it stands: a corner of a park that has nothing from avoid in it (the middle is where the jets stand), on
        /// clear ground, its open front towards the nearer street - so the way in bounces the car on into the park. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 facing) =>
            Place(world, seed, avoid, out at, out facing, out _);

        /// <summary>As above, and the middle of the park it stands in.</summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 facing, out Vector3 inPark)
        {
            inPark = default;
            var rng = new System.Random(seed ^ 0x0B0CA57E);
            at = default;
            facing = Vector3.forward;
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
                if (keep.Exists(p => Mathf.Abs(p.x - park.x) < World.Lot * 0.5f + 4f && Mathf.Abs(p.z - park.z) < World.Lot * 0.5f + 4f))
                    continue;                                   // something else already has this park
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -14f : 14f, 0f, corner / 2 == 0 ? -14f : 14f);
                    if (World.IsBlocked(c, HalfSize + 2.5f) || world.IsWater(c, HalfSize + 3f) || world.NearRail(c, 12f))
                        continue;
                    at = c;
                    inPark = park;
                    // Its open front to the nearer street, its back to the middle of the park: in through the front and
                    // the car is thrown on across the grass (not out over the street into the buildings beyond).
                    facing = corner / 2 == 0 ? Vector3.forward : Vector3.back;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// How far a car bounced at from, going the way dir, can fly and still come down inside the park (a little in
        /// from its edge).
        /// </summary>
        public static float Room(Vector3 from, Vector3 dir, Vector3 park)
        {
            float keep = World.Lot * 0.5f - 3f, room = float.MaxValue;
            if (Mathf.Abs(dir.x) > 1e-4f)
                room = Mathf.Min(room, ((dir.x > 0f ? park.x + keep : park.x - keep) - from.x) / dir.x);
            if (Mathf.Abs(dir.z) > 1e-4f)
                room = Mathf.Min(room, ((dir.z > 0f ? park.z + keep : park.z - keep) - from.z) / dir.z);
            return Mathf.Max(0f, room);
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _facing, out _park))
                return;
            world.ClearScenery(_at, HalfSize + 4f);
            var root = new GameObject("BouncyCastle").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * 0.12f, Quaternion.LookRotation(_facing));
            // The floor (it squashes when a car lands on it), in fat stripes.
            _floor = new GameObject("Floor").transform;
            _floor.SetParent(root, false);
            for (int i = 0; i < 6; i++)
                Part(_floor, PrimitiveType.Cube, new Vector3(-HalfSize + (i + 0.5f) * HalfSize / 3f, 0.45f, 0f), new Vector3(HalfSize / 3f, 0.9f, HalfSize * 2f), Materials.For(Colours[i % 3]), Quaternion.identity);
            // Walls on three sides (the front, towards -z, is open), with a fat roll along the top.
            foreach (float x in new[] { -1f, 1f })
            {
                Part(root, PrimitiveType.Cube, new Vector3(x * HalfSize, 1.7f, 0f), new Vector3(0.9f, 2.4f, HalfSize * 2f), Materials.For(Colours[2]), Quaternion.identity);
                Part(root, PrimitiveType.Cylinder, new Vector3(x * HalfSize, 2.9f, 0f), new Vector3(1.1f, HalfSize, 1.1f), Materials.For(Colours[1]), Quaternion.Euler(90f, 0f, 0f));
            }
            Part(root, PrimitiveType.Cube, new Vector3(0f, 1.7f, HalfSize), new Vector3(HalfSize * 2f, 2.4f, 0.9f), Materials.For(Colours[0]), Quaternion.identity);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 2.9f, HalfSize), new Vector3(1.1f, HalfSize, 1.1f), Materials.For(Colours[1]), Quaternion.Euler(0f, 0f, 90f));
            // A turret at each corner, with a pointed top and a flag.
            foreach (float x in new[] { -1f, 1f })
                foreach (float z in new[] { -1f, 1f })
                {
                    var p = new Vector3(x * HalfSize, 0f, z * HalfSize);
                    Part(root, PrimitiveType.Cylinder, p + Vector3.up * 2.4f, new Vector3(1.9f, 2.4f, 1.9f), Materials.For(Colours[z < 0f ? 3 : 0]), Quaternion.identity);
                    Part(root, PrimitiveType.Sphere, p + Vector3.up * 5.1f, new Vector3(2.1f, 1.6f, 2.1f), Materials.For(Colours[1]), Quaternion.identity);
                    Part(root, PrimitiveType.Cube, p + Vector3.up * 6.6f, new Vector3(0.1f, 1.6f, 0.1f), Materials.For(Palette.White), Quaternion.identity);
                    Part(root, PrimitiveType.Cube, p + new Vector3(0.45f, 7.1f, 0f), new Vector3(0.9f, 0.5f, 0.06f), Materials.For(Colours[4]), Quaternion.identity);
                }
            // The step up at the front.
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.25f, -HalfSize - 0.9f), new Vector3(HalfSize * 1.5f, 0.5f, 1.8f), Materials.For(Colours[3]), Quaternion.identity);
            Exists = true;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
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
            return go.transform;
        }

        void Shower(Vector3 from, Vector3 carVelocity)
        {
            for (int i = 0; i < Balls; i++)
            {
                Transform t;
                if (_spare.Count > 0)
                {
                    t = _spare.Pop();
                    t.gameObject.SetActive(true);
                }
                else
                    t = Part(transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.55f, Materials.For(Colours[0]), Quaternion.identity);
                t.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(Colours[i % Colours.Length]);
                t.localScale = Vector3.one * 0.55f;
                t.position = from + new Vector3(Random.Range(-2.5f, 2.5f), 1f, Random.Range(-2.5f, 2.5f));
                _balls.Add(new Ball
                {
                    T = t,
                    Velocity = new Vector3(Random.Range(-5f, 5f), Random.Range(8f, 15f), Random.Range(-5f, 5f)) + carVelocity * 0.25f,
                    Life = Random.Range(1.8f, 2.6f),
                });
            }
        }

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists)
                return;
            // The floor springs back.
            _squashSpeed += -_squash * 90f * dt;
            _squashSpeed *= Mathf.Exp(-5f * dt);
            _squash = Mathf.Clamp(_squash + _squashSpeed * dt, -0.6f, 0.3f);
            _floor.localScale = new Vector3(1f, 1f + _squash, 1f);
            // The balls: up, over and down, bouncing once or twice, then gone.
            for (int i = _balls.Count - 1; i >= 0; i--)
            {
                var b = _balls[i];
                b.Velocity += Vector3.down * (22f * dt);
                var p = b.T.position + b.Velocity * dt;
                if (p.y < 0.4f && b.Velocity.y < 0f)
                {
                    p.y = 0.4f;
                    b.Velocity = new Vector3(b.Velocity.x * 0.6f, -b.Velocity.y * 0.5f, b.Velocity.z * 0.6f);
                }
                b.T.position = p;
                if ((b.Life -= dt) < 0.3f)
                    b.T.localScale = Vector3.one * (0.55f * Mathf.Max(0f, b.Life / 0.3f));
                if (b.Life <= 0f)
                {
                    b.T.gameObject.SetActive(false);
                    _spare.Push(b.T);
                    _balls.RemoveAt(i);
                }
            }
            if (car == null || car.Flying || car.Hopping || car.Hidden || car.IsBoatHull || car.Speed < MinSpeed || Time.time < _ready)
                return;
            var rel = car.transform.position - _at;
            if (Mathf.Abs(rel.x) > HalfSize - 0.6f || Mathf.Abs(rel.z) > HalfSize - 0.6f)
                return;
            _ready = Time.time + Rest;
            var (height, time) = BounceFor(car.Speed);
            car.Hop(height, time);
            if (!car.Hopping)
                return;
            // It never throws the car out of the park: one heading for the street is slowed (a soft bounce soaks up
            // speed) so that it comes down on the grass, not in the buildings across the road.
            var flat = car.Velocity;
            flat.y = 0f;
            float most = Room(car.transform.position, flat.normalized, _park) / time;
            if (flat.magnitude > most)
                car.Rb.linearVelocity = flat.normalized * most;
            Bounces++;
            _squashSpeed = -7f;
            Shower(_at, car.Velocity);
            Sound.Play(Sfx.Ramp, null, 0.9f, 0.7f);
            Sound.Play(Sfx.Pop, _at, 0.8f, 0.6f);
            Bounced?.Invoke(Bounces, height);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Speed bumps on the suburban streets: a yellow-and-black hump right across the road with a warning
    /// sign before it either way. Taken gently it is just a bob of the suspension. Taken fast the car
    /// leaves the ground for a moment - a little air, a few points. Police cars and traffic bounce over
    /// them too (a police car flat out loses a little speed on each one). Seeded.
    /// </summary>
    public class SpeedBumps : MonoBehaviour
    {
        public const int Count = 10, AirBonus = 20;
        public const float AirSpeed = 12f, MinApart = 60f, HalfDepth = 0.9f, MaxFlight = 30f;
        const float HalfRoad = 7.6f;

        class Bump
        {
            public Vector3 At, Along;
            public readonly HashSet<int> On = new();     // the cars on it right now (each is bounced once per crossing)
            public float Ready;
        }

        readonly List<Bump> _bumps = new();
        static readonly Collider[] Hits = new Collider[16];
        readonly HashSet<int> _seen = new();
        float _check;

        public IEnumerable<Vector3> Positions { get { foreach (var b in _bumps) yield return b.At; } }
        public int Total => _bumps.Count;
        public Vector3 Position(int i) => _bumps[i].At;
        public Vector3 Direction(int i) => _bumps[i].Along;
        public int Airs { get; private set; }

        /// <summary>The player has taken one fast enough to leave the ground (how fast, m/s).</summary>
        public event System.Action<float> Air;

        /// <summary>
        /// How high and how long a car going this fast is thrown. (However fast - nitro, a boost pad - it never flies
        /// further than MaxFlight: the police lay no spike strips within that of a bump.)
        /// </summary>
        public static (float height, float time) AirFor(float speed)
        {
            float time = Mathf.Clamp(0.35f + speed * 0.01f, 0.45f, 0.75f);
            if (speed * time > MaxFlight)
                time = MaxFlight / speed;
            return (Mathf.Clamp(0.6f + speed * 0.04f, 0.9f, 2.2f), time);
        }

        /// <summary>
        /// Where the bumps are: across straight suburban streets (suburb on both sides, no junction, bridge or level
        /// crossing), well apart, away from the start and from everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x5B0B0B55);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    var t = new Vector2Int(x, y);
                    if (eastWest == northSouth || world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    var across = eastWest ? Vector3.forward : Vector3.right;
                    if (world.DistrictAt(c + across * 20f) != District.Suburb || world.DistrictAt(c - across * 20f) != District.Suburb
                        || world.NearRail(c, 14f) || world.IsWater(c, 12f) || Vector3.Distance(c, start) < 60f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 36f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Count)
                    break;
                var c = World.TileCenter(t);
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, t.y % World.Block == 0 ? Vector3.right : Vector3.forward));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var yellow = Materials.For(Palette.Hex("F2C230"));
            var black = Materials.For(Palette.Hex("1D1F26"));
            var post = Materials.For(Palette.Hex("8A8F98"));
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                var root = new GameObject("SpeedBump").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(at, Quaternion.LookRotation(along));
                // The hump: a low rounded strip from kerb to kerb, in yellow and black blocks.
                for (int i = 0; i < 10; i++)
                    Part(root, PrimitiveType.Cylinder, new Vector3(-HalfRoad + (i + 0.5f) * HalfRoad * 0.2f, 0.02f, 0f), new Vector3(HalfDepth * 2f, HalfRoad * 0.1f, 0.32f), i % 2 == 0 ? yellow : black,
                        Quaternion.Euler(0f, 0f, 90f));
                // A warning triangle before it, one each way, on the left-hand kerb as you come up to it.
                foreach (float s in new[] { -1f, 1f })
                {
                    var p = new Vector3(s * (HalfRoad + 1f), 0f, -s * 9f);
                    Part(root, PrimitiveType.Cube, p + Vector3.up * 1.2f, new Vector3(0.12f, 2.4f, 0.12f), post, Quaternion.identity);
                    Part(root, PrimitiveType.Cube, p + Vector3.up * 2.7f, new Vector3(1.3f, 1.3f, 0.07f), yellow, Quaternion.Euler(0f, 0f, 45f));
                    Part(root, PrimitiveType.Cube, p + new Vector3(0f, 2.62f, -s * 0.05f), new Vector3(0.7f, 0.16f, 0.04f), black, Quaternion.identity);
                    Part(root, PrimitiveType.Sphere, p + new Vector3(0f, 2.75f, -s * 0.05f), new Vector3(0.5f, 0.3f, 0.04f), black, Quaternion.identity);
                }
                _bumps.Add(new Bump { At = at, Along = along });
            }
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

        public void Tick(float dt, PlayerCar car)
        {
            // Every car on a bump near the player, a few times a second: each is bounced once as it comes on.
            if ((_check -= dt) > 0f)
                return;
            _check = 0.04f;
            var player = car != null ? car.transform.position : Vector3.positiveInfinity;
            foreach (var b in _bumps)
            {
                if (car == null || (new Vector2(b.At.x - player.x, b.At.z - player.z)).sqrMagnitude > 110f * 110f)
                {
                    b.On.Clear();
                    continue;
                }
                _seen.Clear();
                int n = Physics.OverlapBoxNonAlloc(b.At + Vector3.up * 0.8f, new Vector3(HalfRoad, 1f, HalfDepth + 0.4f), Hits, Quaternion.LookRotation(b.Along), Layers.CarMask,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var body = Hits[i].attachedRigidbody;
                    if (body == null || !_seen.Add(body.GetHashCode()) || b.On.Contains(body.GetHashCode()))
                        continue;
                    b.On.Add(body.GetHashCode());
                    if (!body.TryGetComponent(out Car hit))
                        continue;
                    float speed = Mathf.Abs(Vector3.Dot(body.linearVelocity, b.Along));
                    if (hit == car)
                    {
                        if (car.Flying || car.Hopping || car.Hidden)
                            continue;
                        if (speed < AirSpeed || Time.time < b.Ready)
                        {
                            car.Bump(1.4f);
                            continue;
                        }
                        b.Ready = Time.time + 3f;
                        var (height, time) = AirFor(speed);
                        car.Hop(height, time);
                        Airs++;
                        Sound.Play(Sfx.Thud, b.At, 0.6f, 1.4f);
                        Air?.Invoke(speed);
                    }
                    else
                    {
                        hit.Bump(speed > AirSpeed ? 2.6f : 1.4f);
                        // A police car flat out is knocked back a little by each one.
                        if (hit is PoliceCar && speed > AirSpeed)
                            body.linearVelocity *= 0.88f;
                    }
                }
                // Off the bump again: it can bounce them next time they come over.
                b.On.RemoveWhere(id => !_seen.Contains(id));
            }
        }
    }
}

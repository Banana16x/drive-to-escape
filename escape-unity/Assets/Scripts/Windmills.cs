using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Farm windmills standing at the edge of a field with their sails turned across the road: the tips
    /// sweep down through the kerbside lane. The inside lanes are always clear; the kerbside lane is
    /// clear between sails. Get the timing right at speed and it pays ("THREADED THE SAILS"); get it
    /// wrong and the car is swatted into the air. A police car in the wrong place is batted away.
    /// Where they stand and how the sails are turning come from the map's seed.
    /// </summary>
    public class Windmills : MonoBehaviour
    {
        public const int Count = 2, ThreadBonus = 50, SwatBonus = 50;
        public const float MinApart = 200f, Blades = 4, DegreesPerSecond = 40f, BladeLength = 8.3f, HubHeight = 8.5f, HubOut = 9.8f;
        /// <summary>How far along the road from the tower the sails turn.</summary>
        public const float RotorAhead = 2.7f;
        const float TowerOut = 12.6f, HalfDepth = 2.5f, CarHalfWidth = 1.15f, CarHeight = 1.7f, ClothDegrees = 15f;

        class Mill
        {
            public Vector3 At, Along, Side;      // the middle of the road abreast of the mill; the way the road runs; towards the mill
            public Transform Rotor;
            public float Angle;                  // degrees; 0 = a sail pointing straight down
            public float LastAlong, SwatUntil, ThreadReady;
            public bool Inside, HitThisPass;
            public float EnterSide;
            public readonly HashSet<int> Swatted = new();
        }

        readonly List<Mill> _mills = new();

        public IEnumerable<Vector3> Positions { get { foreach (var m in _mills) yield return m.At; } }
        public int Total => _mills.Count;
        public int Threads { get; private set; }
        public int Swats { get; private set; }

        /// <summary>The player went through the kerbside lane between the sails at speed.</summary>
        public event System.Action Threaded;
        /// <summary>A sail has caught the player.</summary>
        public event System.Action PlayerSwatted;
        /// <summary>A sail has caught a police car.</summary>
        public event System.Action<PoliceCar> CopSwatted;

        /// <summary>
        /// Where the mills go: the middle tile of a straight road with a farm field on the mill's side and room for the
        /// tower in it, far from the start, each other and everything in avoid. side: from the road towards the mill. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x3117D317);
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
                    if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 26f) || world.IsWater(c, 24f) || Vector3.Distance(c, start) < 120f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 60f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Count)
                    break;
                var c = World.TileCenter(t);
                bool eastWest = t.y % World.Block == 0;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                if (world.DistrictAt(c + side * 20f) != District.Farm || World.IsBlocked(c + side * TowerOut, 4.5f)
                    || spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, eastWest ? Vector3.right : Vector3.forward, side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            int n = 0;
            foreach (var (at, along, side) in Place(world, seed, start, avoid))
            {
                var rng = new System.Random(seed * 29 + n++);
                var mill = new Mill { At = at, Along = along, Side = side, Angle = (float)rng.NextDouble() * 360f };
                world.ClearScenery(at + side * 11f, 7f);
                Build(mill);
                _mills.Add(mill);
            }
        }

        void Build(Mill m)
        {
            var root = new GameObject("Windmill");
            root.transform.SetParent(transform, false);
            // Local frame: +x towards the road, +z along it.
            root.transform.SetPositionAndRotation(m.At + m.Side * TowerOut, Quaternion.LookRotation(m.Along, Vector3.up));
            float toRoad = Vector3.Dot(root.transform.right, -m.Side) > 0f ? 1f : -1f;
            root.layer = World.WallLayer;
            var stone = Materials.For(Palette.Hex("E8E2D0"));
            var band = Materials.For(Palette.Hex("B8AE96"));
            var roof = Materials.For(Palette.Hex("8A3A2A"));
            var wood = Materials.For(Palette.Hex("7A5A30"));
            var canvas = Materials.For(Palette.Hex("F4EBD0"));
            // A tapering tower in four tiers, a cap, a door facing the road.
            for (int i = 0; i < 4; i++)
            {
                float w = 4.2f - i * 0.55f;
                Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 1.25f + i * 2.5f, 0f), new Vector3(w, 1.25f, w), i % 2 == 0 ? stone : band, Quaternion.identity);
            }
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0f, 10.4f, 0f), new Vector3(3.1f, 0.5f, 3.1f), roof, Quaternion.identity);
            Part(root.transform, PrimitiveType.Sphere, new Vector3(0f, 10.8f, 0f), new Vector3(2.9f, 2.2f, 2.9f), roof, Quaternion.identity);
            Part(root.transform, PrimitiveType.Cube, new Vector3(toRoad * 2.05f, 1.1f, 0f), new Vector3(0.2f, 2.2f, 1.2f), wood, Quaternion.identity);
            var body = root.AddComponent<CapsuleCollider>();
            body.center = new Vector3(0f, 2.5f, 0f);
            body.radius = 2.1f;
            body.height = 6f;
            // The shaft out to the hub, and the rotor on it: four lattice sails.
            float hubLocal = toRoad * (TowerOut - HubOut);
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(hubLocal * 0.5f, HubHeight, 0f), new Vector3(0.5f, Mathf.Abs(hubLocal) * 0.5f, 0.5f), wood, Quaternion.Euler(0f, 0f, 90f));
            var rotor = new GameObject("Rotor").transform;
            rotor.SetParent(root.transform, false);
            rotor.localPosition = new Vector3(hubLocal, HubHeight, RotorAhead);       // (clear of the tower: the sails turn beside it, not through it)
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(hubLocal, HubHeight, RotorAhead * 0.5f), new Vector3(0.4f, RotorAhead * 0.5f, 0.4f), wood, Quaternion.Euler(90f, 0f, 0f));
            Part(rotor, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 1.2f, wood, Quaternion.identity);
            for (int b = 0; b < Blades; b++)
            {
                // Each sail hangs "down" in its own frame; the frame is turned to its place round the hub.
                var blade = new GameObject("Sail").transform;
                blade.SetParent(rotor, false);
                blade.localRotation = Quaternion.Euler(0f, 0f, b * 360f / Blades);
                Part(blade, PrimitiveType.Cube, new Vector3(0f, -BladeLength * 0.5f, 0f), new Vector3(0.28f, BladeLength, 0.28f), wood, Quaternion.identity);          // the spar
                Part(blade, PrimitiveType.Cube, new Vector3(-toRoad * 0.75f, -(2f + (BladeLength - 2f) * 0.5f), 0f), new Vector3(1.4f, BladeLength - 2f, 0.1f), canvas, Quaternion.identity);   // the cloth
                for (int k = 0; k < 4; k++)
                    Part(blade, PrimitiveType.Cube, new Vector3(-toRoad * 0.75f, -(2.2f + k * (BladeLength - 2.4f) / 3f), 0f), new Vector3(1.5f, 0.14f, 0.16f), wood, Quaternion.identity);   // battens
            }
            m.Rotor = rotor;
        }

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

        /// <summary>
        /// Is a sail passing through a car here right now? out_: how far the car is from the middle of the road towards the
        /// mill. angle: the rotor's angle (0 = a sail straight down; turning carries the bottom of the disc towards the road).
        /// </summary>
        public static bool SailAt(float out_, float angle)
        {
            for (int b = 0; b < Blades; b++)
            {
                // The spar, and the cloth trailing behind it (a sail is a good metre and a half wide).
                for (float trail = 0f; trail <= ClothDegrees; trail += ClothDegrees / 3f)
                {
                    float a = Mathf.Repeat(angle + b * 360f / Blades - trail + 180f, 360f) - 180f;      // measured from straight down
                    if (Mathf.Abs(a) > 75f)
                        continue;
                    float sin = Mathf.Sin(a * Mathf.Deg2Rad), cos = Mathf.Cos(a * Mathf.Deg2Rad);
                    for (float r = 2.5f; r <= BladeLength; r += 0.4f)
                    {
                        float lateral = HubOut - r * sin, height = HubHeight - r * cos;
                        if (height < CarHeight && Mathf.Abs(lateral - out_) < CarHalfWidth)
                            return true;
                    }
                }
            }
            return false;
        }

        /// <summary>For tests: the rotor angle of mill i, and a way to set it.</summary>
        public float Angle(int i) => _mills[i].Angle;
        public void DebugSetAngle(int i, float angle) => _mills[i].Angle = angle;

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            foreach (var m in _mills)
            {
                m.Angle = Mathf.Repeat(m.Angle + DegreesPerSecond * dt, 360f);
                // (The rotor's local z runs along the road; turning it about that axis swings a down-pointing sail towards the road.)
                float toRoad = Vector3.Dot(m.Rotor.parent.right, -m.Side) > 0f ? 1f : -1f;
                m.Rotor.localRotation = Quaternion.Euler(0f, 0f, toRoad * m.Angle);

                if (police != null)
                    foreach (var cop in police)
                    {
                        if (cop == null || cop.Flies || cop.IsWrecked)
                            continue;
                        var rel = cop.transform.position - m.At;
                        if (Mathf.Abs(Vector3.Dot(rel, m.Along) - RotorAhead) > HalfDepth || !SailAt(Vector3.Dot(rel, m.Side), m.Angle))
                        {
                            m.Swatted.Remove(cop.GetHashCode());
                            continue;
                        }
                        if (!m.Swatted.Add(cop.GetHashCode()))
                            continue;
                        cop.Knock(-m.Side * 12f + m.Along * Random.Range(-3f, 3f), 1.5f);
                        Sound.Play(Sfx.ImpactHeavy, cop.transform.position, 0.8f, 0.9f);
                        Swats++;
                        CopSwatted?.Invoke(cop);
                    }

                if (car == null || car.Flying || car.Hidden || car.IsBoatHull)
                {
                    m.Inside = false;
                    continue;
                }
                var p = car.transform.position - m.At;
                float along = Vector3.Dot(p, m.Along) - RotorAhead, outward = Vector3.Dot(p, m.Side);     // (measured from the plane the sails turn in)
                bool inLane = outward > 3.3f && outward < 8.4f;
                // Caught by a sail (a car in the air from the last swat is left alone until it is down).
                if (Mathf.Abs(along) < HalfDepth && Time.time > m.SwatUntil && car.Altitude < 1f && SailAt(outward, m.Angle))
                {
                    m.SwatUntil = Time.time + 1.6f;
                    m.HitThisPass = true;
                    var v = car.Rb.linearVelocity;
                    car.Rb.linearVelocity = v * 0.45f - m.Side * 9f;
                    car.Hop(2.4f, 0.8f);
                    Effects.Shake(0.6f);
                    Effects.Debris(car.transform.position + Vector3.up, Palette.Hex("F4EBD0"), 8, -m.Side * 4f + Vector3.up * 4f);
                    Sound.Play(Sfx.ImpactHeavy, car.transform.position, 1f, 0.9f);
                    PlayerSwatted?.Invoke();
                }
                // Through the kerbside lane under the disc, in one side and out the other, at speed, untouched:
                // that's threading the sails.
                bool inside = inLane && Mathf.Abs(along) <= HalfDepth + 1f;
                if (inside && !m.Inside)
                {
                    m.EnterSide = Mathf.Sign(Mathf.Abs(m.LastAlong) < 20f ? m.LastAlong : along);
                    m.HitThisPass = Time.time < m.SwatUntil;
                }
                if (!inside && m.Inside && inLane && Mathf.Sign(along) != m.EnterSide && !m.HitThisPass && car.Speed >= 10f && Time.time > m.ThreadReady)
                {
                    m.ThreadReady = Time.time + 4f;
                    Threads++;
                    Threaded?.Invoke();
                }
                m.Inside = inside;
                m.LastAlong = along;
            }
        }
    }
}

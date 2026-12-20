using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The wind tunnel: three giant caged fans in a row on the verge of a straight desert road, all blowing
    /// the same way along it, with a windsock at the far end. Drive with the wind and the car is pushed along
    /// faster than it can go by itself - and keeps the extra for a few seconds after; drive into it and it is
    /// like driving into a wall of air. Police cars are blown just the same, both ways. Nothing here is
    /// solid. Where the fans are and which way they blow come from the map seed.
    /// </summary>
    public class GiantFans : MonoBehaviour
    {
        public const int Fans = 3, TailwindBonus = 30;
        public const float FanGap = 20f, Before = 30f, After = 45f, HalfWide = 8f, Push = 14f, Drag = 9f, PolicePush = 10f, MinRide = 40f, BoostAfter = 3f, PaysEvery = 20f,
            FanOut = 11.5f, FanRadius = 3.2f, HeadwindTop = 20f, SockPast = 3f;

        class Tunnel
        {
            public Vector3 At, Wind, Side;          // the middle fan's place on the road, the way the wind blows, the verge the fans stand on
            public readonly List<Transform> Blades = new();
            public readonly List<Transform> Streaks = new();
            public Transform Sock;
            public float Ridden, Ready;
            public bool Was;
        }

        readonly List<Tunnel> _tunnels = new();

        public int Count => _tunnels.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var t in _tunnels) yield return t.At; } }
        public Vector3 Position(int i) => _tunnels[i].At;
        /// <summary>The way tunnel i blows.</summary>
        public Vector3 Wind(int i) => _tunnels[i].Wind;
        public int Rides { get; private set; }

        /// <summary>The player has ridden the wind the length of a tunnel.</summary>
        public event System.Action Tailwind;

        /// <summary>Is a point this far downwind of the middle fan, and this far across from the middle of the road, in the wind?</summary>
        public static bool InWind(float along, float across) => along > -Before && along < After && Mathf.Abs(across) < HalfWide;

        /// <summary>
        /// Where the tunnels are: the middle of a block on a straight desert road (desert both sides, straight road
        /// for three tiles each way, not a bridge, not by the railway), far from the start, from each other and from
        /// everything in avoid. wind: which way along the road it blows. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 wind, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0xFA25);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 4; y < World.MapTiles - 4; y++)
                for (int x = 4; x < World.MapTiles - 4; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    var step = eastWest ? Vector2Int.right : Vector2Int.up;
                    bool straight = true;
                    for (int k = -3; k <= 3; k++)
                        straight &= world.TileAt(t + step * k) == Tile.Road && !world.IsBridge(t + step * k);
                    if (!straight)
                        continue;
                    var c = World.TileCenter(t);
                    var across = eastWest ? Vector3.forward : Vector3.right;
                    if (world.DistrictAt(c + across * 20f) != District.Desert || world.DistrictAt(c - across * 20f) != District.Desert
                        || world.NearRail(c, 40f) || Vector3.Distance(c, start) < 120f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 62f))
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
                if (spots.Count >= 1)
                    break;
                bool eastWest = t.y % World.Block == 0;
                var c = World.TileCenter(t);
                c.y = 0f;
                var wind = (eastWest ? Vector3.right : Vector3.forward) * (rng.Next(2) == 0 ? -1f : 1f);
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                bool clear = true;
                for (int k = 0; k < Fans; k++)
                    clear &= !World.IsBlocked(c + wind * ((k - 1) * FanGap) + side * FanOut, FanRadius);
                if (clear)
                    spots.Add((c, wind, side));
            }
            return spots;
        }

        /// <summary>
        /// How much speed the wind takes off a car driving into it in this tick (with: its speed along the wind, minus
        /// here): a steady drag, and above HeadwindTop a wall - no engine pushes through faster than that.
        /// </summary>
        public static float Headwind(float with, float dt) => Drag * dt + (with < -HeadwindTop ? Mathf.Min(-with - HeadwindTop, 40f * dt) : 0f);

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var steel = Materials.For(Palette.Hex("8A8F98"));
            var dark = Materials.For(Palette.Hex("2A2D34"));
            var yellow = Materials.For(Palette.Hex("F2B62A"));
            var orange = Materials.For(Palette.Hex("FF7A1A"));
            var white = Materials.For(Palette.White);
            var air = Materials.GlowShared(new Color(1f, 1f, 1f, 0.5f));
            foreach (var (at, wind, side) in Place(world, seed, start, avoid))
            {
                var t = new Tunnel { At = at, Wind = wind, Side = side };
                for (int k = 0; k < Fans; k++)
                {
                    // A fan: a round cage on a stand, turned a little towards the road, four blades spinning in it.
                    var foot = at + wind * ((k - 1) * FanGap) + side * FanOut;
                    world.ClearScenery(foot, FanRadius + 1f);
                    var fan = new GameObject("GiantFan").transform;
                    fan.SetParent(transform, false);
                    fan.SetPositionAndRotation(foot, Quaternion.LookRotation((wind - side * 0.35f).normalized));
                    Part(fan, new Vector3(0f, 1f, -0.6f), new Vector3(1.6f, 2f, 1.2f), yellow);
                    Part(fan, new Vector3(0f, FanRadius + 1.2f, -0.5f), new Vector3(1.1f, 1.1f, 1.4f), dark);
                    for (int s = 0; s < 14; s++)
                    {
                        var q = Quaternion.Euler(0f, 0f, s * (360f / 14f));
                        var seg = Part(fan, new Vector3(0f, FanRadius + 1.2f, 0f) + q * (Vector3.up * FanRadius), new Vector3(1.5f, 0.22f, 0.9f), steel);
                        seg.localRotation = q;
                    }
                    var hub = new GameObject("Blades").transform;
                    hub.SetParent(fan, false);
                    hub.localPosition = new Vector3(0f, FanRadius + 1.2f, 0.1f);
                    for (int b = 0; b < 4; b++)
                    {
                        var q = Quaternion.Euler(0f, 0f, b * 90f);
                        var blade = Part(hub, q * (Vector3.up * FanRadius * 0.5f), new Vector3(0.7f, FanRadius * 0.95f, 0.08f), b % 2 == 0 ? white : orange);
                        blade.localRotation = q * Quaternion.Euler(0f, 18f, 0f);
                    }
                    t.Blades.Add(hub);
                }
                // The windsock, on a pole past the last fan: it stands straight out.
                // (Just past the last fan, still on the verge: 12 m further on is the middle of the cross street.)
                var pole = at + wind * (FanGap + SockPast) + side * (FanOut - 1f);
                world.ClearScenery(pole, 1.2f);
                var mast = new GameObject("Windsock").transform;
                mast.SetParent(transform, false);
                mast.SetPositionAndRotation(pole, Quaternion.LookRotation(wind));
                Part(mast, new Vector3(0f, 3f, 0f), new Vector3(0.14f, 6f, 0.14f), steel);
                t.Sock = new GameObject("Sock").transform;
                t.Sock.SetParent(mast, false);
                t.Sock.localPosition = new Vector3(0f, 5.8f, 0f);
                for (int s = 0; s < 4; s++)
                    Part(t.Sock, new Vector3(0f, 0f, 0.5f + s * 0.8f), new Vector3(0.9f - s * 0.16f, 0.9f - s * 0.16f, 0.8f), s % 2 == 0 ? orange : white);
                // Streaks of air down the road.
                for (int s = 0; s < 16; s++)
                {
                    var streak = Part(transform, Vector3.zero, new Vector3(0.07f, 0.07f, 2.6f), air);
                    streak.rotation = Quaternion.LookRotation(wind);
                    streak.position = at + wind * Mathf.Lerp(-Before, After, s / 16f) + side * ((s * 0.618f % 1f) * 2f - 1f) * (HalfWide - 1f) + Vector3.up * (0.6f + s % 4 * 0.7f);
                    t.Streaks.Add(streak);
                }
                _tunnels.Add(t);
            }
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            foreach (var t in _tunnels)
            {
                bool near = where.HasValue && new Vector2(where.Value.x - t.At.x, where.Value.z - t.At.z).sqrMagnitude < 170f * 170f;
                if (near)
                {
                    foreach (var hub in t.Blades)
                        hub.Rotate(0f, 0f, 620f * dt, Space.Self);
                    t.Sock.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 7f) * 4f, Mathf.Sin(Time.time * 5.3f) * 6f, 0f);
                    foreach (var s in t.Streaks)
                    {
                        var p = s.position + t.Wind * (42f * dt);
                        if (Vector3.Dot(p - t.At, t.Wind) > After)
                            p -= t.Wind * (Before + After);
                        s.position = p;
                    }
                }
                // The player: pushed along with the wind (top speed lifted while it lasts), held back against it.
                bool riding = false;
                if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull)
                {
                    var rel = car.transform.position - t.At;
                    if (InWind(Vector3.Dot(rel, t.Wind), Vector3.Dot(rel, t.Side)))
                    {
                        float with = Vector3.Dot(car.Velocity, t.Wind);
                        if (with > 4f)
                        {
                            riding = true;
                            car.PadBoost(0.3f);
                            car.Rb.linearVelocity += t.Wind * (Push * dt);
                            t.Ridden += with * dt;
                        }
                        else if (with < -4f)
                            car.Rb.linearVelocity += t.Wind * Headwind(with, dt);
                    }
                }
                if (!riding)
                {
                    // Out of the far end having ridden most of it: the push lasts a little longer, and it pays.
                    if (t.Was && t.Ridden >= MinRide && car != null)
                    {
                        car.PadBoost(BoostAfter);
                        if (Time.time >= t.Ready)
                        {
                            t.Ready = Time.time + PaysEvery;
                            Rides++;
                            Sound.Play(Sfx.Whoosh, null, 0.8f, 1.3f);
                            Tailwind?.Invoke();
                        }
                    }
                    t.Ridden = 0f;
                }
                t.Was = riding;
                // The police are blown just the same.
                if (!near || police == null)
                    continue;
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked)
                        continue;
                    var rel = cop.transform.position - t.At;
                    if (!InWind(Vector3.Dot(rel, t.Wind), Vector3.Dot(rel, t.Side)))
                        continue;
                    float with = Vector3.Dot(cop.Velocity, t.Wind);
                    if (Mathf.Abs(with) > 4f)
                        cop.Rb.linearVelocity += t.Wind * (with > 0f ? PolicePush * dt : Headwind(with, dt));
                }
            }
        }
    }
}

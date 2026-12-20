using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Factory smoke: a tall brick chimney on the kerb of an industrial street. Every so often it belches, and
    /// for a while a bank of grey smoke lies right across the road beside it. A car inside the bank cannot be
    /// seen: the police lose sight of it for as long as it stays in - up to a few seconds each time the bank
    /// comes down, after which they have worked out where it must be. Where the chimneys stand comes from the
    /// map seed, and when they smoke from the run clock (so a daily is the same for everybody).
    /// </summary>
    public class FactorySmoke : MonoBehaviour
    {
        // (MaxCover: short enough that, with the tail of blindness after it and the two seconds' grace the chase gives,
        // the police are never out of sight long enough to be LOST - the smoke breaks their line of sight, it does not
        // end the chase and take a star off. The subway tunnels keep the same margin.)
        public const int Sites = 2, HideBonus = 40, Puffs = 26;
        public const float MinApart = 200f, Period = 40f, On = 18f, MaxCover = 5f, BlindTail = 0.35f, HalfLong = 8f, HalfWide = 9f, ChimneyOut = 12.5f, Tall = 15f;

        static readonly Color Smoke = new Color(0.82f, 0.82f, 0.84f, 0.5f);        // (pale: dark smoke could hardly be seen over dark tarmac)

        class Site
        {
            public Vector3 At, Along, Side;         // the middle of the road beside the chimney, the way it runs, the kerb the chimney is on
            public float Offset, Strength, Covered;
            public bool WasOn, Paid, Inside;
            public Vector3 EnteredAt;
            public readonly List<Transform> Bank = new();
            public readonly List<Vector3> Drift = new();
            public Transform Plume;
        }

        readonly List<Site> _sites = new();
        float _clock;

        public int Count => _sites.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var s in _sites) yield return s.At; } }
        public Vector3 Position(int i) => _sites[i].At;
        public Vector3 Direction(int i) => _sites[i].Along;
        public bool Smoking(int i) => IsOn(_clock, _sites[i].Offset);
        /// <summary>The run clock the chimneys keep time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }
        /// <summary>Seconds until chimney i next starts to smoke (0 while it is smoking).</summary>
        public float Until(int i) => UntilOn(_clock, _sites[i].Offset);

        /// <summary>The player's car is hidden in a bank right now, and where it went in.</summary>
        public bool Covering { get; private set; }
        public Vector3 EnteredAt { get; private set; }

        /// <summary>The player has driven into a bank that is down (once each time it comes down).</summary>
        public event System.Action Hidden;

        /// <summary>Is the bank of a chimney with this offset down at this time on the run clock?</summary>
        public static bool IsOn(float clock, float offset) => clock >= offset && Mathf.Repeat(clock - offset, Period) < On;

        public static float UntilOn(float clock, float offset)
        {
            if (clock < offset)
                return offset - clock;
            float into = Mathf.Repeat(clock - offset, Period);
            return into < On ? 0f : Period - into;
        }

        /// <summary>Is a point this far along and across from the middle of a bank inside it?</summary>
        public static bool InBank(float along, float across) => Mathf.Abs(along) < HalfLong && Mathf.Abs(across) < HalfWide;

        /// <summary>
        /// Where the chimneys stand: beside an end tile of a straight industrial street (the middle tiles have the
        /// wrecking balls and the scrapyard cranes; not a bridge, not by the railway or water), clear ground for the
        /// stack, far from the start, from each other and from everything in avoid. Seeded, with when each smokes.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side, float offset)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x5A0CE);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block == World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 20f) || world.IsWater(c, 20f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 34f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3, Vector3, float)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Sites)
                    break;
                bool eastWest = t.y % World.Block == 0;
                var c = World.TileCenter(t);
                c.y = 0f;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                if (world.DistrictAt(c + side * 20f) != District.Industrial || spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart)
                    || World.IsBlocked(c + side * ChimneyOut, 2.4f))
                    continue;
                spots.Add((c, eastWest ? Vector3.right : Vector3.forward, side, 6f + (float)rng.NextDouble() * (Period - 6f)));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var brick = Materials.For(Palette.Hex("9A4A35"));
            var dark = Materials.For(Palette.Hex("5A2C22"));
            var pale = Materials.For(Palette.Hex("D8D2C4"));
            var smoke = Materials.GlowShared(Smoke);
            foreach (var (at, along, side, offset) in Place(world, seed, start, avoid))
            {
                var s = new Site { At = at, Along = along, Side = side, Offset = offset };
                world.ClearScenery(at + side * ChimneyOut, 4f);
                // The stack: square, brick, a little narrower towards the top, with a pale band and a dark rim (solid).
                var stack = new GameObject("FactoryChimney").transform;
                stack.SetParent(transform, false);
                stack.position = at + side * ChimneyOut + Vector3.up * World.Curb;
                Part(stack, PrimitiveType.Cube, new Vector3(0f, 1f, 0f), new Vector3(3.4f, 2f, 3.4f), dark);
                Part(stack, PrimitiveType.Cube, new Vector3(0f, Tall * 0.5f, 0f), new Vector3(2.4f, Tall, 2.4f), brick);
                Part(stack, PrimitiveType.Cube, new Vector3(0f, Tall - 2.2f, 0f), new Vector3(2.5f, 0.9f, 2.5f), pale);
                Part(stack, PrimitiveType.Cube, new Vector3(0f, Tall + 0.2f, 0f), new Vector3(2.8f, 0.5f, 2.8f), dark);
                var box = stack.gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 3f, 0f);
                box.size = new Vector3(3.4f, 6f, 3.4f);
                // What always comes out of the top, and the bank that lies across the road when it belches.
                s.Plume = Part(transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 3f, smoke);
                for (int k = 0; k < Puffs; k++)
                {
                    s.Bank.Add(Part(transform, PrimitiveType.Sphere, Vector3.zero, Vector3.zero, smoke));
                    // (Each puff has its own place in the bank and its own slow way of moving about it.)
                    s.Drift.Add(new Vector3(k * 0.61f % 1f * 2f - 1f, k * 0.37f % 1f, k * 0.83f % 1f * 2f - 1f));
                }
                _sites.Add(s);
            }
        }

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

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            _clock += dt;
            Covering = false;
            foreach (var s in _sites)
            {
                bool on = IsOn(_clock, s.Offset);
                if (on && !s.WasOn)
                {
                    s.Covered = 0f;
                    s.Paid = false;
                }
                s.WasOn = on;
                s.Strength = Mathf.MoveTowards(s.Strength, on ? 1f : 0f, dt * 0.8f);
                bool near = where.HasValue && new Vector2(where.Value.x - s.At.x, where.Value.z - s.At.z).sqrMagnitude < 170f * 170f;
                if (near)
                {
                    // A lazy plume off the top all the time; the bank's puffs drift about inside it and swell or thin.
                    var top = s.At + s.Side * ChimneyOut + Vector3.up * (Tall + 1.5f);
                    s.Plume.position = top + new Vector3(Mathf.Sin(Time.time * 0.7f) * 0.6f, 1.2f + Mathf.Sin(Time.time * 1.1f) * 0.4f, Mathf.Cos(Time.time * 0.5f) * 0.6f);
                    s.Plume.localScale = Vector3.one * (3f + s.Strength * 2f + Mathf.Sin(Time.time * 1.3f) * 0.4f);
                    for (int k = 0; k < s.Bank.Count; k++)
                    {
                        var d = s.Drift[k];
                        float t = Time.time * (0.12f + d.y * 0.1f) + k;
                        var p = s.At + s.Along * ((d.x + Mathf.Sin(t) * 0.25f) * (HalfLong - 1.5f)) + s.Side * ((d.z + Mathf.Cos(t * 0.8f) * 0.2f) * (HalfWide - 1f))
                                + Vector3.up * (1.6f + d.y * 3.2f + Mathf.Sin(t * 1.7f) * 0.4f);
                        s.Bank[k].position = p;
                        s.Bank[k].localScale = Vector3.one * ((4.4f + d.y * 2.6f) * s.Strength);
                    }
                }
                // The player's car in the bank, while it is thick: out of sight, for a while.
                bool inside = false;
                if (car != null && !car.Flying && s.Strength > 0.6f)
                {
                    var rel = car.transform.position - s.At;
                    inside = InBank(Vector3.Dot(rel, s.Along), Vector3.Dot(rel, s.Side)) && car.Altitude < 6f;
                }
                if (inside && !s.Inside)
                    s.EnteredAt = car.transform.position;
                s.Inside = inside;
                if (!inside)
                    continue;
                s.Covered += dt;
                if (s.Covered > MaxCover)
                    continue;                                   // (they have worked out where the car must be)
                Covering = true;
                EnteredAt = s.EnteredAt;
                if (!s.Paid)
                {
                    s.Paid = true;
                    Hidden?.Invoke();
                }
            }
        }
    }
}

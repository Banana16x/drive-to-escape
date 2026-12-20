using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Desert geysers: a vent that has broken up through the middle of a desert road, in a ring of crusted
    /// rock. Every half minute it rumbles, steams, and then blows a column of hot water forty feet into the
    /// air for a couple of seconds. A car on it then is thrown up with the water - big air for the player (and
    /// a prize), a tumble for a police car. It leaves the road wet for a while. Where the vents are and when
    /// they blow come from the map seed and the run clock, so a daily is the same for everybody.
    /// </summary>
    public class Geysers : MonoBehaviour
    {
        public const int Count = 2, AirBonus = 80, TossBonus = 40;
        public const float MinApart = 220f, Period = 30f, Warning = 4f, Blows = 2.5f, Radius = 3.2f, ColumnHeight = 13f, MaxFlight = 40f;

        class Vent
        {
            public Vector3 At, Along;
            public float Offset;            // when in each period it blows (seeded)
            public Transform Column;
            public bool Blowing, PaidThisBlow;
            public float Puff;
            public readonly HashSet<int> Thrown = new();
        }

        readonly List<Vent> _vents = new();
        static readonly Collider[] Hits = new Collider[12];
        float _clock;

        public int Total => _vents.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var v in _vents) yield return v.At; } }
        public Vector3 Position(int i) => _vents[i].At;
        public Vector3 Direction(int i) => _vents[i].Along;
        public bool Blowing(int i) => _vents[i].Blowing;
        /// <summary>Seconds until vent i next starts to blow (0 while it is blowing).</summary>
        public float Until(int i) => UntilBlow(_clock, _vents[i].Offset);
        public int Launches { get; private set; }
        /// <summary>The run clock the vents keep time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }

        /// <summary>The player has been thrown up by one (how high).</summary>
        public event System.Action<float> Launched;
        /// <summary>A police car has been thrown by one.</summary>
        public event System.Action<PoliceCar> Tossed;

        /// <summary>Is a vent with this offset blowing at this time on the run clock?</summary>
        public static bool IsBlowing(float clock, float offset) => Mathf.Repeat(clock - offset, Period) < Blows && clock >= offset;

        /// <summary>Seconds until a vent with this offset next starts to blow (0 while it is blowing).</summary>
        public static float UntilBlow(float clock, float offset)
        {
            if (clock < offset)
                return offset - clock;
            float into = Mathf.Repeat(clock - offset, Period);
            return into < Blows ? 0f : Period - into;
        }

        /// <summary>How high and how long a car going this fast is thrown: always high, never further than MaxFlight.</summary>
        public static (float height, float time) AirFor(float speed) => (8f, Mathf.Clamp(MaxFlight / Mathf.Max(speed, 1f), 0.75f, 1.8f));

        /// <summary>
        /// Where the vents are: the middle of the middle tile of a straight desert road (desert on both sides, straight
        /// road for three tiles each way, not a bridge, not by the railway or water), far from the start, from each
        /// other and from everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, float offset)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x6E75E2);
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
                        || world.NearRail(c, 30f) || world.IsWater(c, 30f) || Vector3.Distance(c, start) < 120f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 45f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3, float)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Count)
                    break;
                var c = World.TileCenter(t);
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, t.y % World.Block == 0 ? Vector3.right : Vector3.forward, 8f + (float)rng.NextDouble() * (Period - 8f)));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rock = Materials.For(Palette.Hex("B9A078"));
            var crust = Materials.For(Palette.Hex("E8DCC0"));
            var hole = Materials.For(Palette.Hex("2A2622"));
            var water = Materials.GlowShared(new Color(0.86f, 0.95f, 1f, 0.86f));
            foreach (var (at, along, offset) in Place(world, seed, start, avoid))
            {
                var v = new Vent { At = at, Along = along, Offset = offset };
                var root = new GameObject("Geyser").transform;
                root.SetParent(transform, false);
                root.position = at;
                // The vent: a dark hole in a low ring of crusted rock, pale mineral crust spilling out round it.
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0f), new Vector3(5.6f, 0.02f, 5.6f), crust);
                Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(2f, 0.03f, 2f), hole);
                for (int k = 0; k < 9; k++)
                {
                    float a = k * 40f * Mathf.Deg2Rad;
                    var p = Part(root, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 1.5f, 0.12f, Mathf.Sin(a) * 1.5f), new Vector3(0.9f, 0.24f + (k % 3) * 0.08f, 0.6f), k % 2 == 0 ? rock : crust);
                    p.localRotation = Quaternion.Euler(0f, -k * 40f + 90f, 0f);
                }
                v.Column = Part(root, PrimitiveType.Cylinder, Vector3.zero, new Vector3(2.2f, 0.01f, 2.2f), water);
                v.Column.gameObject.SetActive(false);
                _vents.Add(v);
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

        /// <summary>where: where the player is, in a car or on foot (so that nothing is put back while they stand and watch).</summary>
        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            _clock += dt;
            foreach (var v in _vents)
            {
                float away = where.HasValue ? new Vector2(where.Value.x - v.At.x, where.Value.z - v.At.z).magnitude : float.MaxValue;
                bool near = away < 150f;
                bool blowing = IsBlowing(_clock, v.Offset);
                float until = UntilBlow(_clock, v.Offset);
                if (blowing && !v.Blowing)
                {
                    v.Thrown.Clear();
                    v.PaidThisBlow = false;
                    v.Column.gameObject.SetActive(true);
                    if (near)
                    {
                        Sound.Play(Sfx.Splash, v.At, 1f, 0.6f);
                        Sound.Play(Sfx.Whoosh, v.At, 1f, 0.7f);
                        if (away < 40f)
                            Effects.Shake(0.3f);
                    }
                }
                else if (!blowing && v.Blowing)
                {
                    v.Column.gameObject.SetActive(false);
                    Hazards.Add(v.At, HazardType.Water, 8f);            // the road is left wet
                }
                v.Blowing = blowing;
                if (!near)
                    continue;
                if (!blowing)
                {
                    // About to go: a rumble, and steam out of the hole, faster and faster.
                    if (until < Warning && (v.Puff -= dt) <= 0f)
                    {
                        v.Puff = Mathf.Lerp(0.12f, 0.5f, until / Warning);
                        Effects.Dust(v.At + new Vector3(Random.Range(-0.6f, 0.6f), 0.3f, Random.Range(-0.6f, 0.6f)), Vector3.up * 3f);
                        if (until > Warning - 0.6f)
                            Sound.Play(Sfx.Thunder, v.At, 0.35f, 0.5f);
                    }
                    continue;
                }
                // The column: up fast, shivering, and down again at the end.
                float into = Mathf.Repeat(_clock - v.Offset, Period);
                float h = ColumnHeight * Mathf.Clamp01(into / 0.25f) * Mathf.Clamp01((Blows - into) / 0.4f) * (1f + Mathf.Sin(Time.time * 23f) * 0.05f);
                v.Column.localPosition = Vector3.up * (h * 0.5f);
                v.Column.localScale = new Vector3(3.1f + Mathf.Sin(Time.time * 31f) * 0.2f, Mathf.Max(0.01f, h * 0.5f), 3.1f + Mathf.Cos(Time.time * 27f) * 0.2f);
                if (Random.value < dt * 25f)
                    Effects.Splash(v.At + Vector3.up * Random.Range(0.5f, h), 6f);
                if (Random.value < dt * 12f)
                    Effects.Sparkle(v.At + Vector3.up * h, Palette.Hex("CFEFFF"), 4, 3f, Vector3.up * 4f);
                // Whoever is on it goes up with it (once each per blow).
                if (car != null && away < Radius && !car.Flying && !car.Hopping && !car.Hidden && !car.IsBoatHull && v.Thrown.Add(car.GetHashCode()))
                {
                    var (height, time) = AirFor(car.Speed);
                    car.Hop(height, time);
                    if (car.Hopping)
                    {
                        Launches++;
                        Sound.Play(Sfx.Ramp, null, 0.9f, 0.8f);
                        if (!v.PaidThisBlow)
                        {
                            v.PaidThisBlow = true;
                            Launched?.Invoke(height);
                        }
                    }
                }
                int n = Physics.OverlapSphereNonAlloc(v.At + Vector3.up, Radius - 0.6f, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var body = Hits[i].attachedRigidbody;
                    if (body == null || car != null && body == car.Rb || !body.TryGetComponent(out Car hit) || !v.Thrown.Add(hit.GetHashCode()))
                        continue;
                    hit.Bump(3.5f);
                    if (hit is PoliceCar cop && !cop.Flies && !cop.IsWrecked)
                    {
                        var away2 = body.position - v.At;
                        away2.y = 0f;
                        cop.Knock((away2.sqrMagnitude > 0.01f ? away2.normalized : v.Along) * 9f, 2f);
                        Tossed?.Invoke(cop);
                    }
                }
            }
        }
    }
}

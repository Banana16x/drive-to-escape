using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Birds on a wire: two poles either side of a straight farm road, a wire between them, and a row of fat
    /// bright birds - blue, red, yellow - sitting on it over the traffic. Sound the horn near them and they all go up at once in a
    /// flurry - and if a police car is close, one of them leaves a present on its windscreen: the car stops
    /// while the wipers do their best. The birds are back on the wire later, when nobody is about. Nothing here
    /// is solid. Where the wires are comes from the map seed.
    /// </summary>
    public class BirdsOnAWire : MonoBehaviour
    {
        public const int Wires = 2, Birds = 7, ScareBonus = 30, PresentBonus = 40;
        public const float MinApart = 200f, PoleOut = 10.5f, WireHeight = 7f, Spacing = 1.9f, HonkRange = 32f, NoticeRange = 45f, PresentRange = 60f,
            SplatFor = 2.5f, SplatShows = 6f, ComesBack = 45f, BackWhenAway = 90f, FlyTime = 5f, DropTime = 0.7f, BirdSize = 2f;

        class Bird
        {
            public Transform T, WingL, WingR;
            public Vector3 Perch, Velocity;
            public float Phase;
            public Quaternion Sits;
        }

        class Wire
        {
            public Vector3 At, Across;
            public readonly List<Bird> Birds = new();
            public float Gone = -1f;        // seconds since they went up (< 0: on the wire)
            public bool Noticed;
        }

        class Drop
        {
            public Transform T;
            public PoliceCar Cop;
            public Vector3 From;
            public float Along;
        }

        readonly List<Wire> _wires = new();
        bool _hinted;           // the player has been told to honk (once a run, whichever wire they come to first)
        readonly List<Drop> _drops = new();
        readonly List<(Transform t, float until)> _splats = new();
        Material _white;

        public int Count => _wires.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var w in _wires) yield return w.At; } }
        public Vector3 Position(int i) => _wires[i].At;
        public Vector3 Across(int i) => _wires[i].Across;
        public bool OnTheWire(int i) => _wires[i].Gone < 0f;
        public int Flurries { get; private set; }
        public int Presents { get; private set; }

        /// <summary>The player has driven up to a wire with birds on it for the first time this run.</summary>
        public event System.Action Spotted;
        /// <summary>The horn has sent a wire's birds up.</summary>
        public event System.Action WentUp;
        /// <summary>A present has landed on this police car.</summary>
        public event System.Action<PoliceCar> Present;

        /// <summary>Where bird i sits: in a row along the wire, the middle one over the middle of the road.</summary>
        public static Vector3 PerchOf(Vector3 at, Vector3 across, int i) => at + across * ((i - (Birds - 1) * 0.5f) * Spacing) + Vector3.up * WireHeight;

        /// <summary>Can the birds on a wire here hear a horn sounded there?</summary>
        public static bool InEarshot(Vector3 wire, Vector3 horn) => new Vector2(wire.x - horn.x, wire.z - horn.z).sqrMagnitude < HonkRange * HonkRange;

        /// <summary>
        /// Where the wires cross: over the middle of a straight farm road (farmland both sides, a pole on each verge
        /// on clear ground), not on a bridge or by the railway, far from the start, from each other and from
        /// everything in avoid. across: the way the wire runs. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 across)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0xB12D5);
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
                    if (world.TileAt(t) == Tile.Road && !world.IsBridge(t))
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
                if (spots.Count >= Wires)
                    break;
                var at = World.TileCenter(t);
                at.y = 0f;
                var across = t.y % World.Block == 0 ? Vector3.forward : Vector3.right;
                bool clear = !world.NearRail(at, 16f) && Vector3.Distance(at, start) > 100f;
                foreach (float s in new[] { -1f, 1f })
                    clear = clear && world.DistrictAt(at + across * (s * (PoleOut + 4f))) == District.Farm && !World.IsBlocked(at + across * (s * PoleOut), 1.6f)
                            && !world.IsWater(at + across * (s * PoleOut));
                if (!clear || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), at) < 30f) || spots.Exists(s => Vector3.Distance(s.Item1, at) < MinApart))
                    continue;
                spots.Add((at, across));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var wood = Materials.For(Palette.Hex("6E4A2A"));
            var cable = Materials.For(Palette.Hex("1D1F26"));
            // (Bright ones: dark birds do not show against the tarmac under them.)
            var feathers = new[] { Materials.For(Palette.Hex("3F8BFF")), Materials.For(Palette.Hex("E8412F")), Materials.For(Palette.Hex("FFD21F")) };
            var beak = Materials.For(Palette.Hex("FF9A1E"));
            _white = Materials.For(Palette.Hex("F7F3E8"));
            foreach (var (at, across) in Place(world, seed, start, avoid))
            {
                var w = new Wire { At = at, Across = across };
                var root = new GameObject("WireOfBirds").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(at, Quaternion.LookRotation(across));       // local z runs along the wire
                foreach (float s in new[] { -1f, 1f })
                {
                    // A pole on each verge, with a short cross-arm at the top.
                    world.ClearScenery(at + across * (s * PoleOut), 2f);
                    Part(root, PrimitiveType.Cylinder, new Vector3(0f, (WireHeight + 0.5f) * 0.5f, s * PoleOut), new Vector3(0.6f, (WireHeight + 0.5f) * 0.5f, 0.6f), wood, true);
                    Part(root, PrimitiveType.Cube, new Vector3(0f, WireHeight - 0.2f, s * PoleOut), new Vector3(2f, 0.3f, 0.3f), wood, true);
                }
                Part(root, PrimitiveType.Cube, new Vector3(0f, WireHeight - 0.06f, 0f), new Vector3(0.16f, 0.16f, PoleOut * 2f), cable, false);
                for (int i = 0; i < Birds; i++)
                {
                    var dark = feathers[i % feathers.Length];
                    // A bird (drawn big): a fat body, a head, an orange beak, two wings folded until it flies.
                    var b = new Bird { Perch = PerchOf(at, across, i) + Vector3.up * (0.3f * BirdSize), Phase = i * 1.7f };
                    b.T = new GameObject("Bird").transform;
                    b.T.SetParent(transform, false);
                    b.T.localScale = Vector3.one * BirdSize;
                    Part(b.T, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.55f, 0.5f, 0.8f), dark, false);
                    Part(b.T, PrimitiveType.Sphere, new Vector3(0f, 0.3f, 0.3f), new Vector3(0.38f, 0.38f, 0.38f), dark, false);
                    Part(b.T, PrimitiveType.Cube, new Vector3(0f, 0.28f, 0.54f), new Vector3(0.1f, 0.1f, 0.2f), beak, false);
                    b.WingL = Part(b.T, PrimitiveType.Cube, new Vector3(-0.3f, 0.05f, 0f), new Vector3(0.7f, 0.06f, 0.45f), dark, false);
                    b.WingR = Part(b.T, PrimitiveType.Cube, new Vector3(0.3f, 0.05f, 0f), new Vector3(0.7f, 0.06f, 0.45f), dark, false);
                    // They sit looking up and down the road, turn and turn about.
                    b.Sits = Quaternion.LookRotation(Vector3.Cross(Vector3.up, across) * (i % 2 == 0 ? 1f : -1f));
                    Sit(b);
                    w.Birds.Add(b);
                }
                _wires.Add(w);
            }
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, bool shadow)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            if (!shadow)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static void Sit(Bird b)
        {
            b.T.gameObject.SetActive(true);
            b.T.localScale = Vector3.one * BirdSize;
            b.T.SetPositionAndRotation(b.Perch, b.Sits);
            b.WingL.localRotation = Quaternion.Euler(0f, 0f, 75f);       // folded down the sides
            b.WingR.localRotation = Quaternion.Euler(0f, 0f, -75f);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void OnDestroy()
        {
            // (A splat rides on a police car, not under this object: take it away with the rest.)
            foreach (var (t, _) in _splats)
                if (t != null)
                    Destroy(t.gameObject);
        }

        /// <summary>
        /// The horn has been sounded here: every wire in earshot with birds on it empties, and the nearest police
        /// car to it (if one is close) is in for a present. True if any birds went up.
        /// </summary>
        public bool Honk(Vector3 at, IReadOnlyList<PoliceCar> police)
        {
            bool any = false;
            foreach (var w in _wires)
            {
                if (w.Gone >= 0f || !InEarshot(w.At, at))
                    continue;
                any = true;
                w.Gone = 0f;
                w.Noticed = true;
                _hinted = true;         // (they know)
                Flurries++;
                foreach (var b in w.Birds)
                {
                    var away = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    b.Velocity = away * Random.Range(4f, 9f) + Vector3.up * Random.Range(3f, 5.5f);
                }
                Sound.Play(Sfx.Whoosh, w.At, 0.8f, 1.5f);
                Sound.Play(Sfx.ClownHorn, w.At, 0.4f, 2.4f);        // squawk
                WentUp?.Invoke();
                // The present: for the nearest police car on the road near the wire.
                PoliceCar target = null;
                float best = PresentRange * PresentRange;
                if (police != null)
                    foreach (var cop in police)
                    {
                        if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet)      // (held up in the air: nothing would land on it)
                            continue;
                        float d = Flat(cop.transform.position - w.At).sqrMagnitude;
                        if (d < best)
                        {
                            best = d;
                            target = cop;
                        }
                    }
                if (target == null)
                    continue;
                var blob = new GameObject("Present").transform;
                blob.SetParent(transform, false);
                Part(blob, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.7f, _white, false);
                var from = w.At + Vector3.up * (WireHeight + 2f);
                blob.position = from;
                _drops.Add(new Drop { T = blob, Cop = target, From = from });
            }
            return any;
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            foreach (var w in _wires)
            {
                float away = where.HasValue ? Flat(where.Value - w.At).magnitude : float.MaxValue;
                if (w.Gone < 0f)
                {
                    if (away < 150f)
                        foreach (var b in w.Birds)          // looking about, bobbing a little
                            b.T.SetPositionAndRotation(b.Perch + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 1.3f + b.Phase)) * 0.06f),
                                b.Sits * Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.7f + b.Phase) * 25f, 0f));
                    if (!_hinted && !w.Noticed && car != null && !car.Flying && away < NoticeRange)
                    {
                        w.Noticed = true;
                        _hinted = true;
                        Spotted?.Invoke();
                    }
                    continue;
                }
                w.Gone += dt;
                if (w.Gone < FlyTime + dt)
                {
                    // Up and away, flapping hard, smaller and smaller, gone.
                    float left = Mathf.Clamp01((FlyTime - w.Gone) / 1.2f);
                    foreach (var b in w.Birds)
                    {
                        if (left <= 0f)
                        {
                            b.T.gameObject.SetActive(false);
                            continue;
                        }
                        b.T.position += b.Velocity * dt;
                        b.T.rotation = Quaternion.LookRotation(Flat(b.Velocity));
                        b.T.localScale = Vector3.one * (BirdSize * left);
                        float flap = Mathf.Sin(Time.time * 26f + b.Phase) * 55f;
                        b.WingL.localRotation = Quaternion.Euler(0f, 0f, flap);
                        b.WingR.localRotation = Quaternion.Euler(0f, 0f, -flap);
                    }
                }
                else if (w.Gone > ComesBack && away > BackWhenAway)
                {
                    w.Gone = -1f;
                    foreach (var b in w.Birds)
                        Sit(b);
                }
            }
            // Presents on their way down: each follows its police car and lands on the windscreen.
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                var d = _drops[i];
                if (d.Cop == null || d.Cop.IsWrecked || d.Cop.HeldByMagnet)
                {
                    Destroy(d.T.gameObject);
                    _drops.RemoveAt(i);
                    continue;
                }
                d.Along += dt / DropTime;
                var to = d.Cop.transform.position + Vector3.up * 1.3f;
                d.T.position = Vector3.Lerp(d.From, to, d.Along) + Vector3.up * (Mathf.Sin(Mathf.Clamp01(d.Along) * Mathf.PI) * 1.5f);
                if (d.Along < 1f)
                    continue;
                _drops.RemoveAt(i);
                // Splat: on the car, and it goes along with it until the wipers have won.
                d.T.SetParent(d.Cop.transform, false);
                d.T.localPosition = new Vector3(0f, 1.25f, 0.7f);
                d.T.localRotation = Quaternion.identity;
                d.T.localScale = new Vector3(2.2f, 0.25f, 1.9f);
                _splats.Add((d.T, Time.time + SplatShows));
                d.Cop.Disable(SplatFor);
                Presents++;
                Sound.Play(Sfx.Pop, d.Cop.transform.position, 0.9f, 0.6f);
                Effects.Debris(d.Cop.transform.position + Vector3.up * 1.4f, Palette.White, 8, Vector3.up * 3f);
                Present?.Invoke(d.Cop);
            }
            for (int i = _splats.Count - 1; i >= 0; i--)
            {
                var (t, until) = _splats[i];
                if (t != null && Time.time < until)
                    continue;
                if (t != null)
                    Destroy(t.gameObject);
                _splats.RemoveAt(i);
            }
        }
    }
}

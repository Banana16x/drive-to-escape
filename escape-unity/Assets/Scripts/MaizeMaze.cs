using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The maize field: a square of maize taller than the car in the corner of a farm away from the barn, with
    /// a golden scarecrow standing in the middle of it, head and shoulders above the crop. The car ploughs its
    /// own path through - every stalk it touches goes down and stays down - and so do the police. Reach the
    /// scarecrow for a prize (once a run; then it is only straw). With the police after the car, driving in
    /// among the stalks hides it from them for a few seconds. Nothing here is solid. The stalks stand up again
    /// much later, when nobody is about. Which farm comes from the map seed.
    /// </summary>
    public class MaizeMaze : MonoBehaviour
    {
        public const int Across = 10, GoldBonus = 100;
        public const float Spacing = 2f, Half = Across * Spacing * 0.5f, InQuarter = 12f, Tall = 3f, Reach = 1.7f, FindRadius = 2.6f, DeepIn = 2.5f, CoverFor = 3.5f,
            CoverEvery = 40f, RegrowAfter = 75f, RegrowWhenAway = 110f, KeepClear = 20f, MinSpeed = 1f, StandsClear = 4.5f, GrazingClear = Half + 10f;       // StandsClear: a windmill's tower stands on the verge just beyond a field's corner

        Vector3 _centre;
        readonly Transform[] _stalks = new Transform[Across * Across];
        readonly float[] _down = new float[Across * Across];       // seconds since it went down (< 0: standing)
        Transform _scarecrow;
        readonly List<MeshRenderer> _gold = new();
        bool _inside;
        float _oldest = -1f, _rustle;
        int _flat;

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        /// <summary>How many stalks are down.</summary>
        public int Flattened => _flat;
        /// <summary>The golden scarecrow has been reached.</summary>
        public bool Found { get; private set; }

        /// <summary>The player's car has driven in among the stalks (where it went in).</summary>
        public event System.Action<Vector3> Entered;
        /// <summary>The player has reached the golden scarecrow.</summary>
        public event System.Action Reached;

        /// <summary>Where stalk (ix, iz) of the field stands.</summary>
        public static Vector3 StalkAt(Vector3 centre, int ix, int iz) =>
            centre + new Vector3((ix + 0.5f) * Spacing - Half, 0f, (iz + 0.5f) * Spacing - Half);

        /// <summary>Is a point inside the field, at least margin in from its edge?</summary>
        public static bool Inside(Vector3 centre, Vector3 p, float margin) => Mathf.Abs(p.x - centre.x) < Half - margin && Mathf.Abs(p.z - centre.z) < Half - margin;

        /// <summary>Does the stalk in the very middle have to give way to the scarecrow? (The middle four do.)</summary>
        public static bool ScarecrowStandsHere(int ix, int iz) => (ix == Across / 2 - 1 || ix == Across / 2) && (iz == Across / 2 - 1 || iz == Across / 2);

        /// <summary>
        /// Which farm, and which quarter of it: a quarter of a farm block with nothing solid in it (the barn has one of
        /// the four), away from the railway, the start and everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 centre) =>
            Place(world, seed, start, avoid, null, out centre);

        /// <summary>The same; grazing: where the cattle graze (solid cows, and they walk about) - the maize keeps GrazingClear from the middle of each ground.</summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> grazing, out Vector3 centre)
        {
            var cows = new List<Vector3>();
            if (grazing != null)
                cows.AddRange(grazing);
            var rng = new System.Random(seed ^ 0x3A12E);
            centre = default;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Farm)
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            foreach (var c in blocks)
            {
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int q = (first + k) % 4;
                    var p = c + new Vector3(q % 2 == 0 ? -InQuarter : InQuarter, 0f, q / 2 == 0 ? -InQuarter : InQuarter);
                    if (world.DistrictAt(p) != District.Farm || world.TileAt(World.TileOf(p)) != Tile.Lot || World.IsBlocked(p, Half + StandsClear) || world.IsWater(p, Half)
                        || world.NearRail(p, Half + 6f) || Vector3.Distance(p, start) < 80f
                        || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < KeepClear)
                        || cows.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < GrazingClear))
                        continue;
                    centre = p;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> grazing = null)
        {
            if (!Place(world, seed, start, avoid, grazing, out _centre))
                return;
            world.ClearScenery(_centre, Half * 1.45f);
            var stalk = Materials.For(Palette.Hex("4E9A34"));
            var cob = Materials.For(Palette.Hex("E9C43C"));
            for (int iz = 0; iz < Across; iz++)
                for (int ix = 0; ix < Across; ix++)
                {
                    int i = iz * Across + ix;
                    _down[i] = -1f;
                    if (ScarecrowStandsHere(ix, iz))
                        continue;
                    // A clump of stalks: a tall green block with a yellow tuft, each a little different.
                    var t = new GameObject("Maize").transform;
                    t.SetParent(transform, false);
                    t.SetPositionAndRotation(StalkAt(_centre, ix, iz) + Vector3.up * World.LotGround, Quaternion.Euler(0f, (ix * 37 + iz * 61) % 90, 0f));
                    float h = Tall + ((ix * 7 + iz * 13) % 5) * 0.12f;
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h * 0.5f, 0f), new Vector3(1.5f, h, 1.5f), stalk);
                    Part(t, PrimitiveType.Cube, new Vector3(0f, h + 0.15f, 0f), new Vector3(0.9f, 0.3f, 0.9f), cob);
                    _stalks[i] = t;
                }
            // The golden scarecrow in the middle: a post, a cross-arm, a round head and a hat - all gold, a head taller than the maize.
            _scarecrow = new GameObject("GoldenScarecrow").transform;
            _scarecrow.SetParent(transform, false);
            _scarecrow.position = _centre + Vector3.up * World.LotGround;
            var gold = Materials.Emissive(Palette.Hex("F2C230"), 1.6f);
            _gold.Add(Part(_scarecrow, PrimitiveType.Cube, new Vector3(0f, 2.2f, 0f), new Vector3(0.3f, 4.4f, 0.3f), gold));
            _gold.Add(Part(_scarecrow, PrimitiveType.Cube, new Vector3(0f, 3.5f, 0f), new Vector3(3f, 0.3f, 0.3f), gold));
            _gold.Add(Part(_scarecrow, PrimitiveType.Cube, new Vector3(0f, 3.1f, 0f), new Vector3(1.2f, 1.3f, 0.5f), gold));
            _gold.Add(Part(_scarecrow, PrimitiveType.Sphere, new Vector3(0f, 4.4f, 0f), new Vector3(1f, 1f, 1f), gold));
            _gold.Add(Part(_scarecrow, PrimitiveType.Cylinder, new Vector3(0f, 4.95f, 0f), new Vector3(1.5f, 0.06f, 1.5f), gold));
            _gold.Add(Part(_scarecrow, PrimitiveType.Cylinder, new Vector3(0f, 5.2f, 0f), new Vector3(0.8f, 0.25f, 0.8f), gold));
            Exists = true;
        }

        static MeshRenderer Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Everything standing within Reach of this point goes down. True if anything did.</summary>
        bool Plough(Vector3 p, Vector3 velocity)
        {
            bool any = false;
            int cx = Mathf.FloorToInt((p.x - _centre.x + Half) / Spacing), cz = Mathf.FloorToInt((p.z - _centre.z + Half) / Spacing);
            for (int iz = Mathf.Max(0, cz - 1); iz <= Mathf.Min(Across - 1, cz + 1); iz++)
                for (int ix = Mathf.Max(0, cx - 1); ix <= Mathf.Min(Across - 1, cx + 1); ix++)
                {
                    int i = iz * Across + ix;
                    if (_stalks[i] == null || _down[i] >= 0f || Flat(StalkAt(_centre, ix, iz) - p).sqrMagnitude > Reach * Reach)
                        continue;
                    _down[i] = 0f;
                    _flat++;
                    any = true;
                    // Down the way the car is going.
                    var way = Flat(velocity).sqrMagnitude > 0.5f ? Flat(velocity).normalized : Vector3.forward;
                    _stalks[i].rotation = Quaternion.LookRotation(way);
                }
            return any;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _centre).magnitude : float.MaxValue;
            // Stalks on their way down, and (much later, with nobody about) standing up again.
            if (_flat > 0)
            {
                _oldest = -1f;
                bool regrow = away > RegrowWhenAway;
                for (int i = 0; i < _down.Length; i++)
                {
                    if (_down[i] < 0f)
                        continue;
                    float before = _down[i];
                    _down[i] += dt;
                    if (before < 0.25f)
                    {
                        float k = Mathf.Clamp01(_down[i] / 0.2f);
                        _stalks[i].localScale = new Vector3(1f + k * 0.25f, Mathf.Lerp(1f, 0.07f, k), 1f + k * 0.5f);
                    }
                    // (Not up through a car left standing in the field - the player's, parked, or a police car's.)
                    else if (regrow && _down[i] > RegrowAfter
                             && !Physics.CheckSphere(StalkAt(_centre, i % Across, i / Across) + Vector3.up * 1.4f, 1.15f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        _down[i] = -1f;
                        _flat--;
                        _stalks[i].localScale = Vector3.one;
                        continue;
                    }
                    _oldest = Mathf.Max(_oldest, _down[i]);
                }
            }
            if (away > 60f)
            {
                _inside = false;
                return;
            }
            _rustle -= dt;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 2f;
            if (driving && car.Speed >= MinSpeed && Plough(car.transform.position, car.Velocity) && _rustle <= 0f)
            {
                _rustle = 0.12f;
                Effects.Debris(car.transform.position + Vector3.up * 0.8f, Palette.Hex("4E9A34"), 3, car.Velocity * 0.3f + Vector3.up * 3f);
                Sound.Play(Sfx.Thud, car.transform.position, 0.25f, 1.9f);
            }
            if (police != null)
                foreach (var cop in police)
                    if (cop != null && !cop.Flies && !cop.IsBoat && cop.Speed >= MinSpeed && Inside(_centre, cop.transform.position, -Reach))
                        Plough(cop.transform.position, cop.Velocity);
            // In among the stalks (well in, not brushing the edge): the police may lose sight of the car.
            bool inside = driving && Inside(_centre, car.transform.position, DeepIn);
            if (inside && !_inside)
                Entered?.Invoke(car.transform.position);
            if (inside || !driving || !Inside(_centre, car.transform.position, 0f))
                _inside = inside;
            // The scarecrow: reached by whoever gets right up to it, in a car or on foot.
            if (!Found && where.HasValue && Flat(where.Value - _centre).sqrMagnitude < FindRadius * FindRadius)
            {
                Found = true;
                var straw = Materials.For(Palette.Hex("C9A227"));
                foreach (var r in _gold)
                    r.sharedMaterial = straw;
                Sound.Play(Sfx.Quest, null, 0.9f);
                Effects.Sparkle(_centre + Vector3.up * 3.5f, Palette.Hex("F2C230"), 30, 6f, Vector3.up * 4f);
                Reached?.Invoke();
            }
        }
    }
}

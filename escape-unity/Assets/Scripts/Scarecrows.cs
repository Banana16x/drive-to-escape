using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Scarecrows in the farm fields, a little way in from the road, each with a few crows sitting on it.
    /// Drive through the fence and knock one down and a cloud of crows goes up, wheeling and climbing - and
    /// for a few seconds nobody chasing can see the car through them. The scarecrow is stood back up later.
    /// Nothing here is solid. Where they stand comes from the map seed.
    /// </summary>
    public class Scarecrows : MonoBehaviour
    {
        public const int Count = 5, ScareBonus = 30, Crows = 16;
        public const float MinApart = 120f, InField = 15f, KnockSpeed = 4f, StandsUpAfter = 120f, CoverFor = 4f, CoverEvery = 45f;
        const float FallTime = 0.35f, CrowLife = 5.5f;

        class Crow
        {
            public Transform T, Wings;
            public Vector3 Vel, Centre;
            public float Phase, Life;
        }

        class Scarecrow
        {
            public Vector3 At;
            public Quaternion Facing;
            public Transform Pivot;
            public readonly List<Transform> Perched = new();
            public float Fall = -1f, Timer;         // Fall: -1 standing, 0..1 going over, 1 down
            public Vector3 Axis;
        }

        readonly List<Scarecrow> _all = new();
        readonly List<Crow> _crows = new();
        readonly Stack<Crow> _spare = new();
        Material _black, _beak;

        public int Total => _all.Count;
        public int Knocked { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var s in _all) yield return s.At; } }
        public Vector3 Position(int i) => _all[i].At;
        public bool Standing(int i) => _all[i].Fall < 0f;
        public int CrowsUp => _crows.Count;

        /// <summary>The player has knocked one down (where), and its crows are up.</summary>
        public event System.Action<Vector3> Scared;

        /// <summary>
        /// Where they stand: in a farm field, InField metres from the middle of a straight road (clear ground, not by
        /// the railway or water), far from the start, from each other and from everything in avoid. toRoad: the way
        /// it faces. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 toRoad)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x5CA2EC0);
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
                var side = (t.y % World.Block == 0 ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var at = c + side * InField;
                if (world.DistrictAt(at) != District.Farm || world.DistrictAt(at + side * 6f) != District.Farm || world.NearRail(at, 10f) || world.IsWater(at, 8f)
                    || Vector3.Distance(at, start) < 90f || World.IsBlocked(at, 2.2f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), at) < 30f)
                    || spots.Exists(s => Vector3.Distance(s.Item1, at) < MinApart))
                    continue;
                spots.Add((at, -side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _black = Materials.For(Palette.Hex("1A1A1E"));
            _beak = Materials.For(Palette.Hex("F2B830"));
            var wood = Materials.For(Palette.Hex("7A5230"));
            var shirt = Materials.For(Palette.Hex("C0392B"));
            var jeans = Materials.For(Palette.Hex("3A5A8A"));
            var straw = Materials.For(Palette.Hex("E3C25A"));
            var sack = Materials.For(Palette.Hex("D9B77E"));
            var hat = Materials.For(Palette.Hex("4A3320"));
            foreach (var (at, toRoad) in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, 3f);
                var s = new Scarecrow { At = at, Facing = Quaternion.LookRotation(toRoad) };
                s.Pivot = new GameObject("Scarecrow").transform;
                s.Pivot.SetParent(transform, false);
                s.Pivot.SetPositionAndRotation(at, s.Facing);
                // Drawn big (nearly four metres to the top of the hat): it has to be seen from the road.
                Part(s.Pivot, PrimitiveType.Cube, new Vector3(0f, 1.6f, 0f), new Vector3(0.2f, 3.2f, 0.2f), wood);
                Part(s.Pivot, PrimitiveType.Cube, new Vector3(0f, 2.45f, 0f), new Vector3(3f, 0.16f, 0.16f), wood);
                Part(s.Pivot, PrimitiveType.Cube, new Vector3(0f, 2.1f, 0f), new Vector3(1.15f, 1.2f, 0.55f), shirt);
                foreach (float x in new[] { -1f, 1f })
                {
                    Part(s.Pivot, PrimitiveType.Cube, new Vector3(x * 0.98f, 2.45f, 0f), new Vector3(0.8f, 0.44f, 0.44f), shirt);
                    Part(s.Pivot, PrimitiveType.Cube, new Vector3(x * 1.5f, 2.45f, 0f), new Vector3(0.3f, 0.34f, 0.34f), straw);
                }
                Part(s.Pivot, PrimitiveType.Cube, new Vector3(0f, 1.1f, 0f), new Vector3(0.95f, 0.9f, 0.5f), jeans);
                Part(s.Pivot, PrimitiveType.Cube, new Vector3(0f, 0.58f, 0f), new Vector3(1.05f, 0.22f, 0.56f), straw);
                Part(s.Pivot, PrimitiveType.Sphere, new Vector3(0f, 3.1f, 0f), new Vector3(0.85f, 0.85f, 0.85f), sack);
                Part(s.Pivot, PrimitiveType.Cylinder, new Vector3(0f, 3.48f, 0f), new Vector3(1.4f, 0.04f, 1.4f), hat);
                Part(s.Pivot, PrimitiveType.Cylinder, new Vector3(0f, 3.72f, 0f), new Vector3(0.75f, 0.24f, 0.75f), hat);
                // Three crows sitting on it: one on each arm and one on the hat.
                foreach (var perch in new[] { new Vector3(-1.2f, 2.62f, 0f), new Vector3(1.15f, 2.62f, 0f), new Vector3(0.1f, 4.02f, 0f) })
                {
                    var crow = MakeCrow(s.Pivot, out _);
                    crow.localPosition = perch;
                    crow.localRotation = Quaternion.Euler(0f, perch.x * 40f, 0f);
                    s.Perched.Add(crow);
                }
                _all.Add(s);
            }
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        Transform MakeCrow(Transform parent, out Transform wings)
        {
            var crow = new GameObject("Crow").transform;
            crow.SetParent(parent, false);
            Part(crow, PrimitiveType.Cube, Vector3.zero, new Vector3(0.34f, 0.3f, 0.8f), _black);
            Part(crow, PrimitiveType.Cube, new Vector3(0f, 0.05f, 0.5f), new Vector3(0.1f, 0.1f, 0.24f), _beak);
            wings = Part(crow, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0f), new Vector3(0.5f, 0.06f, 0.5f), _black);       // (folded; spread in flight)
            return crow;
        }

        void Scare(Scarecrow s, Vector3 carVelocity)
        {
            var dir = new Vector3(carVelocity.x, 0f, carVelocity.z);
            dir = dir.sqrMagnitude > 0.01f ? dir.normalized : s.Facing * Vector3.forward;
            s.Fall = 0f;
            s.Axis = Vector3.Cross(Vector3.up, dir);
            s.Timer = StandsUpAfter;
            foreach (var p in s.Perched)
                p.gameObject.SetActive(false);
            // The crows: up off the scarecrow and out of the field around it, wheeling as they climb.
            for (int i = 0; i < Crows; i++)
            {
                Crow c;
                if (_spare.Count > 0)
                {
                    c = _spare.Pop();
                    c.T.gameObject.SetActive(true);
                }
                else
                {
                    c = new Crow();
                    c.T = MakeCrow(transform, out c.Wings);
                }
                float a = i * (360f / Crows) + Random.Range(-10f, 10f);
                var outward = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                c.Centre = s.At;
                c.T.position = s.At + outward * Random.Range(0.4f, i < 3 ? 1.4f : 5f) + Vector3.up * (i < 3 ? 2.8f : 0.4f);
                c.Vel = outward * Random.Range(3f, 7f) + Vector3.up * Random.Range(6f, 10f);
                c.Phase = Random.Range(0f, 6f);
                c.Life = CrowLife;
                c.T.localScale = Vector3.one * 1.3f;
                _crows.Add(c);
            }
            Effects.Dust(s.At, dir * 3f);
            Sound.Play(Sfx.Thud, s.At, 0.6f, 1.1f);
            Sound.Play(Sfx.Whoosh, s.At + Vector3.up * 3f, 1f, 1.9f);
            Knocked++;
            Scared?.Invoke(s.At);
        }

        /// <summary>where: where the player is, in a car or on foot (so that nothing is put back while they stand and watch).</summary>
        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            foreach (var s in _all)
            {
                float away = where.HasValue ? new Vector2(where.Value.x - s.At.x, where.Value.z - s.At.z).magnitude : float.MaxValue;
                if (s.Fall < 0f)
                {
                    if (car != null && away < 2.1f && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 2.5f && car.Speed >= KnockSpeed)
                        Scare(s, car.Velocity);
                    else if (away < 140f)
                        for (int i = 0; i < s.Perched.Count; i++)
                            s.Perched[i].localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.7f + i * 2f) * 8f, s.Perched[i].localPosition.x * 40f, 0f);     // a peck now and then
                    continue;
                }
                if (s.Fall < 1f)
                {
                    s.Fall = Mathf.Min(1f, s.Fall + dt / FallTime);
                    s.Pivot.rotation = Quaternion.AngleAxis(86f * s.Fall * s.Fall, s.Axis) * s.Facing;
                    continue;
                }
                // Stood back up, crows and all, when nobody is near enough to see.
                if ((s.Timer -= dt) <= 0f && away > 100f)
                {
                    s.Fall = -1f;
                    s.Pivot.rotation = s.Facing;
                    foreach (var p in s.Perched)
                        p.gameObject.SetActive(true);
                }
            }
            for (int i = _crows.Count - 1; i >= 0; i--)
            {
                var c = _crows[i];
                // Climbing, and turning about the field as they go.
                var rel = c.T.position - c.Centre;
                var round = Vector3.Cross(Vector3.up, new Vector3(rel.x, 0f, rel.z)).normalized;
                c.Vel += (round * 5f + Vector3.up * 1.5f) * dt;
                c.Vel = Vector3.ClampMagnitude(c.Vel, 14f);
                c.T.position += c.Vel * dt;
                var flat = new Vector3(c.Vel.x, 0f, c.Vel.z);
                if (flat.sqrMagnitude > 0.01f)
                    c.T.rotation = Quaternion.LookRotation(flat);
                c.Wings.localScale = new Vector3(0.6f + Mathf.Abs(Mathf.Sin(Time.time * 16f + c.Phase)) * 1.5f, 0.06f, 0.5f);       // flapping
                if ((c.Life -= dt) < 0.6f)
                    c.T.localScale = Vector3.one * (1.3f * Mathf.Max(0f, c.Life / 0.6f));
                if (c.Life <= 0f)
                {
                    c.T.gameObject.SetActive(false);
                    _spare.Push(c);
                    _crows.RemoveAt(i);
                }
            }
        }
    }
}

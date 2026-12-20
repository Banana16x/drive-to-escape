using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Mirages: out in the desert, a little way back from the road, an oasis - three palms round a blue pool,
    /// shimmering in the heat, not quite solid to look at. Drive (or walk) up to it and it is gone with a pop:
    /// it was never there. It is back later, when nobody is near. Worth a few points for being fooled. Where
    /// they appear comes from the map seed.
    /// </summary>
    public class Mirages : MonoBehaviour
    {
        public const int Count = 3, FooledBonus = 25;
        public const float MinApart = 200f, Back = 25f, Vanishes = 11f, ComesBack = 90f, PopTime = 0.25f;

        class Mirage
        {
            public Vector3 At;
            public Transform Root;
            public float Gone = -1f, Phase;      // Gone: seconds since it vanished (< 0: there)
        }

        readonly List<Mirage> _all = new();

        public int Total => _all.Count;
        public int Fooled { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var m in _all) yield return m.At; } }
        public Vector3 Position(int i) => _all[i].At;
        public bool There(int i) => _all[i].Gone < 0f;

        /// <summary>The player has driven up to one and it has vanished.</summary>
        public event System.Action Vanished;

        /// <summary>
        /// Where they appear: Back metres from the middle of a straight desert road, on open desert, far from the
        /// start, from each other and from everything in avoid. Seeded.
        /// </summary>
        public static List<Vector3> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x312A6E);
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
            var spots = new List<Vector3>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Count)
                    break;
                var c = World.TileCenter(t);
                var side = (t.y % World.Block == 0 ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var at = c + side * Back;
                at.y = 0f;
                if (world.DistrictAt(at) != District.Desert || world.DistrictAt(at + side * 8f) != District.Desert || world.NearRail(at, 12f)
                    || Vector3.Distance(at, start) < 100f || World.IsBlocked(at, 6.5f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), at) < 32f)
                    || spots.Exists(s => Vector3.Distance(s, at) < MinApart))
                    continue;
                spots.Add(at);
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            // (Everything a little see-through: it is not really there.)
            var water = Materials.GlowShared(new Color(0.35f, 0.75f, 1f, 0.8f));
            var trunk = Materials.GlowShared(new Color(0.55f, 0.4f, 0.24f, 0.85f));
            var leaf = Materials.GlowShared(new Color(0.25f, 0.7f, 0.3f, 0.85f));
            var grass = Materials.GlowShared(new Color(0.5f, 0.8f, 0.45f, 0.7f));
            foreach (var at in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, 7f);
                var m = new Mirage { At = at, Phase = _all.Count * 1.9f };
                m.Root = new GameObject("Mirage").transform;
                m.Root.SetParent(transform, false);
                m.Root.position = at;
                Part(m.Root, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), new Vector3(11f, 0.03f, 9f), grass, Quaternion.identity);
                Part(m.Root, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(7f, 0.03f, 5.5f), water, Quaternion.identity);
                for (int k = 0; k < 3; k++)
                {
                    // A palm: a leaning trunk in three lengths, a crown of six fronds.
                    float a = k * 120f + 30f;
                    var p = Quaternion.Euler(0f, a, 0f) * (Vector3.forward * 4.4f);
                    var lean = Quaternion.Euler(8f + k * 4f, a, 0f);
                    for (int s = 0; s < 3; s++)
                    {
                        Part(m.Root, PrimitiveType.Cylinder, p + lean * Vector3.up * 1.1f, new Vector3(0.5f - s * 0.08f, 1.1f, 0.5f - s * 0.08f), trunk, lean);
                        p += lean * Vector3.up * 2.2f;
                        lean = Quaternion.Euler(6f, 0f, 0f) * lean;
                    }
                    for (int f = 0; f < 6; f++)
                    {
                        var q = Quaternion.Euler(-22f, f * 60f, 0f);
                        Part(m.Root, PrimitiveType.Cube, p + q * (Vector3.forward * 1.5f), new Vector3(0.9f, 0.1f, 3f), leaf, q);
                    }
                }
                _all.Add(m);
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

        public void Tick(float dt, Vector3? where)
        {
            foreach (var m in _all)
            {
                float away = where.HasValue ? new Vector2(where.Value.x - m.At.x, where.Value.z - m.At.z).magnitude : float.MaxValue;
                if (m.Gone < 0f)
                {
                    // Shimmering in the heat - and gone the moment anyone gets near.
                    if (away < 220f)
                        m.Root.localScale = new Vector3(1f + Mathf.Sin(Time.time * 2.1f + m.Phase) * 0.02f, 1f + Mathf.Sin(Time.time * 3.3f + m.Phase) * 0.05f, 1f);
                    if (away < Vanishes)
                    {
                        m.Gone = 0f;
                        Fooled++;
                        Sound.Play(Sfx.Pop, m.At, 0.8f, 0.7f);
                        Effects.Sparkle(m.At + Vector3.up * 2f, Palette.Hex("9FE0FF"), 16, 5f, Vector3.up * 2f);
                        Vanished?.Invoke();
                    }
                    continue;
                }
                m.Gone += dt;
                if (m.Gone < PopTime)
                    m.Root.localScale = Vector3.one * (1f - m.Gone / PopTime);
                else if (m.Root.gameObject.activeSelf)
                    m.Root.gameObject.SetActive(false);
                if (m.Gone > ComesBack && away > 120f)
                {
                    m.Gone = -1f;
                    m.Root.gameObject.SetActive(true);
                    m.Root.localScale = Vector3.one;
                }
            }
        }
    }
}

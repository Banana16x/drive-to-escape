using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Neon squares painted over a few downtown junctions. Drift points earned while you're
    /// sliding inside one count double. The outline pulses between pink and cyan.
    /// </summary>
    public class DriftZones : MonoBehaviour
    {
        const int Count = 5;
        const float Half = 7.2f;
        public const float Multiplier = 2f;

        readonly List<Vector3> _centres = new();
        readonly List<Material> _mats = new();
        public IReadOnlyList<Vector3> Centres => _centres;

        /// <summary>Seeded from the world, so a daily challenge's map always has the same zones.</summary>
        public void Init(World world, int seed)
        {
            var rng = new System.Random(seed ^ 0x2D71F7);
            for (int tries = 0; tries < 400 && _centres.Count < Count; tries++)
            {
                int bx = rng.Next(1, World.BlocksPerSide), by = rng.Next(1, World.BlocksPerSide);
                var tile = new Vector2Int(bx * World.Block, by * World.Block);
                var c = World.TileCenter(tile);
                c.y = 0f;
                if (world.TileAt(tile) != Tile.Road || world.DistrictAt(c + new Vector3(10f, 0f, 10f)) != District.Downtown
                    || world.NearRail(c, 12f) || _centres.Exists(o => Vector3.Distance(o, c) < 100f))
                    continue;
                Build(c);
                _centres.Add(c);
            }
        }

        void Build(Vector3 c)
        {
            var mat = Materials.Glow(new Color(1f, 0.3f, 0.85f, 0.9f));
            _mats.Add(mat);
            var fill = Materials.Glow(new Color(1f, 0.3f, 0.85f, 0.12f));
            _mats.Add(fill);
            foreach (var (pos, size) in new[]
            {
                (new Vector3(0f, 0f, Half), new Vector3(Half * 2f + 0.8f, 0.03f, 0.8f)),
                (new Vector3(0f, 0f, -Half), new Vector3(Half * 2f + 0.8f, 0.03f, 0.8f)),
                (new Vector3(Half, 0f, 0f), new Vector3(0.8f, 0.03f, Half * 2f + 0.8f)),
                (new Vector3(-Half, 0f, 0f), new Vector3(0.8f, 0.03f, Half * 2f + 0.8f)),
            })
                Slab(c + pos + Vector3.up * 0.05f, size, mat);
            Slab(c + Vector3.up * 0.04f, new Vector3(Half * 2f, 0.02f, Half * 2f), fill);
        }

        void Slab(Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Is p inside a drift zone?</summary>
        public bool Contains(Vector3 p)
        {
            foreach (var c in _centres)
                if (Mathf.Abs(p.x - c.x) < Half && Mathf.Abs(p.z - c.z) < Half)
                    return true;
            return false;
        }

        void OnDestroy()
        {
            foreach (var m in _mats)
                if (m != null) Destroy(m);
        }

        void Update()
        {
            // Pink to cyan and back.
            float k = Mathf.PingPong(Time.time * 0.6f, 1f);
            var edge = Color.Lerp(new Color(1f, 0.3f, 0.85f, 0.9f), new Color(0.2f, 0.95f, 1f, 0.9f), k);
            for (int i = 0; i < _mats.Count; i++)
            {
                var c = edge;
                if (i % 2 == 1) c.a = 0.2f + 0.08f * Mathf.Sin(Time.time * 4f);
                _mats[i].color = c;
            }
        }
    }
}

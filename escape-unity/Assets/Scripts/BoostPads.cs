using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Nitro boost pads: glowing chevron strips across the long straights between
    /// junctions. Drive over one the way the arrows point and you get a kick of speed
    /// and a splash of nitro. Built as one combined mesh for the whole map.
    /// </summary>
    public class BoostPads : MonoBehaviour
    {
        const int Count = 44;
        const float PadLength = 7f, PadHalfWidth = 3.4f, Spacing = 140f, Kick = 13f, NitroGift = 0.1f;

        struct Pad
        {
            public Vector3 Centre, Dir;      // Dir: the way the arrows point
        }

        readonly List<Pad> _pads = new();
        Mesh _mesh;
        float _cooldown;

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var p in _pads)
                    yield return p.Centre;
            }
        }

        public void Init(World world)
        {
            var spots = new List<(Vector3 centre, Vector3 along)>();
            for (int by = 0; by < World.BlocksPerSide; by++)
            for (int bx = 0; bx < World.BlocksPerSide; bx++)
            {
                // The middle tile of the road along each block's south (x) and west (z) edge.
                spots.Add((World.TileCenter(new Vector2Int(bx * World.Block + 2, by * World.Block)), Vector3.right));
                spots.Add((World.TileCenter(new Vector2Int(bx * World.Block, by * World.Block + 2)), Vector3.forward));
            }
            for (int i = spots.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (spots[i], spots[j]) = (spots[j], spots[i]);
            }
            var mb = new MeshBuilder();
            foreach (var (centre, along) in spots)
            {
                if (_pads.Count >= Count * 2)
                    break;
                var tile = World.TileOf(centre);
                if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || world.IsWater(centre) || world.NearRail(centre, 10f)
                    || World.IsBlocked(centre, 1f) || Vector3.Distance(centre, world.SpawnPosition) < 30f)
                    continue;
                bool spaced = true;
                foreach (var p in _pads)
                    if (Vector3.Distance(p.Centre, centre) < Spacing)
                    {
                        spaced = false;
                        break;
                    }
                if (!spaced)
                    continue;
                // One pad per side: traffic keeps right, so the right-hand half points along +along.
                var right = Vector3.Cross(Vector3.up, along);         // +along's right-hand side
                var a = new Pad { Centre = centre + right * 3.6f, Dir = along };
                var b = new Pad { Centre = centre - right * 3.6f, Dir = -along };
                _pads.Add(a);
                _pads.Add(b);
                AddPad(mb, a);
                AddPad(mb, b);
            }
            var (mesh, mats) = mb.Commit("BoostPads", c => c == Palette.Nitro ? Materials.Emissive(c, 1.8f) : Materials.For(c));
            _mesh = mesh;
            var go = new GameObject("PadMesh");
            go.transform.SetParent(transform, false);
            _filter = go.AddComponent<MeshFilter>();
            _filter.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer = mr;
        }

        MeshFilter _filter;
        MeshRenderer _renderer;

        /// <summary>
        /// The pads go wherever chance puts them, so they give way to what the map seed has put on the road: any pad
        /// within radius of one of these spots is taken up. Returns how many went.
        /// </summary>
        public int RemoveNear(IEnumerable<Vector3> spots, float radius)
        {
            if (spots == null || _filter == null)
                return 0;
            int removed = 0;
            foreach (var spot in spots)
                removed += _pads.RemoveAll(p => new Vector2(p.Centre.x - spot.x, p.Centre.z - spot.z).sqrMagnitude <= radius * radius);
            if (removed == 0)
                return 0;
            var mb = new MeshBuilder();
            foreach (var p in _pads)
                AddPad(mb, p);
            var (mesh, mats) = mb.Commit("BoostPads", c => c == Palette.Nitro ? Materials.Emissive(c, 1.8f) : Materials.For(c));
            if (_mesh != null)
                Destroy(_mesh);
            _mesh = mesh;
            _filter.sharedMesh = mesh;
            _renderer.sharedMaterials = mats;
            return removed;
        }

        static void AddPad(MeshBuilder mb, Pad p)
        {
            var dark = Palette.Hex("1D2A3A");
            var side = Vector3.Cross(Vector3.up, p.Dir);
            Box(mb, p.Centre, p.Dir, side, -PadLength / 2f, PadLength / 2f, -PadHalfWidth, PadHalfWidth, 0.03f, 0.06f, dark);
            // Three pixel chevrons pointing along Dir.
            for (int c = 0; c < 3; c++)
            {
                float tip = -1.6f + c * 2.2f;
                for (int k = -3; k <= 3; k++)
                {
                    float back = tip - Mathf.Abs(k) * 0.45f;
                    Box(mb, p.Centre, p.Dir, side, back - 0.5f, back, k * 0.85f - 0.42f, k * 0.85f + 0.42f, 0.06f, 0.09f, Palette.Nitro);
                }
            }
        }

        /// <summary>An axis-aligned box given in the pad's own frame (u along Dir, v across).</summary>
        static void Box(MeshBuilder mb, Vector3 centre, Vector3 dir, Vector3 side, float u0, float u1, float v0, float v1, float y0, float y1, Color c)
        {
            var p0 = centre + dir * u0 + side * v0;
            var p1 = centre + dir * u1 + side * v1;
            var min = new Vector3(Mathf.Min(p0.x, p1.x), y0, Mathf.Min(p0.z, p1.z));
            var max = new Vector3(Mathf.Max(p0.x, p1.x), y1, Mathf.Max(p0.z, p1.z));
            var b = new Bounds();
            b.SetMinMax(min, max);
            Voxel.AddBox(mb, b, c);
        }

        /// <summary>One frame: a car driving over a pad the right way gets boosted. True when it fired.</summary>
        public bool Tick(PlayerCar car, float dt)
        {
            _cooldown -= dt;
            if (car == null || car.Flying || car.Hopping || _cooldown > 0f)
                return false;
            var pos = car.transform.position;
            foreach (var p in _pads)
            {
                var d = pos - p.Centre;
                var side = Vector3.Cross(Vector3.up, p.Dir);
                if (Mathf.Abs(Vector3.Dot(d, p.Dir)) > PadLength / 2f || Mathf.Abs(Vector3.Dot(d, side)) > PadHalfWidth)
                    continue;
                var fwd = car.transform.forward;
                fwd.y = 0f;
                if (Vector3.Dot(fwd.normalized, p.Dir) < 0.5f || Vector3.Dot(car.Rb.linearVelocity, p.Dir) < 2f)
                    continue;                                   // wrong way, or reversing over it: nothing happens
                _cooldown = 0.8f;
                var v = car.Rb.linearVelocity;
                float along = Vector3.Dot(v, fwd.normalized);
                car.Rb.linearVelocity = v + fwd.normalized * Mathf.Max(0f, Mathf.Min(Kick, 60f - along));
                car.AddNitro(NitroGift);
                car.PadBoost(1.2f);                             // the speed limit lifts for a moment, so the kick sticks
                Effects.Sparkle(pos + Vector3.up * 0.5f, Palette.Nitro, 24, 2.5f, -fwd * 6f);
                Sound.Play(Sfx.Whoosh, null, 0.9f, 1.4f);
                Effects.Shake(0.15f);
                return true;
            }
            return false;
        }

        void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
        }
    }
}

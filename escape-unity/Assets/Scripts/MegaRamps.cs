using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Mega ramps: huge striped kickers where a road runs into the river with no bridge.
    /// Hit one fast enough and you're launched clean across the water to the road on the
    /// far side ("RIVER JUMP!"); too slow and it's a swim.
    /// </summary>
    public class MegaRamps : MonoBehaviour
    {
        public const float MinSpeed = 24f, LaunchSpeed = 46f, Height = 11f;
        const int MaxRamps = 4;

        struct MegaRamp
        {
            public Vector3 Pos, Dir;
            public float Gap;            // water to clear, metres
        }

        readonly List<MegaRamp> _ramps = new();

        public IEnumerable<Vector3> Positions
        {
            get
            {
                foreach (var r in _ramps)
                    yield return r.Pos;
            }
        }

        public void Init(World world)
        {
            var found = new List<MegaRamp>();
            // Roads along X sit on tile rows that are multiples of Block: walk each one looking
            // for a road that stops at the river and starts again on the other side.
            for (int ty = World.Block; ty < World.MapTiles - World.Block; ty += World.Block)
            {
                if (world.FerryWest is { } ferry && ferry.y == ty)
                    continue;                                    // the ferry runs here: no river ramps on its street
                int x = 0;
                while (x < World.MapTiles - 1)
                {
                    var here = new Vector2Int(x, ty);
                    var next = new Vector2Int(x + 1, ty);
                    if (world.TileAt(here) == Tile.Road && !world.IsBridge(here) && !world.IsWater(World.TileCenter(here))
                        && world.IsWater(World.TileCenter(next)) && world.TileAt(next) != Tile.Road)
                    {
                        int end = x + 1;
                        while (end < World.MapTiles && world.IsWater(World.TileCenter(new Vector2Int(end, ty))) && world.TileAt(new Vector2Int(end, ty)) != Tile.Road)
                            end++;
                        int width = end - (x + 1);
                        var far = new Vector2Int(end, ty);
                        if (width >= 4 && width <= 12 && end < World.MapTiles && world.TileAt(far) == Tile.Road && !world.IsWater(World.TileCenter(far)))
                        {
                            float gap = width * World.TileSize;
                            // One from each bank.
                            found.Add(new MegaRamp { Pos = World.TileCenter(here) + Vector3.right * 2f, Dir = Vector3.right, Gap = gap });
                            found.Add(new MegaRamp { Pos = World.TileCenter(far) - Vector3.right * 2f, Dir = Vector3.left, Gap = gap });
                        }
                        x = end;
                        continue;
                    }
                    x++;
                }
            }
            for (int i = found.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (found[i], found[j]) = (found[j], found[i]);
            }
            foreach (var r in found)
            {
                if (_ramps.Count >= MaxRamps)
                    break;
                if (world.NearRail(r.Pos, 6f) || _ramps.Exists(o => Vector3.Distance(o.Pos, r.Pos) < 100f))
                    continue;
                _ramps.Add(r);
                Build(r);
            }
        }

        void Build(MegaRamp r)
        {
            var root = new GameObject("MegaRamp").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(r.Pos, Quaternion.LookRotation(r.Dir));
            var yellow = Palette.Hex("F2C230");
            var black = Palette.Hex("1E1F24");
            // A stepped wedge 7 m wide and 9 m long rising to 2.6 m, in hazard stripes.
            const int steps = 9;
            for (int i = 0; i < steps; i++)
            {
                float h = 0.3f + i * 0.26f;
                var c = i % 2 == 0 ? yellow : black;
                Box(root, new Vector3(0f, h / 2f, -4.5f + i + 0.5f), new Vector3(7f, h, 1f), c);
            }
            foreach (float x in new[] { -3.7f, 3.7f })
                Box(root, new Vector3(x, 1.4f, 0f), new Vector3(0.3f, 2.8f, 9f), Palette.Hex("C9D1DB"));
            // Chevrons on a board at the lip, glowing so you can find it at night.
            var board = Box(root, new Vector3(0f, 4.2f, 4.6f), new Vector3(5f, 1.4f, 0.2f), Palette.Hex("E2483C"));
            board.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(Palette.Hex("E2483C"), 1.2f);
            foreach (float x in new[] { -2.6f, 2.6f })
                Box(root, new Vector3(x, 1.8f, 4.6f), new Vector3(0.25f, 3.6f, 0.25f), Palette.Hex("8A8F98"));
        }

        static Transform Box(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
            return go.transform;
        }

        /// <summary>The ramp the car is on (heading the right way), with the gap it must clear.</summary>
        public bool OnRamp(Vector3 pos, Vector3 forward, out Vector3 dir, out float gap)
        {
            foreach (var r in _ramps)
            {
                var to = pos - r.Pos;
                to.y = 0f;
                float along = Vector3.Dot(to, r.Dir);
                float across = Vector3.Dot(to, Vector3.Cross(Vector3.up, r.Dir));
                if (along > -4.5f && along < 4.5f && Mathf.Abs(across) < 3.6f && Vector3.Dot(forward, r.Dir) > 0.7f)
                {
                    dir = r.Dir;
                    gap = r.Gap;
                    return true;
                }
            }
            dir = default;
            gap = 0f;
            return false;
        }
    }
}

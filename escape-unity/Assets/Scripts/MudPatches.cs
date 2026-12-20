using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Mud across the road by the farm gates: where the tractors come out, one side of the road (both its
    /// lanes) is churned to mud for a few metres. In it the player has little grip, is dragged down to a
    /// town speed and throws mud everywhere; a police car bogs right down to a crawl. The other side of
    /// the road is clean - going round is the point. The mud itself is a hazard patch (Hazards.cs), so
    /// the cars' own code does the slipping. Seeded.
    /// </summary>
    public class MudPatches : MonoBehaviour
    {
        public const int Count = 6, BogBonus = 25;
        public const float MinApart = 120f, HalfLength = 4.6f;
        /// <summary>How fast a car can go in it: the player is dragged down to this, the police to a crawl.</summary>
        public const float PlayerSpeed = 14f, PoliceSpeed = 5f;

        class Patch
        {
            public Vector3 At, Along, Side;         // the middle of the mud; the way the road runs; from the road's middle out to the gate
            public readonly HashSet<int> Bogged = new();
        }

        readonly List<Patch> _patches = new();
        float _spray;
        bool _playerIn;

        public IEnumerable<Vector3> Positions { get { foreach (var p in _patches) yield return p.At; } }
        public int Total => _patches.Count;

        /// <summary>The player has just driven into mud.</summary>
        public event System.Action Entered;
        /// <summary>A police car is bogged down in a patch (once per car per patch).</summary>
        public event System.Action<PoliceCar> CopBogged;

        /// <summary>
        /// Where the mud is: the middle tile of a straight road with a farm field on the muddy side, far from the start,
        /// each other and everything in avoid. at: the middle of the road. side: towards the field and its gate. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x03D0A7C5);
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
                    if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 14f) || world.IsWater(c, 14f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 55f))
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
                if (spots.Count >= Count)
                    break;
                var c = World.TileCenter(t);
                bool eastWest = t.y % World.Block == 0;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                if (world.DistrictAt(c + side * 20f) != District.Farm || spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, eastWest ? Vector3.right : Vector3.forward, side));
            }
            return spots;
        }

        /// <summary>Is p in the mud of a patch whose road-centre is at, on the side given?</summary>
        public static bool InMud(Vector3 at, Vector3 along, Vector3 side, Vector3 p)
        {
            var rel = p - at;
            float a = Vector3.Dot(rel, along), o = Vector3.Dot(rel, side);
            return Mathf.Abs(a) <= HalfLength && o >= 0.2f && o <= 7.4f;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var mud = Materials.For(Palette.Hex("5A4028"));
            var darker = Materials.For(Palette.Hex("46301E"));
            var wood = Materials.For(Palette.Hex("8A5A3A"));
            foreach (var (at, along, side) in Place(world, seed, start, avoid))
            {
                var patch = new Patch { At = at + side * 3.8f, Along = along, Side = side };
                _patches.Add(patch);
                // The slippery part: a grid of hazard patches over both lanes of this side (they never dry up).
                foreach (float o in new[] { 2.6f, 5.5f })            // (2.4 m circles: the inner ones stop just short of the centre line)
                    foreach (float a in new[] { -3.1f, 0f, 3.1f })
                        Hazards.Add(at + side * o + along * a, HazardType.Mud, 1e7f);
                // Over them, the look of it: a churned brown mass with ruts, trailing off towards the gate.
                var root = new GameObject("Mud").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(at, Quaternion.LookRotation(along));
                float s = Vector3.Dot(Vector3.Cross(Vector3.up, along), side) > 0f ? 1f : -1f;      // local +x or -x is the muddy side
                Slab(root, new Vector3(s * 3.8f, 0.05f, 0f), new Vector3(7.2f, 0.04f, HalfLength * 2f), mud, 0f);
                Slab(root, new Vector3(s * 3.4f, 0.06f, HalfLength + 0.6f), new Vector3(5.6f, 0.04f, 2.2f), mud, 14f);
                Slab(root, new Vector3(s * 4.2f, 0.06f, -HalfLength - 0.6f), new Vector3(5.2f, 0.04f, 2.2f), mud, -11f);
                Slab(root, new Vector3(s * 9f, 0.07f, 0f), new Vector3(4f, 0.04f, 3.4f), mud, 0f);                   // the track out through the gate
                foreach (float x in new[] { 2.2f, 3.6f, 5.4f, 6.6f })
                    Slab(root, new Vector3(s * x, 0.085f, 0f), new Vector3(0.35f, 0.02f, HalfLength * 2f + 1.6f), darker, x * 2f - 8f);
                // The gate: two posts and a gate hanging open.
                foreach (float z in new[] { -2.1f, 2.1f })
                    Slab(root, new Vector3(s * 10.4f, 0.8f, z), new Vector3(0.3f, 1.6f, 0.3f), wood, 0f);
                var gate = new GameObject("Gate").transform;
                gate.SetParent(root, false);
                gate.localPosition = new Vector3(s * 10.4f, 0.75f, 2.1f);
                gate.localRotation = Quaternion.Euler(0f, s * 70f, 0f);
                foreach (float y in new[] { -0.4f, 0f, 0.4f })
                    Slab(gate, new Vector3(0f, y, -1.9f), new Vector3(0.1f, 0.14f, 3.8f), wood, 0f);
                Slab(gate, new Vector3(0f, 0f, -1.9f), new Vector3(0.1f, 0.14f, 3.9f), wood, 0f).localRotation = Quaternion.Euler(13f, 0f, 0f);
            }
        }

        static Transform Slab(Transform parent, Vector3 local, Vector3 size, Material mat, float yaw)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            // The player: mud flying off the wheels, and a word of warning on the way in.
            bool inMud = car != null && !car.Flying && !car.Hopping && !car.IsBoatHull && Hazards.At(car.transform.position) == HazardType.Mud;
            if (inMud && !_playerIn)
                Entered?.Invoke();
            _playerIn = inMud;
            if (inMud && car.Speed > 3f && (_spray -= dt) <= 0f)
            {
                _spray = 0.07f;
                var back = car.transform.position - car.transform.forward * 1.8f + car.transform.right * Random.Range(-1f, 1f);
                Effects.Debris(back + Vector3.up * 0.3f, Palette.Hex("5A4028"), 2, -car.Velocity * 0.25f + Vector3.up * Random.Range(3f, 6f));
            }
            if (police == null)
                return;
            foreach (var p in _patches)
                foreach (var cop in police)
                    if (cop != null && !cop.Flies && !cop.IsWrecked && Hazards.At(cop.transform.position) == HazardType.Mud
                        && Vector3.Distance(cop.transform.position, p.At) < 8f && p.Bogged.Add(cop.GetHashCode()))
                    {
                        Effects.Debris(cop.transform.position + Vector3.up * 0.4f, Palette.Hex("5A4028"), 10, Vector3.up * 5f);
                        CopBogged?.Invoke(cop);
                    }
        }
    }
}

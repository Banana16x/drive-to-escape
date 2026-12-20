using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Floating ramps out in the middle of the river: a plank kicker with a slope on each side, moored
    /// between four orange buoys. Hit one in a boat (or the hover car) at speed, upstream or downstream,
    /// and it throws the boat into the air for points. They sit on straight reaches well away from the
    /// bridges and the ferry, so every jump comes down in open water. Placed from the map's seed.
    /// </summary>
    public class WaterRamps : MonoBehaviour
    {
        public const int Max = 3, JumpBonus = 100;
        public const float MinSpeed = 9f, HalfWidth = 4.6f, HalfLength = 3.6f, ClearWater = 44f, MaxFlight = 38f;

        class Ramp
        {
            public Transform T;
            public Vector3 At;
            public float Ready, Phase;
        }

        readonly List<Ramp> _ramps = new();

        public IEnumerable<Vector3> Positions { get { foreach (var r in _ramps) yield return r.At; } }
        public int Count => _ramps.Count;
        public int Jumps { get; private set; }

        /// <summary>A boat has taken off from one (its speed in m/s).</summary>
        public event System.Action<float> Jumped;

        /// <summary>
        /// Where the ramps float: mid-channel on reaches where the river runs straight for a block either way and no
        /// bridge crosses within a block, with open water ClearWater metres upstream and downstream. They lie along
        /// the river (north-south). avoid: the ferry's landings. Seeded.
        /// </summary>
        public static List<Vector3> Place(World world, int seed, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x0B0A7A11);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            // The river's west block on each row (it is two blocks wide), or -1.
            int West(int by)
            {
                if (by < World.SeaRows || by >= World.BlocksPerSide)
                    return -1;
                for (int bx = 0; bx < World.BlocksPerSide - 1; bx++)
                    if (world.DistrictAt(World.BlockCenter(bx, by)) == District.Water && world.DistrictAt(World.BlockCenter(bx + 1, by)) == District.Water)
                        return bx;
                return -1;
            }
            var spots = new List<Vector3>();
            for (int by = World.SeaRows + 1; by < World.BlocksPerSide - 1; by++)
            {
                int bx = West(by);
                if (bx < 0 || West(by - 1) != bx || West(by + 1) != bx)
                    continue;                                   // the channel jogs sideways here
                var c = (World.BlockCenter(bx, by) + World.BlockCenter(bx + 1, by)) * 0.5f;
                c.y = 0f;
                // No bridge on the street at either end of this block, and clear water all the way a jump can carry.
                bool clear = true;
                foreach (float dz in new[] { -ClearWater, -ClearWater * 0.5f, 0f, ClearWater * 0.5f, ClearWater })
                    clear &= world.IsBoatWater(c + Vector3.forward * dz, 7f) && !world.UnderBridge(c + Vector3.forward * dz);
                foreach (int line in new[] { by, by + 1 })
                    for (int k = 0; k < World.Block * 2; k++)
                        clear &= !world.IsBridge(new Vector2Int(bx * World.Block + k, line * World.Block));
                if (!clear || keep.Exists(p => Mathf.Abs(p.z - c.z) < 50f))
                    continue;
                spots.Add(c);
            }
            // A seeded pick of Max of them, spread out.
            for (int i = spots.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (spots[i], spots[j]) = (spots[j], spots[i]);
            }
            var chosen = new List<Vector3>();
            foreach (var s in spots)
                if (chosen.Count < Max && !chosen.Exists(p => Vector3.Distance(p, s) < 150f))
                    chosen.Add(s);
            return chosen;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            var plank = Materials.For(Palette.Hex("B98A4E"));
            var dark = Materials.For(Palette.Hex("7A5A30"));
            var stripe = Materials.For(Palette.Hex("D8322A"));
            var buoy = Materials.For(Palette.Hex("F2662B"));
            var white = Materials.For(Palette.White);
            int n = 0;
            foreach (var at in Place(world, seed, avoid))
            {
                var root = new GameObject("WaterRamp").transform;
                root.SetParent(transform, false);
                root.position = at + Vector3.up * (World.SeaLevel + 0.15f);
                // Two slopes meeting at a ridge 1.9 m up: take it from either side.
                const float rise = 1.9f;
                float slope = Mathf.Sqrt(HalfLength * HalfLength + rise * rise);
                float tilt = Mathf.Atan2(rise, HalfLength) * Mathf.Rad2Deg;
                foreach (float z in new[] { -1f, 1f })
                {
                    Part(root, PrimitiveType.Cube, new Vector3(0f, rise * 0.5f, z * HalfLength * 0.5f), new Vector3(HalfWidth * 2f, 0.25f, slope), plank, Quaternion.Euler(z * tilt, 0f, 0f));
                    Part(root, PrimitiveType.Cube, new Vector3(0f, 0.12f, z * (HalfLength - 0.25f)), new Vector3(HalfWidth * 2f, 0.3f, 0.5f), stripe, Quaternion.identity);      // the lip at the waterline
                    foreach (float x in new[] { -1f, 1f })
                    {
                        Part(root, PrimitiveType.Sphere, new Vector3(x * (HalfWidth + 0.9f), 0.2f, z * (HalfLength + 0.6f)), Vector3.one * 1.3f, buoy, Quaternion.identity);
                        Part(root, PrimitiveType.Cube, new Vector3(x * (HalfWidth + 0.9f), 0.9f, z * (HalfLength + 0.6f)), new Vector3(0.12f, 1.1f, 0.12f), white, Quaternion.identity);
                    }
                }
                Part(root, PrimitiveType.Cube, new Vector3(0f, rise + 0.05f, 0f), new Vector3(HalfWidth * 2f, 0.2f, 0.5f), white, Quaternion.identity);       // the ridge
                foreach (float x in new[] { -1f, 1f })
                    Part(root, PrimitiveType.Cube, new Vector3(x * HalfWidth, rise * 0.45f, 0f), new Vector3(0.25f, rise * 0.9f, HalfLength * 1.5f), dark, Quaternion.identity);   // side boards
                _ramps.Add(new Ramp { T = root, At = at, Phase = n++ * 1.7f });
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

        public void Tick(float dt, PlayerCar car)
        {
            foreach (var r in _ramps)
            {
                // Riding the swell.
                r.T.position = r.At + Vector3.up * (World.SeaLevel + 0.15f + Mathf.Sin(Time.time * 1.3f + r.Phase) * 0.12f);
                if (car == null || car.Flying || car.Hopping || car.Hidden || Time.time < r.Ready || !(car.IsBoatHull || car.Vehicle.Amphibious))
                    continue;
                var rel = car.transform.position - r.At;
                float along = car.Velocity.z;                    // (the ramps lie north-south)
                if (Mathf.Abs(rel.x) > HalfWidth || Mathf.Abs(rel.z) > HalfLength || Mathf.Abs(along) < MinSpeed)
                    continue;
                // Only on the way up: coming at the ridge, not already past it.
                if (rel.z * along > 0f)
                    continue;
                r.Ready = Time.time + 2f;
                float speed = car.Speed;
                car.Hop(3.4f + speed * 0.06f, Mathf.Min(1f + speed * 0.012f, MaxFlight / speed));      // (never further than the water that was checked)
                Jumps++;
                Effects.Splash(r.At, 1.5f);
                Sound.Play(Sfx.Ramp, null, 1f, 1.1f);
                Sound.Play(Sfx.Splash, r.At, 0.8f, 1f);
                Effects.Shake(0.3f);
                Jumped?.Invoke(speed);
            }
        }
    }
}

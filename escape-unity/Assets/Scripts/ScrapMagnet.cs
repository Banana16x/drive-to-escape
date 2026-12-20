using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The scrapyard magnet: a yard crane on the kerb of an industrial street, its jib out over the road, a
    /// great round electromagnet hanging over the kerb lanes, and a heap of scrap beneath the jib on the
    /// pavement. The scrap merchant has no love for the police: a police car that passes under the magnet is
    /// plucked off the road, carried in along the jib and dropped on the heap, finished. One at a time, and
    /// the magnet takes a breather between cars; tanks and the boss are too heavy for it. The player is never
    /// touched. Where the cranes stand comes from the map seed.
    /// </summary>
    public class ScrapMagnet : MonoBehaviour
    {
        public const int Sites = 2, ScrapBonus = 120;
        public const float MinApart = 180f, LaneOut = 3.6f, HeapOut = 9.8f, MastOut = 13f, Hangs = 6.2f, Carry = 5f, GrabRadius = 2.5f,
            LowerTime = 0.3f, LiftTime = 1.1f, CarryTime = 1.3f, DropTime = 0.35f, Breather = 6f;

        enum Stage { Idle, Lowering, Lifting, Carrying, Dropping, Returning }

        class Site
        {
            public Vector3 At, Along, Side;         // the middle of the road, the way it runs, the kerb the crane is on
            public Vector3 Spot, Heap;              // the ground under the magnet at rest, and the middle of the scrap heap
            public Transform Magnet, Cable;
            public Stage Stage;
            public float Timer, Ready;
            public PoliceCar Held;
            public Quaternion HeldFacing;
            public float JibY;
        }

        readonly List<Site> _sites = new();

        public int Count => _sites.Count;
        public int Scrapped { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var s in _sites) yield return s.At; } }
        public Vector3 Position(int i) => _sites[i].At;
        public Vector3 Direction(int i) => _sites[i].Along;
        /// <summary>The spot on the road under magnet i.</summary>
        public Vector3 Spot(int i) => _sites[i].Spot;
        public Vector3 Heap(int i) => _sites[i].Heap;
        public bool Busy(int i) => _sites[i].Stage != Stage.Idle;
        public bool Resting(int i) => _sites[i].Stage == Stage.Idle && Time.time < _sites[i].Ready;

        /// <summary>The magnet has a police car.</summary>
        public event System.Action<PoliceCar> Caught;
        /// <summary>It has been dropped on the heap.</summary>
        public event System.Action<PoliceCar> Dropped;

        /// <summary>Will the magnet lift this kind of unit? (Not the heavy ones, and nothing that flies or floats.)</summary>
        public static bool Lifts(PursuitUnit unit) => unit is not (PursuitUnit.Tank or PursuitUnit.Juggernaut or PursuitUnit.Helicopter or PursuitUnit.Boat);

        /// <summary>
        /// Where the cranes stand: the middle tile of a straight north-south industrial street (the wrecking balls have
        /// the east-west ones; not a bridge, not by the railway or water), with room on one pavement for the heap and
        /// the mast, far from the start, from each other and from everything in avoid. side: the kerb the crane is on.
        /// Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x3A63E7);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    if (x % World.Block != 0 || y % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    if (world.NearRail(c, 20f) || world.IsWater(c, 20f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 40f))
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
                if (spots.Count >= Sites)
                    break;
                var c = World.TileCenter(t);
                var side = Vector3.right * (rng.Next(2) == 0 ? -1f : 1f);
                if (world.DistrictAt(c + side * 20f) != District.Industrial || spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart)
                    || World.IsBlocked(c + side * HeapOut, 2.2f) || World.IsBlocked(c + side * MastOut, 1.6f))
                    continue;
                spots.Add((c, Vector3.forward, side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var yellow = Materials.For(Palette.Hex("F2B62A"));
            var dark = Materials.For(Palette.Hex("2A2D34"));
            var grey = Materials.For(Palette.Hex("8A8F98"));
            var red = Materials.For(Palette.Hex("C8322A"));
            var rust = new[] { Materials.For(Palette.Hex("8A4B2A")), Materials.For(Palette.Hex("6E5A4A")), Materials.For(Palette.Hex("A0562E")), Materials.For(Palette.Hex("5A6470")) };
            foreach (var (at, along, side) in Place(world, seed, start, avoid))
            {
                var s = new Site { At = at, Along = along, Side = side, Spot = at + side * LaneOut, Heap = at + side * HeapOut, JibY = Hangs + 5.2f };
                world.ClearScenery(at + side * 11.5f, 5f);
                // The crane: a mast on the pavement (solid), a cab up it, and the jib out over the road. (Local z points
                // from the mast out towards the middle of the road.)
                var crane = new GameObject("ScrapCrane").transform;
                crane.SetParent(transform, false);
                crane.SetPositionAndRotation(at + side * MastOut + Vector3.up * World.Curb, Quaternion.LookRotation(-side));
                Part(crane, PrimitiveType.Cube, new Vector3(0f, s.JibY * 0.5f, 0f), new Vector3(1.4f, s.JibY, 1.4f), yellow);
                Part(crane, PrimitiveType.Cube, new Vector3(0f, s.JibY - 1.6f, 0.2f), new Vector3(2.3f, 1.7f, 2.3f), grey);
                Part(crane, PrimitiveType.Cube, new Vector3(0f, s.JibY + 0.3f, (MastOut - LaneOut + 1.5f) * 0.5f - 1.5f), new Vector3(0.8f, 0.7f, MastOut - LaneOut + 4.5f), yellow);
                Part(crane, PrimitiveType.Cube, new Vector3(0f, s.JibY - 0.2f, -2.6f), new Vector3(1.6f, 1.2f, 1.4f), dark);
                var box = crane.gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 3f, 0f);
                box.size = new Vector3(1.6f, 6f, 1.6f);
                // The heap under the jib: boxes of scrap, rusty and dented.
                var heap = new GameObject("ScrapHeap").transform;
                heap.SetParent(transform, false);
                heap.position = s.Heap + Vector3.up * World.Curb;
                for (int k = 0; k < 9; k++)
                {
                    float a = k * 137f * Mathf.Deg2Rad, r = 0.5f + k % 3 * 0.55f;
                    var p = Part(heap, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * r, 0.3f + k % 2 * 0.45f, Mathf.Sin(a) * r * 1.4f), new Vector3(1f + k % 3 * 0.35f, 0.55f + k % 2 * 0.3f, 1.3f + k % 4 * 0.25f), rust[k % rust.Length]);
                    p.localRotation = Quaternion.Euler(k * 7f - 20f, k * 53f, k * 11f - 30f);
                }
                // The magnet: a fat dark disc with a red cap, on a cable from the jib.
                s.Magnet = new GameObject("Magnet").transform;
                s.Magnet.SetParent(transform, false);
                Part(s.Magnet, PrimitiveType.Cylinder, Vector3.zero, new Vector3(3.2f, 0.28f, 3.2f), dark);
                Part(s.Magnet, PrimitiveType.Cylinder, new Vector3(0f, 0.4f, 0f), new Vector3(2f, 0.16f, 2f), red);
                Part(s.Magnet, PrimitiveType.Cylinder, new Vector3(0f, 0.7f, 0f), new Vector3(0.7f, 0.2f, 0.7f), grey);
                s.Cable = Part(transform, PrimitiveType.Cube, Vector3.zero, Vector3.one, dark);
                _sites.Add(s);
                Hang(s, s.Spot, Hangs);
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

        /// <summary>Puts the magnet over this spot on the ground, this high, with the cable up to the jib.</summary>
        static void Hang(Site s, Vector3 over, float height)
        {
            s.Magnet.position = new Vector3(over.x, height, over.z);
            float top = s.JibY + World.Curb;
            s.Cable.position = new Vector3(over.x, (height + 0.8f + top) * 0.5f, over.z);
            s.Cable.localScale = new Vector3(0.12f, Mathf.Max(0.1f, top - height - 0.8f), 0.12f);
        }

        /// <summary>
        /// While the magnet has a car, the car is out of the world: nobody gets out of it, and its body (which stays at
        /// road level - only what is drawn is lifted) touches nothing, or the player would crash into thin air under it.
        /// </summary>
        static void Take(PoliceCar cop)
        {
            cop.HeldByMagnet = true;
            cop.gameObject.layer = Layers.Ghost;
        }

        static void LetGo(PoliceCar cop, float lifted)
        {
            cop.HeldByMagnet = false;
            cop.gameObject.layer = Layers.Police;
            cop.Lifted = lifted;
        }

        static void Release(Site s)
        {
            if (s.Held != null)
                LetGo(s.Held, 0f);
            s.Held = null;
        }

        public void Tick(float dt, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            foreach (var s in _sites)
            {
                // (Its police car has gone - wrecked by something else, or the run moved on: let go and wind back up.)
                if (s.Stage != Stage.Idle && s.Stage != Stage.Returning && (s.Held == null || s.Held.IsWrecked))
                {
                    Release(s);
                    s.Stage = Stage.Returning;
                    s.Timer = 0f;
                }
                switch (s.Stage)
                {
                    case Stage.Idle:
                    {
                        if (police == null || Time.time < s.Ready)
                            break;
                        foreach (var cop in police)
                        {
                            if (cop == null || cop.IsWrecked || !Lifts(cop.Unit))
                                continue;
                            var rel = cop.transform.position - s.Spot;
                            if (rel.x * rel.x + rel.z * rel.z > GrabRadius * GrabRadius)
                                continue;
                            s.Held = cop;
                            s.HeldFacing = cop.transform.rotation;
                            s.Stage = Stage.Lowering;
                            s.Timer = 0f;
                            cop.Disable(LowerTime + LiftTime + CarryTime + DropTime + 1f);
                            Take(cop);
                            Sound.Play(Sfx.Zap, s.Spot, 0.8f, 0.6f);
                            Caught?.Invoke(cop);
                            break;
                        }
                        break;
                    }
                    case Stage.Lowering:
                    {
                        // Down onto its roof with a clang, the car held where it is.
                        s.Timer += dt;
                        float u = Mathf.Clamp01(s.Timer / LowerTime);
                        var at = s.Held.transform.position;
                        s.Held.Teleport(new Vector3(at.x, at.y, at.z), s.HeldFacing);
                        Hang(s, at, Mathf.Lerp(Hangs, s.Held.Size.max.y + 0.35f, u));
                        if (u >= 1f)
                        {
                            s.Stage = Stage.Lifting;
                            s.Timer = 0f;
                            Sound.Play(Sfx.ImpactHeavy, at, 0.7f, 1.3f);
                            Effects.Sparkle(at + Vector3.up * s.Held.Size.max.y, Palette.NeonCyan, 10, 2f);
                        }
                        break;
                    }
                    case Stage.Lifting:
                    {
                        s.Timer += dt;
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s.Timer / LiftTime));
                        var at = s.Held.transform.position;
                        s.Held.Teleport(at, s.HeldFacing);
                        s.Held.Lifted = Carry * u;
                        Hang(s, at, s.Held.Size.max.y + 0.35f + Carry * u);
                        if (s.Timer >= LiftTime)
                        {
                            s.Stage = Stage.Carrying;
                            s.Timer = 0f;
                        }
                        break;
                    }
                    case Stage.Carrying:
                    {
                        // In along the jib to over the heap, swinging a little.
                        s.Timer += dt;
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s.Timer / CarryTime));
                        var from = s.Held.transform.position;
                        var goal = new Vector3(s.Heap.x, from.y, s.Heap.z);
                        var at = Vector3.Lerp(new Vector3(s.Spot.x, from.y, s.Spot.z), goal, u);
                        s.Held.Teleport(at, s.HeldFacing * Quaternion.Euler(0f, Mathf.Sin(s.Timer * 5f) * 6f, 0f));
                        s.Held.Lifted = Carry;
                        Hang(s, at, s.Held.Size.max.y + 0.35f + Carry);
                        if (s.Timer >= CarryTime)
                        {
                            s.Stage = Stage.Dropping;
                            s.Timer = 0f;
                            Sound.Play(Sfx.Zap, at, 0.5f, 0.45f);
                        }
                        break;
                    }
                    case Stage.Dropping:
                    {
                        // Let go: it falls onto the heap, and that is the end of it.
                        s.Timer += dt;
                        float u = Mathf.Clamp01(s.Timer / DropTime);
                        s.Held.Teleport(new Vector3(s.Heap.x, s.Held.transform.position.y, s.Heap.z), s.Held.transform.rotation);
                        s.Held.Lifted = Carry * (1f - u * u) + 0.9f * u;          // (it comes to rest on top of the scrap)
                        if (u >= 1f)
                        {
                            var cop = s.Held;
                            LetGo(cop, 0.9f);               // (solid again, on top of the scrap)
                            s.Held = null;
                            Scrapped++;
                            Effects.Debris(s.Heap + Vector3.up, Palette.Hex("8A4B2A"), 10, Vector3.up * 4f);
                            Effects.Dust(s.Heap, Vector3.up * 2f);
                            Sound.Play(Sfx.ImpactHeavy, s.Heap, 1f, 0.75f);
                            if (where.HasValue && (where.Value - s.Heap).sqrMagnitude < 50f * 50f)
                                Effects.Shake(0.3f);
                            cop.TakeDamage(999f);
                            Dropped?.Invoke(cop);
                            s.Stage = Stage.Returning;
                            s.Timer = 0f;
                        }
                        break;
                    }
                    case Stage.Returning:
                    {
                        // Back out over the road, and a rest before the next one.
                        s.Timer += dt;
                        float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(s.Timer / 1.4f));
                        var from = s.Magnet.position;
                        Hang(s, Vector3.Lerp(new Vector3(from.x, 0f, from.z), s.Spot, u), Mathf.Lerp(from.y, Hangs, u));
                        if (s.Timer >= 1.4f)
                        {
                            Hang(s, s.Spot, Hangs);
                            s.Stage = Stage.Idle;
                            s.Ready = Time.time + Breather;
                        }
                        break;
                    }
                }
            }
        }
    }
}

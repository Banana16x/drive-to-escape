using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A piano on a crane hook over a downtown street: a yellow crane lorry parked on the pavement, its jib out
    /// over the kerb lanes, an upright piano swaying on the rope, its shadow on the road beneath. Drive under
    /// it and the rope goes: the piano comes down just behind the car - on whoever is right behind it. A police
    /// car under it is flattened. It never lands on the player: the rope only goes for a car moving fast enough
    /// to be clear by the time it is down. A new piano is hoisted later. Where the cranes are comes from the
    /// map seed.
    /// </summary>
    public class PianoDrop : MonoBehaviour
    {
        public const int Sites = 2, FlatBonus = 150, DentBonus = 50;
        public const float MinApart = 200f, Height = 6.5f, FallTime = 0.85f, TriggerSpeed = 8f, CrushRadius = 3.2f, CrushDamage = 10f, NewPianoAfter = 90f,
            LaneOut = 3.6f, CraneOut = 10.6f, WreckLies = 20f;
        const float PianoLong = 3.4f, PianoHigh = 1.7f, PianoDeep = 1.1f;

        enum Stage { Hanging, Falling, Down, Gone }

        class Site
        {
            public Vector3 At, Along, Side, Spot;       // the middle of the road, the way it runs, the kerb the crane is on, the ground under the piano
            public Transform Piano, Rope, Shadow, Wreck;
            public Stage Stage;
            public float Timer, Sway;
        }

        readonly List<Site> _sites = new();
        static readonly Collider[] Hits = new Collider[12];
        readonly HashSet<PoliceCar> _under = new();

        public int Count => _sites.Count;
        public int Drops { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var s in _sites) yield return s.At; } }
        public Vector3 Position(int i) => _sites[i].At;
        public Vector3 Direction(int i) => _sites[i].Along;
        /// <summary>The spot on the road under piano i.</summary>
        public Vector3 Spot(int i) => _sites[i].Spot;
        public bool Hanging(int i) => _sites[i].Stage == Stage.Hanging;
        public bool Falling(int i) => _sites[i].Stage == Stage.Falling;
        public float PianoHeight(int i) => _sites[i].Piano.position.y;

        /// <summary>The rope has gone.</summary>
        public event System.Action Snapped;
        /// <summary>A piano has landed on a police car (true: that was the end of it).</summary>
        public event System.Action<PoliceCar, bool> Flattened;

        /// <summary>How far a car going this fast is from the spot when the piano lands.</summary>
        public static float ClearBy(float speed) => speed * FallTime;

        /// <summary>
        /// Where the cranes stand: the middle tile of a straight downtown street (not a bridge, not by the railway or
        /// the water), room on one pavement for the lorry, far from the start, from each other and from everything
        /// in avoid. side: the kerb the lorry is on. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x91A20D);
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
                    if (world.DistrictAt(c) != District.Downtown || world.NearRail(c, 18f) || world.IsWater(c, 18f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 45f))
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
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                bool eastWest = t.y % World.Block == 0;
                var along = eastWest ? Vector3.right : Vector3.forward;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                // Room on the pavement for the lorry (it is nine metres long).
                if (World.IsBlocked(c + side * CraneOut, 2.2f) || World.IsBlocked(c + side * CraneOut + along * 3.4f, 2.2f) || World.IsBlocked(c + side * CraneOut - along * 3.4f, 2.2f))
                    continue;
                spots.Add((c, along, side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var yellow = Materials.For(Palette.Hex("F2B62A"));
            var dark = Materials.For(Palette.Hex("1D1F26"));
            var grey = Materials.For(Palette.Hex("8A8F98"));
            var glass = Materials.For(Palette.Hex("9FD3F0"));
            var black = Materials.For(Palette.Hex("7A4526"));       // (walnut, not black: a black piano over grey tarmac is hard to see)
            var ivory = Materials.For(Palette.Hex("F4EBD0"));
            var wood = Materials.For(Palette.Hex("3B2416"));
            foreach (var (at, along, side) in Place(world, seed, start, avoid))
            {
                var s = new Site { At = at, Along = along, Side = side, Spot = at + side * LaneOut, Sway = (float)_sites.Count * 1.7f };
                world.ClearScenery(at + side * CraneOut, 6f);
                // The crane lorry: parked along the kerb, solid, its jib reaching out over the road. (Local x runs along
                // the road, local z points from the pavement out towards the middle of the road.)
                var lorry = new GameObject("PianoCrane").transform;
                lorry.SetParent(transform, false);
                lorry.SetPositionAndRotation(at + side * CraneOut + Vector3.up * World.Curb, Quaternion.LookRotation(-side));
                Part(lorry, new Vector3(-0.6f, 1.25f, 0f), new Vector3(6.4f, 1.3f, 2.5f), yellow);
                Part(lorry, new Vector3(3.5f, 1.55f, 0f), new Vector3(1.9f, 1.9f, 2.4f), yellow);
                Part(lorry, new Vector3(4.47f, 1.9f, 0f), new Vector3(0.06f, 0.9f, 2f), glass);
                foreach (float x in new[] { -2.8f, -1.2f, 3.4f })
                    foreach (float z in new[] { -1.15f, 1.15f })
                        Part(lorry, new Vector3(x, 0.5f, z), new Vector3(1f, 1f, 0.5f), dark);
                Part(lorry, new Vector3(-1f, 2.3f, 0f), new Vector3(1.7f, 0.9f, 1.7f), grey);
                float reach = CraneOut - LaneOut, top = Height + PianoHigh + 2.6f;
                Beam(lorry, new Vector3(-1f, 2.6f, 0f), new Vector3(-1f, top, reach), 0.55f, yellow);
                Beam(lorry, new Vector3(-1f, 2.6f, -0.9f), new Vector3(-1f, top * 0.55f, reach * 0.5f), 0.22f, grey);
                var box = lorry.gameObject.AddComponent<BoxCollider>();
                box.center = new Vector3(0.4f, 1.4f, 0f);
                box.size = new Vector3(8.6f, 2.8f, 2.7f);
                // The piano: an upright, keys towards the middle of the road, with the rope up to the jib.
                var hook = lorry.TransformPoint(new Vector3(-1f, 0f, reach));      // (straight down from the tip of the jib)
                hook.y = 0f;
                s.Spot = hook;
                s.Piano = new GameObject("Piano").transform;
                s.Piano.SetParent(transform, false);
                s.Piano.SetPositionAndRotation(hook + Vector3.up * Height, Quaternion.LookRotation(-side));
                Part(s.Piano, new Vector3(0f, PianoHigh * 0.5f, -0.1f), new Vector3(PianoLong, PianoHigh, PianoDeep - 0.2f), black);
                Part(s.Piano, new Vector3(0f, PianoHigh * 0.48f, PianoDeep * 0.5f - 0.05f), new Vector3(PianoLong, 0.16f, 0.5f), black);
                Part(s.Piano, new Vector3(0f, PianoHigh * 0.48f + 0.1f, PianoDeep * 0.5f - 0.02f), new Vector3(PianoLong - 0.3f, 0.06f, 0.36f), ivory);
                Part(s.Piano, new Vector3(0f, PianoHigh + 0.04f, -0.1f), new Vector3(PianoLong + 0.1f, 0.08f, PianoDeep - 0.1f), wood);
                foreach (float x in new[] { -1f, 1f })
                    Part(s.Piano, new Vector3(x * (PianoLong * 0.5f - 0.15f), 0.3f, PianoDeep * 0.5f - 0.1f), new Vector3(0.18f, 0.6f, 0.18f), black);
                s.Rope = Part(transform, Vector3.zero, new Vector3(0.09f, 1f, 0.09f), dark);
                float ropeTop = World.Curb + top, ropeBottom = Height + PianoHigh;
                s.Rope.position = hook + Vector3.up * ((ropeTop + ropeBottom) * 0.5f);
                s.Rope.localScale = new Vector3(0.09f, ropeTop - ropeBottom, 0.09f);
                // Its shadow on the road: this is what the player steers for.
                s.Shadow = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
                Destroy(s.Shadow.GetComponent<Collider>());
                s.Shadow.SetParent(transform, false);
                s.Shadow.SetPositionAndRotation(hook + Vector3.up * 0.03f, Quaternion.LookRotation(along));
                s.Shadow.localScale = new Vector3(2.4f, 0.005f, 4.2f);
                var sr = s.Shadow.GetComponent<MeshRenderer>();
                sr.sharedMaterial = Materials.GlowShared(new Color(0f, 0f, 0f, 0.38f));
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // What is left of it afterwards (hidden until it lands).
                s.Wreck = new GameObject("PianoWreck").transform;
                s.Wreck.SetParent(transform, false);
                s.Wreck.SetPositionAndRotation(hook, Quaternion.LookRotation(-side));
                Part(s.Wreck, new Vector3(0f, 0.25f, 0f), new Vector3(PianoLong, 0.3f, PianoDeep + 0.5f), black).localRotation = Quaternion.Euler(6f, 14f, -4f);
                Part(s.Wreck, new Vector3(0.6f, 0.5f, 0.7f), new Vector3(PianoLong * 0.6f, 0.1f, 1f), wood).localRotation = Quaternion.Euler(-14f, -30f, 8f);
                for (int k = 0; k < 9; k++)
                    Part(s.Wreck, new Vector3(-1.9f + k * 0.5f, 0.08f, 1.2f + (k % 3) * 0.45f), new Vector3(0.14f, 0.06f, 0.5f), k % 4 == 3 ? black : ivory).localRotation = Quaternion.Euler(0f, k * 47f, 0f);
                s.Wreck.gameObject.SetActive(false);
                _sites.Add(s);
            }
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return go.transform;
        }

        /// <summary>A girder from a to b (in the parent's space).</summary>
        static void Beam(Transform parent, Vector3 a, Vector3 b, float thick, Material mat)
        {
            var t = Part(parent, (a + b) * 0.5f, new Vector3(thick, thick, Vector3.Distance(a, b)), mat);
            t.localRotation = Quaternion.LookRotation(b - a);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Land(Site s)
        {
            s.Stage = Stage.Down;
            s.Timer = WreckLies;
            s.Piano.gameObject.SetActive(false);
            s.Shadow.gameObject.SetActive(false);
            s.Wreck.gameObject.SetActive(true);
            Effects.Debris(s.Spot + Vector3.up * 0.6f, Palette.Hex("7A4526"), 12, Vector3.up * 3f);
            Effects.Debris(s.Spot + Vector3.up * 0.6f, Palette.Hex("F4EBD0"), 8, Vector3.up * 4f);
            Effects.Shockwave(s.Spot, 7f, 18);
            Effects.Dust(s.Spot, Vector3.up * 2f);
            Effects.Shake(0.5f);
            // A crash, and every note at once.
            Sound.Play(Sfx.ImpactHeavy, s.Spot, 1f, 0.7f);
            Sound.Play(Sfx.Jingle, s.Spot, 0.8f, 0.45f);
            Sound.Play(Sfx.Quest, s.Spot, 0.6f, 0.37f);
            // Whoever is under it.
            _under.Clear();
            int n = Physics.OverlapSphereNonAlloc(s.Spot + Vector3.up, CrushRadius, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var body = Hits[i].attachedRigidbody;
                if (body == null || !body.TryGetComponent(out Car hit))
                    continue;
                if (hit is PoliceCar cop)
                {
                    if (cop.Flies || cop.IsWrecked || !_under.Add(cop))
                        continue;
                    cop.Knock(Vector3.zero, CrushDamage);
                    Flattened?.Invoke(cop, cop.IsWrecked);
                }
                else if (hit is TrafficCar)
                    hit.Bump(3f);
            }
        }

        /// <summary>where: where the player is, in a car or on foot (so that nothing is put back while they stand and watch).</summary>
        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            foreach (var s in _sites)
            {
                float away = where.HasValue ? Flat(where.Value - s.At).magnitude : float.MaxValue;
                switch (s.Stage)
                {
                    case Stage.Hanging:
                        if (away > 140f)
                            break;
                        s.Sway += dt;
                        s.Piano.rotation = Quaternion.LookRotation(-s.Side) * Quaternion.Euler(0f, Mathf.Sin(s.Sway * 0.7f) * 7f, Mathf.Sin(s.Sway * 1.1f) * 2.5f);
                        // Under it, and going fast enough to be out from under by the time it is down?
                        if (car == null || car.Flying || car.InCannonFlight || car.Hidden || car.IsBoatHull || car.Speed < TriggerSpeed)
                            break;
                        var rel = car.transform.position - s.Spot;
                        if (Mathf.Abs(Vector3.Dot(rel, s.Side)) > 2.3f || Mathf.Abs(Vector3.Dot(rel, s.Along)) > 2.6f)
                            break;
                        s.Stage = Stage.Falling;
                        s.Timer = 0f;
                        s.Rope.gameObject.SetActive(false);
                        Sound.Play(Sfx.Ricochet, s.Spot + Vector3.up * Height, 0.9f, 0.6f);
                        Drops++;
                        Snapped?.Invoke();
                        break;
                    case Stage.Falling:
                    {
                        s.Timer += dt;
                        float u = Mathf.Clamp01(s.Timer / FallTime);
                        s.Piano.position = s.Spot + Vector3.up * (Height * (1f - u * u));
                        s.Piano.rotation = Quaternion.LookRotation(-s.Side) * Quaternion.Euler(u * 22f, u * 30f, u * -14f);
                        s.Shadow.localScale = new Vector3(2.4f + u * 0.8f, 0.005f, 4.2f + u * 0.8f);
                        if (u >= 1f)
                            Land(s);
                        break;
                    }
                    case Stage.Down:
                        // The wreck lies there for a while, then the street is swept.
                        if ((s.Timer -= dt) <= 0f && away > 40f)
                        {
                            s.Wreck.gameObject.SetActive(false);
                            s.Stage = Stage.Gone;
                            s.Timer = NewPianoAfter - WreckLies;
                        }
                        break;
                    case Stage.Gone:
                        // Another piano goes up when nobody is near enough to see it appear.
                        if ((s.Timer -= dt) <= 0f && away > 80f)
                        {
                            s.Stage = Stage.Hanging;
                            s.Piano.gameObject.SetActive(true);
                            s.Piano.position = s.Spot + Vector3.up * Height;
                            s.Rope.gameObject.SetActive(true);
                            s.Shadow.gameObject.SetActive(true);
                            s.Shadow.localScale = new Vector3(2.4f, 0.005f, 4.2f);
                        }
                        break;
                }
            }
        }
    }
}

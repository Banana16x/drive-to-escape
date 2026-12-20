using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The oldest joke in the car chase: two workers carrying a big sheet of glass across a downtown street.
    /// They wait on the pavement and set off across when the player is coming. Drive through the pane and it
    /// bursts - the workers leap clear, wave their arms about, and go off to fetch another. A police car (or
    /// anything else) that gets there first smashes it too, with no prize for anybody. Traffic waits for them
    /// to cross. Nothing here is solid and nobody is ever hurt. Where they work comes from the map seed.
    /// </summary>
    public class GlassCarriers : MonoBehaviour
    {
        public const int Sites = 3, FirstBonus = 100, LaterBonus = 40;
        public const float MinApart = 140f, WalkSpeed = 1.6f, PaneWidth = 4f, PaneHeight = 2.8f, Reach = 10.5f, StartWithin = 95f,
            RestAtKerb = 6f, NewPaneAfter = 40f, PaySpeed = 5f, HalfRoad = 8f, Arm = 0.3f;
        const float PaneLift = 0.35f, LeapTime = 0.4f, ShoutTime = 3f, Corridor = 6f;

        static readonly Color Glass = new Color(0.55f, 0.86f, 1f, 0.5f), Shine = new Color(1f, 1f, 1f, 0.9f);

        enum Stage { Waiting, Crossing, Smashed, WalkingOff, Fetching }

        class Site
        {
            public Vector3 At, Along, Side;                 // the middle of the road, the way the road runs, the way across
            public float Offset, Goal, Timer, Held;         // Offset: the middle of the pane, along Side from the middle of the road
            public float Facing = 1f;                       // which way along Side they are walking
            public Stage Stage;
            public bool HasPane = true, OnRoad;
            public Transform Pane;
            public readonly VoxelPerson[] Workers = new VoxelPerson[2];
            public readonly Vector3[] Pos = new Vector3[2], From = new Vector3[2], To = new Vector3[2];
            public Vector3 LookAt;
        }

        class Shard
        {
            public Transform T;
            public Vector3 Velocity, Spin;
            public float Life;
        }

        readonly List<Site> _sites = new();
        readonly List<Shard> _shards = new();
        readonly Stack<Transform> _spare = new();
        static readonly Collider[] Hits = new Collider[12];
        static GlassCarriers _live;

        public int Count => _sites.Count;
        public int Smashes { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var s in _sites) yield return s.At; } }
        public Vector3 Position(int i) => _sites[i].At;
        public Vector3 Direction(int i) => _sites[i].Along;
        public Vector3 Across(int i) => _sites[i].Side;
        /// <summary>Where the middle of pane i is right now.</summary>
        public Vector3 PaneAt(int i) => PaneCentre(_sites[i]);
        public bool HasPane(int i) => _sites[i].HasPane;
        public bool Crossing(int i) => _sites[i].Stage == Stage.Crossing;
        public bool OnRoad(int i) => _sites[i].OnRoad;

        /// <summary>A pane has been smashed (was it the player, and at a speed worth paying for).</summary>
        public event System.Action<bool, bool> Smashed;

        /// <summary>
        /// Where they work: the middle tile of a straight downtown street (not a bridge, not by the railway or the
        /// water), with room to stand the pane on the pavement on both sides, far from the start, from each other
        /// and from everything in avoid. side: the kerb they start on. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x61A55E5);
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
                    var across = eastWest ? Vector3.forward : Vector3.right;
                    if (world.DistrictAt(c + across * 20f) != District.Downtown || world.DistrictAt(c - across * 20f) != District.Downtown
                        || world.NearRail(c, 18f) || world.IsWater(c, 18f) || Vector3.Distance(c, start) < 80f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 40f))
                        continue;
                    // Pavement to stand on with the pane, both sides.
                    if (World.IsBlocked(c + across * Reach, PaneWidth * 0.5f + 0.7f) || World.IsBlocked(c - across * Reach, PaneWidth * 0.5f + 0.7f))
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
                spots.Add((c, eastWest ? Vector3.right : Vector3.forward, (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f)));
            }
            return spots;
        }

        /// <summary>For the traffic: are the glass carriers on the road just ahead of a car at pos heading forward?</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            if (_live == null)
                return false;
            foreach (var s in _live._sites)
            {
                if (!s.OnRoad || Mathf.Abs(Vector3.Dot(forward, s.Along)) < 0.7f)
                    continue;
                var rel = s.At - pos;
                if (Mathf.Abs(Vector3.Dot(rel, s.Side)) > HalfRoad + 1f)
                    continue;
                // (A car already at the line is let go on its way: one made to stop there would stand in their path.)
                float ahead = Vector3.Dot(rel, forward);
                if (ahead > Corridor && ahead < Corridor + 14f)
                    return true;
            }
            return false;
        }

        void OnDestroy()
        {
            if (_live == this)
                _live = null;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _live = this;
            var glass = Materials.GlowShared(Glass);
            var shine = Materials.GlowShared(Shine);
            foreach (var (at, along, side) in Place(world, seed, start, avoid))
            {
                var s = new Site { At = at, Along = along, Side = side, Offset = Reach, Goal = Reach, Timer = 1f, Facing = -1f };
                s.Pane = new GameObject("GlassPane").transform;
                s.Pane.SetParent(transform, false);
                Part(s.Pane, Vector3.zero, new Vector3(PaneWidth, PaneHeight, 0.06f), glass, 0f);
                // Two streaks of reflected sky, and a bright line along the top and bottom edges, so that it reads as glass.
                // (Drawn bold: from the camera a plain sheet of glass on grey tarmac is next to invisible.)
                Part(s.Pane, new Vector3(-0.7f, 0.1f, 0f), new Vector3(0.3f, PaneHeight * 0.8f, 0.07f), shine, 32f);
                Part(s.Pane, new Vector3(0f, -0.1f, 0f), new Vector3(0.12f, PaneHeight * 0.6f, 0.07f), shine, 32f);
                Part(s.Pane, new Vector3(0f, PaneHeight * 0.5f, 0f), new Vector3(PaneWidth + 0.12f, 0.12f, 0.1f), shine, 0f);
                Part(s.Pane, new Vector3(0f, -PaneHeight * 0.5f, 0f), new Vector3(PaneWidth + 0.12f, 0.12f, 0.1f), shine, 0f);
                Part(s.Pane, new Vector3(PaneWidth * 0.5f, 0f, 0f), new Vector3(0.12f, PaneHeight, 0.1f), shine, 0f);
                Part(s.Pane, new Vector3(-PaneWidth * 0.5f, 0f, 0f), new Vector3(0.12f, PaneHeight, 0.1f), shine, 0f);
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("GlassCarrier");
                    go.transform.SetParent(transform, false);
                    var p = go.AddComponent<VoxelPerson>();
                    var o = Pedestrian.RandomOutfit();
                    // Hi-vis orange and a yellow hard hat.
                    p.Build(Palette.Hex("F28A1E"), Palette.Hex("F2C230"), Palette.Hex("3A4252"), false, o.skin, o.hair);
                    s.Workers[i] = p;
                }
                _sites.Add(s);
                Pose(s, 0f, 0f);
            }
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat, float roll)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The ground under a point this far across from the middle of the road (the pavement is a step up).</summary>
        static float Ground(float across) => Mathf.Abs(across) > HalfRoad ? World.Curb : 0f;

        static Vector3 Slot(Site s, int i)
        {
            float across = s.Offset + (i == 0 ? -1f : 1f) * (PaneWidth * 0.5f + Arm);
            return s.At + s.Side * across + Vector3.up * Ground(across);
        }

        static Vector3 PaneCentre(Site s) => s.At + s.Side * s.Offset + Vector3.up * (Ground(s.Offset) + PaneLift + PaneHeight * 0.5f);

        /// <summary>Carrying (or waiting with) the pane: both at their end of it, facing the way they walk.</summary>
        void Pose(Site s, float speed, float dt)
        {
            s.Pane.SetPositionAndRotation(PaneCentre(s), Quaternion.LookRotation(s.Along));
            for (int i = 0; i < 2; i++)
            {
                s.Pos[i] = Slot(s, i);
                s.Workers[i].transform.SetPositionAndRotation(s.Pos[i], Quaternion.LookRotation(s.Side * s.Facing));
                s.Workers[i].Animate(speed, dt);
            }
        }

        void Smash(Site s, Vector3 carAt, Vector3 carVelocity, bool byPlayer, bool pays)
        {
            s.HasPane = false;
            s.Pane.gameObject.SetActive(false);
            s.Stage = Stage.Smashed;
            s.Timer = 0f;
            s.LookAt = carAt + Flat(carVelocity) * 1.5f;
            var dir = Flat(carVelocity).sqrMagnitude > 1f ? Flat(carVelocity).normalized : s.Along;
            var lateral = Vector3.Cross(Vector3.up, dir);
            float limit = Reach + PaneWidth * 0.5f + Arm;
            for (int i = 0; i < 2; i++)
            {
                // Each leaps away from the line the car is taking (and never further from the road than where they wait).
                s.From[i] = s.Pos[i];
                float d = Vector3.Dot(s.Pos[i] - carAt, lateral);
                if (Mathf.Abs(d) < 0.05f)
                    d = i == 0 ? -1f : 1f;
                var to = s.Pos[i] + lateral * (Mathf.Sign(d) * 2.6f);
                float across = Mathf.Clamp(Vector3.Dot(to - s.At, s.Side), -limit, limit);
                to += s.Side * (across - Vector3.Dot(to - s.At, s.Side));
                to.y = Ground(across);
                s.To[i] = to;
            }
            Shatter(PaneCentre(s), s.Side, carVelocity);
            Sound.Play(Sfx.Ice, PaneCentre(s), 1f, 1.25f);
            Sound.Play(Sfx.Impact, PaneCentre(s), 0.5f, 1.6f);
            Smashes++;
            Smashed?.Invoke(byPlayer, pays);
        }

        void Shatter(Vector3 centre, Vector3 side, Vector3 carVelocity)
        {
            var glass = Materials.GlowShared(Glass);
            for (int i = 0; i < 34; i++)
            {
                Transform t;
                if (_spare.Count > 0)
                {
                    t = _spare.Pop();
                    t.gameObject.SetActive(true);
                }
                else
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(go.GetComponent<Collider>());
                    go.transform.SetParent(transform, false);
                    var r = go.GetComponent<MeshRenderer>();
                    r.sharedMaterial = glass;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    t = go.transform;
                }
                t.localScale = new Vector3(Random.Range(0.3f, 0.75f), Random.Range(0.3f, 0.8f), 0.05f);
                t.position = centre + side * Random.Range(-PaneWidth * 0.5f, PaneWidth * 0.5f) + Vector3.up * Random.Range(-PaneHeight * 0.5f, PaneHeight * 0.5f);
                t.rotation = Random.rotation;
                _shards.Add(new Shard
                {
                    T = t,
                    Velocity = Flat(carVelocity) * Random.Range(0.25f, 0.7f) + new Vector3(Random.Range(-4f, 4f), Random.Range(2f, 8f), Random.Range(-4f, 4f)),
                    Spin = Random.insideUnitSphere * 500f,
                    Life = Random.Range(2.2f, 3.4f),
                });
            }
            Effects.Sparkle(centre, Palette.White, 14, 2.5f, Flat(carVelocity) * 0.3f + Vector3.up * 3f);
        }

        void TickShards(float dt)
        {
            for (int i = _shards.Count - 1; i >= 0; i--)
            {
                var b = _shards[i];
                var p = b.T.position;
                if (p.y > 0.08f || b.Velocity.y > 0f)
                {
                    b.Velocity += Vector3.down * (22f * dt);
                    p += b.Velocity * dt;
                    b.T.Rotate(b.Spin * dt, Space.Self);
                    if (p.y <= 0.08f)
                    {
                        // Down: it lies flat where it fell and slides to a stop.
                        p.y = 0.08f;
                        b.Velocity = new Vector3(b.Velocity.x * 0.3f, 0f, b.Velocity.z * 0.3f);
                        b.T.rotation = Quaternion.Euler(90f, b.T.eulerAngles.y, 0f);
                    }
                }
                else
                {
                    b.Velocity = Vector3.MoveTowards(b.Velocity, Vector3.zero, 14f * dt);
                    p += b.Velocity * dt;
                }
                b.T.position = p;
                if ((b.Life -= dt) < 0.4f)
                    b.T.localScale *= Mathf.Clamp01(1f - dt * 6f);
                if (b.Life <= 0f)
                {
                    b.T.gameObject.SetActive(false);
                    _spare.Push(b.T);
                    _shards.RemoveAt(i);
                }
            }
        }

        /// <summary>Is the strip of road they cross clear of cars?</summary>
        static bool CorridorClear(Site s) =>
            !Physics.CheckBox(s.At + Vector3.up * 0.9f, new Vector3(HalfRoad, 0.8f, Corridor), Quaternion.LookRotation(s.Along), Layers.CarMask, QueryTriggerInteraction.Ignore);

        /// <summary>
        /// Has a car met the pane? (A car standing still in their way has not: they wait for it - held says so.)
        /// </summary>
        bool Touched(Site s, PlayerCar car, out bool held)
        {
            held = false;
            var centre = PaneCentre(s);
            // (Only a car on the side they are walking towards is in their way: one behind them does not stop them
            // walking away from it - which is how they get back to the kerb after turning round.)
            float way = s.Stage == Stage.Crossing ? Mathf.Sign(s.Goal - s.Offset) : 0f;
            // The player first, by where the car is rather than by its colliders: a car in a hop is on another layer,
            // and a low hop does not clear a sheet of glass this tall.
            if (car != null && !car.Flying && !car.InCannonFlight && !car.Hidden)
            {
                var rel = car.transform.position - centre;
                float across = Mathf.Abs(Vector3.Dot(rel, s.Side)), along = Mathf.Abs(Vector3.Dot(rel, s.Along));
                if (along < 2.6f && car.Altitude < PaneLift + PaneHeight - 0.4f)
                {
                    // (Standing still: they stop a good step short of it, like for any other car in the way.)
                    if (car.Speed < 1f)
                        held = across < PaneWidth * 0.5f + 2f && (way == 0f || Mathf.Sign(Vector3.Dot(rel, s.Side)) == way);
                    else if (across < PaneWidth * 0.5f + 0.9f && along < 2.2f)
                    {
                        Smash(s, car.transform.position, car.Velocity, true, car.Speed >= PaySpeed);
                        return true;
                    }
                }
            }
            int n = Physics.OverlapBoxNonAlloc(centre, new Vector3(PaneWidth * 0.5f + 1f, PaneHeight * 0.5f, 0.6f), Hits, Quaternion.LookRotation(s.Along), Layers.CarMask,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var body = Hits[i].attachedRigidbody;
                if (body == null || car != null && body == car.Rb)
                    continue;
                if (body.linearVelocity.magnitude < 1f)
                {
                    held |= way == 0f || Mathf.Sign(Vector3.Dot(body.position - centre, s.Side)) == way;
                    continue;
                }
                // Moving, and really on the pane (not just beside it)?
                var rel = body.position - centre;
                if (Mathf.Abs(Vector3.Dot(rel, s.Side)) > PaneWidth * 0.5f + 0.9f)
                    continue;
                Smash(s, body.position, body.linearVelocity, false, false);
                return true;
            }
            return false;
        }

        /// <summary>player: where the player is, in a car or on foot (cars near the player are watched for).</summary>
        public void Tick(float dt, PlayerCar car, Vector3? player)
        {
            TickShards(dt);
            foreach (var s in _sites)
            {
                float away = car != null ? Flat(car.transform.position - s.At).magnitude : float.MaxValue;
                float playerAway = player.HasValue ? Flat(player.Value - s.At).magnitude : float.MaxValue;
                bool near = playerAway < 130f;
                switch (s.Stage)
                {
                    case Stage.Waiting:
                        s.OnRoad = false;
                        s.Timer -= dt;
                        if (near && Touched(s, car, out _))
                            break;
                        // Off they go when the player is coming - once the road is clear enough to step out into.
                        if (s.Timer <= 0f && car != null && !car.Hidden && away < StartWithin && CorridorClear(s))
                        {
                            s.Stage = Stage.Crossing;
                            s.Goal = -Mathf.Sign(s.Offset) * Reach;
                            s.Facing = Mathf.Sign(s.Goal);
                            s.Held = 0f;
                        }
                        if (near)
                            Pose(s, 0f, dt);
                        break;
                    case Stage.Crossing:
                    {
                        bool held = false;
                        if (near && Touched(s, car, out held))
                            break;
                        // Something standing in the way: they wait for it, and after a while turn back.
                        s.Held = held ? s.Held + dt : 0f;
                        if (s.Held > 5f)
                        {
                            s.Goal = -s.Goal;
                            s.Facing = Mathf.Sign(s.Goal);
                            s.Held = 0f;
                        }
                        if (!held)
                            s.Offset = Mathf.MoveTowards(s.Offset, s.Goal, WalkSpeed * dt);
                        s.OnRoad = Mathf.Abs(s.Offset) - PaneWidth * 0.5f - Arm < HalfRoad;
                        Pose(s, held ? 0f : WalkSpeed, dt);
                        if (Mathf.Approximately(s.Offset, s.Goal))
                        {
                            s.Stage = Stage.Waiting;
                            s.Timer = RestAtKerb;
                            s.OnRoad = false;
                            s.Facing = -Mathf.Sign(s.Offset);       // (turned to face the road again)
                        }
                        break;
                    }
                    case Stage.Smashed:
                    {
                        // A leap clear, then a good shout at whoever did it.
                        s.Timer += dt;
                        float u = Mathf.Clamp01(s.Timer / LeapTime);
                        s.OnRoad = false;
                        for (int i = 0; i < 2; i++)
                        {
                            s.Pos[i] = Vector3.Lerp(s.From[i], s.To[i], u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 0.8f);
                            var look = Flat(s.LookAt - s.Pos[i]);
                            s.Workers[i].transform.SetPositionAndRotation(s.Pos[i], look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : s.Workers[i].transform.rotation);
                            s.Workers[i].Panicking = u >= 1f;
                            s.Workers[i].Animate(0f, dt);
                            s.OnRoad |= Mathf.Abs(Vector3.Dot(s.Pos[i] - s.At, s.Side)) < HalfRoad;
                        }
                        if (s.Timer >= LeapTime + ShoutTime)
                        {
                            // Back to the nearer kerb.
                            s.Stage = Stage.WalkingOff;
                            s.Offset = (Vector3.Dot((s.Pos[0] + s.Pos[1]) * 0.5f - s.At, s.Side) >= 0f ? 1f : -1f) * Reach;
                            s.Workers[0].Panicking = s.Workers[1].Panicking = false;
                        }
                        break;
                    }
                    case Stage.WalkingOff:
                    {
                        bool there = true;
                        s.OnRoad = false;
                        for (int i = 0; i < 2; i++)
                        {
                            var slot = Slot(s, i);
                            var way = Flat(slot - s.Pos[i]);
                            bool arrived = way.sqrMagnitude < 0.01f;
                            s.Pos[i] = Vector3.MoveTowards(s.Pos[i], slot, 2.4f * dt);
                            there &= arrived;
                            s.Workers[i].transform.SetPositionAndRotation(s.Pos[i], Quaternion.LookRotation(arrived ? -s.Side * Mathf.Sign(s.Offset) : way));
                            s.Workers[i].Animate(arrived ? 0f : 2.4f, dt);
                            s.OnRoad |= Mathf.Abs(Vector3.Dot(s.Pos[i] - s.At, s.Side)) < HalfRoad;
                        }
                        if (there)
                        {
                            s.Stage = Stage.Fetching;
                            s.Timer = NewPaneAfter;
                            s.OnRoad = false;
                            s.Workers[1].Talking = true;
                        }
                        break;
                    }
                    case Stage.Fetching:
                        // A new pane, when nobody is near enough to see it appear.
                        s.Timer -= dt;
                        if (near)
                            for (int i = 0; i < 2; i++)
                                s.Workers[i].Animate(0f, dt);
                        if (s.Timer <= 0f && playerAway > 70f)
                        {
                            s.HasPane = true;
                            s.Pane.gameObject.SetActive(true);
                            s.Workers[1].Talking = false;
                            s.Stage = Stage.Waiting;
                            s.Timer = 1f;
                            s.Facing = -Mathf.Sign(s.Offset);
                            Pose(s, 0f, 0f);
                        }
                        break;
                }
            }
        }
    }
}

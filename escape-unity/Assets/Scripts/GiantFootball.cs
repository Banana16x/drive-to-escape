using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A giant football in a park, with a goal 18 m away. Nudge or blast it with the car - it rolls,
    /// slows on the grass and bounces off walls and the posts - and put it between the posts for a
    /// bonus. After a goal (or if it ends up in the river or miles away) it is put back on its spot.
    /// The ball is moved by the game, not by the physics engine: a car never takes damage from it.
    /// Which park and which way the pitch faces come from the map's seed.
    /// </summary>
    public class GiantFootball : MonoBehaviour
    {
        public const float BallRadius = 1.6f, GoalHalfWidth = 3.6f, ShotLength = 18f;
        public const int FirstGoal = 200, LaterGoal = 50;
        const float GoalDepth = 2.6f, Friction = 0.55f, Bounce = 0.6f, MaxSpeed = 46f, KickMemory = 8f, ResetAfterGoal = 2.5f, TooFar = 70f;

        World _world;
        Transform _ball, _spin;
        Vector3 _spot, _goal, _dir, _side, _pos, _vel;
        float _playerKick = -100f, _reset = -1f, _stuck;

        public bool Exists { get; private set; }
        /// <summary>Where the ball is put down.</summary>
        public Vector3 Spot => _spot;
        /// <summary>The middle of the goal line.</summary>
        public Vector3 GoalCentre => _goal;
        /// <summary>From the spot towards the goal.</summary>
        public Vector3 Direction => _dir;
        public Vector3 BallPosition => _pos;
        public Vector3 BallVelocity => _vel;
        public int Goals { get; private set; }
        /// <summary>Scored, and waiting to be put back on the spot.</summary>
        public bool Celebrating => _reset >= 0f;

        /// <summary>The player has scored (the running count this run).</summary>
        public event System.Action<int> Goal;

        /// <summary>
        /// Where the pitch goes: a strip along one side of a park (not the park that has something from avoid in it).
        /// spot: where the ball sits. dir: from the spot to the goal. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 spot, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0x0F007BA1);
            spot = default;
            dir = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var parks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Park)
                        parks.Add(c);
                }
            for (int i = parks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (parks[i], parks[j]) = (parks[j], parks[i]);
            }
            foreach (var park in parks)
            {
                if (keep.Exists(p => Mathf.Abs(p.x - park.x) < World.Lot * 0.5f + 4f && Mathf.Abs(p.z - park.z) < World.Lot * 0.5f + 4f))
                    continue;                                   // something else already has this park
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    var d = Quaternion.Euler(0f, (first + k) * 90f, 0f) * Vector3.forward;
                    var side = Vector3.Cross(Vector3.up, d);
                    var s = park + side * 14f - d * 3f;
                    var g = s + d * ShotLength;
                    bool clear = true;
                    for (float along = -3f; along <= ShotLength + GoalDepth + 1f && clear; along += 3f)
                        clear = !World.IsBlocked(s + d * along, 3.4f) && !world.IsWater(s + d * along, 4f);
                    if (!clear || world.NearRail(s, 8f) || world.NearRail(g, 8f))
                        continue;
                    spot = s;
                    dir = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (!Place(world, seed, avoid, out _spot, out _dir))
                return;
            _side = Vector3.Cross(Vector3.up, _dir);
            _goal = _spot + _dir * ShotLength;
            world.ClearScenery(_spot + _dir * (ShotLength * 0.5f), ShotLength * 0.5f + 6f);
            Build();
            PutBack();
            Exists = true;
        }

        void Build()
        {
            var white = Materials.For(Palette.White);
            var black = Materials.For(Palette.Hex("1D1F26"));
            // The ball: white, with dark patches all over it.
            _ball = new GameObject("Football").transform;
            _ball.SetParent(transform, false);
            _spin = new GameObject("Spin").transform;
            _spin.SetParent(_ball, false);
            Part(_spin, PrimitiveType.Sphere, Vector3.zero, Vector3.one * BallRadius * 2f, white, Quaternion.identity);
            var patches = new[]
            {
                Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
                new Vector3(1f, 1f, 1f), new Vector3(-1f, 1f, 1f), new Vector3(1f, 1f, -1f), new Vector3(-1f, 1f, -1f),
                new Vector3(1f, -1f, 1f), new Vector3(-1f, -1f, 1f), new Vector3(1f, -1f, -1f), new Vector3(-1f, -1f, -1f),
            };
            foreach (var p in patches)
                Part(_spin, PrimitiveType.Sphere, p.normalized * BallRadius * 0.86f, new Vector3(1.05f, 1.05f, 0.45f), black, Quaternion.LookRotation(p.normalized));

            // The goal: two posts and a crossbar (solid posts and back), with a pale net.
            var goal = new GameObject("Goal");
            goal.transform.SetParent(transform, false);
            goal.transform.SetPositionAndRotation(_goal + Vector3.up * 0.1f, Quaternion.LookRotation(_dir));
            goal.layer = World.WallLayer;
            const float height = 3.6f;
            foreach (float x in new[] { -1f, 1f })
            {
                Part(goal.transform, PrimitiveType.Cube, new Vector3(x * GoalHalfWidth, height * 0.5f, 0f), new Vector3(0.35f, height, 0.35f), white, Quaternion.identity);
                var post = goal.AddComponent<BoxCollider>();
                post.center = new Vector3(x * GoalHalfWidth, 1f, 0f);
                post.size = new Vector3(0.5f, 2f, 0.5f);
                var sideNet = goal.AddComponent<BoxCollider>();
                sideNet.center = new Vector3(x * GoalHalfWidth, 1f, GoalDepth * 0.5f);
                sideNet.size = new Vector3(0.3f, 2f, GoalDepth);
            }
            Part(goal.transform, PrimitiveType.Cube, new Vector3(0f, height, 0f), new Vector3(GoalHalfWidth * 2f + 0.35f, 0.35f, 0.35f), white, Quaternion.identity);
            var back = goal.AddComponent<BoxCollider>();
            back.center = new Vector3(0f, 1f, GoalDepth);
            back.size = new Vector3(GoalHalfWidth * 2f + 0.3f, 2f, 0.3f);
            var net = Materials.Glow(new Color(1f, 1f, 1f, 0.28f));
            _net = net;
            Part(goal.transform, PrimitiveType.Cube, new Vector3(0f, height * 0.5f, GoalDepth), new Vector3(GoalHalfWidth * 2f, height, 0.06f), net, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
                Part(goal.transform, PrimitiveType.Cube, new Vector3(x * GoalHalfWidth, height * 0.5f, GoalDepth * 0.5f), new Vector3(0.06f, height, GoalDepth), net, Quaternion.identity);
            Part(goal.transform, PrimitiveType.Cube, new Vector3(0f, height, GoalDepth * 0.5f), new Vector3(GoalHalfWidth * 2f, 0.06f, GoalDepth), net, Quaternion.identity);
            // The goal line and the spot.
            Part(goal.transform, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(GoalHalfWidth * 2f, 0.03f, 0.3f), white, Quaternion.identity);
            var spot = new GameObject("Spot").transform;
            spot.SetParent(transform, false);
            spot.position = _spot + Vector3.up * 0.14f;
            Part(spot, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.4f, 0.02f, 1.4f), white, Quaternion.identity);
        }

        Material _net;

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
            if (type != PrimitiveType.Sphere)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void PutBack()
        {
            _pos = _spot;
            _vel = Vector3.zero;
            _reset = -1f;
            _stuck = 0f;
            _ball.position = _pos + Vector3.up * (BallRadius + 0.1f);
        }

        /// <summary>For tests: the ball is struck by the player with this velocity.</summary>
        public void DebugKick(Vector3 velocity)
        {
            _vel = Vector3.ClampMagnitude(new Vector3(velocity.x, 0f, velocity.z), MaxSpeed);
            _playerKick = Time.time;
        }

        /// <summary>The nearest point of a car's footprint (its box, flat on the ground) to p.</summary>
        static Vector3 NearestOnCar(Car car, Vector3 p)
        {
            var local = car.transform.InverseTransformPoint(p);
            var e = car.Size.extents;
            local.x = Mathf.Clamp(local.x, -e.x, e.x);
            local.z = Mathf.Clamp(local.z, -e.z, e.z);
            local.y = 0f;
            var w = car.transform.TransformPoint(local);
            w.y = 0f;
            return w;
        }

        /// <summary>A car touching the ball knocks it on. True if it did.</summary>
        bool Strike(Car car)
        {
            var near = NearestOnCar(car, _pos);
            var away = _pos - near;
            away.y = 0f;
            float gap = away.magnitude;
            if (gap > BallRadius)
                return false;
            var n = gap > 0.05f ? away / gap : car.transform.forward;
            // The ball takes the car's closing speed and a bit more (it's light), and is pushed clear of the bodywork.
            var carV = car.Velocity;
            carV.y = 0f;
            float closing = Vector3.Dot(carV - _vel, n);
            if (closing > 0f)
                _vel += n * (closing * 1.45f);
            _vel = Vector3.ClampMagnitude(_vel, MaxSpeed);
            // Pushed clear of the bodywork - but never through a wall, a post or the net: pinned against something
            // solid it stays where it is (and stops trying to go that way).
            var target = near + n * (BallRadius + 0.02f);
            var push = target - _pos;
            push.y = 0f;
            float dist = push.magnitude;
            if (dist > 0.001f && Physics.SphereCast(_pos + Vector3.up, BallRadius * 0.85f, push / dist, out var hit, dist + 0.05f, Layers.WallMask, QueryTriggerInteraction.Ignore))
            {
                _pos += push / dist * Mathf.Max(0f, hit.distance - 0.05f);
                var wall = hit.normal;
                wall.y = 0f;
                if (wall.sqrMagnitude > 0.01f)
                {
                    wall.Normalize();
                    if (Vector3.Dot(_vel, wall) < 0f)
                        _vel -= wall * Vector3.Dot(_vel, wall);
                    // Squeezed between the car and the wall, it squirts out sideways along the wall rather than
                    // letting the car drive into it.
                    var along = Vector3.Cross(Vector3.up, wall);
                    float way = Vector3.Dot(_pos - car.transform.position, along) >= 0f ? 1f : -1f;
                    if (Vector3.Dot(_vel, along * way) < 7f)
                        _vel += along * (way * 7f);
                }
            }
            else
                _pos = target;
            return closing > 0.5f;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            if (!Exists)
                return;
            // (Where the ball was, measured along the pitch from the goal line: a goal is it crossing that line from the front.)
            float alongBefore = Vector3.Dot(_pos - _goal, _dir);
            if (Celebrating)
            {
                // In the back of the net: it settles, then it is put back on its spot.
                _vel = Vector3.Lerp(_vel, Vector3.zero, 1f - Mathf.Exp(-4f * dt));
                if ((_reset -= dt) <= 0f)
                {
                    Effects.Sparkle(_spot + Vector3.up * BallRadius, Palette.White, 20, 3f);
                    PutBack();
                    return;
                }
            }
            else
            {
                if (car != null && !car.Flying && !car.Hidden && car.Altitude < 1.5f && Strike(car))
                {
                    if (Time.time - _playerKick > 0.25f)
                        Sound.Play(Sfx.Thud, _pos, Mathf.Clamp01(_vel.magnitude / 20f), 1.5f);
                    _playerKick = Time.time;
                }
                if (police != null)
                    foreach (var cop in police)
                        if (cop != null && !cop.Flies && Strike(cop))
                            _playerKick = -100f;            // their touch, not yours: no goal for the player off a police car
            }

            // Somehow inside something solid (squeezed at a corner): eased back out the way it came.
            if (Physics.CheckSphere(_pos + Vector3.up, BallRadius * 0.5f, Layers.WallMask, QueryTriggerInteraction.Ignore))
            {
                var home = _spot - _pos;
                home.y = 0f;
                if (home.sqrMagnitude > 0.01f)
                    _pos += home.normalized * (6f * dt);
                _vel = Vector3.zero;
            }

            // Roll: bounce off anything solid, slow down on the grass.
            float speed = _vel.magnitude;
            if (speed > 0.05f)
            {
                var step = _vel * dt;
                var from = _pos + Vector3.up * 1f;
                if (Physics.SphereCast(from, BallRadius * 0.85f, _vel / speed, out var hit, step.magnitude + 0.05f, Layers.WallMask, QueryTriggerInteraction.Ignore))
                {
                    var normal = hit.normal;
                    normal.y = 0f;
                    if (normal.sqrMagnitude > 0.01f)
                        _vel = Vector3.Reflect(_vel, normal.normalized) * Bounce;
                    else
                        _vel = -_vel * Bounce;
                }
                else
                    _pos += step;
                _vel *= Mathf.Exp(-Friction * dt);
                if (_vel.magnitude < 0.25f)
                    _vel = Vector3.zero;
                // It rolls the way it is going.
                _spin.Rotate(Vector3.Cross(Vector3.up, _vel.normalized), speed / BallRadius * Mathf.Rad2Deg * dt, Space.World);
            }
            _ball.position = _pos + Vector3.up * (BallRadius + 0.1f);
            if (Celebrating)
                return;

            // Over the line between the posts?
            var rel = _pos - _goal;
            float along = Vector3.Dot(rel, _dir), across = Vector3.Dot(rel, _side);
            if (alongBefore <= 0.2f && along > 0.2f && along < GoalDepth + 1f && Mathf.Abs(across) < GoalHalfWidth - 0.3f)
            {
                _reset = ResetAfterGoal;
                if (Time.time - _playerKick < KickMemory)
                {
                    Goals++;
                    Effects.Sparkle(_goal + Vector3.up * 2f, Palette.Accent, 40, 6f, Vector3.up * 4f);
                    Effects.Sparkle(_goal + Vector3.up * 2f, Palette.White, 30, 6f, Vector3.up * 4f);
                    Sound.Play(Sfx.AirHorn, _goal, 0.9f, 1.3f);
                    Goal?.Invoke(Goals);
                }
                return;
            }
            // In the river, off across town, or wedged somewhere for a while: back on the spot.
            bool lost = _world.IsWater(_pos, 0.5f) || (_pos - _spot).sqrMagnitude > TooFar * TooFar;
            // (Lying still out of the park: back in a few seconds. Lying still somewhere in the park: left a good while, in case it is being lined up.)
            bool still = _vel == Vector3.zero, outOfPark = (_pos - _spot).sqrMagnitude > 32f * 32f;
            _stuck = lost ? _stuck + dt * 4f : still && outOfPark ? _stuck + dt * 5f : still && (_pos - _spot).sqrMagnitude > 4f ? _stuck + dt : 0f;
            if (_stuck > 20f || lost && _stuck > 2f)
            {
                Effects.Sparkle(_spot + Vector3.up * BallRadius, Palette.White, 20, 3f);
                PutBack();
            }
        }

        void OnDestroy()
        {
            if (_net != null)
                Destroy(_net);
        }
    }
}

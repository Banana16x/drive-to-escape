using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The submarine: all that shows of it is a periscope cutting along the surface of the bay, to and fro
    /// along its patrol line, a little wake behind it. Ram the periscope with a boat and the submarine comes
    /// up to see what hit it - a long dark hull breaking the surface in a rush of water - lifting the boat
    /// that rammed it and throwing off any police boat that is over it. It lies there a few seconds and dives
    /// again; the periscope is back a while later. It hurts nobody and nothing here is solid. Where it patrols
    /// comes from the map seed and where it is on its line from the run clock.
    /// </summary>
    public class Submarine : MonoBehaviour
    {
        public const int RamBonus = 80, PoliceBonus = 50;
        public const float Patrol = 60f, Speed = 7f, Reach = 2.8f, RamSpeed = 5f, RiseTime = 1.2f, UpFor = 5f, DiveTime = 1.5f, AwayFor = 30f, HullLong = 26f, HullWide = 4.4f,
            LiftHeight = 4f, LiftTime = 1.3f, FromOthers = 90f, Deep = 5f;

        public enum Phase { Patrol, Rising, Up, Diving, Away }

        World _world;
        Vector3 _centre, _along, _at, _heading;
        Transform _scope, _hull;
        Phase _phase;
        float _clock, _t, _wake;
        readonly HashSet<PoliceCar> _thrown = new();

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        /// <summary>The way its patrol line lies.</summary>
        public Vector3 Along => _along;
        public Phase Now => _phase;
        /// <summary>Where the periscope is (or where the hull came up).</summary>
        public Vector3 Position => _phase == Phase.Patrol ? PatrolAt(_centre, _along, _clock) : _at;
        public int Surfacings { get; private set; }
        /// <summary>The run clock it keeps time by (tests wind it on).</summary>
        public float Clock { get => _clock; set => _clock = value; }

        /// <summary>The player's boat has rammed the periscope: up it comes.</summary>
        public event System.Action Rammed;
        /// <summary>A police boat has been thrown off the hull as it surfaced.</summary>
        public event System.Action<PoliceCar> Threw;

        /// <summary>Where the periscope is on its line (to one end and back again), this long into the run.</summary>
        public static Vector3 PatrolAt(Vector3 centre, Vector3 along, float clock) => centre + along * (Mathf.PingPong(clock * Speed, Patrol * 2f) - Patrol);

        /// <summary>Which way it is going there (+1 along the line, -1 back).</summary>
        public static float WayAt(float clock) => Mathf.Repeat(clock * Speed, Patrol * 4f) < Patrol * 2f ? 1f : -1f;

        /// <summary>Is a boat going this way, this far from a periscope going that way, ramming it?</summary>
        /// (The boat has to be going at it itself, too: a boat lying still in its path, run into by the periscope, has rammed nothing.)
        public static bool Rams(Vector3 boatVelocity, Vector3 scopeVelocity, Vector3 toScope)
        {
            if (toScope.sqrMagnitude < 0.0001f)
                return false;
            var d = toScope.normalized;
            return Vector3.Dot(boatVelocity, d) >= RamSpeed * 0.6f && Vector3.Dot(boatVelocity - scopeVelocity, d) >= RamSpeed;
        }

        /// <summary>How far under the surface the top of the hull is, this far (0-1) through coming up (or 1-0 going down).</summary>
        public static float DepthAt(float through) => Mathf.Lerp(Deep, 0f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(through)));

        /// <summary>Is a boat here over the hull (lying along heading at at)?</summary>
        public static bool OverHull(Vector3 at, Vector3 heading, Vector3 boat)
        {
            var rel = new Vector3(boat.x - at.x, 0f, boat.z - at.z);
            return Mathf.Abs(Vector3.Dot(rel, heading)) < HullLong * 0.5f && Mathf.Abs(Vector3.Dot(rel, Vector3.Cross(Vector3.up, heading))) < HullWide * 0.5f + 1.2f;
        }

        /// <summary>
        /// Where it patrols: an east-west line through the middle of a block of open sea, open water all the way along
        /// it and a hull's width each side, far from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0x5B0A7);
            centre = default;
            along = Vector3.right;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<Vector3>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    bool open = true;
                    for (float s = -Patrol - HullLong * 0.5f; s <= Patrol + HullLong * 0.5f && open; s += 8f)
                    {
                        var p = c + Vector3.right * s;
                        open = world.IsBoatWater(p, 8f) && !world.UnderBridge(p) && !keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < FromOthers * 0.62f);
                    }
                    if (open && !keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < FromOthers))
                        spots.Add(c);
                }
            if (spots.Count == 0)
                return false;
            centre = spots[rng.Next(spots.Count)];
            return true;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (!Place(world, seed, avoid, out _centre, out _along))
                return;
            var steel = Materials.For(Palette.Hex("3A4350"));
            var dark = Materials.For(Palette.Hex("242A33"));
            var glass = Materials.For(Palette.Hex("9FE0FF"));
            // The periscope: a thin mast with a square head and a glint of glass.
            _scope = new GameObject("Periscope").transform;
            _scope.SetParent(transform, false);
            Part(_scope, PrimitiveType.Cylinder, new Vector3(0f, 0.9f, 0f), new Vector3(0.28f, 1.2f, 0.28f), steel);
            Part(_scope, PrimitiveType.Cube, new Vector3(0f, 2.1f, 0.12f), new Vector3(0.5f, 0.45f, 0.7f), steel);
            Part(_scope, PrimitiveType.Cube, new Vector3(0f, 2.12f, 0.5f), new Vector3(0.34f, 0.26f, 0.06f), glass);
            // The hull: long and dark, a conning tower with planes on it, the periscope's stump on top.
            _hull = new GameObject("SubmarineHull").transform;
            _hull.SetParent(transform, false);
            Part(_hull, PrimitiveType.Sphere, new Vector3(0f, -1.6f, 0f), new Vector3(HullWide, 4f, HullLong), dark);
            Part(_hull, PrimitiveType.Cube, new Vector3(0f, 0.9f, 2f), new Vector3(1.8f, 2.4f, 4.6f), steel);
            Part(_hull, PrimitiveType.Cube, new Vector3(0f, 1.3f, 2.4f), new Vector3(4.2f, 0.2f, 1.2f), steel);
            Part(_hull, PrimitiveType.Cylinder, new Vector3(0f, 2.6f, 2.6f), new Vector3(0.28f, 0.6f, 0.28f), steel);
            Part(_hull, PrimitiveType.Cube, new Vector3(0f, 0.6f, -HullLong * 0.46f), new Vector3(0.3f, 2f, 1.6f), dark);       // the rudder
            _hull.gameObject.SetActive(false);
            Exists = true;
            Show();
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The periscope where the clock puts it, looking the way it goes.</summary>
        void Show()
        {
            var p = PatrolAt(_centre, _along, _clock);
            _scope.SetPositionAndRotation(p + Vector3.up * (World.SeaLevel - 0.2f), Quaternion.LookRotation(_along * WayAt(_clock)));
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            _clock += dt;
            float away = where.HasValue ? Flat(where.Value - Position).magnitude : float.MaxValue;
            switch (_phase)
            {
                case Phase.Patrol:
                {
                    Show();
                    var p = PatrolAt(_centre, _along, _clock);
                    if (away < 200f && (_wake -= dt) <= 0f)
                    {
                        _wake = 0.18f;
                        Effects.Splash(p - _along * (WayAt(_clock) * 0.8f), 0.35f);
                    }
                    if (car == null || !car.IsBoatHull || car.Flying || car.Hidden || car.Hopping)
                        break;
                    var to = Flat(p - car.transform.position);
                    // (How fast the boat is closing on it - the periscope is moving too: a boat keeping pace beside it and
                    // drifting in is no ram.)
                    if (to.sqrMagnitude > Reach * Reach || !Rams(Flat(car.Velocity), _along * (WayAt(_clock) * Speed), to))
                        break;
                    // Rammed: up it comes, where it is, lying the way it was going.
                    _phase = Phase.Rising;
                    _t = 0f;
                    _at = p;
                    _heading = _along * WayAt(_clock);
                    _thrown.Clear();
                    Surfacings++;
                    _scope.gameObject.SetActive(false);
                    _hull.gameObject.SetActive(true);
                    Sound.Play(Sfx.Impact, p, 0.8f, 1.6f);
                    Sound.Play(Sfx.BoatHorn, p, 0.8f, 0.6f);       // the klaxon
                    Rammed?.Invoke();
                    break;
                }
                case Phase.Rising:
                case Phase.Up:
                case Phase.Diving:
                {
                    _t += dt;
                    float through = _phase == Phase.Rising ? _t / RiseTime : _phase == Phase.Diving ? 1f - _t / DiveTime : 1f;
                    // (Its deck stands a little out of the sea when it is right up.)
                    _hull.SetPositionAndRotation(_at + Vector3.up * (World.SeaLevel + 0.5f - DepthAt(through)), Quaternion.LookRotation(_heading));
                    if (_phase != Phase.Up && away < 200f && Random.value < dt * 25f)
                        Effects.Splash(_at + _heading * Random.Range(-HullLong * 0.45f, HullLong * 0.45f) + Vector3.Cross(Vector3.up, _heading) * Random.Range(-2.5f, 2.5f), 2f);
                    if (_phase == Phase.Rising)
                    {
                        // Whatever is over it as it breaks the surface goes up with it: the boat that rammed it lifted, police boats thrown off.
                        if (through > 0.5f)
                        {
                            if (car != null && car.IsBoatHull && !car.Flying && !car.Hopping && OverHull(_at, _heading, car.transform.position))
                                car.Hop(LiftHeight, LiftTime);
                            if (police != null)
                                foreach (var cop in police)
                                {
                                    if (cop == null || !cop.IsBoat || cop.IsWrecked || _thrown.Contains(cop) || !OverHull(_at, _heading, cop.transform.position))
                                        continue;
                                    _thrown.Add(cop);
                                    var off = Vector3.Cross(Vector3.up, _heading) * Mathf.Sign(Vector3.Dot(cop.transform.position - _at, Vector3.Cross(Vector3.up, _heading)) + 0.001f);
                                    cop.Knock(off * 12f, 0.5f);
                                    Effects.Splash(cop.transform.position, 2.5f);
                                    Threw?.Invoke(cop);
                                }
                        }
                        if (_t >= RiseTime)
                        {
                            _phase = Phase.Up;
                            _t = 0f;
                            Effects.Shake(0.4f);
                        }
                    }
                    else if (_phase == Phase.Up && _t >= UpFor)
                    {
                        _phase = Phase.Diving;
                        _t = 0f;
                        Sound.Play(Sfx.BoatHorn, _at, 0.6f, 0.5f);
                    }
                    else if (_phase == Phase.Diving && _t >= DiveTime)
                    {
                        _phase = Phase.Away;
                        _t = 0f;
                        _hull.gameObject.SetActive(false);
                    }
                    break;
                }
                case Phase.Away:
                    // Under, and nothing to see; then the periscope again, wherever its patrol has got to.
                    _t += dt;
                    if (_t < AwayFor)
                        break;
                    _phase = Phase.Patrol;
                    _scope.gameObject.SetActive(true);
                    Show();
                    break;
            }
        }
    }
}

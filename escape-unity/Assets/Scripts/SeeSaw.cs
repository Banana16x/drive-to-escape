using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The giant see-saw: a plank fourteen metres long on a pivot near the edge of a park, one end down on the
    /// grass towards the middle of the park, the other up in the air towards the road. Park the car on the low
    /// end and wait: when a police car comes charging over the high end it slams that end down - and the car
    /// is flung off the other, right across the park. Sitting still with the police coming is the price. The
    /// plank swings back by itself afterwards. Nothing here is solid. Which park, and which way the plank
    /// lies, come from the map seed.
    /// </summary>
    public class SeeSaw : MonoBehaviour
    {
        public const int FlingBonus = 150;
        public const float HalfPlank = 7f, PivotHeight = 1.6f, Tilt = 12f, SeatRadius = 2.4f, SeatSpeed = 2f, SeatFor = 0.4f, HighWide = 2.6f, Throw = 16f, ThrowHeight = 8f,
            ThrowTime = 2f, CopJump = 0.45f, CopUp = 2.6f, CopStunned = 2.5f, SwingsBack = 6f, Again = 30f, KeepClear = 14f;

        enum State { Ready, CopOn, Flipped }

        Vector3 _pivot, _dir;
        Transform _plank;
        State _state;
        PoliceCar _cop;
        float _seated, _t, _ready, _tilt = -Tilt;       // _tilt: the angle of the plank (-Tilt: the inward end down)
        bool _told;
        float _toldAt = -99f;

        public bool Exists { get; private set; }
        public Vector3 Pivot => _pivot;
        /// <summary>The way along the plank from its high end to its low end: in towards the middle of the park.</summary>
        public Vector3 Direction => _dir;
        public Vector3 Low => LowEnd(_pivot, _dir);
        public Vector3 High => HighEnd(_pivot, _dir);
        /// <summary>The player's car is sitting on the low end.</summary>
        public bool Seated => _seated >= SeatFor;
        public int Flings { get; private set; }

        /// <summary>The player has parked on the low end (once each time).</summary>
        public event System.Action Sat;
        /// <summary>A police car has come down on the high end and the player has been flung.</summary>
        public event System.Action<PoliceCar> Flung;

        public static Vector3 LowEnd(Vector3 pivot, Vector3 dir) => pivot + dir * (HalfPlank - 1f);
        public static Vector3 HighEnd(Vector3 pivot, Vector3 dir) => pivot - dir * (HalfPlank - 1f);
        /// <summary>Where a car flung off the low end comes down.</summary>
        public static Vector3 Landing(Vector3 pivot, Vector3 dir) => LowEnd(pivot, dir) + dir * Throw;

        /// <summary>Is a car here, going this fast, sitting on the low end?</summary>
        public static bool OnLowEnd(Vector3 pivot, Vector3 dir, Vector3 car, float speed)
        {
            var low = LowEnd(pivot, dir);
            return speed < SeatSpeed && new Vector2(car.x - low.x, car.z - low.z).sqrMagnitude < SeatRadius * SeatRadius;
        }

        /// <summary>Is a police car here over the high half of the plank?</summary>
        public static bool OverHighEnd(Vector3 pivot, Vector3 dir, Vector3 p)
        {
            var rel = new Vector3(p.x - pivot.x, 0f, p.z - pivot.z);
            float along = Vector3.Dot(rel, -dir), across = Vector3.Dot(rel, Vector3.Cross(Vector3.up, dir));
            return along > 1.5f && along < HalfPlank + 1.5f && Mathf.Abs(across) < HighWide;
        }

        /// <summary>
        /// Where it stands: its pivot in a corner of a park, the plank lying along one side of the park with the low
        /// end in towards the middle - so that the car is flung further into the park, on to open grass, never into
        /// the street. Clear of everything in avoid, plank and landing both. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 pivot, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0x5EE5A);
            pivot = default;
            dir = Vector3.right;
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
            bool Open(Vector3 p, float radius, float from) =>
                world.DistrictAt(p) == District.Park && world.TileAt(World.TileOf(p)) == Tile.Lot && !World.IsBlocked(p, radius) && !world.IsWater(p, 2f)
                && !keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < from);
            foreach (var park in parks)
            {
                int first = rng.Next(8);
                for (int k = 0; k < 8; k++)
                {
                    int pick = (first + k) % 8, corner = pick / 2;
                    float sx = corner % 2 == 0 ? -1f : 1f, sz = corner / 2 == 0 ? -1f : 1f;
                    var c = park + new Vector3(sx * 13f, 0f, sz * 13f);
                    var d = pick % 2 == 0 ? Vector3.right * -sx : Vector3.forward * -sz;
                    if (world.NearRail(c, 14f) || !Open(c, 3.5f, KeepClear) || !Open(HighEnd(c, d), 3f, KeepClear - 3f) || !Open(LowEnd(c, d), 3f, KeepClear - 3f)
                        || !Open(Landing(c, d), 4.5f, 12f) || !Open(LowEnd(c, d) + d * (Throw * 0.5f), 2.5f, 8f))
                        continue;
                    pivot = c;
                    dir = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _pivot, out _dir))
                return;
            world.ClearScenery(_pivot, HalfPlank + 2f);
            world.ClearScenery(Landing(_pivot, _dir), 4f);
            var blue = Materials.For(Palette.Hex("2F6FD8"));
            var red = Materials.For(Palette.Hex("E8323C"));
            var yellow = Materials.For(Palette.Hex("FFD21F"));
            var root = new GameObject("SeeSaw").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_pivot + Vector3.up * World.LotGround, Quaternion.LookRotation(_dir));       // local z runs from the high end to the low end
            // The stand: two legs each side of the plank and the bar it turns on.
            foreach (float x in new[] { -1.6f, 1.6f })
                foreach (float lean in new[] { -18f, 18f })
                    Part(root, new Vector3(x, PivotHeight * 0.5f, 0f), new Vector3(0.3f, PivotHeight * 1.15f, 0.3f), blue).localRotation = Quaternion.Euler(lean, 0f, 0f);
            Part(root, new Vector3(0f, PivotHeight, 0f), new Vector3(3.6f, 0.3f, 0.3f), blue);
            // The plank: red, a yellow pad at each end, a handle bar by each.
            _plank = new GameObject("Plank").transform;
            _plank.SetParent(root, false);
            _plank.localPosition = new Vector3(0f, PivotHeight + 0.2f, 0f);
            Part(_plank, Vector3.zero, new Vector3(2.6f, 0.3f, HalfPlank * 2f), red);
            foreach (float z in new[] { -1f, 1f })
            {
                Part(_plank, new Vector3(0f, 0.18f, z * (HalfPlank - 1.2f)), new Vector3(2.6f, 0.1f, 2.4f), yellow);
                Part(_plank, new Vector3(0f, 0.6f, z * (HalfPlank - 2.8f)), new Vector3(2.2f, 0.16f, 0.16f), blue);
                foreach (float x in new[] { -1f, 1f })
                    Part(_plank, new Vector3(x, 0.4f, z * (HalfPlank - 2.8f)), new Vector3(0.16f, 0.5f, 0.16f), blue);
            }
            Exists = true;
            Lie();
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The plank at its angle (positive: the low end - local +z - up).</summary>
        void Lie() => _plank.localRotation = Quaternion.Euler(-_tilt, 0f, 0f);

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            bool onIt = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.Hopping && OnLowEnd(_pivot, _dir, car.transform.position, car.Speed);
            switch (_state)
            {
                case State.Ready:
                    _tilt = Mathf.MoveTowards(_tilt, -Tilt, 30f * dt);
                    Lie();
                    _seated = onIt && Time.time >= _ready ? _seated + dt : 0f;
                    if (!Seated)
                    {
                        _told = false;
                        break;
                    }
                    // (Told once each time - and not again for a few seconds, however the car shuffles about on the seat.)
                    if (!_told && Time.time - _toldAt > 5f)
                    {
                        _toldAt = Time.time;
                        Sat?.Invoke();
                    }
                    _told = true;
                    if (police == null)
                        break;
                    // A police car over the high end: up on to it it goes...
                    foreach (var cop in police)
                    {
                        if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Speed < 3f || !OverHighEnd(_pivot, _dir, cop.transform.position))
                            continue;
                        _cop = cop;
                        _state = State.CopOn;
                        _t = 0f;
                        cop.Disable(CopStunned);
                        _ready = Time.time + Again;         // (fling or no fling: it is not a police-stopper to be worked every few seconds)
                        Sound.Play(Sfx.Ramp, High, 0.8f, 1.2f);
                        break;
                    }
                    break;
                case State.CopOn:
                    // ...and down it comes, plank and all.
                    _t += dt;
                    float through = Mathf.Clamp01(_t / CopJump);
                    if (_cop != null && !_cop.HeldByMagnet)
                        _cop.Lifted = through < 1f ? Mathf.Sin(through * Mathf.PI) * CopUp + (1f - through) * 0.5f : 0f;
                    if (through < 1f)
                        break;
                    _state = State.Flipped;
                    _t = 0f;
                    Sound.Play(Sfx.Thud, High, 1f, 0.7f);
                    Sound.Play(Sfx.Whoosh, null, 0.9f, 0.8f);
                    Effects.Dust(High, Vector3.up * 3f);
                    Effects.Shake(0.5f);
                    if (onIt || (car != null && !car.Flying && !car.Hopping && Flat(car.transform.position - Low).sqrMagnitude < SeatRadius * SeatRadius))
                    {
                        // The car on the other end: flung in towards the middle of the park.
                        car.Hop(ThrowHeight, ThrowTime);
                        if (car.Hopping)
                        {
                            car.Rb.linearVelocity = _dir * (Throw / ThrowTime);
                            Flings++;
                            _ready = Time.time + Again;
                            Flung?.Invoke(_cop);
                        }
                    }
                    _cop = null;
                    _seated = 0f;
                    break;
                case State.Flipped:
                    // Slammed over; after a while it swings slowly back.
                    _t += dt;
                    _tilt = _t < SwingsBack ? Mathf.MoveTowards(_tilt, Tilt, 200f * dt) : Mathf.MoveTowards(_tilt, -Tilt, 12f * dt);
                    Lie();
                    if (_t >= SwingsBack && _tilt <= -Tilt + 0.01f)
                        _state = State.Ready;
                    break;
            }
        }

        /// <summary>The run is over: no police car left in the air over the high end.</summary>
        public void Drop()
        {
            if (_cop != null && !_cop.HeldByMagnet)
                _cop.Lifted = 0f;
        }

        void OnDestroy() => Drop();
    }
}

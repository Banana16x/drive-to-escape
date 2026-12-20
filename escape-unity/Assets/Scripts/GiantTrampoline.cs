using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The giant trampoline: a round one twelve metres across, sunk level with the grass in a corner of a park.
    /// Drive on to it and the car is thrown up; the mat soaks up most of its speed, so with a little steering
    /// it comes down on the mat again - and the next bounce is higher and worth more, up to five in a row.
    /// Then the springs need a rest. A police car that drives on to it is thrown off. It is all springs: nothing
    /// about it is solid and it never hurts the car. Which park comes from the map seed.
    /// </summary>
    public class GiantTrampoline : MonoBehaviour
    {
        public const int MaxChain = 5, PoliceBonus = 30;
        public const float Radius = 6f, MinSpeed = 4f, Dwell = 0.3f, Rest = 20f, SoakTo = 4f, KeepClear = 17f, PoliceUp = 4f, PoliceTime = 1.1f, PoliceAgain = 8f;

        class Thrown
        {
            public PoliceCar Cop;
            public float T;
        }

        Vector3 _at;
        Transform _mat;
        float _dwell, _restUntil = -99f, _kick;
        int _chain;
        PlayerCar _car;
        readonly List<Thrown> _thrown = new();
        readonly Dictionary<PoliceCar, float> _again = new();

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>Bounces in a row so far.</summary>
        public int Chain => _chain;
        public bool Resting => Time.time < _restUntil;
        public int Bounces { get; private set; }

        /// <summary>The player's car has been thrown up: which bounce in a row this is.</summary>
        public event System.Action<int> Bounced;
        /// <summary>The row is over: how many it came to.</summary>
        public event System.Action<int> Ended;
        /// <summary>A police car has been thrown off.</summary>
        public event System.Action<PoliceCar> ThrewPolice;

        /// <summary>How high the nth bounce in a row throws the car.</summary>
        public static float HeightFor(int n) => 2.5f + 1.5f * Mathf.Clamp(n, 1, MaxChain);

        /// <summary>How long the nth bounce in a row keeps it up.</summary>
        public static float TimeFor(int n) => 1f + 0.18f * Mathf.Clamp(n, 1, MaxChain);

        /// <summary>What the nth bounce in a row pays.</summary>
        public static int PrizeFor(int n) => 5 + 5 * Mathf.Clamp(n, 1, MaxChain);

        /// <summary>How long the springs rest after a row of this many.</summary>
        public static float RestAfter(int row) => Rest * Mathf.Clamp(row, 0, MaxChain) / MaxChain;

        /// <summary>Is a car here on the mat (of a trampoline at at)?</summary>
        public static bool OnMat(Vector3 at, Vector3 car) => new Vector2(car.x - at.x, car.z - at.z).sqrMagnitude < (Radius - 0.5f) * (Radius - 0.5f);

        /// <summary>
        /// Where it lies: in a corner of a park, on clear grass, away from the railway and from everything in avoid.
        /// Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at)
        {
            var rng = new System.Random(seed ^ 0x7BA3);
            at = default;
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
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                    if (world.NearRail(c, 14f) || World.IsBlocked(c, Radius + 1.5f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park
                        || world.TileAt(World.TileOf(c)) != Tile.Lot || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < KeepClear))
                        continue;
                    at = c;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at))
                return;
            world.ClearScenery(_at, Radius + 1.5f);
            var rim = Materials.For(Palette.Hex("2F6FD8"));
            var pad = Materials.For(Palette.Hex("FFD21F"));
            var black = Materials.For(Palette.Hex("1D1F26"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var root = new GameObject("GiantTrampoline").transform;
            root.SetParent(transform, false);
            root.position = _at + Vector3.up * World.Curb;
            // Sunk level with the grass: a blue rim, a ring of yellow pads over the springs, the black mat with a white cross.
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(Radius * 2f + 1.2f, 0.05f, Radius * 2f + 1.2f), rim);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(Radius * 2f, 0.05f, Radius * 2f), pad);
            _mat = new GameObject("Mat").transform;
            _mat.SetParent(root, false);
            Part(_mat, PrimitiveType.Cylinder, new Vector3(0f, 0.22f, 0f), new Vector3(Radius * 2f - 1.6f, 0.04f, Radius * 2f - 1.6f), black);       // (high enough to stay above the pads when it dips)
            Part(_mat, PrimitiveType.Cube, new Vector3(0f, 0.27f, 0f), new Vector3(3f, 0.02f, 0.3f), white);
            Part(_mat, PrimitiveType.Cube, new Vector3(0f, 0.27f, 0f), new Vector3(0.3f, 0.02f, 3f), white);
            Exists = true;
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

        void Throw(PlayerCar car, int n)
        {
            car.Hop(HeightFor(n), TimeFor(n));
            if (!car.Hopping)
                return;
            // The mat soaks up speed: the car goes up more than along, and can come down on it again.
            var flat = Flat(car.Velocity);
            if (flat.magnitude > SoakTo)
                car.Rb.linearVelocity = flat.normalized * SoakTo;
            _chain = n;
            _car = car;
            _dwell = 0f;
            _kick = 0.45f;
            Bounces++;
            Sound.Play(Sfx.Ramp, _at, 0.8f, 0.7f + n * 0.12f);
            Effects.Dust(car.transform.position, Vector3.up * 3f);
            Bounced?.Invoke(n);
        }

        void End()
        {
            int was = _chain;
            _chain = 0;
            _car = null;
            _dwell = 0f;
            // (Every row is followed by a rest in proportion - or two bounces and off, again and again, would pay better than five.)
            if (was > 0)
                _restUntil = Time.time + RestAfter(was);
            if (was > 0)
                Ended?.Invoke(was);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            // The mat: down under the car's weight, up with a twang when it throws.
            _kick = Mathf.Max(0f, _kick - dt);
            float give = _dwell > 0f ? -0.1f : Mathf.Sin(_kick / 0.45f * Mathf.PI * 3f) * 0.12f * (_kick / 0.45f);
            _mat.localPosition = new Vector3(0f, give, 0f);
            if (_chain > 0 && (car == null || car != _car || car.Flying || car.Hidden))
                End();
            if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.Hopping)
            {
                bool onMat = OnMat(_at, car.transform.position);
                if (_chain > 0)
                {
                    // Down again: on the mat (thrown again after a moment - time to steer) or off it (the row is over).
                    if (!onMat || _chain >= MaxChain)
                        End();
                    else if ((_dwell += dt) >= Dwell)
                        Throw(car, _chain + 1);
                }
                else if (onMat && !Resting && car.Speed >= MinSpeed)
                    Throw(car, 1);
            }
            // Police cars thrown off (the look of it is done here: up and down again while they are knocked aside).
            for (int i = _thrown.Count - 1; i >= 0; i--)
            {
                var t = _thrown[i];
                t.T += dt;
                float through = t.T / PoliceTime;
                if (t.Cop == null || t.Cop.IsWrecked || t.Cop.HeldByMagnet || through >= 1f)
                {
                    if (t.Cop != null && !t.Cop.HeldByMagnet)
                        t.Cop.Lifted = 0f;
                    _thrown.RemoveAt(i);
                    continue;
                }
                t.Cop.Lifted = 4f * PoliceUp * through * (1f - through);
            }
            if (police == null || (where.HasValue && Flat(where.Value - _at).sqrMagnitude > 200f * 200f))
                return;
            foreach (var cop in police)
            {
                if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Speed < 2f || !OnMat(_at, cop.transform.position)
                    || _again.TryGetValue(cop, out float again) && Time.time < again)
                    continue;
                _again[cop] = Time.time + PoliceAgain;
                var off = Flat(cop.transform.position - _at);
                cop.Knock((off.sqrMagnitude > 0.05f ? off.normalized : Flat(cop.transform.forward).normalized) * 8f, 0f);
                cop.Disable(PoliceTime + 0.6f);
                _thrown.Add(new Thrown { Cop = cop });
                _kick = 0.45f;
                Sound.Play(Sfx.Ramp, _at, 0.7f, 0.6f);
                ThrewPolice?.Invoke(cop);
            }
        }

        /// <summary>The run is over: no police car left hanging in the air over it.</summary>
        public void Drop()
        {
            foreach (var t in _thrown)
                if (t.Cop != null && !t.Cop.HeldByMagnet)
                    t.Cop.Lifted = 0f;
            _thrown.Clear();
        }

        void OnDestroy() => Drop();
    }
}

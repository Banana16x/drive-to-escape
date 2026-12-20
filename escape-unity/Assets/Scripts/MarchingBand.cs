using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A marching band practising in a corner of a park: nine players in red jackets and tall hats, three by
    /// three, marching up and down a short path behind their leader's baton - a tuba, trumpets, a big drum,
    /// cymbals. Drive through them and they scatter in all directions (nobody is ever hurt) and the
    /// instruments go flying; if there is a police car about, the tuba comes down on it, and that police car
    /// is going nowhere for a moment. They form up again later, when nobody is near. Where they practise
    /// comes from the map seed.
    /// </summary>
    public class MarchingBand : MonoBehaviour
    {
        public const int Players = 9, ScatterBonus = 40, TubaBonus = 60;
        public const float Spacing = 2.2f, March = 6f, MarchSpeed = 1.3f, ScatterWithin = 4.6f, ScatterSpeed = 5f, RunFor = 1.5f, RunSpeed = 6.5f, TubaRange = 45f,
            TubaFlight = 1.5f, TubaSits = 5f, FormsUpAfter = 60f, KeepClear = 22f;

        class Instrument
        {
            public Transform T;
            public int Carrier;
            public Vector3 Held;            // where it is carried, in the carrier's space
            public Vector3 Velocity, Spin;
            public bool Loose;
        }

        Vector3 _at, _dir, _park;
        readonly List<VoxelPerson> _players = new();
        readonly List<Vector3> _slot = new(), _pos = new(), _run = new();
        readonly List<Instrument> _instruments = new();
        Instrument _tuba;
        PoliceCar _tubaOn;
        Vector3 _tubaFrom;
        float _clock, _scattered = -1f, _tubaTime = -1f, _tune;
        bool _tubaLanded;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        public Vector3 Direction => _dir;
        public bool Scattered => _scattered >= 0f;
        public int Scatters { get; private set; }
        /// <summary>The middle of the band right now.</summary>
        public Vector3 Centre => _at + _dir * Along(_clock);

        /// <summary>The player has driven through the band.</summary>
        public event System.Action Scatter;
        /// <summary>The tuba has come down on a police car.</summary>
        public event System.Action<PoliceCar> TubaLanded;

        /// <summary>How far along its path the band is at this time: up and down, March metres each way from the middle.</summary>
        public static float Along(float clock) => Mathf.PingPong(clock * MarchSpeed + March, March * 2f) - March;

        /// <summary>Where player i stands in the band: three ranks of three.</summary>
        public static Vector3 SlotOf(int i, Vector3 dir)
        {
            var side = Vector3.Cross(Vector3.up, dir);
            return dir * ((1 - i / 3) * Spacing) + side * ((i % 3 - 1) * Spacing);
        }

        /// <summary>
        /// Where they practise: a corner of a park, on clear ground with room to march, with nothing from avoid within
        /// KeepClear metres (so it can share a park with something in another corner). dir: the way the path runs.
        /// Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 dir, out Vector3 inPark)
        {
            var rng = new System.Random(seed ^ 0xBA2D);
            at = inPark = default;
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
            foreach (var park in parks)
            {
                int first = rng.Next(4);
                bool alongX = rng.Next(2) == 0;
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                    var d = alongX ? Vector3.right : Vector3.forward;
                    if (keep.Exists(p => Vector3.Distance(new Vector3(p.x, 0f, p.z), c) < KeepClear) || world.NearRail(c, 14f))
                        continue;
                    bool clear = true;
                    foreach (float s in new[] { -March, 0f, March })
                        clear &= !World.IsBlocked(c + d * s, 4.2f) && world.DistrictAt(c + d * s) == District.Park;
                    if (!clear)
                        continue;
                    at = c;
                    dir = d;
                    inPark = park;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _dir, out _park))
                return;
            world.ClearScenery(_at, March + 5f);
            var red = Palette.Hex("C8322A");
            var brass = Materials.For(Palette.Hex("E8B830"));
            var white = Materials.For(Palette.White);
            var dark = Materials.For(Palette.Hex("2A2D34"));
            var band = Materials.For(Palette.Hex("C8322A"));
            for (int i = 0; i < Players; i++)
            {
                var go = new GameObject("BandPlayer");
                go.transform.SetParent(transform, false);
                var p = go.AddComponent<VoxelPerson>();
                var o = Pedestrian.RandomOutfit();
                p.Build(red, Palette.Hex("1D1F26"), Palette.White, false, o.skin, o.hair);
                _players.Add(p);
                _slot.Add(SlotOf(i, _dir));
                _pos.Add(_at + _slot[i]);
                _run.Add(Vector3.zero);
            }
            // The instruments, drawn big: the leader's baton, two trumpets, a big drum, cymbals, and the tuba at the back.
            Carry(1, new Vector3(0.35f, 1.5f, 0.3f), Box(new Vector3(0.1f, 1.5f, 0.1f), white, new Vector3(0f, 0f, 0f)), Sphere(new Vector3(0.3f, 0.3f, 0.3f), brass, new Vector3(0f, 0.8f, 0f)));
            foreach (int who in new[] { 0, 2 })
                Carry(who, new Vector3(0f, 1.35f, 0.55f), Box(new Vector3(0.14f, 0.14f, 1f), brass, Vector3.zero), Cyl(new Vector3(0.5f, 0.06f, 0.5f), brass, new Vector3(0f, 0f, 0.5f), 90f));
            Carry(4, new Vector3(0f, 1f, 0.55f), Cyl(new Vector3(1.3f, 0.3f, 1.3f), white, Vector3.zero, 90f), Cyl(new Vector3(1.34f, 0.08f, 1.34f), band, Vector3.zero, 90f));
            foreach (float x in new[] { -0.45f, 0.45f })
                Carry(3, new Vector3(x, 1.1f, 0.45f), Cyl(new Vector3(0.8f, 0.03f, 0.8f), brass, Vector3.zero, 90f));
            Carry(5, new Vector3(0f, 1.3f, 0.5f), Box(new Vector3(0.14f, 0.14f, 0.9f), brass, Vector3.zero));
            _tuba = Carry(7, new Vector3(0f, 1.75f, -0.1f), Sphere(new Vector3(0.9f, 1.1f, 0.9f), brass, Vector3.zero), Cyl(new Vector3(1.5f, 0.1f, 1.5f), brass, new Vector3(0f, 0.75f, 0.2f), 20f),
                Cyl(new Vector3(0.9f, 0.35f, 0.9f), brass, new Vector3(0f, 0.5f, 0.12f), 20f));
            Exists = true;
            FormUp();
        }

        static Transform Make(PrimitiveType type, Vector3 size, Material mat, Vector3 local, float tilt)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Transform Box(Vector3 size, Material mat, Vector3 local) => Make(PrimitiveType.Cube, size, mat, local, 0f);
        static Transform Sphere(Vector3 size, Material mat, Vector3 local) => Make(PrimitiveType.Sphere, size, mat, local, 0f);
        static Transform Cyl(Vector3 size, Material mat, Vector3 local, float tilt) => Make(PrimitiveType.Cylinder, size, mat, local, tilt);

        Instrument Carry(int who, Vector3 held, params Transform[] parts)
        {
            var root = new GameObject("Instrument").transform;
            foreach (var p in parts)
                p.SetParent(root, false);
            var it = new Instrument { T = root, Carrier = who, Held = held };
            _instruments.Add(it);
            return it;
        }

        void FormUp()
        {
            _scattered = -1f;
            _tubaTime = -1f;
            _tubaOn = null;
            _tubaLanded = false;
            foreach (var it in _instruments)
            {
                it.Loose = false;
                it.T.SetParent(_players[it.Carrier].transform, false);
                it.T.localPosition = it.Held;
                it.T.localRotation = Quaternion.identity;
            }
            foreach (var p in _players)
                p.Panicking = false;
        }

        void Break(Vector3 from, Vector3 velocity, IReadOnlyList<PoliceCar> police)
        {
            _scattered = 0f;
            Scatters++;
            for (int i = 0; i < _players.Count; i++)
            {
                // Each runs straight away from the car - but not out of the park.
                var away = _pos[i] - from;
                away.y = 0f;
                away = away.sqrMagnitude > 0.01f ? away.normalized : SlotOf(i, _dir).normalized;
                away = (away + new Vector3(Mathf.Sin(i * 2.4f), 0f, Mathf.Cos(i * 1.7f)) * 0.35f).normalized;
                var goal = _pos[i] + away * (RunFor * RunSpeed);
                goal.x = Mathf.Clamp(goal.x, _park.x - 22f, _park.x + 22f);
                goal.z = Mathf.Clamp(goal.z, _park.z - 22f, _park.z + 22f);
                _run[i] = goal;
                _players[i].Panicking = true;
            }
            foreach (var it in _instruments)
            {
                it.Loose = true;
                var p = it.T.position;
                it.T.SetParent(transform, true);
                it.T.position = p;
                it.Velocity = new Vector3(velocity.x, 0f, velocity.z) * 0.3f + new Vector3(Random.Range(-4f, 4f), Random.Range(7f, 10f), Random.Range(-4f, 4f));
                it.Spin = Random.insideUnitSphere * 400f;
            }
            // The tuba has somewhere to be: the nearest police car, if there is one near enough.
            float best = TubaRange * TubaRange;
            if (police != null)
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked)
                        continue;
                    float d = (cop.transform.position - from).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        _tubaOn = cop;
                    }
                }
            _tubaTime = 0f;
            _tubaFrom = _tuba.T.position;
            Sound.Play(Sfx.AirHorn, _at, 0.7f, 0.55f);       // a last flat note
            Sound.Play(Sfx.Ricochet, _at, 0.7f, 0.8f);
            Scatter?.Invoke();
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? new Vector2(where.Value.x - _at.x, where.Value.z - _at.z).magnitude : float.MaxValue;
            if (_scattered < 0f)
            {
                // Marching: up the path and back, a tune now and then.
                float before = Along(_clock);
                _clock += dt;
                float along = Along(_clock);
                var facing = along >= before ? _dir : -_dir;
                var centre = _at + _dir * along;
                if (away < 150f)
                {
                    var look = Quaternion.LookRotation(facing);
                    for (int i = 0; i < _players.Count; i++)
                    {
                        _pos[i] = centre + SlotOf(i, facing);
                        _players[i].transform.SetPositionAndRotation(_pos[i], look);
                        _players[i].Animate(MarchSpeed, dt);
                    }
                    if (away < 70f && (_tune -= dt) <= 0f)
                    {
                        _tune = 7f;
                        Sound.Play(Sfx.Jingle, centre, 0.45f, 0.8f);
                    }
                }
                if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 1.5f && car.Speed >= ScatterSpeed
                    && new Vector2(car.transform.position.x - centre.x, car.transform.position.z - centre.z).sqrMagnitude < ScatterWithin * ScatterWithin)
                    Break(car.transform.position, car.Velocity, police);
                return;
            }
            _scattered += dt;
            // Running for it, arms in the air; then standing about, cross.
            for (int i = 0; i < _players.Count; i++)
            {
                var to = _run[i] - _pos[i];
                to.y = 0f;
                bool running = _scattered < RunFor && to.sqrMagnitude > 0.05f;
                if (running)
                {
                    _pos[i] = Vector3.MoveTowards(_pos[i], _run[i], RunSpeed * dt);
                    _players[i].transform.SetPositionAndRotation(_pos[i], Quaternion.LookRotation(to));
                }
                _players[i].Panicking = running;
                _players[i].Talking = !running;
                if (away < 150f)
                    _players[i].Animate(running ? RunSpeed : 0f, dt);
            }
            foreach (var it in _instruments)
            {
                if (!it.Loose || it == _tuba && (_tubaOn != null || _tubaLanded))
                    continue;
                var p = it.T.position;
                if (p.y <= 0.3f && it.Velocity.y <= 0f)
                    continue;                                   // lying where it fell
                it.Velocity += Vector3.down * (20f * dt);
                p += it.Velocity * dt;
                it.T.Rotate(it.Spin * dt, Space.Self);
                if (p.y < 0.3f)
                    p.y = 0.3f;
                it.T.position = p;
            }
            // The tuba: a long arc onto the police car, wherever that has got to; it sits there a while, then slides off.
            if (_tubaLanded && (_tubaOn == null || _tubaOn.IsWrecked))
            {
                // (The police car it was sitting on has been wrecked or taken away: it drops where it is, instead of
                // hanging in the air.)
                _tubaOn = null;
                _tubaLanded = false;
                _tuba.Velocity = Vector3.up * 2f;
            }
            if (_tubaOn != null && _tubaTime >= 0f)
            {
                if (_tubaOn.IsWrecked)
                {
                    _tubaOn = null;                 // (wrecked while the tuba was on its way: it just falls)
                    _tuba.Velocity = Vector3.zero;
                }
                else
                {
                    _tubaTime += dt;
                    var top = _tubaOn.transform.position + Vector3.up * (_tubaOn.Size.max.y + 0.5f);
                    if (!_tubaLanded)
                    {
                        float u = Mathf.Clamp01(_tubaTime / TubaFlight);
                        _tuba.T.position = Vector3.Lerp(_tubaFrom, top, u) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 9f);
                        _tuba.T.Rotate(260f * dt, 90f * dt, 0f, Space.Self);
                        if (u >= 1f)
                        {
                            _tubaLanded = true;
                            _tubaTime = 0f;
                            _tubaOn.Knock(_tubaOn.transform.right * (Random.value < 0.5f ? -4f : 4f), 0.6f);
                            _tubaOn.Disable(2.5f);
                            Sound.Play(Sfx.AirHorn, top, 0.9f, 0.4f);
                            Sound.Play(Sfx.ImpactHeavy, top, 0.6f, 1.2f);
                            Effects.Sparkle(top, Palette.Hex("E8B830"), 12, 3f, Vector3.up * 3f);
                            TubaLanded?.Invoke(_tubaOn);
                        }
                    }
                    else
                    {
                        _tuba.T.SetPositionAndRotation(top, _tubaOn.transform.rotation * Quaternion.Euler(-70f, 0f, 0f));
                        if (_tubaTime > TubaSits)
                        {
                            _tuba.Velocity = _tubaOn.transform.right * 3f + Vector3.up * 2f;
                            _tubaOn = null;
                            _tubaLanded = false;
                        }
                    }
                }
            }
            if (_scattered > FormsUpAfter && away > 90f)
                FormUp();
        }
    }
}

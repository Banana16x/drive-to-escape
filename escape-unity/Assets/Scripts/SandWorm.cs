using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The sand worm: an empty block of desert with a patch of rippled sand in the middle of it. Drive over the
    /// patch and something wakes under it - a rumble, and then a great mound of sand, a string of humps behind it, comes after the
    /// car across the dune - fast. Be off the sand and on to the road before it gets there and the car has
    /// outrun it, which pays; let it catch up and the car is tossed into the air (shaken, not hurt). A police
    /// car the worm passes under goes the same way. Then it sinks back and sleeps a while. Nothing here is
    /// solid. Which block comes from the map seed.
    /// </summary>
    public class SandWorm : MonoBehaviour
    {
        public const int OutrunBonus = 60, PoliceBonus = 40, Humps = 6;
        public const float HalfLot = 22f, WakeRadius = 6f, Rumble = 1.5f, Speed = 18f, CatchRadius = 2.6f, TossHeight = 5f, TossTime = 1.4f, TossSpeed = 9f, Sleeps = 20f, PaysEvery = 40f,
            StunFor = 2.5f, KeepClear = 36f, Clear = 21f, HumpGap = 2.3f;

        enum State { Asleep, Rumbling, Chasing, Sinking }

        Vector3 _centre, _head, _dir = Vector3.forward;
        readonly Transform[] _humps = new Transform[Humps];
        readonly List<Vector3> _trail = new();
        Transform _patch;
        State _state;
        float _t, _sleepUntil = -99f, _ready, _dust;
        readonly HashSet<PoliceCar> _taken = new();

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        public bool Awake_ => _state == State.Chasing;
        public Vector3 Head => _head;
        public int Chases { get; private set; }

        /// <summary>It has woken and is after the car.</summary>
        public event System.Action Woke;
        /// <summary>The car is off the sand ahead of it (true: this one pays).</summary>
        public event System.Action<bool> Outran;
        /// <summary>It has caught the car.</summary>
        public event System.Action Caught;
        /// <summary>It has come up under a police car.</summary>
        public event System.Action<PoliceCar> TookPolice;

        /// <summary>Is a point on the worm's sand (the lot, not the roads round it)?</summary>
        public static bool OnSand(Vector3 centre, Vector3 p) => Mathf.Abs(p.x - centre.x) < HalfLot && Mathf.Abs(p.z - centre.z) < HalfLot;

        /// <summary>Does a car this far from the middle of the patch wake it?</summary>
        public static bool Wakes(float distance) => distance < WakeRadius;

        /// <summary>
        /// Does a car that drives straight across the middle of the patch at this steady speed reach the edge of the
        /// sand before the worm catches it? (The worm comes up in the middle of the patch as the car leaves the far
        /// side of it - or after Rumble seconds, if the car is still on the patch then.)
        /// </summary>
        public static bool Outruns(float speed)
        {
            if (speed <= 0.01f)
                return false;
            // The car: along a line through the middle, from WakeRadius short of it. The worm: from the middle, after the rumble.
            float car = -WakeRadius, worm = 0f;
            bool up = false;
            for (float t = 0f; t < 30f; t += 0.01f)
            {
                car += speed * 0.01f;
                up |= car >= WakeRadius || t >= Rumble;
                if (up)
                    worm = Mathf.MoveTowards(worm, car, Speed * 0.01f);
                if (car >= HalfLot)
                    return true;
                if (up && Mathf.Abs(car - worm) < CatchRadius)
                    return false;
            }
            return false;
        }

        /// <summary>
        /// Which block: a block of desert with nothing solid on it, not the airport, away from the railway and from
        /// everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 centre)
        {
            var rng = new System.Random(seed ^ 0x5A2D3);
            centre = default;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Desert && !world.IsAirport(c))
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            foreach (var c in blocks)
            {
                if (World.IsBlocked(c, Clear) || world.NearRail(c, 30f) || world.IsWater(c, HalfLot) || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                bool desert = true;
                foreach (var corner in new[] { new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) })
                    desert &= world.DistrictAt(c + corner * (HalfLot - 2f)) == District.Desert && world.TileAt(World.TileOf(c + corner * (HalfLot - 2f))) == Tile.Lot;
                if (!desert)
                    continue;
                centre = c;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _centre))
                return;
            world.ClearScenery(_centre, HalfLot * 1.4f);
            var ripple = Materials.For(Palette.Hex("C9A45A"));
            var sand = Materials.For(Palette.Hex("A9752F"));       // (darker than the desert, to be seen against it)
            var dark = Materials.For(Palette.Hex("A8843F"));
            // The patch: rings of rippled sand where it lies.
            _patch = new GameObject("WormSign").transform;
            _patch.SetParent(transform, false);
            _patch.position = _centre + Vector3.up * World.LotGround;
            for (int r = 0; r < 4; r++)
                Part(_patch, new Vector3(0f, 0.03f + r * 0.012f, 0f), new Vector3(WakeRadius * 2f - r * 2.8f, 0.02f, WakeRadius * 2f - r * 2.8f), r % 2 == 0 ? ripple : dark, PrimitiveType.Cylinder);
            // The worm: a big mound and a string of humps behind it, each smaller than the last.
            for (int i = 0; i < Humps; i++)
            {
                float size = Mathf.Lerp(4.2f, 1.6f, i / (float)(Humps - 1));
                var h = new GameObject(i == 0 ? "WormHead" : "WormHump").transform;
                h.SetParent(transform, false);
                Part(h, Vector3.zero, new Vector3(size, size * 0.62f, size * 1.15f), i % 2 == 0 ? sand : ripple, PrimitiveType.Sphere);
                if (i == 0)
                    for (int k = 0; k < 5; k++)
                        Part(h, Quaternion.Euler(0f, (k - 2) * 26f, 0f) * new Vector3(0f, 0.75f, 1.9f), new Vector3(0.3f, 0.9f, 0.3f), Materials.For(Palette.Hex("F4EBD0")), PrimitiveType.Cube);      // a row of teeth
                h.gameObject.SetActive(false);
                _humps[i] = h;
            }
            _head = _centre;
            Exists = true;
        }

        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat, PrimitiveType type)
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

        /// <summary>Puts the humps along the way the head has come, this far (0-1) out of the sand.</summary>
        void Show(float up)
        {
            for (int i = 0; i < Humps; i++)
            {
                // Each hump is where the head was that much further back along its trail.
                float back = i * HumpGap, walked = 0f;
                var p = _head;
                var facing = _dir;
                for (int k = _trail.Count - 1; k > 0 && walked < back; k--)
                {
                    var a = _trail[k];
                    var b = _trail[k - 1];
                    float step = Vector3.Distance(a, b);
                    if (walked + step >= back)
                    {
                        p = Vector3.Lerp(a, b, (back - walked) / Mathf.Max(step, 0.001f));
                        facing = (a - b).sqrMagnitude > 0.0001f ? (a - b).normalized : facing;
                        walked = back;
                        break;
                    }
                    walked += step;
                    p = b;
                }
                float bob = Mathf.Sin(Time.time * 9f - i * 0.9f) * 0.25f;
                _humps[i].gameObject.SetActive(up > 0.02f);
                _humps[i].SetPositionAndRotation(p + Vector3.up * (World.LotGround - 1.4f + (1.5f + bob) * up), Quaternion.LookRotation(facing));
            }
        }

        /// <summary>The run is over: no worm left standing out of the sand.</summary>
        public void Hide()
        {
            if (!Exists)
                return;
            _state = State.Asleep;
            _patch.localScale = Vector3.one;
            foreach (var h in _humps)
                h.gameObject.SetActive(false);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull;
            switch (_state)
            {
                case State.Asleep:
                    if (!driving || car.Hopping || Time.time < _sleepUntil || !Wakes(Flat(car.transform.position - _centre).magnitude))
                        break;
                    // Something stirs: a rumble under the patch - and then (below) up it comes.
                    _state = State.Rumbling;
                    _t = 0f;
                    Sound.Play(Sfx.Thunder, _centre, 0.7f, 0.6f);
                    Effects.Shake(0.4f);
                    Woke?.Invoke();
                    break;
                case State.Rumbling:
                    _t += dt;
                    _patch.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 40f) * 0.04f);
                    if (Random.value < dt * 30f)
                        Effects.Dust(_centre + new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f)), Vector3.up * 3f);
                    // (It comes up as the car leaves the patch - or under it, if it is still sitting there.)
                    if (_t < Rumble && driving && Wakes(Flat(car.transform.position - _centre).magnitude))
                        break;
                    _patch.localScale = Vector3.one;
                    if (!driving)
                    {
                        _state = State.Asleep;
                        _sleepUntil = Time.time + Sleeps;
                        break;
                    }
                    // Up it comes, out of its patch, and after the car.
                    _state = State.Chasing;
                    _head = _centre;
                    _dir = Flat(car.transform.position - _centre).sqrMagnitude > 0.01f ? Flat(car.transform.position - _centre).normalized : Vector3.forward;
                    _trail.Clear();
                    _trail.Add(_head - _dir * (Humps * HumpGap));
                    _trail.Add(_head);
                    _taken.Clear();
                    _t = 0f;
                    Chases++;
                    break;
                case State.Chasing:
                {
                    _t += dt;
                    if (!driving)
                    {
                        _state = State.Sinking;     // (nobody in a car to chase: it gives up)
                        _t = 0f;
                        break;
                    }
                    // Straight for the car, wherever it goes - but the worm cannot leave its sand.
                    var to = Flat(car.transform.position - _head);
                    if (to.sqrMagnitude > 0.01f)
                        _dir = Vector3.Slerp(_dir, to.normalized, dt * 6f).normalized;
                    var next = _head + _dir * (Speed * dt);
                    next.x = Mathf.Clamp(next.x, _centre.x - HalfLot + 1.5f, _centre.x + HalfLot - 1.5f);
                    next.z = Mathf.Clamp(next.z, _centre.z - HalfLot + 1.5f, _centre.z + HalfLot - 1.5f);
                    _head = next;
                    if (Vector3.Distance(_trail[_trail.Count - 1], _head) > 0.6f)
                    {
                        _trail.Add(_head);
                        if (_trail.Count > 60)
                            _trail.RemoveAt(0);
                    }
                    Show(Mathf.Clamp01(_t / 0.35f));
                    if ((_dust -= dt) <= 0f)
                    {
                        _dust = 0.06f;
                        Effects.Dust(_head - _dir * 1.5f, Vector3.up * 2.5f - _dir * 2f);
                    }
                    // Police cars it passes under: up they go.
                    if (police != null)
                        foreach (var cop in police)
                        {
                            if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || _taken.Contains(cop) || Flat(cop.transform.position - _head).sqrMagnitude > CatchRadius * CatchRadius)
                                continue;
                            _taken.Add(cop);
                            var off = Flat(cop.transform.position - _centre);
                            cop.Knock((off.sqrMagnitude > 0.05f ? off.normalized : _dir) * 10f, 0.5f);
                            cop.Disable(StunFor);
                            Sound.Play(Sfx.ImpactHeavy, _head, 0.8f, 0.8f);
                            TookPolice?.Invoke(cop);
                        }
                    // Off the sand ahead of it: outrun.
                    if (!OnSand(_centre, car.transform.position))
                    {
                        bool pays = Time.time >= _ready;
                        if (pays)
                            _ready = Time.time + PaysEvery;
                        _state = State.Sinking;
                        _t = 0f;
                        Outran?.Invoke(pays);
                        break;
                    }
                    // Caught: up into the air goes the car, out towards the road.
                    if (!car.Hopping && to.sqrMagnitude < CatchRadius * CatchRadius)
                    {
                        var out_ = Flat(car.transform.position - _centre);
                        out_ = out_.sqrMagnitude > 0.05f ? out_.normalized : _dir;
                        car.Cushion(1f);
                        car.Hop(TossHeight, TossTime);
                        if (car.Hopping)
                            car.Rb.linearVelocity = out_ * TossSpeed;
                        Sound.Play(Sfx.ImpactHeavy, _head, 1f, 0.6f);
                        Effects.Shake(0.7f);
                        _state = State.Sinking;
                        _t = 0f;
                        Caught?.Invoke();
                    }
                    break;
                }
                case State.Sinking:
                    // Back down into the sand where it is; then it sleeps.
                    _t += dt;
                    Show(Mathf.Clamp01(1f - _t / 0.8f));
                    if (_t < 0.8f)
                        break;
                    Hide();
                    _sleepUntil = Time.time + Sleeps;
                    break;
            }
        }
    }
}

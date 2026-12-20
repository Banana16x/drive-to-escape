using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The bull: a big brown bull in a fenced paddock on a farm. Drive into the paddock and it lowers its head,
    /// paws the ground and charges - straight at where the car was, flat out, right across the paddock. Be
    /// somewhere else when it arrives and that is a dodge, worth points; be in the way and the car is tossed
    /// aside (shaken, not hurt). A police car in the paddock is charged just the same, and one that is in
    /// the bull's way when it comes for the player is sent flying. After a few charges the bull has had
    /// enough and lies down for a while. Nothing here is solid (the fence is rails with a gap for a gate).
    /// Which farm comes from the map seed.
    /// </summary>
    public class BullPaddock : MonoBehaviour
    {
        public const int DodgeBonus = 20, PoliceBonus = 50, MaxCharges = 5;
        public const float Half = 10f, InQuarter = 12f, WindUp = 0.8f, ChargeSpeed = 17f, HitRadius = 2.1f, DodgeNear = 6.5f, Cooling = 1.1f, TiredFor = 40f, TossSpeed = 12f,
            StunFor = 2.5f, KeepClear = 24f, StandsClear = 4.5f, GrazingClear = Half + 10f, CalmsAfter = 30f, MinCharge = 5f;

        enum State { Idle, WindUp, Charging, Cooling, Tired }

        Vector3 _centre, _pos, _dir = Vector3.forward, _to;
        Transform _bull, _head;
        State _state;
        float _t, _closest, _alone, _len;
        int _charges;
        bool _atPlayer, _hitPlayer, _playerWasIn;
        readonly HashSet<PoliceCar> _gored = new();

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        public Vector3 BullAt => _pos;
        public bool Charging => _state == State.Charging;
        public bool Tired => _state == State.Tired;
        /// <summary>Charges made since it last rested.</summary>
        public int Charges => _charges;
        public int Dodges { get; private set; }

        /// <summary>The player has dodged a charge (how many charges into this bout).</summary>
        public event System.Action<int> Dodged;
        /// <summary>The player's car has been tossed.</summary>
        public event System.Action Tossed;
        /// <summary>A police car has been sent flying.</summary>
        public event System.Action<PoliceCar> Gored;

        /// <summary>Is a point inside the paddock?</summary>
        public static bool Inside(Vector3 centre, Vector3 p) => Mathf.Abs(p.x - centre.x) < Half && Mathf.Abs(p.z - centre.z) < Half;

        /// <summary>
        /// Where a charge from here along dir ends: at the fence on the far side (a little short of it), wherever the
        /// thing it was aimed at has got to.
        /// </summary>
        public static Vector3 ChargeEnd(Vector3 centre, Vector3 from, Vector3 dir)
        {
            float reach = float.MaxValue;
            float inset = Half - 1.5f;
            if (Mathf.Abs(dir.x) > 1e-4f)
                reach = Mathf.Min(reach, ((dir.x > 0f ? centre.x + inset : centre.x - inset) - from.x) / dir.x);
            if (Mathf.Abs(dir.z) > 1e-4f)
                reach = Mathf.Min(reach, ((dir.z > 0f ? centre.z + inset : centre.z - inset) - from.z) / dir.z);
            return from + dir * Mathf.Max(0f, reach == float.MaxValue ? 0f : reach);
        }

        /// <summary>Was a charge that came this close at its closest, without touching, a dodge?</summary>
        public static bool IsDodge(float closest, bool hit) => !hit && closest < DodgeNear;

        /// <summary>
        /// Which farm, and which quarter of it: one with nothing solid in or just beside it (the barn has one of the
        /// four, a windmill may stand at a corner), away from the railway, the start, the cattle's grazing and
        /// everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> grazing, out Vector3 centre)
        {
            var rng = new System.Random(seed ^ 0xB0111);
            centre = default;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var cows = new List<Vector3>();
            if (grazing != null)
                cows.AddRange(grazing);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Farm)
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            foreach (var c in blocks)
            {
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int q = (first + k) % 4;
                    var p = c + new Vector3(q % 2 == 0 ? -InQuarter : InQuarter, 0f, q / 2 == 0 ? -InQuarter : InQuarter);
                    if (world.DistrictAt(p) != District.Farm || world.TileAt(World.TileOf(p)) != Tile.Lot || World.IsBlocked(p, Half + StandsClear) || world.IsWater(p, Half)
                        || world.NearRail(p, Half + 6f) || Vector3.Distance(p, start) < 80f
                        || keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < KeepClear)
                        || cows.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < GrazingClear))
                        continue;
                    centre = p;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> grazing)
        {
            if (!Place(world, seed, start, avoid, grazing, out _centre))
                return;
            world.ClearScenery(_centre, Half * 1.45f);
            var wood = Materials.For(Palette.Hex("8A5A2E"));
            var hide = Materials.For(Palette.Hex("5A3420"));
            var dark = Materials.For(Palette.Hex("2B1A12"));
            var horn = Materials.For(Palette.Hex("F4EBD0"));
            var ring = Materials.For(Palette.Hex("F2C230"));
            // The fence: posts and two rails round the square, with a gap for the gate in the middle of each side.
            var fence = new GameObject("PaddockFence").transform;
            fence.SetParent(transform, false);
            fence.position = _centre + Vector3.up * World.LotGround;
            for (int s = 0; s < 4; s++)
            {
                var q = Quaternion.Euler(0f, s * 90f, 0f);
                foreach (float half in new[] { -1f, 1f })
                {
                    // (Each side in two lengths, either side of its gate.)
                    float mid = half * (Half + 3f) * 0.5f, len = Half - 3f;
                    foreach (float y in new[] { 0.6f, 1.2f })
                        Part(fence, PrimitiveType.Cube, q * new Vector3(mid, y, Half), new Vector3(len, 0.14f, 0.12f), wood, q);
                    for (float x = 3f; x <= Half; x += 2.33f)
                        Part(fence, PrimitiveType.Cube, q * new Vector3(half * x, 0.75f, Half), new Vector3(0.24f, 1.5f, 0.24f), wood, q);
                }
            }
            // The bull (drawn big): a deep body, a hump, a low head with horns and a ring in its nose, four legs, a tail.
            _bull = new GameObject("Bull").transform;
            _bull.SetParent(transform, false);
            Part(_bull, PrimitiveType.Cube, new Vector3(0f, 1.35f, 0f), new Vector3(1.5f, 1.5f, 3f), hide, Quaternion.identity);
            Part(_bull, PrimitiveType.Cube, new Vector3(0f, 2.15f, 0.8f), new Vector3(1.3f, 0.6f, 1.2f), dark, Quaternion.identity);
            foreach (float x in new[] { -0.5f, 0.5f })
                foreach (float z in new[] { -1.1f, 1.1f })
                    Part(_bull, PrimitiveType.Cube, new Vector3(x, 0.35f, z), new Vector3(0.36f, 0.7f, 0.36f), dark, Quaternion.identity);
            Part(_bull, PrimitiveType.Cube, new Vector3(0f, 1.5f, -1.65f), new Vector3(0.12f, 1f, 0.12f), dark, Quaternion.Euler(-25f, 0f, 0f));
            _head = new GameObject("Head").transform;
            _head.SetParent(_bull, false);
            _head.localPosition = new Vector3(0f, 1.55f, 1.5f);
            Part(_head, PrimitiveType.Cube, new Vector3(0f, 0f, 0.5f), new Vector3(1f, 0.9f, 1.1f), hide, Quaternion.identity);
            Part(_head, PrimitiveType.Cube, new Vector3(0f, -0.2f, 1.1f), new Vector3(0.7f, 0.5f, 0.4f), dark, Quaternion.identity);
            Part(_head, PrimitiveType.Sphere, new Vector3(0f, -0.45f, 1.3f), new Vector3(0.3f, 0.3f, 0.1f), ring, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(_head, PrimitiveType.Cube, new Vector3(x * 0.75f, 0.35f, 0.45f), new Vector3(0.7f, 0.18f, 0.18f), horn, Quaternion.Euler(0f, 0f, x * 18f));
                Part(_head, PrimitiveType.Cube, new Vector3(x * 1.1f, 0.65f, 0.45f), new Vector3(0.18f, 0.5f, 0.18f), horn, Quaternion.identity);
            }
            _bull.localScale = Vector3.one * 1.35f;       // (drawn big, to be seen from above)
            _pos = _centre;
            Exists = true;
            Show(0f);
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Puts the bull where it is, facing the way it faces, its head this far down (degrees).</summary>
        void Show(float headDown)
        {
            float lying = _state == State.Tired ? -0.75f : 0f;
            float gallop = _state == State.Charging ? Mathf.Abs(Mathf.Sin(Time.time * 16f)) * 0.25f : 0f;
            _bull.SetPositionAndRotation(_pos + Vector3.up * (World.LotGround + lying + gallop), Quaternion.LookRotation(_dir));
            _head.localRotation = Quaternion.Euler(headDown, 0f, 0f);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - _centre).magnitude : float.MaxValue;
            if (away > 150f && _state == State.Idle)
            {
                // (Left to itself it calms down all the same.)
                _alone += dt;
                if (_alone > CalmsAfter)
                    _charges = 0;
                return;
            }
            bool playerIn = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 2f && Inside(_centre, car.transform.position);
            // Who is in its paddock? The nearest of them is who it goes for.
            Vector3? target = null;
            bool player = false;
            float best = float.MaxValue;
            if (playerIn)
            {
                best = Flat(car.transform.position - _pos).sqrMagnitude;
                target = car.transform.position;
                player = true;
            }
            if (police != null)
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Disabled || !Inside(_centre, cop.transform.position))
                        continue;
                    float d = Flat(cop.transform.position - _pos).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        target = cop.transform.position;
                        player = false;
                    }
                }
            _t += dt;
            switch (_state)
            {
                case State.Idle:
                    // Nobody about for a while: it forgets how many charges it has made.
                    _alone = target.HasValue ? 0f : _alone + dt;
                    if (_alone > CalmsAfter)
                        _charges = 0;
                    Show(Mathf.Sin(Time.time * 0.8f) * 6f);
                    if (!target.HasValue)
                        break;
                    _state = State.WindUp;
                    _t = 0f;
                    Sound.Play(Sfx.BoatHorn, _pos, 0.5f, 1.5f);       // a bellow
                    break;
                case State.WindUp:
                    // Head down, pawing the ground, turning to face whoever it is.
                    if (target.HasValue && Flat(target.Value - _pos).sqrMagnitude > 1f)
                        _dir = Vector3.Slerp(_dir, Flat(target.Value - _pos).normalized, dt * 10f).normalized;
                    Show(28f + Mathf.Sin(Time.time * 18f) * 5f);
                    if (Random.value < dt * 10f)
                        Effects.Dust(_pos - _dir * 1.2f, -_dir * 2f);
                    if (_t < WindUp)
                        break;
                    if (!target.HasValue)
                    {
                        _state = State.Idle;
                        break;
                    }
                    // Off: straight at where it is now, and on to the fence beyond.
                    _dir = Flat(target.Value - _pos).sqrMagnitude > 0.25f ? Flat(target.Value - _pos).normalized : _dir;
                    _to = ChargeEnd(_centre, _pos, _dir);
                    _len = Flat(_to - _pos).magnitude;
                    bool atIt = true;
                    if (_len < MinCharge)
                    {
                        atIt = false;       // (a turn-about, not a charge at anybody: no dodge to be had from it, and it does not tire the bull)
                        // (Whoever it is is right up against the fence beside it: no room to charge - it turns about instead.)
                        _dir = Flat(_centre - _pos).sqrMagnitude > 1f ? Flat(_centre - _pos).normalized : -_dir;
                        _to = ChargeEnd(_centre, _pos, _dir);
                        _len = Flat(_to - _pos).magnitude;
                    }
                    _state = State.Charging;
                    _atPlayer = player && atIt;
                    _hitPlayer = false;
                    _playerWasIn = playerIn;
                    _closest = float.MaxValue;
                    _gored.Clear();
                    if (atIt)
                        _charges++;
                    break;
                case State.Charging:
                {
                    _pos = Vector3.MoveTowards(_pos, _to, ChargeSpeed * dt);
                    Show(24f);
                    if (Random.value < dt * 25f)
                        Effects.Dust(_pos - _dir, -_dir * 3f);
                    _playerWasIn |= playerIn;
                    // The player's car: in the way, or not.
                    if (car != null && !car.Flying && !car.Hidden && car.Altitude < 2f)
                    {
                        float d = Flat(car.transform.position - _pos).magnitude;
                        _closest = Mathf.Min(_closest, d);
                        if (!_hitPlayer && d < HitRadius)
                        {
                            _hitPlayer = true;
                            car.Cushion(0.8f);
                            car.Hop(1.6f, 0.7f);
                            car.Rb.linearVelocity = (_dir + Vector3.Cross(Vector3.up, _dir) * (Vector3.Dot(car.transform.position - _pos, Vector3.Cross(Vector3.up, _dir)) >= 0f ? 0.5f : -0.5f)).normalized * TossSpeed;
                            Sound.Play(Sfx.ImpactHeavy, _pos, 0.9f, 1f);
                            Effects.Shake(0.6f);
                            Tossed?.Invoke();
                        }
                    }
                    // Police cars in the way: sent flying, whoever the charge was meant for.
                    if (police != null)
                        foreach (var cop in police)
                        {
                            if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Disabled || _gored.Contains(cop) || Flat(cop.transform.position - _pos).magnitude > HitRadius)
                                continue;
                            _gored.Add(cop);
                            cop.Knock(_dir * TossSpeed, 0.5f);
                            cop.Disable(StunFor);
                            Sound.Play(Sfx.ImpactHeavy, _pos, 0.9f, 0.9f);
                            Gored?.Invoke(cop);
                        }
                    if ((_pos - _to).sqrMagnitude > 0.01f)
                        break;
                    // At the fence. A charge at the player that came close and missed is a dodge.
                    if (_atPlayer && _playerWasIn && _len >= MinCharge && IsDodge(_closest, _hitPlayer))
                    {
                        Dodges++;
                        Dodged?.Invoke(_charges);
                    }
                    _state = _charges >= MaxCharges ? State.Tired : State.Cooling;
                    _t = 0f;
                    if (_state == State.Tired)
                        Sound.Play(Sfx.BoatHorn, _pos, 0.4f, 1.1f);
                    break;
                }
                case State.Cooling:
                    Show(8f);
                    if (_t >= Cooling)
                    {
                        _state = State.Idle;
                        _alone = 0f;
                    }
                    break;
                case State.Tired:
                    // Lying down, having had enough.
                    Show(20f);
                    if (_t < TiredFor)
                        break;
                    _charges = 0;
                    _state = State.Idle;
                    _alone = 0f;
                    break;
            }
        }
    }
}

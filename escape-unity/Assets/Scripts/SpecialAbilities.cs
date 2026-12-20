using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>Short-lived glowing lines: lightning bolts, cables and ray beams.</summary>
    static class Beams
    {
        static readonly Dictionary<Color, Material> Mats = new();

        public static LineRenderer Make(Color color, float width, int points, Transform parent = null)
        {
            var go = new GameObject("Beam");
            if (parent != null)
                go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = points;
            line.startWidth = line.endWidth = width;
            line.useWorldSpace = true;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!Mats.TryGetValue(color, out var m) || m == null)
                Mats[color] = m = Materials.Glow(color);
            line.sharedMaterial = m;
            return line;
        }

        /// <summary>A jagged bolt from a to b that vanishes after a moment.</summary>
        public static void Bolt(Vector3 a, Vector3 b, Color color, float life = 0.25f)
        {
            const int n = 8;
            var line = Make(color, 0.35f, n);
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f);
                var p = Vector3.Lerp(a, b, t);
                if (i > 0 && i < n - 1)
                    p += Random.insideUnitSphere * 0.9f;
                line.SetPosition(i, p);
            }
            Object.Destroy(line.gameObject, life);
        }
    }

    // --- Donut Wagon ---

    /// <summary>Donut Wagon: lobs a giant donut behind the van. Police stop to eat it (and lose you).</summary>
    public class DonutDecoyAbility : VehicleAbility
    {
        public override string Name => "DONUT DECOY";
        public override float Cooldown => 16f;
        Vector3 _spot;

        protected override bool CanStart()
        {
            if (Car.Flying || Car.Hopping)
                return false;
            _spot = Rear;
            foreach (float d in new[] { 8f, 6f, 4f })
            {
                var p = Car.transform.position - Car.transform.forward * d;
                if (p.x < 2f || p.z < 2f || p.x > World.MapSize - 2f || p.z > World.MapSize - 2f)
                    continue;
                if (!Car.World.IsWater(p) && !World.IsBlocked(p, 1.5f))
                {
                    _spot = p;
                    break;
                }
            }
            return true;
        }

        protected override void Begin()
        {
            Sound.Play(Sfx.Honk, null, 1f);
            Sound.Play(Sfx.Whoosh, null, 0.8f, 0.8f);
            DonutDecoy.Throw(Rear + Vector3.up, _spot);
        }
    }

    /// <summary>The thrown donut: arcs onto the road, then every cop nearby parks to eat it until it's gone.</summary>
    public class DonutDecoy : MonoBehaviour
    {
        const float Flight = 0.6f, Life = 7f, Reach = 6f, Bites = 8f;
        Vector3 _from, _to;
        float _t, _eaten;
        bool _landed;

        public static void Throw(Vector3 from, Vector3 to)
        {
            var go = new GameObject("Donut");
            if (Effects.Instance != null)
                go.transform.SetParent(Effects.Instance.transform, true);
            go.transform.position = from;
            var d = go.AddComponent<DonutDecoy>();
            d._from = from;
            d._to = to;
            Part(go.transform, PrimitiveType.Cylinder, new Vector3(2.5f, 0.25f, 2.5f), Vector3.zero, Materials.Paint(Palette.Hex("D9A066"), PaintFinish.Gloss));
            Part(go.transform, PrimitiveType.Cylinder, new Vector3(2.2f, 0.12f, 2.2f), Vector3.up * 0.25f, Materials.Paint(Palette.Hex("FF6FB5"), PaintFinish.Gloss));
            Part(go.transform, PrimitiveType.Cylinder, new Vector3(0.8f, 0.14f, 0.8f), Vector3.up * 0.28f, Materials.For(Palette.Burnt));    // the hole
            var colors = new[] { Palette.Accent, Palette.NeonCyan, Color.white, Palette.CashGreen };
            for (int i = 0; i < 10; i++)
            {
                float a = i * 36f * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.75f + Vector3.up * 0.38f;
                Part(go.transform, PrimitiveType.Cube, new Vector3(0.18f, 0.08f, 0.08f), p, Materials.For(colors[i % colors.Length]));   // sprinkles
            }
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 scale, Vector3 pos, Material mat)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            p.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            if (!_landed)
            {
                float k = Mathf.Clamp01(_t / Flight);
                transform.position = Vector3.Lerp(_from, _to, k) + Vector3.up * (12f * k * (1f - k));
                transform.rotation = Quaternion.Euler(k * 540f, 0f, 0f);
                if (k >= 1f)
                    Land();
                return;
            }
            transform.Rotate(0f, 40f * dt, 0f);
            // Every ground cop within reach parks to eat; the crowd works through it bite by bite.
            foreach (var cop in PoliceCar.All)
            {
                if (cop.IsWrecked || cop.Flies || cop.IsBoat)
                    continue;
                var d = cop.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > Reach * Reach)
                    continue;
                cop.Disable(0.4f);
                _eaten += dt;
                if (Random.value < dt * 6f)
                    Effects.Sparkle(cop.transform.position + Vector3.up * 1.5f, Palette.Hex("FF6FB5"), 1, 0.5f);
            }
            transform.localScale = Vector3.one * Mathf.Max(0.15f, 1f - _eaten / Bites);
            if (_t > Flight + Life || _eaten >= Bites)
            {
                Effects.Sparkle(transform.position + Vector3.up * 0.5f, Palette.Hex("FF6FB5"), 20, 2f);
                Sound.Play(Sfx.Pop, transform.position, 0.6f, 1.4f);
                Destroy(gameObject);
            }
        }

        void Land()
        {
            _landed = true;
            transform.SetPositionAndRotation(_to + Vector3.up * 0.15f, Quaternion.identity);
            Effects.Shake(0.3f);
            Sound.Play(Sfx.Thud, _to);
            PoliceCar.LoseTrack(_to, 3f);                 // every unit heads for the donut
            Effects.Sparkle(_to + Vector3.up, Palette.Hex("FF6FB5"), 25, 4f);
            Effects.Sparkle(_to + Vector3.up, Color.white, 15, 3f);
            Pedestrian.Scare(_to, 8f);
        }
    }

    // --- Hook & Haul ---

    /// <summary>Hook &amp; Haul: hooks the nearest cop behind and swings it on a cable into the others.</summary>
    public class TowFlailAbility : VehicleAbility
    {
        public override string Name => "WRECKING FLAIL";
        public override float Cooldown => 14f;
        public override float Duration => 3f;
        const float Cable = 9f, HitRadius = 3.5f;

        PoliceCar _victim;
        LineRenderer _cable;
        float _t;
        readonly HashSet<PoliceCar> _hit = new();

        protected override bool CanStart()
        {
            if (Car.Flying || Car.Hopping)
                return false;
            _victim = null;
            float best = 22f;
            foreach (var cop in PoliceCar.All)
            {
                if (cop.IsWrecked || cop.Flies || cop.IsBoat)
                    continue;
                var to = cop.transform.position - Car.transform.position;
                to.y = 0f;
                float d = to.magnitude;
                if (d < best && Vector3.Dot(Car.transform.forward, to.normalized) < 0.2f)
                {
                    best = d;
                    _victim = cop;
                }
            }
            return _victim != null;
        }

        protected override void Begin()
        {
            _t = 0f;
            _hit.Clear();
            _hit.Add(_victim);
            _cable = Beams.Make(Palette.Hex("2A2C33"), 0.15f, 2, transform);
            Sound.Play(Sfx.Door, null, 1f, 0.6f);
            Sound.Play(Sfx.Whoosh);
            Effects.Impact(_victim.transform.position + Vector3.up, Vector3.up, 8f, false);
        }

        protected override void Tick(float dt)
        {
            if (_victim == null || _victim.IsWrecked || Car.Flying || Car.Hopping)
            {
                ForceEnd();
                return;
            }
            _t += dt;
            // Swing the hooked cop left and right behind the truck.
            float angle = Mathf.Sin(_t * 7.5f) * 70f;
            var dir = Quaternion.Euler(0f, angle, 0f) * -Car.transform.forward;
            var hook = Car.transform.position + dir * Cable;
            // Only onto solid ground: never into walls, water or off the map (water wrecks a cop outright).
            if (!World.IsBlocked(hook, 1f) && !Car.World.IsWater(hook) && !Car.World.IsWater(hook, 2f)
                && hook.x > 2f && hook.z > 2f && hook.x < World.MapSize - 2f && hook.z < World.MapSize - 2f)
                _victim.Teleport(hook, Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir)));
            _cable.SetPosition(0, Rear + Vector3.up * 1.4f);
            _cable.SetPosition(1, _victim.transform.position + Vector3.up * 1f);
            // Everything it sweeps through gets knocked flying.
            foreach (var cop in PoliceCar.All)
            {
                if (_hit.Contains(cop) || cop.IsWrecked || cop.Flies)
                    continue;
                var away = cop.transform.position - _victim.transform.position;
                away.y = 0f;
                if (away.magnitude < HitRadius)
                {
                    _hit.Add(cop);
                    cop.Knock(away.normalized * 22f, 6f);
                    Effects.Impact(cop.transform.position + Vector3.up, away.normalized, 14f, true);
                    Sound.Play(Sfx.ImpactHeavy, cop.transform.position);
                }
            }
        }

        protected override void End(bool interrupted)
        {
            if (_cable != null)
                Destroy(_cable.gameObject);
            if (!interrupted && _victim != null && !_victim.IsWrecked)
            {
                // The cable snaps and flings it sideways.
                var side = Vector3.Cross(Vector3.up, _victim.transform.position - Car.transform.position).normalized;
                _victim.Knock(side * 35f, 8f);
                Sound.Play(Sfx.Pop, _victim.transform.position, 1f, 0.6f);
            }
            _victim = null;
        }
    }

    // --- Thunderhead ---

    /// <summary>Thunderhead: four strikes of chain lightning, each jumping from cop to cop.</summary>
    public class ChainLightningAbility : VehicleAbility
    {
        public override string Name => "CHAIN LIGHTNING";
        public override float Cooldown => 14f;
        public override float Duration => 3f;
        const float Range = 22f, Jump = 12f, Damage = 1.5f;
        float _next;

        protected override void Begin() => _next = 0f;

        protected override void Tick(float dt)
        {
            if ((_next -= dt) > 0f)
                return;
            _next = 0.75f;
            Strike();
        }

        void Strike()
        {
            var from = Car.transform.position + Vector3.up * 2.2f;
            var hit = new HashSet<PoliceCar>();
            var last = Nearest(Car.transform.position, Range, hit);
            Effects.Shake(0.4f);
            Sound.Play(Sfx.Thunder, null, 0.8f, 1.4f);
            Sound.Play(Sfx.Zap, null, 1f);
            if (last == null)
            {
                // Nothing in range: the bolt cracks the road ahead, just for show.
                var ground = Car.transform.position + Car.transform.forward * 10f;
                Beams.Bolt(from, ground, Palette.NeonCyan);
                Effects.Sparkle(ground, Palette.NeonCyan, 20, 2f);
                return;
            }
            for (int jumps = 0; last != null && jumps < 4; jumps++)
            {
                var at = last.transform.position + Vector3.up * 1.2f;
                Beams.Bolt(from, at, Palette.NeonCyan);
                Effects.Sparkle(at, Palette.NeonCyan, 18, 2f);
                Pedestrian.Scare(at, 15f);
                hit.Add(last);
                last.Disable(2.5f);
                last.TakeDamage(Damage);
                from = at;
                last = Nearest(last.transform.position, Jump, hit);
            }
        }

        static PoliceCar Nearest(Vector3 p, float range, HashSet<PoliceCar> skip)
        {
            PoliceCar best = null;
            float bestD = range;
            foreach (var cop in PoliceCar.All)
            {
                if (cop.IsWrecked || cop.Flies || skip.Contains(cop))
                    continue;
                var d = cop.transform.position - p;
                d.y = 0f;
                if (d.magnitude < bestD)
                {
                    bestD = d.magnitude;
                    best = cop;
                }
            }
            return best;
        }
    }

    // --- Mini-Mizer ---

    /// <summary>Mini-Mizer: shrinks the nearest cops to toys for a while. Drive over a tiny cop to squish it.</summary>
    public class ShrinkRayAbility : VehicleAbility
    {
        public override string Name => "SHRINK RAY";
        public override float Cooldown => 18f;
        public override float Duration => 7f;
        const float Range = 20f, Tiny = 0.35f;
        const int MaxTargets = 6;

        readonly Dictionary<PoliceCar, (Vector3 scale, float mass, float speed)> _shrunk = new();
        float _t;

        protected override bool CanStart()
        {
            if (Car.Flying)
                return false;
            foreach (var cop in PoliceCar.All)
                if (Valid(cop) && Vector3.Distance(cop.transform.position, Car.transform.position) < Range)
                    return true;
            return false;
        }

        bool Valid(PoliceCar cop) => cop != null && !cop.IsWrecked && !cop.Flies && !cop.IsBoat;

        protected override void Begin()
        {
            _t = 0f;
            _shrunk.Clear();
            var targets = new List<PoliceCar>();
            foreach (var cop in PoliceCar.All)
                if (Valid(cop) && Vector3.Distance(cop.transform.position, Car.transform.position) < Range)
                    targets.Add(cop);
            targets.Sort((a, b) => Vector3.Distance(a.transform.position, Car.transform.position).CompareTo(Vector3.Distance(b.transform.position, Car.transform.position)));
            Sound.Play(Sfx.Zap, null, 1f, 1.6f);
            for (int i = 0; i < Mathf.Min(MaxTargets, targets.Count); i++)
            {
                var cop = targets[i];
                Beams.Bolt(Car.transform.position + Vector3.up * 2f, cop.transform.position + Vector3.up, Palette.Hex("9BFF3C"), 0.35f);
                _shrunk[cop] = (cop.transform.localScale, cop.Rb.mass, cop.maxSpeed);
                cop.Rb.mass *= 0.25f;
                cop.maxSpeed *= 0.55f;
            }
        }

        protected override void Tick(float dt)
        {
            _t += dt;
            float grow = Mathf.Clamp01(_t / 0.4f);
            foreach (var kv in new List<KeyValuePair<PoliceCar, (Vector3 scale, float mass, float speed)>>(_shrunk))
            {
                var cop = kv.Key;
                if (cop == null)
                {
                    _shrunk.Remove(cop);
                    continue;
                }
                if (cop.IsWrecked)
                    continue;
                // Shrink with a cartoon wobble.
                float s = Mathf.Lerp(1f, Tiny, grow) * (1f + Mathf.Sin(_t * 30f) * 0.08f * (1f - grow));
                cop.transform.localScale = kv.Value.scale * s;
                // Squish: drive over a toy cop at speed.
                var d = cop.transform.position - Car.transform.position;
                d.y = 0f;
                if (grow >= 1f && Car.Speed > 6f && d.magnitude < Car.Size.extents.z + 1.2f)
                    Squish(cop, kv.Value.scale);
            }
        }

        void Squish(PoliceCar cop, Vector3 scale)
        {
            bool boss = cop.Unit == PursuitUnit.Juggernaut;
            cop.TakeDamage(boss ? 14f : 999f);              // two squishes for the boss
            if (cop.IsWrecked)
                cop.transform.localScale = new Vector3(scale.x * 0.45f, scale.y * 0.08f, scale.z * 0.45f);   // flat as a pancake
            Sound.Play(Sfx.Pop, cop.transform.position, 1f, 1.8f);
            Effects.Sparkle(cop.transform.position + Vector3.up, Palette.Accent, 20, 2f);
            Effects.Sparkle(cop.transform.position + Vector3.up, Palette.NeonMagenta, 20, 2f);
            if (!cop.IsWrecked && _shrunk.TryGetValue(cop, out var was))
            {
                // The boss survives a squish and pops straight back to full size.
                cop.transform.localScale = was.scale;
                cop.Rb.mass = was.mass;
                cop.maxSpeed = was.speed;
            }
            _shrunk.Remove(cop);
        }

        protected override void End(bool interrupted)
        {
            // Everyone still standing grows back to normal.
            foreach (var kv in _shrunk)
            {
                var cop = kv.Key;
                if (cop == null || cop.IsWrecked)
                    continue;
                cop.transform.localScale = kv.Value.scale;
                cop.Rb.mass = kv.Value.mass;
                cop.maxSpeed = kv.Value.speed;
            }
            _shrunk.Clear();
        }
    }
}
